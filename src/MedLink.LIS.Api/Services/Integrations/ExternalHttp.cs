using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Infrastructure;

namespace MedLink.LIS.Api.Services.Integrations;

/// <summary>Зовнішній сервіс недоступний або відповів помилкою. Message — текст для користувача українською.</summary>
public sealed class ExternalServiceException : Exception
{
    public int? StatusCode { get; }
    public string? Code { get; }
    public bool Transient => StatusCode is null or 408 or 429 or >= 500;
    public ExternalServiceException(string message, int? status = null, string? code = null) : base(message) { StatusCode = status; Code = code; }
}

public sealed record ExternalResponse(int Status, JsonNode? Json, string Text);

public static class ExternalHttp
{
    public const string ClientName = "external-integrations";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static LisException NotConfigured(string what) => new(409, "Конфлікт стану", $"{what} не налаштовано. Зверніться до адміністратора.") { Code = "INTEGRATION_NOT_CONFIGURED" };

    public static string Url(string baseUrl, string path) => baseUrl.TrimEnd('/') + "/" + path.TrimStart('/');

    /// <summary>Виклик зовнішнього API з JSON-тілом. Мережеві збої й тайм-аути — ExternalServiceException з текстом для користувача.</summary>
    public static async Task<ExternalResponse> SendAsync(IHttpClientFactory factory, string service, HttpMethod method, string url, Action<HttpRequestHeaders>? headers, object? body, int timeoutSeconds, CancellationToken ct, HttpContent? content = null)
    {
        var client = factory.CreateClient(ClientName);
        client.Timeout = TimeSpan.FromSeconds(Math.Max(1, timeoutSeconds));
        using var req = new HttpRequestMessage(method, url);
        headers?.Invoke(req.Headers);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (content != null) req.Content = content;
        else if (body != null) req.Content = new StringContent(body is JsonNode n ? n.ToJsonString(Json) : JsonSerializer.Serialize(body, Json), new UTF8Encoding(false), "application/json");
        try
        {
            using var resp = await client.SendAsync(req, ct);
            var text = await resp.Content.ReadAsStringAsync(ct);
            JsonNode? json = null;
            if (!string.IsNullOrWhiteSpace(text)) { try { json = JsonNode.Parse(text); } catch (JsonException) { } }
            return new ExternalResponse((int)resp.StatusCode, json, text);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new ExternalServiceException($"{service} не відповів вчасно"); }
        catch (HttpRequestException ex) { throw new ExternalServiceException($"{service} недоступний: {ex.Message}"); }
    }

    /// <summary>Текст помилки з відповіді: message | errText | detail | error.</summary>
    public static string ErrorText(ExternalResponse r) =>
        Str(r.Json?["message"]) ?? Str(r.Json?["errText"]) ?? Str(r.Json?["detail"]) ?? Str(r.Json?["error"]) ?? (r.Text.Length > 300 ? r.Text[..300] : r.Text);

    public static ExternalServiceException Fail(string service, ExternalResponse r) =>
        new($"{service} відповів {r.Status}: {ErrorText(r)}", r.Status, Str(r.Json?["code"]) ?? Str(r.Json?["errCode"]));

    public static string? Str(JsonNode? n) => n is JsonValue v ? v.ToString() : null;

    public static decimal Dec(JsonNode? n) => n is JsonValue v && v.TryGetValue<decimal>(out var d) ? d : decimal.TryParse(n?.ToString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var p) ? p : 0m;

    public static string Sign(string secret, string timestamp, string body)
    {
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return "sha256=" + Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{body}"))).ToLowerInvariant();
    }

    /// <summary>Перевірка підпису callback: HMAC-SHA256 від «timestamp.body», вікно часу ±5 хв.</summary>
    public static bool VerifySignature(string? secret, string? timestamp, string body, string? signature, TimeProvider? clock = null)
    {
        if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(timestamp) || string.IsNullOrEmpty(signature)) return false;
        if (!long.TryParse(timestamp, out var unix) || Math.Abs((clock ?? TimeProvider.System).GetUtcNow().ToUnixTimeSeconds() - unix) > 300) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Sign(secret, timestamp, body)), Encoding.UTF8.GetBytes(signature));
    }
}
