// Продуктивність на PostgreSQL з даними ХОКЛ: картка замовлення, переходи, кабінет пацієнта, аналітика TAT і обсягів, KPI.
// Регресійні перевірки логіки (малий обсяг, завжди) і замір часу на повному обсязі (≈40 тис. замовлень, лише з LIS_PERF=1).
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit.Abstractions;

namespace MedLink.LIS.Tests.Api;

[Collection("hokl")]
public class F1PerformanceLogicTests
{
    private const string Base = "/api/v1/lab";
    private readonly HoklApiFactory _f;
    public F1PerformanceLogicTests(HoklApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string Range(DateTime from, DateTime to) => $"from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}";

    [Fact]
    public async Task Order_card_and_transitions_load_the_whole_graph_with_separate_queries()
    {
        var admin = await _f.HoklAsync("admin");
        var (orderId, tests, samples) = await _f.InHoklAsync(async (_, db) =>
        {
            var o = await db.Orders.AsNoTracking().Where(x => !x.IsAnonymous && x.Status != OrderStatuses.Cancelled).OrderByDescending(x => x.Tests.Count)
                .Select(x => new { x.Id, Tests = x.Tests.Count, Samples = x.Samples.Count }).FirstAsync();
            return (o.Id, o.Tests, o.Samples);
        });
        Assert.True(tests > 1);
        var card = await Json(await admin.GetAsync($"{Base}/orders/{orderId}"));
        Assert.Equal(tests, card["tests"]!.AsArray().Count);
        Assert.Equal(samples, card["samples"]!.AsArray().Count);
        Assert.All(card["tests"]!.AsArray(), t => Assert.False(string.IsNullOrEmpty(t!["testCode"]!.GetValue<string>())));

        var transitions = await Json(await admin.GetAsync($"{Base}/orders/{orderId}/transitions"));
        Assert.Equal(orderId, transitions["orderId"]!.GetValue<string>());
        Assert.Equal(tests, transitions["tests"]!.AsArray().Count);
        Assert.Equal(samples, transitions["samples"]!.AsArray().Count);
        Assert.NotNull(transitions["allowedActions"]);
        Assert.Equal(card["status"]!.GetValue<string>(), transitions["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Order_card_of_unknown_order_is_not_found()
    {
        var admin = await _f.HoklAsync("admin");
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await admin.GetAsync($"{Base}/orders/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await admin.GetAsync($"{Base}/orders/{Guid.NewGuid()}/transitions")).StatusCode);
    }

    [Fact]
    public async Task Patient_portal_orders_page_has_projection_fields_and_respects_limit()
    {
        var admin = await _f.HoklAsync("admin");
        var (patientId, total) = await _f.InHoklAsync(async (_, db) =>
        {
            var g = await db.Orders.AsNoTracking().Where(x => !x.IsAnonymous && x.Status != OrderStatuses.Cancelled).GroupBy(x => x.PatientId).OrderByDescending(x => x.Count())
                .Select(x => new { x.Key, N = x.Count() }).FirstAsync();
            return (g.Key, g.N);
        });
        Assert.True(total >= 2);
        var page = await Json(await admin.GetAsync($"{Base}/portal/{patientId}/orders?envelope=1&limit=1"));
        Assert.Single(page["items"]!.AsArray());
        Assert.True(page["hasMore"]!.GetValue<bool>());
        var first = page["items"]![0]!;
        Assert.False(string.IsNullOrEmpty(first["stage"]!.GetValue<string>()));
        Assert.NotNull(first["progress"]);
        Assert.NotNull(first["profiles"]);
        var all = await Json(await admin.GetAsync($"{Base}/portal/{patientId}/orders?envelope=1&limit=100"));
        Assert.Equal(total, all["items"]!.AsArray().Count);
        var detail = await Json(await admin.GetAsync($"{Base}/portal/{patientId}/orders/{first["id"]!.GetValue<string>()}"));
        Assert.Equal(first["id"]!.GetValue<string>(), detail["id"]!.GetValue<string>());
        Assert.NotNull(detail["tests"]);
    }

    [Fact]
    public async Task Tat_counts_orders_and_returns_a_capped_violation_list()
    {
        var admin = await _f.HoklAsync("admin");
        var to = DateTime.UtcNow.Date.AddDays(1);
        var from = to.AddDays(-30);
        var expectedOrders = await _f.InHoklAsync((_, db) => db.Orders.AsNoTracking().CountAsync(o => o.OrderDatetime >= from && o.OrderDatetime <= to && o.Status != OrderStatuses.Cancelled));
        Assert.True(expectedOrders > 0);
        var tat = await Json(await admin.GetAsync($"{Base}/analytics/tat?{Range(from, to)}"));
        Assert.Equal(expectedOrders, tat["orders"]!.GetValue<int>());
        var violations = tat["slaViolations"]!.GetValue<int>();
        Assert.Equal(Math.Min(violations, 200), tat["slaViolationOrders"]!.AsArray().Count);
        Assert.True(tat["byProfile"]!.AsArray().Count > 0);
        // перевищення йдуть за спаданням
        var over = tat["slaViolationOrders"]!.AsArray().Select(v => v!["overMin"]!.GetValue<double>()).ToList();
        Assert.Equal(over.OrderByDescending(x => x), over);
    }

    [Theory]
    [InlineData("day")]
    [InlineData("profile")]
    [InlineData("analyzer")]
    [InlineData("test")]
    [InlineData("department")]
    [InlineData("employee")]
    public async Task Volume_sums_rows_to_the_database_totals(string groupBy)
    {
        var admin = await _f.HoklAsync("admin");
        var to = DateTime.UtcNow.Date.AddDays(1);
        var from = to.AddDays(-30);
        var (tests, orders, resulted) = await _f.InHoklAsync(async (_, db) =>
        {
            var q = db.OrderTests.AsNoTracking().Where(x => x.Order!.OrderDatetime >= from && x.Order.OrderDatetime <= to && x.Order.Status != OrderStatuses.Cancelled);
            return (await q.CountAsync(), await q.Select(x => x.OrderId).Distinct().CountAsync(), await q.CountAsync(x => x.Result != null));
        });
        Assert.True(tests > 0);
        var volume = await Json(await admin.GetAsync($"{Base}/analytics/volume?{Range(from, to)}&groupBy={groupBy}"));
        var rows = volume["rows"]!.AsArray();
        Assert.Equal(tests, volume["totalTests"]!.GetValue<int>());
        Assert.Equal(orders, volume["totalOrders"]!.GetValue<int>());
        Assert.Equal(tests, rows.Sum(r => r!["tests"]!.GetValue<int>()));
        Assert.Equal(resulted, rows.Sum(r => r!["resulted"]!.GetValue<int>()));
        Assert.All(rows, r => Assert.True(r!["orders"]!.GetValue<int>() >= 1 && r["orders"]!.GetValue<int>() <= r["tests"]!.GetValue<int>()));
        if (groupBy == "day")
        {
            var keys = rows.Select(r => r!["key"]!.GetValue<string>()).ToList();
            Assert.Equal(keys.Order(StringComparer.Ordinal), keys);
            Assert.All(keys, k => Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", k));
        }
    }

    [Fact]
    public async Task Kpi_tiles_match_the_database_after_single_pass_aggregation()
    {
        var admin = await _f.HoklAsync("admin");
        var to = DateTime.UtcNow.Date.AddDays(1);
        var from = to.AddDays(-30);
        var (orders, results) = await _f.InHoklAsync(async (_, db) =>
        {
            var o = db.Orders.AsNoTracking().Where(x => x.LabDepartment == null && x.OrderDatetime >= from && x.OrderDatetime < to && x.Status != OrderStatuses.Cancelled);
            var ids = await o.Select(x => x.Id).ToListAsync();
            return (ids.Count, await db.OrderTests.AsNoTracking().Where(t => ids.Contains(t.OrderId) && t.Result != null).CountAsync());
        });
        var kpi = await Json(await admin.GetAsync($"{Base}/analytics/kpi?{Range(from, to)}"));
        Assert.Equal(orders, kpi["tiles"]!["orders"]!.GetValue<int>());
        Assert.Equal(results, kpi["tiles"]!["tests"]!.GetValue<int>());
        Assert.Equal(results, kpi["load"]!["byAnalyzer"]!.AsArray().Sum(a => a!["tests"]!.GetValue<int>()));
        var heat = kpi["load"]!["heatmap"]!.AsArray().Sum(d => d!.AsArray().Sum(h => h!.GetValue<int>()));
        Assert.Equal(results, heat);
        Assert.Equal(results, kpi["rejections"]!["reruns"]!["tests"]!.GetValue<int>());
    }

    [Fact]
    public async Task Kpi_previous_period_tiles_equal_a_direct_calculation_of_that_period()
    {
        // дельти плиток рахуються окремим легким проходом (групування за приладом і CITO-замовленням) — вони мають збігатися з повним розрахунком того самого періоду
        var admin = await _f.HoklAsync("admin");
        var to = DateTime.UtcNow.Date;
        var from = to.AddDays(-1);
        var kpi = await Json(await admin.GetAsync($"{Base}/analytics/kpi?{Range(from, to)}"));
        var direct = await Json(await admin.GetAsync($"{Base}/analytics/kpi?{Range(from.AddDays(-2), from.AddDays(-1))}"));
        Assert.Equal(direct["from"]!.GetValue<DateTime>(), kpi["previous"]!["from"]!.GetValue<DateTime>());
        Assert.Equal(direct["to"]!.GetValue<DateTime>(), kpi["previous"]!["to"]!.GetValue<DateTime>());
        var tiles = kpi["tiles"]!;
        var d = direct["tiles"]!;
        Assert.True(d["orders"]!.GetValue<int>() > 0, "у попередньому періоді мають бути замовлення");
        foreach (var name in new[] { "orders", "tests", "citoInNormPct", "citoMedianMin", "autoVerifiedPct", "rejectedPct", "criticalNotifyMedianMin" })
            Assert.True(JsonNode.DeepEquals(d[name], tiles[name + "Prev"]), $"{name}: прямий розрахунок {d[name]?.ToJsonString()} ≠ попередній період {tiles[name + "Prev"]?.ToJsonString()}");
    }

    [Fact]
    public async Task Tenant_policies_evaluate_tenant_functions_once_per_query_and_patient_index_exists()
    {
        await using var connection = new NpgsqlConnection(_f.OwnerConnectionString);
        await connection.OpenAsync();
        await using var cmd = new NpgsqlCommand("""
            SELECT count(*) FROM pg_policies
            WHERE schemaname = 'public'
              AND (coalesce(qual, '') LIKE '%lis_tenant_guard()%' OR coalesce(with_check, '') LIKE '%lis_tenant_guard()%')
              AND (coalesce(qual, '') NOT LIKE '%SELECT lis_tenant_guard()%' OR (with_check IS NOT NULL AND with_check NOT LIKE '%SELECT lis_tenant_guard()%'))
            """, connection);
        Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
        await using var idx = new NpgsqlCommand("SELECT count(*) FROM pg_indexes WHERE schemaname = 'public' AND indexname = 'ix_lab_order_tenant_id_patient_id_order_datetime'", connection);
        Assert.Equal(1L, (long)(await idx.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task Tenant_functions_are_parallel_safe_and_verified_at_index_exists()
    {
        // функції політик RLS лише читають параметри сеансу — PARALLEL SAFE; інакше жоден запит під роллю застосунку не отримує паралельного плану (аналітика в 2–5 разів повільніша)
        await using var connection = new NpgsqlConnection(_f.OwnerConnectionString);
        await connection.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT proname::text, proparallel::text FROM pg_proc WHERE proname IN ('lis_tenant_guard', 'lis_current_tenant') ORDER BY proname", connection);
        var functions = new Dictionary<string, string>();
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync()) functions[r.GetString(0)] = r.GetString(1);
        Assert.Equal(new Dictionary<string, string> { ["lis_current_tenant"] = "s", ["lis_tenant_guard"] = "s" }, functions);
        await using var idx = new NpgsqlCommand("SELECT count(*) FROM pg_indexes WHERE schemaname = 'public' AND indexname = 'ix_lab_test_result_tenant_id_verified_at'", connection);
        Assert.Equal(1L, (long)(await idx.ExecuteScalarAsync())!);
    }
}

/// <summary>Повний обсяг ХОКЛ (90 діб × 450 замовлень): час відповіді; запускається лише зі змінною середовища LIS_PERF=1.</summary>
[Collection("hokl-perf")]
public class F1PerformanceTests
{
    private readonly HoklPerfApiFactory _f;
    private readonly ITestOutputHelper _out;
    public F1PerformanceTests(HoklPerfApiFactory f, ITestOutputHelper o) { _f = f; _out = o; }

    private readonly List<string> _failures = new();

    /// <summary>Холодний (перший виклик) і теплий (повторний) замір; поріг — для теплого, для холодного — coldMaxMs.</summary>
    private async Task Time(HttpClient c, string label, string url, int maxMs, int? coldMaxMs = null)
    {
        var cold = await _f.MeasureAsync(c, url);
        var warm = await _f.MeasureAsync(c, url);
        _out.WriteLine($"| {label} | {cold.Ms} | {warm.Ms} | {warm.Bytes} | {warm.Commands.Count} |");
        _out.WriteLine($"    холодний: {cold}");
        _out.WriteLine($"    теплий: {warm}");
        foreach (var (ms, sql) in cold.Commands.Where(x => x.Ms >= 100).OrderByDescending(x => x.Ms).Take(4))
            _out.WriteLine($"    {ms} мс: {Regex.Replace(sql, @"\s+", " ")[..Math.Min(1500, Regex.Replace(sql, @"\s+", " ").Length)]}");
        Assert.True(warm.Status is >= 200 and < 300, warm.Body);
        if (warm.Ms >= maxMs) _failures.Add($"{label}: теплий {warm.Ms} мс ≥ {maxMs}");
        if (cold.Ms >= (coldMaxMs ?? int.MaxValue)) _failures.Add($"{label}: холодний {cold.Ms} мс ≥ {coldMaxMs}");
    }

    [Fact]
    public async Task Order_card_portal_tat_and_kpi_answer_fast_on_hokl_volume()
    {
        if (Environment.GetEnvironmentVariable("LIS_PERF") != "1") return;
        lock (_f.SeederLog) foreach (var line in _f.SeederLog) _out.WriteLine(line);
        var seedPeak = _f.TakePeaks();
        _out.WriteLine($"Пам'ять процесу під час засівання (пік): робочий набір {seedPeak.Ws} МБ, приватні {seedPeak.Priv} МБ; керована зараз {GC.GetTotalMemory(false) / (1024 * 1024)} МБ, жива після повного збирання {GC.GetTotalMemory(true) / (1024 * 1024)} МБ; GC: {(System.Runtime.GCSettings.IsServerGC ? "серверний" : "робочої станції")}");
        var c = await _f.HoklAsync("admin");
        await _f.AnalyzeOnceAsync();
        var (orderId, patientId) = await _f.InHoklAsync(async (_, db) =>
        {
            var o = await db.Orders.AsNoTracking().Where(x => x.Status == OrderStatuses.Released && !x.IsAnonymous).OrderByDescending(x => x.Tests.Count).Select(x => new { x.Id }).FirstAsync();
            var p = await db.Orders.AsNoTracking().Where(x => !x.IsAnonymous).GroupBy(x => x.PatientId).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstAsync();
            return (o.Id, p);
        });
        var to = DateTime.UtcNow.Date.AddDays(1);
        var q = $"from={to.AddDays(-30):yyyy-MM-dd}&to={to:yyyy-MM-dd}";
        _out.WriteLine("| Запит | Холодний, мс | Теплий, мс | Байт | SQL-запитів (теплий) |");
        _out.WriteLine("|---|---|---|---|---|");
        await Time(c, "orders/{id}", $"/api/v1/lab/orders/{orderId}", 800);
        await Time(c, "orders/{id}/transitions", $"/api/v1/lab/orders/{orderId}/transitions", 800);
        await Time(c, "portal orders", $"/api/v1/lab/portal/{patientId}/orders?envelope=1&limit=20", 1500);
        await Time(c, "worklist/summary", "/api/v1/lab/worklist/summary", 1500);
        await Time(c, "analytics/tat", $"/api/v1/lab/analytics/tat?{q}", 1500);
        await Time(c, "analytics/volume", $"/api/v1/lab/analytics/volume?{q}&groupBy=day", 1500);
        // KPI з кешем (як на стенді): холодний — перший виклик для періоду (обчислення), теплий — з кешу
        await Time(c, "analytics/kpi (30 діб)", $"/api/v1/lab/analytics/kpi?{q}", 1500, 2000);
        await Time(c, "analytics/kpi (90 діб)", $"/api/v1/lab/analytics/kpi?from={to.AddDays(-90):yyyy-MM-dd}&to={to:yyyy-MM-dd}", 1500, 4000);
        await Time(c, "analytics/kpi/trends", $"/api/v1/lab/analytics/kpi/trends?mode=years3&from={to.AddDays(-90):yyyy-MM-dd}&to={to:yyyy-MM-dd}", 1000, 2000);
        var queryPeak = _f.TakePeaks();
        _out.WriteLine($"Пам'ять процесу під час запитів (пік): робочий набір {queryPeak.Ws} МБ, приватні {queryPeak.Priv} МБ");
        Assert.True(_failures.Count == 0, string.Join("; ", _failures));
    }
}
