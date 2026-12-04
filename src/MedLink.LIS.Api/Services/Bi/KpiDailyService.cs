// Денні агрегати показників лабораторії (lab_kpi_daily, розширення T-461) і порівняння за роками:
// будує агрегати з оперативних даних доби (SQL-групування за списками Id замовлень доби, без сутностей у пам'яті),
// віддає динаміку: з попереднім періодом / з минулим роком / за 3 роки. Читання — лише суми по добових рядках.
using System.Collections.Concurrent;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Bi;

/// <summary>Назви показників (Metric) і службові значення таблиці lab_kpi_daily.</summary>
public static class KpiMetrics
{
    public const string Orders = "ORD", Tat = "TAT", TatInNorm = "TATN", Hist = "HIST", Stage = "STAGE", Funnel = "FUNNEL", Samples = "SAMPLES",
        Reject = "REJECT", Results = "RESULTS", Rerun = "RERUN", Ast = "AST", Econ = "ECON";
    public const int HistWidthMin = 15, HistBuckets = 33; // 0–15 … 465–480 хв і «понад 480»
    public const int CitoNormMin = AnalyticsService.CitoSlaMinutes;
    public static readonly string[] FunnelSteps = { "ORDERED", "COLLECTED", "RECEIVED", "RESULTED", "RELEASED" };
    public static readonly string[] Transitions = { "order→collected", "collected→received", "received→resulted", "resulted→released" };
    public static string Bucket(int i) => i.ToString("D2");
    public static int BucketOf(double minutes) => Math.Min(HistBuckets - 1, (int)(minutes / HistWidthMin));
}

public sealed class KpiTrendsQuery
{
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    /// <summary>prev — з попереднім рівним періодом; year — з минулим роком; years3 — три роки.</summary>
    public string? Mode { get; set; }
}

public sealed class KpiDailyService
{
    public const string ModePrev = "prev", ModeYear = "year", ModeYears3 = "years3";
    public const string NoGroup = "Інші";
    /// <summary>Глибина первинного заповнення порожньої таблиці (діб, включно з поточною).</summary>
    public const int BackfillDays = 90;
    private readonly LisDbContext _db;
    public KpiDailyService(LisDbContext db) => _db = db;

    // ------------------------------------------------------------------ побудова з оперативних даних

    /// <summary>Перебудовує агрегати діб [from; to] (локальні дати лабораторії) із замовлень; доби без замовлень не чіпає (там можуть бути агрегати демо-історії).</summary>
    public async Task<int> RebuildAsync(DateTime from, DateTime to)
    {
        // агрегати спільні для всієї організації: рахуємо по всіх відділеннях, незалежно від обмеження користувача, що запустив перебудову
        using var allDepartments = _db.Division.RunAs(null);
        var zone = LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());
        var sections = await _db.Sections.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name);
        var written = 0;
        for (var day = from.Date; day <= to.Date; day = day.AddDays(1))
        {
            // у контексті з наявною транзакцією (сідер, перебудова в межах тенанта) власну не відкриваємо
            var own = _db.Database.CurrentTransaction == null;
            using var gate = own ? await DayGateAsync(day) : null;
            var tx = own ? await _db.Database.BeginTransactionAsync() : null;
            try
            {
                // одночасні перебудови тієї самої доби (фоновий процес, підготовка стенду, ручна перебудова) — по черзі:
                // наступна чекає фіксації попередньої, видаляє вже її рядки і пише свої — без подвоєння (FR-PERF-028)
                await LockDayAsync(day);
                var rows = await BuildDayAsync(day, zone, sections);
                if (rows != null)
                {
                    await _db.KpiDaily.Where(k => k.Day == day).ExecuteDeleteAsync();
                    _db.KpiDaily.AddRange(rows);
                    await _db.SaveChangesAsync();
                    written += rows.Count;
                }
                if (tx != null) await tx.CommitAsync();
            }
            finally
            {
                if (tx != null) await tx.DisposeAsync();
                _db.ChangeTracker.Clear();
            }
        }
        return written;
    }

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> DayGates = new();

    private string DayKey(DateTime day) => $"lab_kpi_daily|{_db.CurrentTenantId}|{day:yyyy-MM-dd}";

    /// <summary>PostgreSQL: транзакційне advisory-блокування доби організації; знімається з фіксацією або відкотом транзакції.</summary>
    private async Task LockDayAsync(DateTime day)
    {
        if (_db.Database.IsNpgsql())
            await _db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtextextended({0}, 0))", DayKey(day));
    }

    /// <summary>SQLite (розробка й тести): advisory-блокувань немає — черга в межах процесу для перебудов із власною транзакцією.</summary>
    private async Task<IDisposable?> DayGateAsync(DateTime day)
    {
        if (_db.Database.IsNpgsql()) return null;
        var gate = DayGates.GetOrAdd(DayKey(day), _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        return new GateRelease(gate);
    }

    private sealed class GateRelease(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }

    private static DateTime LocalToUtc(DateTime local, TimeZoneInfo zone)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    private async Task<List<LabKpiDaily>?> BuildDayAsync(DateTime day, TimeZoneInfo zone, Dictionary<string, string> sections)
    {
        var start = LocalToUtc(day, zone);
        var end = LocalToUtc(day.AddDays(1), zone);
        var raw = await _db.Orders.AsNoTracking()
            .Where(o => o.LabDepartment == null && o.OrderDatetime >= start && o.OrderDatetime < end && o.Status != OrderStatuses.Cancelled)
            .Select(o => new { o.Id, o.OrderDatetime, o.IsUrgentCito, Req = o.RequestingDepartmentName, Division = o.Department != null ? o.Department.Name : null, o.SlaDueAt, o.ReleasedAt })
            .ToListAsync();
        if (raw.Count == 0) return null;
        var ids = raw.Select(o => o.Id).ToList();

        var testAgg = (await (from t in _db.OrderTests.AsNoTracking()
                              where ids.Contains(t.OrderId)
                              join r in _db.Results.AsNoTracking() on t.Id equals r.OrderTestId into rj
                              from r in rj.DefaultIfEmpty()
                              select new { t.OrderId, EnteredAt = r != null ? (DateTime?)r.EnteredAt : null, VerifiedAt = r != null ? r.VerifiedAt : null })
                .GroupBy(t => t.OrderId)
                .Select(g => new { OrderId = g.Key, Tests = g.Count(), ResultedAt = g.Max(x => x.EnteredAt), VerifiedAt = g.Max(x => x.VerifiedAt) })
                .ToListAsync()).ToDictionary(x => x.OrderId);
        var sampleAgg = (await _db.Samples.AsNoTracking().Where(s => ids.Contains(s.OrderId))
                .GroupBy(s => s.OrderId)
                .Select(g => new { OrderId = g.Key, CollectedAt = g.Min(s => s.CollectedAt), ReceivedAt = g.Min(s => s.ReceivedAt) })
                .ToListAsync()).ToDictionary(x => x.OrderId);

        var acc = new Acc(day);
        foreach (var o in raw)
        {
            testAgg.TryGetValue(o.Id, out var ta);
            sampleAgg.TryGetValue(o.Id, out var sa);
            var tat = TatCalculator.Compute(new TatTimestamps { OrderedAt = o.OrderDatetime, CollectedAt = sa?.CollectedAt, ReceivedAt = sa?.ReceivedAt, ResultedAt = ta?.ResultedAt, VerifiedAt = ta?.VerifiedAt, ReleasedAt = o.ReleasedAt });
            var dept = !string.IsNullOrWhiteSpace(o.Req) ? o.Req! : o.Division ?? LabKpiService.NoDepartment;
            var cito = o.IsUrgentCito ? "1" : "0";
            acc.Add(KpiMetrics.Orders, dept, cito, 1, ta?.Tests ?? 0);
            acc.Add(KpiMetrics.Funnel, "ORDERED", "", 1, 0);
            if (sa?.CollectedAt != null) acc.Add(KpiMetrics.Funnel, "COLLECTED", "", 1, 0);
            if (sa?.ReceivedAt != null) acc.Add(KpiMetrics.Funnel, "RECEIVED", "", 1, 0);
            if (ta?.ResultedAt != null) acc.Add(KpiMetrics.Funnel, "RESULTED", "", 1, 0);
            if (o.ReleasedAt != null) acc.Add(KpiMetrics.Funnel, "RELEASED", "", 1, 0);
            var steps = new double?[] { tat.Stages[0].Minutes, tat.Stages[1].Minutes, tat.Stages[2].Minutes, ta?.ResultedAt != null && o.ReleasedAt != null ? Math.Max(0, Math.Round((o.ReleasedAt.Value - ta.ResultedAt.Value).TotalMinutes, 1)) : null };
            for (var i = 0; i < steps.Length; i++)
                if (steps[i].HasValue) acc.Add(KpiMetrics.Stage, KpiMetrics.Transitions[i], "", 1, steps[i]!.Value);
            if (tat.TotalMinutes.HasValue)
            {
                acc.Add(KpiMetrics.Tat, "", cito, 1, tat.TotalMinutes.Value);
                acc.Add(KpiMetrics.Hist, KpiMetrics.Bucket(KpiMetrics.BucketOf(tat.TotalMinutes.Value)), cito, 1, 0);
                var limit = o.SlaDueAt.HasValue ? (o.SlaDueAt.Value - o.OrderDatetime).TotalMinutes : o.IsUrgentCito ? KpiMetrics.CitoNormMin : double.MaxValue;
                if (tat.TotalMinutes.Value <= limit) acc.Add(KpiMetrics.TatInNorm, "", cito, 1, 0);
            }
        }

        // пробірки: усього і брак за причиною
        acc.Add(KpiMetrics.Samples, "", "", await _db.Samples.AsNoTracking().CountAsync(s => ids.Contains(s.OrderId)), 0);
        var rejects = await _db.Samples.AsNoTracking().Where(s => ids.Contains(s.OrderId) && s.Status == SampleStatuses.Rejected)
            .Select(s => new { s.RejectReason, s.IsHemolyzed, s.IsClotted, s.IsInsufficientVolume }).ToListAsync();
        foreach (var g in rejects.GroupBy(s => !string.IsNullOrWhiteSpace(s.RejectReason) ? s.RejectReason!.Trim() : s.IsHemolyzed ? "Гемоліз" : s.IsClotted ? "Згусток" : s.IsInsufficientVolume ? "Недостатній об'єм" : "Інше"))
            acc.Add(KpiMetrics.Reject, g.Key.Length > 120 ? g.Key[..120] : g.Key, "", g.Count(), 0);

        // результати й повтори
        acc.Add(KpiMetrics.Results, "", "", await _db.OrderTests.AsNoTracking().CountAsync(t => ids.Contains(t.OrderId) && t.Result != null), 0);
        foreach (var r in await _db.OrderTests.AsNoTracking().Where(t => ids.Contains(t.OrderId) && t.RerunCount > 0).GroupBy(t => t.TestCode).Select(g => new { Code = g.Key, N = g.Sum(t => t.RerunCount) }).ToListAsync())
            acc.Add(KpiMetrics.Rerun, r.Code, "", r.N, 0);

        // економіка: тести за групою (секція лабораторії) і виручка за прайсом показника
        var econ = await (from t in _db.OrderTests.AsNoTracking()
                          where ids.Contains(t.OrderId) && t.Status != OrderTestStatuses.Rejected
                          join d in _db.Tests.AsNoTracking() on t.TestId equals d.Id
                          group d by d.LabSectionId into g
                          select new { Section = g.Key, N = g.Count(), Revenue = g.Sum(d => (double)d.Price) }).ToListAsync();
        foreach (var e in econ)
            acc.Add(KpiMetrics.Econ, e.Section != null && sections.TryGetValue(e.Section, out var name) ? name : NoGroup, "", e.N, e.Revenue);

        // чутливість ізолятів (за посівами замовлень доби)
        var ast = await _db.Susceptibilities.AsNoTracking()
            .Where(s => ids.Contains(s.Isolate!.Culture!.OrderId) && s.RecordState != RecordStates.Deleted && !s.RuleCancelled && s.Isolate.IsClinicallySignificant)
            .GroupBy(s => new { Org = s.Isolate!.Organism!.Code, Ab = s.Antibiotic!.Code })
            .Select(g => new { g.Key.Org, g.Key.Ab, Tested = g.Count(s => s.Interpretation == "S" || s.Interpretation == "I" || s.Interpretation == "R"), S = g.Count(s => s.Interpretation == "S") })
            .ToListAsync();
        foreach (var a in ast.Where(a => a.Tested > 0)) acc.Add(KpiMetrics.Ast, a.Org, a.Ab, a.Tested, a.S);
        return acc.ToRows();
    }

    private sealed class Acc
    {
        private readonly DateTime _day;
        private readonly Dictionary<(string, string, string), (int Cnt, double Sum)> _m = new();
        public Acc(DateTime day) => _day = day;
        public void Add(string metric, string dim, string dim2, int cnt, double sum)
        {
            var k = (metric, dim, dim2);
            _m.TryGetValue(k, out var v);
            _m[k] = (v.Cnt + cnt, v.Sum + sum);
        }
        public List<LabKpiDaily> ToRows() => _m.Where(kv => kv.Value.Cnt != 0 || kv.Value.Sum != 0)
            .Select(kv => new LabKpiDaily { Day = _day, Metric = kv.Key.Item1, Dim = kv.Key.Item2, Dim2 = kv.Key.Item3, Cnt = kv.Value.Cnt, SumValue = Math.Round(kv.Value.Sum, 2) }).ToList();
    }

    /// <summary>
    /// Вікно фонової актуалізації (KpiDailyRefreshWorker, FR-PERF-028): порожня таблиця — останні 90 діб, якщо за них є замовлення;
    /// інакше попередня й поточна доба лабораторії. null — актуалізувати нічого.
    /// </summary>
    public async Task<(DateTime From, DateTime To)?> RefreshWindowAsync(DateTime? nowUtc = null)
    {
        var zone = LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());
        var today = (nowUtc ?? DateTime.UtcNow).ToLab(zone).Date;
        if (await _db.KpiDaily.AsNoTracking().AnyAsync()) return (today.AddDays(-1), today);
        var from = today.AddDays(-(BackfillDays - 1));
        var start = LocalToUtc(from, zone);
        using var allDepartments = _db.Division.RunAs(null);
        return await _db.Orders.AsNoTracking().AnyAsync(o => o.OrderDatetime >= start) ? (from, today) : null;
    }

    // ------------------------------------------------------------------ динаміка

    private sealed record Day(DateTime Date, string Metric, string Dim2, int Cnt, double Sum);

    private sealed record Win(string Label, DateTime From, DateTime To);

    private static Win Shift(Win w, int years, string label) => new(label, w.From.AddYears(-years), w.To.AddYears(-years));

    /// <summary>Лише читання lab_kpi_daily: перебудову робить фоновий KpiDailyRefreshWorker, запит її не чекає (FR-PERF-028).</summary>
    public async Task<object> TrendsAsync(KpiTrendsQuery q)
    {
        var mode = q.Mode is ModeYear or ModeYears3 ? q.Mode : ModePrev;
        var to = (q.To ?? DateTime.UtcNow).Date;
        var from = (q.From ?? to.AddDays(-89)).Date;
        if (to < from) throw ValidationException.Field("to", "Кінець періоду раніше початку");
        var cur = new Win("Поточний період", from, to);
        var span = (to - from).Days + 1;
        var baselines = mode switch
        {
            ModeYear => new List<Win> { Shift(cur, 1, "Минулий рік") },
            ModeYears3 => new List<Win> { Shift(cur, 1, "Минулий рік"), Shift(cur, 2, "Позаминулий рік") },
            _ => new List<Win> { new("Попередній період", from.AddDays(-span), from.AddDays(-1)) }
        };
        var yearsShown = mode == ModeYears3 ? 3 : mode == ModeYear ? 2 : 1;

        // добові суми основних показників за 3 роки від кінця періоду — один запит; місячні й тижневі ряди рахуються з нього
        var horizon = new DateTime(to.Year, to.Month, 1).AddMonths(-11).AddYears(-2);
        var minDay = new[] { horizon, cur.From, baselines.Min(b => b.From) }.Min();
        var metrics = new[] { KpiMetrics.Orders, KpiMetrics.Tat, KpiMetrics.TatInNorm, KpiMetrics.Samples, KpiMetrics.Reject, KpiMetrics.Results, KpiMetrics.Rerun };
        var days = (await _db.KpiDaily.AsNoTracking().Where(k => k.Day >= minDay && k.Day <= to && metrics.Contains(k.Metric))
                .GroupBy(k => new { k.Day, k.Metric, k.Dim2 })
                .Select(g => new { g.Key.Day, g.Key.Metric, g.Key.Dim2, Cnt = g.Sum(k => k.Cnt), Sum = g.Sum(k => k.SumValue) }).ToListAsync())
            .Select(x => new Day(x.Day, x.Metric, x.Dim2, x.Cnt, x.Sum)).ToList();

        var tiles = new List<object> { TilesOf(cur, days) };
        tiles.AddRange(baselines.Select(b => TilesOf(b, days)));
        var coverage = new { from = days.Count == 0 ? (DateTime?)null : days.Min(d => d.Date), to = days.Count == 0 ? (DateTime?)null : days.Max(d => d.Date) };

        // місячні лінії «цей рік / минулий / позаминулий»: 12 календарних місяців, що закінчуються місяцем кінця періоду
        var anchor = new DateTime(to.Year, to.Month, 1);
        var slots = Enumerable.Range(0, 12).Select(j => anchor.AddMonths(-11 + j)).ToList();
        var yearLabels = new[] { "Цей рік", "Минулий рік", "Позаминулий рік" };
        var monthly = Enumerable.Range(0, yearsShown).Select(i => new
        {
            label = yearLabels[i],
            points = slots.Select(m0 =>
            {
                var m = m0.AddYears(-i);
                var rows = days.Where(d => d.Date.Year == m.Year && d.Date.Month == m.Month && d.Date <= (i == 0 ? to : DateTime.MaxValue)).ToList();
                var dayCount = rows.Where(r => r.Metric == KpiMetrics.Orders).Select(r => r.Date).Distinct().Count();
                var tests = rows.Where(r => r.Metric == KpiMetrics.Orders).Sum(r => r.Sum);
                var tatN = rows.Where(r => r.Metric == KpiMetrics.Tat).Sum(r => r.Cnt);
                var citoN = rows.Where(r => r.Metric == KpiMetrics.Tat && r.Dim2 == "1").Sum(r => r.Cnt);
                return new
                {
                    month = m.ToString("yyyy-MM"), days = dayCount,
                    testsPerDay = dayCount == 0 ? (double?)null : Math.Round(tests / dayCount, 1),
                    citoInNormPct = citoN == 0 ? (double?)null : Math.Round(rows.Where(r => r.Metric == KpiMetrics.TatInNorm && r.Dim2 == "1").Sum(r => r.Cnt) * 100.0 / citoN, 1),
                    avgTatMin = tatN == 0 ? (double?)null : Math.Round(rows.Where(r => r.Metric == KpiMetrics.Tat).Sum(r => r.Sum) / tatN, 1)
                };
            }).ToList()
        }).ToList();

        // тижні поточного періоду зі ковзним середнім за 4 тижні
        var weekly = days.Where(d => d.Metric == KpiMetrics.Orders && d.Date >= cur.From && d.Date <= cur.To)
            .GroupBy(d => d.Date.AddDays(-(((int)d.Date.DayOfWeek + 6) % 7))).OrderBy(g => g.Key)
            .Select(g => new { week = g.Key.ToString("yyyy-MM-dd"), tests = (int)Math.Round(g.Sum(d => d.Sum)), orders = g.Sum(d => d.Cnt), days = g.Select(d => d.Date).Distinct().Count() }).ToList();
        var weeklyOut = weekly.Select((w, i) =>
        {
            var win = weekly.Skip(Math.Max(0, i - 3)).Take(Math.Min(4, i + 1)).ToList();
            return new { w.week, w.tests, w.orders, movingAvg = Math.Round(win.Average(x => (double)x.tests), 1) };
        }).ToList();

        // решта показників — прямі суми в SQL за періодом
        var hist = await _db.KpiDaily.AsNoTracking().Where(k => k.Metric == KpiMetrics.Hist && k.Day >= cur.From && k.Day <= cur.To)
            .GroupBy(k => new { k.Dim, k.Dim2 }).Select(g => new { g.Key.Dim, g.Key.Dim2, Cnt = g.Sum(k => k.Cnt) }).ToListAsync();
        var cito = new double[KpiMetrics.HistBuckets];
        var routine = new double[KpiMetrics.HistBuckets];
        foreach (var h in hist)
            if (int.TryParse(h.Dim, out var i) && i >= 0 && i < KpiMetrics.HistBuckets) (h.Dim2 == "1" ? cito : routine)[i] += h.Cnt;
        var histogram = new
        {
            widthMin = KpiMetrics.HistWidthMin, citoNormMin = KpiMetrics.CitoNormMin,
            p90Cito = HistPercentile(cito, 0.9), p90Routine = HistPercentile(routine, 0.9), p50Cito = HistPercentile(cito, 0.5), p50Routine = HistPercentile(routine, 0.5),
            buckets = Enumerable.Range(0, KpiMetrics.HistBuckets).Select(i => new { fromMin = i * KpiMetrics.HistWidthMin, toMin = i == KpiMetrics.HistBuckets - 1 ? (int?)null : (i + 1) * KpiMetrics.HistWidthMin, cito = (int)cito[i], routine = (int)routine[i] }).ToList()
        };

        var rejects = await SumByDim(KpiMetrics.Reject, cur);
        var rerunRows = await SumByDim(KpiMetrics.Rerun, cur);
        var pareto = new { rejects = Pareto(rejects, 8), reruns = Pareto(rerunRows, 10) };

        var funnelRows = await SumByDim(KpiMetrics.Funnel, cur);
        var stageRows = await _db.KpiDaily.AsNoTracking().Where(k => k.Metric == KpiMetrics.Stage && k.Day >= cur.From && k.Day <= cur.To)
            .GroupBy(k => k.Dim).Select(g => new { Dim = g.Key, Cnt = g.Sum(k => k.Cnt), Sum = g.Sum(k => k.SumValue) }).ToListAsync();
        var funnel = KpiMetrics.FunnelSteps.Select((step, i) =>
        {
            var n = (int)funnelRows.GetValueOrDefault(step);
            var tr = i == 0 ? null : stageRows.FirstOrDefault(s => s.Dim == KpiMetrics.Transitions[i - 1]);
            var top = (int)funnelRows.GetValueOrDefault("ORDERED");
            return new { step, count = n, pctOfOrders = top == 0 ? (double?)null : Math.Round(n * 100.0 / top, 1), avgMinFromPrevious = tr == null || tr.Cnt == 0 ? (double?)null : Math.Round(tr.Sum / tr.Cnt, 1) };
        }).ToList();

        var antibiogram = await AntibiogramAsync(to, yearsShown);
        var economics = await EconomicsAsync(cur, baselines);
        return new
        {
            mode, current = new { from = cur.From, to = cur.To }, baselines = baselines.Select(b => new { label = b.Label, from = b.From, to = b.To }).ToList(),
            coverage, tiles, monthly, weekly = weeklyOut, tatHistogram = histogram, pareto, funnel, antibiogram, economics
        };
    }

    private object TilesOf(Win w, List<Day> days)
    {
        var rows = days.Where(d => d.Date >= w.From && d.Date <= w.To).ToList();
        int C(string m, string? d2 = null) => rows.Where(r => r.Metric == m && (d2 == null || r.Dim2 == d2)).Sum(r => r.Cnt);
        double S(string m, string? d2 = null) => rows.Where(r => r.Metric == m && (d2 == null || r.Dim2 == d2)).Sum(r => r.Sum);
        var tatN = C(KpiMetrics.Tat);
        var citoN = C(KpiMetrics.Tat, "1");
        var samples = C(KpiMetrics.Samples);
        var results = C(KpiMetrics.Results);
        return new
        {
            label = w.Label, from = w.From, to = w.To,
            orders = C(KpiMetrics.Orders), tests = (int)Math.Round(S(KpiMetrics.Orders)), citoOrders = C(KpiMetrics.Orders, "1"),
            citoInNormPct = citoN == 0 ? (double?)null : Math.Round(C(KpiMetrics.TatInNorm, "1") * 100.0 / citoN, 1),
            avgTatMin = tatN == 0 ? (double?)null : Math.Round(S(KpiMetrics.Tat) / tatN, 1),
            citoAvgTatMin = citoN == 0 ? (double?)null : Math.Round(S(KpiMetrics.Tat, "1") / citoN, 1),
            rejectedPct = samples == 0 ? (double?)null : Math.Round(C(KpiMetrics.Reject) * 100.0 / samples, 2),
            rerunPct = results == 0 ? (double?)null : Math.Round(C(KpiMetrics.Rerun) * 100.0 / results, 2)
        };
    }

    private async Task<Dictionary<string, double>> SumByDim(string metric, Win w) =>
        (await _db.KpiDaily.AsNoTracking().Where(k => k.Metric == metric && k.Day >= w.From && k.Day <= w.To)
            .GroupBy(k => k.Dim).Select(g => new { g.Key, Cnt = g.Sum(k => k.Cnt) }).ToListAsync()).ToDictionary(x => x.Key, x => (double)x.Cnt);

    private static List<object> Pareto(Dictionary<string, double> values, int take)
    {
        var total = values.Values.Sum();
        var cum = 0.0;
        return values.OrderByDescending(kv => kv.Value).Take(take).Select(kv =>
        {
            cum += kv.Value;
            return (object)new { label = kv.Key, count = (int)kv.Value, pct = total == 0 ? 0.0 : Math.Round(kv.Value * 100 / total, 1), cumPct = total == 0 ? 0.0 : Math.Round(cum * 100 / total, 1) };
        }).ToList();
    }

    /// <summary>Перцентиль за гістограмою кошиків (лінійна інтерполяція всередині кошика); останній кошик — відкритий.</summary>
    public static double? HistPercentile(double[] counts, double p)
    {
        var total = counts.Sum();
        if (total <= 0) return null;
        var target = total * p;
        double acc = 0;
        for (var i = 0; i < counts.Length; i++)
        {
            if (acc + counts[i] >= target)
            {
                if (i == counts.Length - 1) return i * KpiMetrics.HistWidthMin;
                var share = counts[i] == 0 ? 0 : (target - acc) / counts[i];
                return Math.Round((i + share) * KpiMetrics.HistWidthMin, 1);
            }
            acc += counts[i];
        }
        return (counts.Length - 1) * KpiMetrics.HistWidthMin;
    }

    /// <summary>Динаміка чутливості ключових збудників: %S за 12-місячними вікнами, що закінчуються в кінці періоду.</summary>
    private async Task<object> AntibiogramAsync(DateTime to, int years)
    {
        var wins = Enumerable.Range(0, years).Select(i => new Win(i == 0 ? "Цей рік" : i == 1 ? "Минулий рік" : "Позаминулий рік", to.AddYears(-i - 1).AddDays(1), to.AddYears(-i))).ToList();
        var perYear = new List<Dictionary<(string Org, string Ab), (int N, double S)>>();
        foreach (var w in wins)
            perYear.Add((await _db.KpiDaily.AsNoTracking().Where(k => k.Metric == KpiMetrics.Ast && k.Day >= w.From && k.Day <= w.To)
                .GroupBy(k => new { k.Dim, k.Dim2 }).Select(g => new { g.Key.Dim, g.Key.Dim2, Cnt = g.Sum(k => k.Cnt), Sum = g.Sum(k => k.SumValue) }).ToListAsync())
                .ToDictionary(x => (x.Dim, x.Dim2), x => (x.Cnt, x.Sum)));
        var organisms = await _db.Organisms.AsNoTracking().Select(o => new { o.Code, o.LatinName }).ToDictionaryAsync(o => o.Code, o => o.LatinName);
        var antibiotics = await _db.Antibiotics.AsNoTracking().Select(a => new { a.Code, a.Name }).ToDictionaryAsync(a => a.Code, a => a.Name);
        var current = perYear.Count == 0 ? new() : perYear[0];
        var topOrganisms = current.GroupBy(kv => kv.Key.Org).Select(g => new { Org = g.Key, N = g.Sum(x => x.Value.N) }).OrderByDescending(x => x.N).Take(4).Select(x => x.Org).ToList();
        var rows = topOrganisms.SelectMany(org => current.Where(kv => kv.Key.Org == org).OrderByDescending(kv => kv.Value.N).Take(4).Select(kv =>
        {
            var key = kv.Key;
            return new
            {
                organism = organisms.GetValueOrDefault(org) ?? org, organismCode = org, antibiotic = antibiotics.GetValueOrDefault(key.Ab) ?? key.Ab, antibioticCode = key.Ab,
                byYear = perYear.Select(py => py.TryGetValue(key, out var v) && v.N > 0 ? new { n = v.N, sPct = (double?)Math.Round(v.S * 100 / v.N, 1) } : new { n = 0, sPct = (double?)null }).ToList()
            };
        })).ToList();
        return new { years = wins.Select(w => new { label = w.Label, from = w.From, to = w.To }).ToList(), rows };
    }

    private async Task<object> EconomicsAsync(Win cur, List<Win> baselines)
    {
        var all = new List<Win> { cur };
        all.AddRange(baselines);
        var perWin = new List<Dictionary<string, (int N, double Revenue)>>();
        foreach (var w in all)
            perWin.Add((await _db.KpiDaily.AsNoTracking().Where(k => k.Metric == KpiMetrics.Econ && k.Day >= w.From && k.Day <= w.To)
                .GroupBy(k => k.Dim).Select(g => new { g.Key, Cnt = g.Sum(k => k.Cnt), Sum = g.Sum(k => k.SumValue) }).ToListAsync()).ToDictionary(x => x.Key, x => (x.Cnt, x.Sum)));
        var groups = perWin.SelectMany(d => d.Keys).Distinct().OrderByDescending(g => perWin[0].GetValueOrDefault(g).Revenue).ThenBy(g => g).ToList();
        return new
        {
            windows = all.Select(w => new { label = w.Label, from = w.From, to = w.To }).ToList(),
            rows = groups.Select(g => new
            {
                group = g,
                byWindow = perWin.Select(d =>
                {
                    var v = d.GetValueOrDefault(g);
                    return new { tests = v.N, revenue = Math.Round(v.Revenue, 2), avgPrice = v.N == 0 ? (double?)null : Math.Round(v.Revenue / v.N, 2) };
                }).ToList(),
                revenueDeltaPct = perWin.Count > 1 && perWin[1].GetValueOrDefault(g).Revenue > 0 ? (double?)Math.Round((perWin[0].GetValueOrDefault(g).Revenue / perWin[1][g].Revenue - 1) * 100, 1) : null
            }).ToList()
        };
    }
}
