// Розширений ВКЯ (ISO 15189 §7.3.7.2): довідник TEa з версіями (FR-QC-010), Sigma-метрика й діаграма рішень методу (FR-QC-011),
// підказка й застосування правил Вестгарда за Sigma (FR-QC-012), невизначеність вимірювань ISO/TS 20914 (FR-QC-013),
// EWMA і Z-карта (FR-QC-015), зміна лоту контролю та накопичувальна статистика (FR-QC-016).
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class TeaRequest
{
    public string TestCode { get; set; } = "";
    public string? AnalyzerId { get; set; }
    public double TeaPct { get; set; }
    public double? TeaAbs { get; set; }
    public string? Unit { get; set; }
    public string Source { get; set; } = TeaSources.Own;
    public DateTime? ValidFrom { get; set; }
    public string? Comment { get; set; }
}

public sealed class ApplyRulesRequest
{
    /// <summary>Явний набір правил; якщо порожньо — береться підказка для <see cref="Sigma"/>.</summary>
    public List<string>? Rules { get; set; }
    public double? Sigma { get; set; }
    public string? Comment { get; set; }
}

public sealed class SigmaCapaRequest
{
    public string AnalyzerId { get; set; } = "";
    public string TestCode { get; set; } = "";
    public string? MaterialId { get; set; }
    public double Sigma { get; set; }
}

public sealed class CalibratorUncertaintyRequest
{
    public string AnalyzerId { get; set; } = "";
    public string TestCode { get; set; } = "";
    public string CalibratorLot { get; set; } = "";
    public string? CalibratorName { get; set; }
    public double ExpandedUncertaintyPct { get; set; }
    public double CoverageK { get; set; } = 2;
    public string? CertificateRef { get; set; }
    public DateTime? ValidFrom { get; set; }
}

public sealed class UncertaintyReportRequest
{
    public string? AnalyzerId { get; set; }
    public string? TestCode { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public bool IncludeBias { get; set; }
    public double? MauPct { get; set; }
}

public sealed class LotChangeRequest
{
    public string NewLotNumber { get; set; } = "";
    public string? Name { get; set; }
    public DateTime ExpiryDate { get; set; }
    public DateTime? OpenedAt { get; set; }
    public string? Manufacturer { get; set; }
    /// <summary>Цілі виробника для нового лоту (тимчасові); порожньо — копія цілей поточного лоту з позначкою «тимчасові».</summary>
    public List<QcTargetRequest> Targets { get; set; } = new();
}

public sealed class AcceptTargetsRequest
{
    public List<string>? TestCodes { get; set; }
    /// <summary>Деактивувати попередній лот після прийняття цілей.</summary>
    public bool DeactivatePrevious { get; set; }
}

public sealed class QcQualityService
{
    /// <summary>Мінімум точок ВКЯ для Sigma і u_Rw.</summary>
    public const int MinPoints = 20;
    /// <summary>Нового лоту: мінімум вимірювань і серій (днів) для «Прийняти як цілі».</summary>
    public const int LotMinMeasurements = 20, LotMinRuns = 10;

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly NonconformityService _nonconformities;
    private readonly QcSignatureService _signatures;

    public QcQualityService(LisDbContext db, IAuditService audit, ICurrentEmployee current, NonconformityService nonconformities, QcSignatureService signatures)
    {
        _db = db; _audit = audit; _current = current; _nonconformities = nonconformities; _signatures = signatures;
    }

    // ================================================================== TEa (FR-QC-010)

    public async Task<List<object>> TeaListAsync(string? testCode, string? analyzerId, bool history)
    {
        var q = _db.QcTea.AsNoTracking().Where(t => (testCode == null || t.TestCode == testCode) && (analyzerId == null || t.AnalyzerId == analyzerId));
        if (!history) q = q.Where(t => t.ValidTo == null);
        var list = await q.OrderBy(t => t.TestCode).ThenBy(t => t.AnalyzerId).ThenByDescending(t => t.ValidFrom).ToListAsync();
        return list.Select(TeaDto).ToList();
    }

    private static object TeaDto(LabQcTea t) => new
    {
        t.Id, t.TestCode, t.AnalyzerId, t.TeaPct, t.TeaAbs, t.Unit, t.Source, sourceLabel = TeaSources.Label(t.Source), t.ValidFrom, t.ValidTo, isCurrent = t.ValidTo == null,
        t.ApprovedAt, t.ApprovedById, t.ApprovedByName, t.Comment
    };

    /// <summary>Нова версія TEa: чинна версія тієї самої пари закривається датою початку нової (історія зберігається).</summary>
    public async Task<object> CreateTeaAsync(TeaRequest req)
    {
        var testCode = req.TestCode?.Trim() ?? "";
        if (testCode.Length == 0) throw ValidationException.Field("testCode", "Вкажіть показник");
        if (!await _db.Tests.AnyAsync(t => t.Code == testCode)) throw ValidationException.Field("testCode", $"Показник {testCode} не знайдено в довіднику");
        if (req.TeaPct <= 0 || req.TeaPct > 100) throw ValidationException.Field("teaPct", "TEa, % має бути в межах (0; 100]");
        if (req.TeaAbs is <= 0) throw ValidationException.Field("teaAbs", "Абсолютна межа має бути > 0");
        if (!TeaSources.All.Contains(req.Source)) throw ValidationException.Field("source", "Джерело: " + string.Join(", ", TeaSources.All));
        var analyzerId = string.IsNullOrWhiteSpace(req.AnalyzerId) ? null : req.AnalyzerId;
        if (analyzerId != null && !await _db.Analyzers.AnyAsync(a => a.Id == analyzerId)) throw ValidationException.Field("analyzerId", "Аналізатор не знайдено");
        var from = req.ValidFrom ?? DateTime.UtcNow;
        var current = await _db.QcTea.Where(t => t.TestCode == testCode && t.AnalyzerId == analyzerId && t.ValidTo == null).ToListAsync();
        foreach (var c in current)
        {
            if (c.ValidFrom >= from) throw new ConflictException($"Чинна версія TEa діє з {c.ValidFrom:dd.MM.yyyy} — нова версія має починатися пізніше");
            c.ValidTo = from;
        }
        var tea = new LabQcTea
        {
            TestCode = testCode, AnalyzerId = analyzerId, TeaPct = req.TeaPct, TeaAbs = req.TeaAbs, Unit = req.Unit, Source = req.Source, ValidFrom = from,
            ApprovedAt = DateTime.UtcNow, ApprovedById = NullIfEmpty(_current.EmployeeId), ApprovedByName = _current.FullName, Comment = req.Comment
        };
        _db.QcTea.Add(tea);
        _audit.Log(current.Count > 0 ? "TEA_NEW_VERSION" : "CREATE", "lab_qc_tea", tea.Id,
            current.Count > 0 ? new { current[0].TeaPct, current[0].TeaAbs, current[0].Source, current[0].ValidFrom } : null,
            new { testCode, analyzerId, req.TeaPct, req.TeaAbs, req.Source, validFrom = from });
        await _db.SaveChangesAsync();
        return TeaDto(tea);
    }

    /// <summary>
    /// Довідкові значення TEa CLIA 2024 (42 CFR 493, фінальне правило 2024) для базової біохімії, гематології й коагуляції.
    /// Абсолютні межі переведено в одиниці СІ. Завантажуються лише на запит адміністратора для показників, наявних у довіднику й без чинного TEa.
    /// </summary>
    public static readonly (string Code, double Pct, double? Abs, string? Unit)[] Clia2024 =
    {
        ("GLU", 8, 0.33, "ммоль/л"), ("CREAT", 10, 17.7, "мкмоль/л"), ("UREA", 9, 0.71, "ммоль/л"), ("ALT", 15, 6, "Од/л"), ("AST", 15, 6, "Од/л"),
        ("ALP", 20, null, null), ("GGT", 15, 5, "Од/л"), ("BIL_TOT", 20, 6.8, "мкмоль/л"), ("PROT_TOT", 8, null, null), ("ALB", 8, null, null),
        ("CHOL", 10, null, null), ("TG", 15, null, null), ("HDL", 20, 0.16, "ммоль/л"), ("UA", 10, null, null), ("CK", 20, null, null), ("LDH", 15, null, null),
        ("AMYL", 20, null, null), ("K", 5, 0.3, "ммоль/л"), ("NA", 3, 4, "ммоль/л"), ("CL", 5, null, null), ("CA", 10, 0.25, "ммоль/л"), ("MG", 15, null, null),
        ("FE", 15, null, null), ("TSH", 20, 0.2, "мМО/л"), ("HBA1C", 8, null, null), ("WBC", 10, null, null), ("RBC", 4, null, null), ("HGB", 4, null, null),
        ("HCT", 4, null, null), ("PLT", 25, null, null), ("PT", 15, null, null), ("APTT", 15, null, null), ("INR", 20, null, null)
    };

    public async Task<object> ImportReferenceTeaAsync(string source)
    {
        if (source != TeaSources.Clia2024) throw ValidationException.Field("source", "Вбудований довідник є лише для CLIA_2024; інші джерела вводяться вручну");
        var codes = await _db.Tests.AsNoTracking().Select(t => t.Code).ToListAsync();
        var existing = await _db.QcTea.AsNoTracking().Where(t => t.ValidTo == null && t.AnalyzerId == null).Select(t => t.TestCode).ToListAsync();
        var added = new List<string>();
        var now = DateTime.UtcNow;
        foreach (var (code, pct, abs, unit) in Clia2024)
        {
            if (!codes.Contains(code) || existing.Contains(code)) continue;
            _db.QcTea.Add(new LabQcTea
            {
                TestCode = code, TeaPct = pct, TeaAbs = abs, Unit = unit, Source = TeaSources.Clia2024, ValidFrom = now, ApprovedAt = now,
                ApprovedById = NullIfEmpty(_current.EmployeeId), ApprovedByName = _current.FullName, Comment = "Довідник CLIA 2024"
            });
            added.Add(code);
        }
        _audit.Log("TEA_IMPORT", "lab_qc_tea", "CLIA_2024", null, new { added });
        await _db.SaveChangesAsync();
        return new { source, added, skipped = Clia2024.Length - added.Count };
    }

    /// <summary>Чинне на дату TEa: для пари «прилад + показник», інакше загальне для показника.</summary>
    public async Task<LabQcTea?> EffectiveTeaAsync(string testCode, string? analyzerId, DateTime at)
    {
        var list = await _db.QcTea.AsNoTracking()
            .Where(t => t.TestCode == testCode && (t.AnalyzerId == null || t.AnalyzerId == analyzerId) && t.ValidFrom <= at && (t.ValidTo == null || t.ValidTo > at)).ToListAsync();
        return list.OrderBy(t => t.AnalyzerId == null ? 1 : 0).ThenByDescending(t => t.ValidFrom).FirstOrDefault();
    }

    /// <summary>TEa, % на рівні концентрації: більша з відносної і абсолютної межі.</summary>
    public static double EffectivePct(LabQcTea tea, double? level) =>
        tea.TeaAbs.HasValue && level.HasValue && Math.Abs(level.Value) > 1e-12 ? Math.Max(tea.TeaPct, tea.TeaAbs.Value / Math.Abs(level.Value) * 100) : tea.TeaPct;

    // ================================================================== серії ВКЯ для розрахунків

    private sealed record QcSeries(LabQcMaterial Material, LabQcTarget Target, List<LabQcResult> Results);

    /// <summary>Точки ВКЯ для розрахунку прецизійності: без бракувань і без точок, знятих коригувальною дією.</summary>
    private async Task<List<QcSeries>> SeriesAsync(string? analyzerId, string? testCode, DateTime from, DateTime to, string? materialId = null)
    {
        var materials = await _db.QcMaterials.AsNoTracking().Include(m => m.Targets).Include(m => m.Analyzer)
            .Where(m => m.RecordState != RecordStates.Deleted && (materialId == null || m.Id == materialId) && (analyzerId == null || m.AnalyzerId == analyzerId)).ToListAsync();
        var ids = materials.Select(m => m.Id).ToList();
        var results = await _db.QcResults.AsNoTracking()
            .Where(r => ids.Contains(r.QcMaterialId) && (testCode == null || r.TestCode == testCode) && r.RunAt >= from && r.RunAt <= to && !r.IsRejection && r.ResolvedAt == null)
            .OrderBy(r => r.RunAt).ToListAsync();
        var list = new List<QcSeries>();
        foreach (var m in materials.OrderBy(m => m.Analyzer?.Name).ThenBy(m => m.Level))
            foreach (var t in m.Targets.Where(t => testCode == null || t.TestCode == testCode).OrderBy(t => t.TestCode))
                list.Add(new QcSeries(m, t, results.Where(r => r.QcMaterialId == m.Id && r.TestCode == t.TestCode).ToList()));
        return list;
    }

    private async Task<List<double>> EqaDeviationsAsync(string testCode, string analyzerId, DateTime to, int take)
    {
        var list = await _db.EqaResults.AsNoTracking()
            .Where(r => r.TestCode == testCode && (r.AnalyzerId == null || r.AnalyzerId == analyzerId) && r.DeviationPct != null && r.Evaluation != EqaEvaluations.Pending && r.EvaluatedAt != null && r.EvaluatedAt <= to)
            .OrderByDescending(r => r.EvaluatedAt).Take(take).Select(r => r.DeviationPct!.Value).ToListAsync();
        return list;
    }

    private static (DateTime f, DateTime t) Period(DateTime? from, DateTime? to, int defaultMonths)
    {
        var t = to ?? DateTime.UtcNow;
        if (to.HasValue && to.Value.TimeOfDay == TimeSpan.Zero) t = to.Value.Date.AddDays(1).AddTicks(-1);
        return (from ?? t.AddMonths(-defaultMonths), t);
    }

    // ================================================================== Sigma (FR-QC-011/012)

    public async Task<object> SigmaAsync(string? analyzerId, string? testCode, DateTime? from, DateTime? to, string? biasSource, int eqaRounds = 5)
    {
        var rows = await SigmaRowsAsync(analyzerId, testCode, from, to, biasSource, eqaRounds);
        var (f, t) = Period(from, to, 3);
        return new { from = f, to = t, biasSource = NormalizeBiasSource(biasSource), minPoints = MinPoints, rows };
    }

    private static string NormalizeBiasSource(string? s) => string.Equals(s, "EQA", StringComparison.OrdinalIgnoreCase) ? "EQA" : "QC";

    public async Task<List<SigmaRow>> SigmaRowsAsync(string? analyzerId, string? testCode, DateTime? from, DateTime? to, string? biasSource, int eqaRounds = 5)
    {
        var (f, t) = Period(from, to, 3);
        var source = NormalizeBiasSource(biasSource);
        var rows = new List<SigmaRow>();
        foreach (var s in await SeriesAsync(analyzerId, testCode, f, t))
        {
            var stats = QcStatistics.Compute(s.Results.Select(r => r.MeasuredValue), s.Target.TargetMean);
            var tea = await EffectiveTeaAsync(s.Target.TestCode, s.Material.AnalyzerId, t);
            var row = new SigmaRow
            {
                AnalyzerId = s.Material.AnalyzerId, AnalyzerName = s.Material.Analyzer?.Name, TestCode = s.Target.TestCode, MaterialId = s.Material.Id, MaterialName = s.Material.Name,
                Level = s.Material.Level, LotNumber = s.Material.LotNumber, N = stats.N, Mean = stats.N > 0 ? stats.Mean : null, Sd = stats.N > 1 ? stats.Sd : null,
                CvPct = stats.N > 1 ? stats.CvPct : null, BiasSource = source, ActiveRules = s.Material.ActiveRules
            };
            if (tea != null) { row.TeaPct = Math.Round(EffectivePct(tea, s.Target.TargetMean), 2); row.TeaSource = tea.Source; row.TeaSourceLabel = TeaSources.Label(tea.Source); }
            if (source == "EQA")
            {
                var devs = await EqaDeviationsAsync(s.Target.TestCode, s.Material.AnalyzerId, t, eqaRounds);
                row.BiasPct = devs.Count > 0 ? Math.Round(devs.Average(), 2) : null;
                row.BiasLabel = devs.Count > 0 ? $"ЗОЯ: середнє відхилення за {devs.Count} останніх раундів" : "ЗОЯ: немає оцінених раундів";
            }
            else
            {
                row.BiasPct = stats.BiasPct;
                row.BiasLabel = s.Target.IsProvisional ? "ВКЯ: проти тимчасової цілі виробника" : "ВКЯ: (mean − ціль) / ціль";
            }

            if (stats.N < MinPoints) { row.Status = "INSUFFICIENT_DATA"; row.StatusText = $"Недостатньо даних: {stats.N} з {MinPoints} точок ВКЯ"; }
            else if (tea == null) { row.Status = "NO_TEA"; row.StatusText = "Не задано TEa"; }
            else if (row.BiasPct == null) { row.Status = "NO_BIAS"; row.StatusText = "Немає даних для bias (" + row.BiasLabel + ")"; }
            else if (row.CvPct is not > 0) { row.Status = "INSUFFICIENT_DATA"; row.StatusText = "CV = 0 — недостатньо варіації"; }
            else
            {
                row.Sigma = SigmaMetric.Compute(row.TeaPct!.Value, row.BiasPct.Value, row.CvPct.Value);
                row.SigmaClass = SigmaMetric.Class(row.Sigma!.Value);
                row.ClassLabel = SigmaMetric.ClassLabel(row.SigmaClass);
                row.ChartX = Math.Round(row.CvPct.Value / row.TeaPct.Value, 3);
                row.ChartY = Math.Round(Math.Abs(row.BiasPct.Value) / row.TeaPct.Value, 3);
                row.Suggestion = SigmaMetric.SuggestRules(row.Sigma.Value);
                row.Status = "OK";
                row.StatusText = $"σ = {row.Sigma:0.0#}";
            }
            rows.Add(row);
        }
        return rows;
    }

    public async Task<byte[]> SigmaExportAsync(string? analyzerId, string? testCode, DateTime? from, DateTime? to, string? biasSource, int eqaRounds, string format)
    {
        var rows = await SigmaRowsAsync(analyzerId, testCode, from, to, biasSource, eqaRounds);
        var (f, t) = Period(from, to, 3);
        var table = new QcTable
        {
            Title = "Sigma-метрика методів (ВКЯ)",
            Subtitle = { $"Період: {f:dd.MM.yyyy} – {t:dd.MM.yyyy}; джерело bias: {(NormalizeBiasSource(biasSource) == "EQA" ? "ЗОЯ" : "ВКЯ")}; σ = (TEa − |bias|) / CV" },
            Columns = { "Прилад", "Показник", "Матеріал", "Рівень", "Лот", "N", "CV, %", "TEa, %", "Джерело TEa", "bias, %", "σ", "Клас", "Правила (підказка)", "Стан" },
            Rows = rows.Select(r => new[]
            {
                r.AnalyzerName ?? r.AnalyzerId, r.TestCode, r.MaterialName ?? "", r.Level ?? "", r.LotNumber ?? "", r.N.ToString(), QcTableExport.N(r.CvPct), QcTableExport.N(r.TeaPct),
                r.TeaSourceLabel ?? "", QcTableExport.N(r.BiasPct), QcTableExport.N(r.Sigma), r.ClassLabel ?? "", r.Suggestion == null ? "" : string.Join("/", r.Suggestion.Rules) + $", N={r.Suggestion.MeasurementsPerRun}", r.StatusText ?? ""
            }).ToList()
        };
        _db.ReportRuns.Add(new LabReportRun { ReportType = "QC_SIGMA", ParamsJson = JsonSerializer.Serialize(new { analyzerId, testCode, from = f, to = t, biasSource }), RunBy = _current.EmployeeId, Format = format, Rows = rows.Count });
        await _db.SaveChangesAsync();
        return format == "pdf" ? QcTableExport.ToPdf(table) : QcTableExport.ToXlsx(table);
    }

    /// <summary>FR-QC-012: застосувати набір правил до матеріалу (лише дією користувача) з аудитом «було → стало».</summary>
    public async Task<object> ApplyRulesAsync(string materialId, ApplyRulesRequest req)
    {
        var m = await _db.QcMaterials.FirstOrDefaultAsync(x => x.Id == materialId) ?? throw NotFoundException.For("Контрольний матеріал", materialId);
        List<string> rules;
        string? basis = null;
        if (req.Rules is { Count: > 0 }) rules = QcService.NormalizeRules(req.Rules);
        else if (req.Sigma.HasValue)
        {
            var s = SigmaMetric.SuggestRules(req.Sigma.Value);
            rules = s.Rules.ToList();
            if (!rules.Contains(WestgardRules.R12s)) rules.Insert(0, WestgardRules.R12s); // попередження 1_2s лишається для інформування
            basis = $"Підказка за σ = {req.Sigma.Value:0.0#}: {s.Text}";
        }
        else throw new ValidationException("Вкажіть набір правил (rules) або значення σ (sigma)");
        var before = m.ActiveRules;
        m.ActiveRules = rules;
        _audit.Log("QC_RULES_APPLY", "lab_qc_material", m.Id, new { activeRules = before }, new { activeRules = rules, sigma = req.Sigma }, basis ?? req.Comment);
        await _db.SaveChangesAsync();
        return new { materialId = m.Id, before, after = rules, basis };
    }

    /// <summary>σ &lt; 3 — запис CAPA (один на прилад + показник + місяць).</summary>
    public async Task<object> SigmaCapaAsync(SigmaCapaRequest req)
    {
        if (req.Sigma >= 3) throw ValidationException.Field("sigma", "Запис CAPA пропонується лише для σ < 3");
        if (!await _db.Analyzers.AnyAsync(a => a.Id == req.AnalyzerId)) throw ValidationException.Field("analyzerId", "Аналізатор не знайдено");
        var name = await _db.Analyzers.Where(a => a.Id == req.AnalyzerId).Select(a => a.Name).FirstAsync();
        var n = await _nonconformities.RegisterQualityEventAsync(NonconformitySources.Other, $"SIGMA:{req.AnalyzerId}:{req.TestCode}:{DateTime.UtcNow:yyyy-MM}",
            NonconformityStages.Analytical, NonconformitySeverities.High,
            $"Sigma-метрика {req.TestCode} на приладі {name}: σ = {req.Sigma:0.0#} (< 3) — метод непридатний для рутинного контролю", req.AnalyzerId, req.TestCode, "Автоматично: Sigma < 3");
        await _db.SaveChangesAsync();
        return new { nonconformityId = n.Id, number = n.Number, status = n.Status };
    }

    // ================================================================== невизначеність (FR-QC-013)

    public async Task<List<LabQcCalibratorUncertainty>> CalibratorUncertaintiesAsync(string? analyzerId, string? testCode) =>
        await _db.QcCalibratorUncertainties.AsNoTracking().Where(c => (analyzerId == null || c.AnalyzerId == analyzerId) && (testCode == null || c.TestCode == testCode))
            .OrderBy(c => c.TestCode).ThenByDescending(c => c.ValidFrom).ToListAsync();

    public async Task<LabQcCalibratorUncertainty> CreateCalibratorUncertaintyAsync(CalibratorUncertaintyRequest req)
    {
        if (!await _db.Analyzers.AnyAsync(a => a.Id == req.AnalyzerId)) throw ValidationException.Field("analyzerId", "Аналізатор не знайдено");
        if (string.IsNullOrWhiteSpace(req.TestCode)) throw ValidationException.Field("testCode", "Вкажіть показник");
        if (string.IsNullOrWhiteSpace(req.CalibratorLot)) throw ValidationException.Field("calibratorLot", "Вкажіть лот калібратора");
        if (req.ExpandedUncertaintyPct <= 0) throw ValidationException.Field("expandedUncertaintyPct", "Розширена невизначеність має бути > 0");
        if (req.CoverageK <= 0) throw ValidationException.Field("coverageK", "k має бути > 0");
        var c = new LabQcCalibratorUncertainty
        {
            AnalyzerId = req.AnalyzerId, TestCode = req.TestCode.Trim(), CalibratorLot = req.CalibratorLot.Trim(), CalibratorName = req.CalibratorName,
            ExpandedUncertaintyPct = req.ExpandedUncertaintyPct, CoverageK = req.CoverageK, CertificateRef = req.CertificateRef, ValidFrom = req.ValidFrom ?? DateTime.UtcNow
        };
        _db.QcCalibratorUncertainties.Add(c);
        _audit.Log("CREATE", "lab_qc_calibrator_uncertainty", c.Id, null, req);
        await _db.SaveChangesAsync();
        return c;
    }

    public async Task DeleteCalibratorUncertaintyAsync(string id)
    {
        var c = await _db.QcCalibratorUncertainties.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Невизначеність калібратора", id);
        _db.QcCalibratorUncertainties.Remove(c);
        _audit.Log("DELETE", "lab_qc_calibrator_uncertainty", id, new { c.TestCode, c.CalibratorLot, c.ExpandedUncertaintyPct }, null);
        await _db.SaveChangesAsync();
    }

    public async Task<List<UncertaintyRow>> UncertaintyRowsAsync(UncertaintyReportRequest req)
    {
        var (f, t) = Period(req.From, req.To, 6);
        var rows = new List<UncertaintyRow>();
        foreach (var s in await SeriesAsync(req.AnalyzerId, req.TestCode, f, t))
        {
            var stats = QcStatistics.Compute(s.Results.Select(r => r.MeasuredValue), s.Target.TargetMean);
            var row = new UncertaintyRow
            {
                AnalyzerId = s.Material.AnalyzerId, AnalyzerName = s.Material.Analyzer?.Name, TestCode = s.Target.TestCode, MaterialId = s.Material.Id, MaterialName = s.Material.Name,
                Level = s.Material.Level, Unit = s.Target.Unit, N = stats.N, Mean = stats.N > 0 ? stats.Mean : null, From = f, To = t, IncludeBias = req.IncludeBias
            };
            var cal = await _db.QcCalibratorUncertainties.AsNoTracking()
                .Where(c => c.AnalyzerId == s.Material.AnalyzerId && c.TestCode == s.Target.TestCode && c.ValidFrom <= t).OrderByDescending(c => c.ValidFrom).FirstOrDefaultAsync();
            if (cal != null) { row.UCalPct = Math.Round(MeasurementUncertainty.CalibratorStandard(cal.ExpandedUncertaintyPct, cal.CoverageK), 3); row.UCalSource = $"Калібратор {cal.CalibratorName} лот {cal.CalibratorLot}: U = {cal.ExpandedUncertaintyPct}% (k = {cal.CoverageK})"; }
            else row.UCalSource = "без u_cal (немає сертифіката калібратора)";
            if (req.IncludeBias)
            {
                var devs = await EqaDeviationsAsync(s.Target.TestCode, s.Material.AnalyzerId, t, 50);
                var rms = MeasurementUncertainty.Rms(devs.Select(d => d));
                row.UBiasPct = rms.HasValue ? Math.Round(rms.Value, 3) : null;
                row.UBiasSource = devs.Count > 0 ? $"RMS зміщень ЗОЯ, {devs.Count} результатів" : "немає оцінених результатів ЗОЯ";
            }
            var tea = await EffectiveTeaAsync(s.Target.TestCode, s.Material.AnalyzerId, t);
            row.MauPct = req.MauPct ?? (tea != null ? Math.Round(EffectivePct(tea, s.Target.TargetMean) / 2, 2) : null);
            row.MauSource = req.MauPct.HasValue ? "задано користувачем" : tea != null ? $"TEa/2 ({TeaSources.Label(tea.Source)})" : "не задано (немає TEa)";

            if (stats.N < MinPoints || stats.N < 2)
            {
                row.Status = "INSUFFICIENT_DATA";
                row.StatusText = $"Недостатньо даних: {stats.N} з {MinPoints} точок ВКЯ";
            }
            else
            {
                row.URwPct = stats.CvPct;
                var b = MeasurementUncertainty.Compute(stats.CvPct, row.UCalPct, req.IncludeBias ? row.UBiasPct : null);
                row.UcPct = b.UcPct; row.K = b.K; row.UPct = b.UPct;
                row.UUnits = row.Mean.HasValue ? Math.Round(b.UPct * Math.Abs(row.Mean.Value) / 100, 4) : null;
                row.Verdict = row.MauPct.HasValue ? (b.UPct <= row.MauPct.Value ? "MEETS" : "EXCEEDS") : null;
                row.VerdictText = row.Verdict switch { "MEETS" => "відповідає цільовій невизначеності", "EXCEEDS" => "перевищує цільову невизначеність", _ => "цільову невизначеність не задано" };
                row.Status = "OK";
                row.StatusText = (cal == null ? "без u_cal; " : "") + $"U = {b.UPct:0.0}% (k = 2)";
            }
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>Звіт «Невизначеність вимірювань»: знімок розрахунку в lab_report_run + підпис виконавця (FR-GAP-042).</summary>
    public async Task<object> UncertaintyReportAsync(UncertaintyReportRequest req)
    {
        var rows = await UncertaintyRowsAsync(req);
        var (f, t) = Period(req.From, req.To, 6);
        var payload = new { request = req, from = f, to = t, calculatedAt = DateTime.UtcNow, rows };
        var run = new LabReportRun { ReportType = "QC_UNCERTAINTY", ParamsJson = JsonSerializer.Serialize(payload, JsonDefaults.Options), RunBy = _current.EmployeeId, Format = "json", Rows = rows.Count };
        _db.ReportRuns.Add(run);
        var sig = await _signatures.SignAsync(QcSignatureDocuments.UncertaintyReport, run.Id, "PERFORMED", run.ParamsJson);
        _audit.Log("REPORT", "lab_report_run", run.Id, null, new { type = run.ReportType, rows = rows.Count });
        await _db.SaveChangesAsync();
        return new { reportId = run.Id, run.RunAt, from = f, to = t, rows, signatures = new[] { sig } };
    }

    public async Task<object> UncertaintyReportGetAsync(string id)
    {
        var run = await _db.ReportRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.ReportType == "QC_UNCERTAINTY") ?? throw NotFoundException.For("Звіт невизначеності", id);
        return new { reportId = run.Id, run.RunAt, run.RunBy, report = JsonDocument.Parse(run.ParamsJson ?? "{}").RootElement, signatures = await _signatures.ListAsync(QcSignatureDocuments.UncertaintyReport, id) };
    }

    public async Task<byte[]> UncertaintyReportExportAsync(string id, string format)
    {
        var run = await _db.ReportRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.ReportType == "QC_UNCERTAINTY") ?? throw NotFoundException.For("Звіт невизначеності", id);
        using var doc = JsonDocument.Parse(run.ParamsJson ?? "{}");
        var root = doc.RootElement;
        var rows = root.GetProperty("rows").Deserialize<List<UncertaintyRow>>(JsonDefaults.Options) ?? new();
        var sigs = await _signatures.ListAsync(QcSignatureDocuments.UncertaintyReport, id);
        var table = new QcTable
        {
            Title = "Невизначеність вимірювань (ISO/TS 20914:2019, «зверху вниз»)",
            Subtitle = { $"Період: {root.GetProperty("from").GetDateTime():dd.MM.yyyy} – {root.GetProperty("to").GetDateTime():dd.MM.yyyy}; дата розрахунку {run.RunAt:dd.MM.yyyy HH:mm} UTC",
                         "u_c = √(u_Rw² + u_cal² [+ u_bias²]); U = k·u_c, k = 2 (≈ 95 %); u_Rw — CV проміжної прецизійності ВКЯ (без бракувань)" },
            Columns = { "Прилад", "Показник", "Рівень (матеріал)", "N", "Рівень конц.", "u_Rw, %", "u_cal, %", "u_bias, %", "u_c, %", "U, %", "U, од.", "MAU, %", "Висновок", "Джерела" },
            Rows = rows.Select(r => new[]
            {
                r.AnalyzerName ?? r.AnalyzerId, r.TestCode, $"{r.Level} ({r.MaterialName})", r.N.ToString(), QcTableExport.N(r.Mean, 3) + (r.Unit == null ? "" : " " + r.Unit),
                QcTableExport.N(r.URwPct), QcTableExport.N(r.UCalPct), QcTableExport.N(r.UBiasPct), QcTableExport.N(r.UcPct), QcTableExport.N(r.UPct, 1), QcTableExport.N(r.UUnits, 3),
                QcTableExport.N(r.MauPct), r.VerdictText ?? r.StatusText ?? "", $"{r.UCalSource}; {r.UBiasSource}; MAU: {r.MauSource}"
            }).ToList(),
            Signatures = sigs.Select(QcSignatureService.Line).ToList(),
            GeneratedAt = DateTime.UtcNow
        };
        return format == "pdf" ? QcTableExport.ToPdf(table) : QcTableExport.ToXlsx(table);
    }

    // ================================================================== EWMA і Z-карта (FR-QC-015)

    public async Task<object> EwmaAsync(string? materialId, string? analyzerId, string testCode, int days, double lambda, double l)
    {
        if (string.IsNullOrWhiteSpace(testCode)) throw ValidationException.Field("testCode", "Вкажіть testCode");
        var material = await _db.QcMaterials.AsNoTracking().Include(m => m.Targets)
            .Where(m => (materialId == null || m.Id == materialId) && (analyzerId == null || m.AnalyzerId == analyzerId) && m.Targets.Any(t => t.TestCode == testCode))
            .OrderByDescending(m => m.IsActive).ThenByDescending(m => m.CreatedOn).FirstOrDefaultAsync()
            ?? throw new NotFoundException($"Контрольний матеріал із цільовим значенням {testCode} не знайдено");
        var target = material.Targets.First(t => t.TestCode == testCode);
        var since = DateTime.UtcNow.AddDays(-days);
        var results = await _db.QcResults.AsNoTracking().Where(r => r.QcMaterialId == material.Id && r.TestCode == testCode && r.RunAt >= since).OrderBy(r => r.RunAt).ToListAsync();
        EwmaResult e;
        try { e = EwmaChart.Compute(results.Select(r => r.MeasuredValue).ToList(), target.TargetMean, target.TargetSd, lambda, l); }
        catch (ArgumentException ex) { throw new ValidationException(ex.Message); }
        return new
        {
            materialId = material.Id, materialName = material.Name, material.Level, material.LotNumber, material.AnalyzerId, testCode, targetMean = target.TargetMean, targetSd = target.TargetSd,
            lambda = e.Lambda, L = e.L, center = e.Center, upper = e.Upper, lower = e.Lower,
            signal = e.FirstSignalIndex.HasValue ? new { index = e.FirstSignalIndex.Value, at = results[e.FirstSignalIndex.Value].RunAt, text = "EWMA за межею — малий систематичний зсув" } : null,
            points = e.Points.Select(p => new { at = results[p.Index].RunAt, value = p.Value, ewma = p.Ewma, outOfControl = p.OutOfControl, rules = results[p.Index].ViolatedRules })
        };
    }

    public async Task<object> ZChartAsync(string analyzerId, string testCode, int days)
    {
        if (string.IsNullOrWhiteSpace(analyzerId) || string.IsNullOrWhiteSpace(testCode)) throw new ValidationException("Вкажіть analyzerId і testCode");
        var since = DateTime.UtcNow.AddDays(-days);
        var materials = await _db.QcMaterials.AsNoTracking().Include(m => m.Targets)
            .Where(m => m.AnalyzerId == analyzerId && m.RecordState != RecordStates.Deleted && m.Targets.Any(t => t.TestCode == testCode)).OrderBy(m => m.Level).ToListAsync();
        var ids = materials.Select(m => m.Id).ToList();
        var results = await _db.QcResults.AsNoTracking().Where(r => ids.Contains(r.QcMaterialId) && r.TestCode == testCode && r.RunAt >= since).OrderBy(r => r.RunAt).ToListAsync();
        return new
        {
            analyzerId, testCode, days,
            series = materials.Select(m => new
            {
                materialId = m.Id, materialName = m.Name, m.Level, m.LotNumber, m.IsActive,
                points = results.Where(r => r.QcMaterialId == m.Id).Select(r => new { at = r.RunAt, z = Math.Round((r.MeasuredValue - r.TargetMean) / r.TargetSd, 3), value = r.MeasuredValue, rules = r.ViolatedRules, status = r.IsRejection ? "REJECTION" : r.IsWarning ? "WARNING" : "OK" })
            })
        };
    }

    // ================================================================== накопичувальна статистика (FR-QC-016, R3)

    public async Task<object> CumulativeAsync(string analyzerId, string testCode)
    {
        if (string.IsNullOrWhiteSpace(analyzerId) || string.IsNullOrWhiteSpace(testCode)) throw new ValidationException("Вкажіть analyzerId і testCode");
        var materials = await _db.QcMaterials.AsNoTracking().Include(m => m.Targets)
            .Where(m => m.AnalyzerId == analyzerId && m.Targets.Any(t => t.TestCode == testCode)).ToListAsync();
        var ids = materials.Select(m => m.Id).ToList();
        var results = await _db.QcResults.AsNoTracking().Where(r => ids.Contains(r.QcMaterialId) && r.TestCode == testCode && !r.IsRejection).OrderBy(r => r.RunAt).ToListAsync();
        object Stat(IEnumerable<LabQcResult> rs)
        {
            var list = rs.ToList();
            var st = QcStatistics.Compute(list.Select(r => r.MeasuredValue));
            return new { n = st.N, mean = st.Mean, sd = st.Sd, cvPct = st.CvPct, from = list.FirstOrDefault()?.RunAt, to = list.LastOrDefault()?.RunAt };
        }
        return new
        {
            analyzerId, testCode,
            levels = materials.GroupBy(m => m.Level).OrderBy(g => g.Key).Select(g =>
            {
                var lvlIds = g.Select(m => m.Id).ToHashSet();
                var lvl = results.Where(r => lvlIds.Contains(r.QcMaterialId)).ToList();
                return new
                {
                    level = g.Key,
                    allTime = Stat(lvl),
                    lots = g.OrderBy(m => m.CreatedOn).Select(m => new { materialId = m.Id, m.Name, m.LotNumber, m.IsActive, stats = Stat(lvl.Where(r => r.QcMaterialId == m.Id)) }),
                    monthly = lvl.GroupBy(r => new DateTime(r.RunAt.Year, r.RunAt.Month, 1)).OrderBy(x => x.Key)
                        .Select(x => { var st = QcStatistics.Compute(x.Select(r => r.MeasuredValue)); return new { month = x.Key.ToString("yyyy-MM"), n = st.N, mean = st.Mean, sd = st.Sd, cvPct = st.CvPct }; })
                };
            })
        };
    }

    // ================================================================== зміна лоту контролю (FR-QC-016)

    /// <summary>Новий лот того самого контролю: окремий матеріал із тимчасовими цілями виробника, старий лишається активним (паралельні вимірювання).</summary>
    public async Task<LabQcMaterial> LotChangeAsync(string materialId, LotChangeRequest req)
    {
        var old = await _db.QcMaterials.AsNoTracking().Include(m => m.Targets).FirstOrDefaultAsync(m => m.Id == materialId) ?? throw NotFoundException.For("Контрольний матеріал", materialId);
        if (string.IsNullOrWhiteSpace(req.NewLotNumber)) throw ValidationException.Field("newLotNumber", "Вкажіть номер нового лоту");
        if (req.NewLotNumber.Trim() == old.LotNumber) throw ValidationException.Field("newLotNumber", "Номер нового лоту збігається з поточним");
        if (req.ExpiryDate == default) throw ValidationException.Field("expiryDate", "Вкажіть термін придатності нового лоту");
        if (await _db.QcMaterials.AnyAsync(m => m.AnalyzerId == old.AnalyzerId && m.LotNumber == req.NewLotNumber.Trim() && m.RecordState != RecordStates.Deleted))
            throw new ConflictException($"Лот {req.NewLotNumber} уже зареєстровано на цьому приладі");
        var m = new LabQcMaterial
        {
            AnalyzerId = old.AnalyzerId, Name = string.IsNullOrWhiteSpace(req.Name) ? old.Name : req.Name.Trim(), Level = old.Level, LotNumber = req.NewLotNumber.Trim(),
            Manufacturer = req.Manufacturer ?? old.Manufacturer, ExpiryDate = req.ExpiryDate, OpenedAt = req.OpenedAt, OpenStabilityDays = old.OpenStabilityDays, IsActive = true,
            ActiveRulesJson = old.ActiveRulesJson, PreviousMaterialId = old.Id
        };
        var targets = req.Targets.Count > 0 ? req.Targets : old.Targets.Select(t => new QcTargetRequest { TestCode = t.TestCode, TargetMean = t.TargetMean, TargetSd = t.TargetSd, Unit = t.Unit, TeaPct = t.TeaPct }).ToList();
        foreach (var t in targets)
        {
            if (t.TargetSd <= 0) throw ValidationException.Field("targets", $"SD для {t.TestCode} має бути > 0");
            m.Targets.Add(new LabQcTarget { QcMaterialId = m.Id, TestCode = t.TestCode, TargetMean = t.TargetMean, TargetSd = t.TargetSd, Unit = t.Unit, TeaPct = t.TeaPct, IsProvisional = true });
        }
        _db.QcMaterials.Add(m);
        _audit.Log("QC_LOT_CHANGE", "lab_qc_material", m.Id, new { previousMaterialId = old.Id, old.LotNumber }, new { m.LotNumber, m.ExpiryDate, targets = targets.Select(t => new { t.TestCode, t.TargetMean, t.TargetSd }) });
        await _db.SaveChangesAsync();
        return await _db.QcMaterials.AsNoTracking().Include(x => x.Targets).FirstAsync(x => x.Id == m.Id);
    }

    public async Task<object> LotStatsAsync(string materialId)
    {
        var m = await _db.QcMaterials.AsNoTracking().Include(x => x.Targets).FirstOrDefaultAsync(x => x.Id == materialId) ?? throw NotFoundException.For("Контрольний матеріал", materialId);
        var results = await _db.QcResults.AsNoTracking().Where(r => r.QcMaterialId == m.Id && !r.IsRejection).ToListAsync();
        // паралельний період — з першого вимірювання нового лоту
        var parallelFrom = results.Count > 0 ? results.Min(r => r.RunAt) : m.CreatedOn;
        var previous = m.PreviousMaterialId == null ? new List<LabQcResult>()
            : await _db.QcResults.AsNoTracking().Where(r => r.QcMaterialId == m.PreviousMaterialId && !r.IsRejection && r.RunAt >= parallelFrom).ToListAsync();
        return new
        {
            materialId = m.Id, m.LotNumber, m.PreviousMaterialId, minMeasurements = LotMinMeasurements, minRuns = LotMinRuns,
            tests = m.Targets.OrderBy(t => t.TestCode).Select(t =>
            {
                var own = results.Where(r => r.TestCode == t.TestCode).ToList();
                var st = QcStatistics.Compute(own.Select(r => r.MeasuredValue));
                var runs = own.Select(r => r.RunAt.Date).Distinct().Count();
                var prev = QcStatistics.Compute(previous.Where(r => r.TestCode == t.TestCode).Select(r => r.MeasuredValue));
                return new
                {
                    testCode = t.TestCode, t.TargetMean, t.TargetSd, t.IsProvisional, n = st.N, runs, mean = st.N > 0 ? st.Mean : (double?)null, sd = st.N > 1 ? st.Sd : (double?)null, cvPct = st.N > 1 ? st.CvPct : (double?)null,
                    canAccept = st.N >= LotMinMeasurements && runs >= LotMinRuns && st.Sd > 0,
                    parallelPrevious = new { n = prev.N, mean = prev.N > 0 ? prev.Mean : (double?)null, sd = prev.N > 1 ? prev.Sd : (double?)null }
                };
            })
        };
    }

    /// <summary>«Прийняти як цілі»: mean/SD власних вимірювань нового лоту замінюють тимчасові цілі виробника (аудит, підпис).</summary>
    public async Task<object> AcceptTargetsAsync(string materialId, AcceptTargetsRequest req)
    {
        var m = await _db.QcMaterials.Include(x => x.Targets).FirstOrDefaultAsync(x => x.Id == materialId) ?? throw NotFoundException.For("Контрольний матеріал", materialId);
        var codes = req.TestCodes is { Count: > 0 } ? req.TestCodes : m.Targets.Select(t => t.TestCode).ToList();
        var results = await _db.QcResults.AsNoTracking().Where(r => r.QcMaterialId == m.Id && !r.IsRejection && codes.Contains(r.TestCode)).ToListAsync();
        var changes = new List<object>();
        foreach (var code in codes)
        {
            var t = m.Targets.FirstOrDefault(x => x.TestCode == code) ?? throw ValidationException.Field("testCodes", $"У матеріалі немає цілі {code}");
            var own = results.Where(r => r.TestCode == code).ToList();
            var runs = own.Select(r => r.RunAt.Date).Distinct().Count();
            var st = QcStatistics.Compute(own.Select(r => r.MeasuredValue));
            if (st.N < LotMinMeasurements || runs < LotMinRuns || st.Sd <= 0)
                throw new ConflictException($"{code}: для прийняття цілей потрібно ≥ {LotMinMeasurements} вимірювань нового лоту за ≥ {LotMinRuns} серій (є {st.N} за {runs})") { Code = "QC_LOT_NOT_READY" };
            changes.Add(new { testCode = code, before = new { t.TargetMean, t.TargetSd, t.IsProvisional }, after = new { targetMean = st.Mean, targetSd = st.Sd } });
            t.TargetMean = st.Mean; t.TargetSd = st.Sd; t.IsProvisional = false;
        }
        _audit.Log("QC_TARGETS_ACCEPT", "lab_qc_material", m.Id, null, changes, "Прийнято як цілі за вимірюваннями нового лоту");
        if (req.DeactivatePrevious && m.PreviousMaterialId != null)
        {
            var prev = await _db.QcMaterials.FirstOrDefaultAsync(x => x.Id == m.PreviousMaterialId);
            if (prev != null && prev.IsActive) { prev.IsActive = false; _audit.Log("UPDATE", "lab_qc_material", prev.Id, new { isActive = true }, new { isActive = false }, "Лот замінено новим"); }
        }
        var sig = await _signatures.SignAsync(QcSignatureDocuments.LotChange, m.Id, "APPROVED", changes);
        await _db.SaveChangesAsync();
        return new { materialId = m.Id, changes, signature = sig };
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

public sealed class SigmaRow
{
    public string AnalyzerId { get; set; } = "";
    public string? AnalyzerName { get; set; }
    public string TestCode { get; set; } = "";
    public string MaterialId { get; set; } = "";
    public string? MaterialName { get; set; }
    public string? Level { get; set; }
    public string? LotNumber { get; set; }
    public int N { get; set; }
    public double? Mean { get; set; }
    public double? Sd { get; set; }
    public double? CvPct { get; set; }
    public double? TeaPct { get; set; }
    public string? TeaSource { get; set; }
    public string? TeaSourceLabel { get; set; }
    public double? BiasPct { get; set; }
    public string BiasSource { get; set; } = "QC";
    public string? BiasLabel { get; set; }
    public double? Sigma { get; set; }
    public string? SigmaClass { get; set; }
    public string? ClassLabel { get; set; }
    /// <summary>Діаграма рішень методу: X = CV/TEa, Y = |bias|/TEa.</summary>
    public double? ChartX { get; set; }
    public double? ChartY { get; set; }
    public SigmaRuleSuggestion? Suggestion { get; set; }
    public List<string> ActiveRules { get; set; } = new();
    /// <summary>OK | INSUFFICIENT_DATA | NO_TEA | NO_BIAS.</summary>
    public string Status { get; set; } = "";
    public string? StatusText { get; set; }
}

public sealed class UncertaintyRow
{
    public string AnalyzerId { get; set; } = "";
    public string? AnalyzerName { get; set; }
    public string TestCode { get; set; } = "";
    public string MaterialId { get; set; } = "";
    public string? MaterialName { get; set; }
    public string? Level { get; set; }
    public string? Unit { get; set; }
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public int N { get; set; }
    public double? Mean { get; set; }
    public double? URwPct { get; set; }
    public double? UCalPct { get; set; }
    public string? UCalSource { get; set; }
    public bool IncludeBias { get; set; }
    public double? UBiasPct { get; set; }
    public string? UBiasSource { get; set; }
    public double? UcPct { get; set; }
    public double? K { get; set; }
    public double? UPct { get; set; }
    public double? UUnits { get; set; }
    public double? MauPct { get; set; }
    public string? MauSource { get; set; }
    /// <summary>MEETS | EXCEEDS | null.</summary>
    public string? Verdict { get; set; }
    public string? VerdictText { get; set; }
    public string Status { get; set; } = "";
    public string? StatusText { get; set; }
}
