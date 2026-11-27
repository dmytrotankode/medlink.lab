// Мітки подій на карті ВКЯ (FR-QC-016, FR-GAP-032.5): калібрування, блокування/розблокування, зміна лоту реагенту й контролю,
// ручні події та події інших модулів. Інші модулі (журнал ТО приладу) підключаються двома способами:
// 1) викликом QcEventService.RegisterAsync(...) — подія зберігається в lab_qc_event (ідемпотентно за source + sourceRef);
// 2) реєстрацією власного IQcChartEventProvider у DI — події читаються з їхніх таблиць під час побудови карти.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

/// <summary>Мітка події на карті ВКЯ.</summary>
public sealed class QcChartEvent
{
    public string Id { get; set; } = "";
    public string AnalyzerId { get; set; } = "";
    public string? TestCode { get; set; }
    public string EventType { get; set; } = QcEventTypes.Other;
    public string TypeLabel => QcEventTypes.Label(EventType);
    public DateTime At { get; set; }
    public string Description { get; set; } = "";
    public string? PerformedBy { get; set; }
    /// <summary>Звідки мітка: CALIBRATION | LOCKOUT | REAGENT_LOT | CONTROL_LOT | MANUAL | назва модуля-провайдера.</summary>
    public string Source { get; set; } = "MANUAL";
    public string? SourceRef { get; set; }
}

/// <summary>Зовнішнє джерело міток карти ВКЯ (наприклад, журнал ТО/ремонтів приладу, FR-GAP-032.5).</summary>
public interface IQcChartEventProvider
{
    Task<IReadOnlyList<QcChartEvent>> GetEventsAsync(string analyzerId, string? testCode, DateTime from, DateTime to, CancellationToken ct = default);
}

public sealed class QcEventRequest
{
    public string AnalyzerId { get; set; } = "";
    public string? TestCode { get; set; }
    public string EventType { get; set; } = QcEventTypes.Other;
    public DateTime? OccurredAt { get; set; }
    public string Description { get; set; } = "";
    public string? PerformedByName { get; set; }
}

public sealed class QcEventService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly IEnumerable<IQcChartEventProvider> _providers;

    public QcEventService(LisDbContext db, IAuditService audit, ICurrentEmployee current, IEnumerable<IQcChartEventProvider> providers)
    {
        _db = db; _audit = audit; _current = current; _providers = providers;
    }

    /// <summary>Ручна мітка (ТО, ремонт, оновлення ПЗ, інше).</summary>
    public async Task<LabQcEvent> CreateAsync(QcEventRequest req)
    {
        if (!await _db.Analyzers.AnyAsync(a => a.Id == req.AnalyzerId)) throw ValidationException.Field("analyzerId", "Аналізатор не знайдено");
        if (!QcEventTypes.Manual.Contains(req.EventType)) throw ValidationException.Field("eventType", "Тип події: " + string.Join(", ", QcEventTypes.Manual));
        if (string.IsNullOrWhiteSpace(req.Description)) throw ValidationException.Field("description", "Опишіть подію");
        var e = await RegisterAsync(req.AnalyzerId, NullIfEmpty(req.TestCode), req.EventType, req.OccurredAt ?? DateTime.UtcNow, req.Description.Trim(), "MANUAL", null,
            NullIfEmpty(req.PerformedByName));
        await _db.SaveChangesAsync();
        return e;
    }

    /// <summary>
    /// Точка інтеграції для інших модулів (журнал ТО тощо): мітка на картах приладу (testCode = null — на всіх показниках).
    /// Ідемпотентно за (source, sourceRef). Без збереження — у транзакції виклику.
    /// </summary>
    public async Task<LabQcEvent> RegisterAsync(string analyzerId, string? testCode, string eventType, DateTime occurredAt, string description, string source, string? sourceRef, string? performedByName = null)
    {
        if (sourceRef != null)
        {
            var existing = _db.QcEvents.Local.FirstOrDefault(x => x.Source == source && x.SourceRef == sourceRef)
                ?? await _db.QcEvents.FirstOrDefaultAsync(x => x.Source == source && x.SourceRef == sourceRef);
            if (existing != null) return existing;
        }
        var e = new LabQcEvent
        {
            AnalyzerId = analyzerId, TestCode = testCode, EventType = eventType, OccurredAt = occurredAt, Description = Truncate(description, 1024),
            Source = source, SourceRef = sourceRef, PerformedById = NullIfEmpty(_current.EmployeeId), PerformedByName = performedByName ?? _current.FullName
        };
        _db.QcEvents.Add(e);
        _audit.Log("CREATE", "lab_qc_event", e.Id, null, new { e.AnalyzerId, e.TestCode, e.EventType, e.OccurredAt, e.Description, e.Source, e.SourceRef });
        return e;
    }

    public async Task DeleteAsync(string id)
    {
        var e = await _db.QcEvents.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Подія карти ВКЯ", id);
        if (e.Source != "MANUAL") throw new ConflictException("Подію створено іншим модулем — видаляється лише в журналі-джерелі");
        _db.QcEvents.Remove(e);
        _audit.Log("DELETE", "lab_qc_event", id, new { e.EventType, e.Description }, null);
        await _db.SaveChangesAsync();
    }

    /// <summary>Усі мітки для карти (прилад + показник) за період, хронологічно.</summary>
    public async Task<List<QcChartEvent>> ForChartAsync(string analyzerId, string? testCode, DateTime from, DateTime to)
    {
        var list = new List<QcChartEvent>();
        var names = new Dictionary<string, string?>();
        async Task<string?> Name(string? id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (!names.TryGetValue(id, out var n)) names[id] = n = await _db.Employees.AsNoTracking().Where(e => e.Id == id).Select(e => e.Caption).FirstOrDefaultAsync() ?? id;
            return n;
        }

        var stored = await _db.QcEvents.AsNoTracking()
            .Where(e => e.AnalyzerId == analyzerId && (testCode == null || e.TestCode == null || e.TestCode == testCode) && e.OccurredAt >= from && e.OccurredAt <= to).ToListAsync();
        list.AddRange(stored.Select(e => new QcChartEvent
        {
            Id = e.Id, AnalyzerId = e.AnalyzerId, TestCode = e.TestCode, EventType = e.EventType, At = e.OccurredAt, Description = e.Description,
            PerformedBy = e.PerformedByName, Source = e.Source, SourceRef = e.SourceRef
        }));

        var calibrations = await _db.Calibrations.AsNoTracking()
            .Where(c => c.AnalyzerId == analyzerId && (testCode == null || c.TestCode == null || c.TestCode == testCode) && c.PerformedAt >= from && c.PerformedAt <= to && c.RecordState != RecordStates.Deleted).ToListAsync();
        foreach (var c in calibrations)
            list.Add(new QcChartEvent
            {
                Id = c.Id, AnalyzerId = c.AnalyzerId, TestCode = c.TestCode, EventType = QcEventTypes.Calibration, At = c.PerformedAt,
                Description = $"Калібрування ({c.TestCode ?? "усі показники"}), калібратор {c.CalibratorName} лот {c.CalibratorLot}" + (c.Accepted ? "" : " — не прийнято"),
                PerformedBy = await Name(c.PerformedById), Source = "CALIBRATION", SourceRef = c.Id
            });

        var lockouts = await _db.Lockouts.AsNoTracking()
            .Where(l => l.AnalyzerId == analyzerId && (testCode == null || l.TestCode == null || l.TestCode == testCode) && ((l.StartedAt >= from && l.StartedAt <= to) || (l.ResolvedAt >= from && l.ResolvedAt <= to))).ToListAsync();
        foreach (var l in lockouts)
        {
            if (l.StartedAt >= from && l.StartedAt <= to)
                list.Add(new QcChartEvent { Id = l.Id + ":start", AnalyzerId = l.AnalyzerId, TestCode = l.TestCode, EventType = QcEventTypes.LockoutStarted, At = l.StartedAt, Description = l.Reason, Source = "LOCKOUT", SourceRef = l.Id });
            if (l.ResolvedAt is { } ra && ra >= from && ra <= to)
                list.Add(new QcChartEvent { Id = l.Id + ":resolve", AnalyzerId = l.AnalyzerId, TestCode = l.TestCode, EventType = QcEventTypes.LockoutResolved, At = ra, Description = $"Причина: {l.Cause}; дія: {l.Action}", PerformedBy = await Name(l.ResolvedById), Source = "LOCKOUT", SourceRef = l.Id });
        }

        var reagentLots = await _db.ReagentLots.AsNoTracking()
            .Where(r => r.AnalyzerId == analyzerId && (testCode == null || r.TestCode == null || r.TestCode == testCode) && r.OpenedAt >= from && r.OpenedAt <= to).ToListAsync();
        list.AddRange(reagentLots.Select(r => new QcChartEvent
        {
            Id = r.Id, AnalyzerId = analyzerId, TestCode = r.TestCode, EventType = QcEventTypes.ReagentLotChange, At = r.OpenedAt!.Value,
            Description = $"Відкрито лот реагенту {r.ReagentName} {r.LotNumber}", Source = "REAGENT_LOT", SourceRef = r.Id
        }));

        var newLots = await _db.QcMaterials.AsNoTracking().Include(m => m.Targets)
            .Where(m => m.AnalyzerId == analyzerId && m.PreviousMaterialId != null && m.CreatedOn >= from && m.CreatedOn <= to && (testCode == null || m.Targets.Any(t => t.TestCode == testCode))).ToListAsync();
        list.AddRange(newLots.Select(m => new QcChartEvent
        {
            Id = m.Id, AnalyzerId = analyzerId, TestCode = testCode, EventType = QcEventTypes.ControlLotChange, At = m.CreatedOn,
            Description = $"Новий лот контролю {m.Name}: {m.LotNumber}", Source = "CONTROL_LOT", SourceRef = m.Id
        }));

        foreach (var p in _providers)
            list.AddRange(await p.GetEventsAsync(analyzerId, testCode, from, to));

        return list.GroupBy(e => (e.Source, e.SourceRef ?? e.Id, e.EventType)).Select(g => g.First()).OrderBy(e => e.At).ToList();
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
