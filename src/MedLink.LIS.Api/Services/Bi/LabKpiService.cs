// Дашборд «Показники лабораторії»: зведення наявних даних ЛІС за період і фільтрами (відділення, замовник, CITO).
// TAT за етапами й відділеннями, CITO у нормі, навантаження за годинами й аналізаторами, брак і повтори, автоверифікація,
// критичні значення й час повідомлення, структура замовлень, тенденції ВКЯ. Плитки — з дельтою до попереднього рівного періоду.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Bi;

public sealed class KpiQuery
{
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    /// <summary>Відділення-замовник (назва відділення направлення або підрозділу).</summary>
    public string? Department { get; set; }
    /// <summary>Замовник: заклад-направник або платник-клініка; «own» — власні відділення.</summary>
    public string? Customer { get; set; }
    public bool CitoOnly { get; set; }
}

public sealed class LabKpiService
{
    public const string OwnCustomer = "Власні відділення";
    public const string NoDepartment = "Не вказано";
    private static readonly string[] Weekdays = { "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Нд" };
    private readonly LisDbContext _db;
    private readonly AnalyticsService _analytics;
    public LabKpiService(LisDbContext db, AnalyticsService analytics) { _db = db; _analytics = analytics; }

    private sealed record OrderRow(string Id, DateTime OrderedAt, bool Cito, string Department, string Customer, string Source, DateTime? ReleasedAt, TatBreakdown Tat, int Tests);

    private sealed record Period(DateTime From, DateTime To);

    private static Period Normalize(KpiQuery q)
    {
        var to = q.To ?? DateTime.UtcNow;
        if (q.To.HasValue && to.TimeOfDay == TimeSpan.Zero) to = to.Date.AddDays(1).AddTicks(-1);
        var from = q.From ?? to.Date.AddDays(-29);
        if (to < from) throw ValidationException.Field("to", "Кінець періоду раніше початку");
        return new Period(from, to);
    }

    private async Task<(List<OrderRow> Orders, List<LabOrderTest> Tests, List<LabOrderSample> Samples)> CollectAsync(Period p, KpiQuery q)
    {
        var query = _db.Orders.AsNoTracking().Where(o => o.LabDepartment == null && o.OrderDatetime >= p.From && o.OrderDatetime <= p.To && o.Status != OrderStatuses.Cancelled);
        if (q.CitoOnly) query = query.Where(o => o.IsUrgentCito);
        if (!string.IsNullOrWhiteSpace(q.Department)) { var d = q.Department.Trim(); query = query.Where(o => o.RequestingDepartmentName == d || (o.RequestingDepartmentName == null && o.Department!.Name == d)); }
        var raw = await query.Select(o => new
        {
            o.Id, o.OrderDatetime, o.IsUrgentCito, o.RequestingDepartmentName, DivisionName = o.Department != null ? o.Department.Name : null, o.ReferrerOrganizationName, o.ReferralType, o.ReferralContext,
            PayerName = o.Payer != null ? o.Payer.Name : null, PayerKind = o.Payer != null ? o.Payer.Kind : null, o.ReleasedAt
        }).ToListAsync();
        var payerClinic = "CLINIC";
        string CustomerOf(string? referrer, string? payerName, string? payerKind) =>
            !string.IsNullOrWhiteSpace(referrer) ? referrer!.Trim() : payerKind == payerClinic && payerName != null ? payerName : OwnCustomer;
        if (!string.IsNullOrWhiteSpace(q.Customer))
        {
            var c = q.Customer.Trim();
            raw = raw.Where(o => string.Equals(CustomerOf(o.ReferrerOrganizationName, o.PayerName, o.PayerKind), c == "own" ? OwnCustomer : c, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        var ids = raw.Select(o => o.Id).ToHashSet();
        var tests = new List<LabOrderTest>();
        var samples = new List<LabOrderSample>();
        foreach (var chunk in ids.Chunk(2000))
        {
            tests.AddRange(await _db.OrderTests.AsNoTracking().Include(t => t.Result).Where(t => chunk.Contains(t.OrderId)).ToListAsync());
            samples.AddRange(await _db.Samples.AsNoTracking().Where(s => chunk.Contains(s.OrderId)).ToListAsync());
        }
        var testsByOrder = tests.ToLookup(t => t.OrderId);
        var samplesByOrder = samples.ToLookup(s => s.OrderId);
        var rows = raw.Select(o =>
        {
            var ts = testsByOrder[o.Id].ToList();
            var ss = samplesByOrder[o.Id].ToList();
            var results = ts.Where(t => t.Result != null).Select(t => t.Result!).ToList();
            var tat = TatCalculator.Compute(new TatTimestamps
            {
                OrderedAt = o.OrderDatetime,
                CollectedAt = ss.Where(s => s.CollectedAt != null).Select(s => s.CollectedAt).Min(),
                ReceivedAt = ss.Where(s => s.ReceivedAt != null).Select(s => s.ReceivedAt).Min(),
                ResultedAt = results.Count == 0 ? null : results.Max(r => r.EnteredAt),
                VerifiedAt = results.Any(r => r.VerifiedAt != null) ? results.Where(r => r.VerifiedAt != null).Max(r => r.VerifiedAt) : null,
                ReleasedAt = o.ReleasedAt
            });
            var source = ReferralSources.Of(new LabOrder { ReferralType = o.ReferralType, ReferralContext = o.ReferralContext });
            var department = !string.IsNullOrWhiteSpace(o.RequestingDepartmentName) ? o.RequestingDepartmentName! : o.DivisionName ?? NoDepartment;
            return new OrderRow(o.Id, o.OrderDatetime, o.IsUrgentCito, department, CustomerOf(o.ReferrerOrganizationName, o.PayerName, o.PayerKind), source, o.ReleasedAt, tat, ts.Count);
        }).ToList();
        return (rows, tests, samples);
    }

    private sealed record Tiles(double? CitoInNormPct, double? CitoMedianMin, double? AutoVerifiedPct, double? RejectedPct, double? CriticalNotifyMedianMin, int Tests, int Orders);

    private async Task<Tiles> TilesAsync(List<OrderRow> orders, List<LabOrderTest> tests, List<LabOrderSample> samples, Period p)
    {
        var cito = orders.Where(o => o.Cito).Select(o => o.Tat.TotalMinutes).ToList();
        var verified = tests.Where(t => t.Result != null && (t.Result.VerifiedAt != null || t.Result.IsAutoVerified)).ToList();
        var crit = await CriticalAsync(p, orders.Select(o => o.Id).ToHashSet());
        return new Tiles(KpiMath.InNormPct(cito, AnalyticsService.CitoSlaMinutes), KpiMath.Median(cito.Where(x => x.HasValue).Select(x => x!.Value)),
            KpiMath.Pct(verified.Count(t => t.Result!.IsAutoVerified), verified.Count), KpiMath.Pct(samples.Count(s => s.Status == SampleStatuses.Rejected), samples.Count),
            KpiMath.Median(crit.Where(c => c.NotifyMin.HasValue).Select(c => c.NotifyMin!.Value)), tests.Count(t => t.Result != null), orders.Count);
    }

    private sealed record CritRow(string OrderId, string TestCode, DateTime DetectedAt, double? NotifyMin);

    private async Task<List<CritRow>> CriticalAsync(Period p, HashSet<string> orderIds)
    {
        var alerts = await _db.CriticalAlerts.AsNoTracking().Where(a => a.DetectedAt >= p.From && a.DetectedAt <= p.To)
            .Select(a => new { a.OrderId, a.TestCode, a.DetectedAt, a.AcknowledgedAt, a.DoctorNotifiedAt }).ToListAsync();
        return alerts.Where(a => orderIds.Contains(a.OrderId)).Select(a =>
        {
            var done = a.AcknowledgedAt ?? a.DoctorNotifiedAt;
            return new CritRow(a.OrderId, a.TestCode, a.DetectedAt, done.HasValue ? Math.Max(0, (done.Value - a.DetectedAt).TotalMinutes) : null);
        }).ToList();
    }

    public async Task<object> KpiAsync(KpiQuery q)
    {
        var p = Normalize(q);
        var span = p.To - p.From;
        var prev = new Period(p.From - span - TimeSpan.FromTicks(1), p.From.AddTicks(-1));
        var zone = LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());
        var (orders, tests, samples) = await CollectAsync(p, q);
        var (pOrders, pTests, pSamples) = await CollectAsync(prev, q);
        var tiles = await TilesAsync(orders, tests, samples, p);
        var prevTiles = await TilesAsync(pOrders, pTests, pSamples, prev);
        var orderById = orders.ToDictionary(o => o.Id);
        var norms = await _analytics.TatNormsAsync();

        // TAT за етапами й відділеннями
        var stages = KpiMath.Stages(orders.Select(o => o.Tat)).Select(s => new
        {
            stage = s.Stage, label = AnalyticsService.TatStageLabels.GetValueOrDefault(s.Stage) ?? s.Stage, s.MedianMin, s.P90Min, n = s.N, normMin = norms.GetValueOrDefault(s.Stage)
        }).ToList();
        var byDepartment = orders.GroupBy(o => o.Department).Select(g =>
        {
            var st = KpiMath.Stages(g.Select(o => o.Tat));
            var totals = g.Where(o => o.Tat.TotalMinutes.HasValue).Select(o => o.Tat.TotalMinutes!.Value).ToList();
            return new
            {
                department = g.Key, orders = g.Count(), cito = g.Count(o => o.Cito), medianMin = KpiMath.Median(totals), p90Min = KpiMath.P90(totals),
                citoInNormPct = KpiMath.InNormPct(g.Where(o => o.Cito).Select(o => o.Tat.TotalMinutes), AnalyticsService.CitoSlaMinutes),
                stages = st.Select(s => new { stage = s.Stage, s.MedianMin }).ToList()
            };
        }).OrderByDescending(x => x.orders).ToList();
        var citoTrend = orders.Where(o => o.Cito).GroupBy(o => WeekStart(o.OrderedAt.ToLab(zone))).OrderBy(g => g.Key).Select(g => new
        {
            week = g.Key.ToString("yyyy-MM-dd"), n = g.Count(), inNormPct = KpiMath.InNormPct(g.Select(o => o.Tat.TotalMinutes), AnalyticsService.CitoSlaMinutes),
            medianMin = KpiMath.Median(g.Where(o => o.Tat.TotalMinutes.HasValue).Select(o => o.Tat.TotalMinutes!.Value))
        }).ToList();

        // навантаження
        var resulted = tests.Where(t => t.Result != null).ToList();
        var heat = new int[7, 24];
        foreach (var t in resulted)
        {
            var l = t.Result!.EnteredAt.ToLab(zone);
            heat[((int)l.DayOfWeek + 6) % 7, l.Hour]++;
        }
        var analyzerNames = await _db.Analyzers.AsNoTracking().Select(a => new { a.Id, a.Name }).ToDictionaryAsync(a => a.Id, a => a.Name);
        var days = Math.Max(1, (int)Math.Ceiling((p.To - p.From).TotalDays));
        var byAnalyzer = resulted.GroupBy(t => t.Result!.AnalyzerId != null && analyzerNames.TryGetValue(t.Result.AnalyzerId, out var n) ? n : "Ручне введення")
            .Select(g => new { analyzer = g.Key, tests = g.Count(), perDay = Math.Round(g.Count() / (double)days, 1) }).OrderByDescending(x => x.tests).ToList();

        // брак і повтори
        var sampleOrder = samples.ToDictionary(s => s.Id, s => s.OrderId);
        string DeptOf(string orderId) => orderById.TryGetValue(orderId, out var o) ? o.Department : NoDepartment;
        static string ReasonOf(LabOrderSample s) => !string.IsNullOrWhiteSpace(s.RejectReason) ? s.RejectReason!.Trim() : s.IsHemolyzed ? "Гемоліз" : s.IsClotted ? "Згусток" : s.IsInsufficientVolume ? "Недостатній об'єм" : "Інше";
        var rejected = samples.Where(s => s.Status == SampleStatuses.Rejected).ToList();
        var rejectByDept = samples.GroupBy(s => DeptOf(s.OrderId)).Select(g =>
        {
            var rej = g.Where(s => s.Status == SampleStatuses.Rejected).ToList();
            return new { department = g.Key, samples = g.Count(), rejected = rej.Count, pct = KpiMath.Pct(rej.Count, g.Count()), topReason = rej.GroupBy(ReasonOf).OrderByDescending(x => x.Count()).Select(x => x.Key).FirstOrDefault() };
        }).OrderByDescending(x => x.pct ?? 0).ToList();
        var reasons = rejected.GroupBy(ReasonOf).Select(g => new { reason = g.Key, count = g.Count() }).OrderByDescending(x => x.count).ToList();
        var withResult = tests.Where(t => t.Result != null).ToList();
        var reruns = withResult.Sum(t => t.RerunCount);
        var rerunByTest = withResult.GroupBy(t => t.TestCode).Select(g => new { testCode = g.Key, tests = g.Count(), reruns = g.Sum(t => t.RerunCount), pct = KpiMath.Pct(g.Sum(t => t.RerunCount), g.Count()) })
            .Where(x => x.reruns > 0).OrderByDescending(x => x.reruns).Take(10).ToList();

        // автоверифікація
        var verified = withResult.Where(t => t.Result!.VerifiedAt != null || t.Result.IsAutoVerified).ToList();
        var avTrend = verified.GroupBy(t => WeekStart(t.Result!.EnteredAt.ToLab(zone))).OrderBy(g => g.Key)
            .Select(g => new { week = g.Key.ToString("yyyy-MM-dd"), verified = g.Count(), auto = g.Count(t => t.Result!.IsAutoVerified), pct = KpiMath.Pct(g.Count(t => t.Result!.IsAutoVerified), g.Count()) }).ToList();
        var avByAnalyzer = verified.GroupBy(t => t.Result!.AnalyzerId != null && analyzerNames.TryGetValue(t.Result.AnalyzerId, out var n) ? n : "Ручне введення")
            .Select(g => new { analyzer = g.Key, verified = g.Count(), pct = KpiMath.Pct(g.Count(t => t.Result!.IsAutoVerified), g.Count()) }).OrderByDescending(x => x.verified).ToList();
        var blockReasons = verified.Where(t => !t.Result!.IsAutoVerified).GroupBy(t => string.IsNullOrWhiteSpace(t.Result!.AutoVerifyBlockReason) ? "Ручна верифікація за правилом показника" : BlockReason(t.Result.AutoVerifyBlockReason!))
            .Select(g => new { reason = g.Key, count = g.Count() }).OrderByDescending(x => x.count).Take(8).ToList();

        // критичні
        var crit = await CriticalAsync(p, orderById.Keys.ToHashSet());
        var notifyVals = crit.Where(c => c.NotifyMin.HasValue).Select(c => c.NotifyMin!.Value).ToList();
        var buckets = new (string Label, double Max)[] { ("до 5 хв", 5), ("5–15 хв", 15), ("15–30 хв", 30), ("30–60 хв", 60), ("понад 60 хв", double.MaxValue) };
        var histogram = buckets.Select((b, i) => new { bucket = b.Label, count = notifyVals.Count(v => v <= b.Max && (i == 0 || v > buckets[i - 1].Max)) }).ToList();
        var critByDept = crit.GroupBy(c => DeptOf(c.OrderId)).Select(g => new
        {
            department = g.Key, count = g.Count(), medianMin = KpiMath.Median(g.Where(c => c.NotifyMin.HasValue).Select(c => c.NotifyMin!.Value)),
            within30Pct = KpiMath.Pct(g.Count(c => c.NotifyMin <= 30), g.Count())
        }).OrderByDescending(x => x.count).ToList();

        // структура замовлень
        var ordersByDept = orders.GroupBy(o => o.Department).Select(g => new { department = g.Key, orders = g.Count(), tests = g.Sum(o => o.Tests), cito = g.Count(o => o.Cito) }).OrderByDescending(x => x.orders).ToList();
        var ordersByCustomer = orders.GroupBy(o => o.Customer).Select(g => new { customer = g.Key, orders = g.Count(), tests = g.Sum(o => o.Tests), cito = g.Count(o => o.Cito) }).OrderByDescending(x => x.orders).ToList();
        var ordersBySource = orders.GroupBy(o => o.Source).Select(g => new { source = g.Key, label = ReferralSources.Label(g.Key), orders = g.Count() }).OrderByDescending(x => x.orders).ToList();

        // ВКЯ
        var qc = await _db.QcResults.AsNoTracking().Where(r => r.RunAt >= p.From && r.RunAt <= p.To).Select(r => new { r.AnalyzerId, r.RunAt, r.IsRejection, r.IsWarning, r.LockoutEnforced }).ToListAsync();
        var lockouts = await _db.Lockouts.AsNoTracking().Where(l => l.StartedAt >= p.From && l.StartedAt <= p.To).Select(l => new { l.AnalyzerId, l.StartedAt, l.ResolvedAt }).ToListAsync();
        var qcTrend = qc.GroupBy(r => WeekStart(r.RunAt.ToLab(zone))).OrderBy(g => g.Key)
            .Select(g => new { week = g.Key.ToString("yyyy-MM-dd"), runs = g.Count(), rejections = g.Count(r => r.IsRejection), warnings = g.Count(r => r.IsWarning), rejectionPct = KpiMath.Pct(g.Count(r => r.IsRejection), g.Count()) }).ToList();
        var qcByAnalyzer = qc.GroupBy(r => r.AnalyzerId).Select(g => new
        {
            analyzer = analyzerNames.GetValueOrDefault(g.Key) ?? "—", runs = g.Count(), rejections = g.Count(r => r.IsRejection), warnings = g.Count(r => r.IsWarning),
            rejectionPct = KpiMath.Pct(g.Count(r => r.IsRejection), g.Count()), lockouts = lockouts.Count(l => l.AnalyzerId == g.Key),
            lockoutMedianMin = KpiMath.Median(lockouts.Where(l => l.AnalyzerId == g.Key && l.ResolvedAt != null).Select(l => (l.ResolvedAt!.Value - l.StartedAt).TotalMinutes))
        }).OrderByDescending(x => x.runs).ToList();

        // параметри фільтрів — з усіх замовлень періоду без фільтрів відділення/замовника
        var (allOrders, _, _) = string.IsNullOrWhiteSpace(q.Department) && string.IsNullOrWhiteSpace(q.Customer) ? (orders, tests, samples) : await CollectAsync(p, new KpiQuery { CitoOnly = q.CitoOnly });
        return new
        {
            from = p.From, to = p.To, previous = new { from = prev.From, to = prev.To },
            citoNormMin = AnalyticsService.CitoSlaMinutes,
            tiles = new
            {
                citoInNormPct = tiles.CitoInNormPct, citoInNormPctPrev = prevTiles.CitoInNormPct,
                citoMedianMin = tiles.CitoMedianMin, citoMedianMinPrev = prevTiles.CitoMedianMin,
                autoVerifiedPct = tiles.AutoVerifiedPct, autoVerifiedPctPrev = prevTiles.AutoVerifiedPct,
                rejectedPct = tiles.RejectedPct, rejectedPctPrev = prevTiles.RejectedPct,
                criticalNotifyMedianMin = tiles.CriticalNotifyMedianMin, criticalNotifyMedianMinPrev = prevTiles.CriticalNotifyMedianMin,
                tests = tiles.Tests, testsPrev = prevTiles.Tests, orders = tiles.Orders, ordersPrev = prevTiles.Orders
            },
            tat = new { stages, byDepartment, citoTrend },
            load = new { weekdays = Weekdays, heatmap = Enumerable.Range(0, 7).Select(d => Enumerable.Range(0, 24).Select(h => heat[d, h]).ToArray()).ToArray(), byAnalyzer },
            rejections = new { samples = samples.Count, rejected = rejected.Count, pct = KpiMath.Pct(rejected.Count, samples.Count), byDepartment = rejectByDept, reasons, reruns = new { tests = withResult.Count, reruns, pct = KpiMath.Pct(reruns, withResult.Count), byTest = rerunByTest } },
            autoVerification = new { verified = verified.Count, auto = verified.Count(t => t.Result!.IsAutoVerified), pct = tiles.AutoVerifiedPct, trend = avTrend, byAnalyzer = avByAnalyzer, blockReasons },
            critical = new { count = crit.Count, notified = notifyVals.Count, medianMin = KpiMath.Median(notifyVals), p90Min = KpiMath.P90(notifyVals), within30Pct = KpiMath.Pct(notifyVals.Count(v => v <= 30), crit.Count), histogram, byDepartment = critByDept },
            orders = new { byDepartment = ordersByDept, byCustomer = ordersByCustomer, bySource = ordersBySource },
            qc = new { runs = qc.Count, rejections = qc.Count(r => r.IsRejection), warnings = qc.Count(r => r.IsWarning), rejectionPct = KpiMath.Pct(qc.Count(r => r.IsRejection), qc.Count), lockouts = lockouts.Count, trend = qcTrend, byAnalyzer = qcByAnalyzer },
            filters = new
            {
                departments = allOrders.Select(o => o.Department).Distinct().OrderBy(x => x).ToList(),
                customers = allOrders.Select(o => o.Customer).Distinct().OrderBy(x => x == OwnCustomer ? "" : x).ToList()
            }
        };
    }

    private static DateTime WeekStart(DateTime local) => local.Date.AddDays(-(((int)local.DayOfWeek + 6) % 7));

    private static string BlockReason(string reason)
    {
        var r = reason.Trim();
        var cut = r.IndexOfAny(new[] { ':', '(', ';' });
        r = cut > 0 ? r[..cut].Trim() : r;
        return r.Length > 80 ? r[..80] : r;
    }
}
