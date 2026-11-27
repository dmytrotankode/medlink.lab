// Зовнішня оцінка якості (ЗОЯ/EQA, ISO 15189 §7.3.7.3): програми й аналіти (FR-TL-001), раунди й службові зразки з власним
// нумератором — результат із приладу через коннектор або вручну, без пацієнта, поза статистикою/фінансами/МІС (FR-TL-002),
// оцінка z-score / SDI / % проти TEa і тренд (FR-TL-003), CAPA для незадовільних і заборона закриття раунду з відкритою CAPA (FR-TL-004),
// альтернативна оцінка (FR-TL-005), річний звіт (FR-TL-007).
using System.Globalization;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class EqaAnalyteRequest
{
    public string TestCode { get; set; } = "";
    public string? AnalyzerId { get; set; }
    public string? ProviderAnalyteCode { get; set; }
    public string? Method { get; set; }
    public string? ProviderUnit { get; set; }
    public double? ConversionFactor { get; set; }
}

public sealed class EqaProgramRequest
{
    public string Provider { get; set; } = "";
    public string Name { get; set; } = "";
    public string? ParticipantId { get; set; }
    public string? ContractNumber { get; set; }
    public DateTime? PeriodFrom { get; set; }
    public DateTime? PeriodTo { get; set; }
    public int? RoundsPerYear { get; set; }
    public string? ContactPerson { get; set; }
    public bool? CapaOnRepeatedQuestionable { get; set; }
    public bool? IsActive { get; set; }
    public List<EqaAnalyteRequest> Analytes { get; set; } = new();
}

public sealed class EqaCertificateRequest
{
    public string FileName { get; set; } = "";
    public string? ContentType { get; set; }
    public string ContentBase64 { get; set; } = "";
}

public sealed class EqaRoundRequest
{
    public string ProgramId { get; set; } = "";
    public string RoundNumber { get; set; } = "";
    public DateTime? ReceivedAt { get; set; }
    public DateTime DueAt { get; set; }
    public List<string> SampleCodes { get; set; } = new();
    public string? Comment { get; set; }
}

public sealed class EqaResultValueRequest
{
    public double? MeasuredValue { get; set; }
}

public sealed class EqaEvaluationItem
{
    public string? ResultId { get; set; }
    public string? SampleCode { get; set; }
    /// <summary>Показник ЛІС або код аналіта провайдера.</summary>
    public string? Analyte { get; set; }
    public double? AssignedValue { get; set; }
    public double? SigmaPt { get; set; }
    public double? LowerLimit { get; set; }
    public double? UpperLimit { get; set; }
    public double? PeerMean { get; set; }
    public double? PeerSd { get; set; }
    public int? Participants { get; set; }
    public string? ProviderEvaluation { get; set; }
}

public sealed class EqaEvaluationRequest
{
    /// <summary>true — значення в одиницях провайдера (перераховуються коефіцієнтом аналіта).</summary>
    public bool InProviderUnits { get; set; } = true;
    public List<EqaEvaluationItem> Items { get; set; } = new();
}

public sealed class EqaCsvRequest
{
    public string Csv { get; set; } = "";
    public bool InProviderUnits { get; set; } = true;
}

public sealed class EqaCloseRequest
{
    public string? Justification { get; set; }
}

public sealed class EqaAlternativeRequest
{
    public string TestCode { get; set; } = "";
    public string? AnalyzerId { get; set; }
    public string AssessmentType { get; set; } = "SAMPLE_EXCHANGE";
    public string? PlanFrequency { get; set; }
    public string? Partner { get; set; }
    public DateTime? PerformedAt { get; set; }
    public double? CriterionPct { get; set; }
    public string? Criterion { get; set; }
    public List<AlternativeSample> Samples { get; set; } = new();
    public string? Conclusion { get; set; }
    public string? Comment { get; set; }
}

public sealed class EqaService
{
    public const string BarcodeNumerator = "lab_eqa_sample_barcode";
    public const string BarcodeMask = "EQA-{yy}-{00000}";
    public const int ReminderDays = 3;
    public static readonly string[] AlternativeTypes = { "SAMPLE_EXCHANGE", "ARCHIVED_RETEST", "REFERENCE_METHOD", "CLINICAL_CORRELATION" };
    public static string AlternativeTypeLabel(string t) => t switch
    {
        "SAMPLE_EXCHANGE" => "Міжлабораторний обмін зразками", "ARCHIVED_RETEST" => "Повторне дослідження архівних зразків",
        "REFERENCE_METHOD" => "Порівняння з референтним методом", "CLINICAL_CORRELATION" => "Клінічна кореляція", _ => t
    };

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly NonconformityService _nonconformities;
    private readonly QcSignatureService _signatures;
    private readonly QcQualityService _quality;

    public EqaService(LisDbContext db, IAuditService audit, ICurrentEmployee current, NonconformityService nonconformities, QcSignatureService signatures, QcQualityService quality)
    {
        _db = db; _audit = audit; _current = current; _nonconformities = nonconformities; _signatures = signatures; _quality = quality;
    }

    // ================================================================== програми (FR-TL-001)

    public async Task<List<object>> ProgramsAsync(bool? isActive)
    {
        var list = await _db.EqaPrograms.AsNoTracking().Include(p => p.Analytes).Where(p => isActive == null || p.IsActive == isActive).OrderBy(p => p.Provider).ThenBy(p => p.Name).ToListAsync();
        return list.Select(ProgramDto).ToList();
    }

    public async Task<object> ProgramAsync(string id) =>
        ProgramDto(await _db.EqaPrograms.AsNoTracking().Include(p => p.Analytes).FirstOrDefaultAsync(p => p.Id == id) ?? throw NotFoundException.For("Програма ЗОЯ", id));

    private static object ProgramDto(LabEqaProgram p) => new
    {
        p.Id, p.Provider, p.Name, p.ParticipantId, p.ContractNumber, p.PeriodFrom, p.PeriodTo, p.RoundsPerYear, p.ContactPerson, p.CapaOnRepeatedQuestionable, p.IsActive,
        certificate = p.CertificateFileName == null ? null : new { fileName = p.CertificateFileName, contentType = p.CertificateContentType, size = p.CertificateContent?.Length ?? 0 },
        analytes = p.Analytes.OrderBy(a => a.TestCode).Select(a => new { a.Id, a.TestCode, a.AnalyzerId, a.ProviderAnalyteCode, a.Method, a.ProviderUnit, a.ConversionFactor })
    };

    public async Task<object> CreateProgramAsync(EqaProgramRequest req)
    {
        var p = new LabEqaProgram();
        Apply(p, req);
        foreach (var a in req.Analytes) p.Analytes.Add(await ToAnalyteAsync(p.Id, a));
        CheckDuplicateAnalytes(p.Analytes);
        _db.EqaPrograms.Add(p);
        _audit.Log("CREATE", "lab_eqa_program", p.Id, null, new { p.Provider, p.Name, analytes = p.Analytes.Select(a => new { a.TestCode, a.AnalyzerId }) });
        await _db.SaveChangesAsync();
        return await ProgramAsync(p.Id);
    }

    public async Task<object> UpdateProgramAsync(string id, EqaProgramRequest req)
    {
        var p = await _db.EqaPrograms.Include(x => x.Analytes).FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Програма ЗОЯ", id);
        var before = new { p.Provider, p.Name, p.ParticipantId, p.IsActive };
        Apply(p, req);
        _audit.Log("UPDATE", "lab_eqa_program", p.Id, before, new { p.Provider, p.Name, p.ParticipantId, p.IsActive });
        await _db.SaveChangesAsync();
        return await ProgramAsync(id);
    }

    private static void Apply(LabEqaProgram p, EqaProgramRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Provider)) throw ValidationException.Field("provider", "Вкажіть провайдера ЗОЯ");
        if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Вкажіть назву програми");
        if (req.PeriodFrom.HasValue && req.PeriodTo.HasValue && req.PeriodTo < req.PeriodFrom) throw ValidationException.Field("periodTo", "Кінець періоду участі раніше початку");
        p.Provider = req.Provider.Trim(); p.Name = req.Name.Trim(); p.ParticipantId = req.ParticipantId; p.ContractNumber = req.ContractNumber;
        p.PeriodFrom = req.PeriodFrom; p.PeriodTo = req.PeriodTo; p.RoundsPerYear = req.RoundsPerYear ?? p.RoundsPerYear; p.ContactPerson = req.ContactPerson;
        p.CapaOnRepeatedQuestionable = req.CapaOnRepeatedQuestionable ?? p.CapaOnRepeatedQuestionable; p.IsActive = req.IsActive ?? p.IsActive;
    }

    private async Task<LabEqaAnalyte> ToAnalyteAsync(string programId, EqaAnalyteRequest a)
    {
        // аналіт без зіставлення з показником ЛІС не зберігається
        if (string.IsNullOrWhiteSpace(a.TestCode)) throw ValidationException.Field("analytes", "Аналіт не зіставлено з показником ЛІС (testCode)");
        if (!await _db.Tests.AnyAsync(t => t.Code == a.TestCode)) throw ValidationException.Field("analytes", $"Показник {a.TestCode} не знайдено в довіднику ЛІС");
        if (!string.IsNullOrWhiteSpace(a.AnalyzerId) && !await _db.Analyzers.AnyAsync(x => x.Id == a.AnalyzerId)) throw ValidationException.Field("analytes", "Аналізатор не знайдено");
        if (a.ConversionFactor is <= 0) throw ValidationException.Field("analytes", "Коефіцієнт перерахунку має бути > 0");
        return new LabEqaAnalyte
        {
            ProgramId = programId, TestCode = a.TestCode.Trim(), AnalyzerId = string.IsNullOrWhiteSpace(a.AnalyzerId) ? null : a.AnalyzerId, ProviderAnalyteCode = a.ProviderAnalyteCode,
            Method = a.Method, ProviderUnit = a.ProviderUnit, ConversionFactor = a.ConversionFactor ?? 1
        };
    }

    private static void CheckDuplicateAnalytes(IEnumerable<LabEqaAnalyte> list)
    {
        var dup = list.GroupBy(a => (a.TestCode, a.AnalyzerId)).FirstOrDefault(g => g.Count() > 1);
        if (dup != null) throw ValidationException.Field("analytes", $"Аналіт {dup.Key.TestCode} на цьому приладі вже є в програмі");
    }

    public async Task<object> AddAnalyteAsync(string programId, EqaAnalyteRequest req)
    {
        var p = await _db.EqaPrograms.Include(x => x.Analytes).FirstOrDefaultAsync(x => x.Id == programId) ?? throw NotFoundException.For("Програма ЗОЯ", programId);
        var a = await ToAnalyteAsync(p.Id, req);
        CheckDuplicateAnalytes(p.Analytes.Append(a));
        _db.EqaAnalytes.Add(a);
        _audit.Log("CREATE", "lab_eqa_analyte", a.Id, null, req);
        await _db.SaveChangesAsync();
        return await ProgramAsync(programId);
    }

    public async Task DeleteAnalyteAsync(string id)
    {
        var a = await _db.EqaAnalytes.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Аналіт ЗОЯ", id);
        if (await _db.EqaResults.AnyAsync(r => r.AnalyteId == id)) throw new ConflictException("Для аналіта вже є результати раундів — видалення неможливе");
        _db.EqaAnalytes.Remove(a);
        _audit.Log("DELETE", "lab_eqa_analyte", id, new { a.TestCode, a.AnalyzerId }, null);
        await _db.SaveChangesAsync();
    }

    public async Task SetCertificateAsync(string programId, EqaCertificateRequest req)
    {
        var p = await _db.EqaPrograms.FirstOrDefaultAsync(x => x.Id == programId) ?? throw NotFoundException.For("Програма ЗОЯ", programId);
        byte[] bytes;
        try { bytes = Convert.FromBase64String(req.ContentBase64 ?? ""); } catch (FormatException) { throw ValidationException.Field("contentBase64", "Файл має бути в base64"); }
        if (bytes.Length == 0) throw ValidationException.Field("contentBase64", "Порожній файл");
        if (bytes.Length > 10 * 1024 * 1024) throw ValidationException.Field("contentBase64", "Файл понад 10 МБ");
        p.CertificateFileName = string.IsNullOrWhiteSpace(req.FileName) ? "certificate" : Path.GetFileName(req.FileName);
        p.CertificateContentType = string.IsNullOrWhiteSpace(req.ContentType) ? "application/octet-stream" : req.ContentType;
        p.CertificateContent = bytes;
        _audit.Log("EQA_CERTIFICATE", "lab_eqa_program", p.Id, null, new { p.CertificateFileName, size = bytes.Length });
        await _db.SaveChangesAsync();
    }

    public async Task<(byte[] Content, string ContentType, string FileName)> CertificateAsync(string programId)
    {
        var p = await _db.EqaPrograms.AsNoTracking().FirstOrDefaultAsync(x => x.Id == programId) ?? throw NotFoundException.For("Програма ЗОЯ", programId);
        if (p.CertificateContent == null) throw new NotFoundException("Сертифікат участі не завантажено");
        return (p.CertificateContent, p.CertificateContentType ?? "application/octet-stream", p.CertificateFileName ?? "certificate");
    }

    // ================================================================== раунди й зразки (FR-TL-002)

    public async Task<List<object>> RoundsAsync(string? programId, string? status, int? year)
    {
        var q = _db.EqaRounds.AsNoTracking().Include(r => r.Program).Include(r => r.Samples).Where(r => (programId == null || r.ProgramId == programId) && (status == null || r.Status == status));
        if (year.HasValue) { var f = new DateTime(year.Value, 1, 1); var t = f.AddYears(1); q = q.Where(r => r.ReceivedAt >= f && r.ReceivedAt < t); }
        var rounds = await q.OrderByDescending(r => r.DueAt).ToListAsync();
        var ids = rounds.Select(r => r.Id).ToList();
        var stats = await _db.EqaResults.AsNoTracking().Where(x => ids.Contains(x.RoundId)).GroupBy(x => new { x.RoundId, x.Evaluation })
            .Select(g => new { g.Key.RoundId, g.Key.Evaluation, n = g.Count(), measured = g.Count(x => x.MeasuredValue != null) }).ToListAsync();
        var now = DateTime.UtcNow;
        return rounds.Select(r => (object)new
        {
            r.Id, r.ProgramId, programName = r.Program?.Name, provider = r.Program?.Provider, r.RoundNumber, r.ReceivedAt, r.DueAt, r.Status, statusLabel = EqaRoundStatuses.Label(r.Status),
            r.SubmittedAt, r.ClosedAt, samples = r.Samples.Count,
            results = stats.Where(s => s.RoundId == r.Id).Sum(s => s.n), measured = stats.Where(s => s.RoundId == r.Id).Sum(s => s.measured),
            evaluations = stats.Where(s => s.RoundId == r.Id).ToDictionary(s => s.Evaluation, s => s.n),
            overdue = r.SubmittedAt == null && r.DueAt < now,
            reminder = r.SubmittedAt == null && r.DueAt >= now && r.DueAt <= now.AddDays(ReminderDays)
        }).ToList();
    }

    /// <summary>Нагадування: раунди без позначки «подано», термін яких спливає за ≤ 3 дні або вже минув.</summary>
    public async Task<object> RemindersAsync()
    {
        var now = DateTime.UtcNow;
        var limit = now.AddDays(ReminderDays);
        var list = await _db.EqaRounds.AsNoTracking().Include(r => r.Program)
            .Where(r => r.SubmittedAt == null && r.Status == EqaRoundStatuses.Open && r.DueAt <= limit).OrderBy(r => r.DueAt).ToListAsync();
        return new
        {
            dueSoon = list.Where(r => r.DueAt >= now).Select(r => new { r.Id, r.RoundNumber, programName = r.Program?.Name, r.DueAt, daysLeft = Math.Ceiling((r.DueAt - now).TotalDays) }),
            overdue = list.Where(r => r.DueAt < now).Select(r => new { r.Id, r.RoundNumber, programName = r.Program?.Name, r.DueAt, daysOverdue = Math.Floor((now - r.DueAt).TotalDays) })
        };
    }

    public async Task<object> CreateRoundAsync(EqaRoundRequest req)
    {
        var p = await _db.EqaPrograms.Include(x => x.Analytes).FirstOrDefaultAsync(x => x.Id == req.ProgramId) ?? throw ValidationException.Field("programId", "Програму ЗОЯ не знайдено");
        if (string.IsNullOrWhiteSpace(req.RoundNumber)) throw ValidationException.Field("roundNumber", "Вкажіть номер раунду");
        if (req.DueAt == default) throw ValidationException.Field("dueAt", "Вкажіть кінцевий термін подання");
        if (p.Analytes.Count == 0) throw ValidationException.Field("programId", "У програмі немає аналітів");
        if (await _db.EqaRounds.AnyAsync(r => r.ProgramId == p.Id && r.RoundNumber == req.RoundNumber.Trim())) throw new ConflictException($"Раунд {req.RoundNumber} уже зареєстровано");
        var codes = req.SampleCodes.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct().ToList();
        if (codes.Count == 0) throw ValidationException.Field("sampleCodes", "Вкажіть коди зразків раунду");
        var r = new LabEqaRound { ProgramId = p.Id, RoundNumber = req.RoundNumber.Trim(), ReceivedAt = req.ReceivedAt ?? DateTime.UtcNow, DueAt = req.DueAt, Comment = req.Comment };
        _db.EqaRounds.Add(r);
        foreach (var code in codes) await AddSampleInternalAsync(r, p, code);
        _audit.Log("CREATE", "lab_eqa_round", r.Id, null, new { r.RoundNumber, r.DueAt, samples = codes });
        await _db.SaveChangesAsync();
        return await RoundAsync(r.Id);
    }

    private async Task<LabEqaSample> AddSampleInternalAsync(LabEqaRound r, LabEqaProgram p, string code)
    {
        var now = DateTime.UtcNow;
        var numerator = await _db.Numerators.AsNoTracking().FirstOrDefaultAsync(x => x.Code == BarcodeNumerator);
        var template = numerator ?? new LabNumerator { Code = BarcodeNumerator, Name = BarcodeNumerator, Mask = BarcodeMask, ResetByPeriod = true };
        var value = await NumeratorService.NextSequenceAsync(_db, BarcodeNumerator, NumeratorService.ScopeKey(template, now));
        var s = new LabEqaSample { RoundId = r.Id, SampleCode = code, Barcode = NumeratorService.ApplyMask(template.Mask, now, value) };
        _db.EqaSamples.Add(s);
        foreach (var a in p.Analytes)
            _db.EqaResults.Add(new LabEqaResult { RoundId = r.Id, SampleId = s.Id, AnalyteId = a.Id, TestCode = a.TestCode, AnalyzerId = a.AnalyzerId });
        return s;
    }

    public async Task<object> AddSampleAsync(string roundId, string sampleCode)
    {
        var r = await _db.EqaRounds.FirstOrDefaultAsync(x => x.Id == roundId) ?? throw NotFoundException.For("Раунд ЗОЯ", roundId);
        if (r.Status != EqaRoundStatuses.Open) throw new ConflictException("Зразки додаються лише до відкритого раунду");
        if (string.IsNullOrWhiteSpace(sampleCode)) throw ValidationException.Field("sampleCode", "Вкажіть код зразка");
        if (await _db.EqaSamples.AnyAsync(s => s.RoundId == roundId && s.SampleCode == sampleCode.Trim())) throw new ConflictException("Зразок із таким кодом уже є в раунді");
        var p = await _db.EqaPrograms.Include(x => x.Analytes).FirstAsync(x => x.Id == r.ProgramId);
        var s = await AddSampleInternalAsync(r, p, sampleCode.Trim());
        _audit.Log("CREATE", "lab_eqa_sample", s.Id, null, new { s.SampleCode, s.Barcode });
        await _db.SaveChangesAsync();
        return await RoundAsync(roundId);
    }

    public async Task<object> RoundAsync(string id)
    {
        var r = await _db.EqaRounds.AsNoTracking().Include(x => x.Program).ThenInclude(p => p!.Analytes).Include(x => x.Samples).FirstOrDefaultAsync(x => x.Id == id)
            ?? throw NotFoundException.For("Раунд ЗОЯ", id);
        var results = await _db.EqaResults.AsNoTracking().Where(x => x.RoundId == id).ToListAsync();
        var ncIds = results.Where(x => x.NonconformityId != null).Select(x => x.NonconformityId!).Distinct().ToList();
        var ncs = await _db.Nonconformities.AsNoTracking().Where(n => ncIds.Contains(n.Id)).Select(n => new { n.Id, n.Number, n.Status, statusLabel = NonconformityStatuses.Label(n.Status), n.Description }).ToListAsync();
        var analyzers = await _db.Analyzers.AsNoTracking().Select(a => new { a.Id, a.Name }).ToDictionaryAsync(a => a.Id, a => a.Name);
        var trends = new Dictionary<string, string?>();
        foreach (var a in r.Program!.Analytes) trends[a.Id] = (await HistoryRowsAsync(a.Id)).Trend;
        var now = DateTime.UtcNow;
        return new
        {
            r.Id, r.ProgramId, programName = r.Program.Name, provider = r.Program.Provider, r.RoundNumber, r.ReceivedAt, r.DueAt, r.Status, statusLabel = EqaRoundStatuses.Label(r.Status),
            r.SubmittedAt, r.SubmittedById, r.ClosedAt, r.ClosedById, r.NoActionJustification, r.Comment,
            overdue = r.SubmittedAt == null && r.DueAt < now, reminder = r.SubmittedAt == null && r.DueAt >= now && r.DueAt <= now.AddDays(ReminderDays),
            analytes = r.Program.Analytes.OrderBy(a => a.TestCode).Select(a => new { a.Id, a.TestCode, a.AnalyzerId, analyzerName = a.AnalyzerId == null ? null : analyzers.GetValueOrDefault(a.AnalyzerId), a.ProviderUnit, a.ConversionFactor, trend = trends[a.Id] }),
            samples = r.Samples.OrderBy(s => s.SampleCode).Select(s => new
            {
                s.Id, s.SampleCode, s.Barcode,
                results = results.Where(x => x.SampleId == s.Id).OrderBy(x => x.TestCode).Select(x => new
                {
                    x.Id, x.AnalyteId, x.TestCode, x.AnalyzerId, x.MeasuredValue, x.ValueSource, x.MeasuredAt, x.AssignedValue, x.SigmaPt, x.LowerLimit, x.UpperLimit, x.PeerMean, x.PeerSd,
                    x.Participants, x.ProviderEvaluation, x.ZScore, x.Sdi, x.DeviationPct, x.TeaPct, x.WithinTea, x.Evaluation, evaluationLabel = EqaEvaluations.Label(x.Evaluation),
                    x.EvaluationBasis, x.EvaluatedAt, x.NonconformityId
                })
            }),
            nonconformities = ncs,
            signatures = await _signatures.ListAsync(QcSignatureDocuments.EqaRound, id)
        };
    }

    public async Task<object> SetResultAsync(string resultId, EqaResultValueRequest req)
    {
        var x = await _db.EqaResults.FirstOrDefaultAsync(r => r.Id == resultId) ?? throw NotFoundException.For("Результат ЗОЯ", resultId);
        var round = await _db.EqaRounds.FirstAsync(r => r.Id == x.RoundId);
        if (round.Status != EqaRoundStatuses.Open) throw new ConflictException("Результати змінюються лише до подання раунду провайдеру");
        var before = new { x.MeasuredValue, x.ValueSource };
        x.MeasuredValue = req.MeasuredValue; x.ValueSource = req.MeasuredValue.HasValue ? "MANUAL" : null; x.MeasuredAt = req.MeasuredValue.HasValue ? DateTime.UtcNow : null;
        _audit.Log("UPDATE", "lab_eqa_result", x.Id, before, new { x.MeasuredValue, x.ValueSource });
        await _db.SaveChangesAsync();
        return await RoundAsync(x.RoundId);
    }

    /// <summary>
    /// FR-TL-002: результат коннектора за штрихкодом зразка ЗОЯ — у результат аналіта раунду (без замовлення пацієнта).
    /// Повертає false, якщо штрихкод не належить ЗОЯ. Без збереження — у транзакції коннектора.
    /// </summary>
    public async Task<bool> TryAcceptConnectorResultAsync(string analyzerId, string barcode, string? testCode, double? value, DateTime measuredAt)
    {
        var sample = await _db.EqaSamples.AsNoTracking().FirstOrDefaultAsync(s => s.Barcode == barcode);
        if (sample == null) return false;
        if (testCode == null || value == null) return false;
        var round = await _db.EqaRounds.AsNoTracking().FirstAsync(r => r.Id == sample.RoundId);
        if (round.Status != EqaRoundStatuses.Open) return false;
        var candidates = await _db.EqaResults.Where(r => r.SampleId == sample.Id && r.TestCode == testCode).ToListAsync();
        var result = candidates.FirstOrDefault(r => r.AnalyzerId == analyzerId) ?? candidates.FirstOrDefault(r => r.AnalyzerId == null);
        if (result == null) return false;
        var before = new { result.MeasuredValue };
        result.MeasuredValue = value; result.ValueSource = "CONNECTOR"; result.MeasuredAt = measuredAt; result.AnalyzerId ??= analyzerId;
        _audit.Log("EQA_CONNECTOR_RESULT", "lab_eqa_result", result.Id, before, new { barcode, testCode, value, analyzerId });
        return true;
    }

    public async Task<object> SubmitAsync(string roundId)
    {
        var r = await _db.EqaRounds.FirstOrDefaultAsync(x => x.Id == roundId) ?? throw NotFoundException.For("Раунд ЗОЯ", roundId);
        if (r.Status != EqaRoundStatuses.Open) throw new ConflictException("Раунд уже подано");
        if (!await _db.EqaResults.AnyAsync(x => x.RoundId == roundId && x.MeasuredValue != null)) throw new ConflictException("Немає жодного результату для подання провайдеру");
        r.Status = EqaRoundStatuses.Submitted; r.SubmittedAt = DateTime.UtcNow; r.SubmittedById = _current.EmployeeId;
        _audit.Log("EQA_SUBMIT", "lab_eqa_round", r.Id, null, new { r.SubmittedAt });
        await _signatures.SignAsync(QcSignatureDocuments.EqaRound, r.Id, "PERFORMED", await _db.EqaResults.AsNoTracking().Where(x => x.RoundId == roundId).Select(x => new { x.Id, x.TestCode, x.MeasuredValue }).ToListAsync(), "Подано провайдеру");
        await _db.SaveChangesAsync();
        return await RoundAsync(roundId);
    }

    // ================================================================== оцінка (FR-TL-003/004)

    public async Task<object> EvaluateAsync(string roundId, EqaEvaluationRequest req)
    {
        var r = await _db.EqaRounds.Include(x => x.Program).ThenInclude(p => p!.Analytes).Include(x => x.Samples).FirstOrDefaultAsync(x => x.Id == roundId) ?? throw NotFoundException.For("Раунд ЗОЯ", roundId);
        if (r.Status == EqaRoundStatuses.Closed) throw new ConflictException("Раунд закрито");
        if (req.Items.Count == 0) throw ValidationException.Field("items", "Звіт провайдера порожній");
        var results = await _db.EqaResults.Where(x => x.RoundId == roundId).ToListAsync();
        var analytes = r.Program!.Analytes.ToDictionary(a => a.Id);
        var now = DateTime.UtcNow;
        var touched = new List<LabEqaResult>();
        foreach (var it in req.Items)
        {
            LabEqaResult? x = null;
            if (!string.IsNullOrEmpty(it.ResultId)) x = results.FirstOrDefault(e => e.Id == it.ResultId);
            else
            {
                var sample = r.Samples.FirstOrDefault(s => s.SampleCode == it.SampleCode?.Trim());
                if (sample != null)
                    x = results.FirstOrDefault(e => e.SampleId == sample.Id && (e.TestCode == it.Analyte?.Trim() || analytes[e.AnalyteId].ProviderAnalyteCode == it.Analyte?.Trim()));
            }
            if (x == null) throw ValidationException.Field("items", $"Не знайдено результат для зразка «{it.SampleCode}» і аналіта «{it.Analyte}»");
            var f = req.InProviderUnits ? analytes[x.AnalyteId].ConversionFactor : 1.0;
            double? Conv(double? v) => v.HasValue ? Math.Round(v.Value * f, 6) : null;
            x.AssignedValue = Conv(it.AssignedValue); x.SigmaPt = Conv(it.SigmaPt); x.LowerLimit = Conv(it.LowerLimit); x.UpperLimit = Conv(it.UpperLimit);
            x.PeerMean = Conv(it.PeerMean); x.PeerSd = Conv(it.PeerSd); x.Participants = it.Participants;
            x.ProviderEvaluation = string.IsNullOrWhiteSpace(it.ProviderEvaluation) ? null : it.ProviderEvaluation.Trim().ToUpperInvariant();
            if (x.ProviderEvaluation != null && !EqaEvaluations.All.Contains(x.ProviderEvaluation)) throw ValidationException.Field("items", "Оцінка провайдера: SATISFACTORY | QUESTIONABLE | UNSATISFACTORY");
            var tea = await _quality.EffectiveTeaAsync(x.TestCode, x.AnalyzerId, now);
            x.TeaPct = tea == null ? null : Math.Round(QcQualityService.EffectivePct(tea, x.AssignedValue), 2);
            var ev = EqaEvaluator.Evaluate(new EqaEvaluationInput
            {
                Measured = x.MeasuredValue, AssignedValue = x.AssignedValue, SigmaPt = x.SigmaPt, LowerLimit = x.LowerLimit, UpperLimit = x.UpperLimit,
                PeerMean = x.PeerMean, PeerSd = x.PeerSd, TeaPct = x.TeaPct, ProviderEvaluation = x.ProviderEvaluation
            });
            x.ZScore = ev.ZScore; x.Sdi = ev.Sdi; x.DeviationPct = ev.DeviationPct; x.WithinTea = ev.WithinTea; x.Evaluation = ev.Evaluation; x.EvaluationBasis = ev.Basis;
            x.EvaluatedAt = ev.Evaluation == EqaEvaluations.Pending ? null : now;
            touched.Add(x);
        }
        _audit.Log("EQA_EVALUATE", "lab_eqa_round", r.Id, null, touched.Select(x => new { x.Id, x.TestCode, x.ZScore, x.Evaluation }));
        if (touched.Any(x => x.Evaluation != EqaEvaluations.Pending) && r.Status != EqaRoundStatuses.Closed) r.Status = EqaRoundStatuses.Evaluated;
        await _db.SaveChangesAsync();

        // FR-TL-004: незадовільний (або повторний сумнівний — за налаштуванням програми) → запис CAPA, один на результат
        foreach (var x in touched)
        {
            var needCapa = x.Evaluation == EqaEvaluations.Unsatisfactory;
            if (!needCapa && x.Evaluation == EqaEvaluations.Questionable && r.Program.CapaOnRepeatedQuestionable)
            {
                var prev = await _db.EqaResults.AsNoTracking().Where(e => e.AnalyteId == x.AnalyteId && e.RoundId != x.RoundId && e.EvaluatedAt != null && e.EvaluatedAt < now)
                    .OrderByDescending(e => e.EvaluatedAt).Select(e => e.Evaluation).FirstOrDefaultAsync();
                needCapa = prev == EqaEvaluations.Questionable;
            }
            if (!needCapa || x.NonconformityId != null) continue;
            var sample = r.Samples.First(s => s.Id == x.SampleId);
            var nc = await _nonconformities.RegisterQualityEventAsync(NonconformitySources.Eqa, $"EQA:{x.Id}", NonconformityStages.Analytical,
                x.Evaluation == EqaEvaluations.Unsatisfactory ? NonconformitySeverities.High : NonconformitySeverities.Medium,
                $"ЗОЯ {r.Program.Provider} «{r.Program.Name}», раунд {r.RoundNumber}, зразок {sample.SampleCode}, {x.TestCode}: {EqaEvaluations.Label(x.Evaluation).ToLowerInvariant()}"
                + (x.ZScore.HasValue ? $" (z = {x.ZScore:0.00})" : "") + $"; наш результат {x.MeasuredValue}, приписане значення {x.AssignedValue}",
                x.AnalyzerId, x.TestCode, "Автоматично: незадовільний результат ЗОЯ");
            x.NonconformityId = nc.Id;
        }
        await _db.SaveChangesAsync();
        return await RoundAsync(roundId);
    }

    /// <summary>Імпорт звіту провайдера CSV: sampleCode;analyte;assigned;sigmaPt;peerMean;peerSd;participants;providerEvaluation;lower;upper (заголовок обов'язковий, роздільник «;» або «,»).</summary>
    public async Task<object> ImportCsvAsync(string roundId, EqaCsvRequest req)
    {
        var lines = (req.Csv ?? "").Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2) throw ValidationException.Field("csv", "Файл має містити заголовок і хоча б один рядок");
        var sep = lines[0].Contains(';') ? ';' : ',';
        var header = lines[0].Split(sep).Select(h => h.Trim().ToLowerInvariant()).ToList();
        int Col(params string[] names) => header.FindIndex(h => names.Contains(h));
        int cSample = Col("samplecode", "sample", "зразок"), cAnalyte = Col("analyte", "testcode", "аналіт"), cAssigned = Col("assigned", "assignedvalue", "x"),
            cSigma = Col("sigmapt", "sdpa", "σpt"), cPeerMean = Col("peermean"), cPeerSd = Col("peersd"), cPart = Col("participants", "n"), cEval = Col("providerevaluation", "evaluation"),
            cLow = Col("lower", "lowerlimit"), cUp = Col("upper", "upperlimit");
        if (cSample < 0 || cAnalyte < 0) throw ValidationException.Field("csv", "У заголовку потрібні колонки sampleCode і analyte");
        double? D(string[] v, int i) => i < 0 || i >= v.Length || string.IsNullOrWhiteSpace(v[i]) ? null
            : double.TryParse(v[i].Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : throw ValidationException.Field("csv", $"Нечислове значення «{v[i]}»");
        var items = new List<EqaEvaluationItem>();
        foreach (var line in lines.Skip(1))
        {
            var v = line.Split(sep);
            items.Add(new EqaEvaluationItem
            {
                SampleCode = v[cSample].Trim(), Analyte = v[cAnalyte].Trim(), AssignedValue = D(v, cAssigned), SigmaPt = D(v, cSigma), PeerMean = D(v, cPeerMean), PeerSd = D(v, cPeerSd),
                Participants = D(v, cPart) is { } p ? (int)p : null, ProviderEvaluation = cEval >= 0 && cEval < v.Length ? v[cEval].Trim() : null, LowerLimit = D(v, cLow), UpperLimit = D(v, cUp)
            });
        }
        return await EvaluateAsync(roundId, new EqaEvaluationRequest { InProviderUnits = req.InProviderUnits, Items = items });
    }

    /// <summary>FR-TL-004: раунд не закривається з відкритою CAPA без обґрунтування «не потребує дій» (409 EQA_CAPA_OPEN).</summary>
    public async Task<object> CloseAsync(string roundId, EqaCloseRequest req)
    {
        var r = await _db.EqaRounds.FirstOrDefaultAsync(x => x.Id == roundId) ?? throw NotFoundException.For("Раунд ЗОЯ", roundId);
        if (r.Status == EqaRoundStatuses.Closed) throw new ConflictException("Раунд уже закрито");
        if (r.Status == EqaRoundStatuses.Open) throw new ConflictException("Спочатку подайте результати провайдеру й внесіть його оцінку");
        var ncIds = await _db.EqaResults.Where(x => x.RoundId == roundId && x.NonconformityId != null).Select(x => x.NonconformityId!).ToListAsync();
        var open = await _nonconformities.ActiveOfAsync(ncIds);
        var justification = string.IsNullOrWhiteSpace(req.Justification) ? null : req.Justification.Trim();
        if (open.Count > 0 && justification == null)
            throw new ConflictException($"Раунд має незакриті записи CAPA ({string.Join(", ", open.Select(n => n.Number))}). Закрийте їх або внесіть обґрунтування «не потребує дій».")
            { Code = "EQA_CAPA_OPEN" };
        r.Status = EqaRoundStatuses.Closed; r.ClosedAt = DateTime.UtcNow; r.ClosedById = _current.EmployeeId;
        if (open.Count > 0) r.NoActionJustification = justification;
        _audit.Log("EQA_CLOSE", "lab_eqa_round", r.Id, null, new { openCapa = open.Select(n => n.Number), justification = r.NoActionJustification });
        await _signatures.SignAsync(QcSignatureDocuments.EqaRound, r.Id, "APPROVED", new { r.Id, r.RoundNumber, r.ClosedAt, r.NoActionJustification }, "Раунд закрито");
        await _db.SaveChangesAsync();
        return await RoundAsync(roundId);
    }

    // ================================================================== історія аналіта й тренд

    private sealed record HistoryRows(List<object> Points, string? Trend);

    private async Task<HistoryRows> HistoryRowsAsync(string analyteId)
    {
        var rows = await _db.EqaResults.AsNoTracking().Where(x => x.AnalyteId == analyteId && x.EvaluatedAt != null)
            .Join(_db.EqaRounds.AsNoTracking(), x => x.RoundId, r => r.Id, (x, r) => new { x.Id, x.ZScore, x.Sdi, x.DeviationPct, x.Evaluation, r.RoundNumber, r.ReceivedAt, x.EvaluatedAt })
            .OrderBy(x => x.ReceivedAt).ThenBy(x => x.EvaluatedAt).ToListAsync();
        // по раунду — найгірший результат (серед зразків) для тренду
        var perRound = rows.GroupBy(x => x.RoundNumber).Select(g => g.OrderByDescending(x => Math.Abs(x.ZScore ?? 0)).First()).OrderBy(x => x.ReceivedAt).ToList();
        var trend = EqaEvaluator.Trend(perRound.Select(x => (x.ZScore, x.Evaluation)).ToList());
        return new HistoryRows(rows.Cast<object>().ToList(), trend);
    }

    public async Task<object> AnalyteHistoryAsync(string analyteId)
    {
        var a = await _db.EqaAnalytes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == analyteId) ?? throw NotFoundException.For("Аналіт ЗОЯ", analyteId);
        var h = await HistoryRowsAsync(analyteId);
        return new { analyteId, a.TestCode, a.AnalyzerId, points = h.Points, trend = h.Trend };
    }

    // ================================================================== альтернативна оцінка (FR-TL-005)

    public async Task<List<object>> AlternativesAsync(string? testCode, int? year)
    {
        var q = _db.EqaAlternatives.AsNoTracking().Where(x => testCode == null || x.TestCode == testCode);
        if (year.HasValue) { var f = new DateTime(year.Value, 1, 1); var t = f.AddYears(1); q = q.Where(x => x.PerformedAt >= f && x.PerformedAt < t); }
        return (await q.OrderByDescending(x => x.PerformedAt).ToListAsync()).Select(AlternativeDto).ToList();
    }

    private static object AlternativeDto(LabEqaAlternative x) => new
    {
        x.Id, x.TestCode, x.AnalyzerId, x.AssessmentType, typeLabel = AlternativeTypeLabel(x.AssessmentType), x.PlanFrequency, x.Partner, x.PerformedAt, x.CriterionPct, x.Criterion,
        samples = x.Samples.Select(s => new { s.Code, s.OurValue, s.ReferenceValue, diffPct = s.OurValue.HasValue && s.ReferenceValue.HasValue ? Comparability.DiffPct(s.ReferenceValue.Value, s.OurValue.Value) : null,
            withinCriterion = x.CriterionPct.HasValue && s.OurValue.HasValue && s.ReferenceValue.HasValue ? Math.Abs(Comparability.DiffPct(s.ReferenceValue.Value, s.OurValue.Value) ?? 0) <= x.CriterionPct : (bool?)null }),
        x.Conclusion, conclusionLabel = x.Conclusion switch { "ACCEPTABLE" => "Прийнятно", "NOT_ACCEPTABLE" => "Неприйнятно", _ => "Не завершено" }, x.Comment, x.NonconformityId
    };

    public async Task<object> SaveAlternativeAsync(string? id, EqaAlternativeRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.TestCode) || !await _db.Tests.AnyAsync(t => t.Code == req.TestCode)) throw ValidationException.Field("testCode", "Показник не знайдено в довіднику");
        if (!AlternativeTypes.Contains(req.AssessmentType)) throw ValidationException.Field("assessmentType", "Тип: " + string.Join(", ", AlternativeTypes));
        if (req.Conclusion != null && req.Conclusion is not ("ACCEPTABLE" or "NOT_ACCEPTABLE")) throw ValidationException.Field("conclusion", "Висновок: ACCEPTABLE або NOT_ACCEPTABLE");
        var x = id == null ? new LabEqaAlternative() : await _db.EqaAlternatives.FirstOrDefaultAsync(a => a.Id == id) ?? throw NotFoundException.For("Альтернативна оцінка", id);
        var before = id == null ? null : new { x.Conclusion, x.SamplesJson };
        x.TestCode = req.TestCode; x.AnalyzerId = string.IsNullOrWhiteSpace(req.AnalyzerId) ? null : req.AnalyzerId; x.AssessmentType = req.AssessmentType; x.PlanFrequency = req.PlanFrequency;
        x.Partner = req.Partner; x.PerformedAt = req.PerformedAt ?? x.PerformedAt; x.Criterion = req.Criterion; x.Comment = req.Comment; x.Samples = req.Samples;
        if (req.CriterionPct.HasValue) x.CriterionPct = req.CriterionPct;
        else if (x.CriterionPct == null)
        {
            var tea = await _quality.EffectiveTeaAsync(x.TestCode, x.AnalyzerId, x.PerformedAt);
            if (tea != null) { x.CriterionPct = Math.Round(tea.TeaPct / 2, 2); x.Criterion ??= $"|різниця| ≤ TEa/2 = {x.CriterionPct}% ({TeaSources.Label(tea.Source)})"; }
        }
        // висновок: явний від користувача або розрахований за критерієм (усі зразки в межах)
        var pairs = x.Samples.Where(s => s.OurValue.HasValue && s.ReferenceValue.HasValue).ToList();
        x.Conclusion = req.Conclusion ?? (x.CriterionPct.HasValue && pairs.Count > 0 && x.AssessmentType != "CLINICAL_CORRELATION"
            ? (pairs.All(s => Math.Abs(Comparability.DiffPct(s.ReferenceValue!.Value, s.OurValue!.Value) ?? 0) <= x.CriterionPct) ? "ACCEPTABLE" : "NOT_ACCEPTABLE")
            : null);
        if (id == null) _db.EqaAlternatives.Add(x);
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_eqa_alternative", x.Id, before, new { x.TestCode, x.AssessmentType, x.Conclusion, samples = x.Samples.Count });
        if (x.Conclusion == "NOT_ACCEPTABLE" && x.NonconformityId == null)
        {
            var nc = await _nonconformities.RegisterQualityEventAsync(NonconformitySources.Eqa, $"EQA_ALT:{x.Id}", NonconformityStages.Analytical, NonconformitySeverities.Medium,
                $"Альтернативна оцінка {x.TestCode} ({AlternativeTypeLabel(x.AssessmentType)}{(x.Partner == null ? "" : ", " + x.Partner)}): неприйнятно", x.AnalyzerId, x.TestCode,
                "Автоматично: неприйнятна альтернативна оцінка");
            x.NonconformityId = nc.Id;
        }
        await _db.SaveChangesAsync();
        return AlternativeDto(x);
    }

    public async Task DeleteAlternativeAsync(string id)
    {
        var x = await _db.EqaAlternatives.FirstOrDefaultAsync(a => a.Id == id) ?? throw NotFoundException.For("Альтернативна оцінка", id);
        _db.EqaAlternatives.Remove(x);
        _audit.Log("DELETE", "lab_eqa_alternative", id, new { x.TestCode, x.Conclusion }, null);
        await _db.SaveChangesAsync();
    }

    // ================================================================== річний звіт (FR-TL-007)

    public async Task<EqaAnnualReport> AnnualReportAsync(int year, string format)
    {
        var f = new DateTime(year, 1, 1);
        var t = f.AddYears(1);
        var programs = await _db.EqaPrograms.AsNoTracking().Include(p => p.Analytes).ToListAsync();
        var rounds = await _db.EqaRounds.AsNoTracking().Where(r => r.ReceivedAt >= f && r.ReceivedAt < t).ToListAsync();
        var roundIds = rounds.Select(r => r.Id).ToList();
        var results = await _db.EqaResults.AsNoTracking().Where(x => roundIds.Contains(x.RoundId)).ToListAsync();
        var alternatives = await _db.EqaAlternatives.AsNoTracking().Where(x => x.PerformedAt >= f && x.PerformedAt < t).ToListAsync();
        var analyzers = await _db.Analyzers.AsNoTracking().Select(a => new { a.Id, a.Name }).ToDictionaryAsync(a => a.Id, a => a.Name);
        var ncIds = results.Where(x => x.NonconformityId != null).Select(x => x.NonconformityId!).Concat(alternatives.Where(a => a.NonconformityId != null).Select(a => a.NonconformityId!)).Distinct().ToList();
        var ncs = await _db.Nonconformities.AsNoTracking().Where(n => ncIds.Contains(n.Id)).ToListAsync();

        // показники, що потребують оцінки: з цілями ВКЯ на активних матеріалах, аналіти програм і показники з планом альтернативної оцінки
        var qcTests = await _db.QcTargets.AsNoTracking().Where(x => x.Material!.IsActive && x.Material.RecordState != RecordStates.Deleted).Select(x => x.TestCode).Distinct().ToListAsync();
        var universe = qcTests.Concat(programs.SelectMany(p => p.Analytes).Select(a => a.TestCode)).Concat(await _db.EqaAlternatives.AsNoTracking().Select(a => a.TestCode).Distinct().ToListAsync())
            .Distinct().OrderBy(c => c).ToList();
        var assessed = results.Where(x => x.Evaluation != EqaEvaluations.Pending).Select(x => x.TestCode).Concat(alternatives.Where(a => a.Conclusion != null).Select(a => a.TestCode)).ToHashSet();

        var report = new EqaAnnualReport
        {
            Year = year, GeneratedAt = DateTime.UtcNow,
            Programs = programs.Where(p => rounds.Any(r => r.ProgramId == p.Id) || p.IsActive).Select(p => new EqaAnnualProgram
            {
                ProgramId = p.Id, Provider = p.Provider, Name = p.Name, ParticipantId = p.ParticipantId,
                Rounds = rounds.Where(r => r.ProgramId == p.Id).OrderBy(r => r.ReceivedAt).Select(r => new EqaAnnualRound
                {
                    RoundId = r.Id, RoundNumber = r.RoundNumber, ReceivedAt = r.ReceivedAt, DueAt = r.DueAt, SubmittedAt = r.SubmittedAt, Status = r.Status,
                    Evaluated = results.Count(x => x.RoundId == r.Id && x.Evaluation != EqaEvaluations.Pending),
                    Satisfactory = results.Count(x => x.RoundId == r.Id && x.Evaluation == EqaEvaluations.Satisfactory)
                }).ToList()
            }).ToList(),
            Analytes = results.Where(x => x.Evaluation != EqaEvaluations.Pending).GroupBy(x => (x.TestCode, x.AnalyzerId)).OrderBy(g => g.Key.TestCode).Select(g => new EqaAnnualAnalyte
            {
                TestCode = g.Key.TestCode, AnalyzerId = g.Key.AnalyzerId, AnalyzerName = g.Key.AnalyzerId == null ? null : analyzers.GetValueOrDefault(g.Key.AnalyzerId),
                Evaluated = g.Count(), Satisfactory = g.Count(x => x.Evaluation == EqaEvaluations.Satisfactory), Questionable = g.Count(x => x.Evaluation == EqaEvaluations.Questionable),
                Unsatisfactory = g.Count(x => x.Evaluation == EqaEvaluations.Unsatisfactory),
                SatisfactoryPct = Math.Round(100.0 * g.Count(x => x.Evaluation == EqaEvaluations.Satisfactory) / g.Count(), 1),
                ZScores = g.Join(rounds, x => x.RoundId, r => r.Id, (x, r) => new EqaAnnualZ { RoundNumber = r.RoundNumber, At = r.ReceivedAt, Z = x.ZScore }).OrderBy(z => z.At).ToList()
            }).ToList(),
            Alternatives = alternatives.Select(a => new EqaAnnualAlternative { TestCode = a.TestCode, Type = AlternativeTypeLabel(a.AssessmentType), PerformedAt = a.PerformedAt, Conclusion = a.Conclusion }).ToList(),
            NotAssessed = universe.Where(c => !assessed.Contains(c)).ToList(),
            Capa = ncs.Select(n => new EqaAnnualCapa { Id = n.Id, Number = n.Number, Status = n.Status, StatusLabel = NonconformityStatuses.Label(n.Status), Description = n.Description }).ToList()
        };
        var run = new LabReportRun { ReportType = "EQA_ANNUAL", ParamsJson = JsonSerializer.Serialize(new { year }), RunBy = _current.EmployeeId, Format = format, Rows = report.Analytes.Count };
        _db.ReportRuns.Add(run);
        _audit.Log("REPORT", "lab_report_run", run.Id, null, new { type = run.ReportType, year, format });
        await _db.SaveChangesAsync();
        report.ReportRunId = run.Id;
        return report;
    }

    public static QcTable AnnualTable(EqaAnnualReport r)
    {
        var t = new QcTable
        {
            Title = $"Річний звіт зовнішньої оцінки якості за {r.Year} рік",
            Subtitle =
            {
                "Програми: " + string.Join("; ", r.Programs.Select(p => $"{p.Provider} «{p.Name}» — раундів {p.Rounds.Count}")),
                "Показники без оцінки за рік: " + (r.NotAssessed.Count == 0 ? "немає" : string.Join(", ", r.NotAssessed)),
                "Записи CAPA: " + (r.Capa.Count == 0 ? "немає" : string.Join("; ", r.Capa.Select(c => $"{c.Number} ({c.StatusLabel})"))),
                "Альтернативна оцінка: " + (r.Alternatives.Count == 0 ? "немає" : string.Join("; ", r.Alternatives.Select(a => $"{a.TestCode} — {a.Type}: {a.Conclusion ?? "не завершено"}")))
            },
            Columns = { "Показник", "Прилад", "Оцінено", "Задовільно", "Сумнівно", "Незадовільно", "Частка задовільних, %", "z-score за раундами" },
            Rows = r.Analytes.Select(a => new[]
            {
                a.TestCode, a.AnalyzerName ?? "—", a.Evaluated.ToString(), a.Satisfactory.ToString(), a.Questionable.ToString(), a.Unsatisfactory.ToString(),
                a.SatisfactoryPct.ToString(CultureInfo.InvariantCulture), string.Join("; ", a.ZScores.Select(z => $"{z.RoundNumber}: {QcTableExport.N(z.Z)}"))
            }).ToList(),
            GeneratedAt = r.GeneratedAt
        };
        return t;
    }
}

public sealed class EqaAnnualReport
{
    public int Year { get; set; }
    public string? ReportRunId { get; set; }
    public DateTime GeneratedAt { get; set; }
    public List<EqaAnnualProgram> Programs { get; set; } = new();
    public List<EqaAnnualAnalyte> Analytes { get; set; } = new();
    public List<EqaAnnualAlternative> Alternatives { get; set; } = new();
    public List<string> NotAssessed { get; set; } = new();
    public List<EqaAnnualCapa> Capa { get; set; } = new();
}

public sealed class EqaAnnualProgram
{
    public string ProgramId { get; set; } = "";
    public string Provider { get; set; } = "";
    public string Name { get; set; } = "";
    public string? ParticipantId { get; set; }
    public List<EqaAnnualRound> Rounds { get; set; } = new();
}

public sealed class EqaAnnualRound
{
    public string RoundId { get; set; } = "";
    public string RoundNumber { get; set; } = "";
    public DateTime ReceivedAt { get; set; }
    public DateTime DueAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public string Status { get; set; } = "";
    public int Evaluated { get; set; }
    public int Satisfactory { get; set; }
}

public sealed class EqaAnnualAnalyte
{
    public string TestCode { get; set; } = "";
    public string? AnalyzerId { get; set; }
    public string? AnalyzerName { get; set; }
    public int Evaluated { get; set; }
    public int Satisfactory { get; set; }
    public int Questionable { get; set; }
    public int Unsatisfactory { get; set; }
    public double SatisfactoryPct { get; set; }
    public List<EqaAnnualZ> ZScores { get; set; } = new();
}

public sealed class EqaAnnualZ
{
    public string RoundNumber { get; set; } = "";
    public DateTime At { get; set; }
    public double? Z { get; set; }
}

public sealed class EqaAnnualAlternative
{
    public string TestCode { get; set; } = "";
    public string Type { get; set; } = "";
    public DateTime PerformedAt { get; set; }
    public string? Conclusion { get; set; }
}

public sealed class EqaAnnualCapa
{
    public string Id { get; set; } = "";
    public string Number { get; set; } = "";
    public string Status { get; set; } = "";
    public string StatusLabel { get; set; } = "";
    public string Description { get; set; } = "";
}
