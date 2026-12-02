// Вебхуки подій ЛІС (підписки з екрана «Інтеграції», підпис HMAC-SHA256) і доставка повідомлень підписок FHIR: черга, повтори з паузою, журнал.
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Fhir;

public sealed class SaveWebhookRequest
{
    public string? Name { get; set; }
    public string? Url { get; set; }
    public List<string>? Events { get; set; }
    public bool? IsActive { get; set; }
}

public static class WebhookPayload
{
    private static readonly JsonSerializerOptions Options = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Тіло вебхука — той самий формат, що й для основного вебхука МІС (id, event, orderId, misReferralId, occurredAt, payload).</summary>
    public static string Build(string id, string ev, string? orderId, string? misReferralId, DateTime at, string? payload)
    {
        JsonNode? p = null;
        if (!string.IsNullOrWhiteSpace(payload)) { try { p = JsonNode.Parse(payload); } catch (JsonException) { p = JsonValue.Create(payload); } }
        return new JsonObject
        {
            ["id"] = id, ["event"] = ev, ["orderId"] = orderId, ["misReferralId"] = misReferralId,
            ["occurredAt"] = DateTime.SpecifyKind(at, DateTimeKind.Utc).ToString("o"), ["payload"] = p
        }.ToJsonString(Options);
    }

    public static List<KeyValuePair<string, string>> Headers(string secret, string id, string ev, string body, DateTime now)
    {
        var ts = new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)).ToUnixTimeSeconds().ToString();
        return new()
        {
            new("X-MedLink-Event-Id", id), new("Idempotency-Key", id), new("X-MedLink-Event", ev), new("X-MedLink-Timestamp", ts),
            new("X-MedLink-Signature", MisSignature.Sign(secret, ts, body))
        };
    }
}

/// <summary>Підписки на вебхуки подій і журнал доставки (персонал).</summary>
public sealed class WebhookService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly IntegrationHttp _http;
    private readonly IntegrationDeliveryEngine _engine;
    private readonly IServiceProvider _sp;

    public WebhookService(LisDbContext db, IAuditService audit, IntegrationHttp http, IntegrationDeliveryEngine engine, IServiceProvider sp) { _db = db; _audit = audit; _http = http; _engine = engine; _sp = sp; }

    public static object EventTypes() => WebhookEventTypes.All.Select(e => new { code = e, label = WebhookEventTypes.Label(e) }).ToList();

    private static List<string> Events(List<string>? events)
    {
        var list = (events ?? new()).Select(e => e.Trim().ToUpperInvariant()).Where(e => e.Length > 0).Distinct().ToList();
        if (list.Count == 0) throw ValidationException.Field("events", "Оберіть хоча б одну подію");
        var unknown = list.Where(e => !WebhookEventTypes.All.Contains(e)).ToList();
        if (unknown.Count > 0) throw ValidationException.Field("events", "Невідомі події: " + string.Join(", ", unknown));
        return list;
    }

    private async Task<string> UrlAsync(string? url)
    {
        var u = (url ?? "").Trim();
        if (u.Length is 0 or > 1024) throw ValidationException.Field("url", "Вкажіть адресу вебхука (https://…)");
        var error = await _http.ValidateAsync(u);
        if (error != null) throw ValidationException.Field("url", error);
        return u;
    }

    public async Task<object> CreateAsync(SaveWebhookRequest req)
    {
        var name = (req.Name ?? "").Trim();
        if (name.Length is 0 or > 256) throw ValidationException.Field("name", "Вкажіть назву (до 256 символів)");
        var secret = "whs_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var row = new LabWebhookSubscription
        {
            Name = name, Url = await UrlAsync(req.Url), EventsJson = JsonSerializer.Serialize(Events(req.Events)), Secret = secret, SecretHint = secret[^4..],
            IsActive = req.IsActive ?? true, CursorAt = DateTime.UtcNow
        };
        _db.WebhookSubscriptions.Add(row);
        _audit.Log("WEBHOOK_CREATE", "lab_webhook_subscription", row.Id, null, new { row.Name, host = new Uri(row.Url).Host, row.EventsJson });
        await _db.SaveChangesAsync();
        // секрет підпису показується один раз
        return new { row.Id, row.Name, row.Url, events = Events(req.Events), row.IsActive, secret, row.SecretHint };
    }

    public async Task<object> UpdateAsync(string id, SaveWebhookRequest req)
    {
        var row = await LoadAsync(id);
        if (req.Name != null) { var n = req.Name.Trim(); if (n.Length is 0 or > 256) throw ValidationException.Field("name", "Вкажіть назву (до 256 символів)"); row.Name = n; }
        if (req.Url != null) row.Url = await UrlAsync(req.Url);
        if (req.Events != null) row.EventsJson = JsonSerializer.Serialize(Events(req.Events));
        if (req.IsActive != null)
        {
            if (req.IsActive.Value && !row.IsActive) row.CursorAt = DateTime.UtcNow;   // після ввімкнення — лише нові події
            row.IsActive = req.IsActive.Value;
        }
        row.ModifiedOn = DateTime.UtcNow;
        _audit.Log("WEBHOOK_UPDATE", "lab_webhook_subscription", row.Id, null, new { row.Name, host = new Uri(row.Url).Host, row.EventsJson, row.IsActive });
        await _db.SaveChangesAsync();
        return Map(row);
    }

    public async Task<object> RotateSecretAsync(string id)
    {
        var row = await LoadAsync(id);
        var secret = "whs_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        row.Secret = secret; row.SecretHint = secret[^4..]; row.ModifiedOn = DateTime.UtcNow;
        _audit.Log("WEBHOOK_SECRET_ROTATE", "lab_webhook_subscription", row.Id, null, new { row.SecretHint });
        await _db.SaveChangesAsync();
        return new { row.Id, secret, row.SecretHint };
    }

    public async Task DeleteAsync(string id)
    {
        var row = await LoadAsync(id);
        row.RecordState = RecordStates.Deleted; row.IsActive = false; row.ModifiedOn = DateTime.UtcNow;
        _audit.Log("WEBHOOK_DELETE", "lab_webhook_subscription", row.Id, null, new { row.Name });
        await _db.SaveChangesAsync();
    }

    private async Task<LabWebhookSubscription> LoadAsync(string id) =>
        await _db.WebhookSubscriptions.FirstOrDefaultAsync(w => w.Id == id && w.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Вебхук", id);

    private static object Map(LabWebhookSubscription w) => new
    {
        w.Id, w.Name, w.Url, events = JsonSerializer.Deserialize<List<string>>(w.EventsJson) ?? new(), w.IsActive, w.SecretHint, w.CreatedOn, w.LastDeliveredAt, w.LastError
    };

    public async Task<List<object>> ListAsync() =>
        (await _db.WebhookSubscriptions.AsNoTracking().Where(w => w.RecordState != RecordStates.Deleted).OrderBy(w => w.Name).ToListAsync()).Select(Map).ToList();

    /// <summary>Тестова подія: доставляється одразу, результат — у відповіді та журналі доставки.</summary>
    public async Task<object> SendTestAsync(string id, CancellationToken ct)
    {
        var row = await LoadAsync(id);
        var d = new LabWebhookDelivery { SubscriptionId = row.Id, Event = WebhookEventTypes.Test, IsTest = true, EventAt = DateTime.UtcNow };
        d.EventId = d.Id;
        _db.WebhookDeliveries.Add(d);
        _audit.Log("WEBHOOK_TEST", "lab_webhook_subscription", row.Id, null, null);
        await _db.SaveChangesAsync(ct);
        await _engine.DeliverWebhookAsync(_db, d, row, DateTime.UtcNow, ct);
        await _db.SaveChangesAsync(ct);
        return DeliveryRow(d, row.Name);
    }

    private static object DeliveryRow(LabWebhookDelivery d, string? name) => new
    {
        d.Id, kind = "WEBHOOK", subscriptionId = d.SubscriptionId, subscriptionName = name, d.Event, eventLabel = WebhookEventTypes.Label(d.Event), d.OrderId, d.IsTest,
        at = d.EventAt, d.Status, d.Attempts, d.HttpStatus, d.LastError, d.DeliveredAt, d.NextAttemptAt
    };

    /// <summary>Журнал доставки: вебхуки подій і повідомлення підписок FHIR, найновіші першими.</summary>
    public async Task<List<object>> DeliveriesAsync(string? status, int limit)
    {
        limit = Math.Clamp(limit, 1, 500);
        var st = string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToUpperInvariant();
        var wq = _db.WebhookDeliveries.AsNoTracking().AsQueryable();
        var fq = _db.FhirNotifications.AsNoTracking().AsQueryable();
        if (st != null) { wq = wq.Where(d => d.Status == st); fq = fq.Where(n => n.Status == st); }
        var w = await wq.OrderByDescending(d => d.EventAt).Take(limit).ToListAsync();
        var f = await fq.OrderByDescending(n => n.CreatedOn).Take(limit).ToListAsync();
        var whNames = await _db.WebhookSubscriptions.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name);
        var subs = await _db.FhirSubscriptions.AsNoTracking().Select(s => new { s.Id, s.ClientId, s.Criteria }).ToListAsync();
        var clients = await _db.FhirClients.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name);
        var orderIds = w.Where(d => d.OrderId != null).Select(d => d.OrderId!).Concat(f.Select(n => n.OrderId)).Distinct().ToList();
        var numbers = await _db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.OrderNumber);
        var rows = w.Select(d => (At: d.EventAt, Row: (object)new
        {
            d.Id, kind = "WEBHOOK", subscriptionId = d.SubscriptionId, subscriptionName = whNames.GetValueOrDefault(d.SubscriptionId), d.Event, eventLabel = WebhookEventTypes.Label(d.Event),
            d.OrderId, orderNumber = d.OrderId != null ? numbers.GetValueOrDefault(d.OrderId) : null, d.IsTest, at = d.EventAt, d.Status, d.Attempts, d.HttpStatus, d.LastError, d.DeliveredAt, d.NextAttemptAt
        })).Concat(f.Select(n =>
        {
            var s = subs.FirstOrDefault(x => x.Id == n.SubscriptionId);
            return (At: n.CreatedOn, Row: (object)new
            {
                n.Id, kind = "FHIR", subscriptionId = n.SubscriptionId, subscriptionName = s == null ? null : clients.GetValueOrDefault(s.ClientId), @event = "DiagnosticReport", eventLabel = "Бланк: " + n.ReportStatus,
                n.OrderId, orderNumber = numbers.GetValueOrDefault(n.OrderId), isTest = n.EventKey == "test", at = n.CreatedOn, n.Status, n.Attempts, n.HttpStatus, n.LastError, n.DeliveredAt, n.NextAttemptAt
            });
        }));
        return rows.OrderByDescending(r => r.At).Take(limit).Select(r => r.Row).ToList();
    }

    /// <summary>Повтор доставки (помилка або очікування): ставиться в чергу й надсилається одразу.</summary>
    public async Task<object> RetryAsync(string kind, string id, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (string.Equals(kind, "FHIR", StringComparison.OrdinalIgnoreCase))
        {
            var n = await _db.FhirNotifications.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFoundException.For("Повідомлення підписки", id);
            if (n.Status == FhirNotificationStatuses.Delivered) throw new ConflictException("Повідомлення вже доставлено");
            n.Status = FhirNotificationStatuses.Queued; n.NextAttemptAt = now; n.Attempts = 0;
            _audit.Log("FHIR_NOTIFICATION_RETRY", "lab_fhir_notification", n.Id, null, null);
            await _db.SaveChangesAsync(ct);
            await _engine.DeliverFhirAsync(_db, n, now, ct, _sp);
            await _db.SaveChangesAsync(ct);
            return new { n.Id, n.Status, n.HttpStatus, n.LastError };
        }
        var d = await _db.WebhookDeliveries.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFoundException.For("Доставка вебхука", id);
        if (d.Status == FhirNotificationStatuses.Delivered) throw new ConflictException("Подію вже доставлено");
        var sub = await LoadAsync(d.SubscriptionId);
        d.Status = FhirNotificationStatuses.Queued; d.NextAttemptAt = now; d.Attempts = 0;
        _audit.Log("WEBHOOK_RETRY", "lab_webhook_delivery", d.Id, null, null);
        await _db.SaveChangesAsync(ct);
        await _engine.DeliverWebhookAsync(_db, d, sub, now, ct);
        await _db.SaveChangesAsync(ct);
        return new { d.Id, d.Status, d.HttpStatus, d.LastError };
    }

    /// <summary>Тестове повідомлення підписці FHIR: POST на адресу приймача без тіла (як ping у R4).</summary>
    public async Task<object> SendFhirTestAsync(string subscriptionId, CancellationToken ct)
    {
        var s = await _db.FhirSubscriptions.FirstOrDefaultAsync(x => x.Id == subscriptionId, ct) ?? throw NotFoundException.For("Підписка FHIR", subscriptionId);
        var n = new LabFhirNotification { SubscriptionId = s.Id, OrderId = "", EventKey = "test", ReportStatus = "test", Status = FhirNotificationStatuses.Queued };
        n.EventKey = "test:" + n.Id;
        _db.FhirNotifications.Add(n);
        await _db.SaveChangesAsync(ct);
        await _engine.DeliverFhirAsync(_db, n, DateTime.UtcNow, ct, _sp);
        await _db.SaveChangesAsync(ct);
        return new { n.Id, n.Status, n.HttpStatus, n.LastError };
    }
}

/// <summary>Прохід доставки по організаціях: нові події → черга вебхуків; видані бланки → черга підписок FHIR; відправка належних.</summary>
public sealed class IntegrationDeliveryEngine
{
    private readonly IServiceScopeFactory _scopes;
    private readonly FhirOptions _options;
    private readonly ILogger<IntegrationDeliveryEngine> _log;

    public IntegrationDeliveryEngine(IServiceScopeFactory scopes, FhirOptions options, ILogger<IntegrationDeliveryEngine> log) { _scopes = scopes; _options = options; _log = log; }

    public async Task<int> RunDueAsync(DateTime? now = null, CancellationToken ct = default, string? onlyTenantId = null)
    {
        var t = now ?? DateTime.UtcNow;
        List<string> tenants;
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            tenants = onlyTenantId != null ? new() { onlyTenantId } : await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Select(x => x.Id).ToListAsync(ct), ct);
        }
        return await Tenancy.TenantPass.SumAsync(tenants, _log, "доставка інтеграцій (вебхуки, FHIR)", id => RunTenantAsync(id, t, ct), onlyTenantId == null, ct);
    }

    private async Task<int> RunTenantAsync(string tenantId, DateTime now, CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () =>
        {
            if (!await db.WebhookSubscriptions.AnyAsync(w => w.IsActive && w.RecordState != RecordStates.Deleted, ct)
                && !await db.FhirSubscriptions.AnyAsync(s => s.Status == FhirSubscriptionStatuses.Active || s.Status == FhirSubscriptionStatuses.Error, ct)
                && !await db.WebhookDeliveries.AnyAsync(d => d.Status == FhirNotificationStatuses.Queued, ct)
                && !await db.FhirNotifications.AnyAsync(n => n.Status == FhirNotificationStatuses.Queued, ct)) return 0;
            await ScanWebhooksAsync(db, now, ct);
            await ScanFhirAsync(db, scope.ServiceProvider, now, ct);
            await db.SaveChangesAsync(ct);
            var sent = 0;
            foreach (var d in await db.WebhookDeliveries.Where(d => d.Status == FhirNotificationStatuses.Queued && (d.NextAttemptAt == null || d.NextAttemptAt <= now)).OrderBy(d => d.EventAt).Take(100).ToListAsync(ct))
            {
                var sub = await db.WebhookSubscriptions.FirstOrDefaultAsync(w => w.Id == d.SubscriptionId, ct);
                if (sub == null || !sub.IsActive || sub.RecordState == RecordStates.Deleted) { d.Status = FhirNotificationStatuses.Failed; d.LastError = "Підписку вимкнено"; continue; }
                await DeliverWebhookAsync(db, d, sub, now, ct); sent++;
                await db.SaveChangesAsync(ct);
            }
            foreach (var n in await db.FhirNotifications.Where(n => n.Status == FhirNotificationStatuses.Queued && (n.NextAttemptAt == null || n.NextAttemptAt <= now)).OrderBy(n => n.CreatedOn).Take(100).ToListAsync(ct))
            {
                await DeliverFhirAsync(db, n, now, ct, scope.ServiceProvider); sent++;
                await db.SaveChangesAsync(ct);
            }
            return sent;
        }, ct);
    }

    private static async Task ScanWebhooksAsync(LisDbContext db, DateTime now, CancellationToken ct)
    {
        foreach (var sub in await db.WebhookSubscriptions.Where(w => w.IsActive && w.RecordState != RecordStates.Deleted).ToListAsync(ct))
        {
            var events = JsonSerializer.Deserialize<List<string>>(sub.EventsJson) ?? new();
            var rows = await db.MisEvents.AsNoTracking().Where(e => e.At > sub.CursorAt && e.At <= now && events.Contains(e.Event)).OrderBy(e => e.At).Take(500)
                .Select(e => new { e.Id, e.Event, e.OrderId, e.At }).ToListAsync(ct);
            var ids = rows.Select(r => r.Id).ToList();
            var existing = (await db.WebhookDeliveries.AsNoTracking().Where(d => d.SubscriptionId == sub.Id && ids.Contains(d.EventId)).Select(d => d.EventId).ToListAsync(ct)).ToHashSet();
            foreach (var r in rows.Where(r => !existing.Contains(r.Id)))
                db.WebhookDeliveries.Add(new LabWebhookDelivery { SubscriptionId = sub.Id, EventId = r.Id, Event = r.Event, OrderId = r.OrderId, EventAt = r.At });
            sub.CursorAt = rows.Count == 500 ? rows[^1].At : now;
        }
    }

    private static async Task ScanFhirAsync(LisDbContext db, IServiceProvider sp, DateTime now, CancellationToken ct)
    {
        var subs = await db.FhirSubscriptions.Where(s => s.Status == FhirSubscriptionStatuses.Active || s.Status == FhirSubscriptionStatuses.Error).ToListAsync(ct);
        foreach (var sub in subs)
        {
            if (sub.EndAt != null && sub.EndAt <= now) { sub.Status = FhirSubscriptionStatuses.Off; continue; }
            var client = await db.FhirClients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == sub.ClientId, ct);
            if (client == null || !client.IsActive) { sub.Status = FhirSubscriptionStatuses.Off; continue; }
            FhirCriteria criteria;
            try { criteria = FhirCriteria.Parse(sub.Criteria); } catch (FhirException ex) { sub.Status = FhirSubscriptionStatuses.Error; sub.Error = ex.Message; continue; }
            var read = sp.GetRequiredService<FhirReadService>();
            var caller = new FhirCaller(new LabPartnerAccess(), client);
            var from = sub.CursorAt;
            var q = read.Orders(caller).AsNoTracking().Where(o => o.Tests.Any(t => t.ReleasedAt > from && t.ReleasedAt <= now));
            if (criteria.PatientId != null) q = q.Where(o => o.PatientId == criteria.PatientId);
            if (criteria.RequestIds.Count > 0) q = q.Where(o => db.FhirServiceRequests.Any(s => criteria.RequestIds.Contains(s.Id) && s.OrderId == o.Id)
                                                 || (caller.SeesAll && criteria.RequestIds.Contains(o.Id) && !db.FhirServiceRequests.Any(s => s.OrderId == o.Id)));
            var orders = await q.Include(o => o.Tests).ThenInclude(t => t.Test).Include(o => o.Tests).ThenInclude(t => t.Profile).Include(o => o.Tests).ThenInclude(t => t.Result)
                .AsSplitQuery().Take(500).ToListAsync(ct);
            foreach (var o in orders)
            {
                var status = FhirMapper.StatusCode(FhirMapper.ReportStatus(o));
                if (status is "registered" or "cancelled" || !criteria.Matches(status)) continue;
                var last = o.Tests.Where(FhirMapper.Visible).Max(t => t.ReleasedAt!.Value);
                var key = $"{status}:{last.Ticks}";
                if (await db.FhirNotifications.AnyAsync(n => n.SubscriptionId == sub.Id && n.OrderId == o.Id && n.EventKey == key, ct)) continue;
                db.FhirNotifications.Add(new LabFhirNotification { SubscriptionId = sub.Id, OrderId = o.Id, EventKey = key, ReportStatus = status });
            }
            sub.CursorAt = now;
        }
    }

    private void Fail(ref string status, ref int attempts, ref DateTime? next, IntegrationHttpResult r, DateTime now)
    {
        if (attempts < 1) attempts = 1;
        if (IntegrationHttp.Transient(r) && attempts < Math.Max(1, _options.MaxAttempts)) { status = FhirNotificationStatuses.Queued; next = now + _options.RetryDelay(attempts); }
        else { status = FhirNotificationStatuses.Failed; next = null; }
    }

    public async Task DeliverWebhookAsync(LisDbContext db, LabWebhookDelivery d, LabWebhookSubscription sub, DateTime now, CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var http = scope.ServiceProvider.GetRequiredService<IntegrationHttp>();
        string body;
        if (d.IsTest) body = WebhookPayload.Build(d.Id, WebhookEventTypes.Test, null, null, d.EventAt, JsonSerializer.Serialize(new { message = "Тестова подія ЛІС MedLink", subscription = sub.Name }));
        else
        {
            var ev = await db.MisEvents.AsNoTracking().FirstOrDefaultAsync(e => e.Id == d.EventId, ct);
            if (ev == null) { d.Status = FhirNotificationStatuses.Failed; d.LastError = "Подію не знайдено"; return; }
            body = WebhookPayload.Build(ev.Id, ev.Event, ev.OrderId, ev.MisReferralId, ev.At, ev.Payload);
        }
        d.Attempts++;
        var r = await http.SendAsync(HttpMethod.Post, sub.Url, body, "application/json", WebhookPayload.Headers(sub.Secret, d.EventId, d.Event, body, now), ct);
        d.HttpStatus = r.Status > 0 ? r.Status : null;
        d.ModifiedOn = now;
        if (r.Error == null) { d.Status = FhirNotificationStatuses.Delivered; d.DeliveredAt = now; d.LastError = null; d.NextAttemptAt = null; sub.LastDeliveredAt = now; sub.LastError = null; return; }
        d.LastError = r.Error.Length > 500 ? r.Error[..500] : r.Error;
        string status = d.Status; int attempts = d.Attempts; DateTime? next = d.NextAttemptAt;
        Fail(ref status, ref attempts, ref next, r, now);
        d.Status = status; d.NextAttemptAt = next;
        sub.LastError = d.LastError;
    }

    /// <summary>Повідомлення підписки FHIR R4 rest-hook: без payload — POST на endpoint без тіла; з payload — PUT [endpoint]/DiagnosticReport/[id] з ресурсом.</summary>
    public async Task DeliverFhirAsync(LisDbContext db, LabFhirNotification n, DateTime now, CancellationToken ct, IServiceProvider? sp = null)
    {
        using var scope = _scopes.CreateScope();
        var services = sp ?? scope.ServiceProvider;
        var http = scope.ServiceProvider.GetRequiredService<IntegrationHttp>();
        var sub = await db.FhirSubscriptions.FirstOrDefaultAsync(s => s.Id == n.SubscriptionId, ct);
        if (sub == null || sub.Status == FhirSubscriptionStatuses.Off) { n.Status = FhirNotificationStatuses.Failed; n.LastError = "Підписку вимкнено"; return; }
        var headers = new List<KeyValuePair<string, string>> { new("X-MedLink-Subscription", sub.Id), new("X-MedLink-Notification-Id", n.Id) };
        foreach (var h in JsonSerializer.Deserialize<List<string>>(sub.HeadersJson) ?? new())
        {
            var parts = h.Split(':', 2);
            if (parts.Length == 2) headers.Add(new(parts[0].Trim(), parts[1].Trim()));
        }
        var isTest = n.EventKey.StartsWith("test", StringComparison.Ordinal);
        string url = sub.Endpoint; string? body = null; var method = HttpMethod.Post;
        if (!isTest && sub.Payload != null)
        {
            var client = await db.FhirClients.AsNoTracking().FirstAsync(c => c.Id == sub.ClientId, ct);
            var read = services.GetRequiredService<FhirReadService>();
            var baseUrl = services.GetRequiredService<FhirBaseUrl>().Resolve(null);
            var report = await read.DiagnosticReportAsync(new FhirCaller(new LabPartnerAccess(), client), n.OrderId, baseUrl);
            if (report == null) { n.Status = FhirNotificationStatuses.Failed; n.LastError = "Бланк недоступний клієнту"; return; }
            body = FhirJson.Serialize(report);
            url = sub.Endpoint.TrimEnd('/') + "/DiagnosticReport/" + n.OrderId;
            method = HttpMethod.Put;
        }
        n.Attempts++;
        var r = await http.SendAsync(method, url, body, body == null ? null : FhirJson.ContentType, headers, ct);
        n.HttpStatus = r.Status > 0 ? r.Status : null;
        n.ModifiedOn = now;
        if (r.Error == null)
        {
            n.Status = FhirNotificationStatuses.Delivered; n.DeliveredAt = now; n.LastError = null; n.NextAttemptAt = null;
            sub.LastDeliveredAt = now; if (!isTest) sub.DeliveredCount++;
            if (sub.Status == FhirSubscriptionStatuses.Error) { sub.Status = FhirSubscriptionStatuses.Active; sub.Error = null; }
            return;
        }
        n.LastError = r.Error.Length > 500 ? r.Error[..500] : r.Error;
        string status = n.Status; int attempts = n.Attempts; DateTime? next = n.NextAttemptAt;
        Fail(ref status, ref attempts, ref next, r, now);
        n.Status = status; n.NextAttemptAt = next;
        if (status == FhirNotificationStatuses.Failed && !isTest) { sub.Status = FhirSubscriptionStatuses.Error; sub.Error = n.LastError; }
    }
}

public sealed class IntegrationDeliveryWorker : BackgroundService
{
    private readonly IntegrationDeliveryEngine _engine;
    private readonly FhirOptions _options;
    private readonly IHostEnvironment _env;
    private readonly ILogger<IntegrationDeliveryWorker> _log;

    public IntegrationDeliveryWorker(IntegrationDeliveryEngine engine, FhirOptions options, IHostEnvironment env, ILogger<IntegrationDeliveryWorker> log)
    { _engine = engine; _options = options; _env = env; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!(_options.WorkerEnabled ?? !_env.IsEnvironment("Testing"))) return;
        try { await Task.Delay(TimeSpan.FromSeconds(7), stoppingToken); } catch (OperationCanceledException) { return; }
        var interval = TimeSpan.FromSeconds(Math.Max(2, _options.PollIntervalSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await _engine.RunDueAsync(null, stoppingToken); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogError(ex, "Помилка проходу доставки інтеграцій"); }
            try { await Task.Delay(interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
