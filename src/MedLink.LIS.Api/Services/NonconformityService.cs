// Журнал невідповідностей і коригувальних дій (CAPA): ISO 15189 §7.5, §8.7; FR-GAP-034.
// Ручна реєстрація, редагування аналізу причин і CAPA, переходи стану з перевірками, лічильники.
// Автоматична реєстрація — з відбраковки пробірки (SampleService.RejectAsync) і блокування приладу за ВКЯ (QcService):
// запис додається в той самий DbContext до SaveChanges виклику, тож зберігається однією транзакцією з подією-джерелом.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class NonconformityRequest
{
    public DateTime? DetectedAt { get; set; }
    public string? DetectedById { get; set; }
    public string? Source { get; set; }
    public string? Stage { get; set; }
    public string? Severity { get; set; }
    public string? Description { get; set; }
    public string? OrderId { get; set; }
    /// <summary>Пробірка: id або штрихкод.</summary>
    public string? SampleId { get; set; }
    public string? AnalyzerId { get; set; }
    public string? TestCode { get; set; }
    public string? ImmediateCorrection { get; set; }
    public string? RootCause { get; set; }
    public string? CorrectiveAction { get; set; }
    public string? ResponsibleId { get; set; }
    public DateTime? DueDate { get; set; }
    public string? EffectivenessNote { get; set; }
    // FR-GAP-034.1, 034.3, 034.5
    public string? Category { get; set; }
    public string? ProcessStep { get; set; }
    public string? DivisionId { get; set; }
    public string? ResultId { get; set; }
    public string? RelatedRef { get; set; }
    public string? ImpactOnIssued { get; set; }
    public string? AnalysisMethod { get; set; }
    public string? IshikawaCategory { get; set; }
    public string? RecurrenceRisk { get; set; }
    public bool? ActionRequired { get; set; }
    public string? ActionNotRequiredReason { get; set; }
    public DateTime? EffectivenessCheckDue { get; set; }
}

public sealed class NonconformityTransitionRequest
{
    public string To { get; set; } = "";
    public string? Comment { get; set; }
    /// <summary>Коригувальна дія — можна передати разом із переходом в ACTION_TAKEN.</summary>
    public string? CorrectiveAction { get; set; }
    /// <summary>Висновок перевірки результативності — для VERIFIED_EFFECTIVE / CLOSED_INEFFECTIVE.</summary>
    public string? EffectivenessNote { get; set; }
}

public sealed partial class NonconformityService
{
    public const string NumeratorCode = "lab_nonconformity_number";
    public const string DefaultMask = "NC-{yy}-{00000}";
    private const string AuditEntity = "lab_nonconformity";

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly Domain.IRolePolicy _policy;
    private readonly TimeProvider _clock;

    public NonconformityService(LisDbContext db, IAuditService audit, ICurrentEmployee current, Domain.IRolePolicy policy, TimeProvider clock)
    {
        _db = db; _audit = audit; _current = current; _policy = policy; _clock = clock;
    }

    // ------------------------------------------------------------------ читання

    public async Task<PagedResult<object>> ListAsync(string? status, string? source, string? stage, string? severity, DateTime? from, DateTime? to, bool? overdue, string? search, PagingQuery paging,
        string? category = null, string? responsibleId = null, bool? mine = null)
    {
        var q = _db.Nonconformities.AsNoTracking().AsQueryable();
        var categories = Split(category);
        if (categories.Count > 0) q = q.Where(n => n.Category != null && categories.Contains(n.Category));
        if (!string.IsNullOrWhiteSpace(responsibleId))
        {
            var rid = responsibleId.Trim();
            q = q.Where(n => n.ResponsibleId == rid || _db.NonconformityActions.Any(a => a.NonconformityId == n.Id && a.ResponsibleId == rid));
        }
        if (mine == true)
        {
            var me = _current.EmployeeId;
            q = q.Where(n => n.ResponsibleId == me || n.DetectedById == me || _db.NonconformityActions.Any(a => a.NonconformityId == n.Id && a.ResponsibleId == me));
        }
        var statuses = Split(status);
        if (statuses.Count > 0) q = q.Where(n => statuses.Contains(n.Status));
        var sources = Split(source);
        if (sources.Count > 0) q = q.Where(n => sources.Contains(n.Source));
        var stages = Split(stage);
        if (stages.Count > 0) q = q.Where(n => stages.Contains(n.Stage));
        var severities = Split(severity);
        if (severities.Count > 0) q = q.Where(n => severities.Contains(n.Severity));
        if (from.HasValue) q = q.Where(n => n.DetectedAt >= from.Value);
        if (to.HasValue)
        {
            var t = to.Value.TimeOfDay == TimeSpan.Zero ? to.Value.Date.AddDays(1) : to.Value.AddTicks(1); // «по» без часу включає весь день
            q = q.Where(n => n.DetectedAt < t);
        }
        if (overdue == true)
        {
            var now = DateTime.UtcNow;
            q = q.Where(n => NonconformityStatuses.Active.Contains(n.Status) && ((n.DueDate != null && n.DueDate < now)
                || _db.NonconformityActions.Any(a => a.NonconformityId == n.Id && a.Status == NonconformityActionStatuses.Planned && a.DueDate != null && a.DueDate < now)));
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            // lower() у PostgreSQL з локаллю C не змінює кирилицю — шукаємо і за введеним текстом без зміни регістру
            var raw = search.Trim();
            var s = raw.ToLower();
            q = q.Where(n => n.Number.ToLower().Contains(s) || n.Description.ToLower().Contains(s) || n.Description.Contains(raw)
                || (n.SampleBarcode != null && n.SampleBarcode.ToLower().Contains(s))
                || (n.RootCause != null && n.RootCause.ToLower().Contains(s))
                || (n.CorrectiveAction != null && n.CorrectiveAction.ToLower().Contains(s)));
        }
        var total = await q.CountAsync();
        var page = await q.OrderByDescending(n => n.DetectedAt).ThenByDescending(n => n.Number)
            .Skip((paging.SafePage - 1) * paging.SafePageSize).Take(paging.SafePageSize).ToListAsync();
        var refs = await RefsAsync(page);
        return new PagedResult<object> { Items = page.Select(n => (object)ToDto(n, refs)).ToList(), Total = total, Page = paging.SafePage, PageSize = paging.SafePageSize };
    }

    public async Task<object> GetAsync(string id)
    {
        var n = await _db.Nonconformities.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Невідповідність", id);
        var refs = await RefsAsync(new List<LabNonconformity> { n });
        var history = await _db.AuditLog.AsNoTracking().Where(a => a.Entity == AuditEntity && a.EntityId == id).OrderBy(a => a.At)
            .Select(a => new { a.Action, a.At, a.UserId, a.UserName, a.BeforeJson, a.AfterJson, a.Comment }).ToListAsync();
        var dto = ToDto(n, refs);
        return new
        {
            item = dto,
            actions = await ActionsDtoAsync(id),
            canClose = await CanCloseAsync(),
            allowedTransitions = NonconformityStatuses.AllowedFrom(n.Status).Select(s => new { status = s, label = NonconformityStatuses.Label(s) }),
            history = history.Select(h => new { action = h.Action, actionLabel = ActionLabel(h.Action), at = h.At, h.UserId, userName = h.UserName, before = h.BeforeJson, after = h.AfterJson, comment = h.Comment })
        };
    }

    /// <summary>Лічильники: відкриті, прострочені, за джерелом/етапом/тяжкістю (серед відкритих) і за станом (усі).</summary>
    public async Task<object> SummaryAsync()
    {
        var now = DateTime.UtcNow;
        var active = _db.Nonconformities.AsNoTracking().Where(n => NonconformityStatuses.Active.Contains(n.Status));
        var open = await active.CountAsync();
        var overdue = await active.CountAsync(n => n.DueDate != null && n.DueDate < now);
        var bySource = await active.GroupBy(n => n.Source).Select(g => new { key = g.Key, count = g.Count() }).ToListAsync();
        var byStage = await active.GroupBy(n => n.Stage).Select(g => new { key = g.Key, count = g.Count() }).ToListAsync();
        var bySeverity = await active.GroupBy(n => n.Severity).Select(g => new { key = g.Key, count = g.Count() }).ToListAsync();
        var byStatus = await _db.Nonconformities.AsNoTracking().GroupBy(n => n.Status).Select(g => new { key = g.Key, count = g.Count() }).ToListAsync();
        return new
        {
            open, overdue,
            bySource = bySource.ToDictionary(x => x.key, x => x.count),
            byStage = byStage.ToDictionary(x => x.key, x => x.count),
            bySeverity = bySeverity.ToDictionary(x => x.key, x => x.count),
            byStatus = byStatus.ToDictionary(x => x.key, x => x.count)
        };
    }

    // ------------------------------------------------------------------ запис

    public async Task<object> CreateAsync(NonconformityRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Description)) throw ValidationException.Field("description", "Опишіть невідповідність");
        var source = Code(req.Source, NonconformitySources.All, "source", "Джерело") ?? NonconformitySources.Manual;
        if (NonconformitySources.Automatic.Contains(source))
            throw ValidationException.Field("source", $"Джерело «{NonconformitySources.Label(source)}» реєструє система автоматично; для ручного запису оберіть інше джерело");
        var step = Code(req.ProcessStep, NonconformityProcessSteps.All, "processStep", "Крок процесу");
        var stage = Code(req.Stage, NonconformityStages.All, "stage", "Етап процесу") ?? (step != null ? NonconformityProcessSteps.StageOf(step) : null)
            ?? throw ValidationException.Field("stage", "Вкажіть етап процесу");
        var severity = Code(req.Severity, NonconformitySeverities.All, "severity", "Тяжкість") ?? NonconformitySeverities.Medium;
        var detectedAt = req.DetectedAt ?? DateTime.UtcNow;
        var n = new LabNonconformity
        {
            Number = await NextNumberAsync(detectedAt),
            DetectedAt = detectedAt,
            DetectedById = await EmployeeOrNullAsync(req.DetectedById, "detectedById") ?? NullIfEmpty(_current.EmployeeId),
            Source = source, Stage = stage, Severity = severity,
            Description = req.Description.Trim(),
            TestCode = NullIfEmpty(req.TestCode),
            ImmediateCorrection = NullIfEmpty(req.ImmediateCorrection), RootCause = NullIfEmpty(req.RootCause), CorrectiveAction = NullIfEmpty(req.CorrectiveAction),
            ResponsibleId = await EmployeeOrNullAsync(req.ResponsibleId, "responsibleId"),
            DueDate = req.DueDate ?? detectedAt.Date.AddDays(NonconformitySeverities.DefaultDueDays(severity))
        };
        n.ProcessStep = step;
        n.Category = Code(req.Category, NonconformityCategories.All, "category", "Категорія") ?? NonconformityCategories.FromSource(source, stage);
        await ApplyExtendedAsync(n, req);
        await ApplyLinksAsync(n, req);
        _db.Nonconformities.Add(n);
        _audit.Log("CREATE", AuditEntity, n.Id, null, Snapshot(n));
        await _db.SaveChangesAsync();
        return await GetAsync(n.Id);
    }

    public async Task<object> UpdateAsync(string id, NonconformityRequest req)
    {
        var n = await _db.Nonconformities.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Невідповідність", id);
        if (NonconformityStatuses.Closed.Contains(n.Status))
            throw new ConflictException($"Невідповідність {n.Number} закрита (стан «{NonconformityStatuses.Label(n.Status)}») — зміни не допускаються. Нерезультативну спочатку відкрийте повторно.") { Code = "NC_CLOSED" };
        var before = Snapshot(n);
        if (req.Description != null)
        {
            if (string.IsNullOrWhiteSpace(req.Description)) throw ValidationException.Field("description", "Опис невідповідності не може бути порожнім");
            n.Description = req.Description.Trim();
        }
        if (req.Source != null)
        {
            var source = Code(req.Source, NonconformitySources.All, "source", "Джерело")!;
            if (source != n.Source && (n.SourceRef != null || NonconformitySources.Automatic.Contains(source)))
                throw ValidationException.Field("source", "Джерело автоматично зареєстрованої невідповідності не змінюється, а автоматичне джерело не обирається вручну");
            n.Source = source;
        }
        if (req.Stage != null) n.Stage = Code(req.Stage, NonconformityStages.All, "stage", "Етап процесу")!;
        if (req.Severity != null) n.Severity = Code(req.Severity, NonconformitySeverities.All, "severity", "Тяжкість")!;
        if (req.DetectedAt.HasValue) n.DetectedAt = req.DetectedAt.Value;
        if (req.DetectedById != null) n.DetectedById = await EmployeeOrNullAsync(req.DetectedById, "detectedById");
        if (req.TestCode != null) n.TestCode = NullIfEmpty(req.TestCode);
        if (req.ImmediateCorrection != null) n.ImmediateCorrection = NullIfEmpty(req.ImmediateCorrection);
        if (req.RootCause != null) n.RootCause = NullIfEmpty(req.RootCause);
        if (req.CorrectiveAction != null) n.CorrectiveAction = NullIfEmpty(req.CorrectiveAction);
        if (req.ResponsibleId != null) n.ResponsibleId = await EmployeeOrNullAsync(req.ResponsibleId, "responsibleId");
        if (req.DueDate.HasValue) n.DueDate = req.DueDate;
        if (req.EffectivenessNote != null) n.EffectivenessNote = NullIfEmpty(req.EffectivenessNote);
        if (req.Category != null) n.Category = Code(req.Category, NonconformityCategories.All, "category", "Категорія") ?? n.Category;
        if (req.ProcessStep != null) n.ProcessStep = Code(req.ProcessStep, NonconformityProcessSteps.All, "processStep", "Крок процесу");
        await ApplyExtendedAsync(n, req);
        await ApplyLinksAsync(n, req);
        _audit.Log("UPDATE", AuditEntity, n.Id, before, Snapshot(n));
        await _db.SaveChangesAsync();
        return await GetAsync(n.Id);
    }

    public async Task<object> TransitionAsync(string id, NonconformityTransitionRequest req)
    {
        var to = Code(req.To, NonconformityStatuses.All, "to", "Стан") ?? throw ValidationException.Field("to", "Вкажіть новий стан");
        var n = await _db.Nonconformities.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Невідповідність", id);
        var from = n.Status;
        var allowed = NonconformityStatuses.AllowedFrom(from);
        if (!allowed.Contains(to))
            throw new ConflictException($"Перехід невідповідності {n.Number} зі стану «{NonconformityStatuses.Label(from)}» у «{NonconformityStatuses.Label(to)}» не дозволено. "
                + (allowed.Length == 0 ? "Запис закритий, подальші зміни стану неможливі." : "Дозволено: " + string.Join(", ", allowed.Select(s => $"«{NonconformityStatuses.Label(s)}»")) + "."))
            { Code = "NC_TRANSITION_NOT_ALLOWED" };
        var comment = NullIfEmpty(req.Comment);
        var now = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(req.CorrectiveAction)) n.CorrectiveAction = req.CorrectiveAction.Trim();
        if (!string.IsNullOrWhiteSpace(req.EffectivenessNote)) n.EffectivenessNote = req.EffectivenessNote.Trim();
        var actions = await _db.NonconformityActions.AsNoTracking().Where(a => a.NonconformityId == n.Id).ToListAsync();
        switch (to)
        {
            case NonconformityStatuses.ActionTaken:
                if (n.ActionRequired == false)
                {
                    // FR-GAP-034.3: коригувальна дія не потрібна — лише з обґрунтуванням
                    if (string.IsNullOrWhiteSpace(n.ActionNotRequiredReason)) throw ValidationException.Field("actionNotRequiredReason", "Обґрунтуйте, чому коригувальна дія не потрібна");
                    break;
                }
                if (string.IsNullOrWhiteSpace(n.CorrectiveAction) && actions.Count(a => a.Status != NonconformityActionStatuses.Cancelled) == 0)
                    throw ValidationException.Field("correctiveAction", "Щоб позначити дію виконаною, опишіть коригувальну дію (CAPA)");
                if (string.IsNullOrWhiteSpace(n.RootCause)) throw ValidationException.Field("rootCause", "Без аналізу кореневої причини запис не переходить до виконаних дій");
                EnsureActionsClosed(n, actions);
                n.EffectivenessCheckDue ??= now.Date.AddMonths(2);
                break;
            case NonconformityStatuses.VerifiedEffective:
            case NonconformityStatuses.ClosedIneffective:
                if (to == NonconformityStatuses.VerifiedEffective)
                {
                    // FR-GAP-034.6: закриває завідувач (право NonconformityClose) або відповідальний за якість; усі дії виконані або скасовані
                    if (!await CanCloseAsync()) throw new OperationDeniedException("Закрити запис CAPA може завідувач лабораторії або відповідальний за якість (налаштування журналу невідповідностей)");
                    EnsureActionsClosed(n, actions);
                }
                if (string.IsNullOrWhiteSpace(n.EffectivenessNote)) throw ValidationException.Field("effectivenessNote", "Опишіть результат перевірки результативності коригувальної дії");
                n.VerifiedById = NullIfEmpty(_current.EmployeeId); n.VerifiedAt = now; n.ClosedAt = now;
                break;
            case NonconformityStatuses.Cancelled:
                if (comment == null) throw ValidationException.Field("comment", "Вкажіть причину скасування");
                n.ClosedAt = now;
                break;
            case NonconformityStatuses.InProgress when from == NonconformityStatuses.ClosedIneffective:
                if (comment == null) throw ValidationException.Field("comment", "Вкажіть, що буде зроблено інакше при повторному відкритті");
                n.ClosedAt = null; n.VerifiedAt = null; n.VerifiedById = null; n.EffectivenessNote = null; // новий цикл CAPA; попередній висновок — в історії
                break;
        }
        n.Status = to;
        _audit.Log("NC_TRANSITION", AuditEntity, n.Id, new { status = from }, new { status = to, n.CorrectiveAction, n.EffectivenessNote }, Truncate(comment, 512));
        await _db.SaveChangesAsync();
        return await GetAsync(n.Id);
    }

    // ------------------------------------------------------------------ автоматична реєстрація (без збереження — у транзакції виклику)

    /// <summary>Відбраковка пробірки → невідповідність преаналітичного етапу. Повторний виклик для тієї самої відбраковки нічого не додає.</summary>
    public async Task<LabNonconformity?> RegisterSampleRejectionAsync(LabOrderSample sample, string reason, string? reasonCode)
    {
        var settings = await _db.Settings.AsNoTracking().FirstOrDefaultAsync() ?? new LabSettings();
        // FR-GAP-034.2: налаштування — кожна відбраковка, лише причини зі списку або жодна
        if (settings.NcRejectionMode == "NONE") return null;
        if (settings.NcRejectionMode == "LISTED")
        {
            var listed = (settings.NcRejectionReasonCodes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (reasonCode == null || !listed.Contains(reasonCode, StringComparer.OrdinalIgnoreCase)) return null;
        }
        var now = DateTime.UtcNow;
        var departmentId = sample.Order?.DepartmentId ?? await _db.Orders.AsNoTracking().Where(o => o.Id == sample.OrderId).Select(o => o.DepartmentId).FirstOrDefaultAsync();
        if (settings.NcGroupRejectionsDaily)
        {
            // однакова причина того самого пункту за добу — один запис із лічильником подій
            var groupRef = Truncate($"GROUP:{departmentId ?? "-"}:{reasonCode ?? reason}:{now:yyyyMMdd}", 160)!;
            var existing = _db.Nonconformities.Local.FirstOrDefault(n => n.Source == NonconformitySources.SampleRejection && n.SourceRef == groupRef)
                ?? await _db.Nonconformities.FirstOrDefaultAsync(n => n.Source == NonconformitySources.SampleRejection && n.SourceRef == groupRef);
            if (existing != null)
            {
                if (existing.Description.Contains(sample.Barcode)) return existing;
                existing.OccurrenceCount++;
                existing.Description = Truncate(existing.Description + $"\nВідбраковано пробірку {sample.Barcode}" + (sample.Order?.OrderNumber is { Length: > 0 } n2 ? $" (замовлення {n2})" : ""), 4000)!;
                _audit.Log("NC_OCCURRENCE", AuditEntity, existing.Id, null, new { existing.OccurrenceCount, sample.Barcode }, "Додано однакову відбраковку пункту за добу");
                return existing;
            }
            var g = await NewRejectionAsync(sample, reason, reasonCode, now, groupRef, departmentId);
            return g;
        }
        var sourceRef = $"{sample.Id}:{sample.Barcode}";
        if (await ExistsAsync(NonconformitySources.SampleRejection, sourceRef)) return null;
        return await NewRejectionAsync(sample, reason, reasonCode, now, sourceRef, departmentId);
    }

    private async Task<LabNonconformity> NewRejectionAsync(LabOrderSample sample, string reason, string? reasonCode, DateTime now, string sourceRef, string? departmentId)
    {
        var n = new LabNonconformity
        {
            Number = await NextNumberAsync(now), DetectedAt = now, DetectedById = NullIfEmpty(_current.EmployeeId),
            Source = NonconformitySources.SampleRejection, SourceRef = sourceRef,
            Stage = NonconformityStages.Preanalytical, Severity = NonconformitySeverities.Medium,
            Description = Truncate($"Відбраковано пробірку {sample.Barcode}" + (sample.Order?.OrderNumber is { Length: > 0 } num ? $" (замовлення {num})" : "") + $": {reason}" + (reasonCode != null ? $" [код {reasonCode}]" : ""), 4000)!,
            OrderId = sample.OrderId, SampleId = sample.Id, SampleBarcode = sample.Barcode, DivisionId = departmentId,
            Category = NonconformityCategories.Preanalytical, ProcessStep = NonconformityProcessSteps.Reception,
            DueDate = now.Date.AddDays(NonconformitySeverities.DefaultDueDays(NonconformitySeverities.Medium))
        };
        _db.Nonconformities.Add(n);
        _audit.Log("CREATE_AUTO", AuditEntity, n.Id, null, Snapshot(n), "Автоматично: відбраковка пробірки");
        return n;
    }

    /// <summary>Блокування приладу/показника за ВКЯ (Вестгард або вручну) → невідповідність аналітичного етапу. Одна на блокування.</summary>
    public async Task<LabNonconformity?> RegisterQcLockoutAsync(LabAnalyzerLockout lockout)
    {
        if (await ExistsAsync(NonconformitySources.QcLockout, lockout.Id)) return null;
        var now = DateTime.UtcNow;
        var analyzer = await _db.Analyzers.AsNoTracking().Where(a => a.Id == lockout.AnalyzerId).Select(a => new { a.Name, a.Code }).FirstOrDefaultAsync();
        var n = new LabNonconformity
        {
            Number = await NextNumberAsync(now), DetectedAt = lockout.StartedAt == default ? now : lockout.StartedAt, DetectedById = NullIfEmpty(_current.EmployeeId),
            Source = NonconformitySources.QcLockout, SourceRef = lockout.Id,
            Stage = NonconformityStages.Analytical, Severity = NonconformitySeverities.High,
            Description = Truncate($"Блокування приладу {analyzer?.Name ?? lockout.AnalyzerId}" + (analyzer?.Code != null ? $" ({analyzer.Code})" : "")
                + $", показник: {lockout.TestCode ?? "усі"}. {lockout.Reason}", 4000)!,
            AnalyzerId = lockout.AnalyzerId, TestCode = lockout.TestCode, LockoutId = lockout.Id,
            Category = NonconformityCategories.Qc, ProcessStep = NonconformityProcessSteps.Testing, ImpactOnIssued = "UNKNOWN",
            DueDate = now.Date.AddDays(NonconformitySeverities.DefaultDueDays(NonconformitySeverities.High))
        };
        _db.Nonconformities.Add(n);
        _audit.Log("CREATE_AUTO", AuditEntity, n.Id, null, Snapshot(n), "Автоматично: блокування за ВКЯ");
        return n;
    }

    /// <summary>
    /// Інцидент/ремонт приладу з впливом на результати (FR-GAP-032.6) → невідповідність аналітичного етапу, джерело «Обладнання».
    /// Ключ ідемпотентності — id події журналу приладу (одна CAPA на подію).
    /// </summary>
    public async Task<LabNonconformity?> RegisterEquipmentIncidentAsync(LabEquipmentEvent ev, string analyzerCaption, int suspectResults)
    {
        if (await ExistsAsync(NonconformitySources.Equipment, ev.Id)) return null;
        var now = DateTime.UtcNow;
        var n = new LabNonconformity
        {
            Number = await NextNumberAsync(now), DetectedAt = ev.StartedAt == default ? now : ev.StartedAt, DetectedById = NullIfEmpty(_current.EmployeeId),
            Source = NonconformitySources.Equipment, SourceRef = ev.Id,
            Stage = NonconformityStages.Analytical, Severity = NonconformitySeverities.High,
            Description = Truncate($"{EquipmentEventKinds.Label(ev.Kind)} приладу {analyzerCaption} з впливом на результати: {ev.Description}. "
                + $"Результатів під підозрою (look-back): {suspectResults}.", 4000)!,
            AnalyzerId = ev.AnalyzerId,
            Category = NonconformityCategories.Equipment, ProcessStep = NonconformityProcessSteps.Testing, ImpactOnIssued = "UNKNOWN",
            DueDate = now.Date.AddDays(NonconformitySeverities.DefaultDueDays(NonconformitySeverities.High))
        };
        _db.Nonconformities.Add(n);
        _audit.Log("CREATE_AUTO", AuditEntity, n.Id, null, Snapshot(n), "Автоматично: інцидент обладнання з впливом на результати");
        return n;
    }

    // ------------------------------------------------------------------ допоміжне

    private async Task<bool> ExistsAsync(string source, string sourceRef) =>
        _db.Nonconformities.Local.Any(n => n.Source == source && n.SourceRef == sourceRef)
        || await _db.Nonconformities.AnyAsync(n => n.Source == source && n.SourceRef == sourceRef);

    /// <summary>Наступний номер журналу організації: маска нумератора lab_nonconformity_number (якщо налаштовано) або NC-{yy}-{00000}; лічильник tn_sequence за роком.</summary>
    private async Task<string> NextNumberAsync(DateTime at)
    {
        var numerator = await _db.Numerators.AsNoTracking().FirstOrDefaultAsync(x => x.Code == NumeratorCode);
        var template = numerator ?? new LabNumerator { Code = NumeratorCode, Name = NumeratorCode, Mask = DefaultMask, ResetByPeriod = true };
        var value = await NumeratorService.NextSequenceAsync(_db, NumeratorCode, NumeratorService.ScopeKey(template, at));
        return NumeratorService.ApplyMask(template.Mask, at, value);
    }

    private async Task ApplyLinksAsync(LabNonconformity n, NonconformityRequest req)
    {
        if (req.SampleId != null)
        {
            if (string.IsNullOrWhiteSpace(req.SampleId)) { n.SampleId = null; n.SampleBarcode = null; }
            else
            {
                var key = req.SampleId.Trim();
                var s = await _db.Samples.AsNoTracking().Where(x => x.Id == key || x.Barcode == key || x.ExternalBarcode == key).Select(x => new { x.Id, x.Barcode, x.OrderId }).FirstOrDefaultAsync()
                    ?? throw ValidationException.Field("sampleId", $"Пробірку «{key}» не знайдено");
                n.SampleId = s.Id; n.SampleBarcode = s.Barcode;
                if (string.IsNullOrWhiteSpace(req.OrderId)) n.OrderId = s.OrderId;
            }
        }
        if (req.OrderId != null)
        {
            if (string.IsNullOrWhiteSpace(req.OrderId)) n.OrderId = null;
            else
            {
                var key = req.OrderId.Trim();
                n.OrderId = await _db.Orders.AsNoTracking().Where(o => o.Id == key || o.OrderNumber == key).Select(o => o.Id).FirstOrDefaultAsync()
                    ?? throw ValidationException.Field("orderId", $"Замовлення «{key}» не знайдено");
            }
        }
        if (req.AnalyzerId != null)
        {
            if (string.IsNullOrWhiteSpace(req.AnalyzerId)) n.AnalyzerId = null;
            else
            {
                var key = req.AnalyzerId.Trim();
                n.AnalyzerId = await _db.Analyzers.AsNoTracking().Where(a => a.Id == key || a.Code == key).Select(a => a.Id).FirstOrDefaultAsync()
                    ?? throw ValidationException.Field("analyzerId", $"Прилад «{key}» не знайдено");
            }
        }
    }

    private async Task<string?> EmployeeOrNullAsync(string? id, string field)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var key = id.Trim();
        if (!await _db.Employees.AsNoTracking().AnyAsync(e => e.Id == key)) throw ValidationException.Field(field, $"Співробітника «{key}» не знайдено");
        return key;
    }

    private sealed record Refs(Dictionary<string, string> Employees, Dictionary<string, string> Orders, Dictionary<string, (string Name, string Code)> Analyzers,
        Dictionary<string, string> Divisions, Dictionary<string, (int Total, int Open, int Overdue)> Actions);

    private async Task<Refs> RefsAsync(List<LabNonconformity> items)
    {
        var empIds = items.SelectMany(n => new[] { n.DetectedById, n.ResponsibleId, n.VerifiedById }).Where(x => x != null).Select(x => x!).Distinct().ToList();
        var divIds = items.Where(n => n.DivisionId != null).Select(n => n.DivisionId!).Distinct().ToList();
        var ncIds = items.Select(n => n.Id).ToList();
        var now = DateTime.UtcNow;
        var actionStats = (await _db.NonconformityActions.AsNoTracking().Where(a => ncIds.Contains(a.NonconformityId)).Select(a => new { a.NonconformityId, a.Status, a.DueDate }).ToListAsync())
            .GroupBy(a => a.NonconformityId).ToDictionary(g => g.Key, g => (Total: g.Count(), Open: g.Count(a => a.Status == NonconformityActionStatuses.Planned),
                Overdue: g.Count(a => a.Status == NonconformityActionStatuses.Planned && a.DueDate != null && a.DueDate < now)));
        var divisions = divIds.Count == 0 ? new() : await _db.Divisions.AsNoTracking().Where(d => divIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Name ?? "");
        var orderIds = items.Where(n => n.OrderId != null).Select(n => n.OrderId!).Distinct().ToList();
        var analyzerIds = items.Where(n => n.AnalyzerId != null).Select(n => n.AnalyzerId!).Distinct().ToList();
        var employees = empIds.Count == 0 ? new() : await _db.Employees.AsNoTracking().Where(e => empIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        var orders = orderIds.Count == 0 ? new() : await _db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.OrderNumber ?? "");
        var analyzers = analyzerIds.Count == 0 ? new() : (await _db.Analyzers.AsNoTracking().Where(a => analyzerIds.Contains(a.Id)).Select(a => new { a.Id, a.Name, a.Code }).ToListAsync())
            .ToDictionary(a => a.Id, a => (a.Name ?? "", a.Code ?? ""));
        return new Refs(employees, orders, analyzers, divisions, actionStats);
    }

    private static object ToDto(LabNonconformity n, Refs r)
    {
        var now = DateTime.UtcNow;
        var acts = r.Actions.GetValueOrDefault(n.Id);
        var category = n.Category ?? NonconformityCategories.FromSource(n.Source, n.Stage);
        return new
        {
            category, categoryLabel = NonconformityCategories.Label(category), n.ProcessStep, processStepLabel = NonconformityProcessSteps.Label(n.ProcessStep),
            n.DivisionId, divisionName = n.DivisionId != null && r.Divisions.TryGetValue(n.DivisionId, out var dn) ? dn : null, n.ResultId, n.RelatedRef,
            n.ImpactOnIssued, impactLabel = NonconformityAnalysis.ImpactLabel(n.ImpactOnIssued), n.AnalysisMethod, analysisMethodLabel = NonconformityAnalysis.MethodLabel(n.AnalysisMethod),
            n.IshikawaCategory, ishikawaLabel = NonconformityAnalysis.IshikawaLabel(n.IshikawaCategory), n.RecurrenceRisk, recurrenceRiskLabel = NonconformityAnalysis.RiskLabel(n.RecurrenceRisk),
            n.ActionRequired, n.ActionNotRequiredReason, n.EffectivenessCheckDue, n.OccurrenceCount,
            actionsTotal = acts.Total, actionsOpen = acts.Open, actionsOverdue = acts.Overdue,
            n.Id, n.Number, n.DetectedAt, n.DetectedById, detectedByName = Name(r.Employees, n.DetectedById),
            n.Source, sourceLabel = NonconformitySources.Label(n.Source), n.Stage, stageLabel = NonconformityStages.Label(n.Stage),
            n.Severity, severityLabel = NonconformitySeverities.Label(n.Severity), n.Description,
            n.OrderId, orderNumber = n.OrderId != null && r.Orders.TryGetValue(n.OrderId, out var num) ? num : null,
            n.SampleId, n.SampleBarcode, n.AnalyzerId,
            analyzerName = n.AnalyzerId != null && r.Analyzers.TryGetValue(n.AnalyzerId, out var an) ? an.Name : null,
            analyzerCode = n.AnalyzerId != null && r.Analyzers.TryGetValue(n.AnalyzerId, out var ac) ? ac.Code : null,
            n.TestCode, n.LockoutId, isAutomatic = n.SourceRef != null,
            n.ImmediateCorrection, n.RootCause, n.CorrectiveAction, n.ResponsibleId, responsibleName = Name(r.Employees, n.ResponsibleId), n.DueDate,
            n.Status, statusLabel = NonconformityStatuses.Label(n.Status),
            isOverdue = NonconformityStatuses.Active.Contains(n.Status) && n.DueDate != null && n.DueDate < now,
            n.EffectivenessNote, n.VerifiedById, verifiedByName = Name(r.Employees, n.VerifiedById), n.VerifiedAt, n.ClosedAt, n.CreatedOn, n.ModifiedOn
        };
    }

    private static object Snapshot(LabNonconformity n) => new
    {
        n.Number, n.Status, n.Source, n.Stage, n.Severity, n.Description, n.OrderId, n.SampleId, n.AnalyzerId, n.TestCode, n.LockoutId,
        n.ImmediateCorrection, n.RootCause, n.CorrectiveAction, n.ResponsibleId, n.DueDate, n.EffectivenessNote,
        n.Category, n.ProcessStep, n.DivisionId, n.ResultId, n.RelatedRef, n.ImpactOnIssued, n.AnalysisMethod, n.IshikawaCategory, n.RecurrenceRisk, n.ActionRequired, n.ActionNotRequiredReason, n.EffectivenessCheckDue
    };

    private static string ActionLabel(string action) => action switch
    {
        "CREATE" => "Зареєстровано", "CREATE_AUTO" => "Зареєстровано автоматично", "UPDATE" => "Змінено", "NC_TRANSITION" => "Зміна стану",
        "NC_OCCURRENCE" => "Повторна подія", "NC_ACTION_ADD" => "Додано коригувальну дію", "NC_ACTION_UPDATE" => "Змінено коригувальну дію", "NC_EVIDENCE" => "Додано доказ виконання", _ => action
    };

    private static string? Name(Dictionary<string, string> map, string? id) => id != null && map.TryGetValue(id, out var v) ? v : null;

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

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string? Truncate(string? s, int max) => s == null || s.Length <= max ? s : s[..max];
}
