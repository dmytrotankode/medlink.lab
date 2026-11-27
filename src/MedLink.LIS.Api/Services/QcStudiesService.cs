// Зіставність результатів між приладами й методами (FR-TL-006, ISO 15189 §7.3.7.4) і верифікація/валідація методик
// та лотів реагентів перед введенням у роботу (FR-GAP-033, ISO 15189 §7.3.2–7.3.3). Висновки підписуються (FR-GAP-042),
// неприйнятна зіставність створює запис CAPA (FR-GAP-034.2).
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ComparabilityStudyRequest
{
    public string TestCode { get; set; } = "";
    public string ReferenceAnalyzerId { get; set; } = "";
    public List<string> AnalyzerIds { get; set; } = new();
    public string Kind { get; set; } = "PERIODIC";
    public int? PeriodMonths { get; set; }
    public int? PlannedSamples { get; set; }
    public string? ConcentrationRange { get; set; }
    public double? CriterionPct { get; set; }
    public DateTime? PlannedAt { get; set; }
}

public sealed class ComparabilityValueRequest
{
    public string SampleLabel { get; set; } = "";
    public string AnalyzerId { get; set; } = "";
    public double? Value { get; set; }
}

public sealed class ComparabilityPullRequest
{
    public List<string> Barcodes { get; set; } = new();
}

public sealed class ComparabilityConcludeRequest
{
    /// <summary>ACCEPTABLE | NOT_ACCEPTABLE; null — за розрахунком (усі зразки в межах критерію).</summary>
    public string? Conclusion { get; set; }
    public string? Comment { get; set; }
}

public sealed class MethodValidationRequest
{
    public string Kind { get; set; } = "VERIFICATION";
    public string Subject { get; set; } = "NEW_METHOD";
    public string TestCode { get; set; } = "";
    public string? AnalyzerId { get; set; }
    public string? ReagentLotId { get; set; }
    public string? MethodName { get; set; }
    public DateTime? StartedAt { get; set; }
    public List<ValidationParameter> Parameters { get; set; } = new();
    public string? ComparabilityStudyId { get; set; }
}

public sealed class MethodValidationCompleteRequest
{
    /// <summary>ACCEPTED | REJECTED; null — за критеріями (усі параметри виконано → ACCEPTED).</summary>
    public string? Decision { get; set; }
    public string? Conclusion { get; set; }
}

public sealed class QcStudiesService
{
    public static readonly string[] StudyKinds = { "PERIODIC", "VALIDATION", "AFTER_REPAIR", "AFTER_REAGENT_CHANGE" };
    public static readonly string[] ValidationKinds = { "VERIFICATION", "VALIDATION" };
    public static readonly string[] ValidationSubjects = { "NEW_METHOD", "NEW_ANALYZER", "NEW_REAGENT_LOT", "AFTER_REPAIR", "MODIFICATION" };

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly NonconformityService _nonconformities;
    private readonly QcSignatureService _signatures;
    private readonly QcQualityService _quality;

    public QcStudiesService(LisDbContext db, IAuditService audit, NonconformityService nonconformities, QcSignatureService signatures, QcQualityService quality)
    {
        _db = db; _audit = audit; _nonconformities = nonconformities; _signatures = signatures; _quality = quality;
    }

    // ================================================================== зіставність (FR-TL-006)

    public async Task<List<object>> StudiesAsync(string? testCode, string? status)
    {
        var list = await _db.ComparabilityStudies.AsNoTracking().Where(s => (testCode == null || s.TestCode == testCode) && (status == null || s.Status == status))
            .OrderByDescending(s => s.PlannedAt).ToListAsync();
        var now = DateTime.UtcNow;
        return list.Select(s => (object)new
        {
            s.Id, s.TestCode, s.ReferenceAnalyzerId, analyzerIds = s.AnalyzerIds, s.Kind, s.PeriodMonths, s.PlannedSamples, s.PlannedAt, s.PerformedAt, s.Status, s.NonconformityId,
            nextDueAt = (s.PerformedAt ?? s.PlannedAt).AddMonths(s.PeriodMonths), overdue = s.Status != "PLANNED" && (s.PerformedAt ?? s.PlannedAt).AddMonths(s.PeriodMonths) < now
        }).ToList();
    }

    public async Task<object> CreateStudyAsync(ComparabilityStudyRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.TestCode) || !await _db.Tests.AnyAsync(t => t.Code == req.TestCode)) throw ValidationException.Field("testCode", "Показник не знайдено в довіднику");
        var others = req.AnalyzerIds.Where(a => !string.IsNullOrWhiteSpace(a) && a != req.ReferenceAnalyzerId).Distinct().ToList();
        if (others.Count == 0) throw ValidationException.Field("analyzerIds", "Потрібно щонайменше 2 прилади: порівняльний і хоча б один інший");
        var all = others.Append(req.ReferenceAnalyzerId).ToList();
        if (await _db.Analyzers.CountAsync(a => all.Contains(a.Id)) != all.Count) throw ValidationException.Field("analyzerIds", "Аналізатор не знайдено");
        if (!StudyKinds.Contains(req.Kind)) throw ValidationException.Field("kind", "Тип: " + string.Join(", ", StudyKinds));
        var s = new LabComparabilityStudy
        {
            TestCode = req.TestCode, ReferenceAnalyzerId = req.ReferenceAnalyzerId, AnalyzerIds = others, Kind = req.Kind, PeriodMonths = req.PeriodMonths ?? 6,
            PlannedSamples = req.PlannedSamples ?? (req.Kind == "VALIDATION" ? 20 : 5), ConcentrationRange = req.ConcentrationRange, CriterionPct = req.CriterionPct, PlannedAt = req.PlannedAt ?? DateTime.UtcNow
        };
        _db.ComparabilityStudies.Add(s);
        _audit.Log("CREATE", "lab_comparability_study", s.Id, null, req);
        await _db.SaveChangesAsync();
        return await StudyAsync(s.Id);
    }

    public async Task<object> StudyAsync(string id)
    {
        var s = await _db.ComparabilityStudies.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Дослідження зіставності", id);
        var values = await _db.ComparabilityValues.AsNoTracking().Where(v => v.StudyId == id).ToListAsync();
        var (criterion, criterionSource) = await CriterionAsync(s);
        var analyzers = await _db.Analyzers.AsNoTracking().Where(a => s.AnalyzerIds.Contains(a.Id) || a.Id == s.ReferenceAnalyzerId).Select(a => new { a.Id, a.Name }).ToDictionaryAsync(a => a.Id, a => a.Name);
        var eval = Evaluate(s, values, criterion);
        return new
        {
            s.Id, s.TestCode, s.ReferenceAnalyzerId, referenceAnalyzerName = analyzers.GetValueOrDefault(s.ReferenceAnalyzerId), analyzerIds = s.AnalyzerIds,
            analyzers = s.AnalyzerIds.Select(a => new { id = a, name = analyzers.GetValueOrDefault(a) }), s.Kind, s.PeriodMonths, s.PlannedSamples, s.ConcentrationRange,
            criterionPct = criterion, criterionSource, s.PlannedAt, s.PerformedAt, s.Status, s.ConclusionComment, s.NonconformityId,
            samples = eval.Samples, comparisons = eval.Comparisons, suggestedConclusion = eval.Suggested,
            signatures = await _signatures.ListAsync(QcSignatureDocuments.Comparability, id)
        };
    }

    private async Task<(double? Pct, string Source)> CriterionAsync(LabComparabilityStudy s)
    {
        if (s.CriterionPct.HasValue) return (s.CriterionPct, "значення лабораторії");
        var tea = await _quality.EffectiveTeaAsync(s.TestCode, s.ReferenceAnalyzerId, s.PerformedAt ?? DateTime.UtcNow);
        return tea == null ? (null, "не задано (немає TEa)") : (Math.Round(tea.TeaPct / 2, 2), $"TEa/2 ({TeaSources.Label(tea.Source)} {tea.TeaPct}%)");
    }

    private sealed record StudyEval(List<object> Samples, List<object> Comparisons, string? Suggested);

    private static StudyEval Evaluate(LabComparabilityStudy s, List<LabComparabilityValue> values, double? criterion)
    {
        var labels = values.Select(v => v.SampleLabel).Distinct().OrderBy(l => l).ToList();
        var samples = new List<object>();
        var anyExceeds = false;
        var complete = 0;
        foreach (var label in labels)
        {
            var row = values.Where(v => v.SampleLabel == label).ToList();
            var refV = row.FirstOrDefault(v => v.AnalyzerId == s.ReferenceAnalyzerId)?.Value;
            var cells = s.AnalyzerIds.Select(a =>
            {
                var v = row.FirstOrDefault(x => x.AnalyzerId == a);
                double? diff = v != null && refV.HasValue ? Math.Round(v.Value - refV.Value, 4) : null;
                double? pct = v != null && refV.HasValue ? Comparability.DiffPct(refV.Value, v.Value) : null;
                bool? exceeds = pct.HasValue && criterion.HasValue ? Math.Abs(pct.Value) > criterion.Value : null;
                if (exceeds == true) anyExceeds = true;
                return new { analyzerId = a, value = v?.Value, source = v?.ValueSource, diff, diffPct = pct, exceeds };
            }).ToList();
            if (refV.HasValue && cells.All(c => c.value.HasValue)) complete++;
            samples.Add(new { sampleLabel = label, referenceValue = refV, values = cells });
        }
        var comparisons = s.AnalyzerIds.Select(a =>
        {
            var pairs = labels.Select(l => (r: values.FirstOrDefault(v => v.SampleLabel == l && v.AnalyzerId == s.ReferenceAnalyzerId), y: values.FirstOrDefault(v => v.SampleLabel == l && v.AnalyzerId == a)))
                .Where(p => p.r != null && p.y != null).Select(p => (p.r!.Value, p.y!.Value)).ToList();
            var ba = Comparability.BlandAltman(pairs);
            var pb = pairs.Count >= 20 ? PassingBablok.Compute(pairs) : null;
            return (object)new { analyzerId = a, blandAltman = ba, passingBablok = pb, points = pairs.Select(p => new { x = p.Item1, y = p.Item2, mean = (p.Item1 + p.Item2) / 2, diff = p.Item2 - p.Item1 }) };
        }).ToList();
        string? suggested = criterion == null || complete == 0 ? null : anyExceeds ? "NOT_ACCEPTABLE" : "ACCEPTABLE";
        return new StudyEval(samples, comparisons, suggested);
    }

    public async Task<object> SetValueAsync(string studyId, ComparabilityValueRequest req)
    {
        var s = await _db.ComparabilityStudies.AsNoTracking().FirstOrDefaultAsync(x => x.Id == studyId) ?? throw NotFoundException.For("Дослідження зіставності", studyId);
        if (s.Status != "PLANNED") throw new ConflictException("Висновок уже зроблено — дані не змінюються");
        if (string.IsNullOrWhiteSpace(req.SampleLabel)) throw ValidationException.Field("sampleLabel", "Вкажіть зразок");
        if (req.AnalyzerId != s.ReferenceAnalyzerId && !s.AnalyzerIds.Contains(req.AnalyzerId)) throw ValidationException.Field("analyzerId", "Прилад не входить у дослідження");
        var v = await _db.ComparabilityValues.FirstOrDefaultAsync(x => x.StudyId == studyId && x.SampleLabel == req.SampleLabel.Trim() && x.AnalyzerId == req.AnalyzerId);
        if (req.Value == null) { if (v != null) _db.ComparabilityValues.Remove(v); }
        else if (v == null) _db.ComparabilityValues.Add(new LabComparabilityValue { StudyId = studyId, SampleLabel = req.SampleLabel.Trim(), AnalyzerId = req.AnalyzerId, Value = req.Value.Value });
        else { v.Value = req.Value.Value; v.ValueSource = "MANUAL"; v.ResultId = null; }
        _audit.Log("UPDATE", "lab_comparability_value", studyId, null, req);
        await _db.SaveChangesAsync();
        return await StudyAsync(studyId);
    }

    /// <summary>Результати ЛІС за штрихкодом (первинна пробірка та її аліквоти) з приладів дослідження — автоматично.</summary>
    public async Task<object> PullAsync(string studyId, ComparabilityPullRequest req)
    {
        var s = await _db.ComparabilityStudies.AsNoTracking().FirstOrDefaultAsync(x => x.Id == studyId) ?? throw NotFoundException.For("Дослідження зіставності", studyId);
        if (s.Status != "PLANNED") throw new ConflictException("Висновок уже зроблено — дані не змінюються");
        var analyzers = s.AnalyzerIds.Append(s.ReferenceAnalyzerId).ToList();
        var pulled = new List<object>();
        foreach (var bc in req.Barcodes.Where(b => !string.IsNullOrWhiteSpace(b)).Select(b => b.Trim()).Distinct())
        {
            var primary = await _db.Samples.AsNoTracking().Where(x => x.Barcode == bc).Select(x => new { x.Id, x.OrderId }).FirstOrDefaultAsync();
            if (primary == null) { pulled.Add(new { barcode = bc, found = 0, reason = "Штрихкод не знайдено" }); continue; }
            var sampleIds = await _db.Samples.AsNoTracking().Where(x => x.Id == primary.Id || x.ParentSampleId == primary.Id).Select(x => x.Id).ToListAsync();
            var results = await _db.OrderTests.AsNoTracking().Where(t => t.OrderId == primary.OrderId && t.TestCode == s.TestCode && (t.SampleId == null || sampleIds.Contains(t.SampleId)))
                .Join(_db.Results.AsNoTracking(), t => t.Id, r => r.OrderTestId, (t, r) => r)
                .Where(r => r.AnalyzerId != null && analyzers.Contains(r.AnalyzerId) && r.NumericValue != null)
                .OrderByDescending(r => r.CreatedOn).ToListAsync();
            var found = 0;
            foreach (var g in results.GroupBy(r => r.AnalyzerId!))
            {
                var r = g.First();
                var v = await _db.ComparabilityValues.FirstOrDefaultAsync(x => x.StudyId == studyId && x.SampleLabel == bc && x.AnalyzerId == g.Key);
                if (v == null) _db.ComparabilityValues.Add(new LabComparabilityValue { StudyId = studyId, SampleLabel = bc, AnalyzerId = g.Key, Value = r.NumericValue!.Value, ValueSource = "LIS_RESULT", ResultId = r.Id });
                else { v.Value = r.NumericValue!.Value; v.ValueSource = "LIS_RESULT"; v.ResultId = r.Id; }
                found++;
            }
            pulled.Add(new { barcode = bc, found, reason = found == 0 ? $"Немає результатів {s.TestCode} з приладів дослідження" : null });
        }
        _audit.Log("COMPARABILITY_PULL", "lab_comparability_study", studyId, null, new { req.Barcodes });
        await _db.SaveChangesAsync();
        return new { pulled, study = await StudyAsync(studyId) };
    }

    public async Task<object> ConcludeAsync(string studyId, ComparabilityConcludeRequest req)
    {
        var s = await _db.ComparabilityStudies.FirstOrDefaultAsync(x => x.Id == studyId) ?? throw NotFoundException.For("Дослідження зіставності", studyId);
        if (s.Status != "PLANNED") throw new ConflictException("Висновок уже зроблено");
        var values = await _db.ComparabilityValues.AsNoTracking().Where(v => v.StudyId == studyId).ToListAsync();
        var (criterion, _) = await CriterionAsync(s);
        var eval = Evaluate(s, values, criterion);
        var conclusion = req.Conclusion ?? eval.Suggested ?? throw new ValidationException("Недостатньо даних для висновку: потрібні значення порівняльного й інших приладів та критерій прийнятності");
        if (conclusion is not ("ACCEPTABLE" or "NOT_ACCEPTABLE")) throw ValidationException.Field("conclusion", "Висновок: ACCEPTABLE або NOT_ACCEPTABLE");
        s.Status = conclusion; s.PerformedAt = DateTime.UtcNow; s.ConclusionComment = req.Comment;
        if (s.CriterionPct == null && criterion.HasValue) s.CriterionPct = criterion; // фіксуємо критерій на момент висновку
        if (conclusion == "NOT_ACCEPTABLE")
        {
            var nc = await _nonconformities.RegisterQualityEventAsync(NonconformitySources.Other, $"COMPARABILITY:{s.Id}", NonconformityStages.Analytical, NonconformitySeverities.High,
                $"Неприйнятна зіставність результатів {s.TestCode} між приладами (критерій |різниця| ≤ {criterion}%)" + (string.IsNullOrWhiteSpace(req.Comment) ? "" : ": " + req.Comment),
                s.ReferenceAnalyzerId, s.TestCode, "Автоматично: неприйнятна зіставність приладів");
            s.NonconformityId = nc.Id;
        }
        _audit.Log("COMPARABILITY_CONCLUDE", "lab_comparability_study", s.Id, null, new { conclusion, criterion, req.Comment });
        await _signatures.SignAsync(QcSignatureDocuments.Comparability, s.Id, "APPROVED", new { s.Id, conclusion, values = values.Select(v => new { v.SampleLabel, v.AnalyzerId, v.Value }) });
        await _db.SaveChangesAsync();
        return await StudyAsync(studyId);
    }

    // ================================================================== верифікація/валідація методик (FR-GAP-033)

    public async Task<List<LabMethodValidation>> ValidationsAsync(string? testCode, string? analyzerId, string? status) =>
        await _db.MethodValidations.AsNoTracking().Where(v => (testCode == null || v.TestCode == testCode) && (analyzerId == null || v.AnalyzerId == analyzerId) && (status == null || v.Status == status))
            .OrderByDescending(v => v.StartedAt).ToListAsync();

    public async Task<object> ValidationAsync(string id)
    {
        var v = await _db.MethodValidations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Верифікація методики", id);
        return new { validation = v, signatures = await _signatures.ListAsync(QcSignatureDocuments.MethodValidation, id) };
    }

    public async Task<object> SaveValidationAsync(string? id, MethodValidationRequest req)
    {
        if (!ValidationKinds.Contains(req.Kind)) throw ValidationException.Field("kind", "Тип: VERIFICATION або VALIDATION");
        if (!ValidationSubjects.Contains(req.Subject)) throw ValidationException.Field("subject", "Предмет: " + string.Join(", ", ValidationSubjects));
        if (string.IsNullOrWhiteSpace(req.TestCode) || !await _db.Tests.AnyAsync(t => t.Code == req.TestCode)) throw ValidationException.Field("testCode", "Показник не знайдено в довіднику");
        if (!string.IsNullOrWhiteSpace(req.AnalyzerId) && !await _db.Analyzers.AnyAsync(a => a.Id == req.AnalyzerId)) throw ValidationException.Field("analyzerId", "Аналізатор не знайдено");
        if (!string.IsNullOrWhiteSpace(req.ReagentLotId) && !await _db.ReagentLots.AnyAsync(a => a.Id == req.ReagentLotId)) throw ValidationException.Field("reagentLotId", "Лот реагенту не знайдено");
        if (req.Subject == "NEW_REAGENT_LOT" && string.IsNullOrWhiteSpace(req.ReagentLotId)) throw ValidationException.Field("reagentLotId", "Для верифікації лоту реагенту вкажіть лот");
        var v = id == null ? new LabMethodValidation() : await _db.MethodValidations.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Верифікація методики", id);
        if (v.Status != "IN_PROGRESS") throw new ConflictException("Запис завершено — зміни неможливі");
        v.Kind = req.Kind; v.Subject = req.Subject; v.TestCode = req.TestCode; v.AnalyzerId = string.IsNullOrWhiteSpace(req.AnalyzerId) ? null : req.AnalyzerId;
        v.ReagentLotId = string.IsNullOrWhiteSpace(req.ReagentLotId) ? null : req.ReagentLotId; v.MethodName = req.MethodName; v.StartedAt = req.StartedAt ?? v.StartedAt;
        v.ComparabilityStudyId = string.IsNullOrWhiteSpace(req.ComparabilityStudyId) ? null : req.ComparabilityStudyId;
        foreach (var p in req.Parameters)
        {
            if (string.IsNullOrWhiteSpace(p.Parameter)) throw ValidationException.Field("parameters", "Вкажіть назву параметра");
            p.Comparison = p.Comparison == "GE" ? "GE" : "LE";
            p.Passed = p.Measured.HasValue && p.Acceptance.HasValue ? (p.Comparison == "GE" ? p.Measured >= p.Acceptance : p.Measured <= p.Acceptance) : null;
        }
        v.Parameters = req.Parameters;
        if (id == null) _db.MethodValidations.Add(v);
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_method_validation", v.Id, null, new { v.Kind, v.Subject, v.TestCode, v.AnalyzerId, v.ReagentLotId, parameters = req.Parameters.Count });
        await _db.SaveChangesAsync();
        return await ValidationAsync(v.Id);
    }

    public async Task<object> CompleteValidationAsync(string id, MethodValidationCompleteRequest req)
    {
        var v = await _db.MethodValidations.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Верифікація методики", id);
        if (v.Status != "IN_PROGRESS") throw new ConflictException("Запис уже завершено");
        var ps = v.Parameters;
        if (ps.Count == 0) throw new ValidationException("Внесіть хоча б один перевірений параметр (прецизійність, зміщення, лінійність…)");
        var failed = ps.Where(p => p.Passed == false).Select(p => p.Label ?? p.Parameter).ToList();
        var incomplete = ps.Where(p => p.Passed == null).Select(p => p.Label ?? p.Parameter).ToList();
        var decision = req.Decision ?? (failed.Count == 0 && incomplete.Count == 0 ? "ACCEPTED" : "REJECTED");
        if (decision is not ("ACCEPTED" or "REJECTED")) throw ValidationException.Field("decision", "Рішення: ACCEPTED або REJECTED");
        if (decision == "ACCEPTED" && (failed.Count > 0 || incomplete.Count > 0))
            throw new ConflictException("Методику не можна допустити до роботи: " + string.Join("; ", failed.Select(f => $"не виконано критерій «{f}»").Concat(incomplete.Select(i => $"немає результату «{i}»"))))
            { Code = "MV_CRITERIA_FAILED" };
        if (decision == "ACCEPTED" && v.ComparabilityStudyId != null)
        {
            var st = await _db.ComparabilityStudies.AsNoTracking().Where(s => s.Id == v.ComparabilityStudyId).Select(s => s.Status).FirstOrDefaultAsync();
            if (st != "ACCEPTABLE") throw new ConflictException("Пов'язане дослідження зіставності не має висновку «прийнятно»") { Code = "MV_CRITERIA_FAILED" };
        }
        v.Status = decision; v.CompletedAt = DateTime.UtcNow; v.Conclusion = req.Conclusion;
        _audit.Log("METHOD_VALIDATION_COMPLETE", "lab_method_validation", v.Id, null, new { decision, failed, req.Conclusion });
        await _signatures.SignAsync(QcSignatureDocuments.MethodValidation, v.Id, "APPROVED", new { v.Id, v.TestCode, v.AnalyzerId, v.ReagentLotId, decision, v.ParametersJson });
        await _db.SaveChangesAsync();
        return await ValidationAsync(id);
    }

    /// <summary>Чи допущено методику/лот до роботи: є завершений запис ACCEPTED для показника (+ прилад, + лот реагенту).</summary>
    public async Task<object> ValidationStatusAsync(string testCode, string? analyzerId, string? reagentLotId)
    {
        var q = _db.MethodValidations.AsNoTracking().Where(v => v.TestCode == testCode && (analyzerId == null || v.AnalyzerId == null || v.AnalyzerId == analyzerId));
        if (reagentLotId != null) q = q.Where(v => v.ReagentLotId == reagentLotId);
        var list = await q.OrderByDescending(v => v.CompletedAt ?? v.StartedAt).ToListAsync();
        var accepted = list.FirstOrDefault(v => v.Status == "ACCEPTED");
        var inProgress = list.FirstOrDefault(v => v.Status == "IN_PROGRESS");
        return new
        {
            testCode, analyzerId, reagentLotId, validated = accepted != null, validationId = accepted?.Id, completedAt = accepted?.CompletedAt,
            inProgressId = inProgress?.Id,
            message = accepted != null ? $"Верифікацію завершено {accepted.CompletedAt:dd.MM.yyyy}" : inProgress != null ? "Верифікація триває — до завершення методика/лот не допущені до роботи" : "Немає запису верифікації/валідації"
        };
    }
}
