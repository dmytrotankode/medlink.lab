// Робоче місце (потік bench): FR-WS-002/004/009/010/011/017, FR-WRK-010, FR-NRM-006/008, FR-TAT-006.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class BenchWorkstationApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public BenchWorkstationApiTests(LisApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private async Task<(string Code, string Id)> NewTest(string prefix, bool manual = true, string resultType = "NUMERIC")
    {
        var code = prefix + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var t = await Json(await Admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code, name = "Показник " + code, unit = "од", biomaterialTypeId = 4, category = "BIOCHEM", decimalPlaces = 1, resultType, requiresManualVerification = manual }));
        if (resultType == "NUMERIC")
            await Json(await Admin.PostAsJsonAsync($"{Base}/norms/combinations", new { testCode = code, layerType = "BASELINE", normName = "Тестова норма", normLow = 0.0, normHigh = 10.0 }));
        return (code, S(t["id"]));
    }

    [Fact, Trait("TZ", "FR-WS-002")]
    public async Task Decimal_comma_is_accepted_in_manual_entry()
    {
        var (code, _) = await NewTest("DEC");
        var o = await ReceivedOrder(_f, new[] { code });
        var row = await Json(await Tech.PutAsJsonAsync($"{Base}/results/{o.Test(code)}", new { stringValue = "6,18" }));
        Assert.Equal(6.2, row["numericValue"]!.GetValue<double>(), 3);   // "6,18" розпізнано, округлення до 1 знака показника
    }

    [Fact, Trait("TZ", "FR-WS-009"), Trait("TZ", "FR-WS-010"), Trait("TZ", "FR-WS-011")]
    public async Task Worklist_rows_carry_flag_status_badges_tat_and_overdue_marker()
    {
        var (code, _) = await NewTest("BDG");
        var o = await ReceivedOrder(_f, new[] { code });
        var empty = (await Json(await Tech.GetAsync($"{Base}/worklist?orderId={o.OrderId}")))["items"]!.AsArray().Single()!;
        Assert.Equal("Очікує", S(empty["statusLabel"]));
        Assert.False(empty["isOverdue"]!.GetValue<bool>());
        Assert.Equal(24, empty["turnaroundHours"]!.GetValue<int>());

        await Enter(_f, DemoDataSeeder.Technician, o, code, 5);
        var normal = (await Json(await Tech.GetAsync($"{Base}/worklist?orderId={o.OrderId}")))["items"]!.AsArray().Single()!;
        Assert.Equal("NORMAL", S(normal["flag"]));
        Assert.Equal("positive", S(normal["flagColor"]));
        Assert.Equal("Введено", S(normal["statusLabel"]));

        await Enter(_f, DemoDataSeeder.Technician, o, code, 50);
        var high = (await Json(await Tech.GetAsync($"{Base}/worklist?orderId={o.OrderId}")))["items"]!.AsArray().Single()!;
        Assert.Equal("HIGH", S(high["flag"]));
        Assert.Equal("warning", S(high["flagColor"]));

        // прострочено: прийом пробірки 30 год тому при нормі 24 год
        await _f.InTenantAsync(async db =>
        {
            var s = await db.Samples.FirstAsync(x => x.OrderId == o.OrderId);
            s.ReceivedAt = DateTime.UtcNow.AddHours(-30);
            await db.SaveChangesAsync();
            return 0;
        });
        var late = (await Json(await Tech.GetAsync($"{Base}/worklist?orderId={o.OrderId}")))["items"]!.AsArray().Single()!;
        Assert.True(late["isOverdue"]!.GetValue<bool>());
    }

    [Fact, Trait("TZ", "FR-WS-009"), Trait("TZ", "FR-WS-010"), Trait("TZ", "FR-WS-011")]
    public void Display_helpers_map_flags_statuses_and_overdue()
    {
        Assert.Equal("positive", WorklistDisplay.Flag("NORMAL").Color);
        Assert.Equal("warning", WorklistDisplay.Flag("LOW").Color);
        Assert.Equal("negative", WorklistDisplay.Flag("CRIT_HIGH").Color);
        Assert.True(WorklistDisplay.Flag("CRIT_LOW").Blink);
        Assert.Equal("orange-8", WorklistDisplay.Flag("ABNORMAL").Color);
        Assert.Equal("grey-5", WorklistDisplay.Flag("NONE").Color);
        var now = DateTime.UtcNow;
        Assert.True(WorklistDisplay.IsOverdue(now.AddHours(-25), 24, "PENDING", now));
        Assert.False(WorklistDisplay.IsOverdue(now.AddHours(-23), 24, "PENDING", now));
        Assert.False(WorklistDisplay.IsOverdue(null, 24, "PENDING", now));
        Assert.False(WorklistDisplay.IsOverdue(now.AddHours(-48), 24, "VERIFIED", now));
    }

    [Fact, Trait("TZ", "FR-WS-017"), Trait("TZ", "FR-WRK-010")]
    public async Task Worklist_filters_by_order_and_test_code_for_deep_links()
    {
        var (a, _) = await NewTest("FLA"); var (b, _) = await NewTest("FLB");
        var o = await ReceivedOrder(_f, new[] { a, b });
        var all = (await Json(await Tech.GetAsync($"{Base}/worklist?orderId={o.OrderId}")))["items"]!.AsArray();
        Assert.Equal(2, all.Count);
        var one = (await Json(await Tech.GetAsync($"{Base}/worklist?orderId={o.OrderId}&testCode={b}")))["items"]!.AsArray();
        Assert.Equal(b, S(one.Single()!["testCode"]));
    }

    [Fact, Trait("TZ", "FR-NRM-006")]
    public async Task Deleting_a_test_in_use_archives_it_and_lists_dependencies()
    {
        var (code, id) = await NewTest("DEP");
        var o = await ReceivedOrder(_f, new[] { code });
        await Enter(_f, DemoDataSeeder.Technician, o, code, 5);
        var res = await Json(await Admin.DeleteAsync($"{Base}/dictionaries/tests/{id}"));
        Assert.True(res["deactivated"]!.GetValue<bool>());
        Assert.False(res["deleted"]!.GetValue<bool>());
        Assert.True(res["dependencyDetails"]!["orderTests"]!.GetValue<int>() >= 1);
        Assert.True(res["dependencyDetails"]!["results"]!.GetValue<int>() >= 1);
        Assert.Contains("видалення заборонене", S(res["message"]));
    }

    [Fact, Trait("TZ", "FR-NRM-008")]
    public async Task Test_code_format_uniqueness_and_result_type_change_are_validated()
    {
        await Problem(await Admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code = "bad code!", name = "x", biomaterialTypeId = 4, category = "BIOCHEM" }), HttpStatusCode.BadRequest);
        var (code, id) = await NewTest("TYP");
        await Problem(await Admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code, name = "дубль", biomaterialTypeId = 4, category = "BIOCHEM" }), HttpStatusCode.Conflict);
        var o = await ReceivedOrder(_f, new[] { code });
        await Enter(_f, DemoDataSeeder.Technician, o, code, 5);
        var current = await Json(await Admin.GetAsync($"{Base}/dictionaries/tests/{id}"));
        current["resultType"] = "TEXT";
        var changed = await Admin.PutAsJsonAsync($"{Base}/dictionaries/tests/{id}", current);
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        Assert.Contains("RESULT_TYPE_CHANGE_CONFIRM", await changed.Content.ReadAsStringAsync());
        current["confirmResultTypeChange"] = true;
        await Json(await Admin.PutAsJsonAsync($"{Base}/dictionaries/tests/{id}", current));
    }

    [Fact, Trait("TZ", "FR-TAT-006")]
    public async Task Tat_dashboard_has_tiles_and_editable_stage_norms()
    {
        var tat = await Json(await Admin.GetAsync($"{Base}/analytics/tat"));
        var tiles = tat["tiles"]!;
        Assert.Equal(12, tiles["shiftHours"]!.GetValue<int>());
        Assert.NotNull(tiles["testsPerShift"]);
        Assert.NotNull(tat["norms"]);
        var before = await Json(await Admin.GetAsync($"{Base}/analytics/tat/norms"));
        try
        {
            var saved = await Json(await Admin.PutAsJsonAsync($"{Base}/analytics/tat/norms", new Dictionary<string, int?> { ["received→resulted"] = 60 }));
            Assert.Equal(60, saved["received→resulted"]!.GetValue<int>());
            await Problem(await Admin.PutAsJsonAsync($"{Base}/analytics/tat/norms", new Dictionary<string, int?> { ["невідомий"] = 5 }), HttpStatusCode.BadRequest);
            await Problem(await Admin.PutAsJsonAsync($"{Base}/analytics/tat/norms", new Dictionary<string, int?> { ["received→resulted"] = 5000 }), HttpStatusCode.BadRequest);
            await Problem(await Tech.PutAsJsonAsync($"{Base}/analytics/tat/norms", new Dictionary<string, int?> { ["received→resulted"] = 30 }), HttpStatusCode.Forbidden);
        }
        finally
        {
            var restore = new Dictionary<string, int?>();
            foreach (var kv in before.AsObject()) restore[kv.Key] = kv.Value?.GetValue<int>();
            await Admin.PutAsJsonAsync($"{Base}/analytics/tat/norms", restore);
        }
    }

    [Fact, Trait("TZ", "FR-WRK-003"), Trait("TZ", "FR-WRK-007")]
    public async Task Rerouted_test_appears_immediately_in_the_target_analyzer_queue()
    {
        await _f.InTenantAsync(async db =>
        {
            if (!await db.AnalyzerParameters.AnyAsync(p => p.AnalyzerId == _f.AnalyzerId(DemoDataSeeder.SysmexCode) && p.TestCode == "GLU"))
            {
                db.AnalyzerParameters.Add(new MedLink.LIS.Api.Data.Entities.LabAnalyzerParameterMap { AnalyzerId = _f.AnalyzerId(DemoDataSeeder.SysmexCode), AnalyzerCode = "GLU", TestCode = "GLU", IsEnabled = true, Priority = 5 });
                await db.SaveChangesAsync();
            }
            return 0;
        });
        var o = await ReceivedOrder(_f, new[] { "GLU" });
        var testId = o.Test("GLU");
        var order = await Json(await Tech.GetAsync($"{Base}/orders/{o.OrderId}"));
        var from = order["tests"]!.AsArray().Single(t => S(t!["testCode"]) == "GLU")!["assignedAnalyzerId"]?.GetValue<string>();
        var cands = await Json(await Tech.GetAsync($"{Base}/order-tests/{testId}/analyzer-candidates"));
        var target = S(cands["candidates"]!.AsArray().First(c => c!["available"]!.GetValue<bool>() && S(c["analyzerId"]) != from)!["analyzerId"]);
        await Json(await Tech.PostAsJsonAsync($"{Base}/orders/{o.OrderId}/reroute", new { analyzerId = target, reason = "Прилад перевантажено" }));
        var queue = await Json(await Tech.GetAsync($"{Base}/work/by-analyzer/{target}"));
        Assert.Contains(testId, queue.ToJsonString());
    }

    [Fact, Trait("TZ", "FR-WS-004")]
    public async Task Text_results_are_not_delta_checked()
    {
        var (code, _) = await NewTest("TXT", resultType: "TEXT");
        var patient = await NewPatient(_f);
        var a = await ReceivedOrder(_f, new[] { code }, patient);
        await Json(await Tech.PutAsJsonAsync($"{Base}/results/{a.Test(code)}", new { stringValue = "жовтий" }));
        var b = await ReceivedOrder(_f, new[] { code }, patient);
        var row = await Json(await Tech.PutAsJsonAsync($"{Base}/results/{b.Test(code)}", new { stringValue = "темно-коричневий" }));
        Assert.False(row["deltaAlert"]!.GetValue<bool>());
        Assert.Null(row["deltaPercent"]);
    }

    [Fact, Trait("TZ", "FR-WS-003")]
    public async Task Result_save_returns_updated_row_within_300_ms_p95()
    {
        var (code, _) = await NewTest("PRF");
        var ids = new List<string>();
        for (var i = 0; i < 40; i++) ids.Add((await ReceivedOrder(_f, new[] { code })).Test(code));
        await Json(await Tech.PutAsJsonAsync($"{Base}/results/{ids[0]}", new { numericValue = 5.0 }));   // прогрів
        var times = new List<double>();
        foreach (var id in ids.Skip(1))
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var resp = await Tech.PutAsJsonAsync($"{Base}/results/{id}", new { numericValue = 5.0 });
            sw.Stop();
            var row = await Json(resp);
            Assert.Equal("NORMAL", S(row["flag"]));   // повертається оновлений рядок
            times.Add(sw.Elapsed.TotalMilliseconds);
        }
        var sorted = times.OrderBy(x => x).ToList();
        var p95 = sorted[(int)Math.Ceiling(sorted.Count * 0.95) - 1];
        Assert.True(p95 <= 300, $"P95 збереження результату = {p95:0} мс (ліміт 300 мс), усього {times.Count} збережень");
    }

    [Fact, Trait("TZ", "FR-D1-006")]
    public async Task Simplified_process_switch_reaches_the_client_context_used_by_the_done_button()
    {
        var before = await Json(await Admin.GetAsync($"{Base}/settings/lab"));
        try
        {
            await Json(await Admin.PutAsJsonAsync($"{Base}/settings/lab", new { simplifiedProcess = true }));
            var me = await Json(await Tech.GetAsync($"{Base}/context/me"));
            Assert.True(me["clinic"]!["simplifiedProcess"]!.GetValue<bool>());
            await Json(await Admin.PutAsJsonAsync($"{Base}/settings/lab", new { simplifiedProcess = false }));
            me = await Json(await Tech.GetAsync($"{Base}/context/me"));
            Assert.False(me["clinic"]!["simplifiedProcess"]!.GetValue<bool>());
        }
        finally { await Admin.PutAsJsonAsync($"{Base}/settings/lab", new { simplifiedProcess = before["simplifiedProcess"]!.GetValue<bool>() }); }
    }
}
