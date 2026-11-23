using System.Net;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class CalibrationJournalApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public CalibrationJournalApiTests(LisApiFactory f) => _f = f;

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

    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static string Tag() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private sealed record TenantLab(string AnalyzerId, string PatientId, HttpClient? Connector);

    private static object Cal(string analyzerId, string? testCode, string calibratorLot, int? validDays = 30, DateTime? performed = null, bool accepted = true, string? reason = null, string? reagentLotId = null) =>
        new { analyzerId, testCode, calibratorLot, calibratorName = "Калібратор " + calibratorLot, performedAt = performed, calibrationValue = 1.02, unit = "мг/л", accepted, rejectReason = reason, validDays, reagentLotId };

    private async Task<TenantLab> TenantLabAsync(HttpClient admin, string tag, bool withConnector = false)
    {
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        foreach (var (code, name) in new[] { ("CRP", "С-реактивний білок "), ("ALB", "Альбумін ") })
            await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code, name = name + tag, unit = "мг/л", decimalPlaces = 1, biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM" }));
        var type = (await Json(await admin.GetAsync($"{Base}/dictionaries/analyzer-types?pageSize=1")))["items"]![0]!;
        string? connectorId = null;
        HttpClient? connector = null;
        if (withConnector)
        {
            var created = await Json(await admin.PostAsJsonAsync($"{Base}/connectors", new { name = "Коннектор " + tag, pollIntervalSec = 30, heartbeatIntervalSec = 30 }));
            var registered = await Json(await _f.CreateClient().PostAsJsonAsync($"{Base}/connector/register", new { installKey = S(created["installKey"]), hostName = "CAL-" + tag, osDescription = "Windows 11", version = "4.0.0" }));
            connector = _f.CreateClient();
            connector.DefaultRequestHeaders.Add("X-MedLink-ApiKey", S(registered["apiKey"]));
            connectorId = S(created["id"]);
        }
        var analyzer = await Json(await admin.PostAsJsonAsync($"{Base}/analyzers", new
        {
            code = "CAL-" + tag, name = "Аналізатор калібрування " + tag, analyzerTypeId = type["id"]!.GetValue<int>(), connectorId, connectionMode = "TCP", tcpHost = "127.0.0.1", tcpPort = 5191,
            parameterMap = new[] { new { analyzerCode = "CRP", testCode = "CRP", factor = 1.0, offset = 0.0 }, new { analyzerCode = "ALB", testCode = "ALB", factor = 1.0, offset = 0.0 } }
        }));
        var patient = await Json(await admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Калібрувальна", firstName = "Пацієнтка " + tag, birthDate = "1971-03-04", gender = "F" }));
        return new TenantLab(S(analyzer["id"]), S(patient["id"]), connector);
    }

    private static async Task<(string TestId, string Barcode)> OrderTestAsync(HttpClient admin, string patientId, string testCode = "CRP")
    {
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId, testIds = new[] { testCode } }));
        var barcode = S(order["samples"]![0]!["barcode"]);
        foreach (var s in order["samples"]!.AsArray())
        {
            await Json(await admin.PostAsJsonAsync($"{Base}/samples/{S(s!["barcode"])}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
            await Json(await admin.PostAsJsonAsync($"{Base}/samples/{S(s["barcode"])}/receive", new { }));
        }
        var detail = await Json(await admin.GetAsync($"{Base}/orders/{S(order["id"])}"));
        return (S(detail["tests"]![0]!["id"]), barcode);
    }

    private static Task<HttpResponseMessage> Enter(HttpClient c, string id, double value, string analyzerId) =>
        c.PutAsJsonAsync($"{Base}/results/{id}", new { numericValue = value, analyzerId });

    private static async Task<JsonNode> Check(HttpClient c, string analyzerId, string testCode) =>
        await Json(await c.GetAsync($"{Base}/calibrations/check?analyzerId={analyzerId}&testCode={testCode}"));

    [Fact]
    public async Task Calibration_journal_validates_entries_tracks_the_reagent_lot_and_keeps_each_tenant_apart()
    {
        var tenantA = await _f.CreateTenantAsync();
        var tenantB = await _f.CreateTenantAsync();
        var adminA = await _f.AsAsync(tenantA);
        var adminB = await _f.AsAsync(tenantB);
        var a = await TenantLabAsync(adminA, "A" + Tag());
        var b = await TenantLabAsync(adminB, "B" + Tag());

        await Problem(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal("no-analyzer", "CRP", "CAL-1")), HttpStatusCode.BadRequest);
        await Problem(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(b.AnalyzerId, "CRP", "CAL-1")), HttpStatusCode.BadRequest);
        await Problem(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, "NO_SUCH_TEST", "CAL-1")), HttpStatusCode.BadRequest);
        await Problem(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, "CRP", "")), HttpStatusCode.BadRequest);
        await Problem(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, "CRP", "CAL-1", validDays: null)), HttpStatusCode.BadRequest);
        await Problem(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, "CRP", "CAL-1", accepted: false)), HttpStatusCode.BadRequest);
        await Problem(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, "CRP", "CAL-1", performed: DateTime.UtcNow.AddDays(2))), HttpStatusCode.BadRequest);
        await Problem(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, "CRP", "CAL-1", reagentLotId: "no-lot")), HttpStatusCode.BadRequest);

        var otherAnalyzer = await Json(await adminA.PostAsJsonAsync($"{Base}/analyzers", new
        {
            code = "OTH-" + Tag(), name = "Інший аналізатор", analyzerTypeId = (await Json(await adminA.GetAsync($"{Base}/dictionaries/analyzer-types?pageSize=1")))["items"]![0]!["id"]!.GetValue<int>(), connectionMode = "TCP", tcpHost = "127.0.0.1", tcpPort = 5192
        }));
        var foreignLot = await Json(await adminA.PostAsJsonAsync($"{Base}/reagents/lots", new { analyzerId = S(otherAnalyzer["id"]), reagentName = "Чужий реагент", lotNumber = "FOREIGN-1", testsInitial = 100, expiryDate = DateTime.UtcNow.AddMonths(6) }));
        await Problem(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, "CRP", "CAL-1", reagentLotId: S(foreignLot["id"]))), HttpStatusCode.BadRequest);
        var lotB = await Json(await adminB.PostAsJsonAsync($"{Base}/reagents/lots", new { analyzerId = b.AnalyzerId, testCode = "CRP", reagentName = "Реагент B", lotNumber = "LOT-B", testsInitial = 100, expiryDate = DateTime.UtcNow.AddMonths(6) }));
        await Problem(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, "CRP", "CAL-1", reagentLotId: S(lotB["id"]))), HttpStatusCode.BadRequest);
        var lot = await Json(await adminA.PostAsJsonAsync($"{Base}/reagents/lots", new { analyzerId = a.AnalyzerId, testCode = "CRP", reagentName = "CRP latex", lotNumber = "CRP-LOT-CAL", testsInitial = 200, expiryDate = DateTime.UtcNow.AddMonths(6) }));
        var lotId = S(lot["id"]);

        var created = await Json(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, "CRP", "CAL-LOT-77", reagentLotId: lotId)));
        var id = S(created["id"]);
        Assert.Equal("VALID", S(created["status"]));
        Assert.Equal("Дійсне", S(created["statusText"]));
        Assert.Equal("CRP-LOT-CAL", S(created["reagentLotNumber"]));
        Assert.Equal(tenantA.EmployeeId, S(created["performedById"]));
        Assert.True(created["daysLeft"]!.GetValue<int>() >= 29);
        Assert.Equal(created["validUntil"]!.GetValue<DateTime>(), created["nextDueAt"]!.GetValue<DateTime>());

        Assert.Contains((await Json(await adminA.GetAsync($"{Base}/calibrations?analyzerId={a.AnalyzerId}&testCode=CRP"))).AsArray(), c => S(c!["id"]) == id);
        Assert.Empty((await Json(await adminA.GetAsync($"{Base}/calibrations?analyzerId={a.AnalyzerId}&testCode=CRP&status=EXPIRED"))).AsArray());
        Assert.Contains((await Json(await adminA.GetAsync($"{Base}/calibrations/summary?analyzerId={a.AnalyzerId}"))).AsArray(), c => S(c!["id"]) == id);
        var check = await Check(adminA, a.AnalyzerId, "CRP");
        Assert.Equal("VALID", S(check["status"]));
        Assert.False(check["isProblem"]!.GetValue<bool>());
        Assert.Equal(id, S(check["calibrationId"]));

        await Problem(await adminB.GetAsync($"{Base}/calibrations/{id}"), HttpStatusCode.NotFound);
        await Problem(await adminB.PutAsJsonAsync($"{Base}/calibrations/{id}", new { comment = "чужий" }), HttpStatusCode.NotFound);
        await Problem(await adminB.DeleteAsync($"{Base}/calibrations/{id}?reason=чужий"), HttpStatusCode.NotFound);
        Assert.Empty((await Json(await adminB.GetAsync($"{Base}/calibrations"))).AsArray());
        Assert.Empty((await Json(await adminB.GetAsync($"{Base}/calibrations/summary"))).AsArray());
        Assert.Equal("NONE", S((await Check(adminB, a.AnalyzerId, "CRP"))["status"]));

        await Json(await adminA.PutAsJsonAsync($"{Base}/reagents/lots/{lotId}", new { analyzerId = a.AnalyzerId, testCode = "CRP", reagentName = "CRP latex", lotNumber = "CRP-LOT-CAL", testsInitial = 200, expiryDate = DateTime.UtcNow.AddMonths(6), isActive = false }));
        var lotBad = await Check(adminA, a.AnalyzerId, "CRP");
        Assert.Equal("LOT_INVALID", S(lotBad["status"]));
        Assert.True(lotBad["isProblem"]!.GetValue<bool>());
        Assert.Contains("CRP-LOT-CAL", S(lotBad["message"]));

        var nextDue = DateTime.UtcNow.AddDays(20).Date;
        var upd = await Json(await adminA.PutAsJsonAsync($"{Base}/calibrations/{id}", new { comment = "Уточнено лаборантом", nextDueAt = nextDue }));
        Assert.Equal("Уточнено лаборантом", S(upd["comment"]));
        Assert.StartsWith(nextDue.ToString("yyyy-MM-dd"), S(upd["nextDueAt"]));
        Assert.Equal("CAL-LOT-77", S(upd["calibratorLot"]));

        Assert.Equal(1, await _f.Db(db => db.Calibrations.AsNoTracking().CountAsync(), tenantA.TenantId));
        Assert.Equal(0, await _f.Db(db => db.Calibrations.AsNoTracking().CountAsync(), tenantB.TenantId));

        await Problem(await adminA.DeleteAsync($"{Base}/calibrations/{id}"), HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.NoContent, (await adminA.DeleteAsync($"{Base}/calibrations/{id}?reason=Внесено помилково")).StatusCode);
        await Problem(await adminA.GetAsync($"{Base}/calibrations/{id}"), HttpStatusCode.NotFound);
        Assert.Equal("NONE", S((await Check(adminA, a.AnalyzerId, "CRP"))["status"]));
        Assert.Empty((await Json(await adminA.GetAsync($"{Base}/calibrations"))).AsArray());

        var audit = (await Json(await adminA.GetAsync($"{Base}/audit?entity=lab_calibration"))).ToJsonString(Relaxed);
        Assert.Contains("CREATE", audit);
        Assert.Contains("UPDATE", audit);
        Assert.Contains("SOFT_DELETE", audit);
        Assert.Contains("Внесено помилково", audit);
        Assert.DoesNotContain("lab_calibration", (await Json(await adminB.GetAsync($"{Base}/audit?entity=lab_calibration"))).ToJsonString());
    }

    [Fact]
    public async Task Calibration_rights_follow_the_roles_of_the_journal()
    {
        var registrar = _f.As(DemoDataSeeder.Registrar);
        var courier = _f.As(DemoDataSeeder.Courier);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var missing = Guid.NewGuid().ToString();

        foreach (var denied in new[] { registrar, courier, nurse })
        {
            await Problem(await denied.GetAsync($"{Base}/calibrations"), HttpStatusCode.Forbidden);
            await Problem(await denied.GetAsync($"{Base}/calibrations/summary"), HttpStatusCode.Forbidden);
            await Problem(await denied.GetAsync($"{Base}/calibrations/check?analyzerId={missing}&testCode=GLU"), HttpStatusCode.Forbidden);
            await Problem(await denied.GetAsync($"{Base}/calibrations/{missing}"), HttpStatusCode.Forbidden);
            await Problem(await denied.PostAsJsonAsync($"{Base}/calibrations", Cal(missing, "GLU", "CAL-R")), HttpStatusCode.Forbidden);
            await Problem(await denied.PutAsJsonAsync($"{Base}/calibrations/{missing}", new { comment = "x" }), HttpStatusCode.Forbidden);
            await Problem(await denied.DeleteAsync($"{Base}/calibrations/{missing}?reason=x"), HttpStatusCode.Forbidden);
        }

        foreach (var staff in new[] { tech, doctor })
        {
            await Json(await staff.GetAsync($"{Base}/calibrations"));
            await Json(await staff.GetAsync($"{Base}/calibrations/summary"));
            Assert.Equal("NONE", S((await Json(await staff.GetAsync($"{Base}/calibrations/check?analyzerId={missing}&testCode=GLU")))["status"]));
            await Problem(await staff.GetAsync($"{Base}/calibrations/{missing}"), HttpStatusCode.NotFound);
            await Problem(await staff.PostAsJsonAsync($"{Base}/calibrations", Cal(missing, "GLU", "CAL-R")), HttpStatusCode.BadRequest);
            await Problem(await staff.PutAsJsonAsync($"{Base}/calibrations/{missing}", new { comment = "x" }), HttpStatusCode.NotFound);
        }
        await Problem(await tech.DeleteAsync($"{Base}/calibrations/{missing}?reason=x"), HttpStatusCode.Forbidden);
        await Problem(await doctor.DeleteAsync($"{Base}/calibrations/{missing}?reason=x"), HttpStatusCode.NotFound);
        await Problem(await tech.PutAsJsonAsync($"{Base}/settings/lab", new { blockOnExpiredCalibration = true }), HttpStatusCode.Forbidden);
        await Problem(await doctor.PutAsJsonAsync($"{Base}/settings/lab", new { calibrationWarnDays = 3 }), HttpStatusCode.Forbidden);
        var settings = await Json(await _f.As(DemoDataSeeder.Admin).GetAsync($"{Base}/settings/lab"));
        Assert.False(settings["blockOnExpiredCalibration"]!.GetValue<bool>());
        Assert.Equal(7, settings["calibrationWarnDays"]!.GetValue<int>());
    }

    [Fact]
    public async Task Expiring_calibration_reminds_by_the_tenant_warn_days_and_expired_rejected_and_general_entries_set_the_status()
    {
        var tenantA = await _f.CreateTenantAsync();
        var tenantB = await _f.CreateTenantAsync();
        var adminA = await _f.AsAsync(tenantA);
        var adminB = await _f.AsAsync(tenantB);
        var a = await TenantLabAsync(adminA, "A" + Tag());
        var b = await TenantLabAsync(adminB, "B" + Tag());

        Assert.Equal("NONE", S((await Check(adminA, a.AnalyzerId, "ALB"))["status"]));
        var expired = await Json(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, "ALB", "OLD", performed: DateTime.UtcNow.AddDays(-40), validDays: 30)));
        Assert.Equal("EXPIRED", S(expired["status"]));
        Assert.Equal("Протерміноване", S(expired["statusText"]));
        var c1 = await Check(adminA, a.AnalyzerId, "ALB");
        Assert.Equal("EXPIRED", S(c1["status"]));
        Assert.True(c1["isProblem"]!.GetValue<bool>());
        Assert.False(c1["blocking"]!.GetValue<bool>());
        Assert.Contains("протерміноване", S(c1["message"]));

        await Json(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, null, "GEN", validDays: 90)));
        Assert.Equal("VALID", S((await Check(adminA, a.AnalyzerId, "CRP"))["status"]));
        Assert.Equal("EXPIRED", S((await Check(adminA, a.AnalyzerId, "ALB"))["status"]));

        await Json(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, "ALB", "NEW", validDays: 5)));
        var expiring = await Check(adminA, a.AnalyzerId, "ALB");
        Assert.Equal("EXPIRING", S(expiring["status"]));
        Assert.False(expiring["isProblem"]!.GetValue<bool>());
        Assert.Contains("спливає", S(expiring["message"]));
        Assert.Contains((await Json(await adminA.GetAsync($"{Base}/calibrations/summary?analyzerId={a.AnalyzerId}"))).AsArray(), c => S(c!["status"]) == "EXPIRING" && S(c["testCode"]) == "ALB");

        Assert.Equal(3, (await Json(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { calibrationWarnDays = 3 })))["calibrationWarnDays"]!.GetValue<int>());
        Assert.Equal("VALID", S((await Check(adminA, a.AnalyzerId, "ALB"))["status"]));
        Assert.Equal(90, (await Json(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { calibrationWarnDays = 200 })))["calibrationWarnDays"]!.GetValue<int>());
        Assert.Equal("EXPIRING", S((await Check(adminA, a.AnalyzerId, "CRP"))["status"]));
        Assert.Equal(0, (await Json(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { calibrationWarnDays = -4 })))["calibrationWarnDays"]!.GetValue<int>());
        Assert.Equal("VALID", S((await Check(adminA, a.AnalyzerId, "ALB"))["status"]));
        await Json(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { calibrationWarnDays = 7 }));

        await Json(await adminB.PostAsJsonAsync($"{Base}/calibrations", Cal(b.AnalyzerId, "ALB", "NEW-B", validDays: 5)));
        await Json(await adminB.PutAsJsonAsync($"{Base}/settings/lab", new { calibrationWarnDays = 2 }));
        Assert.Equal("VALID", S((await Check(adminB, b.AnalyzerId, "ALB"))["status"]));
        Assert.Equal("EXPIRING", S((await Check(adminA, a.AnalyzerId, "ALB"))["status"]));
        Assert.Equal(7, (await Json(await adminA.GetAsync($"{Base}/settings/lab")))["calibrationWarnDays"]!.GetValue<int>());

        await Json(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, "ALB", "BAD", validDays: 30, accepted: false, reason: "Не пройшов критерії приймання")));
        var rej = await Check(adminA, a.AnalyzerId, "ALB");
        Assert.Equal("REJECTED", S(rej["status"]));
        Assert.True(rej["isProblem"]!.GetValue<bool>());
        Assert.Contains("не прийнято", S(rej["message"]));
        var onlyRej = (await Json(await adminA.GetAsync($"{Base}/calibrations?analyzerId={a.AnalyzerId}&status=REJECTED"))).AsArray();
        Assert.Single(onlyRej);
        Assert.Equal("Не пройшов критерії приймання", S(onlyRej[0]!["rejectReason"]));
        Assert.Equal(4, (await Json(await adminA.GetAsync($"{Base}/calibrations?analyzerId={a.AnalyzerId}"))).AsArray().Count);
        Assert.Equal(2, (await Json(await adminA.GetAsync($"{Base}/calibrations/summary?analyzerId={a.AnalyzerId}"))).AsArray().Count);
        Assert.Single((await Json(await adminB.GetAsync($"{Base}/calibrations"))).AsArray());
        Assert.Equal(4, await _f.Db(db => db.Calibrations.AsNoTracking().CountAsync(), tenantA.TenantId));
        Assert.Equal(1, await _f.Db(db => db.Calibrations.AsNoTracking().CountAsync(), tenantB.TenantId));
    }

    [Fact]
    public async Task Blocking_on_refuses_manual_entry_and_verification_without_override_while_blocking_off_only_warns()
    {
        var tenantA = await _f.CreateTenantAsync();
        var tenantB = await _f.CreateTenantAsync();
        var adminA = await _f.AsAsync(tenantA);
        var adminB = await _f.AsAsync(tenantB);
        var a = await TenantLabAsync(adminA, "A" + Tag(), withConnector: true);
        var b = await TenantLabAsync(adminB, "B" + Tag());

        var clean = await Json(await Enter(adminA, (await OrderTestAsync(adminA, a.PatientId, "ALB")).TestId, 40.0, a.AnalyzerId));
        Assert.Null(clean["calibrationWarning"]);

        await Json(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, "CRP", "EXP-1", performed: DateTime.UtcNow.AddDays(-60), validDays: 30)));
        var t1 = (await OrderTestAsync(adminA, a.PatientId)).TestId;
        var row = await Json(await Enter(adminA, t1, 2.0, a.AnalyzerId));
        Assert.Contains("протерміноване", S(row["calibrationWarning"]));
        Assert.Equal("NEEDS_REVIEW", S(row["status"]));
        Assert.Contains("протерміноване", S(row["autoVerifyBlockReason"]));
        Assert.Contains("протерміноване", S((await Json(await adminA.GetAsync($"{Base}/results/{t1}")))["calibrationWarning"]));
        var batch = await Json(await adminA.PostAsJsonAsync($"{Base}/worklist/autoverify", new { orderTestIds = new[] { t1 } }));
        Assert.Equal(0, batch["verified"]!.GetValue<int>());
        Assert.Contains("протерміноване", batch["blocked"]!.ToJsonString(Relaxed));
        Assert.Contains("CALIBRATION_WARNING", (await Json(await adminA.GetAsync($"{Base}/audit?entity=lab_order_test&entityId={t1}"))).ToJsonString());
        var stored = await _f.Db(db => db.Results.AsNoTracking().Where(r => r.OrderTestId == t1).Select(r => new { r.CalibrationWarning, r.CalibrationId }).SingleAsync(), tenantA.TenantId);
        Assert.NotNull(stored.CalibrationWarning);
        Assert.NotNull(stored.CalibrationId);

        Assert.True((await Json(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { blockOnExpiredCalibration = true })))["blockOnExpiredCalibration"]!.GetValue<bool>());
        Assert.True((await Check(adminA, a.AnalyzerId, "CRP"))["blocking"]!.GetValue<bool>());
        var t2 = await OrderTestAsync(adminA, a.PatientId);
        await Problem(await Enter(adminA, t2.TestId, 2.0, a.AnalyzerId), HttpStatusCode.Conflict, "CALIBRATION_EXPIRED");
        await Json(await a.Connector!.PostAsJsonAsync($"{Base}/connector/results", new { analyzerId = a.AnalyzerId, receivedAt = DateTime.UtcNow, isQc = false, results = new[] { new { barcode = t2.Barcode, analyzerCode = "CRP", value = "2.4" } } }));
        var fromAnalyzer = await Json(await adminA.GetAsync($"{Base}/results/{t2.TestId}"));
        Assert.Equal("NEEDS_REVIEW", S(fromAnalyzer["status"]));
        Assert.Contains("протерміноване", S(fromAnalyzer["calibrationWarning"]));

        await Problem(await adminA.PostAsJsonAsync($"{Base}/results/{t1}/verify", new { comment = "ок" }), HttpStatusCode.Conflict, "CALIBRATION_EXPIRED");
        await Problem(await adminA.PostAsJsonAsync($"{Base}/results/{t1}/verify", new { @override = true }), HttpStatusCode.BadRequest);
        Assert.Equal("VERIFIED", S((await Json(await adminA.PostAsJsonAsync($"{Base}/results/{t1}/verify", new { @override = true, comment = "Калібрування виконано, запис у журнал буде внесено" })))["status"]));

        await Json(await adminB.PostAsJsonAsync($"{Base}/calibrations", Cal(b.AnalyzerId, "CRP", "EXP-B", performed: DateTime.UtcNow.AddDays(-60), validDays: 30)));
        Assert.False((await Check(adminB, b.AnalyzerId, "CRP"))["blocking"]!.GetValue<bool>());
        var tb = (await OrderTestAsync(adminB, b.PatientId)).TestId;
        var rowB = await Json(await Enter(adminB, tb, 2.0, b.AnalyzerId));
        Assert.Equal("NEEDS_REVIEW", S(rowB["status"]));
        Assert.Contains("протерміноване", S(rowB["calibrationWarning"]));
        Assert.Equal("VERIFIED", S((await Json(await adminB.PostAsJsonAsync($"{Base}/results/{tb}/verify", new { comment = "попередження" })))["status"]));

        await Json(await adminA.PostAsJsonAsync($"{Base}/calibrations", Cal(a.AnalyzerId, "CRP", "FRESH", validDays: 60)));
        Assert.False((await Check(adminA, a.AnalyzerId, "CRP"))["blocking"]!.GetValue<bool>());
        var fine = await Json(await Enter(adminA, (await OrderTestAsync(adminA, a.PatientId)).TestId, 2.0, a.AnalyzerId));
        Assert.Null(fine["calibrationWarning"]);
        Assert.NotEqual("NEEDS_REVIEW", S(fine["status"]));
        Assert.False((await Json(await adminB.GetAsync($"{Base}/settings/lab")))["blockOnExpiredCalibration"]!.GetValue<bool>());
        Assert.Equal(2, await _f.Db(db => db.Calibrations.AsNoTracking().CountAsync(), tenantA.TenantId));
        Assert.Equal(1, await _f.Db(db => db.Calibrations.AsNoTracking().CountAsync(), tenantB.TenantId));
    }
}
