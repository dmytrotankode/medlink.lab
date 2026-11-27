// Автоматична реєстрація невідповідностей з процесів якості (FR-GAP-034.2): незадовільна ЗОЯ (FR-TL-004),
// неприйнятна зіставність приладів (FR-TL-006), σ < 3 (FR-QC-012), неприйнятна альтернативна оцінка (FR-TL-005).
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed partial class NonconformityService
{
    /// <summary>
    /// Загальна автоматична реєстрація: один запис на (source, sourceRef) — повторний виклик повертає наявний запис без дубля.
    /// Без збереження — у транзакції виклику.
    /// </summary>
    public async Task<LabNonconformity> RegisterQualityEventAsync(string source, string sourceRef, string stage, string severity, string description,
        string? analyzerId = null, string? testCode = null, string auditComment = "Автоматично: процес якості")
    {
        var existing = _db.Nonconformities.Local.FirstOrDefault(n => n.Source == source && n.SourceRef == sourceRef)
            ?? await _db.Nonconformities.FirstOrDefaultAsync(n => n.Source == source && n.SourceRef == sourceRef);
        if (existing != null) return existing;
        var now = DateTime.UtcNow;
        var n = new LabNonconformity
        {
            Number = await NextNumberAsync(now), DetectedAt = now, DetectedById = NullIfEmpty(_current.EmployeeId),
            Source = source, SourceRef = sourceRef, Stage = stage, Severity = severity,
            Description = Truncate(description, 4000)!, AnalyzerId = analyzerId, TestCode = testCode,
            DueDate = now.Date.AddDays(NonconformitySeverities.DefaultDueDays(severity))
        };
        _db.Nonconformities.Add(n);
        _audit.Log("CREATE_AUTO", AuditEntity, n.Id, null, Snapshot(n), auditComment);
        return n;
    }

    /// <summary>Чи є серед записів незакриті (OPEN / IN_PROGRESS / ACTION_TAKEN).</summary>
    public async Task<List<LabNonconformity>> ActiveOfAsync(IEnumerable<string> ids)
    {
        var list = ids.Where(i => !string.IsNullOrEmpty(i)).Distinct().ToList();
        if (list.Count == 0) return new();
        return await _db.Nonconformities.AsNoTracking().Where(n => list.Contains(n.Id) && NonconformityStatuses.Active.Contains(n.Status)).ToListAsync();
    }
}
