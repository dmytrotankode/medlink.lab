using MedLink.LIS.Api.Localization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using System.Text.Json;

namespace MedLink.LIS.Api.Services.Notifications;

/// <summary>Повідомлення каналу. Html — оформлена HTML-частина листа (лише e-mail): лист іде як multipart/alternative, Body — текстова частина.</summary>
public sealed record NotifyMessage(string Id, string Channel, string Recipient, string Subject, string Body, IReadOnlyList<MailAttachment>? Attachments = null, HtmlMailContent? Html = null);

public sealed record NotifySendResult(bool Ok, bool Transient = false, string? Error = null, string? ProviderMessageId = null)
{
    public static NotifySendResult Success(string? id = null) => new(true, false, null, id);
    public static NotifySendResult Temporary(string error) => new(false, true, error);
    public static NotifySendResult Permanent(string error) => new(false, false, error);
}

/// <summary>Чим адресується одержувач каналу: e-mail, номер телефону або прив'язка до чату месенджера (lab_patient_messenger_link).</summary>
public enum NotifyRecipientKind { Email, Phone, MessengerLink }

public interface INotifyChannelProvider
{
    string Channel { get; }
    bool IsConfigured { get; }
    NotifyRecipientKind RecipientKind { get; }
    Task<NotifySendResult> SendAsync(NotifyMessage message, CancellationToken ct = default);
}

public interface ISmtpTransport
{
    Task SendAsync(NotifyEmailOptions options, MailMessage message, CancellationToken ct);
}

public sealed class SystemSmtpTransport : ISmtpTransport
{
    public async Task SendAsync(NotifyEmailOptions o, MailMessage message, CancellationToken ct)
    {
        using var client = new SmtpClient(o.Host, o.Port) { EnableSsl = o.UseSsl, Timeout = Math.Max(1, o.TimeoutSeconds) * 1000, DeliveryMethod = SmtpDeliveryMethod.Network };
        if (!string.IsNullOrWhiteSpace(o.User)) client.Credentials = new NetworkCredential(o.User, o.Password ?? "");
        await client.SendMailAsync(message, ct);
    }
}

internal static class NotifyText
{
    public static string Short(string s, int max = 300) => s.Length > max ? s[..max] : s;
}

public sealed class SmtpEmailProvider : INotifyChannelProvider
{
    private readonly NotifyOptions _options;
    private readonly ISmtpTransport _transport;
    public SmtpEmailProvider(NotifyOptions options, ISmtpTransport transport) { _options = options; _transport = transport; }

    public string Channel => NotifyChannels.Email;
    public bool IsConfigured => _options.Email.IsConfigured;
    public NotifyRecipientKind RecipientKind => NotifyRecipientKind.Email;

    public async Task<NotifySendResult> SendAsync(NotifyMessage m, CancellationToken ct = default)
    {
        if (!IsConfigured) return NotifySendResult.Permanent(ApiText.Text("Notify.Send.EmailNotConfigured"));
        var streams = new List<MemoryStream>();
        try
        {
            using var mail = new MailMessage
            {
                From = new MailAddress(_options.Email.From!, _options.Email.FromName ?? "", Encoding.UTF8),
                Subject = m.Subject, SubjectEncoding = Encoding.UTF8, Body = m.Body, BodyEncoding = Encoding.UTF8, IsBodyHtml = false
            };
            mail.To.Add(new MailAddress(m.Recipient));
            mail.Headers.Add("X-MedLink-Message-Id", m.Id);
            if (m.Html != null)
            {
                // текстова частина — Body (перша в multipart/alternative), HTML — альтернативна з вбудованими зображеннями (multipart/related)
                var view = AlternateView.CreateAlternateViewFromString(m.Html.Html, Encoding.UTF8, "text/html");
                view.TransferEncoding = System.Net.Mime.TransferEncoding.QuotedPrintable;
                foreach (var img in m.Html.Images)
                {
                    var ims = new MemoryStream(img.Content); streams.Add(ims);
                    view.LinkedResources.Add(new LinkedResource(ims, img.ContentType) { ContentId = img.ContentId, TransferEncoding = System.Net.Mime.TransferEncoding.Base64 });
                }
                mail.AlternateViews.Add(view);
            }
            foreach (var a in m.Attachments ?? Array.Empty<MailAttachment>())
            {
                var ms = new MemoryStream(a.Content); streams.Add(ms);
                mail.Attachments.Add(new Attachment(ms, a.FileName, a.ContentType));
            }
            await _transport.SendAsync(_options.Email, mail, ct);
            return NotifySendResult.Success();
        }
        catch (FormatException) { return NotifySendResult.Permanent(ApiText.Text("Notify.Send.EmailInvalid")); }
        catch (OperationCanceledException) { throw; }
        catch (SmtpException ex) { return Classify(ex); }
        catch (Exception ex) { return NotifySendResult.Temporary(NotifyText.Short(ApiText.Format("Notify.Send.EmailError", ex.Message))); }
        finally { foreach (var s in streams) s.Dispose(); }
    }

    private static NotifySendResult Classify(SmtpException ex)
    {
        var permanent = ex.StatusCode is SmtpStatusCode.MailboxUnavailable or SmtpStatusCode.MailboxNameNotAllowed or SmtpStatusCode.ClientNotPermitted
            or SmtpStatusCode.UserNotLocalTryAlternatePath or SmtpStatusCode.SyntaxError or SmtpStatusCode.CommandNotImplemented;
        return permanent ? NotifySendResult.Permanent(NotifyText.Short(ApiText.Format("Notify.Send.EmailRejected", ex.Message))) : NotifySendResult.Temporary(NotifyText.Short(ApiText.Format("Notify.Send.EmailTemporary", ex.Message)));
    }
}

/// <summary>Спільна частина HTTP-провайдерів: тайм-аут, класифікація HTTP-помилок, розбір JSON-відповіді.</summary>
public abstract class HttpChannelProviderBase : INotifyChannelProvider
{
    public const string HttpClientName = "notify";
    protected readonly NotifyHttpChannelOptions Options;
    private readonly IHttpClientFactory _factory;

    protected HttpChannelProviderBase(string channel, NotifyHttpChannelOptions options, IHttpClientFactory factory) { Channel = channel; Options = options; _factory = factory; }

    public string Channel { get; }
    public abstract bool IsConfigured { get; }
    public abstract NotifyRecipientKind RecipientKind { get; }
    public abstract Task<NotifySendResult> SendAsync(NotifyMessage message, CancellationToken ct = default);

    protected static bool IsTransientStatus(int code) => code is 408 or 425 or 429 || code >= 500;

    protected async Task<(int Status, JsonElement? Json)> PostJsonAsync(string url, object body, Action<HttpRequestMessage>? headers, CancellationToken ct)
    {
        using var http = _factory.CreateClient(HttpClientName);
        http.Timeout = TimeSpan.FromSeconds(Math.Max(1, Options.TimeoutSeconds));
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
        headers?.Invoke(req);
        using var resp = await http.SendAsync(req, ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        JsonElement? json = null;
        try { if (!string.IsNullOrWhiteSpace(text)) json = JsonDocument.Parse(text).RootElement.Clone(); } catch (JsonException) { }
        return ((int)resp.StatusCode, json);
    }

    protected async Task<NotifySendResult> GuardAsync(Func<Task<NotifySendResult>> send, string providerLabel, CancellationToken ct)
    {
        if (!IsConfigured) return NotifySendResult.Permanent(ApiText.Text("Notify.Send.NotConfigured"));
        try { return await send(); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (TaskCanceledException) { return NotifySendResult.Temporary(ApiText.Format("Notify.Send.Timeout", providerLabel)); }
        catch (Exception ex) { return NotifySendResult.Temporary(NotifyText.Short(ApiText.Format("Notify.Send.Unavailable", providerLabel, ex.Message), 200)); }
    }

    protected static string GatewayLabel => ApiText.Text("Notify.Send.Gateway");
    public static string DefaultSender => ApiText.Text("Notify.Send.DefaultSender");
    protected static string Failed(string provider, int code) => ApiText.Format("Notify.Send.ProviderError", provider, code);
    protected static string Rejected(string provider, string? status, int? code)
    {
        var reason = status ?? ApiText.Text("Notify.Send.ErrorWord");
        return NotifyText.Short(ApiText.Format("Notify.Send.ProviderRejected", provider, reason, code));
    }

    protected static string? Str(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.String or JsonValueKind.Number ? v.ToString() : null;

    protected static int? Int(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i
        : int.TryParse(Str(e, name), out var p) ? p : null;
}

/// <summary>Власний HTTP-шлюз лабораторії: POST JSON {messageId, channel, to, text, sender}, Bearer-токен, Idempotency-Key.</summary>
public sealed class HttpNotifyProvider : HttpChannelProviderBase
{
    public HttpNotifyProvider(string channel, NotifyHttpChannelOptions options, IHttpClientFactory factory) : base(channel, options, factory) { }

    public override bool IsConfigured => Options.HasValidUrl;
    public override NotifyRecipientKind RecipientKind => NotifyRecipientKind.Phone;

    public override Task<NotifySendResult> SendAsync(NotifyMessage m, CancellationToken ct = default) => GuardAsync(async () =>
    {
        var (code, json) = await PostJsonAsync(Options.Url!, new { messageId = m.Id, channel = m.Channel, to = m.Recipient, text = m.Body, sender = Options.Sender }, req =>
        {
            if (!string.IsNullOrWhiteSpace(Options.ApiKey)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Options.ApiKey);
            req.Headers.TryAddWithoutValidation("Idempotency-Key", m.Id);
        }, ct);
        if (code is >= 200 and < 300) return NotifySendResult.Success(Str(json, "id") ?? Str(json, "messageId"));
        var err = Failed(GatewayLabel, code);
        return IsTransientStatus(code) ? NotifySendResult.Temporary(err) : NotifySendResult.Permanent(err);
    }, GatewayLabel, ct);
}

/// <summary>
/// TurboSMS HTTP API v2: POST {base}/message/send.json, Authorization: Bearer {токен}. SMS — {"recipients":[…],"sms":{sender,text}}, Viber — {"recipients":[…],"viber":{sender,text}}.
/// Успіх — response_code 0 або 800–899 (загальний і для одержувача); інші коди — постійна помилка з текстом response_status.
/// </summary>
public sealed class TurboSmsProvider : HttpChannelProviderBase
{
    public const string DefaultUrl = "https://api.turbosms.ua";
    public TurboSmsProvider(string channel, NotifyHttpChannelOptions options, IHttpClientFactory factory) : base(channel, options, factory) { }

    public override bool IsConfigured => !string.IsNullOrWhiteSpace(Options.ApiKey) && !string.IsNullOrWhiteSpace(Options.Sender);
    public override NotifyRecipientKind RecipientKind => NotifyRecipientKind.Phone;

    private static bool Accepted(int? code) => code is 0 or (>= 800 and <= 899);

    public override Task<NotifySendResult> SendAsync(NotifyMessage m, CancellationToken ct = default) => GuardAsync(async () =>
    {
        var phone = new string(m.Recipient.Where(char.IsDigit).ToArray());
        var payload = new Dictionary<string, object> { ["recipients"] = new[] { phone } };
        payload[Channel == NotifyChannels.Viber ? "viber" : "sms"] = new { sender = Options.Sender, text = m.Body };
        var (code, json) = await PostJsonAsync(Options.BaseUrl(DefaultUrl) + "/message/send.json", payload,
            req => req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Options.ApiKey), ct);
        if (IsTransientStatus(code)) return NotifySendResult.Temporary(Failed("TurboSMS", code));
        var top = Int(json, "response_code");
        if (code is < 200 or >= 300 && top == null) return NotifySendResult.Permanent(Failed("TurboSMS", code));
        if (!Accepted(top)) return NotifySendResult.Permanent(Rejected("TurboSMS", Str(json, "response_status"), top));
        if (json is { } root && root.TryGetProperty("response_result", out var results) && results.ValueKind == JsonValueKind.Array && results.GetArrayLength() > 0)
        {
            var r = results[0];
            var rc = Int(r, "response_code");
            if (rc != null && !Accepted(rc)) return NotifySendResult.Permanent(Rejected("TurboSMS", Str(r, "response_status"), rc));
            return NotifySendResult.Success(Str(r, "message_id"));
        }
        return NotifySendResult.Success();
    }, "TurboSMS", ct);
}

/// <summary>Viber REST Bot API: POST {base}/send_message, заголовок X-Viber-Auth-Token; одержувач — id користувача з прив'язки (бот має бути підключений пацієнтом).</summary>
public sealed class ViberBotProvider : HttpChannelProviderBase
{
    public const string DefaultUrl = "https://chatapi.viber.com/pa";
    public const string SignatureHeader = "X-Viber-Content-Signature";
    public ViberBotProvider(NotifyHttpChannelOptions options, IHttpClientFactory factory) : base(NotifyChannels.Viber, options, factory) { }

    public override bool IsConfigured => !string.IsNullOrWhiteSpace(Options.ApiKey);
    public override NotifyRecipientKind RecipientKind => NotifyRecipientKind.MessengerLink;

    public override Task<NotifySendResult> SendAsync(NotifyMessage m, CancellationToken ct = default) => GuardAsync(async () =>
    {
        var (code, json) = await PostJsonAsync(Options.BaseUrl(DefaultUrl) + "/send_message",
            new { receiver = m.Recipient, min_api_version = 1, sender = new { name = string.IsNullOrWhiteSpace(Options.Sender) ? DefaultSender : Options.Sender }, type = "text", text = m.Body },
            req => req.Headers.TryAddWithoutValidation("X-Viber-Auth-Token", Options.ApiKey), ct);
        if (IsTransientStatus(code)) return NotifySendResult.Temporary(Failed("Viber", code));
        if (code is < 200 or >= 300) return NotifySendResult.Permanent(Failed("Viber", code));
        var status = Int(json, "status");
        if (status == 0) return NotifySendResult.Success(Str(json, "message_token"));
        var err = Rejected("Viber", Str(json, "status_message"), status);
        return status == 12 ? NotifySendResult.Temporary(err) : NotifySendResult.Permanent(err);
    }, "Viber", ct);

    /// <summary>Перевірка підпису вебхука: HMAC-SHA256 тіла запиту ключем бота, hex.</summary>
    public static bool ValidSignature(string? token, string body, string? signature)
    {
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(signature)) return false;
        using var h = new System.Security.Cryptography.HMACSHA256(Encoding.UTF8.GetBytes(token));
        var expected = Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
        return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant()));
    }
}

/// <summary>Telegram Bot API: POST {base}/bot{токен}/sendMessage {chat_id, text}; одержувач — chat_id з прив'язки (пацієнт натиснув «Start» у боті).</summary>
public sealed class TelegramBotProvider : HttpChannelProviderBase
{
    public const string DefaultUrl = "https://api.telegram.org";
    public const string SecretHeader = "X-Telegram-Bot-Api-Secret-Token";
    public TelegramBotProvider(NotifyHttpChannelOptions options, IHttpClientFactory factory) : base(NotifyChannels.Telegram, options, factory) { }

    public override bool IsConfigured => !string.IsNullOrWhiteSpace(Options.ApiKey);
    public override NotifyRecipientKind RecipientKind => NotifyRecipientKind.MessengerLink;

    public override Task<NotifySendResult> SendAsync(NotifyMessage m, CancellationToken ct = default) => GuardAsync(async () =>
    {
        var (code, json) = await PostJsonAsync($"{Options.BaseUrl(DefaultUrl)}/bot{Options.ApiKey}/sendMessage",
            new { chat_id = m.Recipient, text = m.Body, disable_web_page_preview = true }, null, ct);
        var ok = json is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty("ok", out var okEl) && okEl.ValueKind == JsonValueKind.True;
        if (code is >= 200 and < 300 && ok)
        {
            string? id = null;
            if (json!.Value.TryGetProperty("result", out var res)) id = Str(res, "message_id");
            return NotifySendResult.Success(id);
        }
        var err = Rejected("Telegram", Str(json, "description"), code);
        return IsTransientStatus(code) ? NotifySendResult.Temporary(err) : NotifySendResult.Permanent(err);
    }, "Telegram", ct);
}

public static class NotifyProviderFactory
{
    public static INotifyChannelProvider Create(string channel, NotifyHttpChannelOptions o, IHttpClientFactory http) => o.EffectiveProvider(channel) switch
    {
        NotifyProviderNames.TurboSms when channel is NotifyChannels.Sms or NotifyChannels.Viber => new TurboSmsProvider(channel, o, http),
        NotifyProviderNames.ViberBot when channel == NotifyChannels.Viber => new ViberBotProvider(o, http),
        NotifyProviderNames.TelegramBot when channel == NotifyChannels.Telegram => new TelegramBotProvider(o, http),
        NotifyProviderNames.Gateway => new HttpNotifyProvider(channel, o, http),
        _ => new UnsupportedProvider(channel)
    };

    private sealed class UnsupportedProvider : INotifyChannelProvider
    {
        public UnsupportedProvider(string channel) => Channel = channel;
        public string Channel { get; }
        public bool IsConfigured => false;
        public NotifyRecipientKind RecipientKind => NotifyRecipientKind.Phone;
        public Task<NotifySendResult> SendAsync(NotifyMessage message, CancellationToken ct = default) => Task.FromResult(NotifySendResult.Permanent(ApiText.Text("Notify.Send.NotConfigured")));
    }
}
