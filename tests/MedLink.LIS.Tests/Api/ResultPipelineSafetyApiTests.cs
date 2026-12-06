using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ResultPipelineSafetyApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public ResultPipelineSafetyApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Problem(HttpResponseMessage r, HttpStatusCode status, string? code = null)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        var node = string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text)!;
        if (code != null) Assert.Equal(code, node["code"]!.GetValue<string>());
        return node;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static double D(JsonNode? n) => n!.GetValue<double>();
    private static string Tag() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private static async Task<(string OrderId, Dictionary<string, string> Tests, string Barcode)> OrderAsync(HttpClient creator, HttpClient collector, HttpClient receiver, string patientId, params string[] codes)
    {
        var order = await Json(await creator.PostAsJsonAsync($"{Base}/orders", new { patientId, testIds = codes }));
        foreach (var s in order["samples"]!.AsArray())
        {
            await Json(await collector.PostAsJsonAsync($"{Base}/samples/{S(s!["barcode"])}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
            await Json(await receiver.PostAsJsonAsync($"{Base}/samples/{S(s["barcode"])}/receive", new { }));
        }
        var detail = await Json(await receiver.GetAsync($"{Base}/orders/{S(order["id"])}"));
        return (S(detail["id"]), detail["tests"]!.AsArray().ToDictionary(t => S(t!["testCode"]), t => S(t!["id"])), S(detail["samples"]![0]!["barcode"]));
    }

    private static Task<HttpResponseMessage> Enter(HttpClient c, string id, double value, string? analyzerId = null, double? dilution = null) =>
        c.PutAsJsonAsync($"{Base}/results/{id}", new { numericValue = value, analyzerId, dilutionFactor = dilution });

    private static async Task<JsonNode> Row(HttpClient c, string id) => await Json(await c.GetAsync($"{Base}/results/{id}"));

    private static async Task<string> PatientAsync(HttpClient c, string tag) =>
        S((await Json(await c.PostAsJsonAsync($"{Base}/patients", new { lastName = "Повторна", firstName = "Пацієнтка " + tag, birthDate = "1979-02-03", gender = "F" })))["id"]);

    private static async Task<string> AnalyzerAsync(HttpClient admin, string tag, string testCode, double? low, double? high, double? factor)
    {
        var type = (await Json(await admin.GetAsync($"{Base}/dictionaries/analyzer-types?pageSize=1")))["items"]![0]!;
        var analyzer = await Json(await admin.PostAsJsonAsync($"{Base}/analyzers", new
        {
            code = "LIN" + tag, name = "Аналізатор лінійності " + tag, analyzerTypeId = type["id"]!.GetValue<int>(), connectionMode = "TCP", tcpHost = "127.0.0.1", tcpPort = 5180,
            parameterMap = new[] { new { analyzerCode = testCode + "_L", testCode, factor = 1.0, offset = 0.0, linearityLow = low, linearityHigh = high, autoDilutionFactor = factor } }
        }));
        var map = analyzer["parameterMap"]![0]!;
        Assert.Equal(high, map["linearityHigh"]?.GetValue<double?>());
        Assert.Equal(factor, map["autoDilutionFactor"]?.GetValue<double?>());
        return S(analyzer["id"]);
    }

    [Fact]
    public async Task Out_of_linearity_value_reruns_with_dilution_keeps_attempts_and_a_doctor_accepts_one_with_a_comment()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var reg = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var tag = Tag();
        await Problem(await admin.PostAsJsonAsync($"{Base}/analyzers", new
        {
            code = "LINX" + tag, name = "Хибна лінійність " + tag, analyzerTypeId = (await Json(await admin.GetAsync($"{Base}/dictionaries/analyzer-types?pageSize=1")))["items"]![0]!["id"]!.GetValue<int>(),
            connectionMode = "TCP", tcpHost = "127.0.0.1", tcpPort = 5181, parameterMap = new[] { new { analyzerCode = "ALT_X", testCode = "ALT", factor = 1.0, offset = 0.0, linearityLow = 300.0, linearityHigh = 200.0, autoDilutionFactor = 10.0 } }
        }), HttpStatusCode.BadRequest);
        var analyzerId = await AnalyzerAsync(admin, tag, "ALT", null, 200, 10);
        var patient = await PatientAsync(reg, tag);
        var (_, t, _) = await OrderAsync(reg, nurse, tech, patient, "ALT");
        var id = t["ALT"];

        var first = await Json(await Enter(tech, id, 450, analyzerId));
        Assert.Equal("RERUN", S(first["status"]));
        Assert.Equal(10, D(first["plannedDilution"]));
        Assert.True(first["outOfLinearity"]!.GetValue<bool>());
        Assert.Equal(1, first["rerunCount"]!.GetValue<int>());
        Assert.Contains(first["warnings"]!.AsArray().Select(S), w => w.Contains("розведенням 1:10"));
        Assert.False(first["isAutoVerified"]!.GetValue<bool>());
        Assert.Null(first["deltaPercent"]);

        var second = await Json(await Enter(tech, id, 38, analyzerId));
        Assert.Equal(380, D(second["numericValue"]), 6);
        Assert.Equal(10, D(second["dilutionFactor"]));
        Assert.NotEqual("RERUN", S(second["status"]));
        Assert.Null(second["plannedDilution"]);

        var attempts = (await Json(await tech.GetAsync($"{Base}/results/{id}/attempts"))).AsArray();
        Assert.Equal(2, attempts.Count);
        Assert.Equal("INITIAL", S(attempts[0]!["kind"]));
        Assert.True(attempts[0]!["supersededByRerun"]!.GetValue<bool>());
        Assert.False(attempts[0]!["isAccepted"]!.GetValue<bool>());
        Assert.Equal(450, D(attempts[0]!["numericValue"]));
        Assert.Equal("AUTO_DILUTION", S(attempts[1]!["kind"]));
        Assert.True(attempts[1]!["isAccepted"]!.GetValue<bool>());
        Assert.Equal(38, D(attempts[1]!["rawValue"]));
        await Problem(await _f.As(DemoDataSeeder.Courier).GetAsync($"{Base}/results/{id}/attempts"), HttpStatusCode.Forbidden);

        var firstId = S(attempts[0]!["id"]);
        await Problem(await reg.PostAsJsonAsync($"{Base}/results/{id}/accept-attempt", new { attemptId = firstId, comment = "x" }), HttpStatusCode.Forbidden);
        await Problem(await nurse.PostAsJsonAsync($"{Base}/results/{id}/accept-attempt", new { attemptId = firstId, comment = "x" }), HttpStatusCode.Forbidden);
        await Problem(await doctor.PostAsJsonAsync($"{Base}/results/{id}/accept-attempt", new { attemptId = firstId }), HttpStatusCode.BadRequest);
        var accepted = await Json(await doctor.PostAsJsonAsync($"{Base}/results/{id}/accept-attempt", new { attemptId = firstId, comment = "Розведення неточне, беремо первинне" }));
        Assert.Equal(450, D(accepted["numericValue"]));
        var after = (await Json(await tech.GetAsync($"{Base}/results/{id}/attempts"))).AsArray();
        Assert.Equal(2, after.Count);
        Assert.True(after[0]!["isAccepted"]!.GetValue<bool>());
        Assert.False(after[1]!["isAccepted"]!.GetValue<bool>());
        await Problem(await doctor.PostAsJsonAsync($"{Base}/results/{id}/accept-attempt", new { attemptId = firstId, comment = "ще раз" }), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Manual_rerun_with_dilution_multiplies_the_measurement_and_validates_the_factor()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var courier = _f.As(DemoDataSeeder.Courier);
        var tag = Tag();
        var patient = await PatientAsync(reg, tag);
        var (_, t, _) = await OrderAsync(reg, nurse, tech, patient, "GLU");
        var id = t["GLU"];

        var entered = await Json(await Enter(tech, id, 5.2));
        Assert.Equal("AUTO_VERIFIED", S(entered["status"]));
        await Problem(await courier.PostAsJsonAsync($"{Base}/results/{id}/rerun", new { reason = "x" }), HttpStatusCode.Forbidden);
        await Problem(await tech.PostAsJsonAsync($"{Base}/results/{id}/rerun", new { reason = "x", dilutionFactor = 0.5 }), HttpStatusCode.BadRequest);

        var rerun = await Json(await tech.PostAsJsonAsync($"{Base}/results/{id}/rerun", new { reason = "Сумнів у значенні", dilutionFactor = 5 }));
        Assert.Equal("RERUN", S(rerun["status"]));
        Assert.Equal(5, D(rerun["plannedDilution"]));
        Assert.Equal(1, rerun["rerunCount"]!.GetValue<int>());
        Assert.False(rerun["isAutoVerified"]!.GetValue<bool>());
        var hist = await Json(await tech.GetAsync($"{Base}/results/{id}/history"));
        Assert.Contains(hist.AsArray(), h => S(h!["action"]) == "RERUN" && S(h["comment"]).Contains("1:5"));

        var again = await Json(await Enter(tech, id, 1.0));
        Assert.Equal(5.0, D(again["numericValue"]), 6);
        Assert.Equal(5, D(again["dilutionFactor"]));
        var attempts = (await Json(await tech.GetAsync($"{Base}/results/{id}/attempts"))).AsArray();
        Assert.Equal(2, attempts.Count);
        Assert.Equal(5.2, D(attempts[0]!["numericValue"]));
        Assert.Equal("DILUTION", S(attempts[1]!["kind"]));

        await Problem(await tech.PutAsJsonAsync($"{Base}/results/{id}", new { numericValue = 1.0, dilutionFactor = 0 }), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Implausible_values_block_auto_verification_and_the_batch_reports_the_reason()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var tag = Tag();
        var patient = await PatientAsync(reg, tag);
        var (_, t, _) = await OrderAsync(reg, nurse, tech, patient, "HGB", "RBC");

        var hgb = await Json(await Enter(tech, t["HGB"], 140));
        Assert.Equal("AUTO_VERIFIED", S(hgb["status"]));
        var rbc = await Json(await Enter(tech, t["RBC"], 2.2));
        Assert.Equal("NEEDS_REVIEW", S(rbc["status"]));
        Assert.Contains("співвідношення HGB/RBC", S(rbc["autoVerifyBlockReason"]));

        var patient2 = await PatientAsync(reg, tag + "2");
        var (_, t2, _) = await OrderAsync(reg, nurse, tech, patient2, "HGB");
        var high = await Json(await Enter(tech, t2["HGB"], 300));
        Assert.Contains("Неправдоподібне значення HGB", S(high["autoVerifyBlockReason"]));
        var batch = await Json(await tech.PostAsJsonAsync($"{Base}/worklist/autoverify", new { orderTestIds = new[] { t2["HGB"], t["RBC"] } }));
        Assert.Equal(0, batch["verified"]!.GetValue<int>());
        Assert.Contains(batch["blocked"]!.AsArray(), b => S(b!["reason"]).Contains("Неправдоподібне значення HGB"));
        Assert.Contains(batch["blocked"]!.AsArray(), b => S(b!["reason"]).Contains("співвідношення HGB/RBC"));
        await Problem(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync($"{Base}/worklist/autoverify", new { orderTestIds = new[] { t2["HGB"] } }), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Hemolyzed_sample_blocks_autoverification_of_a_normal_result()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var admin = _f.As(DemoDataSeeder.Admin);
        var tag = Tag();
        var patient = await PatientAsync(reg, tag);
        var (_, t, barcode) = await OrderAsync(reg, nurse, tech, patient, "GLU", "CREAT");
        await Json(await admin.PutAsJsonAsync($"{Base}/samples/{barcode}", new { isHemolyzed = true }));

        var glu = await Json(await Enter(tech, t["GLU"], 5.2));
        Assert.NotEqual("AUTO_VERIFIED", S(glu["status"]));
        Assert.Contains("гемоліз", S(glu["autoVerifyBlockReason"]));
        var batch = await Json(await tech.PostAsJsonAsync($"{Base}/worklist/autoverify", new { orderTestIds = new[] { t["GLU"] } }));
        Assert.Equal(0, batch["verified"]!.GetValue<int>());
    }

    [Fact]
    public async Task Critical_result_needs_a_registered_call_and_two_verifiers_get_one_success_and_one_conflict()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var admin = _f.As(DemoDataSeeder.Admin);
        var tag = Tag();
        var patient = await PatientAsync(reg, tag);
        var (_, t, _) = await OrderAsync(reg, nurse, tech, patient, "K", "GLU");

        var k = await Json(await Enter(tech, t["K"], 7.5));
        Assert.Equal("NEEDS_REVIEW", S(k["status"]));
        // Режим «верифікація лише після запису сповіщення» (BEFORE_VERIFY); типовий AFTER_WITHIN_N не блокує — див. VerificationPolicyApiTests
        var critical = await Json(await admin.GetAsync($"{Base}/settings/critical"));
        critical["notifyMode"] = "BEFORE_VERIFY"; critical["reason"] = "перевірка блокування";
        await Json(await admin.PutAsJsonAsync($"{Base}/settings/critical", critical));
        try
        {
            await Problem(await doctor.PostAsJsonAsync($"{Base}/results/{t["K"]}/verify", new { comment = "гіперкаліємія" }), HttpStatusCode.Conflict, "CRITICAL_NOTICE_REQUIRED");
            // Дзвінок без повторення значення лікарем (read-back) не відкриває верифікацію.
            await Json(await tech.PostAsJsonAsync($"{Base}/panic-calls", new { resultId = S(k["resultId"]), doctorName = "Лікар " + tag, phone = "+380501112233", readbackConfirmed = false }));
            await Problem(await doctor.PostAsJsonAsync($"{Base}/results/{t["K"]}/verify", new { comment = "гіперкаліємія" }), HttpStatusCode.Conflict, "CRITICAL_NOTICE_REQUIRED");
            await Json(await tech.PostAsJsonAsync($"{Base}/panic-calls", new { resultId = S(k["resultId"]), doctorName = "Лікар " + tag, phone = "+380501112233", readbackConfirmed = true }));
            var verified = await Json(await doctor.PostAsJsonAsync($"{Base}/results/{t["K"]}/verify", new { comment = "гіперкаліємія, лікаря повідомлено" }));
            Assert.Equal("VERIFIED", S(verified["status"]));
        }
        finally
        {
            critical["notifyMode"] = "AFTER_WITHIN_N";
            await Json(await admin.PutAsJsonAsync($"{Base}/settings/critical", critical));
        }

        var glu = await Json(await Enter(tech, t["GLU"], 9.5));
        Assert.Equal("RESULTED", S(glu["status"]));
        var both = await Task.WhenAll(
            doctor.PostAsJsonAsync($"{Base}/results/{t["GLU"]}/verify", new { comment = "перший" }),
            admin.PostAsJsonAsync($"{Base}/results/{t["GLU"]}/verify", new { comment = "другий" }));
        Assert.Equal(1, both.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, both.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var history = await Json(await tech.GetAsync($"{Base}/results/{t["GLU"]}/history"));
        Assert.Single(history.AsArray(), h => S(h!["action"]) == "VERIFIED");
        Assert.Equal("VERIFIED", S((await Row(tech, t["GLU"]))["status"]));
    }

    [Fact]
    public async Task Reject_with_a_sample_reason_suggests_rejecting_the_tube_and_two_rejects_get_one_conflict()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var reg = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var tag = Tag();
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/rejection-reasons", new { code = "HEM" + tag, name = "Гемоліз " + tag, category = "SAMPLE_QUALITY", isActive = true }));
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/rejection-reasons", new { code = "AN" + tag, name = "Збій методики " + tag, category = "ANALYTIC", isActive = true }));
        var patient = await PatientAsync(reg, tag);
        var (_, t, barcode) = await OrderAsync(reg, nurse, tech, patient, "GLU", "CREAT");

        await Json(await Enter(tech, t["GLU"], 9.5));
        var rejected = await Json(await doctor.PostAsJsonAsync($"{Base}/results/{t["GLU"]}/reject", new { reason = "HEM" + tag }));
        Assert.Equal("REJECTED", S(rejected["status"]));
        Assert.Equal(barcode, S(rejected["suggestSampleReject"]));
        Assert.Contains(rejected["warnings"]!.AsArray().Select(S), w => w.Contains(barcode));

        await Json(await Enter(tech, t["CREAT"], 300));
        var analytic = await Json(await tech.PostAsJsonAsync($"{Base}/results/{t["CREAT"]}/reject", new { reason = "AN" + tag }));
        Assert.Null(analytic["suggestSampleReject"]);
        Assert.Empty(analytic["warnings"]!.AsArray());

        var patient2 = await PatientAsync(reg, tag + "R");
        var (_, t2, _) = await OrderAsync(reg, nurse, tech, patient2, "GLU");
        await Json(await Enter(tech, t2["GLU"], 9.5));
        await Problem(await nurse.PostAsJsonAsync($"{Base}/results/{t2["GLU"]}/reject", new { reason = "AN" + tag }), HttpStatusCode.Forbidden);
        var both = await Task.WhenAll(
            doctor.PostAsJsonAsync($"{Base}/results/{t2["GLU"]}/reject", new { reason = "AN" + tag }),
            tech.PostAsJsonAsync($"{Base}/results/{t2["GLU"]}/reject", new { reason = "AN" + tag }));
        Assert.Equal(1, both.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, both.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Attempts_and_dilution_reruns_stay_in_their_tenant()
    {
        var tenantA = await _f.CreateTenantAsync();
        var tenantB = await _f.CreateTenantAsync();
        var adminA = await _f.AsAsync(tenantA);
        var adminB = await _f.AsAsync(tenantB);
        var a = await TenantDataAsync(adminA, "A" + Tag());
        var b = await TenantDataAsync(adminB, "B" + Tag());

        foreach (var (client, id, factor, raw, expected) in new[] { (adminA, a, 2.0, 3.0, 6.0), (adminB, b, 4.0, 2.0, 8.0) })
        {
            await Json(await Enter(client, id, 5.0));
            await Json(await client.PostAsJsonAsync($"{Base}/results/{id}/rerun", new { reason = "повтор", dilutionFactor = factor }));
            var again = await Json(await Enter(client, id, raw));
            Assert.Equal(expected, D(again["numericValue"]), 6);
            var attempts = (await Json(await client.GetAsync($"{Base}/results/{id}/attempts"))).AsArray();
            Assert.Equal(2, attempts.Count);
        }

        await Problem(await adminB.GetAsync($"{Base}/results/{a}/attempts"), HttpStatusCode.NotFound);
        var attemptA = S((await Json(await adminA.GetAsync($"{Base}/results/{a}/attempts"))).AsArray()[0]!["id"]);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/results/{a}/accept-attempt", new { attemptId = attemptA, comment = "чужий" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/results/{b}/accept-attempt", new { attemptId = attemptA, comment = "чужий" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/results/{a}/rerun", new { reason = "чужий", dilutionFactor = 2 }), HttpStatusCode.NotFound);

        Assert.Equal(2, await _f.Db(db => db.ResultAttempts.AsNoTracking().CountAsync(x => x.OrderTestId == a), tenantA.TenantId));
        Assert.Equal(0, await _f.Db(db => db.ResultAttempts.AsNoTracking().CountAsync(x => x.OrderTestId == a), tenantB.TenantId));
    }

    private static async Task<string> TenantDataAsync(HttpClient admin, string tag)
    {
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code = "DIL", name = "Показник розведення " + tag, unit = "од", decimalPlaces = 2, biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM" }));
        var patient = await PatientAsync(admin, tag);
        var (_, tests, _) = await OrderAsync(admin, admin, admin, patient, "DIL");
        return tests["DIL"];
    }
}
