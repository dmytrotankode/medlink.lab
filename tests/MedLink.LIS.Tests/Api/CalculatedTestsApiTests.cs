using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class CalculatedTestsApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public CalculatedTestsApiTests(LisApiFactory f) => _f = f;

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

    private static async Task<(string OrderId, Dictionary<string, string> Tests)> OrderAsync(HttpClient creator, HttpClient collector, HttpClient receiver, string patientId, params string[] codes)
    {
        var order = await Json(await creator.PostAsJsonAsync($"{Base}/orders", new { patientId, testIds = codes }));
        foreach (var s in order["samples"]!.AsArray())
        {
            await Json(await collector.PostAsJsonAsync($"{Base}/samples/{S(s!["barcode"])}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
            await Json(await receiver.PostAsJsonAsync($"{Base}/samples/{S(s["barcode"])}/receive", new { }));
        }
        var detail = await Json(await receiver.GetAsync($"{Base}/orders/{S(order["id"])}"));
        return (S(detail["id"]), detail["tests"]!.AsArray().ToDictionary(t => S(t!["testCode"]), t => S(t!["id"])));
    }

    private static Task<HttpResponseMessage> Enter(HttpClient c, string id, double value) =>
        c.PutAsJsonAsync($"{Base}/results/{id}", new { numericValue = value, reasonCode = "TYPO" });   // причина діє лише при зміні наявного значення

    private static async Task<JsonNode> Row(HttpClient c, string id) => await Json(await c.GetAsync($"{Base}/results/{id}"));

    private static async Task<string> PatientAsync(HttpClient c, string tag) =>
        S((await Json(await c.PostAsJsonAsync($"{Base}/patients", new { lastName = "Розрахункова", firstName = "Пацієнтка " + tag, birthDate = "1980-05-06", gender = "F" })))["id"]);

    private static async Task CalcTestAsync(HttpClient admin, string code, string formula, int decimals)
    {
        var hgb = await Json(await admin.GetAsync($"{Base}/dictionaries/tests/HGB"));
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new
        { labSectionId = "05ec0000-0000-0000-0000-000000000001",
            code, name = "Середній вміст гемоглобіну " + code, unit = "пг", decimalPlaces = decimals, resultType = "CALCULATED", formula,
            biomaterialTypeId = hgb["biomaterialTypeId"]!.GetValue<int>(), tubeTypeId = hgb["tubeTypeId"]?.GetValue<int?>(), category = "HEMATOLOGY"
        }));
    }

    [Fact]
    public async Task Mch_is_computed_from_hgb_and_rbc_manual_entry_and_rerun_are_refused_and_it_follows_its_inputs()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var reg = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var courier = _f.As(DemoDataSeeder.Courier);
        var tag = Tag();
        var mch = "MCH" + tag;
        await CalcTestAsync(admin, mch, "ROUND(HGB / RBC; 1)", 1);

        var patient = await PatientAsync(reg, tag);
        var (orderId, t) = await OrderAsync(reg, nurse, tech, patient, "HGB", "RBC", mch);
        var pending = await Row(tech, t[mch]);
        Assert.Equal("PENDING", S(pending["status"]));
        Assert.True(pending["isCalculated"]!.GetValue<bool>());
        Assert.Equal("ROUND(HGB / RBC; 1)", S(pending["formula"]));

        await Problem(await Enter(tech, t[mch], 30.0), HttpStatusCode.BadRequest);

        await Json(await Enter(tech, t["HGB"], 140));
        var info = await Json(await tech.GetAsync($"{Base}/results/{t[mch]}/calculation"));
        Assert.False(info["canCalculate"]!.GetValue<bool>());
        Assert.Contains("RBC", info["missing"]!.AsArray().Select(S));
        Assert.Equal("PENDING", S((await Row(tech, t[mch]))["status"]));

        await Json(await Enter(tech, t["RBC"], 4.67));
        var computed = await Row(tech, t[mch]);
        Assert.Equal(30.0, D(computed["numericValue"]), 6);
        Assert.NotEqual("PENDING", S(computed["status"]));
        info = await Json(await tech.GetAsync($"{Base}/results/{t[mch]}/calculation"));
        Assert.True(info["canCalculate"]!.GetValue<bool>());
        Assert.Contains("HGB", S(info["calculatedFrom"]));

        var audit = await Json(await admin.GetAsync($"{Base}/audit?entityId={S(computed["resultId"])}&pageSize=20"));
        var after = (audit["items"] ?? audit).AsArray().Select(a => a!["afterJson"]?.ToString() ?? "").First(s => s.Contains("formula"));
        Assert.Contains("HGB / RBC", after);
        Assert.Contains("4.67", after);

        await Problem(await tech.PostAsJsonAsync($"{Base}/results/{t[mch]}/rerun", new { reason = "контроль" }), HttpStatusCode.Conflict);

        await Problem(await doctor.PostAsJsonAsync($"{Base}/results/{t["RBC"]}/reopen", new { }), HttpStatusCode.BadRequest);
        await Json(await doctor.PostAsJsonAsync($"{Base}/results/{t["RBC"]}/reopen", new { reason = "помилка" }));
        await Json(await doctor.DeleteAsync($"{Base}/results/{t["RBC"]}?reason=помилка"));
        var removed = await Row(tech, t[mch]);
        Assert.Equal("PENDING", S(removed["status"]));
        Assert.Null(removed["numericValue"]);

        await Json(await Enter(tech, t["RBC"], 5.0));
        Assert.Equal(28.0, D((await Row(tech, t[mch]))["numericValue"]), 6);

        await Json(await tech.PostAsJsonAsync($"{Base}/results/{t["HGB"]}/rerun", new { reason = "контроль" }));
        Assert.Equal("PENDING", S((await Row(tech, t[mch]))["status"]));
        await Json(await Enter(tech, t["HGB"], 135));
        Assert.Equal(27.0, D((await Row(tech, t[mch]))["numericValue"]), 6);

        var rec = await Json(await tech.PostAsync($"{Base}/orders/{orderId}/recalculate", null));
        Assert.Empty(rec["warnings"]!.AsArray());
        await Json(await doctor.PostAsync($"{Base}/orders/{orderId}/recalculate", null));
        await Problem(await reg.PostAsync($"{Base}/orders/{orderId}/recalculate", null), HttpStatusCode.Forbidden);
        await Problem(await nurse.PostAsync($"{Base}/orders/{orderId}/recalculate", null), HttpStatusCode.Forbidden);
        await Problem(await courier.GetAsync($"{Base}/results/{t[mch]}/calculation"), HttpStatusCode.Forbidden);
        await Json(await reg.GetAsync($"{Base}/results/{t[mch]}/calculation"));
    }

    [Fact]
    public async Task Formula_validation_finds_syntax_errors_unknown_codes_and_cycles_and_formula_changes_are_audited()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var tech = _f.As(DemoDataSeeder.Technician);
        var courier = _f.As(DemoDataSeeder.Courier);
        var tag = Tag();

        var ok = await Json(await tech.PostAsJsonAsync($"{Base}/dictionaries/tests/validate-formula", new { code = "FC_NEW" + tag, formula = "ROUND((CHOL - HDL) / HDL; 2)" }));
        Assert.True(ok["valid"]!.GetValue<bool>());
        Assert.Equal(new[] { "CHOL", "HDL" }, ok["inputs"]!.AsArray().Select(S).OrderBy(x => x));
        var syntax = await Json(await courier.PostAsJsonAsync($"{Base}/dictionaries/tests/validate-formula", new { code = "FC_NEW" + tag, formula = "CHOL - (HDL" }));
        Assert.False(syntax["valid"]!.GetValue<bool>());
        Assert.Contains("дужку", S(syntax["error"]));
        var unknown = await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests/validate-formula", new { code = "FC_NEW" + tag, formula = "CHOL / NOPE_X" }));
        Assert.False(unknown["valid"]!.GetValue<bool>());
        Assert.Contains("NOPE_X", S(unknown["error"]));
        var self = await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests/validate-formula", new { code = "FC_SELF" + tag, formula = "FC_SELF" + tag + " + 1" }));
        Assert.False(self["valid"]!.GetValue<bool>());

        var hgb = await Json(await admin.GetAsync($"{Base}/dictionaries/tests/HGB"));
        var bm = hgb["biomaterialTypeId"]!.GetValue<int>();
        await Problem(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code = "FC_BAD" + tag, name = "Зламана", unit = "", resultType = "CALCULATED", formula = "1 +", biomaterialTypeId = bm, category = "BIOCHEM" }), HttpStatusCode.BadRequest);
        await Problem(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code = "FC_NONE" + tag, name = "Без формули", unit = "", resultType = "CALCULATED", biomaterialTypeId = bm, category = "BIOCHEM" }), HttpStatusCode.BadRequest);
        await Problem(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code = "FC_CONST" + tag, name = "Лише число", unit = "", resultType = "CALCULATED", formula = "2 * 3", biomaterialTypeId = bm, category = "BIOCHEM" }), HttpStatusCode.BadRequest);
        await Problem(await tech.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code = "FC_TECH" + tag, name = "Лаборант", unit = "", resultType = "CALCULATED", formula = "CHOL * 2", biomaterialTypeId = bm, category = "BIOCHEM" }), HttpStatusCode.Forbidden);

        var a = "FC_A" + tag;
        var b = "FC_B" + tag;
        await Json(await doctor.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code = a, name = "A " + tag, unit = "", resultType = "CALCULATED", formula = "CHOL * 2", biomaterialTypeId = bm, category = "BIOCHEM" }));
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code = b, name = "B " + tag, unit = "", resultType = "CALCULATED", formula = a + " + 1", biomaterialTypeId = bm, category = "BIOCHEM" }));
        var cycleCheck = await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests/validate-formula", new { code = a, formula = b + " + 1" }));
        Assert.False(cycleCheck["valid"]!.GetValue<bool>());
        Assert.Equal(new[] { a, b, a }, cycleCheck["cycle"]!.AsArray().Select(S).ToArray());
        var cyc = await Problem(await admin.PutAsJsonAsync($"{Base}/dictionaries/tests/{a}", new { formula = b + " + 1" }), HttpStatusCode.BadRequest);
        Assert.Contains("Циклічне", S(cyc["detail"]));

        await Json(await admin.PutAsJsonAsync($"{Base}/dictionaries/tests/{a}", new { formula = "CHOL * 3" }));
        var audit = await Json(await admin.GetAsync($"{Base}/audit?action=FORMULA_CHANGED&pageSize=50"));
        Assert.Contains((audit["items"] ?? audit).AsArray(), x => (x!["afterJson"]?.ToString() ?? "").Contains("CHOL * 3"));
    }

    [Fact]
    public async Task Calculated_test_is_verified_only_after_its_inputs_and_then_auto_verifies()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var reg = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var tag = Tag();
        var mch = "MCH" + tag;
        await CalcTestAsync(admin, mch, "ROUND(HGB / RBC; 1)", 1);
        await Json(await admin.PostAsJsonAsync($"{Base}/norms/combinations", new { testCode = mch, layerType = "BASELINE", normName = "Дорослі " + tag, normLow = 26.0, normHigh = 34.0, isActive = true }));

        var patient = await PatientAsync(reg, tag);
        var (_, t) = await OrderAsync(reg, nurse, tech, patient, "HGB", "RBC", mch);
        await Json(await Enter(tech, t["RBC"], 4.0));
        var hgb = await Json(await Enter(tech, t["HGB"], 110));
        Assert.Equal("LOW", S(hgb["flag"]));
        Assert.Equal("RESULTED", S((await Row(tech, t["RBC"]))["status"]));
        await Json(await doctor.PostAsJsonAsync($"{Base}/results/{t["RBC"]}/verify", new { }));

        var calc = await Row(tech, t[mch]);
        Assert.Equal(27.5, D(calc["numericValue"]), 6);
        Assert.Equal("NORMAL", S(calc["flag"]));
        Assert.Equal("RESULTED", S(calc["status"]));
        Assert.Contains("ще не верифіковано (HGB)", S(calc["autoVerifyBlockReason"]));

        var refused = await Problem(await doctor.PostAsJsonAsync($"{Base}/results/{t[mch]}/verify", new { }), HttpStatusCode.Conflict, "INPUTS_NOT_VERIFIED");
        Assert.Contains("HGB", S(refused["detail"]));
        var auto = await Json(await tech.PostAsJsonAsync($"{Base}/worklist/autoverify", new { orderTestIds = new[] { t[mch] } }));
        Assert.Equal(0, auto["verified"]!.GetValue<int>());

        await Json(await doctor.PostAsJsonAsync($"{Base}/results/{t["HGB"]}/verify", new { comment = "анемія легкого ступеня" }));
        var after = await Row(tech, t[mch]);
        // «Лише попередня перевірка»: розрахунок із верифікованих вхідних позначено чистим, верифікує лікар
        Assert.Equal("RESULTED", S(after["status"]));
        Assert.Equal("OK", S(after["precheckStatus"]));

        await Json(await doctor.PostAsJsonAsync($"{Base}/results/{t["HGB"]}/reopen", new { reason = "виправлення" }));
        await Json(await Enter(tech, t["HGB"], 100));
        var reopened = await Row(tech, t[mch]);
        Assert.Equal(25.0, D(reopened["numericValue"]), 6);
        Assert.NotEqual("AUTO_VERIFIED", S(reopened["status"]));
        var hist = await Json(await tech.GetAsync($"{Base}/results/{t[mch]}/history"));
        Assert.Contains(hist.AsArray(), h => S(h!["action"]) == "REOPENED");
    }

    [Fact]
    public async Task Result_import_preview_refuses_a_calculated_test_and_a_wrong_value_type()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var reg = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var tag = Tag();
        var mch = "MCH" + tag;
        await CalcTestAsync(admin, mch, "ROUND(HGB / RBC; 1)", 1);
        var patient = await PatientAsync(reg, tag);
        var (orderId, _) = await OrderAsync(reg, nurse, tech, patient, "HGB", "RBC", mch);
        var order = await Json(await tech.GetAsync($"{Base}/orders/{orderId}"));
        var barcode = S(order["samples"]![0]!["barcode"]);

        var csv = $"barcode;testCode;value\n{barcode};HGB;140\n{barcode};{mch};30\n{barcode};RBC;багато\n";
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(csv)), "file", "calc.csv");
        var preview = await Json(await tech.PostAsync($"{Base}/import/results?dryRun=true", form));
        var rows = preview["rows"]!.AsArray();
        Assert.Equal("READY", S(rows.First(r => S(r!["testCode"]) == "HGB")!["status"]));
        var calcRow = rows.First(r => S(r!["testCode"]) == mch)!;
        Assert.Equal("ERROR", S(calcRow["status"]));
        Assert.Contains("розрахунковий", S(calcRow["message"]));
        var textRow = rows.First(r => S(r!["testCode"]) == "RBC")!;
        Assert.Equal("ERROR", S(textRow["status"]));
        Assert.Contains("не є числом", S(textRow["message"]));
        Assert.Equal(1, preview["ready"]!.GetValue<int>());
        Assert.Equal(2, preview["errors"]!.GetValue<int>());
    }

    [Fact]
    public async Task Calculations_formulas_and_recalculation_stay_in_their_tenant()
    {
        var tenantA = await _f.CreateTenantAsync();
        var tenantB = await _f.CreateTenantAsync();
        var adminA = await _f.AsAsync(tenantA);
        var adminB = await _f.AsAsync(tenantB);
        var a = await TenantDataAsync(adminA, "A" + Tag(), "ROUND(HGB / RBC; 1)");
        var b = await TenantDataAsync(adminB, "B" + Tag(), "ROUND(HGB / RBC * 10; 0)");

        foreach (var (client, data, expected) in new[] { (adminA, a, 30.0), (adminB, b, 300.0) })
        {
            await Json(await Enter(client, data.Tests["HGB"], 140));
            await Json(await Enter(client, data.Tests["RBC"], 4.67));
            Assert.Equal(expected, D((await Row(client, data.Tests["MCH"]))["numericValue"]), 6);
            var rec = await Json(await client.PostAsync($"{Base}/orders/{data.OrderId}/recalculate", null));
            Assert.Empty(rec["warnings"]!.AsArray());
        }

        await Problem(await adminB.GetAsync($"{Base}/results/{a.Tests["MCH"]}/calculation"), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsync($"{Base}/orders/{a.OrderId}/recalculate", null), HttpStatusCode.NotFound);
        await Problem(await adminA.GetAsync($"{Base}/results/{b.Tests["MCH"]}/calculation"), HttpStatusCode.NotFound);

        var onlyA = await Json(await adminA.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code = "ONLYA", name = "Лише в A", unit = "", biomaterialTypeId = a.BiomaterialId, category = "BIOCHEM" }));
        Assert.Equal("ONLYA", S(onlyA["code"]));
        Assert.True((await Json(await adminA.PostAsJsonAsync($"{Base}/dictionaries/tests/validate-formula", new { code = "X1", formula = "ONLYA * 2" })))["valid"]!.GetValue<bool>());
        var inB = await Json(await adminB.PostAsJsonAsync($"{Base}/dictionaries/tests/validate-formula", new { code = "X1", formula = "ONLYA * 2" }));
        Assert.False(inB["valid"]!.GetValue<bool>());
        Assert.Contains("ONLYA", S(inB["error"]));

        var resultA = S((await Row(adminA, a.Tests["MCH"]))["resultId"]);
        Assert.Equal(new[] { tenantA.TenantId }, await _f.Db(db => db.Results.AsNoTracking().Where(r => r.Id == resultA && r.IsCalculated).Select(r => r.TenantId).ToListAsync(), tenantA.TenantId));
        Assert.Empty(await _f.Db(db => db.Results.AsNoTracking().Where(r => r.Id == resultA).Select(r => r.TenantId).ToListAsync(), tenantB.TenantId));
    }

    private static async Task<(string OrderId, Dictionary<string, string> Tests, int BiomaterialId)> TenantDataAsync(HttpClient admin, string tag, string formula)
    {
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        var bm = biomaterial["id"]!.GetValue<int>();
        var tt = tube["id"]!.GetValue<int>();
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code = "HGB", name = "Гемоглобін " + tag, unit = "г/л", decimalPlaces = 0, biomaterialTypeId = bm, tubeTypeId = tt, category = "HEMATOLOGY" }));
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code = "RBC", name = "Еритроцити " + tag, unit = "10^12/л", decimalPlaces = 2, biomaterialTypeId = bm, tubeTypeId = tt, category = "HEMATOLOGY" }));
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code = "MCH", name = "MCH " + tag, unit = "пг", decimalPlaces = 1, resultType = "CALCULATED", formula, biomaterialTypeId = bm, tubeTypeId = tt, category = "HEMATOLOGY" }));
        var patient = await PatientAsync(admin, tag);
        var (orderId, tests) = await OrderAsync(admin, admin, admin, patient, "HGB", "RBC", "MCH");
        return (orderId, tests, bm);
    }
}
