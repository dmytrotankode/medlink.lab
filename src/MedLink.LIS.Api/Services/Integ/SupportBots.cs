// FR-TND-043: боти підтримки Viber і Telegram. Канали реалізують ISupportChannel (Telegram Bot API: webhook + sendMessage;
// Viber Bot API: webhook + send_message). Токени беруться лише з конфігурації (Lab:Support:Bots:*), у репозиторії їх немає;
// без токенів канал у режимі «не підключено»: вебхуки відхиляються, відповіді зберігаються зі станом NOT_CONNECTED.
// Підписи вебхуків: Telegram — секрет у заголовку X-Telegram-Bot-Api-Secret-Token; Viber — HMAC-SHA256 тіла в X-Viber-Content-Signature.
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MedLink.LIS.Api.Services.Integ;

public sealed record InboundBotMessage(string ChatId, string? DisplayName, string Text, string? ExternalMessageId);
public sealed record BotSendResult(bool Ok, string Status, string? ExternalId = null, string? Error = null)
{
    public const string Sent = "SENT", Failed = "FAILED", NotConnected = "NOT_CONNECTED";
    public static BotSendResult NotConnectedResult() => new(false, NotConnected, Error: "Канал не підключено: не задано токен у конфігурації");
}

public interface ISupportChannel
{
    /// <summary>TELEGRAM | VIBER</summary>
    string Channel { get; }
    /// <summary>Токени задано в конфігурації.</summary>
    bool IsConnected { get; }
    /// <summary>Перевіряє підпис вебхука. Без налаштованого секрету завжди false.</summary>
    bool VerifyWebhook(IDictionary<string, string> headers, byte[] body);
    IReadOnlyList<InboundBotMessage> ParseUpdate(string body);
    Task<BotSendResult> SendAsync(string chatId, string text, CancellationToken ct);
    /// <summary>Реєструє адресу вебхука на стороні месенджера.</summary>
    Task<BotSendResult> RegisterWebhookAsync(string url, CancellationToken ct);
}

public static class BotSecurity
{
    public static bool ConstantEquals(string? a, string? b)
    {
        if (a == null || b == null) return false;
        var x = Encoding.UTF8.GetBytes(a); var y = Encoding.UTF8.GetBytes(b);
        return x.Length == y.Length && CryptographicOperations.FixedTimeEquals(x, y);
    }

    public static string HmacHex(string key, byte[] body) => Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), body)).ToLowerInvariant();

    public static string? Header(IDictionary<string, string> headers, string name) =>
        headers.FirstOrDefault(h => h.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
}

public sealed class TelegramSupportChannel : ISupportChannel
{
    public const string HttpClientName = "support-telegram";
    public const string SecretHeader = "X-Telegram-Bot-Api-Secret-Token";
    private readonly IConfiguration _cfg;
    private readonly IHttpClientFactory _http;
    public TelegramSupportChannel(IConfiguration cfg, IHttpClientFactory http) { _cfg = cfg; _http = http; }

    public string Channel => "TELEGRAM";
    private string? Token => _cfg["Lab:Support:Bots:Telegram:Token"];
    private string? Secret => _cfg["Lab:Support:Bots:Telegram:WebhookSecret"];
    public bool IsConnected => !string.IsNullOrWhiteSpace(Token) && !string.IsNullOrWhiteSpace(Secret);

    public bool VerifyWebhook(IDictionary<string, string> headers, byte[] body) =>
        IsConnected && BotSecurity.ConstantEquals(BotSecurity.Header(headers, SecretHeader), Secret);

    public IReadOnlyList<InboundBotMessage> ParseUpdate(string body)
    {
        var list = new List<InboundBotMessage>();
        JsonNode? root;
        try { root = JsonNode.Parse(body); } catch (JsonException) { return list; }
        var msg = root?["message"];
        var text = msg?["text"]?.ToString();
        var chat = msg?["chat"]?["id"]?.ToString();
        if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(chat)) return list;
        var from = msg?["from"];
        var name = string.Join(" ", new[] { from?["first_name"]?.ToString(), from?["last_name"]?.ToString() }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (name.Length == 0) name = from?["username"]?.ToString() ?? "";
        list.Add(new InboundBotMessage(chat, name.Length == 0 ? null : name, text, root?["update_id"]?.ToString()));
        return list;
    }

    public async Task<BotSendResult> SendAsync(string chatId, string text, CancellationToken ct)
    {
        if (!IsConnected) return BotSendResult.NotConnectedResult();
        try
        {
            using var response = await _http.CreateClient(HttpClientName).PostAsJsonAsync($"https://api.telegram.org/bot{Token}/sendMessage", new { chat_id = chatId, text }, ct);
            var raw = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode) return new BotSendResult(false, BotSendResult.Failed, Error: $"Telegram: HTTP {(int)response.StatusCode}");
            return new BotSendResult(true, BotSendResult.Sent, JsonNode.Parse(raw)?["result"]?["message_id"]?.ToString());
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { return new BotSendResult(false, BotSendResult.Failed, Error: "Telegram: " + ex.Message); }
    }

    public async Task<BotSendResult> RegisterWebhookAsync(string url, CancellationToken ct)
    {
        if (!IsConnected) return BotSendResult.NotConnectedResult();
        try
        {
            using var response = await _http.CreateClient(HttpClientName).PostAsJsonAsync($"https://api.telegram.org/bot{Token}/setWebhook", new { url, secret_token = Secret, allowed_updates = new[] { "message" } }, ct);
            return response.IsSuccessStatusCode ? new BotSendResult(true, BotSendResult.Sent) : new BotSendResult(false, BotSendResult.Failed, Error: $"Telegram: HTTP {(int)response.StatusCode}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return new BotSendResult(false, BotSendResult.Failed, Error: "Telegram: " + ex.Message); }
    }
}

public sealed class ViberSupportChannel : ISupportChannel
{
    public const string HttpClientName = "support-viber";
    public const string SignatureHeader = "X-Viber-Content-Signature";
    private readonly IConfiguration _cfg;
    private readonly IHttpClientFactory _http;
    public ViberSupportChannel(IConfiguration cfg, IHttpClientFactory http) { _cfg = cfg; _http = http; }

    public string Channel => "VIBER";
    private string? Token => _cfg["Lab:Support:Bots:Viber:AuthToken"];
    private string SenderName => _cfg["Lab:Support:Bots:Viber:BotName"] is { Length: > 0 } n ? n : "Підтримка MedLink LIS";
    public bool IsConnected => !string.IsNullOrWhiteSpace(Token);

    public bool VerifyWebhook(IDictionary<string, string> headers, byte[] body)
    {
        if (!IsConnected) return false;
        return BotSecurity.ConstantEquals(BotSecurity.Header(headers, SignatureHeader)?.ToLowerInvariant(), BotSecurity.HmacHex(Token!, body));
    }

    public IReadOnlyList<InboundBotMessage> ParseUpdate(string body)
    {
        var list = new List<InboundBotMessage>();
        JsonNode? root;
        try { root = JsonNode.Parse(body); } catch (JsonException) { return list; }
        if (root?["event"]?.ToString() != "message") return list;
        var text = root["message"]?["text"]?.ToString();
        var sender = root["sender"]?["id"]?.ToString();
        if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(sender)) return list;
        list.Add(new InboundBotMessage(sender, root["sender"]?["name"]?.ToString(), text, root["message_token"]?.ToString()));
        return list;
    }

    private async Task<BotSendResult> PostAsync(string method, object payload, CancellationToken ct)
    {
        try
        {
            var client = _http.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://chatapi.viber.com/pa/" + method) { Content = JsonContent.Create(payload) };
            request.Headers.Add("X-Viber-Auth-Token", Token);
            using var response = await client.SendAsync(request, ct);
            var raw = await response.Content.ReadAsStringAsync(ct);
            var status = JsonNode.Parse(raw)?["status"]?.GetValue<int>() ?? -1;
            if (!response.IsSuccessStatusCode || status != 0) return new BotSendResult(false, BotSendResult.Failed, Error: $"Viber: HTTP {(int)response.StatusCode}, status {status}");
            return new BotSendResult(true, BotSendResult.Sent, JsonNode.Parse(raw)?["message_token"]?.ToString());
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { return new BotSendResult(false, BotSendResult.Failed, Error: "Viber: " + ex.Message); }
    }

    public Task<BotSendResult> SendAsync(string chatId, string text, CancellationToken ct) =>
        !IsConnected ? Task.FromResult(BotSendResult.NotConnectedResult())
            : PostAsync("send_message", new { receiver = chatId, min_api_version = 1, sender = new { name = SenderName }, type = "text", text }, ct);

    public Task<BotSendResult> RegisterWebhookAsync(string url, CancellationToken ct) =>
        !IsConnected ? Task.FromResult(BotSendResult.NotConnectedResult())
            : PostAsync("set_webhook", new { url, event_types = new[] { "message" } }, ct);
}
