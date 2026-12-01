using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Notifications;

public static class MisDeliveryStatuses
{
    public const string Queued = "QUEUED", Sending = "SENDING", Delivered = "DELIVERED", Failed = "FAILED", NotConfigured = "NOT_CONFIGURED";
    public static readonly string[] All = { Queued, Sending, Delivered, Failed, NotConfigured };
    public static string Label(string s) => s switch
    {
        Queued => "У черзі", Sending => "Відправляється", Delivered => "Доставлено", Failed => "Помилка", NotConfigured => "Не налаштовано", _ => s
    };
    public static bool CanRetry(string s) => s is Failed or NotConfigured;
}

public sealed class MisDeliveryOptions
{
    public string Mode { get; set; } = "Disabled";
    public string? Url { get; set; }
    public string? Secret { get; set; }
    public int TimeoutSeconds { get; set; } = 15;
    public int MaxAttempts { get; set; } = 8;
    public int BackoffBaseSeconds { get; set; } = 30;
    public int BackoffMaxSeconds { get; set; } = 3600;
    public int SendingTimeoutMinutes { get; set; } = 5;
    public int PollIntervalSeconds { get; set; } = 5;
    public bool? WorkerEnabled { get; set; }
    /// <summary>Дозволити http (за замовчуванням лише https).</summary>
    public bool AllowHttp { get; set; }
    /// <summary>
    /// Приймач у внутрішній мережі (МІС у тій самій docker-мережі). За замовчуванням false: адреси loopback, приватних і службових мереж
    /// блокуються так само, як вебхуки звітів (ReportWebhookGuard).
    /// </summary>
    public bool AllowInternal { get; set; }

    public bool IsWebhook => string.Equals(Mode, "Webhook", StringComparison.OrdinalIgnoreCase);
    public bool HasValidUrl => Uri.TryCreate(Url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
    public bool IsConfigured => IsWebhook && HasValidUrl && !string.IsNullOrWhiteSpace(Secret);
    public TimeSpan RetryDelay(int attempt) => TimeSpan.FromSeconds(Math.Min((double)BackoffMaxSeconds, BackoffBaseSeconds * Math.Pow(2, Math.Max(0, attempt - 1))));
}

public static class MisSignature
{
    public static string Sign(string secret, string timestamp, string body)
    {
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return "sha256=" + Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{body}"))).ToLowerInvariant();
    }
}

public sealed class MisDeliveryEngine
{
    public const string HttpClientName = "mis-delivery";
    private readonly IServiceScopeFactory _scopes;
    private readonly MisDeliveryOptions _options;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<MisDeliveryEngine> _log;
    public string WorkerId { get; } = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid().ToString("N")[..6]}";

    public MisDeliveryEngine(IServiceScopeFactory scopes, MisDeliveryOptions options, IHttpClientFactory http, ILogger<MisDeliveryEngine> log)
    { _scopes = scopes; _options = options; _http = http; _log = log; }

    public async Task<int> RunDueAsync(DateTime? now = null, CancellationToken ct = default, string? onlyTenantId = null)
    {
        var t = now ?? DateTime.UtcNow;
        List<string> tenantIds;
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            tenantIds = onlyTenantId != null ? new List<string> { onlyTenantId } : await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Select(x => x.Id).ToListAsync(ct), ct);
        }
        return await Tenancy.TenantPass.SumAsync(tenantIds, _log, "доставка подій у МІС", tenantId => RunTenantAsync(tenantId, t, ct), onlyTenantId == null, ct);
    }

    private async Task<int> RunTenantAsync(string tenantId, DateTime t, CancellationToken ct)
    {
        List<string> ids = new();
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var configured = await db.RunAsTenantAsync(tenantId, async () =>
            {
                await db.MisEvents.Where(e => e.Status == MisDeliveryStatuses.Sending && e.LockedUntil < t)
                    .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, MisDeliveryStatuses.Queued).SetProperty(e => e.LockedBy, (string?)null).SetProperty(e => e.LockedUntil, (DateTime?)null)
                        .SetProperty(e => e.NextAttemptAt, (DateTime?)t).SetProperty(e => e.LastError, "Відновлено після збою: відправка не завершилась"), ct);
                if (!_options.IsConfigured)
                {
                    await db.MisEvents.Where(e => e.Status == MisDeliveryStatuses.Queued)
                        .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, MisDeliveryStatuses.NotConfigured).SetProperty(e => e.LastError, "Доставку подій у МІС не налаштовано").SetProperty(e => e.UpdatedAt, (DateTime?)t), ct);
                    return false;
                }
                await db.MisEvents.Where(e => e.Status == MisDeliveryStatuses.NotConfigured)
                    .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, MisDeliveryStatuses.Queued).SetProperty(e => e.LastError, (string?)null).SetProperty(e => e.NextAttemptAt, (DateTime?)t).SetProperty(e => e.UpdatedAt, (DateTime?)t), ct);
                ids = await db.MisEvents.AsNoTracking().Where(e => e.Status == MisDeliveryStatuses.Queued && (e.NextAttemptAt == null || e.NextAttemptAt <= t))
                    .OrderBy(e => e.At).Take(100).Select(e => e.Id).ToListAsync(ct);
                return true;
            }, ct);
            if (!configured) return 0;
        }
        var done = 0;
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            if (await ProcessOneAsync(tenantId, id, t, ct)) done++;
        }
        return done;
    }

    private async Task<bool> ProcessOneAsync(string tenantId, string id, DateTime now, CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var until = now.AddMinutes(Math.Max(1, _options.SendingTimeoutMinutes));
        var row = await db.RunAsTenantAsync(tenantId, async () =>
        {
            var claimed = await db.MisEvents.Where(e => e.Id == id && e.Status == MisDeliveryStatuses.Queued && (e.NextAttemptAt == null || e.NextAttemptAt <= now))
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, MisDeliveryStatuses.Sending).SetProperty(e => e.LockedBy, (string?)WorkerId).SetProperty(e => e.LockedUntil, (DateTime?)until).SetProperty(e => e.UpdatedAt, (DateTime?)now), ct);
            return claimed != 1 ? null : await db.MisEvents.FirstAsync(e => e.Id == id, ct);
        }, ct);
        if (row == null) return false;
        try { await SendAsync(row, now, ct); }
        catch (OperationCanceledException) { row.Status = MisDeliveryStatuses.Queued; }
        catch (Exception ex)
        {
            _log.LogError(ex, "Непередбачена помилка доставки події {Id} у МІС", id);
            Fail(row, true, "Внутрішня помилка: " + (ex.Message.Length > 300 ? ex.Message[..300] : ex.Message), now);
        }
        row.LockedBy = null; row.LockedUntil = null; row.UpdatedAt = now;
        await db.RunAsTenantAsync(tenantId, () => db.SaveChangesAsync(CancellationToken.None), CancellationToken.None);
        return true;
    }

    private async Task SendAsync(LabMisEventLog row, DateTime now, CancellationToken ct)
    {
        var body = BuildBody(row);
        var ts = new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)).ToUnixTimeSeconds().ToString();
        row.Attempts++;
        var blocked = await BlockedAsync(ct);
        if (blocked != null) { row.HttpStatus = null; Fail(row, blocked.StartsWith("Не вдалося", StringComparison.Ordinal), blocked, now); return; } // збій DNS — повтор
        try
        {
            using var http = _http.CreateClient(HttpClientName);
            http.Timeout = TimeSpan.FromSeconds(Math.Max(1, _options.TimeoutSeconds));
            using var req = new HttpRequestMessage(HttpMethod.Post, _options.Url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            req.Headers.TryAddWithoutValidation("X-MedLink-Event-Id", row.Id);
            req.Headers.TryAddWithoutValidation("Idempotency-Key", row.Id);
            req.Headers.TryAddWithoutValidation("X-MedLink-Event", row.Event);
            req.Headers.TryAddWithoutValidation("X-MedLink-Timestamp", ts);
            req.Headers.TryAddWithoutValidation("X-MedLink-Signature", MisSignature.Sign(_options.Secret!, ts, body));
            using var resp = await http.SendAsync(req, ct);
            var code = (int)resp.StatusCode;
            row.HttpStatus = code;
            if (resp.IsSuccessStatusCode) { row.Status = MisDeliveryStatuses.Delivered; row.DeliveredAt = now; row.LastError = null; row.NextAttemptAt = null; return; }
            Fail(row, code is 408 or 425 or 429 || code >= 500, $"МІС повернув помилку {code}", now);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            row.HttpStatus = null;
            Fail(row, true, ex is TaskCanceledException ? "МІС не відповів вчасно" : "МІС недоступний: " + (ex.Message.Length > 200 ? ex.Message[..200] : ex.Message), now);
        }
    }

    /// <summary>Захист від SSRF для адреси приймача МІС (як для вебхуків звітів). null — адресу дозволено.</summary>
    private async Task<string?> BlockedAsync(CancellationToken ct)
    {
        var url = _options.Url?.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            return "Адреса приймача МІС некоректна (MisDelivery:Url)";
        if (uri.Scheme == Uri.UriSchemeHttp && !_options.AllowHttp) return "Дозволено лише https (MisDelivery:AllowHttp)";
        if (!string.IsNullOrEmpty(uri.UserInfo)) return "Адреса приймача МІС не може містити логін або пароль";
        if (_options.AllowInternal) return null;
        if (!ReportWebhookGuard.TryValidateUrl(url, new ReportWebhookOptions { AllowHttp = true }, out _, out var error)) return error!.Replace("вебхука", "приймача МІС");
        try { await ReportWebhookGuard.ResolveAndCheckAsync(uri.Host, null, ct); }
        catch (WebhookBlockedException ex) { return ex.Message.Replace("вебхука", "приймача МІС"); }
        return null;
    }

    private void Fail(LabMisEventLog row, bool transient, string error, DateTime now)
    {
        if (row.Attempts < 1) row.Attempts = 1;
        row.LastError = error;
        if (transient && row.Attempts < Math.Max(1, _options.MaxAttempts)) { row.Status = MisDeliveryStatuses.Queued; row.NextAttemptAt = now + _options.RetryDelay(row.Attempts); }
        else { row.Status = MisDeliveryStatuses.Failed; row.NextAttemptAt = null; }
    }

    public static string BuildBody(LabMisEventLog row)
    {
        JsonNode? payload = null;
        if (!string.IsNullOrWhiteSpace(row.Payload)) { try { payload = JsonNode.Parse(row.Payload); } catch (JsonException) { payload = JsonValue.Create(row.Payload); } }
        return new JsonObject
        {
            ["id"] = row.Id, ["event"] = row.Event, ["orderId"] = row.OrderId, ["misReferralId"] = row.MisReferralId,
            ["occurredAt"] = DateTime.SpecifyKind(row.At, DateTimeKind.Utc).ToString("o"), ["payload"] = payload
        }.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
}

public sealed class MisDeliveryWorker : BackgroundService
{
    private readonly MisDeliveryEngine _engine;
    private readonly MisDeliveryOptions _options;
    private readonly IHostEnvironment _env;
    private readonly ILogger<MisDeliveryWorker> _log;

    public MisDeliveryWorker(MisDeliveryEngine engine, MisDeliveryOptions options, IHostEnvironment env, ILogger<MisDeliveryWorker> log)
    { _engine = engine; _options = options; _env = env; _log = log; }

    public static bool IsEnabled(MisDeliveryOptions o, IHostEnvironment env) => o.WorkerEnabled ?? !env.IsEnvironment("Testing");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!IsEnabled(_options, _env)) return;
        try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); } catch (OperationCanceledException) { return; }
        var interval = TimeSpan.FromSeconds(Math.Max(1, _options.PollIntervalSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await _engine.RunDueAsync(null, stoppingToken); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogError(ex, "Помилка проходу доставки подій у МІС"); }
            try { await Task.Delay(interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
