// BI-аналітика: показники лабораторії, економіка тесту, антибіотикограма закладу, епідсигнали — права доступу, розрахунок і відсутність дублів сигналів.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class BiAnalyticsApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public BiAnalyticsApiTests(LisApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static string Period => $"from={DateTime.UtcNow.AddDays(-30):yyyy-MM-dd}&to={DateTime.UtcNow.AddDays(1):yyyy-MM-dd}";

    [Fact]
    public async Task Roles_without_rights_get_403_and_heads_see_dashboards()
    {
        foreach (var url in new[] { "analytics/kpi", $"stock/consumption-variance?{Period}", "microbiology/antibiogram", "microbiology/epi-signals" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Base}/{url}")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await _f.As(DemoDataSeeder.LabHead).GetAsync($"{Base}/{url}")).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await Tech.GetAsync($"{Base}/analytics/kpi")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await _f.AsNewEmployeeAsync(MedLink.LIS.Api.Domain.LabRoles.Financier)).GetAsync($"{Base}/stock/consumption-variance?{Period}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Bacteriologist).GetAsync($"{Base}/stock/consumption-variance?{Period}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _f.As(DemoDataSeeder.Bacteriologist).GetAsync($"{Base}/microbiology/epi-signals")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Auditor).PostAsJsonAsync($"{Base}/microbiology/epi-signals/scan", new { })).StatusCode);
    }

    [Fact]
    public async Task Kpi_counts_cito_orders_and_tat_stages()
    {
        var o = await ReceivedOrder(_f, new[] { "GLU" }, cito: true);
        var kpi = await Json(await Admin.GetAsync($"{Base}/analytics/kpi?{Period}"));
        Assert.True(kpi["tiles"]!["orders"]!.GetValue<int>() >= 1);
        Assert.Equal(5, kpi["tat"]!["stages"]!.AsArray().Count);
        Assert.NotNull(kpi["filters"]!["departments"]);
        Assert.NotNull(o.OrderId);
    }

    [Fact]
    public async Task Kpi_aggregates_from_sql_are_consistent_between_tiles_heatmap_and_analyzers()
    {
        var before = await Json(await Admin.GetAsync($"{Base}/analytics/kpi?{Period}"));
        var o = await ReceivedOrder(_f, new[] { "GLU" });
        await Enter(_f, DemoDataSeeder.Technician, o, "GLU", 5.2);
        var kpi = await Json(await Admin.GetAsync($"{Base}/analytics/kpi?{Period}"));

        var tests = kpi["tiles"]!["tests"]!.GetValue<int>();
        Assert.True(tests >= before["tiles"]!["tests"]!.GetValue<int>() + 1);
        Assert.True(kpi["tiles"]!["orders"]!.GetValue<int>() >= before["tiles"]!["orders"]!.GetValue<int>() + 1);
        var heat = kpi["load"]!["heatmap"]!.AsArray().SelectMany(d => d!.AsArray()).Sum(h => h!.GetValue<int>());
        Assert.Equal(tests, heat);
        var perAnalyzer = kpi["load"]!["byAnalyzer"]!.AsArray().Sum(a => a!["tests"]!.GetValue<int>());
        Assert.Equal(tests, perAnalyzer);
    }

    private async Task<string> MrsaIsolate(Dictionary<string, int> ab, int orgId)
    {
        var o = await ReceivedOrder(_f, new[] { "URINE_CULTURE" });
        var c = await Json(await Tech.PostAsJsonAsync($"{Base}/microbiology/cultures", new { orderTestId = o.Test("URINE_CULTURE"), specimenLocus = "Рановий вміст", cultureMedium = "Кров'яний агар" }));
        var iso = await Json(await Tech.PostAsJsonAsync($"{Base}/microbiology/cultures/{S(c["id"])}/isolates", new { organismId = orgId }));
        var isolateId = S(iso["isolates"]![0]!["id"]);
        await Json(await Admin.PostAsJsonAsync($"{Base}/microbiology/isolates/{isolateId}/susceptibility", new { antibioticId = ab["VAN"], overrideInterpretation = "S", overrideReason = "Тест" }));
        await Json(await Admin.PostAsJsonAsync($"{Base}/microbiology/isolates/{isolateId}/susceptibility", new { antibioticId = ab["FOX"], overrideInterpretation = "R", overrideReason = "Тест" }));
        return isolateId;
    }

    [Fact]
    public async Task Mrsa_cluster_creates_one_signal_and_antibiogram_counts_first_isolates()
    {
        var orgs = await Json(await Admin.GetAsync($"{Base}/dictionaries/organisms?pageSize=500"));
        var orgId = orgs["items"]!.AsArray().First(x => S(x!["code"]) == "SAUR")!["id"]!.GetValue<int>();
        var list = await Json(await Admin.GetAsync($"{Base}/dictionaries/antibiotics?pageSize=500"));
        var ab = list["items"]!.AsArray().ToDictionary(a => S(a!["code"]), a => a!["id"]!.GetValue<int>());

        var ids = new List<string>();
        for (var i = 0; i < 3; i++) ids.Add(await MrsaIsolate(ab, orgId));

        var signals = await Json(await Admin.GetAsync($"{Base}/microbiology/epi-signals"));
        var mine = signals["items"]!.AsArray().Where(s => S(s!["phenotype"]) == "MRSA" && S(s["organismCode"]) == "SAUR").ToList();
        var signal = Assert.Single(mine);
        Assert.Equal("NEW", S(signal!["status"]));

        // повторна перевірка не створює дубль
        await Json(await Admin.PostAsJsonAsync($"{Base}/microbiology/epi-signals/scan", new { }));
        signals = await Json(await Admin.GetAsync($"{Base}/microbiology/epi-signals"));
        Assert.Single(signals["items"]!.AsArray().Where(s => S(s!["phenotype"]) == "MRSA" && S(s["organismCode"]) == "SAUR"));

        var id = S(signal["id"]);
        Assert.Equal(3, (await Json(await Admin.GetAsync($"{Base}/microbiology/epi-signals/{id}/isolates"))).AsArray().Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PostAsJsonAsync($"{Base}/microbiology/epi-signals/{id}/status", new { status = "CLOSED" })).StatusCode);
        await Json(await Admin.PostAsJsonAsync($"{Base}/microbiology/epi-signals/{id}/status", new { status = "REVIEWED" }));
        await Json(await Admin.PostAsJsonAsync($"{Base}/microbiology/epi-signals/{id}/status", new { status = "CLOSED", note = "Контактна передача, посилено гігієну рук" }));
        Assert.Equal(HttpStatusCode.Conflict, (await Admin.PostAsJsonAsync($"{Base}/microbiology/epi-signals/{id}/status", new { status = "NEW" })).StatusCode);

        var abg = await Json(await Admin.GetAsync($"{Base}/microbiology/antibiogram?{Period}"));
        var fox = abg["cells"]!.AsArray().First(c => S(c!["organismCode"]) == "SAUR" && S(c["antibioticCode"]) == "FOX")!;
        Assert.True(fox["n"]!.GetValue<int>() >= 3);
        Assert.True(fox["lowN"]!.GetValue<bool>());
        var isolates = await Json(await Admin.GetAsync($"{Base}/microbiology/antibiogram/isolates?{Period}&organismCode=SAUR&antibioticCode=FOX"));
        Assert.True(isolates.AsArray().Count >= 3);

        var pdf = await Admin.GetAsync($"{Base}/microbiology/antibiogram/report?{Period}&format=pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Epi_rules_are_validated_and_saved()
    {
        var rules = await Json(await Admin.GetAsync($"{Base}/microbiology/epi-rules"));
        Assert.Contains(rules.AsArray(), r => S(r!["phenotype"]) == "CRE" && r["minIsolates"]!.GetValue<int>() >= 2);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PutAsJsonAsync($"{Base}/microbiology/epi-rules", new[] { new { phenotype = "CRE", minIsolates = 1, windowDays = 14, isActive = true } })).StatusCode);
    }
}
