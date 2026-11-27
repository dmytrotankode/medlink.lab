// Обладнання лабораторії (FR-GAP-032.1…032.6, FR-TL-018): паспорт і документи приладу, журнал подій без видалення, план ТО з чек-листом
// і бейджами нагадувань, статуси (в роботі / ТО / ремонт / виведено / списано) з обліком простою, повернення в роботу лише після успішної ВКЯ
// (або обґрунтування лікаря-лаборанта), інцидент із впливом → CAPA (NonconformityService) і look-back результатів, мітки подій для карти ВКЯ,
// технічний стан і повідомлення приладу з коннектора.
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class EquipmentPassportRequest
{
    public string? InventoryNumber { get; set; }
    public string? SerialNumber { get; set; }
    public string? Manufacturer { get; set; }
    public string? Model { get; set; }
    public int? ManufactureYear { get; set; }
    public string? Supplier { get; set; }
    public string? ServiceOrganization { get; set; }
    public string? ServiceContacts { get; set; }
    public DateTime? CommissionedOn { get; set; }
    public DateTime? WarrantyUntil { get; set; }
    public string? Note { get; set; }
}

public sealed class EquipmentDocumentRequest
{
    public string Kind { get; set; } = "OTHER";
    public string FileName { get; set; } = "";
    public string? ContentType { get; set; }
    public string ContentBase64 { get; set; } = "";
    public string? Note { get; set; }
}

public sealed class EquipmentEventRequest
{
    public string? AnalyzerId { get; set; }
    public string? Kind { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public string? PerformerId { get; set; }
    public string? PerformerExternal { get; set; }
    public string? Description { get; set; }
    public string? ReplacedParts { get; set; }
    public bool? AffectsResults { get; set; }
    public string? CalibrationId { get; set; }
    /// <summary>Підписати запис одразу (FR-GAP-042).</summary>
    public bool Sign { get; set; }
    /// <summary>Причина виправлення — обов'язкова для PUT.</summary>
    public string? CorrectionReason { get; set; }
}

public sealed class MaintenancePlanRequest
{
    public string? AnalyzerId { get; set; }
    public int? AnalyzerTypeId { get; set; }
    public string? Name { get; set; }
    public string? Kind { get; set; }
    public int? PeriodDays { get; set; }
    public string? DueTime { get; set; }
    public List<string>? Checklist { get; set; }
    public string? SopCode { get; set; }
    public bool? IsActive { get; set; }
}

public sealed class ChecklistMark
{
    public string Item { get; set; } = "";
    public bool Done { get; set; }
    public string? Note { get; set; }
}

public sealed class MaintenanceCompleteRequest
{
    public string AnalyzerId { get; set; } = "";
    public List<ChecklistMark> Checklist { get; set; } = new();
    public string? Note { get; set; }
    /// <summary>Фактичний час виконання (типово — зараз).</summary>
    public DateTime? PerformedAt { get; set; }
}

public sealed class EquipmentStatusRequest
{
    public string To { get; set; } = "";
    public string? Reason { get; set; }
    /// <summary>Повернення в роботу без успішної ВКЯ — обґрунтування лікаря-лаборанта (право EquipmentReturnOverride).</summary>
    public string? Justification { get; set; }
}

public sealed class LookbackReviewRequest
{
    /// <summary>REVIEWED | CORRECTED | PENDING</summary>
    public string Status { get; set; } = "REVIEWED";
    public string? Note { get; set; }
}

public sealed class DeviceReagentLevel
{
    public string Name { get; set; } = "";
    public double? Percent { get; set; }
    public double? Remaining { get; set; }
}

public sealed class DeviceStatusRequest
{
    public string AnalyzerId { get; set; } = "";
    /// <summary>OK | WARNING | ERROR</summary>
    public string State { get; set; } = "OK";
    public string? Code { get; set; }
    public string? Message { get; set; }
    public List<DeviceReagentLevel>? ReagentLevels { get; set; }
    public DateTime? At { get; set; }
}

public sealed class EquipmentService
{
    private const string AuditEvent = "lab_equipment_event";
    private const int MaxDocumentBytes = 10 * 1024 * 1024;
    private static readonly string[] DocumentKinds = { "COMMISSIONING_ACT", "VERIFICATION_PROTOCOL", "MANUAL", "CERTIFICATE", "OTHER" };
    private static readonly string[] LookbackStatuses = { "PENDING", "REVIEWED", "CORRECTED" };

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly IRolePolicy _policy;
    private readonly NonconformityService _nonconformities;

    public EquipmentService(LisDbContext db, IAuditService audit, ICurrentEmployee current, IRolePolicy policy, NonconformityService nonconformities)
    {
        _db = db; _audit = audit; _current = current; _policy = policy; _nonconformities = nonconformities;
    }

    // ================================================================== паспорт і список

    /// <summary>Перелік приладів із паспортом, статусом, простоєм, бейджем ТО і технічним станом.</summary>
    public async Task<List<object>> ListAsync(DateTime? nowUtc = null)
    {
        var analyzers = await _db.Analyzers.AsNoTracking().Include(a => a.AnalyzerType).Where(a => a.RecordState != RecordStates.Deleted).OrderBy(a => a.Name).ToListAsync();
        var passports = await _db.EquipmentPassports.AsNoTracking().ToDictionaryAsync(p => p.AnalyzerId);
        var open = await _db.EquipmentDowntimes.AsNoTracking().Where(d => d.EndedAt == null).ToListAsync();
        var maint = await MaintenanceStatusAsync(null, nowUtc);
        return analyzers.Select(a =>
        {
            passports.TryGetValue(a.Id, out var p);
            var dt = open.FirstOrDefault(d => d.AnalyzerId == a.Id);
            var plans = maint.Where(m => m.AnalyzerId == a.Id).ToList();
            return (object)new
            {
                a.Id, a.Code, a.Name, a.Kind, model = a.AnalyzerType?.Name, a.Location, a.IsActive, a.IsOnline,
                serviceStatus = a.ServiceStatus, serviceStatusLabel = AnalyzerServiceStatuses.Label(a.ServiceStatus),
                inventoryNumber = p?.InventoryNumber, serialNumber = p?.SerialNumber, manufacturer = p?.Manufacturer, warrantyUntil = p?.WarrantyUntil,
                techState = p?.TechState ?? EquipmentTechStates.Unknown, techStateLabel = EquipmentTechStates.Label(p?.TechState ?? EquipmentTechStates.Unknown),
                techStateMessage = p?.TechStateMessage, techStateAt = p?.TechStateAt,
                downtimeSince = dt?.StartedAt, maintenanceBadge = WorstBadge(plans.Select(x => x.Badge)), maintenanceDue = plans.Count(x => x.Badge != "NONE")
            };
        }).ToList();
    }

    public async Task<object> GetAsync(string analyzerId, DateTime? nowUtc = null)
    {
        var a = await AnalyzerAsync(analyzerId);
        var p = await _db.EquipmentPassports.AsNoTracking().FirstOrDefaultAsync(x => x.AnalyzerId == a.Id);
        var docs = await _db.EquipmentDocuments.AsNoTracking().Where(d => d.AnalyzerId == a.Id && d.RecordState != RecordStates.Deleted).OrderByDescending(d => d.UploadedAt)
            .Select(d => new { d.Id, d.Kind, d.FileName, d.ContentType, d.SizeBytes, d.Note, d.UploadedAt, d.UploadedById }).ToListAsync();
        var downtime = await _db.EquipmentDowntimes.AsNoTracking().Where(d => d.AnalyzerId == a.Id && d.EndedAt == null).OrderByDescending(d => d.StartedAt).FirstOrDefaultAsync();
        var maint = await MaintenanceStatusAsync(a.Id, nowUtc);
        var levels = p?.ReagentLevelsJson == null ? new List<DeviceReagentLevel>() : JsonSerializer.Deserialize<List<DeviceReagentLevel>>(p.ReagentLevelsJson, JsonOpts) ?? new();
        return new
        {
            analyzer = new
            {
                a.Id, a.Code, a.Name, a.Kind, a.AnalyzerTypeId, model = a.AnalyzerType?.Name, a.Location, a.IsActive, a.IsOnline, a.LastMessageAt,
                serviceStatus = a.ServiceStatus, serviceStatusLabel = AnalyzerServiceStatuses.Label(a.ServiceStatus)
            },
            passport = p == null ? null : new
            {
                p.InventoryNumber, p.SerialNumber, p.Manufacturer, p.Model, p.ManufactureYear, p.Supplier, p.ServiceOrganization, p.ServiceContacts,
                p.CommissionedOn, p.WarrantyUntil, p.Note, warrantyExpired = p.WarrantyUntil != null && p.WarrantyUntil < DateTime.UtcNow
            },
            techState = new
            {
                state = p?.TechState ?? EquipmentTechStates.Unknown, label = EquipmentTechStates.Label(p?.TechState ?? EquipmentTechStates.Unknown),
                code = p?.TechStateCode, message = p?.TechStateMessage, at = p?.TechStateAt, reagentLevels = levels
            },
            documents = docs,
            downtime = downtime == null ? null : new { downtime.Id, downtime.Status, downtime.StartedAt, downtime.Reason, minutes = (int)(DateTime.UtcNow - downtime.StartedAt).TotalMinutes },
            maintenance = maint.Select(m => m.ToDto()),
            allowedStatuses = AllowedStatuses(a.ServiceStatus).Select(s => new { status = s, label = AnalyzerServiceStatuses.Label(s) })
        };
    }

    public async Task<object> SavePassportAsync(string analyzerId, EquipmentPassportRequest req)
    {
        var a = await AnalyzerAsync(analyzerId);
        if (req.ManufactureYear is < 1950 or > 2100) throw ValidationException.Field("manufactureYear", "Рік випуску має бути між 1950 і 2100");
        if (req.CommissionedOn != null && req.WarrantyUntil != null && req.WarrantyUntil < req.CommissionedOn)
            throw ValidationException.Field("warrantyUntil", "Гарантія не може закінчуватись раніше дати введення в експлуатацію");
        var p = await _db.EquipmentPassports.FirstOrDefaultAsync(x => x.AnalyzerId == a.Id);
        object? before = null;
        if (p == null) { p = new LabEquipmentPassport { AnalyzerId = a.Id }; _db.EquipmentPassports.Add(p); }
        else before = PassportSnapshot(p);
        p.InventoryNumber = Trim(req.InventoryNumber); p.SerialNumber = Trim(req.SerialNumber); p.Manufacturer = Trim(req.Manufacturer); p.Model = Trim(req.Model);
        p.ManufactureYear = req.ManufactureYear; p.Supplier = Trim(req.Supplier); p.ServiceOrganization = Trim(req.ServiceOrganization); p.ServiceContacts = Trim(req.ServiceContacts);
        p.CommissionedOn = req.CommissionedOn; p.WarrantyUntil = req.WarrantyUntil; p.Note = Trim(req.Note);
        _audit.Log(before == null ? "CREATE" : "UPDATE", "lab_equipment_passport", p.Id, before, PassportSnapshot(p));
        await _db.SaveChangesAsync();
        return await GetAsync(a.Id);
    }

    public async Task<object> AddDocumentAsync(string analyzerId, EquipmentDocumentRequest req)
    {
        var a = await AnalyzerAsync(analyzerId);
        var kind = (req.Kind ?? "OTHER").Trim().ToUpperInvariant();
        if (!DocumentKinds.Contains(kind)) throw ValidationException.Field("kind", $"Вид документа: {string.Join(", ", DocumentKinds)}");
        if (string.IsNullOrWhiteSpace(req.FileName)) throw ValidationException.Field("fileName", "Вкажіть назву файлу");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(req.ContentBase64 ?? ""); }
        catch (FormatException) { throw ValidationException.Field("contentBase64", "Вміст файлу має бути в base64"); }
        if (bytes.Length == 0) throw ValidationException.Field("contentBase64", "Файл порожній");
        if (bytes.Length > MaxDocumentBytes) throw ValidationException.Field("contentBase64", "Файл більший за 10 МБ");
        var d = new LabEquipmentDocument
        {
            AnalyzerId = a.Id, Kind = kind, FileName = req.FileName.Trim(), ContentType = string.IsNullOrWhiteSpace(req.ContentType) ? "application/octet-stream" : req.ContentType.Trim(),
            SizeBytes = bytes.Length, Content = bytes, Note = Trim(req.Note), UploadedById = NullIfEmpty(_current.EmployeeId)
        };
        _db.EquipmentDocuments.Add(d);
        _audit.Log("CREATE", "lab_equipment_document", d.Id, null, new { d.AnalyzerId, d.Kind, d.FileName, d.SizeBytes });
        await _db.SaveChangesAsync();
        return new { d.Id, d.Kind, d.FileName, d.ContentType, d.SizeBytes, d.Note, d.UploadedAt };
    }

    public async Task<LabEquipmentDocument> DocumentAsync(string id) =>
        await _db.EquipmentDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id && d.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Документ приладу", id);

    public async Task DeleteDocumentAsync(string id)
    {
        var d = await _db.EquipmentDocuments.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Документ приладу", id);
        d.RecordState = RecordStates.Deleted;
        _audit.Log("DELETE", "lab_equipment_document", d.Id, new { d.FileName, d.Kind }, null);
        await _db.SaveChangesAsync();
    }

    // ================================================================== журнал подій

    public async Task<object> EventsAsync(string? analyzerId, DateTime? from, DateTime? to, string? kinds, bool? affectsResults, PagingQuery paging)
    {
        var q = _db.EquipmentEvents.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(analyzerId)) q = q.Where(e => e.AnalyzerId == analyzerId);
        if (from.HasValue) q = q.Where(e => e.StartedAt >= from.Value);
        if (to.HasValue) { var t = to.Value.TimeOfDay == TimeSpan.Zero ? to.Value.Date.AddDays(1) : to.Value; q = q.Where(e => e.StartedAt < t); }
        var k = Split(kinds);
        if (k.Count > 0) q = q.Where(e => k.Contains(e.Kind));
        if (affectsResults.HasValue) q = q.Where(e => e.AffectsResults == affectsResults.Value);
        var total = await q.CountAsync();
        var page = await q.OrderByDescending(e => e.StartedAt).Skip((paging.SafePage - 1) * paging.SafePageSize).Take(paging.SafePageSize).ToListAsync();
        var names = await NamesAsync(page);
        return new PagedResult<object> { Items = page.Select(e => EventDto(e, names)).ToList(), Total = total, Page = paging.SafePage, PageSize = paging.SafePageSize };
    }

    /// <summary>
    /// Мітки подій для карти Леві-Дженнінгса (FR-GAP-032.5, спільно з FR-QC-016): ТО, калібрування, ремонт, інцидент, оновлення ПЗ, повірка,
    /// переміщення й повернення в роботу приладу за період. Мітка діє на карти всіх показників приладу.
    /// </summary>
    public async Task<List<object>> QcMarkersAsync(string analyzerId, DateTime? from, DateTime? to)
    {
        var q = _db.EquipmentEvents.AsNoTracking().Where(e => e.AnalyzerId == analyzerId && EquipmentEventKinds.QcChartMarkers.Contains(e.Kind));
        if (from.HasValue) q = q.Where(e => e.StartedAt >= from.Value);
        if (to.HasValue) { var t = to.Value.TimeOfDay == TimeSpan.Zero ? to.Value.Date.AddDays(1) : to.Value; q = q.Where(e => e.StartedAt < t); }
        var list = await q.OrderBy(e => e.StartedAt).ToListAsync();
        return list.Select(e => (object)new
        {
            e.Id, at = e.StartedAt, e.EndedAt, e.Kind, kindLabel = EquipmentEventKinds.Label(e.Kind), e.AffectsResults,
            title = $"{EquipmentEventKinds.Label(e.Kind)}: {Shorten(e.Description, 120)}"
        }).ToList();
    }

    public async Task<object> EventAsync(string id)
    {
        var e = await _db.EquipmentEvents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Подія журналу приладу", id);
        var names = await NamesAsync(new List<LabEquipmentEvent> { e });
        var history = await _db.AuditLog.AsNoTracking().Where(a => a.Entity == AuditEvent && a.EntityId == id).OrderBy(a => a.At)
            .Select(a => new { a.Action, a.At, a.UserName, a.Comment, a.BeforeJson, a.AfterJson }).ToListAsync();
        var lookback = await _db.EquipmentLookbacks.AsNoTracking().Where(l => l.EventId == id).GroupBy(l => l.Status).Select(g => new { g.Key, N = g.Count() }).ToListAsync();
        return new
        {
            item = EventDto(e, names),
            lookback = new { total = lookback.Sum(x => x.N), byStatus = lookback.ToDictionary(x => x.Key, x => x.N) },
            history
        };
    }

    public async Task<object> CreateEventAsync(EquipmentEventRequest req)
    {
        var a = await AnalyzerAsync(req.AnalyzerId ?? throw ValidationException.Field("analyzerId", "Вкажіть прилад"));
        var kind = Code(req.Kind, EquipmentEventKinds.All, "kind", "Тип події") ?? throw ValidationException.Field("kind", "Вкажіть тип події");
        if (!EquipmentEventKinds.Manual.Contains(kind))
            throw ValidationException.Field("kind", $"Подію «{EquipmentEventKinds.Label(kind)}» записує система або прилад; оберіть інший тип");
        if (string.IsNullOrWhiteSpace(req.Description)) throw ValidationException.Field("description", "Опишіть подію");
        var started = req.StartedAt ?? DateTime.UtcNow;
        if (req.EndedAt.HasValue && req.EndedAt < started) throw ValidationException.Field("endedAt", "Кінець події не може бути раніше початку");
        if (string.IsNullOrWhiteSpace(req.PerformerId) && string.IsNullOrWhiteSpace(req.PerformerExternal) && string.IsNullOrWhiteSpace(_current.EmployeeId))
            throw ValidationException.Field("performerId", "Вкажіть виконавця (працівника або сервісного інженера)");
        var e = new LabEquipmentEvent
        {
            AnalyzerId = a.Id, Kind = kind, StartedAt = started, EndedAt = req.EndedAt,
            PerformerId = await EmployeeOrNullAsync(req.PerformerId, "performerId") ?? (string.IsNullOrWhiteSpace(req.PerformerExternal) ? NullIfEmpty(_current.EmployeeId) : null),
            PerformerExternal = Trim(req.PerformerExternal), Description = req.Description.Trim(), ReplacedParts = Trim(req.ReplacedParts),
            AffectsResults = req.AffectsResults ?? false, CalibrationId = await CalibrationOrNullAsync(req.CalibrationId, a.Id),
            Source = "MANUAL", RecordedById = NullIfEmpty(_current.EmployeeId),
            DowntimeId = await _db.EquipmentDowntimes.Where(d => d.AnalyzerId == a.Id && d.EndedAt == null).Select(d => d.Id).FirstOrDefaultAsync()
        };
        if (req.Sign) { e.SignedById = NullIfEmpty(_current.EmployeeId); e.SignedAt = DateTime.UtcNow; }
        _db.EquipmentEvents.Add(e);
        _audit.Log("CREATE", AuditEvent, e.Id, null, EventSnapshot(e));
        await _db.SaveChangesAsync();
        if (e.AffectsResults) await RaiseImpactAsync(e, a);
        return await EventAsync(e.Id);
    }

    /// <summary>Виправлення запису з причиною (запис не видаляється): Revision++, аудит до/після. Зміна типу події не допускається.</summary>
    public async Task<object> CorrectEventAsync(string id, EquipmentEventRequest req)
    {
        var e = await _db.EquipmentEvents.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Подія журналу приладу", id);
        if (string.IsNullOrWhiteSpace(req.CorrectionReason)) throw ValidationException.Field("correctionReason", "Вкажіть причину виправлення запису журналу");
        if (req.Kind != null && !string.Equals(req.Kind.Trim(), e.Kind, StringComparison.OrdinalIgnoreCase))
            throw ValidationException.Field("kind", "Тип події не змінюється — створіть новий запис");
        if (req.AnalyzerId != null && req.AnalyzerId != e.AnalyzerId) throw ValidationException.Field("analyzerId", "Прилад події не змінюється");
        var before = EventSnapshot(e);
        var hadImpact = e.AffectsResults;
        if (req.StartedAt.HasValue) e.StartedAt = req.StartedAt.Value;
        if (req.EndedAt.HasValue) e.EndedAt = req.EndedAt;
        if (e.EndedAt.HasValue && e.EndedAt < e.StartedAt) throw ValidationException.Field("endedAt", "Кінець події не може бути раніше початку");
        if (req.Description != null)
        {
            if (string.IsNullOrWhiteSpace(req.Description)) throw ValidationException.Field("description", "Опис події не може бути порожнім");
            e.Description = req.Description.Trim();
        }
        if (req.PerformerId != null) e.PerformerId = await EmployeeOrNullAsync(req.PerformerId, "performerId");
        if (req.PerformerExternal != null) e.PerformerExternal = Trim(req.PerformerExternal);
        if (req.ReplacedParts != null) e.ReplacedParts = Trim(req.ReplacedParts);
        if (req.AffectsResults.HasValue) e.AffectsResults = req.AffectsResults.Value;
        if (req.CalibrationId != null) e.CalibrationId = await CalibrationOrNullAsync(req.CalibrationId, e.AnalyzerId);
        e.Revision++;
        e.CorrectionReason = req.CorrectionReason.Trim();
        _audit.Log("CORRECT", AuditEvent, e.Id, before, EventSnapshot(e), Shorten(req.CorrectionReason.Trim(), 512));
        await _db.SaveChangesAsync();
        if (e.AffectsResults && !hadImpact) await RaiseImpactAsync(e, await AnalyzerAsync(e.AnalyzerId));
        return await EventAsync(e.Id);
    }

    public async Task<object> SignEventAsync(string id)
    {
        var e = await _db.EquipmentEvents.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Подія журналу приладу", id);
        if (e.SignedAt != null) throw new ConflictException("Запис журналу вже підписано") { Code = "EQUIPMENT_EVENT_SIGNED" };
        e.SignedById = NullIfEmpty(_current.EmployeeId); e.SignedAt = DateTime.UtcNow;
        _audit.Log("SIGN", AuditEvent, e.Id, null, new { e.SignedById, e.SignedAt });
        await _db.SaveChangesAsync();
        return await EventAsync(e.Id);
    }

    /// <summary>
    /// Вплив на результати (FR-GAP-032.6): CAPA через журнал невідповідностей (джерело EQUIPMENT, одна на подію) і список
    /// «результати під підозрою» — усі результати приладу від останньої успішної ВКЯ до події (включно з її тривалістю).
    /// </summary>
    private async Task RaiseImpactAsync(LabEquipmentEvent e, LabAnalyzer a)
    {
        var (from, to, _) = await LookbackWindowAsync(e);
        var existing = (await _db.EquipmentLookbacks.Where(l => l.EventId == e.Id).Select(l => l.OrderTestId).ToListAsync()).ToHashSet();
        var rows = await _db.Results.AsNoTracking().Where(r => r.AnalyzerId == a.Id && (r.MeasuredAt ?? r.EnteredAt) >= from && (r.MeasuredAt ?? r.EnteredAt) <= to)
            .Select(r => new { r.Id, r.OrderTestId, at = r.MeasuredAt ?? r.EnteredAt, r.OrderTest!.TestCode, r.OrderTest.OrderId, barcode = r.OrderTest.Sample != null ? r.OrderTest.Sample.Barcode : null })
            .ToListAsync();
        foreach (var r in rows.Where(r => !existing.Contains(r.OrderTestId)))
            _db.EquipmentLookbacks.Add(new LabEquipmentLookback
            {
                EventId = e.Id, AnalyzerId = a.Id, OrderTestId = r.OrderTestId, ResultId = r.Id, OrderId = r.OrderId, TestCode = r.TestCode, Barcode = r.barcode, MeasuredAt = r.at
            });
        var nc = await _nonconformities.RegisterEquipmentIncidentAsync(e, $"{a.Name} ({a.Code})", rows.Count);
        if (nc != null) e.NonconformityId = nc.Id;
        _audit.Log("LOOKBACK", AuditEvent, e.Id, null, new { from, to, results = rows.Count, nonconformityId = e.NonconformityId });
        await _db.SaveChangesAsync();
    }

    /// <summary>Вікно look-back: від останньої успішної (без відхилення) ВКЯ приладу до події; без ВКЯ — 7 діб до події.</summary>
    private async Task<(DateTime From, DateTime To, string FromSource)> LookbackWindowAsync(LabEquipmentEvent e)
    {
        var lastQc = await _db.QcResults.AsNoTracking().Where(q => q.AnalyzerId == e.AnalyzerId && !q.IsRejection && q.RunAt <= e.StartedAt).MaxAsync(q => (DateTime?)q.RunAt);
        var to = e.EndedAt.HasValue && e.EndedAt > e.StartedAt ? e.EndedAt.Value : e.StartedAt;
        return lastQc.HasValue ? (lastQc.Value, to, "LAST_SUCCESSFUL_QC") : (e.StartedAt.AddDays(-7), to, "NO_QC_7_DAYS");
    }

    public async Task<object> LookbackAsync(string eventId)
    {
        var e = await _db.EquipmentEvents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == eventId) ?? throw NotFoundException.For("Подія журналу приладу", eventId);
        var (from, to, src) = await LookbackWindowAsync(e);
        var items = await _db.EquipmentLookbacks.AsNoTracking().Where(l => l.EventId == eventId).OrderBy(l => l.MeasuredAt).ToListAsync();
        var orderIds = items.Where(i => i.OrderId != null).Select(i => i.OrderId!).Distinct().ToList();
        var orders = await _db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).Select(o => new { o.Id, o.OrderNumber }).ToDictionaryAsync(o => o.Id, o => o.OrderNumber);
        var values = await _db.Results.AsNoTracking().Where(r => items.Select(i => i.OrderTestId).Contains(r.OrderTestId))
            .Select(r => new { r.OrderTestId, r.NumericValue, r.StringValue, r.Unit, r.Flag, r.VerifiedAt }).ToDictionaryAsync(r => r.OrderTestId);
        return new
        {
            eventId, e.NonconformityId, from, to, fromSource = src, total = items.Count, pending = items.Count(i => i.Status == "PENDING"),
            items = items.Select(i =>
            {
                values.TryGetValue(i.OrderTestId, out var v);
                return new
                {
                    i.Id, i.OrderTestId, i.ResultId, i.OrderId, orderNumber = i.OrderId != null && orders.TryGetValue(i.OrderId, out var num) ? num : null,
                    i.TestCode, i.Barcode, i.MeasuredAt, value = v == null ? null : (v.NumericValue?.ToString() ?? v.StringValue), unit = v?.Unit, flag = v?.Flag, verified = v?.VerifiedAt != null,
                    i.Status, statusLabel = LookbackLabel(i.Status), i.ReviewedById, i.ReviewedAt, i.Note
                };
            })
        };
    }

    public async Task<object> ReviewLookbackAsync(string itemId, LookbackReviewRequest req)
    {
        var l = await _db.EquipmentLookbacks.FirstOrDefaultAsync(x => x.Id == itemId) ?? throw NotFoundException.For("Результат під підозрою", itemId);
        var status = Code(req.Status, LookbackStatuses, "status", "Стан перегляду") ?? "REVIEWED";
        if (status == "CORRECTED" && string.IsNullOrWhiteSpace(req.Note)) throw ValidationException.Field("note", "Опишіть виправлення результату (FR-GAP-010)");
        var before = new { l.Status, l.Note };
        l.Status = status; l.Note = Trim(req.Note);
        l.ReviewedById = status == "PENDING" ? null : NullIfEmpty(_current.EmployeeId);
        l.ReviewedAt = status == "PENDING" ? null : DateTime.UtcNow;
        _audit.Log("LOOKBACK_REVIEW", "lab_equipment_lookback", l.Id, before, new { l.Status, l.Note });
        await _db.SaveChangesAsync();
        return new { l.Id, l.Status, statusLabel = LookbackLabel(l.Status), l.ReviewedById, l.ReviewedAt, l.Note };
    }

    // ================================================================== статус, простій і повернення в роботу

    public static string[] AllowedStatuses(string current) => current switch
    {
        AnalyzerServiceStatuses.Active => new[] { AnalyzerServiceStatuses.Maintenance, AnalyzerServiceStatuses.Repair, AnalyzerServiceStatuses.Retired },
        AnalyzerServiceStatuses.Maintenance => new[] { AnalyzerServiceStatuses.Active, AnalyzerServiceStatuses.Repair, AnalyzerServiceStatuses.Retired },
        AnalyzerServiceStatuses.Repair => new[] { AnalyzerServiceStatuses.Active, AnalyzerServiceStatuses.Maintenance, AnalyzerServiceStatuses.Retired, AnalyzerServiceStatuses.WrittenOff },
        AnalyzerServiceStatuses.Retired => new[] { AnalyzerServiceStatuses.Active, AnalyzerServiceStatuses.WrittenOff },
        _ => Array.Empty<string>()
    };

    public async Task<object> ChangeStatusAsync(string analyzerId, EquipmentStatusRequest req)
    {
        var a = await _db.Analyzers.FirstOrDefaultAsync(x => x.Id == analyzerId && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Прилад", analyzerId);
        var to = Code(req.To, AnalyzerServiceStatuses.All, "to", "Статус") ?? throw ValidationException.Field("to", "Вкажіть новий статус");
        var from = a.ServiceStatus;
        if (!AllowedStatuses(from).Contains(to))
            throw new ConflictException($"Перехід приладу зі статусу «{AnalyzerServiceStatuses.Label(from)}» у «{AnalyzerServiceStatuses.Label(to)}» не дозволено") { Code = "EQUIPMENT_STATUS_NOT_ALLOWED" };
        var now = DateTime.UtcNow;
        var downtime = await _db.EquipmentDowntimes.Where(d => d.AnalyzerId == a.Id && d.EndedAt == null).OrderByDescending(d => d.StartedAt).FirstOrDefaultAsync();
        object? qcCheck = null;
        string? returnMode = null;
        if (to == AnalyzerServiceStatuses.Active)
        {
            var check = await ReturnCheckInternalAsync(a, downtime);
            qcCheck = check;
            if (!check.QcRequired) returnMode = "NOT_REQUIRED";
            else if (check.CanReturn) returnMode = "QC";
            else
            {
                if (string.IsNullOrWhiteSpace(req.Justification))
                    throw new ConflictException("Повернути прилад у роботу можна лише після успішної серії ВКЯ на всіх рівнях для показників приладу або з обґрунтуванням лікаря-лаборанта. "
                        + "Бракує: " + string.Join("; ", check.Missing.Take(10))) { Code = "EQUIPMENT_QC_REQUIRED" };
                _policy.Require(nameof(ApplicationOperations.EquipmentReturnOverride));
                returnMode = "JUSTIFICATION";
            }
        }
        else if (string.IsNullOrWhiteSpace(req.Reason)) throw ValidationException.Field("reason", "Вкажіть причину зміни статусу");

        a.ServiceStatus = to;
        if (to is AnalyzerServiceStatuses.Maintenance or AnalyzerServiceStatuses.Repair or AnalyzerServiceStatuses.Retired)
        {
            if (downtime == null)
            {
                downtime = new LabEquipmentDowntime { AnalyzerId = a.Id, Status = to, StartedAt = now, Reason = req.Reason!.Trim(), StartedById = NullIfEmpty(_current.EmployeeId) };
                _db.EquipmentDowntimes.Add(downtime);
            }
            else downtime.Status = Severity(to) >= Severity(downtime.Status) ? to : downtime.Status; // ТО → ремонт посилює вимоги до повернення
        }
        else if (downtime != null)
        {
            downtime.EndedAt = now; downtime.EndedById = NullIfEmpty(_current.EmployeeId);
            downtime.ReturnMode = returnMode ?? (to == AnalyzerServiceStatuses.WrittenOff ? null : "NOT_REQUIRED");
            downtime.ReturnJustification = returnMode == "JUSTIFICATION" ? req.Justification!.Trim() : null;
            downtime.QcCheckJson = qcCheck == null ? null : JsonSerializer.Serialize(qcCheck, JsonOpts);
        }
        var ev = new LabEquipmentEvent
        {
            AnalyzerId = a.Id, Kind = to == AnalyzerServiceStatuses.Active ? EquipmentEventKinds.ReturnToService : EquipmentEventKinds.StatusChange,
            StartedAt = now, Source = "SYSTEM", PerformerId = NullIfEmpty(_current.EmployeeId), RecordedById = NullIfEmpty(_current.EmployeeId), DowntimeId = downtime?.Id,
            Description = to == AnalyzerServiceStatuses.Active
                ? $"Повернення в роботу зі статусу «{AnalyzerServiceStatuses.Label(from)}»" + returnMode switch
                {
                    "QC" => " після успішної серії ВКЯ", "JUSTIFICATION" => $" з обґрунтуванням: {req.Justification!.Trim()}", _ => ""
                } + (downtime != null ? $"; простій {(int)(now - downtime.StartedAt).TotalMinutes} хв" : "")
                : $"«{AnalyzerServiceStatuses.Label(from)}» → «{AnalyzerServiceStatuses.Label(to)}»: {req.Reason!.Trim()}"
        };
        _db.EquipmentEvents.Add(ev);
        _audit.Log("EQUIPMENT_STATUS", "lab_analyzer", a.Id, new { serviceStatus = from }, new { serviceStatus = to, returnMode }, Shorten(req.Reason ?? req.Justification, 512));
        await _db.SaveChangesAsync();
        return await GetAsync(a.Id);
    }

    public async Task<object> ReturnCheckAsync(string analyzerId)
    {
        var a = await AnalyzerAsync(analyzerId);
        var downtime = await _db.EquipmentDowntimes.AsNoTracking().Where(d => d.AnalyzerId == a.Id && d.EndedAt == null).OrderByDescending(d => d.StartedAt).FirstOrDefaultAsync();
        return await ReturnCheckInternalAsync(a, downtime);
    }

    public sealed record QcLevelCheck(string MaterialId, string Material, string Level, string LotNumber, string TestCode, bool Passed, DateTime? LastRunAt);
    public sealed record ReturnCheck(bool QcRequired, bool CanReturn, DateTime? Since, string? Reason, List<QcLevelCheck> Levels, List<string> Missing);

    /// <summary>
    /// Чи можна повернути прилад у роботу: після ремонту/виведення або події з впливом на результати під час простою потрібна
    /// успішна (без відхилення) ВКЯ після початку простою для кожного активного контрольного матеріалу (рівня) і кожного показника з цільовим значенням;
    /// активні блокування ВКЯ теж заважають. Звичайне ТО без впливу на результати перевірки не потребує.
    /// </summary>
    private async Task<ReturnCheck> ReturnCheckInternalAsync(LabAnalyzer a, LabEquipmentDowntime? downtime)
    {
        if (a.ServiceStatus == AnalyzerServiceStatuses.Active) return new ReturnCheck(false, true, null, "Прилад уже в роботі", new(), new());
        var since = downtime?.StartedAt ?? DateTime.UtcNow.AddDays(-1);
        var impact = downtime != null && await _db.EquipmentEvents.AnyAsync(e => e.AnalyzerId == a.Id && e.AffectsResults && e.StartedAt >= downtime.StartedAt);
        var required = a.ServiceStatus is AnalyzerServiceStatuses.Repair or AnalyzerServiceStatuses.Retired
                       || downtime?.Status is AnalyzerServiceStatuses.Repair or AnalyzerServiceStatuses.Retired || impact;
        if (!required) return new ReturnCheck(false, true, since, "Планове ТО без впливу на результати — контроль після ремонту не потрібен", new(), new());
        var materials = await _db.QcMaterials.AsNoTracking().Include(m => m.Targets).Where(m => m.AnalyzerId == a.Id && m.IsActive && m.RecordState != RecordStates.Deleted).ToListAsync();
        var levels = new List<QcLevelCheck>();
        var missing = new List<string>();
        if (materials.Count == 0 || materials.All(m => m.Targets.Count == 0)) missing.Add("для приладу не налаштовано контрольних матеріалів із цільовими значеннями");
        var ids = materials.Select(m => m.Id).ToList();
        var runs = await _db.QcResults.AsNoTracking().Where(q => q.AnalyzerId == a.Id && ids.Contains(q.QcMaterialId) && q.RunAt >= since)
            .Select(q => new { q.QcMaterialId, q.TestCode, q.RunAt, q.IsRejection }).ToListAsync();
        foreach (var m in materials)
            foreach (var t in m.Targets)
            {
                var mine = runs.Where(r => r.QcMaterialId == m.Id && r.TestCode == t.TestCode).OrderByDescending(r => r.RunAt).ToList();
                var passed = mine.Count > 0 && !mine[0].IsRejection; // остання серія має бути успішною
                levels.Add(new QcLevelCheck(m.Id, m.Name, m.Level, m.LotNumber, t.TestCode, passed, mine.FirstOrDefault()?.RunAt));
                if (!passed) missing.Add($"{t.TestCode} — {m.Name} ({m.Level}, лот {m.LotNumber})" + (mine.Count > 0 ? ": остання серія відхилена" : ": немає серії після початку простою"));
            }
        var locks = await _db.Lockouts.AsNoTracking().Where(l => l.AnalyzerId == a.Id && l.ResolvedAt == null).Select(l => l.TestCode).ToListAsync();
        foreach (var l in locks) missing.Add($"активне блокування ВКЯ ({l ?? "усі показники"})");
        return new ReturnCheck(true, missing.Count == 0, since, null, levels, missing);
    }

    /// <summary>Простої приладів за період (для звіту навантаження, FR-RPT-002): тривалість у хвилинах з урахуванням поточних простоїв.</summary>
    public async Task<object> DowntimeReportAsync(DateTime from, DateTime to, string? analyzerId)
    {
        var end = to.TimeOfDay == TimeSpan.Zero ? to.Date.AddDays(1) : to;
        var now = DateTime.UtcNow;
        var q = _db.EquipmentDowntimes.AsNoTracking().Where(d => d.StartedAt < end && (d.EndedAt == null || d.EndedAt > from));
        if (!string.IsNullOrWhiteSpace(analyzerId)) q = q.Where(d => d.AnalyzerId == analyzerId);
        var rows = await q.ToListAsync();
        var names = await _db.Analyzers.AsNoTracking().Where(a => rows.Select(r => r.AnalyzerId).Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Name);
        var items = rows.GroupBy(r => r.AnalyzerId).Select(g => new
        {
            analyzerId = g.Key, analyzer = names.GetValueOrDefault(g.Key),
            episodes = g.Count(),
            minutes = (int)g.Sum(d => Math.Max(0, (Min(d.EndedAt ?? now, end) - Max(d.StartedAt, from)).TotalMinutes)),
            byStatus = g.GroupBy(d => d.Status).ToDictionary(x => x.Key, x => x.Count()),
            periods = g.OrderBy(d => d.StartedAt).Select(d => new { d.Id, d.Status, d.StartedAt, d.EndedAt, d.Reason, d.ReturnMode })
        }).OrderByDescending(x => x.minutes).ToList();
        return new { from, to = end, items, totalMinutes = items.Sum(i => i.minutes) };
    }

    // ================================================================== план ТО

    public async Task<List<object>> PlansAsync(string? analyzerId)
    {
        var q = _db.EquipmentPlans.AsNoTracking().Where(p => p.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(analyzerId))
        {
            var typeId = await _db.Analyzers.AsNoTracking().Where(a => a.Id == analyzerId).Select(a => (int?)a.AnalyzerTypeId).FirstOrDefaultAsync();
            q = q.Where(p => p.AnalyzerId == analyzerId || (p.AnalyzerId == null && p.AnalyzerTypeId == typeId));
        }
        var list = await q.OrderBy(p => p.Name).ToListAsync();
        return list.Select(p => (object)PlanDto(p)).ToList();
    }

    public async Task<object> SavePlanAsync(string? id, MaintenancePlanRequest req)
    {
        LabEquipmentMaintenancePlan p;
        object? before = null;
        if (id == null)
        {
            p = new LabEquipmentMaintenancePlan();
            _db.EquipmentPlans.Add(p);
        }
        else
        {
            p = await _db.EquipmentPlans.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("План ТО", id);
            before = PlanDto(p);
        }
        if (id == null || req.AnalyzerId != null || req.AnalyzerTypeId != null)
        {
            var analyzerId = NullIfEmpty(req.AnalyzerId);
            if (analyzerId != null) p.AnalyzerId = (await AnalyzerAsync(analyzerId)).Id;
            else p.AnalyzerId = null;
            p.AnalyzerTypeId = p.AnalyzerId == null ? req.AnalyzerTypeId : null;
            if (p.AnalyzerId == null && p.AnalyzerTypeId == null) throw ValidationException.Field("analyzerId", "Вкажіть прилад або модель приладу");
            if (p.AnalyzerTypeId != null && !await _db.AnalyzerTypes.AnyAsync(t => t.Id == p.AnalyzerTypeId)) throw ValidationException.Field("analyzerTypeId", "Модель приладу не знайдено");
        }
        if (id == null || req.Name != null)
        {
            if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Вкажіть назву плану ТО");
            p.Name = req.Name.Trim();
        }
        if (id == null || req.Kind != null)
            p.Kind = Code(req.Kind, EquipmentEventKinds.Maintenance, "kind", "Тип ТО") ?? EquipmentEventKinds.MaintDaily;
        if (req.PeriodDays.HasValue || id == null)
        {
            var period = req.PeriodDays ?? DefaultPeriod(p.Kind);
            if (period < 1 || period > 3650) throw ValidationException.Field("periodDays", "Періодичність — від 1 до 3650 діб");
            p.PeriodDays = period;
        }
        if (req.DueTime != null)
        {
            if (!TimeSpan.TryParseExact(req.DueTime.Trim(), "hh\\:mm", null, out var t) || t >= TimeSpan.FromDays(1)) throw ValidationException.Field("dueTime", "Час у форматі ГГ:ХХ");
            p.DueTime = req.DueTime.Trim();
        }
        if (req.Checklist != null)
        {
            var items = req.Checklist.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).ToList();
            if (items.Count == 0) throw ValidationException.Field("checklist", "Чек-лист має містити хоча б одну дію");
            p.ChecklistJson = JsonSerializer.Serialize(items, JsonOpts);
        }
        else if (id == null) throw ValidationException.Field("checklist", "Чек-лист має містити хоча б одну дію");
        if (req.SopCode != null) p.SopCode = Trim(req.SopCode);
        if (req.IsActive.HasValue) p.IsActive = req.IsActive.Value;
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_equipment_maintenance_plan", p.Id, before, PlanDto(p));
        await _db.SaveChangesAsync();
        return PlanDto(p);
    }

    public async Task DeletePlanAsync(string id)
    {
        var p = await _db.EquipmentPlans.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("План ТО", id);
        p.RecordState = RecordStates.Deleted; p.IsActive = false;
        _audit.Log("DELETE", "lab_equipment_maintenance_plan", id, PlanDto(p), null);
        await _db.SaveChangesAsync();
    }

    /// <summary>Відмітка виконання ТО за чек-листом: усі пункти мають бути виконані; створює подію журналу з результатом чек-листа.</summary>
    public async Task<object> CompleteMaintenanceAsync(string planId, MaintenanceCompleteRequest req)
    {
        var p = await _db.EquipmentPlans.AsNoTracking().FirstOrDefaultAsync(x => x.Id == planId && x.RecordState != RecordStates.Deleted && x.IsActive) ?? throw NotFoundException.For("План ТО", planId);
        var a = await AnalyzerAsync(string.IsNullOrWhiteSpace(req.AnalyzerId) ? p.AnalyzerId ?? throw ValidationException.Field("analyzerId", "Вкажіть прилад") : req.AnalyzerId);
        if (p.AnalyzerId != null ? p.AnalyzerId != a.Id : p.AnalyzerTypeId != a.AnalyzerTypeId)
            throw ValidationException.Field("analyzerId", "План ТО не стосується цього приладу");
        var items = JsonSerializer.Deserialize<List<string>>(p.ChecklistJson, JsonOpts) ?? new();
        var marks = items.Select(i => req.Checklist.FirstOrDefault(m => string.Equals(m.Item?.Trim(), i, StringComparison.OrdinalIgnoreCase))).ToList();
        var notDone = items.Where((i, ix) => marks[ix]?.Done != true).ToList();
        if (notDone.Count > 0) throw ValidationException.Field("checklist", "Не відмічено пункти чек-листа: " + string.Join("; ", notDone));
        var at = req.PerformedAt ?? DateTime.UtcNow;
        if (at > DateTime.UtcNow.AddMinutes(5)) throw ValidationException.Field("performedAt", "Час виконання ТО не може бути в майбутньому");
        var e = new LabEquipmentEvent
        {
            AnalyzerId = a.Id, Kind = p.Kind, StartedAt = at, EndedAt = at, PlanId = p.Id, Source = "MANUAL",
            PerformerId = NullIfEmpty(_current.EmployeeId), RecordedById = NullIfEmpty(_current.EmployeeId),
            SignedById = NullIfEmpty(_current.EmployeeId), SignedAt = DateTime.UtcNow,
            Description = $"{p.Name}: виконано за чек-листом ({items.Count} дій)" + (string.IsNullOrWhiteSpace(req.Note) ? "" : $". {req.Note.Trim()}"),
            ChecklistJson = JsonSerializer.Serialize(items.Select((i, ix) => new { item = i, done = true, note = marks[ix]?.Note }), JsonOpts)
        };
        _db.EquipmentEvents.Add(e);
        _audit.Log("MAINTENANCE_DONE", AuditEvent, e.Id, null, EventSnapshot(e));
        await _db.SaveChangesAsync();
        return new { eventId = e.Id, maintenance = (await MaintenanceStatusAsync(a.Id, null)).Select(m => m.ToDto()) };
    }

    public sealed record PlanStatus(string AnalyzerId, string AnalyzerName, string PlanId, string PlanName, string Kind, int PeriodDays, string DueTime,
        DateTime? LastDoneAt, DateTime NextDueDate, string Badge, List<string> Checklist)
    {
        public object ToDto() => new
        {
            analyzerId = AnalyzerId, analyzerName = AnalyzerName, planId = PlanId, planName = PlanName, kind = Kind, kindLabel = EquipmentEventKinds.Label(Kind),
            periodDays = PeriodDays, dueTime = DueTime, lastDoneAt = LastDoneAt, nextDueDate = NextDueDate.ToString("yyyy-MM-dd"), badge = Badge,
            badgeLabel = Badge switch { "RED" => "ТО прострочене", "YELLOW" => "ТО на сьогодні не відмічене", "DUE" => "ТО сьогодні", _ => "Виконано / заплановано" },
            checklist = Checklist
        };
    }

    /// <summary>
    /// Стан планів ТО на зараз (за київським часом): RED — пропущено попередній строк, YELLOW — строк сьогодні і час «до» (DueTime) минув,
    /// DUE — строк сьогодні, час ще не настав, NONE — виконано/ще не настав. Прилади «списано»/«виведено» не нагадують.
    /// </summary>
    /// <summary>Часовий пояс лабораторії з налаштувань організації (за замовчуванням Europe/Kyiv).</summary>
    private async Task<TimeZoneInfo> LabZoneAsync() =>
        LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());

    public async Task<List<PlanStatus>> MaintenanceStatusAsync(string? analyzerId, DateTime? nowUtc)
    {
        var zone = await LabZoneAsync();
        var now = (nowUtc ?? DateTime.UtcNow).ToLab(zone);
        var aq = _db.Analyzers.AsNoTracking().Where(a => a.RecordState != RecordStates.Deleted && a.IsActive && !AnalyzerServiceStatuses.OutOfService.Contains(a.ServiceStatus));
        if (!string.IsNullOrWhiteSpace(analyzerId)) aq = aq.Where(a => a.Id == analyzerId);
        var analyzers = await aq.Select(a => new { a.Id, a.Name, a.AnalyzerTypeId }).ToListAsync();
        var plans = await _db.EquipmentPlans.AsNoTracking().Where(p => p.IsActive && p.RecordState != RecordStates.Deleted).ToListAsync();
        var ids = analyzers.Select(a => a.Id).ToList();
        var planIds = plans.Select(p => p.Id).ToList();
        var done = await _db.EquipmentEvents.AsNoTracking().Where(e => e.PlanId != null && planIds.Contains(e.PlanId) && ids.Contains(e.AnalyzerId))
            .GroupBy(e => new { e.AnalyzerId, e.PlanId }).Select(g => new { g.Key.AnalyzerId, g.Key.PlanId, Last = g.Max(e => e.StartedAt) }).ToListAsync();
        var result = new List<PlanStatus>();
        foreach (var a in analyzers)
            foreach (var p in plans.Where(p => p.AnalyzerId == a.Id || (p.AnalyzerId == null && p.AnalyzerTypeId == a.AnalyzerTypeId)))
            {
                var last = done.FirstOrDefault(d => d.AnalyzerId == a.Id && d.PlanId == p.Id)?.Last;
                var baseDate = last?.ToLab(zone).Date ?? p.CreatedOn.ToLab(zone).Date.AddDays(-p.PeriodDays);
                var dueDate = baseDate.AddDays(p.PeriodDays);
                var dueTime = TimeSpan.TryParseExact(p.DueTime, "hh\\:mm", null, out var t) ? t : TimeSpan.FromHours(10);
                var badge = now.Date > dueDate ? "RED" : now.Date == dueDate ? (now.TimeOfDay >= dueTime ? "YELLOW" : "DUE") : "NONE";
                result.Add(new PlanStatus(a.Id, a.Name, p.Id, p.Name, p.Kind, p.PeriodDays, p.DueTime, last, dueDate, badge,
                    JsonSerializer.Deserialize<List<string>>(p.ChecklistJson, JsonOpts) ?? new()));
            }
        return result;
    }

    // ================================================================== технічний стан з приладу (FR-TL-018)

    /// <summary>
    /// Стан приладу від коннектора: оновлює технічний стан у паспорті; помилки й попередження (та відновлення після них) пишуться в журнал подій
    /// як «повідомлення приладу». Однакове повідомлення (код + текст) протягом 10 хв не дублюється.
    /// </summary>
    public async Task<object> DeviceStatusAsync(LabConnectorInstallation connector, DeviceStatusRequest req)
    {
        var a = await _db.Analyzers.FirstOrDefaultAsync(x => x.Id == req.AnalyzerId) ?? throw ValidationException.Field("analyzerId", $"Аналізатор {req.AnalyzerId} не знайдено");
        if (a.ConnectorId != null && a.ConnectorId != connector.Id) throw new ForbiddenConnectorException("Аналізатор належить іншій інсталяції коннектора");
        var state = Code(req.State, new[] { EquipmentTechStates.Ok, EquipmentTechStates.Warning, EquipmentTechStates.Error }, "state", "Стан") ?? EquipmentTechStates.Ok;
        var at = req.At ?? DateTime.UtcNow;
        var p = await _db.EquipmentPassports.FirstOrDefaultAsync(x => x.AnalyzerId == a.Id);
        if (p == null) { p = new LabEquipmentPassport { AnalyzerId = a.Id }; _db.EquipmentPassports.Add(p); }
        var previous = p.TechState;
        p.TechState = state; p.TechStateCode = Trim(req.Code); p.TechStateMessage = Shorten(Trim(req.Message), 1024); p.TechStateAt = at;
        if (req.ReagentLevels != null) p.ReagentLevelsJson = JsonSerializer.Serialize(req.ReagentLevels, JsonOpts);
        a.LastMessageAt = DateTime.UtcNow; a.IsOnline = true; a.OfflineSince = null;
        string? eventId = null;
        var shouldLog = state != EquipmentTechStates.Ok || (previous is EquipmentTechStates.Warning or EquipmentTechStates.Error);
        if (shouldLog)
        {
            var since = at.AddMinutes(-10);
            var text = state == EquipmentTechStates.Ok ? "Стан приладу відновлено" + (string.IsNullOrWhiteSpace(req.Message) ? "" : $": {req.Message!.Trim()}") : (Trim(req.Message) ?? $"Код {req.Code}");
            var duplicate = await _db.EquipmentEvents.AnyAsync(e => e.AnalyzerId == a.Id && e.Kind == EquipmentEventKinds.DeviceMessage && e.StartedAt >= since
                                                                    && e.DeviceCode == p.TechStateCode && e.Description == text);
            if (!duplicate)
            {
                var e = new LabEquipmentEvent
                {
                    AnalyzerId = a.Id, Kind = EquipmentEventKinds.DeviceMessage, StartedAt = at, Source = "DEVICE", Severity = state == EquipmentTechStates.Ok ? "INFO" : state,
                    DeviceCode = p.TechStateCode, Description = Shorten(text, 4000)!, PerformerExternal = "Прилад (коннектор)"
                };
                _db.EquipmentEvents.Add(e);
                eventId = e.Id;
            }
        }
        await _db.SaveChangesAsync();
        return new { analyzerId = a.Id, techState = state, eventId };
    }

    // ================================================================== допоміжне

    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private async Task<LabAnalyzer> AnalyzerAsync(string idOrCode)
    {
        var key = idOrCode.Trim();
        return await _db.Analyzers.AsNoTracking().Include(a => a.AnalyzerType).FirstOrDefaultAsync(a => (a.Id == key || a.Code == key) && a.RecordState != RecordStates.Deleted)
               ?? throw NotFoundException.For("Прилад", key);
    }

    private async Task<string?> EmployeeOrNullAsync(string? id, string field)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var key = id.Trim();
        if (!await _db.Employees.AsNoTracking().AnyAsync(e => e.Id == key)) throw ValidationException.Field(field, $"Співробітника «{key}» не знайдено");
        return key;
    }

    private async Task<string?> CalibrationOrNullAsync(string? id, string analyzerId)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var key = id.Trim();
        if (!await _db.Calibrations.AsNoTracking().AnyAsync(c => c.Id == key && c.AnalyzerId == analyzerId)) throw ValidationException.Field("calibrationId", "Калібрування цього приладу не знайдено");
        return key;
    }

    private async Task<Dictionary<string, string>> NamesAsync(List<LabEquipmentEvent> events)
    {
        var ids = events.SelectMany(e => new[] { e.PerformerId, e.SignedById, e.RecordedById }).Where(x => x != null).Select(x => x!).Distinct().ToList();
        var analyzerIds = events.Select(e => e.AnalyzerId).Distinct().ToList();
        var map = ids.Count == 0 ? new Dictionary<string, string>() : await _db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        foreach (var a in await _db.Analyzers.AsNoTracking().Where(a => analyzerIds.Contains(a.Id)).Select(a => new { a.Id, a.Name }).ToListAsync()) map["analyzer:" + a.Id] = a.Name;
        return map;
    }

    private static object EventDto(LabEquipmentEvent e, Dictionary<string, string> n) => new
    {
        e.Id, e.AnalyzerId, analyzerName = n.GetValueOrDefault("analyzer:" + e.AnalyzerId), e.Kind, kindLabel = EquipmentEventKinds.Label(e.Kind), e.StartedAt, e.EndedAt,
        durationMinutes = e.EndedAt.HasValue ? (int?)(e.EndedAt.Value - e.StartedAt).TotalMinutes : null,
        e.PerformerId, performerName = e.PerformerId != null ? n.GetValueOrDefault(e.PerformerId) : null, e.PerformerExternal, e.Description, e.ReplacedParts,
        e.AffectsResults, e.Source, e.Severity, e.DeviceCode, e.PlanId,
        checklist = e.ChecklistJson == null ? null : (object)JsonSerializer.Deserialize<JsonElement>(e.ChecklistJson),
        e.CalibrationId, e.DowntimeId, e.NonconformityId, e.SignedById, signedByName = e.SignedById != null ? n.GetValueOrDefault(e.SignedById) : null, e.SignedAt,
        e.Revision, e.CorrectionReason, e.RecordedById, e.CreatedOn
    };

    private static object EventSnapshot(LabEquipmentEvent e) => new
    {
        e.AnalyzerId, e.Kind, e.StartedAt, e.EndedAt, e.PerformerId, e.PerformerExternal, e.Description, e.ReplacedParts, e.AffectsResults, e.CalibrationId, e.Revision
    };

    private static object PassportSnapshot(LabEquipmentPassport p) => new
    {
        p.InventoryNumber, p.SerialNumber, p.Manufacturer, p.Model, p.ManufactureYear, p.Supplier, p.ServiceOrganization, p.ServiceContacts, p.CommissionedOn, p.WarrantyUntil, p.Note
    };

    private static object PlanDto(LabEquipmentMaintenancePlan p) => new
    {
        p.Id, p.AnalyzerId, p.AnalyzerTypeId, p.Name, p.Kind, kindLabel = EquipmentEventKinds.Label(p.Kind), p.PeriodDays, p.DueTime,
        checklist = JsonSerializer.Deserialize<List<string>>(p.ChecklistJson, JsonOpts), p.SopCode, p.IsActive
    };

    private static int DefaultPeriod(string kind) => kind switch
    {
        EquipmentEventKinds.MaintWeekly => 7, EquipmentEventKinds.MaintMonthly => 30, EquipmentEventKinds.MaintService => 180, _ => 1
    };

    private static int Severity(string status) => status switch
    {
        AnalyzerServiceStatuses.Maintenance => 1, AnalyzerServiceStatuses.Repair => 2, AnalyzerServiceStatuses.Retired => 3, _ => 0
    };

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    private static string WorstBadge(IEnumerable<string> badges)
    {
        var list = badges.ToList();
        return list.Contains("RED") ? "RED" : list.Contains("YELLOW") ? "YELLOW" : list.Contains("DUE") ? "DUE" : "NONE";
    }

    private static string LookbackLabel(string s) => s switch { "REVIEWED" => "Переглянуто", "CORRECTED" => "Виправлено", _ => "Очікує перегляду" };

    private static string? Code(string? value, string[] allowed, string field, string caption)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim().ToUpperInvariant();
        if (!allowed.Contains(v)) throw ValidationException.Field(field, $"{caption}: невідоме значення «{value}». Допустимі: {string.Join(", ", allowed)}");
        return v;
    }

    private static List<string> Split(string? csv) => string.IsNullOrWhiteSpace(csv)
        ? new List<string>()
        : csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => s.ToUpperInvariant()).ToList();

    private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string? Shorten(string? s, int max) => s == null || s.Length <= max ? s : s[..max];
}
