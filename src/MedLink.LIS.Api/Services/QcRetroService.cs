// R-карти (R/MR з межами D3/D4), ретроспективний аналіз ВЛКЯ з look-back по пацієнтських результатах і реєстр ризиків методики (FR-TND-031).
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class QcRiskRequest
{
    public string TestCode { get; set; } = "";
    public string? AnalyzerId { get; set; }
    public string Risk { get; set; } = "";
    public int Probability { get; set; } = 1;
    public int Severity { get; set; } = 1;
    public string? Consequences { get; set; }
    public string? Measures { get; set; }
    public string? OwnerId { get; set; }
    public string? Status { get; set; }
    public DateTime? ReviewDate { get; set; }
}

public sealed class QcRetroService
{
    public static readonly string[] RiskStatuses = { "OPEN", "MITIGATED", "ACCEPTED", "CLOSED" };
    private static readonly string[] TrendRules = { "3_1s", "4_1s", "7_T", "8_x", "10_x", "12_x", "2of3_2s" };

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;

    public QcRetroService(LisDbContext db, IAuditService audit) { _db = db; _audit = audit; }

    // ------------------------------------------------------------------ R-карта
    public async Task<object> RangeChartAsync(string? materialId, string? analyzerId, string testCode, int days, int subgroupSize)
    {
        if (string.IsNullOrWhiteSpace(testCode)) throw ValidationException.Field("testCode", "Вкажіть testCode");
        if (subgroupSize is < 1 or > 10) throw ValidationException.Field("subgroupSize", "Розмір підгрупи — від 1 (MR) до 10");
        var m = await _db.QcMaterials.AsNoTracking().Include(x => x.Targets)
            .Where(x => (materialId == null || x.Id == materialId) && (analyzerId == null || x.AnalyzerId == analyzerId) && x.Targets.Any(t => t.TestCode == testCode))
            .OrderByDescending(x => x.IsActive).ThenByDescending(x => x.CreatedOn).FirstOrDefaultAsync() ?? throw new NotFoundException($"Контрольний матеріал із цільовим значенням {testCode} не знайдено");
        var since = DateTime.UtcNow.AddDays(-days);
        var rows = await _db.QcResults.AsNoTracking().Where(r => r.QcMaterialId == m.Id && r.TestCode == testCode && r.RunAt >= since).OrderBy(r => r.RunAt).ToListAsync();
        var c = RangeChart.Compute(rows.Select(r => r.MeasuredValue).ToList(), subgroupSize);
        var kind = subgroupSize == 1 ? "MR" : "R";
        return new
        {
            materialId = m.Id, materialName = m.Name, m.Level, m.LotNumber, testCode, kind, subgroupSize = c.SubgroupSize, d3 = c.D3, d4 = c.D4, rBar = c.RBar, ucl = c.Ucl, lcl = c.Lcl,
            outOfControl = c.Points.Count(p => p.OutOfControl),
            points = c.Points.Select(p => new
            {
                index = p.Index, range = p.Range, outOfControl = p.OutOfControl,
                at = rows[subgroupSize == 1 ? p.Index + 1 : Math.Min(rows.Count - 1, p.Index * subgroupSize + subgroupSize - 1)].RunAt
            })
        };
    }

    // ------------------------------------------------------------------ ретроспектива
    public async Task<object> RetrospectiveAsync(string? analyzerId, string? testCode, DateTime? from, DateTime? to)
    {
        var t = to ?? DateTime.UtcNow;
        if (to.HasValue && to.Value.TimeOfDay == TimeSpan.Zero) t = to.Value.Date.AddDays(1).AddTicks(-1);
        var f = from ?? t.AddDays(-90);
        var results = await _db.QcResults.AsNoTracking().Include(r => r.Material).ThenInclude(m => m!.Analyzer)
            .Where(r => r.RunAt >= f && r.RunAt <= t && (analyzerId == null || r.AnalyzerId == analyzerId) && (testCode == null || r.TestCode == testCode)).OrderBy(r => r.RunAt).ToListAsync();
        var lockouts = await _db.Lockouts.AsNoTracking().Where(l => analyzerId == null || l.AnalyzerId == analyzerId).ToListAsync();

        var ruleFreq = results.SelectMany(r => r.ViolatedRules).GroupBy(x => x).OrderByDescending(g => g.Count())
            .Select(g => new { rule = g.Key, description = WestgardEvaluator.Describe(g.Key), count = g.Count(), isRejection = WestgardRules.IsRejection(g.Key) }).ToList();
        var withDeviation = results.Where(r => r.ViolatedRules.Count > 0).ToList();
        var runsWithDeviation = withDeviation.Select(r => (r.AnalyzerId, r.TestCode, day: r.RunAt.Date)).Distinct().Count();
        var totalRuns = results.Select(r => (r.AnalyzerId, r.TestCode, day: r.RunAt.Date)).Distinct().Count();
        var trends = withDeviation.Where(r => r.ViolatedRules.Any(TrendRules.Contains))
            .Select(r => new { r.Id, at = r.RunAt, analyzerName = r.Material?.Analyzer?.Name, r.TestCode, rules = r.ViolatedRules.Where(TrendRules.Contains).ToList() }).ToList();

        // look-back: пацієнтські результати того ж приладу й показника від останньої прийнятної точки ВКЯ до розблокування (або зараз)
        var lookBack = new List<LookBackRow>();
        foreach (var rej in results.Where(r => r.IsRejection))
        {
            var lastGood = await _db.QcResults.AsNoTracking()
                .Where(r => r.AnalyzerId == rej.AnalyzerId && r.TestCode == rej.TestCode && r.RunAt < rej.RunAt && !r.IsRejection && !r.IsWarning)
                .OrderByDescending(r => r.RunAt).Select(r => (DateTime?)r.RunAt).FirstOrDefaultAsync();
            var lockout = lockouts.FirstOrDefault(l => l.Id == rej.LockoutId);
            var start = lastGood ?? rej.RunAt.AddHours(-24);
            var end = lockout?.ResolvedAt ?? DateTime.UtcNow;
            var affected = await (from res in _db.Results.AsNoTracking()
                                  join ot in _db.OrderTests.AsNoTracking() on res.OrderTestId equals ot.Id
                                  where res.AnalyzerId == rej.AnalyzerId && ot.TestCode == rej.TestCode && res.CreatedOn >= start && res.CreatedOn <= end
                                  select new { res.Id, ot.OrderId }).ToListAsync();
            lookBack.Add(new LookBackRow
            {
                QcResultId = rej.Id, AnalyzerId = rej.AnalyzerId, AnalyzerName = rej.Material?.Analyzer?.Name, TestCode = rej.TestCode, ViolationAt = rej.RunAt, WindowFrom = start, WindowTo = end,
                Rules = rej.ViolatedRules.Where(WestgardRules.IsRejection).ToList(), PatientResults = affected.Count, OrderIds = affected.Select(a => a.OrderId).Distinct().Take(50).ToList(), Resolved = lockout?.ResolvedAt != null
            });
        }
        return new
        {
            from = f, to = t, analyzerId, testCode, totalQcPoints = results.Count, totalRuns, runsWithDeviation,
            deviationRunsPct = totalRuns == 0 ? 0 : Math.Round(100.0 * runsWithDeviation / totalRuns, 1),
            warnings = results.Count(r => r.IsWarning), rejections = results.Count(r => r.IsRejection), lockouts = lockouts.Count(l => l.StartedAt >= f && l.StartedAt <= t),
            ruleFrequency = ruleFreq, trends, lookBack, patientResultsInViolatedRuns = lookBack.Sum(x => x.PatientResults)
        };
    }

    public sealed class LookBackRow
    {
        public string QcResultId { get; set; } = "";
        public string AnalyzerId { get; set; } = "";
        public string? AnalyzerName { get; set; }
        public string TestCode { get; set; } = "";
        public DateTime ViolationAt { get; set; }
        public DateTime WindowFrom { get; set; }
        public DateTime WindowTo { get; set; }
        public List<string> Rules { get; set; } = new();
        public int PatientResults { get; set; }
        public List<string> OrderIds { get; set; } = new();
        public bool Resolved { get; set; }
    }

    // ------------------------------------------------------------------ реєстр ризиків
    public async Task<List<object>> RisksAsync(string? testCode, string? analyzerId, string? status) =>
        (await _db.QcRisks.AsNoTracking().Where(r => (testCode == null || r.TestCode == testCode) && (analyzerId == null || r.AnalyzerId == analyzerId) && (status == null || r.Status == status)).ToListAsync())
        .OrderByDescending(r => r.Score).ThenBy(r => r.TestCode).Select(Dto).ToList();

    private static object Dto(LabQcRisk r) => new
    {
        r.Id, r.TestCode, r.AnalyzerId, r.Risk, r.Probability, r.Severity, score = r.Score, level = r.Score >= 15 ? "HIGH" : r.Score >= 8 ? "MEDIUM" : "LOW",
        r.Consequences, r.Measures, r.OwnerId, r.Status, r.ReviewDate
    };

    public async Task<object> SaveRiskAsync(string? id, QcRiskRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.TestCode) || !await _db.Tests.AnyAsync(t => t.Code == req.TestCode)) throw ValidationException.Field("testCode", "Показник не знайдено в довіднику");
        if (string.IsNullOrWhiteSpace(req.Risk)) throw ValidationException.Field("risk", "Опишіть ризик");
        if (req.Probability is < 1 or > 5) throw ValidationException.Field("probability", "Ймовірність — від 1 до 5");
        if (req.Severity is < 1 or > 5) throw ValidationException.Field("severity", "Наслідки — від 1 до 5");
        if (req.Status != null && !RiskStatuses.Contains(req.Status)) throw ValidationException.Field("status", "Статус: " + string.Join(", ", RiskStatuses));
        var r = id == null ? new LabQcRisk() : await _db.QcRisks.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Ризик методики", id);
        r.TestCode = req.TestCode; r.AnalyzerId = string.IsNullOrWhiteSpace(req.AnalyzerId) ? null : req.AnalyzerId; r.Risk = req.Risk.Trim(); r.Probability = req.Probability; r.Severity = req.Severity;
        r.Consequences = req.Consequences; r.Measures = req.Measures; r.OwnerId = req.OwnerId; r.Status = req.Status ?? r.Status; r.ReviewDate = req.ReviewDate;
        if (id == null) _db.QcRisks.Add(r);
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_qc_risk", r.Id, null, new { r.TestCode, r.Risk, r.Probability, r.Severity, r.Status });
        await _db.SaveChangesAsync();
        return Dto(r);
    }

    public async Task DeleteRiskAsync(string id)
    {
        var r = await _db.QcRisks.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Ризик методики", id);
        _db.QcRisks.Remove(r);
        _audit.Log("DELETE", "lab_qc_risk", id, new { r.TestCode, r.Risk }, null);
        await _db.SaveChangesAsync();
    }
}
