// Журнал невідповідностей — розширення CAPA (FR-GAP-034.1…034.8): аналіз причин і ризику, список коригувальних дій зі статусами й доказами,
// закриття лише завідувачем/відповідальним за якість і 409 CAPA_ACTIONS_OPEN, «Мої дії», бейдж і нагадування, звіт для аналізу з боку
// керівництва (ISO 15189 8.9), автоматична реєстрація з подій інших модулів (виправлення бланка, ЗОЯ, інцидент приладу, зіставність).
using System.Security.Cryptography;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class NonconformityActionRequest
{
    public string? Description { get; set; }
    public string? ResponsibleId { get; set; }
    public DateTime? DueDate { get; set; }
    /// <summary>PLANNED | DONE | CANCELLED.</summary>
    public string? Status { get; set; }
    public string? Comment { get; set; }
}

public sealed class NonconformitySettingsRequest
{
    public string? QualityManagerId { get; set; }
    public string? RejectionMode { get; set; }
    public string? RejectionReasonCodes { get; set; }
    public bool? GroupRejectionsDaily { get; set; }
    public int? ReminderDaysBefore { get; set; }
}

/// <summary>Подія іншого модуля, що автоматично створює невідповідність (FR-GAP-034.2). Повтор того самого (source, sourceRef) дубля не створює.</summary>
public sealed record NonconformityEvent(string Source, string SourceRef, string Description, string Severity = NonconformitySeverities.Medium,
    string? OrderId = null, string? AnalyzerId = null, string? TestCode = null, string? ResultId = null, string? RelatedRef = null, string? ImpactOnIssued = null);

public sealed partial class NonconformityService
{
    private const long MaxEvidenceBytes = 5_000_000;

    // ------------------------------------------------------------------ аналіз і рішення (034.1, 034.3, 034.5)

    private async Task ApplyExtendedAsync(LabNonconformity n, NonconformityRequest req)
    {
        if (req.DivisionId != null)
        {
            if (string.IsNullOrWhiteSpace(req.DivisionId)) n.DivisionId = null;
            else
            {
                var key = req.DivisionId.Trim();
                n.DivisionId = await _db.Divisions.AsNoTracking().Where(d => d.Id == key || d.Code == key).Select(d => d.Id).FirstOrDefaultAsync()
                    ?? throw ValidationException.Field("divisionId", $"Підрозділ «{key}» не знайдено");
            }
        }
        if (req.ResultId != null)
        {
            if (string.IsNullOrWhiteSpace(req.ResultId)) n.ResultId = null;
            else
            {
                var key = req.ResultId.Trim();
                var res = await _db.Results.AsNoTracking().Where(r => r.Id == key || r.OrderTestId == key).Select(r => new { r.Id, r.OrderTestId }).FirstOrDefaultAsync()
                    ?? throw ValidationException.Field("resultId", $"Результат «{key}» не знайдено");
                n.ResultId = res.Id;
                var ot = await _db.OrderTests.AsNoTracking().Where(t => t.Id == res.OrderTestId).Select(t => new { t.OrderId, t.TestCode }).FirstOrDefaultAsync();
                if (ot != null) { n.OrderId ??= ot.OrderId; n.TestCode ??= ot.TestCode; }
            }
        }
        if (req.RelatedRef != null) n.RelatedRef = Truncate(NullIfEmpty(req.RelatedRef), 160);
        if (req.ImpactOnIssued != null) n.ImpactOnIssued = Code(req.ImpactOnIssued, NonconformityAnalysis.Impacts, "impactOnIssued", "Вплив на видані результати");
        if (req.AnalysisMethod != null) n.AnalysisMethod = Code(req.AnalysisMethod, NonconformityAnalysis.Methods, "analysisMethod", "Метод аналізу");
        if (req.IshikawaCategory != null) n.IshikawaCategory = Code(req.IshikawaCategory, NonconformityAnalysis.IshikawaCategories, "ishikawaCategory", "Категорія Ішікави");
        if (req.RecurrenceRisk != null) n.RecurrenceRisk = Code(req.RecurrenceRisk, NonconformityAnalysis.Risks, "recurrenceRisk", "Ризик повторення");
        if (req.ActionRequired.HasValue) n.ActionRequired = req.ActionRequired;
        if (req.ActionNotRequiredReason != null) n.ActionNotRequiredReason = Truncate(NullIfEmpty(req.ActionNotRequiredReason), 2000);
        if (req.EffectivenessCheckDue.HasValue) n.EffectivenessCheckDue = req.EffectivenessCheckDue;
        if (n.ActionRequired == false && string.IsNullOrWhiteSpace(n.ActionNotRequiredReason))
            throw ValidationException.Field("actionNotRequiredReason", "Рішення «коригувальна дія не потрібна» — лише з обґрунтуванням");
    }

    /// <summary>409 CAPA_ACTIONS_OPEN: є заплановані (невиконані й не скасовані) дії.</summary>
    private static void EnsureActionsClosed(LabNonconformity n, List<LabNonconformityAction> actions)
    {
        var open = actions.Where(a => a.Status == NonconformityActionStatuses.Planned).OrderBy(a => a.No).ToList();
        if (open.Count > 0)
            throw new ConflictException($"Невідповідність {n.Number}: є невиконані коригувальні дії ({string.Join(", ", open.Select(a => "№" + a.No))}). Позначте їх виконаними або скасуйте.") { Code = "CAPA_ACTIONS_OPEN" };
    }

    /// <summary>Чи може поточний користувач закривати записи: право NonconformityClose (завідувач) або відповідальний за якість у налаштуваннях.</summary>
    private async Task<bool> CanCloseAsync()
    {
        if (_policy.Can(nameof(ApplicationOperations.NonconformityClose))) return true;
        var manager = await _db.Settings.AsNoTracking().Select(s => s.NcQualityManagerId).FirstOrDefaultAsync();
        return !string.IsNullOrEmpty(manager) && manager == _current.EmployeeId;
    }

    // ------------------------------------------------------------------ коригувальні дії (034.4)

    private async Task<List<object>> ActionsDtoAsync(string ncId)
    {
        var list = await _db.NonconformityActions.AsNoTracking().Where(a => a.NonconformityId == ncId).OrderBy(a => a.No)
            .Select(a => new LabNonconformityAction
            {
                Id = a.Id, NonconformityId = a.NonconformityId, No = a.No, Description = a.Description, ResponsibleId = a.ResponsibleId, DueDate = a.DueDate, Status = a.Status,
                DoneAt = a.DoneAt, DoneById = a.DoneById, Comment = a.Comment, EvidenceFileName = a.EvidenceFileName, EvidenceSha256 = a.EvidenceSha256, CreatedOn = a.CreatedOn
            }).ToListAsync();
        var ids = list.SelectMany(a => new[] { a.ResponsibleId, a.DoneById }).Where(x => x != null).Select(x => x!).Distinct().ToList();
        var names = ids.Count == 0 ? new() : await _db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        return list.Select(a => ActionDto(a, names)).ToList();
    }

    private static object ActionDto(LabNonconformityAction a, Dictionary<string, string> names, string? ncNumber = null, string? ncStatus = null) => new
    {
        a.Id, a.NonconformityId, nonconformityNumber = ncNumber, nonconformityStatus = ncStatus, a.No, a.Description, a.ResponsibleId, responsibleName = Name(names, a.ResponsibleId), a.DueDate,
        a.Status, statusLabel = NonconformityActionStatuses.Label(a.Status),
        isOverdue = a.Status == NonconformityActionStatuses.Planned && a.DueDate != null && a.DueDate < DateTime.UtcNow,
        a.DoneAt, a.DoneById, doneByName = Name(names, a.DoneById), a.Comment, hasEvidence = a.EvidenceSha256 != null, a.EvidenceFileName, a.EvidenceSha256,
        evidenceUrl = a.EvidenceSha256 != null ? $"/api/v1/lab/nonconformities/{a.NonconformityId}/actions/{a.Id}/evidence" : null, a.CreatedOn
    };

    private async Task<LabNonconformity> EditableAsync(string id)
    {
        var n = await _db.Nonconformities.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Невідповідність", id);
        if (NonconformityStatuses.Closed.Contains(n.Status))
            throw new ConflictException($"Невідповідність {n.Number} закрита (стан «{NonconformityStatuses.Label(n.Status)}») — зміни не допускаються.") { Code = "NC_CLOSED" };
        return n;
    }

    public async Task<object> AddActionAsync(string ncId, NonconformityActionRequest req)
    {
        var n = await EditableAsync(ncId);
        if (string.IsNullOrWhiteSpace(req.Description)) throw ValidationException.Field("description", "Опишіть коригувальну дію");
        var no = (await _db.NonconformityActions.Where(a => a.NonconformityId == ncId).MaxAsync(a => (int?)a.No) ?? 0) + 1;
        var a = new LabNonconformityAction
        {
            NonconformityId = ncId, No = no, Description = Truncate(req.Description.Trim(), 4000)!,
            ResponsibleId = await EmployeeOrNullAsync(req.ResponsibleId, "responsibleId") ?? n.ResponsibleId,
            DueDate = req.DueDate ?? n.DueDate ?? DateTime.UtcNow.Date.AddDays(NonconformitySeverities.DefaultDueDays(n.Severity)),
            Comment = Truncate(NullIfEmpty(req.Comment), 2000)
        };
        _db.NonconformityActions.Add(a);
        if (n.Status == NonconformityStatuses.Open) n.Status = NonconformityStatuses.InProgress; // призначення дій = запис у роботі
        n.ActionRequired ??= true;
        _audit.Log("NC_ACTION_ADD", AuditEntity, ncId, null, new { a.No, a.Description, a.ResponsibleId, a.DueDate });
        await _db.SaveChangesAsync();
        return await GetAsync(ncId);
    }

    public async Task<object> UpdateActionAsync(string ncId, string actionId, NonconformityActionRequest req)
    {
        await EditableAsync(ncId);
        var a = await _db.NonconformityActions.FirstOrDefaultAsync(x => x.Id == actionId && x.NonconformityId == ncId) ?? throw NotFoundException.For("Коригувальна дія", actionId);
        var before = new { a.Status, a.Description, a.ResponsibleId, a.DueDate, a.Comment };
        // відповідальний за дію може позначати власну дію виконаною без права редагування CAPA (FR-GAP-034.7 «Мої дії»)
        var ownOnly = !_policy.Can(nameof(ApplicationOperations.NonconformityUpdate));
        if (ownOnly && (a.ResponsibleId != _current.EmployeeId || req.Description != null || req.ResponsibleId != null || req.DueDate.HasValue))
            throw new OperationDeniedException("Змінювати коригувальні дії може лікар-лаборант або завідувач; відповідальний — лише позначити свою дію виконаною");
        if (req.Description != null)
        {
            if (string.IsNullOrWhiteSpace(req.Description)) throw ValidationException.Field("description", "Опис дії не може бути порожнім");
            a.Description = Truncate(req.Description.Trim(), 4000)!;
        }
        if (req.ResponsibleId != null) a.ResponsibleId = await EmployeeOrNullAsync(req.ResponsibleId, "responsibleId");
        if (req.DueDate.HasValue) { a.DueDate = req.DueDate; a.RemindedAt = null; }
        if (req.Comment != null) a.Comment = Truncate(NullIfEmpty(req.Comment), 2000);
        if (req.Status != null)
        {
            var st = Code(req.Status, NonconformityActionStatuses.All, "status", "Стан дії")!;
            if (a.Status != NonconformityActionStatuses.Planned && st != a.Status)
                throw new ConflictException($"Дія №{a.No} вже має стан «{NonconformityActionStatuses.Label(a.Status)}»") { Code = "NC_ACTION_CLOSED" };
            if (st == NonconformityActionStatuses.Cancelled && string.IsNullOrWhiteSpace(a.Comment)) throw ValidationException.Field("comment", "Вкажіть причину скасування дії");
            if (st == NonconformityActionStatuses.Done && a.Status != NonconformityActionStatuses.Done) { a.DoneAt = DateTime.UtcNow; a.DoneById = NullIfEmpty(_current.EmployeeId); }
            a.Status = st;
        }
        _audit.Log("NC_ACTION_UPDATE", AuditEntity, ncId, before, new { a.No, a.Status, a.Description, a.ResponsibleId, a.DueDate, a.Comment });
        await _db.SaveChangesAsync();
        return await GetAsync(ncId);
    }

    public async Task<object> AddEvidenceAsync(string ncId, string actionId, Stream content, string fileName, string? contentType)
    {
        await EditableAsync(ncId);
        var a = await _db.NonconformityActions.FirstOrDefaultAsync(x => x.Id == actionId && x.NonconformityId == ncId) ?? throw NotFoundException.For("Коригувальна дія", actionId);
        if (!_policy.Can(nameof(ApplicationOperations.NonconformityUpdate)) && a.ResponsibleId != _current.EmployeeId)
            throw new OperationDeniedException("Доказ виконання додає відповідальний за дію або лікар-лаборант");
        using var ms = new MemoryStream();
        await content.CopyToAsync(ms);
        if (ms.Length == 0) throw new ValidationException("Файл порожній");
        if (ms.Length > MaxEvidenceBytes) throw new ValidationException("Файл-доказ більший за 5 МБ");
        var bytes = ms.ToArray();
        a.EvidenceContent = bytes; a.EvidenceFileName = Path.GetFileName(fileName); a.EvidenceContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType;
        a.EvidenceSha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        _audit.Log("NC_EVIDENCE", AuditEntity, ncId, null, new { a.No, a.EvidenceFileName, a.EvidenceSha256, size = bytes.Length });
        await _db.SaveChangesAsync();
        return await GetAsync(ncId);
    }

    public async Task<(byte[] Content, string ContentType, string FileName)> EvidenceAsync(string ncId, string actionId)
    {
        var a = await _db.NonconformityActions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == actionId && x.NonconformityId == ncId) ?? throw NotFoundException.For("Коригувальна дія", actionId);
        if (a.EvidenceContent == null) throw NotFoundException.For("Доказ виконання", actionId);
        return (a.EvidenceContent, a.EvidenceContentType ?? "application/octet-stream", a.EvidenceFileName ?? "evidence");
    }

    /// <summary>«Мої дії» (034.7): заплановані дії поточного співробітника (або всі мої з includeDone), прострочені — першими.</summary>
    public async Task<object> MyActionsAsync(bool includeDone)
    {
        var me = _current.EmployeeId;
        var q = _db.NonconformityActions.AsNoTracking().Where(a => a.ResponsibleId == me);
        if (!includeDone) q = q.Where(a => a.Status == NonconformityActionStatuses.Planned);
        var list = await q.OrderBy(a => a.DueDate).ThenBy(a => a.No).Take(500).ToListAsync();
        var ncIds = list.Select(a => a.NonconformityId).Distinct().ToList();
        var ncs = await _db.Nonconformities.AsNoTracking().Where(n => ncIds.Contains(n.Id)).ToDictionaryAsync(n => n.Id, n => new { n.Number, n.Status });
        var names = await _db.Employees.AsNoTracking().Where(e => e.Id == me).ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        var now = DateTime.UtcNow;
        var items = list.Where(a => ncs.ContainsKey(a.NonconformityId))
            .OrderByDescending(a => a.Status == NonconformityActionStatuses.Planned && a.DueDate < now).ThenBy(a => a.DueDate)
            .Select(a => ActionDto(a, names, ncs[a.NonconformityId].Number, ncs[a.NonconformityId].Status)).ToList();
        return new { items, total = items.Count, overdue = list.Count(a => a.Status == NonconformityActionStatuses.Planned && a.DueDate != null && a.DueDate < now) };
    }

    /// <summary>Бейдж меню «Якість» (034.7): прострочені дії й записи, мої відкриті дії.</summary>
    public async Task<object> BadgeAsync()
    {
        var now = DateTime.UtcNow;
        var me = _current.EmployeeId;
        var activeIds = _db.Nonconformities.AsNoTracking().Where(n => NonconformityStatuses.Active.Contains(n.Status)).Select(n => n.Id);
        var overdueActions = await _db.NonconformityActions.AsNoTracking().CountAsync(a => a.Status == NonconformityActionStatuses.Planned && a.DueDate != null && a.DueDate < now && activeIds.Contains(a.NonconformityId));
        var overdueRecords = await _db.Nonconformities.AsNoTracking().CountAsync(n => NonconformityStatuses.Active.Contains(n.Status) && n.DueDate != null && n.DueDate < now);
        var myOpen = await _db.NonconformityActions.AsNoTracking().CountAsync(a => a.ResponsibleId == me && a.Status == NonconformityActionStatuses.Planned && activeIds.Contains(a.NonconformityId));
        var myOverdue = await _db.NonconformityActions.AsNoTracking().CountAsync(a => a.ResponsibleId == me && a.Status == NonconformityActionStatuses.Planned && a.DueDate != null && a.DueDate < now && activeIds.Contains(a.NonconformityId));
        return new { badge = overdueActions + overdueRecords, overdueActions, overdueRecords, myOpenActions = myOpen, myOverdueActions = myOverdue };
    }

    // ------------------------------------------------------------------ налаштування журналу

    public async Task<object> SettingsAsync()
    {
        var s = await _db.Settings.AsNoTracking().FirstOrDefaultAsync() ?? new LabSettings();
        var name = s.NcQualityManagerId == null ? null : await _db.Employees.AsNoTracking().Where(e => e.Id == s.NcQualityManagerId).Select(e => e.Caption).FirstOrDefaultAsync();
        return new
        {
            qualityManagerId = s.NcQualityManagerId, qualityManagerName = name, rejectionMode = s.NcRejectionMode, rejectionReasonCodes = s.NcRejectionReasonCodes,
            groupRejectionsDaily = s.NcGroupRejectionsDaily, reminderDaysBefore = s.NcReminderDaysBefore,
            categories = NonconformityCategories.All.Select(c => new { code = c, label = NonconformityCategories.Label(c) }),
            processSteps = NonconformityProcessSteps.All.Select(c => new { code = c, label = NonconformityProcessSteps.Label(c), stage = NonconformityProcessSteps.StageOf(c) }),
            ishikawaCategories = NonconformityAnalysis.IshikawaCategories.Select(c => new { code = c, label = NonconformityAnalysis.IshikawaLabel(c) })
        };
    }

    public async Task<object> UpdateSettingsAsync(NonconformitySettingsRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.NonconformityClose));
        var s = await _db.Settings.FirstOrDefaultAsync() ?? throw new ConflictException("Налаштування лабораторії не створено");
        var before = new { s.NcQualityManagerId, s.NcRejectionMode, s.NcRejectionReasonCodes, s.NcGroupRejectionsDaily, s.NcReminderDaysBefore };
        if (req.QualityManagerId != null) s.NcQualityManagerId = await EmployeeOrNullAsync(req.QualityManagerId, "qualityManagerId");
        if (req.RejectionMode != null) s.NcRejectionMode = Code(req.RejectionMode, new[] { "ALL", "LISTED", "NONE" }, "rejectionMode", "Реєстрація відбраковок") ?? "ALL";
        if (req.RejectionReasonCodes != null) s.NcRejectionReasonCodes = Truncate(NullIfEmpty(req.RejectionReasonCodes), 512);
        if (req.GroupRejectionsDaily.HasValue) s.NcGroupRejectionsDaily = req.GroupRejectionsDaily.Value;
        if (req.ReminderDaysBefore.HasValue) s.NcReminderDaysBefore = Math.Clamp(req.ReminderDaysBefore.Value, 0, 30);
        _audit.Log("UPDATE", "lab_settings", s.Id, before, new { s.NcQualityManagerId, s.NcRejectionMode, s.NcRejectionReasonCodes, s.NcGroupRejectionsDaily, s.NcReminderDaysBefore }, "Налаштування журналу невідповідностей");
        await _db.SaveChangesAsync();
        return await SettingsAsync();
    }

    // ------------------------------------------------------------------ нагадування відповідальним (034.7)

    /// <summary>
    /// Нагадування відповідальному за день (налаштування) до строку дії: службове сповіщення в загальну чергу доставки (e-mail/SMS співробітника),
    /// один раз на дію. Повертає кількість поставлених нагадувань.
    /// </summary>
    public async Task<int> SendRemindersAsync()
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var days = await _db.Settings.AsNoTracking().Select(s => (int?)s.NcReminderDaysBefore).FirstOrDefaultAsync() ?? 1;
        if (days <= 0) return 0;
        var until = now.AddDays(days);
        var activeIds = _db.Nonconformities.AsNoTracking().Where(n => NonconformityStatuses.Active.Contains(n.Status)).Select(n => n.Id);
        var due = await _db.NonconformityActions.Where(a => a.Status == NonconformityActionStatuses.Planned && a.RemindedAt == null && a.ResponsibleId != null
            && a.DueDate != null && a.DueDate <= until && activeIds.Contains(a.NonconformityId)).Take(200).ToListAsync();
        if (due.Count == 0) return 0;
        var ncIds = due.Select(a => a.NonconformityId).Distinct().ToList();
        var numbers = await _db.Nonconformities.AsNoTracking().Where(n => ncIds.Contains(n.Id)).ToDictionaryAsync(n => n.Id, n => n.Number);
        var empIds = due.Select(a => a.ResponsibleId!).Distinct().ToList();
        var employees = await _db.Employees.AsNoTracking().Include(e => e.Person).Where(e => empIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id);
        var sent = 0;
        foreach (var a in due)
        {
            a.RemindedAt = now;
            var channels = Notifications.NotifyQueue.StaffChannels(employees.GetValueOrDefault(a.ResponsibleId!)?.Person);
            if (channels.Count == 0) channels.Add(Notifications.NotifyChannels.Email); // без контактів — запис «немає контакту» в журналі доставки
            var overdue = a.DueDate < now;
            var text = $"{(overdue ? "Прострочено" : "Наближається строк")} коригувальної дії №{a.No} невідповідності {numbers.GetValueOrDefault(a.NonconformityId)}: строк {a.DueDate:dd.MM.yyyy}.";
            foreach (var ch in channels.Take(1))
                if (await Notifications.NotifyQueue.EnqueueStaffAsync(_db, Notifications.NotifyRecipients.Staff, a.ResponsibleId!, "", null, ch, Notifications.NotifyTemplates.CapaReminder,
                        text, "/laboratory/nonconformities?mine=true", $"capa-reminder:{a.Id}:{a.DueDate:yyyyMMdd}", now) != null) sent++;
        }
        await _db.SaveChangesAsync();
        return sent;
    }

    // ------------------------------------------------------------------ звіт для аналізу з боку керівництва (034.8)

    /// <summary>
    /// Звіт за період (дата виявлення): розподіл за категоріями, етапами, кроками, підрозділами, приладами, важкістю; середній час до закриття, днів;
    /// частка повторних (та сама категорія й об'єкт — прилад/показник/підрозділ — протягом 90 днів до запису); прострочені дії.
    /// </summary>
    public async Task<ReportTable> ReviewReportAsync(DateTime? from, DateTime? to)
    {
        var f = from ?? DateTime.UtcNow.Date.AddMonths(-3);
        var t = to.HasValue ? (to.Value.TimeOfDay == TimeSpan.Zero ? to.Value.Date.AddDays(1) : to.Value) : DateTime.UtcNow.Date.AddDays(1);
        var items = await _db.Nonconformities.AsNoTracking().Where(n => n.DetectedAt >= f && n.DetectedAt < t).ToListAsync();
        var history = await _db.Nonconformities.AsNoTracking().Where(n => n.DetectedAt >= f.AddDays(-90) && n.DetectedAt < t && n.Status != NonconformityStatuses.Cancelled)
            .Select(n => new { n.Id, n.DetectedAt, n.Category, n.Source, n.Stage, n.AnalyzerId, n.TestCode, n.DivisionId }).ToListAsync();
        var ids = items.Select(n => n.Id).ToList();
        var actions = await _db.NonconformityActions.AsNoTracking().Where(a => ids.Contains(a.NonconformityId)).Select(a => new { a.NonconformityId, a.Status, a.DueDate }).ToListAsync();
        var analyzers = await _db.Analyzers.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Name ?? a.Code ?? a.Id);
        var divisions = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name ?? d.Code);
        var now = DateTime.UtcNow;
        string Cat(LabNonconformity n) => n.Category ?? NonconformityCategories.FromSource(n.Source, n.Stage);
        string? ObjectKey(string? analyzer, string? test, string? division) => analyzer ?? test ?? division;
        bool Repeated(LabNonconformity n)
        {
            var key = ObjectKey(n.AnalyzerId, n.TestCode, n.DivisionId);
            if (key == null) return false;
            var cat = Cat(n);
            return history.Any(h => h.Id != n.Id && h.DetectedAt < n.DetectedAt && h.DetectedAt >= n.DetectedAt.AddDays(-90)
                && (h.Category ?? NonconformityCategories.FromSource(h.Source, h.Stage)) == cat && ObjectKey(h.AnalyzerId, h.TestCode, h.DivisionId) == key);
        }
        var live = items.Where(n => n.Status != NonconformityStatuses.Cancelled).ToList();
        Dictionary<string, object?> Row(string section, string key, List<LabNonconformity> g)
        {
            var closed = g.Where(n => n.ClosedAt != null && n.Status != NonconformityStatuses.Cancelled).Select(n => (n.ClosedAt!.Value - n.DetectedAt).TotalDays).ToList();
            var gIds = g.Select(n => n.Id).ToHashSet();
            return new Dictionary<string, object?>
            {
                ["section"] = section, ["key"] = key, ["count"] = g.Count, ["open"] = g.Count(n => NonconformityStatuses.Active.Contains(n.Status)),
                ["closed"] = closed.Count, ["avgDaysToClose"] = closed.Count == 0 ? null : Math.Round(closed.Average(), 1),
                ["repeatedPct"] = g.Count == 0 ? 0 : Math.Round(100.0 * g.Count(Repeated) / g.Count, 1),
                ["overdueActions"] = actions.Count(a => gIds.Contains(a.NonconformityId) && a.Status == NonconformityActionStatuses.Planned && a.DueDate != null && a.DueDate < now),
                ["critical"] = g.Count(n => n.Severity == NonconformitySeverities.Critical || n.Severity == NonconformitySeverities.High)
            };
        }
        var rows = new List<Dictionary<string, object?>>();
        void Section(string title, Func<LabNonconformity, string?> by, Func<string, string> label)
        {
            foreach (var g in live.GroupBy(n => by(n) ?? "—").OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
                rows.Add(Row(title, g.Key == "—" ? "Не вказано" : label(g.Key), g.ToList()));
        }
        Section("Категорія", Cat, k => NonconformityCategories.Label(k));
        Section("Етап", n => n.Stage, NonconformityStages.Label);
        Section("Крок процесу", n => n.ProcessStep, k => NonconformityProcessSteps.Label(k));
        Section("Підрозділ", n => n.DivisionId, k => divisions.GetValueOrDefault(k, k));
        Section("Прилад", n => n.AnalyzerId, k => analyzers.GetValueOrDefault(k, k));
        Section("Важкість", n => n.Severity, NonconformitySeverities.Label);
        var total = Row("Разом", "", live);
        return new ReportTable
        {
            Type = "capa-review",
            Title = $"Аналіз невідповідностей з боку керівництва · {f:dd.MM.yyyy}–{t.AddDays(-1):dd.MM.yyyy}",
            Columns = new()
            {
                new("section", "Розріз"), new("key", "Значення"), new("count", "Записів", true), new("open", "Незакритих", true), new("closed", "Закрито", true),
                new("avgDaysToClose", "Середній час до закриття, днів", true), new("repeatedPct", "Повторних, %", true), new("overdueActions", "Прострочених дій", true),
                new("critical", "Високої й критичної важкості", true)
            },
            Rows = rows, TotalRow = total,
            Note = $"Без скасованих записів (скасовано за період: {items.Count(n => n.Status == NonconformityStatuses.Cancelled)}). Повторний — та сама категорія й об'єкт (прилад, показник або підрозділ) протягом 90 днів до запису. ISO 15189 8.9"
        };
    }

    public async Task LogReviewRunAsync(DateTime? from, DateTime? to, string format, int rows)
    {
        _db.ReportRuns.Add(new LabReportRun
        {
            ReportType = "capa-review", ParamsJson = System.Text.Json.JsonSerializer.Serialize(new { from, to }), RunBy = _current.EmployeeId, Format = format, Rows = rows
        });
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ автоматична реєстрація з подій інших модулів (034.2)

    /// <summary>
    /// Невідповідність із події (виправлення бланка після видачі, незадовільна ЗОЯ, інцидент приладу з впливом, неприйнятна зіставність).
    /// Без SaveChanges (транзакція виклику); повтор того самого (source, sourceRef) повертає наявний запис.
    /// </summary>
    public async Task<LabNonconformity> RegisterEventAsync(NonconformityEvent e)
    {
        if (!NonconformitySources.Automatic.Contains(e.Source)) throw new ArgumentException($"Джерело {e.Source} не є автоматичним", nameof(e));
        var existing = _db.Nonconformities.Local.FirstOrDefault(n => n.Source == e.Source && n.SourceRef == e.SourceRef)
            ?? await _db.Nonconformities.FirstOrDefaultAsync(n => n.Source == e.Source && n.SourceRef == e.SourceRef);
        if (existing != null) return existing;
        var now = DateTime.UtcNow;
        var stage = e.Source switch
        {
            NonconformitySources.ResultCorrection => NonconformityStages.Postanalytical,
            _ => NonconformityStages.Analytical
        };
        var n = new LabNonconformity
        {
            Number = await NextNumberAsync(now), DetectedAt = now, DetectedById = NullIfEmpty(_current.EmployeeId),
            Source = e.Source, SourceRef = Truncate(e.SourceRef, 160), Stage = stage, Severity = e.Severity, Category = NonconformityCategories.FromSource(e.Source, stage),
            ProcessStep = e.Source == NonconformitySources.ResultCorrection ? NonconformityProcessSteps.Reporting : NonconformityProcessSteps.Testing,
            Description = Truncate(e.Description, 4000)!, OrderId = e.OrderId, AnalyzerId = e.AnalyzerId, TestCode = e.TestCode, ResultId = e.ResultId,
            RelatedRef = Truncate(e.RelatedRef, 160), ImpactOnIssued = e.ImpactOnIssued ?? (e.Source == NonconformitySources.ResultCorrection ? "YES" : "UNKNOWN"),
            DueDate = now.Date.AddDays(NonconformitySeverities.DefaultDueDays(e.Severity))
        };
        _db.Nonconformities.Add(n);
        _audit.Log("CREATE_AUTO", AuditEntity, n.Id, null, Snapshot(n), $"Автоматично: {NonconformitySources.Label(e.Source)}");
        return n;
    }

    /// <summary>Протокол розблокування lockout ВКЯ (FR-QC-005) стає «невідкладною дією» запису QC_LOCKOUT; причина — коренева причина, якщо її ще немає.</summary>
    public async Task ApplyLockoutResolutionAsync(LabAnalyzerLockout lockout, string cause, string action)
    {
        var n = _db.Nonconformities.Local.FirstOrDefault(x => x.Source == NonconformitySources.QcLockout && x.SourceRef == lockout.Id)
            ?? await _db.Nonconformities.FirstOrDefaultAsync(x => x.Source == NonconformitySources.QcLockout && x.SourceRef == lockout.Id);
        if (n == null || NonconformityStatuses.Closed.Contains(n.Status)) return;
        var before = new { n.ImmediateCorrection, n.RootCause };
        n.ImmediateCorrection = Truncate($"Протокол розблокування {DateTime.UtcNow:dd.MM.yyyy HH:mm}: {action}", 4000);
        n.RootCause ??= Truncate(cause, 4000);
        _audit.Log("UPDATE", AuditEntity, n.Id, before, new { n.ImmediateCorrection, n.RootCause }, "Протокол розблокування ВКЯ");
    }
}
