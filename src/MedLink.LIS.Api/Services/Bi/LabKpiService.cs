// Дашборд «Показники лабораторії»: зведення наявних даних ЛІС за період і фільтрами (відділення, замовник, CITO).
// TAT за етапами й відділеннями, CITO у нормі, навантаження за годинами й аналізаторами, брак і повтори, автоверифікація,
// критичні значення й час повідомлення, структура замовлень, тенденції ВКЯ. Плитки — з дельтою до попереднього рівного періоду.
// Обсяг: усі підрахунки — агрегатами в SQL (GroupBy/Count/Min/Max); у пам'ять потрапляють лише проекції замовлень
// (по рядку на замовлення для медіан TAT) і згруповані лічильники, без сутностей тестів, результатів і пробірок.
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

/// <summary>Короткий кеш результатів KPI: ключ — організація, період і фільтри; запис діє TTL і не переживає перезапуск.</summary>
public sealed class KpiResultCache
{
    public const int DefaultSeconds = 60;
    private const int MaxEntries = 256;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Expires, Task<object> Value)> _items = new();
    private readonly Func<DateTime> _now;
    public KpiResultCache() : this(() => DateTime.UtcNow) { }
    public KpiResultCache(Func<DateTime> now) { _now = now; }

    public Task<object> GetOrAddAsync(string key, TimeSpan ttl, Func<Task<object>> factory)
    {
        if (ttl <= TimeSpan.Zero) return factory();
        var now = _now();
        if (_items.TryGetValue(key, out var hit) && hit.Expires > now && !hit.Value.IsFaulted && !hit.Value.IsCanceled) return hit.Value;
        if (_items.Count >= MaxEntries) foreach (var kv in _items.Where(kv => kv.Value.Expires <= now).ToList()) _items.TryRemove(kv.Key, out _);
        if (_items.Count >= MaxEntries) _items.Clear();
        var task = factory();
        _items[key] = (now + ttl, task);
        return task;
    }
}

public sealed class LabKpiService
{
    public const string OwnCustomer = "Власні відділення";
    public const string NoDepartment = "Не вказано";
    public const string ManualEntry = "Ручне введення";
    private const string PayerClinic = "CLINIC";
    private static readonly string[] Weekdays = { "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Нд" };
    private readonly LisDbContext _db;
    private readonly AnalyticsService _analytics;
    private readonly KpiResultCache _cache;
    private readonly IConfiguration _config;
    private readonly IServiceScopeFactory? _scopes;
    public LabKpiService(LisDbContext db, AnalyticsService analytics, KpiResultCache cache, IConfiguration config, IServiceScopeFactory? scopes = null)
    {
        _db = db; _analytics = analytics; _cache = cache; _config = config; _scopes = scopes;
    }

    private sealed record OrderRow(string Id, DateTime OrderedAt, bool Cito, string Department, string Customer, string Source, DateTime? ReleasedAt, TatBreakdown Tat, int Tests, int Samples, int RejectedSamples);

    private sealed record Period(DateTime From, DateTime To);

    /// <summary>Результати, згруповані за годиною введення (UTC) — для теплової карти й тижневої динаміки автоверифікації.</summary>
    private sealed record HourBucket(DateTime HourUtc, int Results, int Verified, int Auto);

    private sealed record AnalyzerBucket(string? AnalyzerId, int Results, int Verified, int Auto);

    private sealed record TestBucket(string TestCode, int Results, int Reruns);

    private sealed record RejectedSample(string OrderId, string? RejectReason, bool IsHemolyzed, bool IsClotted, bool IsInsufficientVolume);

    private sealed class Data
    {
        public List<OrderRow> Orders { get; init; } = new();
        public List<AnalyzerBucket> ByAnalyzer { get; init; } = new();
        public List<HourBucket> ByHour { get; init; } = new();
        public List<TestBucket> ByTest { get; init; } = new();
        public List<(string? Reason, int Count)> BlockReasons { get; init; } = new();
        public List<RejectedSample> Rejected { get; init; } = new();
        public int Results => ByAnalyzer.Sum(a => a.Results);
        public int Verified => ByAnalyzer.Sum(a => a.Verified);
        public int Auto => ByAnalyzer.Sum(a => a.Auto);
        public int? SamplesOverride { get; init; }
        public int? RejectedOverride { get; init; }
        public int Samples => SamplesOverride ?? Orders.Sum(o => o.Samples);
        public int RejectedSamples => RejectedOverride ?? Orders.Sum(o => o.RejectedSamples);
    }

    private static Period Normalize(KpiQuery q)
    {
        var to = q.To ?? DateTime.UtcNow;
        if (q.To.HasValue && to.TimeOfDay == TimeSpan.Zero) to = to.Date.AddDays(1).AddTicks(-1);
        var from = q.From ?? to.Date.AddDays(-29);
        if (to < from) throw ValidationException.Field("to", "Кінець періоду раніше початку");
        return new Period(from, to);
    }

    private static string CustomerOf(string? referrer, string? payerName, string? payerKind) =>
        !string.IsNullOrWhiteSpace(referrer) ? referrer!.Trim() : payerKind == PayerClinic && payerName != null ? payerName : OwnCustomer;

    private static string DepartmentOf(string? requesting, string? division) =>
        !string.IsNullOrWhiteSpace(requesting) ? requesting! : division ?? NoDepartment;

    /// <summary>Замовлення періоду з фільтрами — запит без виконання; фільтр замовника перекладено в SQL.</summary>
    private IQueryable<LabOrder> OrdersQuery(Period p, KpiQuery q, bool withDimensionFilters = true)
    {
        var query = _db.Orders.AsNoTracking().Where(o => o.LabDepartment == null && o.OrderDatetime >= p.From && o.OrderDatetime <= p.To && o.Status != OrderStatuses.Cancelled);
        if (q.CitoOnly) query = query.Where(o => o.IsUrgentCito);
        if (!withDimensionFilters) return query;
        if (!string.IsNullOrWhiteSpace(q.Department)) { var d = q.Department.Trim(); query = query.Where(o => o.RequestingDepartmentName == d || (o.RequestingDepartmentName == null && o.Department!.Name == d)); }
        if (!string.IsNullOrWhiteSpace(q.Customer))
        {
            var c = q.Customer.Trim();
            if (c == "own" || string.Equals(c, OwnCustomer, StringComparison.OrdinalIgnoreCase))
                query = query.Where(o => (o.ReferrerOrganizationName == null || o.ReferrerOrganizationName.Trim() == "")
                                         && !(o.Payer != null && o.Payer.Kind == PayerClinic && o.Payer.Name != null));
            else
            {
                var lc = c.ToLower();
                query = query.Where(o => (o.ReferrerOrganizationName != null && o.ReferrerOrganizationName.Trim() != ""
                                          && (o.ReferrerOrganizationName.Trim() == c || o.ReferrerOrganizationName.Trim().ToLower() == lc))
                                         || ((o.ReferrerOrganizationName == null || o.ReferrerOrganizationName.Trim() == "")
                                             && o.Payer != null && o.Payer.Kind == PayerClinic && o.Payer.Name != null && (o.Payer.Name == c || o.Payer.Name.ToLower() == lc)));
            }
        }
        return query;
    }

    private async Task<Data> CollectAsync(Period p, KpiQuery q, bool details)
    {
        var orderQ = OrdersQuery(p, q);
        var raw = await orderQ.Select(o => new
        {
            o.Id, o.OrderDatetime, o.IsUrgentCito, o.RequestingDepartmentName, DivisionName = o.Department != null ? o.Department.Name : null, o.ReferrerOrganizationName, o.ReferralType, o.ReferralContext,
            PayerName = o.Payer != null ? o.Payer.Name : null, PayerKind = o.Payer != null ? o.Payer.Kind : null, o.ReleasedAt
        }).ToListAsync();
        // ідентифікатори — списком-параметром (= ANY): підзапит IN (SELECT …) із з'єднаннями на PostgreSQL дає хвилини
        var ids = raw.Select(o => o.Id).ToList();
        if (!details) return await CollectPreviousAsync(raw.Select(o => new OrderHead(o.Id, o.OrderDatetime, o.IsUrgentCito, o.RequestingDepartmentName, o.DivisionName,
            o.ReferrerOrganizationName, o.ReferralType, o.ReferralContext, o.PayerName, o.PayerKind, o.ReleasedAt)).ToList());
        var tatIds = ids;

        // Показники замовлень — агрегатами в SQL (FR-PERF-026); раніше в пам'ять читався кожен показник періоду (≈120 тис. рядків за місяць).
        // Один прохід «показник ↔ результат», згрупований за замовленням × приладом × годиною введення (≈36 тис. рядків за місяць на даних ХОКЛ):
        // з нього — і рядок замовлення (кількість показників, останнє введення й верифікація), і лічильники за приладом і годиною.
        // Лічильники за показником і причиною ручної верифікації — окремим агрегатом, паралельно у власній області (окреме з'єднання).
        var perTestLater = StartIsolated(s => s.ResultsByTestQuery(tatIds).ToListAsync());
        var cells = await OrderAnalyzerHourQuery(tatIds).ToListAsync();
        var testAgg = cells.GroupBy(x => x.OrderId)
            .ToDictionary(g => g.Key, g => new OrderStats(g.Sum(x => x.Tests), g.Max(x => x.ResultedAt), g.Max(x => x.VerifiedAt)));
        // по рядку на замовлення: перший забір і прийом, кількість пробірок і бракованих
        var sampleAgg = (await _db.Samples.AsNoTracking().Where(s => tatIds.Contains(s.OrderId))
                .GroupBy(s => s.OrderId)
                .Select(g => new { OrderId = g.Key, CollectedAt = g.Min(s => s.CollectedAt), ReceivedAt = g.Min(s => s.ReceivedAt), Samples = g.Count(), Rejected = g.Count(s => s.Status == SampleStatuses.Rejected) })
                .ToListAsync())
            .ToDictionary(x => x.OrderId);

        var noTests = new OrderStats(0, null, null);
        var orders = raw.Select(o =>
        {
            sampleAgg.TryGetValue(o.Id, out var sa);
            return ToRow(new OrderHead(o.Id, o.OrderDatetime, o.IsUrgentCito, o.RequestingDepartmentName, o.DivisionName, o.ReferrerOrganizationName, o.ReferralType, o.ReferralContext, o.PayerName, o.PayerKind, o.ReleasedAt),
                testAgg.GetValueOrDefault(o.Id) ?? noTests, new SampleStats(sa?.CollectedAt, sa?.ReceivedAt, sa?.Samples ?? 0, sa?.Rejected ?? 0));
        }).ToList();

        // результати: лічильники за приладом, годиною й показником
        var perHour = cells.Where(x => x.Results > 0).GroupBy(x => new { x.AnalyzerId, Date = x.Date!.Value, Hour = x.Hour!.Value })
            .Select(g => new { g.Key.AnalyzerId, g.Key.Date, g.Key.Hour, Results = g.Sum(x => x.Results), Verified = g.Sum(x => x.Verified), Auto = g.Sum(x => x.Auto) }).ToList();
        var byAnalyzer = perHour.GroupBy(x => x.AnalyzerId).Select(g => new AnalyzerBucket(g.Key, g.Sum(x => x.Results), g.Sum(x => x.Verified), g.Sum(x => x.Auto))).ToList();
        var byHour = perHour.GroupBy(x => (x.Date, x.Hour))
            .Select(g => new HourBucket(DateTime.SpecifyKind(g.Key.Date, DateTimeKind.Utc).AddHours(g.Key.Hour), g.Sum(x => x.Results), g.Sum(x => x.Verified), g.Sum(x => x.Auto))).ToList();
        var rejected = (await _db.Samples.AsNoTracking().Where(s => ids.Contains(s.OrderId) && s.Status == SampleStatuses.Rejected)
                .Select(s => new { s.OrderId, s.RejectReason, s.IsHemolyzed, s.IsClotted, s.IsInsufficientVolume }).ToListAsync())
            .Select(s => new RejectedSample(s.OrderId, s.RejectReason, s.IsHemolyzed, s.IsClotted, s.IsInsufficientVolume)).ToList();
        var perTest = await perTestLater();
        var byTest = perTest.GroupBy(x => x.TestCode).Select(g => new TestBucket(g.Key, g.Sum(x => x.Results), g.Sum(x => x.Reruns))).ToList();
        var blockReasons = perTest.Where(x => x.Manual > 0).GroupBy(x => x.Reason).Select(g => (g.Key, g.Sum(x => x.Manual))).ToList();
        return new Data { Orders = orders, ByAnalyzer = byAnalyzer, ByHour = byHour, ByTest = byTest, BlockReasons = blockReasons, Rejected = rejected };
    }

    /// <summary>Клітинка «замовлення × прилад × година введення»: показників (з результатом і без), результатів, верифікованих, автоматично верифікованих, останнє введення й верифікація.
    /// Показники без результату — у клітинці з порожніми приладом і годиною.</summary>
    internal sealed class OrderAnalyzerHourAgg
    {
        public string OrderId { get; init; } = ""; public string? AnalyzerId { get; init; } public DateTime? Date { get; init; } public int? Hour { get; init; }
        public int Tests { get; init; } public int Results { get; init; } public int Verified { get; init; } public int Auto { get; init; } public DateTime? ResultedAt { get; init; } public DateTime? VerifiedAt { get; init; }
    }
    internal sealed class TestReasonAgg { public string TestCode { get; init; } = ""; public string? Reason { get; init; } public int Results { get; init; } public int Reruns { get; init; } public int Manual { get; init; } }

    internal IQueryable<OrderAnalyzerHourAgg> OrderAnalyzerHourQuery(List<string> orderIds) =>
        (from t in _db.OrderTests.AsNoTracking()
         where orderIds.Contains(t.OrderId)
         join r0 in _db.Results.AsNoTracking() on t.Id equals r0.OrderTestId into rj
         from r in rj.DefaultIfEmpty()
         select new
         {
             t.OrderId, AnalyzerId = r != null ? r.AnalyzerId : null, Date = r != null ? (DateTime?)r.EnteredAt.Date : null, Hour = r != null ? (int?)r.EnteredAt.Hour : null,
             HasResult = r != null, EnteredAt = r != null ? (DateTime?)r.EnteredAt : null, VerifiedAt = r != null ? r.VerifiedAt : null,
             Verified = r != null && (r.VerifiedAt != null || r.IsAutoVerified), Auto = r != null && r.IsAutoVerified
         })
        .GroupBy(x => new { x.OrderId, x.AnalyzerId, x.Date, x.Hour })
        .Select(g => new OrderAnalyzerHourAgg
        {
            OrderId = g.Key.OrderId, AnalyzerId = g.Key.AnalyzerId, Date = g.Key.Date, Hour = g.Key.Hour, Tests = g.Count(), Results = g.Count(x => x.HasResult),
            Verified = g.Count(x => x.Verified), Auto = g.Count(x => x.Auto), ResultedAt = g.Max(x => x.EnteredAt), VerifiedAt = g.Max(x => x.VerifiedAt)
        });

    /// <summary>Робота в окремій області DI (власне з'єднання й транзакція організації) — паралельно з основним контекстом запиту.
    /// Без фабрики областей (модульні тести) — послідовно на основному контексті під час виклику результату.</summary>
    private Func<Task<T>> StartIsolated<T>(Func<LabKpiService, Task<T>> work)
    {
        if (_scopes == null) return () => work(this);
        var task = RunIsolatedAsync(work);
        return () => task;
    }

    private async Task<T> RunIsolatedAsync<T>(Func<LabKpiService, Task<T>> work)
    {
        await using var scope = _scopes!.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var svc = scope.ServiceProvider.GetRequiredService<LabKpiService>();
        return await db.RunInTenantAsync(() => work(svc));
    }

    /// <summary>Результати за показником і причиною ручної верифікації: усього, повторів, верифіковано вручну.</summary>
    internal IQueryable<TestReasonAgg> ResultsByTestQuery(List<string> orderIds) =>
        (from t in _db.OrderTests.AsNoTracking()
         where orderIds.Contains(t.OrderId)
         join r in _db.Results.AsNoTracking() on t.Id equals r.OrderTestId
         select new { t.TestCode, t.RerunCount, Reason = r.AutoVerifyBlockReason, Manual = r.VerifiedAt != null && !r.IsAutoVerified })
        .GroupBy(x => new { x.TestCode, x.Reason })
        .Select(g => new TestReasonAgg { TestCode = g.Key.TestCode, Reason = g.Key.Reason, Results = g.Count(), Reruns = g.Sum(x => x.RerunCount), Manual = g.Count(x => x.Manual) });

    private sealed record OrderHead(string Id, DateTime OrderedAt, bool Cito, string? RequestingDepartmentName, string? DivisionName, string? ReferrerOrganizationName,
        string? ReferralType, string? ReferralContext, string? PayerName, string? PayerKind, DateTime? ReleasedAt);

    private sealed record OrderStats(int Tests, DateTime? ResultedAt, DateTime? VerifiedAt);

    private sealed record SampleStats(DateTime? CollectedAt, DateTime? ReceivedAt, int Samples, int Rejected);

    private static OrderRow ToRow(OrderHead o, OrderStats t, SampleStats s)
    {
        var tat = TatCalculator.Compute(new TatTimestamps
        {
            OrderedAt = o.OrderedAt, CollectedAt = s.CollectedAt, ReceivedAt = s.ReceivedAt, ResultedAt = t.ResultedAt, VerifiedAt = t.VerifiedAt, ReleasedAt = o.ReleasedAt
        });
        var source = ReferralSources.Of(new LabOrder { ReferralType = o.ReferralType, ReferralContext = o.ReferralContext });
        return new OrderRow(o.Id, o.OrderedAt, o.Cito, DepartmentOf(o.RequestingDepartmentName, o.DivisionName), CustomerOf(o.ReferrerOrganizationName, o.PayerName, o.PayerKind),
            source, o.ReleasedAt, tat, t.Tests, s.Samples, s.Rejected);
    }

    /// <summary>
    /// Попередній період (дельти плиток): один прохід тест↔результат і один прохід пробірок, згруповані за приладом і CITO-замовленням
    /// (раніше — окремі з'єднання для часу CITO і для підсумків за приладом, кожне з повним переглядом таблиць). Точність та сама: ті самі рядки, інше групування.
    /// </summary>
    private async Task<Data> CollectPreviousAsync(List<OrderHead> heads)
    {
        var ids = heads.Select(o => o.Id).ToList();
        var citoIds = heads.Where(o => o.Cito).Select(o => o.Id).ToList();
        var groups = await (from t in _db.OrderTests.AsNoTracking()
                            where ids.Contains(t.OrderId)
                            join r in _db.Results.AsNoTracking() on t.Id equals r.OrderTestId into rj
                            from r in rj.DefaultIfEmpty()
                            group new
                            {
                                HasResult = r != null ? 1 : 0, Verified = r != null && (r.VerifiedAt != null || r.IsAutoVerified) ? 1 : 0, Auto = r != null && r.IsAutoVerified ? 1 : 0,
                                EnteredAt = r != null ? (DateTime?)r.EnteredAt : null, VerifiedAt = r != null ? r.VerifiedAt : null
                            } by new { CitoOrderId = citoIds.Contains(t.OrderId) ? t.OrderId : null, AnalyzerId = r != null ? r.AnalyzerId : null } into g
                            select new
                            {
                                g.Key.CitoOrderId, g.Key.AnalyzerId, Tests = g.Count(), Results = g.Sum(x => x.HasResult), Verified = g.Sum(x => x.Verified), Auto = g.Sum(x => x.Auto),
                                ResultedAt = g.Max(x => x.EnteredAt), VerifiedAt = g.Max(x => x.VerifiedAt)
                            }).ToListAsync();
        var byAnalyzer = groups.GroupBy(x => x.AnalyzerId).Select(g => new AnalyzerBucket(g.Key, g.Sum(x => x.Results), g.Sum(x => x.Verified), g.Sum(x => x.Auto)))
            .Where(b => b.Results > 0).ToList();
        var citoTests = groups.Where(x => x.CitoOrderId != null).GroupBy(x => x.CitoOrderId!)
            .ToDictionary(g => g.Key, g => new OrderStats(g.Sum(x => x.Tests), g.Max(x => x.ResultedAt), g.Max(x => x.VerifiedAt)));
        var samples = await _db.Samples.AsNoTracking().Where(s => ids.Contains(s.OrderId))
            .GroupBy(s => citoIds.Contains(s.OrderId) ? s.OrderId : null)
            .Select(g => new { CitoOrderId = g.Key, CollectedAt = g.Min(s => s.CollectedAt), ReceivedAt = g.Min(s => s.ReceivedAt), Samples = g.Count(), Rejected = g.Count(s => s.Status == SampleStatuses.Rejected) })
            .ToListAsync();
        var citoSamples = samples.Where(x => x.CitoOrderId != null).ToDictionary(x => x.CitoOrderId!, x => new SampleStats(x.CollectedAt, x.ReceivedAt, x.Samples, x.Rejected));
        var noTests = new OrderStats(0, null, null);
        var noSamples = new SampleStats(null, null, 0, 0);
        var orders = heads.Select(o => ToRow(o, citoTests.GetValueOrDefault(o.Id) ?? noTests, citoSamples.GetValueOrDefault(o.Id) ?? noSamples)).ToList();
        return new Data { Orders = orders, ByAnalyzer = byAnalyzer, SamplesOverride = samples.Sum(x => x.Samples), RejectedOverride = samples.Sum(x => x.Rejected) };
    }

    private sealed record Tiles(double? CitoInNormPct, double? CitoMedianMin, double? AutoVerifiedPct, double? RejectedPct, double? CriticalNotifyMedianMin, int Tests, int Orders);

    private static Tiles TilesOf(Data d, List<CritRow> crit)
    {
        var cito = d.Orders.Where(o => o.Cito).Select(o => o.Tat.TotalMinutes).ToList();
        return new Tiles(KpiMath.InNormPct(cito, AnalyticsService.CitoSlaMinutes), KpiMath.Median(cito.Where(x => x.HasValue).Select(x => x!.Value)),
            KpiMath.Pct(d.Auto, d.Verified), KpiMath.Pct(d.RejectedSamples, d.Samples),
            KpiMath.Median(crit.Where(c => c.NotifyMin.HasValue).Select(c => c.NotifyMin!.Value)), d.Results, d.Orders.Count);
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

    /// <summary>Зведення показників; результат кешується на Lab:Kpi:CacheSeconds (типово 60 с) за організацією, періодом і фільтрами — без зміни точності (час життя запису обмежений).</summary>
    public Task<object> KpiAsync(KpiQuery q)
    {
        var seconds = _config.GetValue<int?>("Lab:Kpi:CacheSeconds") ?? KpiResultCache.DefaultSeconds;
        // підрозділи доступу співробітника — частина ключа: обмежений підрозділами користувач не отримує зведення, порахованого для всієї лабораторії
        var depts = _db.AllowedDepartmentIds is { } allowed ? string.Join(",", allowed.OrderBy(x => x, StringComparer.Ordinal)) : "*";
        var key = $"{_db.CurrentTenantId}|{depts}|{q.From:O}|{q.To:O}|{q.Department}|{q.Customer}|{q.CitoOnly}";
        return _cache.GetOrAddAsync(key, TimeSpan.FromSeconds(seconds), () => ComputeKpiAsync(q));
    }

    private async Task<object> ComputeKpiAsync(KpiQuery q)
    {
        var p = Normalize(q);
        var span = p.To - p.From;
        var prev = new Period(p.From - span - TimeSpan.FromTicks(1), p.From.AddTicks(-1));
        var zone = LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());
        // попередній період (дельти плиток) — паралельно, у власній області (FR-PERF-026)
        var prevLater = StartIsolated(s => s.CollectAsync(prev, q, false));
        var data = await CollectAsync(p, q, true);
        var pData = await prevLater();
        var orders = data.Orders;
        var orderById = orders.ToDictionary(o => o.Id);
        var crit = await CriticalAsync(p, orderById.Keys.ToHashSet());
        var tiles = TilesOf(data, crit);
        var prevTiles = TilesOf(pData, await CriticalAsync(prev, pData.Orders.Select(o => o.Id).ToHashSet()));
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
        var heat = new int[7, 24];
        foreach (var b in data.ByHour)
        {
            var l = b.HourUtc.ToLab(zone);
            heat[((int)l.DayOfWeek + 6) % 7, l.Hour] += b.Results;
        }
        var analyzerNames = await _db.Analyzers.AsNoTracking().Select(a => new { a.Id, a.Name }).ToDictionaryAsync(a => a.Id, a => a.Name);
        string AnalyzerName(string? id) => id != null && analyzerNames.TryGetValue(id, out var n) ? n : ManualEntry;
        var analyzers = data.ByAnalyzer.GroupBy(a => AnalyzerName(a.AnalyzerId))
            .Select(g => new { Name = g.Key, Results = g.Sum(a => a.Results), Verified = g.Sum(a => a.Verified), Auto = g.Sum(a => a.Auto) }).ToList();
        var days = Math.Max(1, (int)Math.Ceiling((p.To - p.From).TotalDays));
        var byAnalyzer = analyzers.Where(a => a.Results > 0)
            .Select(a => new { analyzer = a.Name, tests = a.Results, perDay = Math.Round(a.Results / (double)days, 1) }).OrderByDescending(x => x.tests).ThenBy(x => x.analyzer, StringComparer.Ordinal).ToList();

        // брак і повтори
        string DeptOf(string orderId) => orderById.TryGetValue(orderId, out var o) ? o.Department : NoDepartment;
        static string ReasonOf(RejectedSample s) => !string.IsNullOrWhiteSpace(s.RejectReason) ? s.RejectReason!.Trim() : s.IsHemolyzed ? "Гемоліз" : s.IsClotted ? "Згусток" : s.IsInsufficientVolume ? "Недостатній об'єм" : "Інше";
        var rejectedByDept = data.Rejected.ToLookup(s => DeptOf(s.OrderId));
        var rejectByDept = orders.Where(o => o.Samples > 0).GroupBy(o => o.Department).Select(g =>
        {
            var total = g.Sum(o => o.Samples);
            var rej = g.Sum(o => o.RejectedSamples);
            return new { department = g.Key, samples = total, rejected = rej, pct = KpiMath.Pct(rej, total), topReason = rejectedByDept[g.Key].GroupBy(ReasonOf).OrderByDescending(x => x.Count()).Select(x => x.Key).FirstOrDefault() };
        }).OrderByDescending(x => x.pct ?? 0).ToList();
        var reasons = data.Rejected.GroupBy(ReasonOf).Select(g => new { reason = g.Key, count = g.Count() }).OrderByDescending(x => x.count).ToList();
        var withResult = data.Results;
        var reruns = data.ByTest.Sum(t => t.Reruns);
        var rerunByTest = data.ByTest.Select(t => new { testCode = t.TestCode, tests = t.Results, reruns = t.Reruns, pct = KpiMath.Pct(t.Reruns, t.Results) })
            .Where(x => x.reruns > 0).OrderByDescending(x => x.reruns).ThenBy(x => x.testCode, StringComparer.Ordinal).Take(10).ToList();

        // автоверифікація
        var avTrend = data.ByHour.Where(b => b.Verified > 0).GroupBy(b => WeekStart(b.HourUtc.ToLab(zone))).OrderBy(g => g.Key)
            .Select(g => new { week = g.Key.ToString("yyyy-MM-dd"), verified = g.Sum(b => b.Verified), auto = g.Sum(b => b.Auto), pct = KpiMath.Pct(g.Sum(b => b.Auto), g.Sum(b => b.Verified)) }).ToList();
        var avByAnalyzer = analyzers.Where(a => a.Verified > 0)
            .Select(a => new { analyzer = a.Name, verified = a.Verified, pct = KpiMath.Pct(a.Auto, a.Verified) }).OrderByDescending(x => x.verified).ThenBy(x => x.analyzer, StringComparer.Ordinal).ToList();
        var blockReasons = data.BlockReasons.GroupBy(r => string.IsNullOrWhiteSpace(r.Reason) ? "Ручна верифікація за правилом показника" : BlockReason(r.Reason!))
            .Select(g => new { reason = g.Key, count = g.Sum(r => r.Count) }).OrderByDescending(x => x.count).ThenBy(x => x.reason, StringComparer.Ordinal).Take(8).ToList();

        // критичні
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

        // параметри фільтрів — з усіх замовлень періоду без фільтрів відділення/замовника (лише різні значення, у SQL)
        List<string> departments, customers;
        if (string.IsNullOrWhiteSpace(q.Department) && string.IsNullOrWhiteSpace(q.Customer))
        {
            departments = orders.Select(o => o.Department).Distinct().ToList();
            customers = orders.Select(o => o.Customer).Distinct().ToList();
        }
        else
        {
            var dims = await OrdersQuery(p, q, false).Select(o => new
            {
                o.RequestingDepartmentName, DivisionName = o.Department != null ? o.Department.Name : null, o.ReferrerOrganizationName,
                PayerName = o.Payer != null ? o.Payer.Name : null, PayerKind = o.Payer != null ? o.Payer.Kind : null
            }).Distinct().ToListAsync();
            departments = dims.Select(o => DepartmentOf(o.RequestingDepartmentName, o.DivisionName)).Distinct().ToList();
            customers = dims.Select(o => CustomerOf(o.ReferrerOrganizationName, o.PayerName, o.PayerKind)).Distinct().ToList();
        }
        var samplesTotal = data.Samples;
        var rejectedTotal = data.RejectedSamples;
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
            rejections = new { samples = samplesTotal, rejected = rejectedTotal, pct = KpiMath.Pct(rejectedTotal, samplesTotal), byDepartment = rejectByDept, reasons, reruns = new { tests = withResult, reruns, pct = KpiMath.Pct(reruns, withResult), byTest = rerunByTest } },
            autoVerification = new { verified = data.Verified, auto = data.Auto, pct = tiles.AutoVerifiedPct, trend = avTrend, byAnalyzer = avByAnalyzer, blockReasons },
            critical = new { count = crit.Count, notified = notifyVals.Count, medianMin = KpiMath.Median(notifyVals), p90Min = KpiMath.P90(notifyVals), within30Pct = KpiMath.Pct(notifyVals.Count(v => v <= 30), crit.Count), histogram, byDepartment = critByDept },
            orders = new { byDepartment = ordersByDept, byCustomer = ordersByCustomer, bySource = ordersBySource },
            qc = new { runs = qc.Count, rejections = qc.Count(r => r.IsRejection), warnings = qc.Count(r => r.IsWarning), rejectionPct = KpiMath.Pct(qc.Count(r => r.IsRejection), qc.Count), lockouts = lockouts.Count, trend = qcTrend, byAnalyzer = qcByAnalyzer },
            filters = new
            {
                departments = departments.OrderBy(x => x).ToList(),
                customers = customers.OrderBy(x => x == OwnCustomer ? "" : x).ToList()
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
