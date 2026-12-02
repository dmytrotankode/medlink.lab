// Підписки FHIR R4 (channel rest-hook) на готовність DiagnosticReport: створення клієнтом через /fhir/r4/Subscription, керування з екрана «Інтеграції».
using System.Text.Json;
using Hl7.Fhir.Model;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Task = System.Threading.Tasks.Task;

namespace MedLink.LIS.Api.Services.Fhir;

/// <summary>Розібраний критерій підписки: DiagnosticReport?status=…&amp;subject=…&amp;based-on=…</summary>
public sealed record FhirCriteria(List<string> Statuses, string? PatientId, List<string> RequestIds)
{
    public static readonly string[] AllowedStatuses = { "partial", "preliminary", "final", "corrected", "amended" };

    public static FhirCriteria Parse(string? criteria)
    {
        var text = (criteria ?? "").Trim();
        if (!text.StartsWith("DiagnosticReport", StringComparison.Ordinal))
            throw FhirException.Unprocessable("Підтримується лише критерій DiagnosticReport (напр. DiagnosticReport?status=final)", "Subscription.criteria");
        var rest = text["DiagnosticReport".Length..];
        if (rest.Length > 0 && rest[0] != '?') throw FhirException.Unprocessable("Некоректний критерій підписки", "Subscription.criteria");
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(rest);
        var statuses = new List<string>(); string? patient = null; var reqs = new List<string>();
        foreach (var (key, values) in query)
        {
            var all = values.SelectMany(v => v!.Split(',')).Select(v => v.Trim()).Where(v => v.Length > 0).ToList();
            switch (key)
            {
                case "status":
                    if (all.Any(s => !AllowedStatuses.Contains(s))) throw FhirException.Unprocessable("status у критерії: partial, preliminary, final, corrected, amended", "Subscription.criteria");
                    statuses.AddRange(all); break;
                case "subject" or "patient": patient = FhirReadService.ParseRef(all.FirstOrDefault() ?? "", "Patient"); break;
                case "based-on": reqs.AddRange(all.Select(v => FhirReadService.ParseRef(v, "ServiceRequest"))); break;
                case "category": if (all.Any(c => !c.EndsWith("LAB", StringComparison.OrdinalIgnoreCase))) throw FhirException.Unprocessable("category у критерії: LAB", "Subscription.criteria"); break;
                default: throw FhirException.Unprocessable($"Параметр «{key}» у критерії не підтримується (status, subject, patient, based-on, category)", "Subscription.criteria");
            }
        }
        return new FhirCriteria(statuses, patient, reqs);
    }

    /// <summary>Статус бланка відповідає критерію (preliminary ≈ partial, amended ≈ corrected). Без status — будь-яка видача.</summary>
    public bool Matches(string reportStatus) =>
        Statuses.Count == 0 || Statuses.Contains(reportStatus) || (reportStatus == "partial" && Statuses.Contains("preliminary")) || (reportStatus == "corrected" && Statuses.Contains("amended"));
}

public sealed class FhirSubscriptionService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly IntegrationHttp _http;

    public FhirSubscriptionService(LisDbContext db, IAuditService audit, IntegrationHttp http) { _db = db; _audit = audit; _http = http; }

    public static Subscription ToResource(LabFhirSubscription s)
    {
        var r = new Subscription
        {
            Id = s.Id, Meta = new Meta { LastUpdated = FhirMapper.Instant(s.ModifiedOn ?? s.CreatedOn), VersionId = "1" },
            Status = s.Status switch { FhirSubscriptionStatuses.Active => Subscription.SubscriptionStatus.Active, FhirSubscriptionStatuses.Error => Subscription.SubscriptionStatus.Error, FhirSubscriptionStatuses.Off => Subscription.SubscriptionStatus.Off, _ => Subscription.SubscriptionStatus.Requested },
            Criteria = s.Criteria, Reason = s.Reason ?? "Готовність результатів", Error = s.Error, End = FhirMapper.Instant(s.EndAt),
            Channel = new Subscription.ChannelComponent { Type = Subscription.SubscriptionChannelType.RestHook, Endpoint = s.Endpoint, Payload = s.Payload }
        };
        // значення заголовків (токени МІС) назовні не повертаються
        foreach (var h in JsonSerializer.Deserialize<List<string>>(s.HeadersJson) ?? new())
            r.Channel.HeaderElement.Add(new FhirString(h.Split(':', 2)[0].Trim() + ": ***"));
        return r;
    }

    private static List<string> Headers(Subscription s)
    {
        var list = s.Channel?.Header?.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()).ToList() ?? new();
        if (list.Count > 10) throw FhirException.Invalid("Не більше 10 заголовків каналу", "Subscription.channel.header");
        foreach (var h in list)
        {
            var parts = h.Split(':', 2);
            if (parts.Length != 2 || parts[0].Trim().Length == 0 || parts[0].Any(char.IsWhiteSpace)) throw FhirException.Invalid($"Заголовок «{h.Split(':')[0]}» має бути у форматі «Назва: значення»", "Subscription.channel.header");
            if (parts[0].Trim().ToLowerInvariant() is "host" or "content-length" or "content-type" or "transfer-encoding" or "connection")
                throw FhirException.Invalid($"Заголовок {parts[0].Trim()} задається ЛІС", "Subscription.channel.header");
        }
        if (JsonSerializer.Serialize(list).Length > 4000) throw FhirException.Invalid("Заголовки каналу задовгі", "Subscription.channel.header");
        return list;
    }

    public async Task<Subscription> CreateAsync(FhirCaller c, Subscription s, CancellationToken ct)
    {
        var issues = FhirJson.Validate(s);
        if (issues.Count > 0) throw FhirException.Invalid("Subscription не відповідає специфікації FHIR R4: " + string.Join("; ", issues.Take(5)));
        if (s.Channel?.Type != Subscription.SubscriptionChannelType.RestHook) throw FhirException.NotSupported("Підтримується лише канал rest-hook");
        FhirCriteria.Parse(s.Criteria);
        if ((s.Criteria ?? "").Length > 1024) throw FhirException.Invalid("Критерій задовгий", "Subscription.criteria");
        var endpoint = s.Channel.Endpoint?.Trim();
        if (endpoint is null or { Length: > 1024 }) throw FhirException.Invalid("Вкажіть адресу приймача (channel.endpoint)", "Subscription.channel.endpoint");
        var error = await _http.ValidateAsync(endpoint, ct);
        if (error != null) throw FhirException.Unprocessable("Адреса приймача недопустима: " + error, "Subscription.channel.endpoint");
        var payload = string.IsNullOrWhiteSpace(s.Channel.Payload) ? null : s.Channel.Payload.Trim();
        if (payload != null && payload is not ("application/fhir+json" or "application/json"))
            throw FhirException.NotSupported("channel.payload: application/fhir+json або порожньо (повідомлення без тіла)");
        var row = new LabFhirSubscription
        {
            ClientId = c.Client.Id, Criteria = s.Criteria!.Trim(), Reason = s.Reason is { Length: > 512 } ? s.Reason[..512] : s.Reason, Endpoint = endpoint, Payload = payload == null ? null : "application/fhir+json",
            HeadersJson = JsonSerializer.Serialize(Headers(s)), EndAt = s.End?.UtcDateTime, Status = FhirSubscriptionStatuses.Active, CursorAt = DateTime.UtcNow
        };
        _db.FhirSubscriptions.Add(row);
        _audit.Log("FHIR_SUBSCRIPTION_CREATE", "lab_fhir_subscription", row.Id, null, new { client = c.Client.Name, row.Criteria, endpointHost = new Uri(endpoint).Host });
        await _db.SaveChangesAsync(ct);
        return ToResource(row);
    }

    public async Task<Subscription?> ReadAsync(FhirCaller c, string id) =>
        await _db.FhirSubscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id && s.ClientId == c.Client.Id) is { } row ? ToResource(row) : null;

    public async Task<(List<Resource> Items, int Total)> SearchAsync(FhirCaller c, IQueryCollection query, FhirPage page)
    {
        var q = _db.FhirSubscriptions.AsNoTracking().Where(s => s.ClientId == c.Client.Id);
        if (query["status"].FirstOrDefault() is { Length: > 0 } st) { var list = st.Split(','); q = q.Where(s => list.Contains(s.Status)); }
        var total = await q.CountAsync();
        var rows = await q.OrderByDescending(s => s.CreatedOn).Skip(page.Skip).Take(page.Count).ToListAsync();
        return (rows.Select(r => (Resource)ToResource(r)).ToList(), total);
    }

    /// <summary>DELETE Subscription/{id}: підписка вимикається (журнал доставки зберігається).</summary>
    public async Task<bool> DeleteAsync(FhirCaller c, string id)
    {
        var row = await _db.FhirSubscriptions.FirstOrDefaultAsync(s => s.Id == id && s.ClientId == c.Client.Id);
        if (row == null) return false;
        row.Status = FhirSubscriptionStatuses.Off; row.ModifiedOn = DateTime.UtcNow;
        _audit.Log("FHIR_SUBSCRIPTION_OFF", "lab_fhir_subscription", row.Id, null, new { client = c.Client.Name });
        await _db.SaveChangesAsync();
        return true;
    }

    // ------------------------------------------------------------------ персонал

    public async Task<object> SetStatusAsync(string id, bool active)
    {
        var row = await _db.FhirSubscriptions.FirstOrDefaultAsync(s => s.Id == id) ?? throw NotFoundException.For("Підписка FHIR", id);
        if (active && !await _db.FhirClients.AnyAsync(c => c.Id == row.ClientId && c.IsActive)) throw new ConflictException("Клієнта підписки вимкнено");
        row.Status = active ? FhirSubscriptionStatuses.Active : FhirSubscriptionStatuses.Off;
        if (active) { row.Error = null; if (row.CursorAt < DateTime.UtcNow.AddDays(-1)) row.CursorAt = DateTime.UtcNow; }
        row.ModifiedOn = DateTime.UtcNow;
        _audit.Log(active ? "FHIR_SUBSCRIPTION_ON" : "FHIR_SUBSCRIPTION_OFF", "lab_fhir_subscription", row.Id, null, null);
        await _db.SaveChangesAsync();
        return new { row.Id, row.Status };
    }

    public async Task<List<object>> ListAsync()
    {
        var rows = await _db.FhirSubscriptions.AsNoTracking().OrderByDescending(s => s.CreatedOn).ToListAsync();
        var clientIds = rows.Select(r => r.ClientId).Distinct().ToList();
        var names = await _db.FhirClients.AsNoTracking().Where(c => clientIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name);
        var ids = rows.Select(r => r.Id).ToList();
        var pending = (await _db.FhirNotifications.AsNoTracking().Where(n => ids.Contains(n.SubscriptionId) && n.Status != FhirNotificationStatuses.Delivered)
            .GroupBy(n => new { n.SubscriptionId, n.Status }).Select(g => new { g.Key.SubscriptionId, g.Key.Status, N = g.Count() }).ToListAsync());
        return rows.Select(s => (object)new
        {
            s.Id, s.ClientId, clientName = names.GetValueOrDefault(s.ClientId), s.Criteria, s.Endpoint, s.Payload, s.Status, statusLabel = FhirSubscriptionStatuses.Label(s.Status), s.Error,
            s.CreatedOn, s.LastDeliveredAt, s.DeliveredCount, s.EndAt,
            queued = pending.Where(p => p.SubscriptionId == s.Id && p.Status == FhirNotificationStatuses.Queued).Sum(p => p.N),
            failed = pending.Where(p => p.SubscriptionId == s.Id && p.Status == FhirNotificationStatuses.Failed).Sum(p => p.N)
        }).ToList();
    }
}
