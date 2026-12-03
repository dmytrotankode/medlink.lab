// Порівняння показників за роками з денних агрегатів lab_kpi_daily (T-461): форма відповіді трьох режимів, збіг агрегатів з оперативними даними,
// ідемпотентність перебудови й сідера, сезонність і динаміка демо-історії ХОКЛ, швидкість відповіді.
using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Bi;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

/// <summary>ХОКЛ із короткою сирою історією (10 діб) і трьома роками добових агрегатів.</summary>
public sealed class HoklKpiApiFactory : HoklApiFactory
{
    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => base.ExtraSettings
        .Where(kv => kv.Key is not ("Lab:Hokl:Days" or "Lab:Hokl:OrdersPerDay" or "Lab:Hokl:KpiYears"))
        .Concat(new Dictionary<string, string?> { ["Lab:Hokl:Days"] = "10", ["Lab:Hokl:OrdersPerDay"] = "150", ["Lab:Hokl:KpiYears"] = "3" });
}

[CollectionDefinition("hokl-kpi")]
public class HoklKpiCollection : ICollectionFixture<HoklKpiApiFactory> { }

[Collection("hokl-kpi")]
public class KpiTrendsApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly HoklKpiApiFactory _f;
    public KpiTrendsApiTests(HoklKpiApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private async Task<JsonNode> TrendsAsync(string mode, string key = "admin", string? from = null)
    {
        var to = DateTime.UtcNow.ToLab(LabClock.Zone(null)).Date; // доба лабораторії, а не UTC
        var c = await _f.HoklAsync(key);
        return await Json(await c.GetAsync($"{Base}/analytics/kpi/trends?mode={mode}&from={from ?? to.AddDays(-9).ToString("yyyy-MM-dd")}&to={to:yyyy-MM-dd}"));
    }

    [Fact]
    public async Task Rights_required_and_three_modes_return_expected_series()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await (await _f.HoklAsync("registrar")).GetAsync($"{Base}/analytics/kpi/trends")).StatusCode);
        foreach (var (mode, years, baselines) in new[] { ("prev", 1, 1), ("year", 2, 1), ("years3", 3, 2) })
        {
            var t = await TrendsAsync(mode);
            Assert.Equal(mode, t["mode"]!.GetValue<string>());
            Assert.Equal(years, t["monthly"]!.AsArray().Count);
            Assert.All(t["monthly"]!.AsArray(), s => Assert.Equal(12, s!["points"]!.AsArray().Count));
            Assert.Equal(baselines, t["baselines"]!.AsArray().Count);
            Assert.Equal(baselines + 1, t["tiles"]!.AsArray().Count);
            Assert.Equal(years, t["antibiogram"]!["years"]!.AsArray().Count);
            Assert.Equal(5, t["funnel"]!.AsArray().Count);
            Assert.Equal(KpiMetrics.HistBuckets, t["tatHistogram"]!["buckets"]!.AsArray().Count);
        }
    }

    [Fact]
    public async Task Aggregates_match_operational_data_and_rebuild_is_idempotent()
    {
        var zone = LabClock.Zone(null);
        var from = DateTime.UtcNow.AddDays(-9).ToLab(zone).Date;
        var to = DateTime.UtcNow.ToLab(zone).Date;
        var counts = await _f.InHoklAsync(async (sp, db) =>
        {
            var svc = sp.GetRequiredService<KpiDailyService>();
            await svc.RebuildAsync(from, to);
            var first = await db.KpiDaily.AsNoTracking().CountAsync(k => k.Day >= from);
            await svc.RebuildAsync(from, to);
            var second = await db.KpiDaily.AsNoTracking().CountAsync(k => k.Day >= from);
            var live = db.Orders.AsNoTracking().Where(o => o.LabDepartment == null && o.Status != OrderStatuses.Cancelled);
            var raw = await live.CountAsync();
            var cito = await live.CountAsync(o => o.IsUrgentCito);
            var released = await live.CountAsync(o => o.ReleasedAt != null);
            var samples = await db.Samples.AsNoTracking().CountAsync(s => s.Order!.LabDepartment == null && s.Order.Status != OrderStatuses.Cancelled);
            var rejected = await db.Samples.AsNoTracking().CountAsync(s => s.Order!.LabDepartment == null && s.Order.Status != OrderStatuses.Cancelled && s.Status == SampleStatuses.Rejected);
            var agg = await db.KpiDaily.AsNoTracking().Where(k => k.Day >= from).GroupBy(k => k.Metric).Select(g => new { g.Key, Cnt = g.Sum(k => k.Cnt) }).ToDictionaryAsync(x => x.Key, x => x.Cnt);
            var ordCito = await db.KpiDaily.AsNoTracking().Where(k => k.Day >= from && k.Metric == KpiMetrics.Orders && k.Dim2 == "1").SumAsync(k => k.Cnt);
            var hist = await db.KpiDaily.AsNoTracking().Where(k => k.Day >= from && k.Metric == KpiMetrics.Hist).SumAsync(k => k.Cnt);
            return (first, second, raw, cito, released, samples, rejected, agg, ordCito, hist);
        });
        Assert.Equal(counts.first, counts.second);
        Assert.True(counts.raw > 500);
        Assert.Equal(counts.raw, counts.agg[KpiMetrics.Orders]);
        Assert.Equal(counts.cito, counts.ordCito);
        Assert.Equal(counts.samples, counts.agg[KpiMetrics.Samples]);
        Assert.Equal(counts.rejected, counts.agg.GetValueOrDefault(KpiMetrics.Reject));
        Assert.Equal(counts.agg[KpiMetrics.Tat], counts.hist);

        var t = await TrendsAsync("prev", from: from.ToString("yyyy-MM-dd"));
        Assert.Equal(counts.raw, t["tiles"]![0]!["orders"]!.GetValue<int>());
        var funnel = t["funnel"]!.AsArray();
        Assert.Equal(counts.raw, funnel[0]!["count"]!.GetValue<int>());
        Assert.Equal(counts.released, funnel[4]!["count"]!.GetValue<int>());
    }

    [Fact]
    public async Task Seeder_is_idempotent_for_kpi_history_and_keeps_raw_days()
    {
        var before = await _f.InHoklAsync((_, db) => db.KpiDaily.AsNoTracking().CountAsync());
        Assert.True(before > 50_000, "агрегати за три роки");
        var after = await _f.InHoklAsync(async (sp, db) =>
        {
            await sp.GetRequiredService<HoklDemoSeeder>().SeedAsync();
            return await db.KpiDaily.AsNoTracking().CountAsync();
        });
        Assert.Equal(before, after);
        // сирі доби не перетираються синтетикою
        var firstRaw = await _f.InHoklAsync((_, db) => db.Orders.AsNoTracking().MinAsync(o => o.OrderDatetime));
        var rawDayRows = await _f.InHoklAsync((_, db) => db.KpiDaily.AsNoTracking().CountAsync(k => k.Day > firstRaw.Date.AddDays(1) && k.Metric == KpiMetrics.Orders));
        Assert.True(rawDayRows > 0);
    }

    [Fact]
    public async Task Demo_history_has_winter_peak_growth_and_faster_turnaround()
    {
        var t = await TrendsAsync("years3");
        var monthly = t["monthly"]!.AsArray();
        foreach (var series in monthly)
            Assert.All(series!["points"]!.AsArray(), p => Assert.True(p!["days"]!.GetValue<int>() > 0));
        double Avg(JsonNode series, string field) => series["points"]!.AsArray().Select(p => p![field]).Where(v => v != null).Average(v => v!.GetValue<double>());
        var thisYear = monthly[0]!;
        var older = monthly[2]!;
        // навантаження зростає, час виконання скорочується, частка CITO в нормі зростає
        Assert.True(Avg(thisYear, "testsPerDay") > Avg(older, "testsPerDay") * 1.1);
        Assert.True(Avg(thisYear, "avgTatMin") < Avg(older, "avgTatMin"));
        Assert.True(Avg(thisYear, "citoInNormPct") > Avg(older, "citoInNormPct"));
        // зимовий пік респіраторних: найбільш навантажений місяць позаминулого року — зима
        var peak = older["points"]!.AsArray().OrderByDescending(p => p!["testsPerDay"]!.GetValue<double>()).First()!["month"]!.GetValue<string>();
        Assert.Contains(int.Parse(peak[5..]), new[] { 12, 1, 2, 3 });
        Assert.True(t["coverage"]!["from"]!.GetValue<DateTime>() <= DateTime.UtcNow.Date.AddYears(-3).AddDays(40));
    }

    [Fact]
    public async Task Charts_payload_is_consistent_and_answers_fast()
    {
        await TrendsAsync("years3"); // прогрів
        var sw = Stopwatch.StartNew();
        var t = await TrendsAsync("years3", from: DateTime.UtcNow.AddDays(-89).ToString("yyyy-MM-dd"));
        sw.Stop();
        Assert.True(sw.ElapsedMilliseconds < 1500, $"відповідь {sw.ElapsedMilliseconds} мс");

        var rejects = t["pareto"]!["rejects"]!.AsArray();
        Assert.NotEmpty(rejects);
        for (var i = 1; i < rejects.Count; i++)
        {
            Assert.True(rejects[i]!["count"]!.GetValue<int>() <= rejects[i - 1]!["count"]!.GetValue<int>());
            Assert.True(rejects[i]!["cumPct"]!.GetValue<double>() >= rejects[i - 1]!["cumPct"]!.GetValue<double>());
        }
        Assert.True(rejects[^1]!["cumPct"]!.GetValue<double>() <= 100.01);

        var h = t["tatHistogram"]!;
        Assert.True(h["p90Cito"]!.GetValue<double>() > h["p50Cito"]!.GetValue<double>());
        Assert.Equal(45, h["citoNormMin"]!.GetValue<int>());
        var counts = t["funnel"]!.AsArray().Select(s => s!["count"]!.GetValue<int>()).ToList();
        for (var i = 1; i < counts.Count; i++) Assert.True(counts[i] <= counts[i - 1]);
        Assert.NotNull(t["funnel"]![1]!["avgMinFromPrevious"]);

        var weekly = t["weekly"]!.AsArray();
        Assert.NotEmpty(weekly);
        var tests = weekly.Select(w => w!["tests"]!.GetValue<double>()).ToList();
        Assert.All(weekly, w => Assert.InRange(w!["movingAvg"]!.GetValue<double>(), tests.Min(), tests.Max()));
        var rows = t["antibiogram"]!["rows"]!.AsArray();
        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.Equal(3, r!["byYear"]!.AsArray().Count));
        Assert.Contains(rows, r => r!["byYear"]!.AsArray().All(y => y!["sPct"] != null));

        var econ = t["economics"]!["rows"]!.AsArray();
        Assert.NotEmpty(econ);
        Assert.Equal(3, t["economics"]!["windows"]!.AsArray().Count);
    }

    [Fact]
    public void Histogram_percentile_interpolates_inside_bucket()
    {
        var counts = new double[KpiMetrics.HistBuckets];
        counts[0] = 50; counts[1] = 50; // 0–15 хв: 50, 15–30 хв: 50
        Assert.Equal(15.0, KpiDailyService.HistPercentile(counts, 0.5));
        Assert.Equal(27.0, KpiDailyService.HistPercentile(counts, 0.9));
        Assert.Null(KpiDailyService.HistPercentile(new double[KpiMetrics.HistBuckets], 0.9));
    }
}
