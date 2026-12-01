// Прив'язка пацієнта до Telegram / Viber бота: пацієнт у кабінеті відкриває посилання на бота з підписаним кодом,
// бот надсилає код у вебхук ЛІС, ЛІС зберігає chat_id / user id у lab_patient_messenger_link. Відключення — з кабінету або командою /stop.
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Notifications;

public static class MessengerLinkToken
{
    private const int SigBytes = 9;

    private static string Secret(IConfiguration config) => config["Lab:VerifySecret"] is { Length: > 0 } s ? s : "medlink-lis";

    private static string Sign(IConfiguration config, string id, string domain = "messenger|")
    {
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(Secret(config)));
        var mac = h.ComputeHash(Encoding.UTF8.GetBytes(domain + id));
        return Convert.ToBase64String(mac, 0, SigBytes).Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Код прив'язки: 32 hex id пацієнта + 12 символів підпису (дозволені символи параметра start Telegram).</summary>
    public static string Create(IConfiguration config, string patientId)
    {
        var id = Guid.Parse(patientId).ToString("N");
        return id + Sign(config, id);
    }

    public static string? PatientId(IConfiguration config, string? token)
    {
        var t = (token ?? "").Trim();
        if (t.Length != 44 || !Guid.TryParseExact(t[..32], "N", out var g)) return null;
        var expected = Encoding.ASCII.GetBytes(Sign(config, t[..32]));
        var actual = Encoding.ASCII.GetBytes(t[32..]);
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual) ? g.ToString() : null;
    }

    private const string EmployeeDomain = "messenger-employee|";

    /// <summary>Код прив'язки співробітника: «e» + 32 hex id співробітника + 12 символів підпису.</summary>
    public static string CreateEmployee(IConfiguration config, string employeeId)
    {
        var id = Guid.Parse(employeeId).ToString("N");
        return "e" + id + Sign(config, id, EmployeeDomain);
    }

    public static string? EmployeeId(IConfiguration config, string? token)
    {
        var t = (token ?? "").Trim();
        if (t.Length != 45 || t[0] != 'e' || !Guid.TryParseExact(t[1..33], "N", out var g)) return null;
        var expected = Encoding.ASCII.GetBytes(Sign(config, t[1..33], EmployeeDomain));
        var actual = Encoding.ASCII.GetBytes(t[33..]);
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual) ? g.ToString() : null;
    }
}

public sealed class MessengerLinkService
{
    private readonly LisDbContext _db;
    private readonly IConfiguration _config;
    private readonly NotifyOptions _options;
    private readonly Dictionary<string, INotifyChannelProvider> _providers;
    private readonly ILogger<MessengerLinkService> _log;

    public MessengerLinkService(LisDbContext db, IConfiguration config, NotifyOptions options, IEnumerable<INotifyChannelProvider> providers, ILogger<MessengerLinkService> log)
    {
        _db = db; _config = config; _options = options; _log = log;
        _providers = providers.ToDictionary(p => p.Channel, StringComparer.OrdinalIgnoreCase);
    }

    public static readonly string[] Channels = { NotifyChannels.Telegram, NotifyChannels.Viber };

    private bool Bot(string channel) => _providers.TryGetValue(channel, out var p) && p.IsConfigured && p.RecipientKind == NotifyRecipientKind.MessengerLink;

    private string? ConnectUrl(string channel, string token)
    {
        if (channel == NotifyChannels.Telegram && !string.IsNullOrWhiteSpace(_options.Telegram.BotUsername))
            return $"https://t.me/{_options.Telegram.BotUsername.Trim().TrimStart('@')}?start={token}";
        if (channel == NotifyChannels.Viber && !string.IsNullOrWhiteSpace(_options.Viber.ChatUri))
            return $"viber://pa?chatURI={Uri.EscapeDataString(_options.Viber.ChatUri.Trim())}&context={token}";
        return null;
    }

    /// <summary>Месенджери, доступні пацієнту в кабінеті (у поточному тенанті пацієнта).</summary>
    public async Task<object> ListAsync(string patientId)
    {
        var links = await _db.PatientMessengerLinks.AsNoTracking().Where(l => l.PatientId == patientId && l.RevokedAt == null).ToListAsync();
        var token = MessengerLinkToken.Create(_config, patientId);
        return Channels.Where(Bot).Select(c => new
        {
            channel = c, label = NotifyChannels.Label(c),
            linked = links.Any(l => l.Channel == c), linkedAt = links.Where(l => l.Channel == c).Select(l => (DateTime?)l.LinkedAt).FirstOrDefault(),
            url = ConnectUrl(c, token)
        }).Where(x => x.linked || x.url != null).ToList();
    }

    public async Task<object> UnlinkAsync(string patientId, string channel)
    {
        channel = (channel ?? "").ToUpperInvariant();
        if (!Channels.Contains(channel)) throw new NotFoundException(ApiText.Text("Messenger.NotFound"));
        var now = DateTime.UtcNow;
        foreach (var l in await _db.PatientMessengerLinks.Where(l => l.PatientId == patientId && l.Channel == channel && l.RevokedAt == null).ToListAsync())
            l.RevokedAt = now;
        await _db.SaveChangesAsync();
        return new { channel, linked = false };
    }

    /// <summary>Прив'язати чат до пацієнта за кодом з посилання. Повертає false, якщо код недійсний або пацієнта немає.</summary>
    public async Task<bool> LinkAsync(string channel, string? token, string externalId, CancellationToken ct = default)
    {
        var patientId = MessengerLinkToken.PatientId(_config, token);
        if (patientId == null || string.IsNullOrWhiteSpace(externalId)) return false;
        var tenantId = await _db.RunAsPortalPatientAsync(patientId, () => _db.Patients.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.Id == patientId).Select(p => p.TenantId).FirstOrDefaultAsync(ct), ct);
        if (tenantId == null) return false;
        await _db.RunAsTenantAsync(tenantId, async () =>
        {
            var now = DateTime.UtcNow;
            var active = await _db.PatientMessengerLinks.Where(l => l.PatientId == patientId && l.Channel == channel && l.RevokedAt == null).ToListAsync(ct);
            if (active.Any(l => l.ExternalId == externalId)) return;
            foreach (var l in active) l.RevokedAt = now;
            _db.PatientMessengerLinks.Add(new LabPatientMessengerLink { PatientId = patientId, Channel = channel, ExternalId = externalId.Trim(), LinkedAt = now });
            await _db.SaveChangesAsync(ct);
        }, ct);
        return true;
    }

    /// <summary>Месенджери співробітника (сповіщення про критичні результати): підключено / посилання на бота.</summary>
    public async Task<object> EmployeeListAsync(string employeeId)
    {
        if (!Guid.TryParse(employeeId, out _)) return Array.Empty<object>();
        var links = await _db.EmployeeMessengerLinks.AsNoTracking().Where(l => l.EmployeeId == employeeId && l.RevokedAt == null).ToListAsync();
        var token = MessengerLinkToken.CreateEmployee(_config, employeeId);
        return Channels.Where(Bot).Select(c => new
        {
            channel = c, label = NotifyChannels.Label(c), linked = links.Any(l => l.Channel == c), url = ConnectUrl(c, token)
        }).Where(x => x.linked || x.url != null).ToList();
    }

    public async Task<object> EmployeeUnlinkAsync(string employeeId, string channel)
    {
        channel = (channel ?? "").ToUpperInvariant();
        if (!Channels.Contains(channel)) throw new NotFoundException(ApiText.Text("Messenger.NotFound"));
        foreach (var l in await _db.EmployeeMessengerLinks.Where(l => l.EmployeeId == employeeId && l.Channel == channel && l.RevokedAt == null).ToListAsync())
            l.RevokedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return new { channel, linked = false };
    }

    /// <summary>Прив'язати чат до співробітника за кодом «e…» з посилання.</summary>
    public async Task<bool> LinkEmployeeAsync(string channel, string? token, string externalId, CancellationToken ct = default)
    {
        var employeeId = MessengerLinkToken.EmployeeId(_config, token);
        if (employeeId == null || string.IsNullOrWhiteSpace(externalId)) return false;
        var tenants = await _db.RunAsTenantEnumerationAsync(() => _db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct), ct);
        foreach (var tenantId in tenants)
        {
            var linked = await _db.RunAsTenantAsync(tenantId, async () =>
            {
                if (!await _db.Employees.AsNoTracking().AnyAsync(e => e.Id == employeeId, ct)) return false;
                var now = DateTime.UtcNow;
                var active = await _db.EmployeeMessengerLinks.Where(l => l.EmployeeId == employeeId && l.Channel == channel && l.RevokedAt == null).ToListAsync(ct);
                if (active.Any(l => l.ExternalId == externalId)) return true;
                foreach (var l in active) l.RevokedAt = now;
                _db.EmployeeMessengerLinks.Add(new LabEmployeeMessengerLink { EmployeeId = employeeId, Channel = channel, ExternalId = externalId.Trim(), LinkedAt = now });
                await _db.SaveChangesAsync(ct);
                return true;
            }, ct);
            if (linked) return true;
        }
        return false;
    }

    private Task<bool> LinkAnyAsync(string channel, string? token, string externalId, CancellationToken ct) =>
        (token ?? "").Trim().StartsWith('e') ? LinkEmployeeAsync(channel, token, externalId, ct) : LinkAsync(channel, token, externalId, ct);

    /// <summary>Пацієнт відписався від бота: прибрати прив'язки цього чату в усіх тенантах.</summary>
    public async Task<int> RevokeExternalAsync(string channel, string externalId, CancellationToken ct = default)
    {
        var tenants = await _db.RunAsTenantEnumerationAsync(() => _db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct), ct);
        var n = 0;
        foreach (var tenantId in tenants)
            n += await _db.RunAsTenantAsync(tenantId, async () =>
            {
                var rows = await _db.PatientMessengerLinks.Where(l => l.Channel == channel && l.ExternalId == externalId && l.RevokedAt == null).ToListAsync(ct);
                foreach (var l in rows) l.RevokedAt = DateTime.UtcNow;
                var staff = await _db.EmployeeMessengerLinks.Where(l => l.Channel == channel && l.ExternalId == externalId && l.RevokedAt == null).ToListAsync(ct);
                foreach (var l in staff) l.RevokedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync(ct);
                return rows.Count + staff.Count;
            }, ct);
        return n;
    }

    private static string LinkedText => ApiText.Text("Messenger.Bot.Linked");
    private static string InvalidText => ApiText.Text("Messenger.Bot.Invalid");
    private static string StoppedText => ApiText.Text("Messenger.Bot.Stopped");

    /// <summary>Оновлення Telegram (вебхук): /start {код} — прив'язка, /stop — відключення. Відповідь пацієнту надсилається ботом.</summary>
    public async Task TelegramUpdateAsync(JsonElement update, CancellationToken ct = default)
    {
        if (!update.TryGetProperty("message", out var msg) || !msg.TryGetProperty("chat", out var chat) || !chat.TryGetProperty("id", out var chatIdEl)) return;
        var chatId = chatIdEl.ToString();
        var text = msg.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()!.Trim() : "";
        string? reply = null;
        if (text.StartsWith("/start", StringComparison.OrdinalIgnoreCase))
        {
            var token = text.Length > 6 ? text[6..].Trim() : null;
            reply = await LinkAnyAsync(NotifyChannels.Telegram, token, chatId, ct) ? LinkedText : InvalidText;
        }
        else if (text.StartsWith("/stop", StringComparison.OrdinalIgnoreCase))
        {
            await RevokeExternalAsync(NotifyChannels.Telegram, chatId, ct);
            reply = StoppedText;
        }
        if (reply != null && _providers.TryGetValue(NotifyChannels.Telegram, out var p) && p.IsConfigured)
        {
            var r = await p.SendAsync(new NotifyMessage(Guid.NewGuid().ToString(), NotifyChannels.Telegram, chatId, "", reply), ct);
            if (!r.Ok) _log.LogWarning("Telegram bot reply was not sent: {Error}", r.Error);
        }
    }

    /// <summary>Подія Viber (вебхук). conversation_started з context — прив'язка (повертає привітання), message з кодом — прив'язка, unsubscribed — відключення.</summary>
    public async Task<object?> ViberEventAsync(JsonElement e, CancellationToken ct = default)
    {
        var ev = e.TryGetProperty("event", out var evEl) ? evEl.GetString() : null;
        var sender = new { name = string.IsNullOrWhiteSpace(_options.Viber.Sender) ? HttpChannelProviderBase.DefaultSender : _options.Viber.Sender };
        switch (ev)
        {
            case "conversation_started":
            {
                var userId = e.TryGetProperty("user", out var u) && u.TryGetProperty("id", out var id) ? id.GetString() : null;
                var context = e.TryGetProperty("context", out var c) ? c.GetString() : null;
                if (userId == null || string.IsNullOrWhiteSpace(context)) return null;
                var ok = await LinkAnyAsync(NotifyChannels.Viber, context, userId, ct);
                return new { sender, type = "text", text = ok ? LinkedText : InvalidText };
            }
            case "message":
            {
                var userId = e.TryGetProperty("sender", out var s) && s.TryGetProperty("id", out var id) ? id.GetString() : null;
                var text = e.TryGetProperty("message", out var m) && m.TryGetProperty("text", out var tx) ? tx.GetString() : null;
                if (userId == null) return null;
                var ok = await LinkAnyAsync(NotifyChannels.Viber, text, userId, ct);
                if (_providers.TryGetValue(NotifyChannels.Viber, out var p) && p.IsConfigured)
                    await p.SendAsync(new NotifyMessage(Guid.NewGuid().ToString(), NotifyChannels.Viber, userId, "", ok ? LinkedText : InvalidText), ct);
                return null;
            }
            case "unsubscribed":
            {
                var userId = e.TryGetProperty("user_id", out var id) ? id.GetString() : null;
                if (userId != null) await RevokeExternalAsync(NotifyChannels.Viber, userId, ct);
                return null;
            }
            default: return null;
        }
    }
}
