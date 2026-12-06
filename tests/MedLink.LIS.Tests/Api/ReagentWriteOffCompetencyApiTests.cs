using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ReagentWriteOffCompetencyApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public ReagentWriteOffCompetencyApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task Problem(HttpResponseMessage r, HttpStatusCode status, string? code = null)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        if (code != null) Assert.Equal(code, JsonNode.Parse(text)!["code"]!.GetValue<string>());
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static string Tag() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private sealed record TenantLab(string AnalyzerId, string AnalyzerCode, string PatientId);

    private static async Task<TenantLab> TenantLabAsync(HttpClient admin, string tag)
    {
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code = "CRP", name = "С-реактивний білок " + tag, unit = "мг/л", decimalPlaces = 1, biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM" }));
        var type = (await Json(await admin.GetAsync($"{Base}/dictionaries/analyzer-types?pageSize=1")))["items"]![0]!;
        var analyzer = await Json(await admin.PostAsJsonAsync($"{Base}/analyzers", new
        {
            code = "BIO-" + tag, name = "Біохімічний аналізатор " + tag, analyzerTypeId = type["id"]!.GetValue<int>(), connectionMode = "TCP", tcpHost = "127.0.0.1", tcpPort = 5190,
            parameterMap = new[] { new { analyzerCode = "CRP", testCode = "CRP", factor = 1.0, offset = 0.0 } }
        }));
        var patient = await Json(await admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Реагентна", firstName = "Пацієнтка " + tag, birthDate = "1975-06-07", gender = "F" }));
        return new TenantLab(S(analyzer["id"]), S(analyzer["code"]), S(patient["id"]));
    }

    private static async Task<string> OrderTestAsync(HttpClient admin, string patientId)
    {
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId, testIds = new[] { "CRP" } }));
        foreach (var s in order["samples"]!.AsArray())
        {
            await Json(await admin.PostAsJsonAsync($"{Base}/samples/{S(s!["barcode"])}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
            await Json(await admin.PostAsJsonAsync($"{Base}/samples/{S(s["barcode"])}/receive", new { }));
        }
        var detail = await Json(await admin.GetAsync($"{Base}/orders/{S(order["id"])}"));
        return S(detail["tests"]![0]!["id"]);
    }

    private static async Task<JsonNode> LotAsync(HttpClient admin, string analyzerId, string lotNumber, int initial, int remaining, int minimum, bool active, int units = 1, int expiryDays = 200) =>
        await Json(await admin.PostAsJsonAsync($"{Base}/reagents/lots", new
        {
            analyzerId, testCode = "CRP", reagentName = "Реагент CRP", lotNumber, testsInitial = initial, testsRemaining = remaining, minimumTests = minimum,
            expiryDate = DateTime.UtcNow.AddDays(expiryDays), isActive = active, unitsPerTest = units
        }));

    private static async Task<JsonNode> LotNow(HttpClient c, string id) => await Json(await c.GetAsync($"{Base}/reagents/lots/{id}"));

    private static Task<HttpResponseMessage> Enter(HttpClient c, string id, double value, string analyzerId) =>
        c.PutAsJsonAsync($"{Base}/results/{id}", new { numericValue = value, analyzerId, reasonCode = "TYPO" });   // причина діє лише при зміні наявного значення

    [Fact]
    public async Task Lot_runs_out_switches_to_the_next_lot_and_a_shortfall_only_warns_in_the_tenant_that_has_write_off_on()
    {
        var tenantA = await _f.CreateTenantAsync();
        var tenantB = await _f.CreateTenantAsync();
        var adminA = await _f.AsAsync(tenantA);
        var adminB = await _f.AsAsync(tenantB);
        var a = await TenantLabAsync(adminA, "A" + Tag());
        var b = await TenantLabAsync(adminB, "B" + Tag());
        var settings = await Json(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { reagentWriteOff = true }));
        Assert.True(settings["reagentWriteOff"]!.GetValue<bool>());
        Assert.True((await Json(await adminA.GetAsync($"{Base}/context/me")))["clinic"]!["reagentWriteOff"]!.GetValue<bool>());
        Assert.False((await Json(await adminB.GetAsync($"{Base}/context/me")))["clinic"]!["reagentWriteOff"]!.GetValue<bool>());

        var lotA = await LotAsync(adminA, a.AnalyzerId, "CRP-A1", 3, 2, 1, true);
        var lotB = await LotAsync(adminA, a.AnalyzerId, "CRP-B1", 100, 100, 10, false);
        Assert.Equal(1, lotA["unitsPerTest"]!.GetValue<int>());
        var lotOther = await LotAsync(adminB, b.AnalyzerId, "CRP-A1", 3, 2, 1, true);

        var r1 = await Json(await Enter(adminA, await OrderTestAsync(adminA, a.PatientId), 2.0, a.AnalyzerId));
        Assert.Equal("CRP-A1", S(r1["reagentLotNumber"]));
        Assert.Equal(1, (await LotNow(adminA, S(lotA["id"])))["testsRemaining"]!.GetValue<int>());
        Assert.Contains(r1["warnings"]!.AsArray().Select(S), w => w.Contains("Залишок реагенту"));

        var r2 = await Json(await Enter(adminA, await OrderTestAsync(adminA, a.PatientId), 2.0, a.AnalyzerId));
        Assert.Equal("CRP-A1", S(r2["reagentLotNumber"]));
        Assert.Contains(r2["warnings"]!.AsArray().Select(S), w => w.Contains("активовано лот CRP-B1"));
        Assert.False((await LotNow(adminA, S(lotA["id"])))["isActive"]!.GetValue<bool>());
        Assert.True((await LotNow(adminA, S(lotB["id"])))["isActive"]!.GetValue<bool>());

        var t3 = await OrderTestAsync(adminA, a.PatientId);
        var r3 = await Json(await Enter(adminA, t3, 2.0, a.AnalyzerId));
        Assert.Equal("CRP-B1", S(r3["reagentLotNumber"]));
        Assert.Equal(99, (await LotNow(adminA, S(lotB["id"])))["testsRemaining"]!.GetValue<int>());
        await Json(await Enter(adminA, t3, 2.2, a.AnalyzerId));
        Assert.Equal(99, (await LotNow(adminA, S(lotB["id"])))["testsRemaining"]!.GetValue<int>());
        await Json(await adminA.PostAsJsonAsync($"{Base}/results/{t3}/rerun", new { reason = "контроль" }));
        await Json(await Enter(adminA, t3, 2.1, a.AnalyzerId));
        Assert.Equal(98, (await LotNow(adminA, S(lotB["id"])))["testsRemaining"]!.GetValue<int>());
        Assert.Equal(new[] { "AUTO", "RERUN" }, await _f.Db(db => db.ReagentConsumptions.AsNoTracking().Where(c => c.OrderTestId == t3).OrderBy(c => c.At).Select(c => c.Kind).ToListAsync(), tenantA.TenantId));

        var empty = await LotAsync(adminA, a.AnalyzerId, "CRP-EMPTY", 10, 0, 5, true, units: 2);
        await Json(await adminA.PutAsJsonAsync($"{Base}/reagents/lots/{S(lotB["id"])}", new
        {
            analyzerId = a.AnalyzerId, testCode = "CRP", reagentName = "Реагент CRP", lotNumber = "CRP-B1", testsInitial = 100, testsRemaining = 0, minimumTests = 10, expiryDate = DateTime.UtcNow.AddDays(200), isActive = false, unitsPerTest = 1
        }));
        var t4 = await OrderTestAsync(adminA, a.PatientId);
        var short4 = await Json(await Enter(adminA, t4, 2.5, a.AnalyzerId));
        Assert.Equal(2.5, short4["numericValue"]!.GetValue<double>());
        Assert.Contains(short4["warnings"]!.AsArray().Select(S), w => w.Contains("не вистачає"));
        Assert.Equal(0, (await LotNow(adminA, S(empty["id"])))["testsRemaining"]!.GetValue<int>());
        var shortRow = await _f.Db(db => db.ReagentConsumptions.AsNoTracking().Where(c => c.OrderTestId == t4).Select(c => new { c.Units, c.Shortfall }).SingleAsync(), tenantA.TenantId);
        Assert.Equal(0, shortRow.Units);
        Assert.Equal(2, shortRow.Shortfall);

        var rb = await Json(await Enter(adminB, await OrderTestAsync(adminB, b.PatientId), 2.0, b.AnalyzerId));
        Assert.Null(rb["reagentLotNumber"]);
        Assert.Empty(rb["warnings"]!.AsArray());
        Assert.Equal(2, (await LotNow(adminB, S(lotOther["id"])))["testsRemaining"]!.GetValue<int>());
        Assert.Equal(0, await _f.Db(db => db.ReagentConsumptions.AsNoTracking().CountAsync(), tenantB.TenantId));
        await Problem(await adminB.GetAsync($"{Base}/reagents/lots/{S(lotA["id"])}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Strict_competency_mode_refuses_verification_without_a_permit_and_an_expired_permit_blocks_in_expired_mode()
    {
        var tenantA = await _f.CreateTenantAsync();
        var tenantB = await _f.CreateTenantAsync();
        var adminA = await _f.AsAsync(tenantA);
        var adminB = await _f.AsAsync(tenantB);
        var a = await TenantLabAsync(adminA, "A" + Tag());
        var b = await TenantLabAsync(adminB, "B" + Tag());
        await Problem(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { competencyCheckMode = "SOMETIMES" }), HttpStatusCode.BadRequest);
        Assert.Equal("STRICT", S((await Json(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { competencyCheckMode = "strict" })))["competencyCheckMode"]));

        var t1 = await OrderTestAsync(adminA, a.PatientId);
        await Json(await adminA.PutAsJsonAsync($"{Base}/results/{t1}", new { numericValue = 2.0, comment = "ручне" }));
        await Problem(await adminA.PostAsJsonAsync($"{Base}/results/{t1}/verify", new { }), HttpStatusCode.Conflict, "COMPETENCY_REQUIRED");
        var batch = await Json(await adminA.PostAsJsonAsync($"{Base}/results/verify-batch", new { orderTestIds = new[] { t1 }, confirmedAbnormalIds = new[] { t1 } }));
        Assert.Equal(0, batch["verified"]!.GetValue<int>());

        var tb = await OrderTestAsync(adminB, b.PatientId);
        await Json(await adminB.PutAsJsonAsync($"{Base}/results/{tb}", new { numericValue = 2.0 }));
        Assert.Equal("VERIFIED", S((await Json(await adminB.PostAsJsonAsync($"{Base}/results/{tb}/verify", new { })))["status"]));

        await _f.Db(async db =>
        {
            db.Competencies.Add(new LabStaffCompetency { EmployeeId = tenantA.EmployeeId, Kind = "TEST", TargetCode = "CRP", ValidUntil = DateTime.UtcNow.AddDays(-1), IsActive = true });
            await db.SaveChangesAsync();
            return 0;
        }, tenantA.TenantId);
        await Problem(await adminA.PostAsJsonAsync($"{Base}/results/{t1}/verify", new { }), HttpStatusCode.Conflict, "COMPETENCY_EXPIRED");
        await Json(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { competencyCheckMode = "EXPIRED" }));
        await Problem(await adminA.PostAsJsonAsync($"{Base}/results/{t1}/verify", new { }), HttpStatusCode.Conflict, "COMPETENCY_EXPIRED");

        await _f.Db(async db =>
        {
            var c = await db.Competencies.SingleAsync(x => x.EmployeeId == tenantA.EmployeeId && x.TargetCode == "CRP");
            c.ValidUntil = DateTime.UtcNow.AddYears(1);
            db.Competencies.Add(new LabStaffCompetency { EmployeeId = tenantA.EmployeeId, Kind = "ANALYZER", TargetCode = a.AnalyzerCode, ValidUntil = DateTime.UtcNow.AddYears(1), IsActive = true });
            await db.SaveChangesAsync();
            return 0;
        }, tenantA.TenantId);
        await Json(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { competencyCheckMode = "STRICT" }));
        Assert.Equal("VERIFIED", S((await Json(await adminA.PostAsJsonAsync($"{Base}/results/{t1}/verify", new { })))["status"]));
        Assert.Equal(0, await _f.Db(db => db.Competencies.AsNoTracking().CountAsync(), tenantB.TenantId));
    }

    [Fact]
    public async Task Only_a_settings_admin_switches_write_off_and_the_competency_mode()
    {
        await Problem(await _f.As(DemoDataSeeder.Doctor).PutAsJsonAsync($"{Base}/settings/lab", new { reagentWriteOff = true }), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Technician).PutAsJsonAsync($"{Base}/settings/lab", new { competencyCheckMode = "STRICT" }), HttpStatusCode.Forbidden);
        var current = await Json(await _f.As(DemoDataSeeder.Admin).GetAsync($"{Base}/settings/lab"));
        Assert.Equal("OFF", S(current["competencyCheckMode"]));
    }
}
