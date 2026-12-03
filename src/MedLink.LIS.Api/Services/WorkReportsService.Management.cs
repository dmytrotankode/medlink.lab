using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed partial class WorkReportsService
{
    private static readonly string[] ManagementTypes = { "workload", "departments", "critical", "cito", "rejections", "management", "critical-notify", "quality-finance", "nszu", "moh-volume", "moh-period", "moh-payer" };
    private const string NoDepartment = "Амбулаторно (без відділення)";
    private const string NoService = "Окремі показники";
    private static readonly string[] AbnormalFlags = { ResultFlags.Low, ResultFlags.High, ResultFlags.CritLow, ResultFlags.CritHigh, ResultFlags.Abnormal };
    private static readonly string[] CriticalFlags = { ResultFlags.CritLow, ResultFlags.CritHigh };

    private static IQueryable<LabOrder> ApplySource(IQueryable<LabOrder> q, string? source) => source?.ToUpperInvariant() switch
    {
        ReferralSources.Ehealth => q.Where(o => o.ReferralType == ReferralTypes.Ehealth),
        ReferralSources.Partner => q.Where(o => o.ReferralType != ReferralTypes.Ehealth && o.ReferralType == ReferralTypes.ExternalClinic),
        ReferralSources.Inpatient => q.Where(o => o.ReferralType != ReferralTypes.Ehealth && o.ReferralType != ReferralTypes.ExternalClinic && o.ReferralContext == ReferralContexts.Inpatient),
        ReferralSources.Polyclinic => q.Where(o => o.ReferralType != ReferralTypes.Ehealth && o.ReferralType != ReferralTypes.ExternalClinic && o.ReferralContext != ReferralContexts.Inpatient && o.ReferralType == ReferralTypes.Internal),
        ReferralSources.Other => q.Where(o => o.ReferralType != ReferralTypes.Ehealth && o.ReferralType != ReferralTypes.ExternalClinic && o.ReferralContext != ReferralContexts.Inpatient && o.ReferralType != ReferralTypes.Internal),
        _ => q
    };

    private IQueryable<LabOrder> ScopeOrders(WorkFilter f, bool includeCancelled = false)
    {
        var from = f.From!.Value; var to = f.To!.Value;
        var q = _db.Orders.AsNoTracking().Where(o => o.LabDepartment == null && o.OrderDatetime >= from && o.OrderDatetime <= to);
        if (!includeCancelled) q = q.Where(o => o.Status != OrderStatuses.Cancelled);
        if (f.Cito.HasValue) { var c = f.Cito.Value; q = q.Where(o => o.IsUrgentCito == c); }
        if (f.PackagesOnly) q = q.Where(o => o.PackageCode != null);
        if (!string.IsNullOrWhiteSpace(f.Department)) { var d = f.Department; q = q.Where(o => o.RequestingDepartmentName == d); }
        return ApplySource(q, f.Source);
    }

    private IQueryable<LabOrderTest> ScopeTests(WorkFilter f)
    {
        var orders = ScopeOrders(f);
        var q = _db.OrderTests.AsNoTracking().Where(t => orders.Any(o => o.Id == t.OrderId));
        if (!string.IsNullOrWhiteSpace(f.AnalyzerId)) { var a = f.AnalyzerId; q = q.Where(t => (t.Result != null ? t.Result.AnalyzerId : t.AssignedAnalyzerId) == a); }
        return q;
    }

    private async Task<ReportTable> BuildManagementAsync(string type, WorkFilter f) => type switch
    {
        "workload" => await WorkloadAsync(f),
        "departments" => await DepartmentsAsync(f),
        "critical" => await CriticalAsync(f),
        "cito" => await CitoAsync(f),
        "critical-notify" => await CriticalNotifyAsync(f),
        "quality-finance" => await QualityFinanceAsync(f),
        "nszu" => await NszuAsync(f),
        "moh-volume" or "moh-period" or "moh-payer" => await MohAsync(type, f),
        "rejections" => await RejectionsAsync(f),
        _ => await ManagementSummaryAsync(f)
    };

    private static readonly string[] UkMonths = { "січень", "лютий", "березень", "квітень", "травень", "червень", "липень", "серпень", "вересень", "жовтень", "листопад", "грудень" };
    private static string MonthLabel(int year, int month) => $"{UkMonths[month - 1]} {year}";

    private static double Pct(int part, int whole) => whole == 0 ? 0 : Math.Round(100.0 * part / whole, 1);

    private static bool Verified(string status) => status == OrderTestStatuses.Verified || status == OrderTestStatuses.AutoVerified;

    private static double? Tat(DateTime? received, DateTime? collected, DateTime? entered)
    {
        var start = received ?? collected;
        return start.HasValue && entered.HasValue && entered > start ? (entered.Value - start.Value).TotalMinutes : null;
    }

    internal sealed class WorkloadAgg { public string Section { get; init; } = ""; public string Service { get; init; } = ""; public int Orders { get; init; } public int Tests { get; init; } public int Results { get; init; } public int Verified { get; init; } public int Cito { get; init; } public int Rejected { get; init; } }
    internal sealed class CriticalAgg { public string TestCode { get; init; } = ""; public string? TestName { get; init; } public int Results { get; init; } public int Abnormal { get; init; } public int Critical { get; init; } }
    internal sealed class CitoTestsAgg { public int Year { get; init; } public int Month { get; init; } public int Tests { get; init; } public int Cito { get; init; } }

    // Дефект П8 (повторно, 03.12): EF Core 8 не «піднімає» агрегат з умовою (Count(x => …)) у GROUP BY, якщо умова звертається до колонки,
    // приєднаної через навігацію (t.Result, t.Order, t.Profile), — і на кожну групу генерує корельований підзапит, що заново виконує
    // увесь обмежений запит періоду (critical за 30 днів на стенді — 13 с). Тому таблиці приєднуються явними join: умовні лічильники
    // стають count(*) FILTER (WHERE …) одного проходу. Форму SQL перевіряє ReportsSqlShapeTests.
    internal IQueryable<WorkloadAgg> WorkloadQuery(WorkFilter f) =>
        (from t in ScopeTests(f)
         join o in _db.Orders.AsNoTracking() on t.OrderId equals o.Id
         join r0 in _db.Results.AsNoTracking() on t.Id equals r0.OrderTestId into rs
         from r in rs.DefaultIfEmpty()
         join p0 in _db.Profiles.AsNoTracking() on t.ProfileId equals p0.Id into ps
         from p in ps.DefaultIfEmpty()
         select new { Section = p != null ? p.Category : NoService, Service = p != null ? p.Name : NoService, t.OrderId, t.Status, HasResult = r != null, Cito = o.IsUrgentCito })
        .GroupBy(x => new { x.Section, x.Service })
        .Select(g => new WorkloadAgg
        {
            Section = g.Key.Section, Service = g.Key.Service, Orders = g.Select(x => x.OrderId).Distinct().Count(), Tests = g.Count(), Results = g.Count(x => x.HasResult),
            Verified = g.Count(x => x.Status == OrderTestStatuses.Verified || x.Status == OrderTestStatuses.AutoVerified),
            Cito = g.Where(x => x.Cito).Select(x => x.OrderId).Distinct().Count(), Rejected = g.Count(x => x.Status == OrderTestStatuses.Rejected)
        });

    internal IQueryable<CriticalAgg> CriticalQuery(WorkFilter f) =>
        (from t in ScopeTests(f)
         join r in _db.Results.AsNoTracking() on t.Id equals r.OrderTestId
         select new { t.TestCode, t.TestName, r.Flag })
        .GroupBy(x => x.TestCode)
        .Select(g => new CriticalAgg
        {
            TestCode = g.Key, TestName = g.Max(x => x.TestName), Results = g.Count(), Abnormal = g.Count(x => AbnormalFlags.Contains(x.Flag)), Critical = g.Count(x => CriticalFlags.Contains(x.Flag))
        });

    internal IQueryable<CitoTestsAgg> CitoTestsQuery(WorkFilter f) =>
        (from t in ScopeTests(f)
         join o in _db.Orders.AsNoTracking() on t.OrderId equals o.Id
         select new { o.OrderDatetime.Year, o.OrderDatetime.Month, o.IsUrgentCito })
        .GroupBy(x => new { x.Year, x.Month })
        .Select(g => new CitoTestsAgg { Year = g.Key.Year, Month = g.Key.Month, Tests = g.Count(), Cito = g.Count(x => x.IsUrgentCito) });

    internal sealed class DepartmentTestsAgg { public string Department { get; init; } = ""; public int Tests { get; init; } public int Results { get; init; } public int Rejected { get; init; } }

    /// <summary>Показники звіту «Відділення-замовники»: ті самі замовлення періоду (ScopeOrders, без фільтра приладу), один GROUP BY за відділенням.</summary>
    internal IQueryable<DepartmentTestsAgg> DepartmentTestsQuery(WorkFilter f) =>
        (from o in ScopeOrders(f)
         join t in _db.OrderTests.AsNoTracking() on o.Id equals t.OrderId
         join r0 in _db.Results.AsNoTracking() on t.Id equals r0.OrderTestId into rs
         from r in rs.DefaultIfEmpty()
         select new { Department = o.RequestingDepartmentName ?? NoDepartment, HasResult = r != null, t.Status })
        .GroupBy(x => x.Department)
        .Select(g => new DepartmentTestsAgg { Department = g.Key, Tests = g.Count(), Results = g.Count(x => x.HasResult), Rejected = g.Count(x => x.Status == OrderTestStatuses.Rejected) });

    private async Task<ReportTable> WorkloadAsync(WorkFilter f)
    {
        var tests = ScopeTests(f);
        var raw = await WorkloadQuery(f).ToListAsync();
        var rows = raw.OrderBy(r => r.Section, StringComparer.Create(Uk, true)).ThenByDescending(r => r.Tests).ThenBy(r => r.Service, StringComparer.Create(Uk, true)).Select(r => new Dictionary<string, object?>
        {
            ["section"] = r.Section, ["service"] = r.Service, ["orders"] = r.Orders, ["tests"] = r.Tests, ["results"] = r.Results, ["verified"] = r.Verified, ["cito"] = r.Cito, ["rejected"] = r.Rejected
        }).ToList();
        var orderScope = ScopeOrders(f);
        var totalOrders = string.IsNullOrWhiteSpace(f.AnalyzerId) ? await orderScope.CountAsync() : await tests.Select(t => t.OrderId).Distinct().CountAsync();
        var totalCito = string.IsNullOrWhiteSpace(f.AnalyzerId) ? await orderScope.CountAsync(o => o.IsUrgentCito) : await tests.Where(t => t.Order!.IsUrgentCito).Select(t => t.OrderId).Distinct().CountAsync();
        var total = new Dictionary<string, object?>
        {
            ["section"] = "Разом", ["service"] = "", ["orders"] = totalOrders, ["tests"] = raw.Sum(r => r.Tests), ["results"] = raw.Sum(r => r.Results),
            ["verified"] = raw.Sum(r => r.Verified), ["cito"] = totalCito, ["rejected"] = raw.Sum(r => r.Rejected)
        };
        return new ReportTable
        {
            Columns = new() { new("section", "Секція"), new("service", "Послуга"), new("orders", "Направлень", true), new("tests", "Показників", true), new("results", "З результатом", true), new("verified", "Верифіковано", true),
                new("cito", "Термінових направлень", true), new("rejected", "Відхилено показників", true) },
            Rows = rows, TotalRow = total, Note = "«Направлень» і «Термінових направлень» — унікальні направлення з послугою (одне направлення може входити в кілька рядків); у підсумку — усі нескасовані направлення за період, як у звітах «Відділення» і «Зведення»; решта колонок — показники"
        };
    }

    private async Task<ReportTable> DepartmentsAsync(WorkFilter f)
    {
        var orders = await ScopeOrders(f).Select(o => new { Department = o.RequestingDepartmentName ?? NoDepartment, o.PatientId, o.IsUrgentCito, Released = o.ReleasedAt != null }).ToListAsync();
        // показники — одним GROUP BY за відділенням (раніше три корельовані підзапити на кожне замовлення періоду; потік K3)
        var tests = (await DepartmentTestsQuery(f).ToListAsync()).ToDictionary(x => x.Department);
        var none = new DepartmentTestsAgg();
        var rows = orders.GroupBy(o => o.Department).Select(g => new Dictionary<string, object?>
        {
            ["department"] = g.Key, ["orders"] = g.Count(), ["patients"] = g.Select(o => o.PatientId).Distinct().Count(), ["tests"] = tests.GetValueOrDefault(g.Key, none).Tests, ["results"] = tests.GetValueOrDefault(g.Key, none).Results,
            ["released"] = g.Count(o => o.Released), ["cito"] = g.Count(o => o.IsUrgentCito), ["citoPct"] = Pct(g.Count(o => o.IsUrgentCito), g.Count()), ["rejected"] = tests.GetValueOrDefault(g.Key, none).Rejected
        }).OrderByDescending(r => r["orders"]).ThenBy(r => (string)r["department"]!, StringComparer.Create(Uk, true)).ToList();
        var total = new Dictionary<string, object?>
        {
            ["department"] = "Разом", ["orders"] = orders.Count, ["patients"] = orders.Select(o => o.PatientId).Distinct().Count(), ["tests"] = tests.Values.Sum(x => x.Tests), ["results"] = tests.Values.Sum(x => x.Results),
            ["released"] = orders.Count(o => o.Released), ["cito"] = orders.Count(o => o.IsUrgentCito), ["citoPct"] = Pct(orders.Count(o => o.IsUrgentCito), orders.Count), ["rejected"] = tests.Values.Sum(x => x.Rejected)
        };
        return new ReportTable
        {
            Columns = new() { new("department", "Відділення-замовник"), new("orders", "Направлень", true), new("patients", "Пацієнтів", true), new("tests", "Показників", true), new("results", "З результатом", true),
                new("released", "Видано", true), new("cito", "Термінових", true), new("citoPct", "Термінових, %", true), new("rejected", "Відхилено показників", true) },
            Rows = rows, TotalRow = total, Note = "Без відділення — амбулаторні направлення й самозвернення"
        };
    }

    private async Task<ReportTable> CriticalAsync(WorkFilter f)
    {
        var tests = ScopeTests(f).Where(t => t.Result != null);
        // одна агрегація за всіма показниками періоду; підсумки — з тих самих рядків (дефект П8)
        var all = await CriticalQuery(f).ToListAsync();
        var res = all.Where(r => r.Critical > 0).ToList();
        var calls = await (from c in _db.PanicCalls.AsNoTracking()
                           join r in _db.Results.AsNoTracking() on c.ResultId equals r.Id
                           join t in tests on r.OrderTestId equals t.Id
                           select new { t.TestCode, c.ResultId, c.ReadbackConfirmed }).ToListAsync();
        var callsBy = calls.GroupBy(c => c.TestCode).ToDictionary(g => g.Key, g => (Results: g.Select(c => c.ResultId).Distinct().Count(), Confirmed: g.Count(c => c.ReadbackConfirmed)));
        var totalResults = all.Sum(r => r.Results);
        var totalAbnormal = all.Sum(r => r.Abnormal);
        var rows = res.OrderByDescending(r => r.Critical).ThenBy(r => r.TestCode, StringComparer.Ordinal).Select(r =>
        {
            var c = callsBy.GetValueOrDefault(r.TestCode);
            return new Dictionary<string, object?>
            {
                ["test"] = DisplayTestName(r.TestName, r.TestCode), ["code"] = r.TestCode, ["results"] = r.Results, ["abnormal"] = r.Abnormal, ["critical"] = r.Critical, ["criticalPct"] = Pct(r.Critical, r.Results),
                ["called"] = c.Results, ["confirmed"] = c.Confirmed, ["noCall"] = r.Critical - c.Results
            };
        }).ToList();
        var total = new Dictionary<string, object?>
        {
            ["test"] = "Разом (усі показники)", ["code"] = "", ["results"] = totalResults, ["abnormal"] = totalAbnormal, ["critical"] = res.Sum(r => r.Critical), ["criticalPct"] = Pct(res.Sum(r => r.Critical), totalResults),
            ["called"] = callsBy.Values.Sum(v => v.Results), ["confirmed"] = callsBy.Values.Sum(v => v.Confirmed), ["noCall"] = res.Sum(r => r.Critical) - callsBy.Values.Sum(v => v.Results)
        };
        return new ReportTable
        {
            Columns = new() { new("test", "Показник"), new("results", "Результатів", true), new("abnormal", "Поза нормою", true), new("critical", "Критичних", true), new("criticalPct", "Критичних, %", true),
                new("called", "Повідомлено лікарю", true), new("confirmed", "Зі зворотним прочитанням", true), new("noCall", "Без повідомлення", true) },
            Rows = rows, TotalRow = total, Note = "У таблиці лише показники з критичними результатами; у підсумку «Результатів» і «Поза нормою» — за всіма показниками періоду"
        };
    }

    private async Task<ReportTable> CitoAsync(WorkFilter f)
    {
        var orders = await ScopeOrders(f).Select(o => new { o.OrderDatetime.Year, o.OrderDatetime.Month, o.IsUrgentCito }).ToListAsync();
        var tat = await ScopeTests(f).Where(t => t.Result != null).Select(t => new { t.Order!.OrderDatetime.Year, t.Order.OrderDatetime.Month, t.Order.IsUrgentCito, Rec = t.Sample != null ? t.Sample.ReceivedAt : null, Col = t.Sample != null ? t.Sample.CollectedAt : null, End = t.Result!.EnteredAt }).ToListAsync();
        var testsBy = await CitoTestsQuery(f).ToListAsync();

        Dictionary<string, object?> Row(string label, IEnumerable<(int Y, int M, bool Cito)> os, IEnumerable<(bool Cito, double? Tat)> ts, int tests, int citoTests)
        {
            var ol = os.ToList(); var tl = ts.ToList();
            var citoTat = tl.Where(t => t.Cito && t.Tat.HasValue).Select(t => t.Tat!.Value).ToList(); var planTat = tl.Where(t => !t.Cito && t.Tat.HasValue).Select(t => t.Tat!.Value).ToList();
            return new Dictionary<string, object?>
            {
                ["month"] = label, ["orders"] = ol.Count, ["cito"] = ol.Count(o => o.Cito), ["citoPct"] = Pct(ol.Count(o => o.Cito), ol.Count), ["tests"] = tests, ["citoTests"] = citoTests,
                ["citoP50"] = Median(citoTat), ["citoIn60"] = citoTat.Count == 0 ? null : Pct(citoTat.Count(x => x <= 60), citoTat.Count), ["planP50"] = Median(planTat)
            };
        }
        var months = orders.Select(o => (o.Year, o.Month)).Distinct().OrderBy(x => x).ToList();
        var rows = months.Select(m => Row(MonthLabel(m.Year, m.Month), orders.Where(o => o.Year == m.Year && o.Month == m.Month).Select(o => (o.Year, o.Month, o.IsUrgentCito)),
            tat.Where(t => t.Year == m.Year && t.Month == m.Month).Select(t => (t.IsUrgentCito, Tat(t.Rec, t.Col, t.End))),
            testsBy.Where(x => x.Year == m.Year && x.Month == m.Month).Sum(x => x.Tests), testsBy.Where(x => x.Year == m.Year && x.Month == m.Month).Sum(x => x.Cito))).ToList();
        var total = Row("Разом", orders.Select(o => (o.Year, o.Month, o.IsUrgentCito)), tat.Select(t => (t.IsUrgentCito, Tat(t.Rec, t.Col, t.End))), testsBy.Sum(x => x.Tests), testsBy.Sum(x => x.Cito));
        return new ReportTable
        {
            Columns = new() { new("month", "Місяць"), new("orders", "Направлень", true), new("cito", "Термінових", true), new("citoPct", "Термінових, %", true), new("tests", "Показників", true), new("citoTests", "Показників у термінових", true),
                new("citoP50", "Медіана термінових, хв", true), new("citoIn60", "Термінових ≤ 60 хв, %", true), new("planP50", "Медіана планових, хв", true) },
            Rows = rows, TotalRow = total, Note = "Час виконання — від приймання проби до результату; норматив для термінових — 60 хв"
        };
    }

    private async Task<ReportTable> RejectionsAsync(WorkFilter f)
    {
        var orders = ScopeOrders(f, includeCancelled: true);
        var samples = _db.Samples.AsNoTracking().Where(s => orders.Any(o => o.Id == s.OrderId && o.Status != OrderStatuses.Cancelled));
        var totalSamples = await samples.CountAsync();
        var rejected = await samples.Where(s => s.Status == SampleStatuses.Rejected).GroupBy(s => s.RejectReasonCode ?? s.RejectReason ?? "—")
            .Select(g => new { Code = g.Key, Samples = g.Count() }).ToListAsync();
        var testsOnRejected = await _db.OrderTests.AsNoTracking().Where(t => t.Sample != null && t.Sample.Status == SampleStatuses.Rejected && orders.Any(o => o.Id == t.OrderId && o.Status != OrderStatuses.Cancelled))
            .GroupBy(t => t.Sample!.RejectReasonCode ?? t.Sample.RejectReason ?? "—").Select(g => new { Code = g.Key, Tests = g.Count() }).ToListAsync();
        var totalOrders = await orders.CountAsync();
        var cancelled = await orders.Where(o => o.Status == OrderStatuses.Cancelled).GroupBy(o => o.CancelReasonCode ?? o.CancelReason ?? "—").Select(g => new { Code = g.Key, Orders = g.Count() }).ToListAsync();
        var rejNames = await _db.RejectionReasons.AsNoTracking().ToDictionaryAsync(r => r.Code, r => r.Name);
        var cancelNames = await _db.CancelReasons.AsNoTracking().ToDictionaryAsync(r => r.Code, r => r.Name);
        var rows = new List<Dictionary<string, object?>>();
        foreach (var r in rejected.OrderByDescending(x => x.Samples).ThenBy(x => x.Code, StringComparer.Ordinal))
            rows.Add(new() { ["kind"] = "Проба", ["reason"] = rejNames.GetValueOrDefault(r.Code, r.Code), ["code"] = r.Code, ["count"] = r.Samples, ["share"] = Pct(r.Samples, totalSamples), ["tests"] = testsOnRejected.FirstOrDefault(t => t.Code == r.Code)?.Tests ?? 0 });
        foreach (var c in cancelled.OrderByDescending(x => x.Orders).ThenBy(x => x.Code, StringComparer.Ordinal))
            rows.Add(new() { ["kind"] = "Направлення", ["reason"] = cancelNames.GetValueOrDefault(c.Code, c.Code), ["code"] = c.Code, ["count"] = c.Orders, ["share"] = Pct(c.Orders, totalOrders), ["tests"] = null });
        var rejTotal = rejected.Sum(r => r.Samples); var canTotal = cancelled.Sum(c => c.Orders);
        return new ReportTable
        {
            Columns = new() { new("kind", "Що відхилено"), new("reason", "Причина"), new("count", "Кількість", true), new("share", "Частка, %", true), new("tests", "Показників під відхиленою пробою", true) },
            Rows = rows,
            Note = $"Проб за період: {totalSamples}, відхилено {rejTotal} ({Pct(rejTotal, totalSamples).ToString("0.#", Uk)} %). Направлень за період: {totalOrders}, скасовано {canTotal} ({Pct(canTotal, totalOrders).ToString("0.#", Uk)} %). Частка проби — від усіх проб, направлення — від усіх направлень"
        };
    }

    private async Task<ReportTable> ManagementSummaryAsync(WorkFilter f)
    {
        var allOrders = await ScopeOrders(f, includeCancelled: true).Select(o => new { o.Id, o.OrderDatetime.Year, o.OrderDatetime.Month, o.PatientId, o.Status, o.IsUrgentCito, Released = o.ReleasedAt != null }).ToListAsync();
        var tests = await ScopeTests(f).Select(t => new
        {
            t.OrderId, Verified = t.Status == OrderTestStatuses.Verified || t.Status == OrderTestStatuses.AutoVerified, HasResult = t.Result != null, Flag = t.Result != null ? t.Result.Flag : null, t.Order!.IsUrgentCito,
            Rec = t.Sample != null ? t.Sample.ReceivedAt : null, Col = t.Sample != null ? t.Sample.CollectedAt : null, End = t.Result != null ? (DateTime?)t.Result.EnteredAt : null,
            Hours = t.Profile != null ? (int?)t.Profile.TurnaroundHours : null, ResultId = t.Result != null ? t.Result.Id : null
        }).ToListAsync();
        var orderMonth = allOrders.ToDictionary(o => o.Id, o => (o.Year, o.Month));
        var scopeOrders = ScopeOrders(f, includeCancelled: true);
        var samples = await _db.Samples.AsNoTracking().Where(s => scopeOrders.Any(o => o.Id == s.OrderId && o.Status != OrderStatuses.Cancelled)).Select(s => new { s.OrderId, Rejected = s.Status == SampleStatuses.Rejected }).ToListAsync();
        var criticalIds = tests.Where(t => t.Flag != null && CriticalFlags.Contains(t.Flag)).Select(t => t.ResultId!).ToHashSet();
        var calledIds = (await _db.PanicCalls.AsNoTracking().Select(c => c.ResultId).ToListAsync()).Where(criticalIds.Contains).ToHashSet();

        Dictionary<string, object?> Row(string label, Func<(int Y, int M), bool> inMonth)
        {
            var os = allOrders.Where(o => inMonth((o.Year, o.Month))).ToList(); var live = os.Where(o => o.Status != OrderStatuses.Cancelled).ToList();
            var ts = tests.Where(t => inMonth(orderMonth[t.OrderId])).ToList(); var ss = samples.Where(s => inMonth(orderMonth[s.OrderId])).ToList();
            var tats = ts.Select(t => (t, tat: Tat(t.Rec, t.Col, t.End))).Where(x => x.tat.HasValue).ToList();
            var plan = tats.Where(x => !x.t.IsUrgentCito).Select(x => x.tat!.Value).ToList();
            var crit = ts.Where(t => t.Flag != null && CriticalFlags.Contains(t.Flag)).ToList();
            return new Dictionary<string, object?>
            {
                ["month"] = label, ["orders"] = live.Count, ["patients"] = live.Select(o => o.PatientId).Distinct().Count(), ["tests"] = ts.Count, ["results"] = ts.Count(t => t.HasResult), ["released"] = live.Count(o => o.Released),
                ["citoPct"] = Pct(live.Count(o => o.IsUrgentCito), live.Count), ["rejectedSamplesPct"] = Pct(ss.Count(s => s.Rejected), ss.Count), ["cancelledPct"] = Pct(os.Count(o => o.Status == OrderStatuses.Cancelled), os.Count),
                ["tatP50"] = Median(plan), ["inNormPct"] = tats.Count == 0 ? null : Pct(tats.Count(x => x.tat <= (x.t.IsUrgentCito ? 60 : (x.t.Hours ?? 24) * 60.0)), tats.Count),
                ["critical"] = crit.Count, ["calledPct"] = crit.Count == 0 ? null : Pct(crit.Count(t => calledIds.Contains(t.ResultId!)), crit.Count)
            };
        }
        var months = allOrders.Select(o => (o.Year, o.Month)).Distinct().OrderBy(x => x).ToList();
        var rows = months.Select(m => Row(MonthLabel(m.Year, m.Month), x => x == m)).ToList();
        return new ReportTable
        {
            Columns = new() { new("month", "Місяць"), new("orders", "Направлень", true), new("patients", "Пацієнтів", true), new("tests", "Показників", true), new("results", "З результатом", true), new("released", "Видано", true),
                new("citoPct", "Термінових, %", true), new("rejectedSamplesPct", "Відхилено проб, %", true), new("cancelledPct", "Скасовано направлень, %", true), new("tatP50", "Медіана виконання (планові), хв", true),
                new("inNormPct", "У нормативі, %", true), new("critical", "Критичних результатів", true), new("calledPct", "Критичних із повідомленням, %", true) },
            Rows = rows, TotalRow = Row("Разом", _ => true),
            Note = "Направлення без скасованих; відсотки скасування — від усіх направлень, відхилення проб — від усіх проб; норматив часу — з довідника послуги (для термінових — 60 хв)"
        };
    }
}
