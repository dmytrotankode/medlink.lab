// FR-TND-043: приймання звернень з Telegram/Viber, номер і статус, відповідь підтримки, прив'язка до модуля підтримки (lab_support_request).
// Вхідне повідомлення створює звернення (або додається до відкритого звернення цього чату); користувач отримує номер, команда /status
// повертає статус. Відповідь підтримки з екрана «Підтримка» надсилається в той самий чат.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Platform;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Integ;

public sealed class SupportBotService
{
    private readonly LisDbContext _db;
    private readonly IEnumerable<ISupportChannel> _channels;
    private readonly SupportRequestService _support;
    private readonly IConfiguration _cfg;
    private readonly IAuditService _audit;

    public SupportBotService(LisDbContext db, IEnumerable<ISupportChannel> channels, SupportRequestService support, IConfiguration cfg, IAuditService audit)
    {
        _db = db; _channels = channels; _support = support; _cfg = cfg; _audit = audit;
    }

    public ISupportChannel? ChannelOf(string? name) => _channels.FirstOrDefault(c => c.Channel.Equals(name?.Trim(), StringComparison.OrdinalIgnoreCase));

    private static bool IsOpen(string status) => status is SupportStatuses.New or SupportStatuses.InProgress;

    // ------------------------------------------------------------------ вебхук
    /// <summary>
    /// Обробляє вебхук месенджера в контексті організації. Підпис перевіряє канал; неправильний підпис або «не підключено» — відмова без розкриття причини.
    /// Повторна доставка того самого повідомлення (id месенджера) ігнорується.
    /// </summary>
    public async Task<int> ReceiveAsync(string channelName, IDictionary<string, string> headers, byte[] body, CancellationToken ct)
    {
        var channel = ChannelOf(channelName) ?? throw new NotFoundException("Канал не знайдено");
        if (!channel.IsConnected || !channel.VerifyWebhook(headers, body)) throw new NotFoundException("Канал не знайдено");
        var handled = 0;
        foreach (var message in channel.ParseUpdate(System.Text.Encoding.UTF8.GetString(body)))
        {
            if (message.ExternalMessageId != null && await _db.SupportBotMessages.AnyAsync(m => m.Channel == channel.Channel && m.Direction == "IN" && m.ExternalMessageId == message.ExternalMessageId, ct)) continue;
            await HandleMessageAsync(channel, message, ct);
            handled++;
        }
        return handled;
    }

    private async Task HandleMessageAsync(ISupportChannel channel, InboundBotMessage message, CancellationToken ct)
    {
        var chat = await _db.SupportBotChats.FirstOrDefaultAsync(c => c.Channel == channel.Channel && c.ExternalChatId == message.ChatId, ct);
        if (chat == null)
        {
            chat = new LabSupportBotChat { Channel = channel.Channel, ExternalChatId = message.ChatId, DisplayName = message.DisplayName };
            _db.SupportBotChats.Add(chat);
        }
        chat.LastMessageAt = DateTime.UtcNow;
        if (message.DisplayName != null) chat.DisplayName = message.DisplayName;
        var text = message.Text.Trim();
        var command = text.StartsWith('/') ? text.Split(' ', 2)[0].ToLowerInvariant().Split('@')[0] : null;
        LabSupportRequest? request = chat.RequestId == null ? null : await _db.SupportRequests.FirstOrDefaultAsync(r => r.Id == chat.RequestId, ct);
        string? reply;
        bool store = true;
        switch (command)
        {
            case "/start" or "/help":
                reply = "Вітаємо! Це бот підтримки MedLink LIS. Опишіть проблему одним повідомленням — буде створено звернення з номером.\n/status — стан вашого звернення\n/new — нове звернення\nДля екстреного звернення почніть повідомлення з «!».";
                store = false;
                break;
            case "/new":
                chat.RequestId = null;
                reply = "Добре, наступне повідомлення стане новим зверненням.";
                store = false;
                break;
            case "/status":
                reply = request == null ? "Відкритих звернень немає. Опишіть проблему — створимо нове."
                    : $"Звернення {request.Number}: {StatusText(request.Status)}. Строк реакції за регламентом: {request.ResponseDueAt:yyyy-MM-dd HH:mm} UTC.{(string.IsNullOrWhiteSpace(request.SupportNote) ? "" : "\nПримітка підтримки: " + request.SupportNote)}";
                store = false;
                break;
            default:
            {
                var urgent = text.StartsWith('!');
                var body = urgent ? text.TrimStart('!', ' ') : text;
                if (request != null && IsOpen(request.Status))
                {
                    request.Description = Cut(request.Description + "\n[" + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm") + " UTC, " + channel.Channel + "] " + body, 4000);
                    if (urgent && request.Severity != SupportSeverities.Urgent) request.Severity = SupportSeverities.Urgent;
                    reply = $"Додано до звернення {request.Number}.";
                }
                else
                {
                    request = await _support.CreateFromChannelAsync(channel.Channel, $"{channel.Channel.ToLowerInvariant()}:{message.ChatId}", message.DisplayName, body, urgent, ct);
                    chat.RequestId = request.Id;
                    reply = $"Звернення {request.Number} прийнято ({(urgent ? "екстрене" : "планове")}). Строк реакції за регламентом: {request.ResponseDueAt:yyyy-MM-dd HH:mm} UTC. Стан — /status.";
                }
                break;
            }
        }
        if (store)
            _db.SupportBotMessages.Add(new LabSupportBotMessage { ChatId = chat.Id, Channel = channel.Channel, RequestId = request?.Id, Direction = "IN", Text = Cut(text, 4000), ExternalMessageId = message.ExternalMessageId });
        else if (message.ExternalMessageId != null)
            _db.SupportBotMessages.Add(new LabSupportBotMessage { ChatId = chat.Id, Channel = channel.Channel, Direction = "IN", Text = Cut(text, 4000), ExternalMessageId = message.ExternalMessageId });
        await _db.SaveChangesAsync(ct);
        await SendAndStoreAsync(channel, chat, request?.Id, reply, ct);
    }

    private async Task SendAndStoreAsync(ISupportChannel channel, LabSupportBotChat chat, string? requestId, string text, CancellationToken ct)
    {
        var result = await channel.SendAsync(chat.ExternalChatId, text, ct);
        _db.SupportBotMessages.Add(new LabSupportBotMessage
        {
            ChatId = chat.Id, Channel = channel.Channel, RequestId = requestId, Direction = "OUT", Text = Cut(text, 4000),
            ExternalMessageId = null, DeliveryStatus = result.Status, Error = result.Error == null ? null : Cut(result.Error, 500)
        });
        await _db.SaveChangesAsync(ct);
    }

    private static string StatusText(string status) => status switch
    {
        SupportStatuses.New => "прийнято, очікує обробки",
        SupportStatuses.InProgress => "в роботі",
        SupportStatuses.Resolved => "вирішено",
        SupportStatuses.Closed => "закрито",
        _ => status
    };

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..max];

    // ------------------------------------------------------------------ екран підтримки
    public object Status()
    {
        string? baseUrl = _cfg["Lab:PublicBaseUrl"]?.TrimEnd('/');
        return new
        {
            channels = _channels.Select(c => new
            {
                channel = c.Channel, connected = c.IsConnected,
                state = c.IsConnected ? "CONNECTED" : "NOT_CONNECTED",
                hint = c.IsConnected ? "Токени задано; зареєструйте вебхук" : "Не задано токени в конфігурації Lab:Support:Bots (див. docs/SUPPORT_BOTS.md)",
                webhookPath = "/api/support-bots/" + c.Channel.ToLowerInvariant() + "/{tenantId}",
                publicBaseUrl = baseUrl
            }).ToList()
        };
    }

    public async Task<object> MessagesAsync(string requestId, CancellationToken ct)
    {
        var request = await _db.SupportRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == requestId, ct) ?? throw NotFoundException.For("Звернення", requestId);
        var rows = await _db.SupportBotMessages.AsNoTracking().Where(m => m.RequestId == requestId).OrderBy(m => m.CreatedOn).ToListAsync(ct);
        var chat = rows.Count == 0 ? await _db.SupportBotChats.AsNoTracking().FirstOrDefaultAsync(c => c.RequestId == requestId, ct) : await _db.SupportBotChats.AsNoTracking().FirstOrDefaultAsync(c => c.Id == rows[0].ChatId, ct);
        return new
        {
            requestId, number = request.Number, channel = chat?.Channel, chatName = chat?.DisplayName, hasChannel = chat != null,
            items = rows.Select(m => new { id = m.Id, direction = m.Direction, text = m.Text, at = m.CreatedOn, deliveryStatus = m.DeliveryStatus, error = m.Error, channel = m.Channel }).ToList()
        };
    }

    public sealed class ReplyInput { public string? Text { get; set; } public string? Status { get; set; } }

    /// <summary>Відповідь підтримки в чат, з яким пов'язане звернення. Якщо канал не підключено — відповідь зберігається зі станом NOT_CONNECTED.</summary>
    public async Task<object> ReplyAsync(string requestId, ReplyInput req, CancellationToken ct)
    {
        var request = await _db.SupportRequests.FirstOrDefaultAsync(r => r.Id == requestId, ct) ?? throw NotFoundException.For("Звернення", requestId);
        var text = (req.Text ?? "").Trim();
        if (text.Length < 1) throw ValidationException.Field("text", "Введіть текст відповіді");
        if (text.Length > 4000) throw ValidationException.Field("text", "Відповідь — до 4000 символів");
        var chat = await _db.SupportBotChats.FirstOrDefaultAsync(c => c.RequestId == requestId, ct);
        if (chat == null)
        {
            var viaMessage = await _db.SupportBotMessages.AsNoTracking().Where(m => m.RequestId == requestId).Select(m => m.ChatId).FirstOrDefaultAsync(ct);
            chat = viaMessage == null ? null : await _db.SupportBotChats.FirstOrDefaultAsync(c => c.Id == viaMessage, ct);
        }
        if (chat == null) throw new ConflictException("Це звернення створено не через бот: відповісти в месенджер неможливо");
        var channel = ChannelOf(chat.Channel) ?? throw new ConflictException("Канал не підтримується");
        if (!string.IsNullOrWhiteSpace(req.Status))
        {
            var status = req.Status.Trim().ToUpperInvariant();
            if (!SupportStatuses.All.Contains(status)) throw ValidationException.Field("status", "Стан: NEW, IN_PROGRESS, RESOLVED або CLOSED");
            request.Status = status;
            if (status != SupportStatuses.New && request.RespondedAt == null) request.RespondedAt = DateTime.UtcNow;
            request.ClosedAt = status is SupportStatuses.Resolved or SupportStatuses.Closed ? DateTime.UtcNow : null;
        }
        else if (request.RespondedAt == null) { request.RespondedAt = DateTime.UtcNow; if (request.Status == SupportStatuses.New) request.Status = SupportStatuses.InProgress; }
        _audit.Log("SUPPORT_BOT_REPLY", "lab_support_request", requestId, null, new { request.Number, request.Status, channel = channel.Channel });
        var prefix = $"[{request.Number}] ";
        await SendAndStoreAsync(channel, chat, requestId, prefix + text, ct);
        var last = await _db.SupportBotMessages.AsNoTracking().Where(m => m.RequestId == requestId && m.Direction == "OUT").OrderByDescending(m => m.CreatedOn).FirstAsync(ct);
        return new { requestId, number = request.Number, status = request.Status, deliveryStatus = last.DeliveryStatus, error = last.Error };
    }

    public async Task<object> RegisterWebhookAsync(string channelName, string tenantId, CancellationToken ct)
    {
        var channel = ChannelOf(channelName) ?? throw NotFoundException.For("Канал", channelName);
        var baseUrl = _cfg["Lab:PublicBaseUrl"]?.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(baseUrl)) throw new ConflictException("Не задано Lab:PublicBaseUrl: месенджер має знати зовнішню адресу сервера");
        var url = $"{baseUrl}/api/support-bots/{channel.Channel.ToLowerInvariant()}/{tenantId}";
        var result = await channel.RegisterWebhookAsync(url, ct);
        _audit.Log("SUPPORT_BOT_WEBHOOK", "lab_support_bot", null, null, new { channel = channel.Channel, result.Status });
        await _db.SaveChangesAsync(ct);
        return new { channel = channel.Channel, url, status = result.Status, error = result.Error };
    }
}
