// Черга направлень робочого столу й верифікації (рішення 4.8, пакет WS1).
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class BenchQueueApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public BenchQueueApiTests(LisApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static int I(JsonNode? n) => n!.GetValue<int>();

    private async Task<string> NewTest(string prefix)
    {
        var code = prefix + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        await Json(await Admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code, name = "Показник " + code, unit = "од", biomaterialTypeId = 4, category = "BIOCHEM", decimalPlaces = 1, resultType = "NUMERIC", requiresManualVerification = true }));
        await Json(await Admin.PostAsJsonAsync($"{Base}/norms/combinations", new { testCode = code, layerType = "BASELINE", normName = "Тестова норма", normLow = 0.0, normHigh = 10.0, critHigh = 50.0 }));
        return code;
    }

    private async Task<(string Search, string T1, string T2, FlowOrder Plain, FlowOrder Attention, FlowOrder Cito, FlowOrder Critical)> Setup()
    {
        var t1 = await NewTest("BQA");
        var t2 = await NewTest("BQB");
        var tag = "Черга" + Guid.NewGuid().ToString("N")[..5];
        async Task<FlowOrder> Make(bool cito, DateTime at) => await ReceivedOrder(_f, new[] { t1, t2 }, await NewPatient(_f, tag), cito, at);
        var plain = await Make(false, DateTime.UtcNow.AddMinutes(-50));
        var attention = await Make(false, DateTime.UtcNow.AddMinutes(-40));
        var cito = await Make(true, DateTime.UtcNow.AddMinutes(-30));
        var critical = await Make(false, DateTime.UtcNow.AddMinutes(-20));
        await Enter(_f, DemoDataSeeder.Technician, attention, t1, 15);
        await Enter(_f, DemoDataSeeder.Technician, critical, t1, 60);
        await Enter(_f, DemoDataSeeder.Technician, critical, t2, 5);
        return (tag, t1, t2, plain, attention, cito, critical);
    }

    [Fact, Trait("TZ", "FR-BENCH-001")]
    public async Task Orders_queue_sorts_critical_cito_attention_then_received()
    {
        var s = await Setup();
        var q = await Json(await Tech.GetAsync($"{Base}/worklist/orders?search={Uri.EscapeDataString(s.Search)}"));
        var ids = q["items"]!.AsArray().Select(i => S(i!["orderId"])).ToList();
        Assert.Equal(new[] { s.Critical.OrderId, s.Cito.OrderId, s.Attention.OrderId, s.Plain.OrderId }, ids);
    }

    [Fact, Trait("TZ", "FR-BENCH-001")]
    public async Task Orders_queue_counts_match_tests()
    {
        var s = await Setup();
        var q = await Json(await Tech.GetAsync($"{Base}/worklist/orders?search={Uri.EscapeDataString(s.Search)}"));
        var crit = q["items"]!.AsArray().Single(i => S(i!["orderId"]) == s.Critical.OrderId)!;
        Assert.Equal(2, I(crit["total"]));
        Assert.Equal(2, I(crit["withResult"]));
        Assert.Equal(1, I(crit["critical"]));
        Assert.Equal(0, I(crit["attention"]));
        Assert.Equal(2, I(crit["manual"]));
        Assert.Equal("AT_DOCTOR", S(crit["reviewState"]));
        var plain = q["items"]!.AsArray().Single(i => S(i!["orderId"]) == s.Plain.OrderId)!;
        Assert.Equal(0, I(plain["withResult"]));
        Assert.Equal("TODO", S(plain["reviewState"]));
        var att = q["items"]!.AsArray().Single(i => S(i!["orderId"]) == s.Attention.OrderId)!;
        Assert.Equal(1, I(att["attention"]));
        Assert.Equal(1, I(att["withResult"]));
    }

    [Fact, Trait("TZ", "FR-BENCH-001")]
    public async Task Verify_scope_lists_only_orders_awaiting_doctor_and_critical_tab()
    {
        var s = await Setup();
        var q = await Json(await Tech.GetAsync($"{Base}/worklist/orders?scope=verify&search={Uri.EscapeDataString(s.Search)}"));
        var ids = q["items"]!.AsArray().Select(i => S(i!["orderId"])).ToList();
        Assert.Equal(new[] { s.Critical.OrderId, s.Attention.OrderId }, ids);
        var crit = await Json(await Tech.GetAsync($"{Base}/worklist/orders?scope=verify&state=critical&search={Uri.EscapeDataString(s.Search)}"));
        Assert.Equal(s.Critical.OrderId, S(crit["items"]!.AsArray().Single()!["orderId"]));
    }

    [Fact, Trait("TZ", "FR-BENCH-001")]
    public async Task Order_detail_has_header_once_and_all_tests()
    {
        var s = await Setup();
        var d = await Json(await Tech.GetAsync($"{Base}/worklist/orders/{s.Critical.OrderId}"));
        var h = d["header"]!;
        Assert.Equal(s.Critical.OrderId, S(h["orderId"]));
        Assert.Contains(s.Search, S(h["patientName"]));
        Assert.Equal(2, I(h["total"]));
        Assert.NotEmpty(h["tubes"]!.AsArray());
        var tests = d["tests"]!.AsArray();
        Assert.Equal(2, tests.Count);
        Assert.Contains(tests, t => S(t!["testCode"]) == s.T1 && S(t["flag"]) == "CRIT_HIGH");
        Assert.Contains(tests, t => S(t!["testCode"]) == s.T2 && t["numericValue"]!.GetValue<double>() == 5);
    }

    [Fact, Trait("TZ", "FR-BENCH-001")]
    public async Task Order_detail_unknown_order_is_404()
    {
        var r = await Tech.GetAsync($"{Base}/worklist/orders/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact, Trait("TZ", "FR-BENCH-001")]
    public async Task Barcode_scan_finds_order()
    {
        var s = await Setup();
        var r = await Json(await Tech.GetAsync($"{Base}/worklist/by-barcode/{s.Cito.Barcode}"));
        Assert.Equal(s.Cito.OrderId, S(r["orderId"]));
        Assert.True(r["received"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.NotFound, (await Tech.GetAsync($"{Base}/worklist/by-barcode/NOPE{Guid.NewGuid():N}")).StatusCode);
    }
}
