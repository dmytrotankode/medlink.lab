// Офлайн-пункт забору (FR-TND-006, поверх FR-TL-023): PWA накопичує реєстрації (замовлення з резервними штрихкодами) в офлайн-черзі браузера
// і синхронізує їх пакетом. Кожна подія має client_id: повтор не дублює замовлення (ідемпотентність). Конфлікти (направлення вже використано,
// штрихкод зайнято, невідповідність ідентифікації пацієнта) не губляться: рядок журналу зберігає запит і потрапляє на екран звірки,
// де оператор виправляє дані й повторює реєстрацію (resolve) або закриває конфлікт з поясненням.
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class OfflineSyncItem
{
    public string ClientId { get; set; } = "";
    public CreateOrderRequest? Order { get; set; }
}

public sealed class OfflineSyncRequest
{
    public string? DeviceId { get; set; }
    public List<OfflineSyncItem> Items { get; set; } = new();
}

public sealed class OfflineSyncResolveRequest
{
    /// <summary>RETRY — виправлений запит реєструється повторно; DISMISS — конфлікт закривається без реєстрації (потрібне пояснення).</summary>
    public string Action { get; set; } = "RETRY";
    public CreateOrderRequest? Order { get; set; }
    public string? Note { get; set; }
}

public sealed record OfflineSyncOutcome(string ClientId, string Result, string? Message, string? ConflictCode, string? OrderId, string? OrderNumber);

public sealed class OfflineSyncService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly OrderService _orders;
    public OfflineSyncService(LisDbContext db, IAuditService audit, ICurrentEmployee current, OrderService orders)
    { _db = db; _audit = audit; _current = current; _orders = orders; }

    public async Task<object> SyncAsync(OfflineSyncRequest req)
    {
        if (req.Items.Count == 0) throw ValidationException.Field("items", "Порожній пакет синхронізації");
        if (req.Items.Count > 200) throw ValidationException.Field("items", "Не більше 200 подій у пакеті");
        var results = new List<OfflineSyncOutcome>();
        foreach (var item in req.Items) results.Add(await ProcessAsync(item.ClientId, item.Order, req.DeviceId, null));
        return new
        {
            accepted = results.Count(r => r.Result == "OK"), duplicates = results.Count(r => r.Result == "DUPLICATE"),
            conflicts = results.Count(r => r.Result == "CONFLICT"), rejected = results.Count(r => r.Result == "REJECTED"), results
        };
    }

    private async Task<OfflineSyncOutcome> ProcessAsync(string? rawClientId, CreateOrderRequest? order, string? deviceId, LabOfflineSync? retryOf)
    {
        var clientId = (rawClientId ?? "").Trim();
        if (clientId.Length is < 8 or > 64) return new(clientId, "REJECTED", "Некоректний client_id (8–64 символи)", "OTHER", null, null);
        if (retryOf == null)
        {
            var existing = await _db.OfflineSyncs.AsNoTracking().Where(s => s.ClientId == clientId).OrderByDescending(s => s.ReceivedAt).FirstOrDefaultAsync();
            if (existing != null) return new(clientId, "DUPLICATE", existing.Message ?? "Подію вже синхронізовано", existing.ConflictCode, existing.OrderId, existing.OrderNumber);
        }
        var row = retryOf ?? new LabOfflineSync { ClientId = clientId, TenantId = _db.CurrentTenantId, DeviceId = Cut(deviceId, 128) };
        row.PayloadJson = order == null ? null : JsonSerializer.Serialize(order, JsonDefaults.Options);
        row.ClientTime = order?.Backdated?.CollectedAt is { } c ? (c.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(c, DateTimeKind.Utc) : c.ToUniversalTime()) : null;
        try
        {
            if (order == null) throw ValidationException.Field("order", "Порожня реєстрація");
            if (order.Backdated == null) throw ValidationException.Field("order.backdated", "Офлайн-реєстрація має містити фактичний час забору й резервні штрихкоди");
            var dto = await _orders.CreateAsync(order);
            row.Status = OfflineSyncStatuses.Ok; row.OrderId = dto.Id; row.OrderNumber = dto.OrderNumber; row.ConflictCode = null;
            row.Message = $"Замовлення {dto.OrderNumber} зареєстровано";
            if (retryOf != null) { row.ResolvedAt = DateTime.UtcNow; row.ResolvedById = _current.EmployeeId; }
            if (retryOf == null) _db.OfflineSyncs.Add(row);
            _audit.Log("OFFLINE_SYNC", "lab_order", dto.Id, null, new { clientId, row.DeviceId, row.ClientTime, retry = retryOf != null });
            await _db.SaveChangesAsync();
            return new(clientId, "OK", row.Message, null, dto.Id, dto.OrderNumber);
        }
        catch (LisException ex) when (ex is ValidationException or ConflictException or NotFoundException)
        {
            // CreateAsync міг додати сутності до трекера — відкидаємо їх, журнал фіксується окремо
            foreach (var entry in _db.ChangeTracker.Entries().Where(x => x.State is EntityState.Added or EntityState.Modified && x.Entity is not LabOfflineSync).ToList())
                entry.State = entry.State == EntityState.Added ? EntityState.Detached : EntityState.Unchanged;
            var code = Classify(ex);
            row.Status = code == "OTHER" && ex is ValidationException ? OfflineSyncStatuses.Rejected : OfflineSyncStatuses.Conflict;
            row.ConflictCode = code; row.Message = Cut(ex.Message, 1024); row.ResolvedAt = null;
            if (retryOf == null) _db.OfflineSyncs.Add(row);
            _audit.Log("OFFLINE_SYNC_CONFLICT", "lab_offline_sync", row.Id, null, new { clientId, code, ex.Message });
            await _db.SaveChangesAsync();
            return new(clientId, row.Status == OfflineSyncStatuses.Conflict ? "CONFLICT" : "REJECTED", row.Message, code, null, null);
        }
    }

    private static string Classify(LisException ex)
    {
        var code = (ex.Code ?? "").ToUpperInvariant();
        if (code.Contains("MISMATCH")) return "PATIENT_ID_MISMATCH";
        if (code.Contains("BARCODE")) return "BARCODE_IN_USE";
        var m = ex.Message.ToLowerInvariant();
        if (m.Contains("направлен")) return "REFERRAL_USED";
        if (m.Contains("штрихкод")) return "BARCODE_IN_USE";
        return "OTHER";
    }

    /// <summary>Журнал синхронізації й екран звірки: конфлікти (відкриті — на початку).</summary>
    public async Task<object> ListAsync(string? status, bool unresolvedOnly)
    {
        var q = _db.OfflineSyncs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(s => s.Status == status);
        if (unresolvedOnly) q = q.Where(s => s.Status != OfflineSyncStatuses.Ok && s.ResolvedAt == null);
        var rows = await q.OrderBy(s => s.ResolvedAt != null).ThenByDescending(s => s.ReceivedAt).Take(500).ToListAsync();
        return rows.Select(Map).ToList();
    }

    public async Task<object> GetAsync(string id) => Map(await _db.OfflineSyncs.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id) ?? throw NotFoundException.For("Подія синхронізації", id));

    public async Task<object> ResolveAsync(string id, OfflineSyncResolveRequest req)
    {
        var row = await _db.OfflineSyncs.FirstOrDefaultAsync(s => s.Id == id) ?? throw NotFoundException.For("Подія синхронізації", id);
        if (row.Status == OfflineSyncStatuses.Ok || row.ResolvedAt != null) throw new ConflictException("Подію вже оброблено");
        var action = (req.Action ?? "").Trim().ToUpperInvariant();
        if (action == "DISMISS")
        {
            if (string.IsNullOrWhiteSpace(req.Note)) throw ValidationException.Field("note", "Поясніть, чому конфлікт закривається без реєстрації");
            row.ResolvedAt = DateTime.UtcNow; row.ResolvedById = _current.EmployeeId; row.ResolutionNote = Cut(req.Note.Trim(), 1024);
            _audit.Log("OFFLINE_SYNC_DISMISS", "lab_offline_sync", row.Id, null, new { row.ConflictCode, row.ResolutionNote });
            await _db.SaveChangesAsync();
            return Map(row);
        }
        if (action != "RETRY") throw ValidationException.Field("action", "Дія: RETRY або DISMISS");
        var order = req.Order ?? (row.PayloadJson == null ? null : JsonSerializer.Deserialize<CreateOrderRequest>(row.PayloadJson, JsonDefaults.Options));
        var outcome = await ProcessAsync(row.ClientId, order, row.DeviceId, row);
        if (outcome.Result == "OK" && !string.IsNullOrWhiteSpace(req.Note)) { row.ResolutionNote = Cut(req.Note.Trim(), 1024); await _db.SaveChangesAsync(); }
        return new { outcome, item = Map(row) };
    }

    /// <summary>Зведення для екрана «Після простою» (FR-TL-024).</summary>
    public async Task<object> SummaryAsync(DateTime? from, DateTime? to)
    {
        var q = _db.OfflineSyncs.AsNoTracking().AsQueryable();
        if (from.HasValue) q = q.Where(s => s.ReceivedAt >= from.Value);
        if (to.HasValue) q = q.Where(s => s.ReceivedAt <= to.Value);
        var rows = await q.Select(s => new { s.Status, s.ResolvedAt, s.ConflictCode }).ToListAsync();
        return new
        {
            total = rows.Count, ok = rows.Count(r => r.Status == OfflineSyncStatuses.Ok),
            openConflicts = rows.Count(r => r.Status != OfflineSyncStatuses.Ok && r.ResolvedAt == null),
            byCode = rows.Where(r => r.ConflictCode != null).GroupBy(r => r.ConflictCode).ToDictionary(g => g.Key!, g => g.Count())
        };
    }

    private static object Map(LabOfflineSync s) => new
    {
        s.Id, s.ClientId, s.DeviceId, s.Status, s.OrderId, s.OrderNumber, s.Message, s.ConflictCode, s.ClientTime, s.ReceivedAt, s.ResolvedAt, s.ResolvedById, s.ResolutionNote,
        payload = s.PayloadJson == null ? (object?)null : JsonSerializer.Deserialize<JsonElement>(s.PayloadJson)
    };

    private static string Cut(string? s, int max) => s == null ? "" : s.Length > max ? s[..max] : s;
}
