using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class BiobankConsumptionApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public BiobankConsumptionApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task Problem(HttpResponseMessage r, HttpStatusCode status)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static string Tag() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private sealed record TenantLab(string AnalyzerId, string PatientId);

    private static async Task<TenantLab> TenantLabAsync(HttpClient admin, string tag)
    {
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code = "CRP", name = "С-реактивний білок " + tag, unit = "мг/л", decimalPlaces = 1, biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM" }));
        var type = (await Json(await admin.GetAsync($"{Base}/dictionaries/analyzer-types?pageSize=1")))["items"]![0]!;
        var analyzer = await Json(await admin.PostAsJsonAsync($"{Base}/analyzers", new
        {
            code = "BIO-" + tag, name = "Біохімічний аналізатор " + tag, analyzerTypeId = type["id"]!.GetValue<int>(), connectionMode = "TCP", tcpHost = "127.0.0.1", tcpPort = 5192,
            parameterMap = new[] { new { analyzerCode = "CRP", testCode = "CRP", factor = 1.0, offset = 0.0 } }
        }));
        var patient = await Json(await admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Біобанкова", firstName = "Пацієнтка " + tag, birthDate = "1972-04-05", gender = "F" }));
        return new TenantLab(S(analyzer["id"]), S(patient["id"]));
    }

    private static async Task<(string OrderId, string TestId, string Barcode)> OrderAsync(HttpClient admin, string patientId)
    {
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId, testIds = new[] { "CRP" } }));
        var barcode = S(order["samples"]![0]!["barcode"]);
        foreach (var s in order["samples"]!.AsArray())
        {
            await Json(await admin.PostAsJsonAsync($"{Base}/samples/{S(s!["barcode"])}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
            await Json(await admin.PostAsJsonAsync($"{Base}/samples/{S(s["barcode"])}/receive", new { }));
        }
        var detail = await Json(await admin.GetAsync($"{Base}/orders/{S(order["id"])}"));
        return (S(order["id"]), S(detail["tests"]![0]!["id"]), barcode);
    }

    private static async Task<string> SampleStatusAsync(HttpClient c, string orderId) => S((await Json(await c.GetAsync($"{Base}/orders/{orderId}")))["samples"]![0]!["status"]);

    [Fact]
    public async Task Disposal_act_for_two_disposed_samples_lists_each_barcode_and_retrieval_returns_a_sample_to_processing_per_tenant()
    {
        var tag = Tag();
        var tenantA = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenantA);
        var lab = await TenantLabAsync(admin, tag);
        var first = await OrderAsync(admin, lab.PatientId);
        var second = await OrderAsync(admin, lab.PatientId);
        var rack = await Json(await admin.PostAsJsonAsync($"{Base}/biobank/racks", new { code = "R-" + tag, name = "Штатив " + tag, temperatureCelsius = -20, rowsCount = 8, colsCount = 12 }));
        var rackId = S(rack["id"]);

        var placed = await Json(await admin.PostAsJsonAsync($"{Base}/biobank/cells/place", new { rackId, row = "C", col = 5, barcode = first.Barcode }));
        var cellId = S(placed["id"]);
        await Problem(await admin.PostAsJsonAsync($"{Base}/biobank/cells/{cellId}/retrieve", new { reason = "" }), HttpStatusCode.BadRequest);
        var retrieved = await Json(await admin.PostAsJsonAsync($"{Base}/biobank/cells/{cellId}/retrieve", new { reason = "Повторне визначення CRP" }));
        Assert.Equal("PROCESSING", S(retrieved["sampleStatus"]));
        Assert.StartsWith("Видано на повтор: ", S(retrieved["disposalReason"]));
        await Problem(await admin.GetAsync($"{Base}/biobank/search?barcode={first.Barcode}"), HttpStatusCode.NotFound);
        Assert.Equal("PROCESSING", await SampleStatusAsync(admin, first.OrderId));
        await Problem(await admin.PostAsJsonAsync($"{Base}/biobank/cells/{cellId}/retrieve", new { reason = "ще раз" }), HttpStatusCode.Conflict);
        await Problem(await admin.GetAsync($"{Base}/biobank/cells/{cellId}/disposal-act"), HttpStatusCode.Conflict);

        var cell1 = S((await Json(await admin.PostAsJsonAsync($"{Base}/biobank/cells/place", new { rackId, row = "C", col = 5, barcode = first.Barcode })))["id"]);
        var cell2 = S((await Json(await admin.PostAsJsonAsync($"{Base}/biobank/cells/place", new { rackId, row = "D", col = 1, barcode = second.Barcode })))["id"]);
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var rackCells = (await Json(await admin.GetAsync($"{Base}/biobank/racks/{rackId}/cells")))["cells"]!.AsArray();
        var shown = rackCells.Single(c => c!["coordinate"]!.GetValue<string>() == "D01")!;
        Assert.Equal(S(biomaterial["code"]), S(shown["biomaterialCode"]));
        Assert.Equal(S(biomaterial["name"]), S(shown["biomaterialName"]));
        var found = await Json(await admin.GetAsync($"{Base}/biobank/search?barcode={second.Barcode}"));
        Assert.Equal(S(biomaterial["code"]), S(found["biomaterialCode"]));
        Assert.Equal(S(biomaterial["name"]), S(found["biomaterialName"]));
        var tenantBView = await _f.AsAsync(await _f.CreateTenantAsync());
        await Problem(await tenantBView.GetAsync($"{Base}/biobank/search?barcode={second.Barcode}"), HttpStatusCode.NotFound);
        await Problem(await tenantBView.GetAsync($"{Base}/biobank/racks/{rackId}/cells"), HttpStatusCode.NotFound);
        await Problem(await admin.PostAsJsonAsync($"{Base}/biobank/cells/{cell1}/remove", new { reason = " " }), HttpStatusCode.BadRequest);
        await Problem(await admin.GetAsync($"{Base}/biobank/cells/{cell1}/disposal-act"), HttpStatusCode.Conflict);
        var removed1 = await Json(await admin.PostAsJsonAsync($"{Base}/biobank/cells/{cell1}/remove", new { reason = "Закінчився строк зберігання" }));
        var removed2 = await Json(await admin.PostAsJsonAsync($"{Base}/biobank/cells/{cell2}/remove", new { reason = "Гемоліз після розморожування" }));
        Assert.True(removed1["isDisposed"]!.GetValue<bool>());
        Assert.Contains(first.Barcode, S(removed1["actNumber"]));
        Assert.Contains(second.Barcode, S(removed2["actNumber"]));
        Assert.Equal("DISPOSED", await SampleStatusAsync(admin, first.OrderId));
        Assert.Equal("DISPOSED", await SampleStatusAsync(admin, second.OrderId));

        var act1 = await (await admin.GetAsync($"{Base}/biobank/cells/{cell1}/disposal-act")).Content.ReadAsStringAsync();
        var act2 = await (await admin.GetAsync($"{Base}/biobank/cells/{cell2}/disposal-act")).Content.ReadAsStringAsync();
        Assert.Contains("Акт списання біоматеріалу", act1);
        Assert.Contains(first.Barcode, act1);
        Assert.Contains("Закінчився строк зберігання", act1);
        Assert.Contains("C05", act1);
        Assert.Contains(second.Barcode, act2);
        Assert.Contains("Гемоліз після розморожування", act2);
        Assert.Contains("D01", act2);
        Assert.Equal("text/html", (await admin.GetAsync($"{Base}/biobank/cells/{cell2}/disposal-act")).Content.Headers.ContentType!.MediaType);
        await Problem(await admin.PostAsJsonAsync($"{Base}/biobank/cells/{cell2}/remove", new { reason = "ще раз" }), HttpStatusCode.Conflict);
        Assert.True(await _f.Db(db => db.AuditLog.AnyAsync(a => a.Action == "RETRIEVE" && a.EntityId == cellId), tenantA.TenantId));

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Problem(await adminB.GetAsync($"{Base}/biobank/cells/{cell1}/disposal-act"), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/biobank/cells/{cell1}/retrieve", new { reason = "чужа" }), HttpStatusCode.NotFound);

        var demo = _f.As(DemoDataSeeder.Registrar);
        await Problem(await demo.PostAsJsonAsync($"{Base}/biobank/cells/{cell1}/retrieve", new { reason = "x" }), HttpStatusCode.Forbidden);
        await Problem(await demo.GetAsync($"{Base}/biobank/cells/{cell1}/disposal-act"), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Courier).GetAsync($"{Base}/biobank/cells/{cell1}/disposal-act"), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/biobank/cells/{cell1}/retrieve", new { reason = "x" }), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Technician).GetAsync($"{Base}/biobank/cells/{cell1}/disposal-act"), HttpStatusCode.NotFound);
        await Problem(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Base}/biobank/cells/{cell1}/retrieve", new { reason = "x" }), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Consumption_report_and_lots_by_result_include_manual_write_offs_and_stay_in_the_tenant()
    {
        var tag = Tag();
        var tenantA = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenantA);
        var lab = await TenantLabAsync(admin, tag);
        await Json(await admin.PutAsJsonAsync($"{Base}/settings/lab", new { reagentWriteOff = true }));
        var lot = await Json(await admin.PostAsJsonAsync($"{Base}/reagents/lots", new
        {
            analyzerId = lab.AnalyzerId, testCode = "CRP", reagentName = "Реагент CRP", lotNumber = "CRP-" + tag, testsInitial = 20, testsRemaining = 20, minimumTests = 15,
            expiryDate = DateTime.UtcNow.AddDays(200), isActive = true, unitsPerTest = 1
        }));
        var lotId = S(lot["id"]);
        var (_, testId, _) = await OrderAsync(admin, lab.PatientId);
        await Json(await admin.PutAsJsonAsync($"{Base}/results/{testId}", new { numericValue = 3.1, analyzerId = lab.AnalyzerId }));

        var link = (await Json(await admin.GetAsync($"{Base}/reagents/by-result/{testId}"))).AsArray();
        Assert.Single(link);
        Assert.Equal("CRP-" + tag, S(link[0]!["lotNumber"]));
        Assert.Equal("AUTO", S(link[0]!["kind"]));

        await Problem(await admin.PostAsJsonAsync($"{Base}/reagents/lots/{lotId}/consume", new { tests = 25 }), HttpStatusCode.Conflict);
        await Problem(await admin.PostAsJsonAsync($"{Base}/reagents/lots/{lotId}/consume", new { tests = 0 }), HttpStatusCode.BadRequest);
        var consumed = await Json(await admin.PostAsJsonAsync($"{Base}/reagents/lots/{lotId}/consume", new { tests = 5 }));
        Assert.Equal(14, consumed["testsRemaining"]!.GetValue<int>());
        Assert.Contains("мінімум 15", S(consumed["warning"]));
        Assert.Equal(0, consumed["shortfall"]!.GetValue<int>());
        var emptied = await Json(await admin.PostAsJsonAsync($"{Base}/reagents/lots/{lotId}/consume", new { tests = 14 }));
        Assert.Contains("вичерпано", S(emptied["warning"]));

        var rep = await Json(await admin.GetAsync($"{Base}/reagents/consumption?lotId={lotId}"));
        Assert.Equal(20, rep["totals"]!["units"]!.GetValue<int>());
        Assert.Equal(3, rep["totals"]!["records"]!.GetValue<int>());
        var byLot = rep["byLot"]!.AsArray().Single()!;
        Assert.Equal(1, byLot["auto"]!.GetValue<int>());
        Assert.Equal(2, byLot["manual"]!.GetValue<int>());
        Assert.Equal(0, byLot["remaining"]!.GetValue<int>());
        Assert.True(byLot["belowMinimum"]!.GetValue<bool>());
        Assert.Equal(new[] { "MANUAL", "MANUAL", "AUTO" }, rep["items"]!.AsArray().Select(i => S(i!["kind"])));
        var today = await Json(await admin.GetAsync($"{Base}/reagents/consumption?testCode=CRP&from={DateTime.UtcNow:yyyy-MM-dd}&to={DateTime.UtcNow:yyyy-MM-dd}"));
        Assert.Equal(20, today["totals"]!["units"]!.GetValue<int>());
        var past = await Json(await admin.GetAsync($"{Base}/reagents/consumption?lotId={lotId}&from=2020-01-01&to=2020-01-31"));
        Assert.Equal(0, past["totals"]!["records"]!.GetValue<int>());
        Assert.Equal(2, await _f.Db(db => db.ReagentConsumptions.CountAsync(c => c.Kind == "MANUAL" && c.LotId == lotId), tenantA.TenantId));

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        Assert.Equal(0, (await Json(await adminB.GetAsync($"{Base}/reagents/consumption")))["totals"]!["records"]!.GetValue<int>());
        Assert.Equal(0, (await Json(await adminB.GetAsync($"{Base}/reagents/consumption?lotId={lotId}")))["totals"]!["records"]!.GetValue<int>());
        Assert.Empty((await Json(await adminB.GetAsync($"{Base}/reagents/by-result/{testId}"))).AsArray());
        await Problem(await adminB.PostAsJsonAsync($"{Base}/reagents/lots/{lotId}/consume", new { tests = 1 }), HttpStatusCode.NotFound);
        Assert.Equal(0, await _f.Db(db => db.ReagentConsumptions.CountAsync(), tenantB.TenantId));

        await Problem(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Base}/reagents/consumption"), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Courier).GetAsync($"{Base}/reagents/by-result/{testId}"), HttpStatusCode.Forbidden);
        Assert.True((await _f.As(DemoDataSeeder.Technician).GetAsync($"{Base}/reagents/consumption")).IsSuccessStatusCode);
        Assert.True((await _f.As(DemoDataSeeder.Doctor).GetAsync($"{Base}/reagents/by-result/{testId}")).IsSuccessStatusCode);
    }
}
