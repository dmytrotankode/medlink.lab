// Доступ до FHIR-інтерфейсу: клієнти інтеграції та їхні ключі (lab_partner_access, kind = FHIR), автентифікація, журнал звернень.
using System.Security.Cryptography;
using System.Text.Json;
using Hl7.Fhir.Model;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Task = System.Threading.Tasks.Task;

namespace MedLink.LIS.Api.Services.Fhir;

/// <summary>Автентифікований виклик FHIR: ключ і клієнт інтеграції.</summary>
public sealed record FhirCaller(LabPartnerAccess Key, LabFhirClient Client)
{
    public bool SeesAll => Client.Scope == FhirClientScopes.All;
}

public sealed class CreateFhirClientRequest
{
    public string? Name { get; set; }
    /// <summary>OWN | ALL.</summary>
    public string? Scope { get; set; }
    public string? PayerId { get; set; }
    public int? Days { get; set; }
}

public sealed class UpdateFhirClientRequest
{
    public string? Name { get; set; }
    public string? Scope { get; set; }
    public string? PayerId { get; set; }
}

public sealed class RotateFhirKeyRequest
{
    public int? GraceHours { get; set; }
    public int? Days { get; set; }
}

public sealed class FhirAccessService
{
    public const string Header = "X-MedLink-Fhir-Key";
    public const string KeyPrefix = "mlf_";
    public const int DefaultDays = 365;
    public const string ActionCall = "FHIR_CALL", ActionDenied = "FHIR_DENIED";

    private readonly LisDbContext _db;
    private readonly ICurrentEmployee _current;
    private readonly IAuditService _audit;

    public FhirAccessService(LisDbContext db, ICurrentEmployee current, IAuditService audit) { _db = db; _current = current; _audit = audit; }

    public static FhirException KeyRequired() =>
        new(401, OperationOutcome.IssueType.Login, "Потрібен ключ інтеграції: передайте його в заголовку Authorization: Bearer <ключ> або X-MedLink-Fhir-Key");

    public static FhirException KeyInvalid() =>
        new(401, OperationOutcome.IssueType.Security, "Ключ інтеграції недійсний, відкликаний або його строк дії минув. Зверніться до лабораторії за новим ключем");

    /// <summary>Ключ із заголовка Authorization: Bearer або X-MedLink-Fhir-Key.</summary>
    public static string? ExtractKey(HttpRequest request)
    {
        var auth = request.Headers.Authorization.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return auth[7..].Trim();
        var key = request.Headers[Header].FirstOrDefault();
        return string.IsNullOrWhiteSpace(key) ? null : key.Trim();
    }

    public static Task<(string TenantId, string KeyId)?> TenantOfKeyAsync(LisDbContext db, string key, CancellationToken ct)
    {
        var hash = PartnerPortalService.Hash(key);
        return db.RunAsPartnerKeyHashAsync(hash, async () =>
        {
            var row = await db.PartnerAccesses.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.KeyHash == hash && a.RecordState != RecordStates.Deleted && a.Kind == PartnerKinds.Fhir)
                .Select(a => new { a.TenantId, a.Id }).FirstOrDefaultAsync(ct);
            return row == null ? ((string, string)?)null : (row.TenantId, row.Id);
        }, ct);
    }

    /// <summary>Перевірка ключа в межах організації: ключ дійсний, клієнт активний. Оновлює час останнього використання.</summary>
    public async Task<FhirCaller> AuthenticateAsync(string key)
    {
        var hash = PartnerPortalService.Hash(key);
        var a = await _db.PartnerAccesses.FirstOrDefaultAsync(x => x.KeyHash == hash && x.RecordState != RecordStates.Deleted && x.Kind == PartnerKinds.Fhir);
        var now = DateTime.UtcNow;
        if (a == null || a.RevokedAt != null || a.ExpiresAt <= now) throw KeyInvalid();
        var client = await _db.FhirClients.FirstOrDefaultAsync(c => c.Id == a.SubjectId && c.RecordState != RecordStates.Deleted);
        if (client == null || !client.IsActive) throw KeyInvalid();
        if (a.LastUsedAt == null || (now - a.LastUsedAt.Value).TotalMinutes >= 1) { a.LastUsedAt = now; await _db.SaveChangesAsync(); }
        return new FhirCaller(a, client);
    }

    /// <summary>Запис журналу звернення: клієнт, метод, шлях без query-рядка, код відповіді. Без ПІБ і значень.</summary>
    public async Task AuditCallAsync(string keyId, string clientId, string? clientName, string action, string method, string path, int status, string? note = null)
    {
        _db.AuditLog.Add(new LabAuditLog
        {
            UserId = "fhir:" + keyId, UserName = clientName, Action = action, Entity = "lab_fhir_client", EntityId = clientId, At = DateTime.UtcNow, Ip = _current.Ip,
            AfterJson = JsonSerializer.Serialize(new { method, path, status }), Comment = note is { Length: > 500 } ? note[..500] : note
        });
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ клієнти та ключі (персонал)

    private static string NewKey() => KeyPrefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string NormalizeScope(string? scope)
    {
        var s = (scope ?? FhirClientScopes.Own).Trim().ToUpperInvariant();
        if (s is not (FhirClientScopes.Own or FhirClientScopes.All)) throw ValidationException.Field("scope", "Область даних: OWN (лише власні замовлення) або ALL (усі замовлення лабораторії)");
        return s;
    }

    private async Task<string?> PayerAsync(string? payerId)
    {
        if (string.IsNullOrWhiteSpace(payerId)) return null;
        var key = payerId.Trim();
        return await _db.Payers.AsNoTracking().Where(p => (p.Id == key || p.Code == key) && p.RecordState != RecordStates.Deleted).Select(p => p.Id).FirstOrDefaultAsync()
               ?? throw ValidationException.Field("payerId", "Платника не знайдено");
    }

    public async Task<object> CreateClientAsync(CreateFhirClientRequest req)
    {
        var name = (req.Name ?? "").Trim();
        if (name.Length == 0) throw ValidationException.Field("name", "Вкажіть назву системи (напр. «МІС клініки»)");
        if (name.Length > 256) throw ValidationException.Field("name", "Назва — до 256 символів");
        var days = req.Days ?? DefaultDays;
        if (days is < 1 or > 730) throw ValidationException.Field("days", "Строк дії ключа: від 1 до 730 діб");
        var client = new LabFhirClient { Name = name, Scope = NormalizeScope(req.Scope), PayerId = await PayerAsync(req.PayerId), CreatedById = NullIfEmpty(_current.EmployeeId) };
        _db.FhirClients.Add(client);
        _audit.Log("FHIR_CLIENT_CREATE", "lab_fhir_client", client.Id, null, new { client.Name, client.Scope, client.PayerId });
        var issued = await IssueKeyAsync(client, days, "FHIR_KEY_ISSUE");
        return new { id = client.Id, client.Name, client.Scope, client.PayerId, key = issued.Key, keyId = issued.Id, keyHint = issued.Hint, expiresAt = issued.ExpiresAt };
    }

    private async Task<(string Id, string Key, string Hint, DateTime ExpiresAt)> IssueKeyAsync(LabFhirClient client, int days, string auditAction)
    {
        var key = NewKey();
        var a = new LabPartnerAccess
        {
            Kind = PartnerKinds.Fhir, SubjectId = client.Id, SubjectName = client.Name, IssuedTo = client.Name,
            KeyHash = PartnerPortalService.Hash(key), KeyHint = key[^4..], ExpiresAt = DateTime.UtcNow.Date.AddDays(days + 1), IssuedById = NullIfEmpty(_current.EmployeeId)
        };
        _db.PartnerAccesses.Add(a);
        _audit.Log(auditAction, "lab_partner_access", a.Id, null, new { a.Kind, clientId = client.Id, a.SubjectName, a.ExpiresAt, a.KeyHint });
        await _db.SaveChangesAsync();
        // ключ показується один раз — у БД лише SHA-256
        return (a.Id, key, a.KeyHint, a.ExpiresAt);
    }

    private async Task<LabFhirClient> LoadClientAsync(string id) =>
        await _db.FhirClients.FirstOrDefaultAsync(c => c.Id == id && c.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Клієнт FHIR-інтеграції", id);

    public async Task<object> UpdateClientAsync(string id, UpdateFhirClientRequest req)
    {
        var c = await LoadClientAsync(id);
        var before = new { c.Name, c.Scope, c.PayerId };
        if (req.Name != null)
        {
            var name = req.Name.Trim();
            if (name.Length is 0 or > 256) throw ValidationException.Field("name", "Вкажіть назву системи (до 256 символів)");
            c.Name = name;
        }
        if (req.Scope != null) c.Scope = NormalizeScope(req.Scope);
        if (req.PayerId != null) c.PayerId = await PayerAsync(req.PayerId);
        c.ModifiedOn = DateTime.UtcNow;
        _audit.Log("FHIR_CLIENT_UPDATE", "lab_fhir_client", c.Id, before, new { c.Name, c.Scope, c.PayerId });
        await _db.SaveChangesAsync();
        return new { c.Id, c.Name, c.Scope, c.PayerId };
    }

    /// <summary>Новий ключ клієнта; попередній діє ще graceHours годин (0 — відкликається одразу).</summary>
    public async Task<object> RotateKeyAsync(string clientId, RotateFhirKeyRequest? req)
    {
        var c = await LoadClientAsync(clientId);
        if (!c.IsActive) throw new ConflictException("Клієнта вимкнено — увімкніть його або створіть нового") { Code = "FHIR_CLIENT_DISABLED" };
        var grace = req?.GraceHours ?? 24;
        if (grace is < 0 or > 168) throw ValidationException.Field("graceHours", "Перехідний період: від 0 до 168 годин");
        var days = req?.Days ?? DefaultDays;
        if (days is < 1 or > 730) throw ValidationException.Field("days", "Строк дії ключа: від 1 до 730 діб");
        var now = DateTime.UtcNow;
        foreach (var old in await _db.PartnerAccesses.Where(a => a.Kind == PartnerKinds.Fhir && a.SubjectId == c.Id && a.RevokedAt == null && a.ExpiresAt > now).ToListAsync())
        {
            if (grace == 0) { old.RevokedAt = now; old.RevokedById = NullIfEmpty(_current.EmployeeId); }
            else if (old.ExpiresAt > now.AddHours(grace)) old.ExpiresAt = now.AddHours(grace);
            old.ModifiedOn = now;
        }
        var issued = await IssueKeyAsync(c, days, "FHIR_KEY_ROTATE");
        return new { id = c.Id, key = issued.Key, keyId = issued.Id, keyHint = issued.Hint, expiresAt = issued.ExpiresAt, graceHours = grace };
    }

    /// <summary>Вимкнути клієнта: усі ключі відкликаються, підписки вимикаються.</summary>
    public async Task<object> DisableClientAsync(string clientId)
    {
        var c = await LoadClientAsync(clientId);
        var now = DateTime.UtcNow;
        c.IsActive = false; c.ModifiedOn = now;
        foreach (var k in await _db.PartnerAccesses.Where(a => a.Kind == PartnerKinds.Fhir && a.SubjectId == c.Id && a.RevokedAt == null).ToListAsync())
        { k.RevokedAt = now; k.RevokedById = NullIfEmpty(_current.EmployeeId); k.ModifiedOn = now; }
        foreach (var s in await _db.FhirSubscriptions.Where(s => s.ClientId == c.Id && s.Status != FhirSubscriptionStatuses.Off).ToListAsync())
        { s.Status = FhirSubscriptionStatuses.Off; s.ModifiedOn = now; }
        _audit.Log("FHIR_CLIENT_DISABLE", "lab_fhir_client", c.Id, null, new { c.Name });
        await _db.SaveChangesAsync();
        return new { c.Id, c.IsActive };
    }

    public async Task<List<object>> ClientsAsync()
    {
        var now = DateTime.UtcNow;
        var clients = await _db.FhirClients.AsNoTracking().Where(c => c.RecordState != RecordStates.Deleted).OrderByDescending(c => c.IsActive).ThenBy(c => c.Name).ToListAsync();
        var ids = clients.Select(c => c.Id).ToList();
        var keys = await _db.PartnerAccesses.AsNoTracking().Where(a => a.Kind == PartnerKinds.Fhir && ids.Contains(a.SubjectId) && a.RecordState != RecordStates.Deleted)
            .OrderByDescending(a => a.CreatedOn).ToListAsync();
        var payerIds = clients.Where(c => c.PayerId != null).Select(c => c.PayerId!).Distinct().ToList();
        var payers = await _db.Payers.AsNoTracking().Where(p => payerIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name);
        var orders = (await _db.FhirServiceRequests.AsNoTracking().Where(s => ids.Contains(s.ClientId)).GroupBy(s => s.ClientId)
            .Select(g => new { g.Key, N = g.Select(x => x.OrderId).Distinct().Count() }).ToListAsync()).ToDictionary(x => x.Key, x => x.N);
        return clients.Select(c =>
        {
            var own = keys.Where(k => k.SubjectId == c.Id).ToList();
            var active = own.Where(k => k.RevokedAt == null && k.ExpiresAt > now).ToList();
            return (object)new
            {
                c.Id, c.Name, c.Scope, scopeLabel = FhirClientScopes.Label(c.Scope), c.PayerId, payerName = c.PayerId != null && payers.TryGetValue(c.PayerId, out var pn) ? pn : null,
                c.IsActive, c.CreatedOn, ordersCount = orders.GetValueOrDefault(c.Id),
                lastUsedAt = own.Max(k => k.LastUsedAt),
                keys = active.Select(k => new { k.Id, k.KeyHint, k.CreatedOn, k.ExpiresAt, k.LastUsedAt })
            };
        }).ToList();
    }

    /// <summary>Останні звернення до FHIR-інтерфейсу (журнал аудиту FHIR_CALL / FHIR_DENIED).</summary>
    public async Task<List<object>> CallsAsync(int limit)
    {
        limit = Math.Clamp(limit, 1, 500);
        var rows = await _db.AuditLog.AsNoTracking().Where(a => a.Action == ActionCall || a.Action == ActionDenied).OrderByDescending(a => a.At).Take(limit).ToListAsync();
        return rows.Select(a =>
        {
            string? method = null, path = null; int? status = null;
            try
            {
                using var doc = JsonDocument.Parse(a.AfterJson ?? "{}");
                if (doc.RootElement.TryGetProperty("method", out var m)) method = m.GetString();
                if (doc.RootElement.TryGetProperty("path", out var p)) path = p.GetString();
                if (doc.RootElement.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.Number) status = s.GetInt32();
            }
            catch (JsonException) { }
            return (object)new { a.Id, a.At, clientId = a.EntityId, clientName = a.UserName, method, path, status, denied = a.Action == ActionDenied, note = a.Comment };
        }).ToList();
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
