using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class QualityRegistryApiTests
{
    private const string Base = "/api/v1/lab";
    private const string DemoPatient = "0b000000-0000-0000-0000-000000000001";
    private readonly LisApiFactory _f;
    public QualityRegistryApiTests(LisApiFactory f) => _f = f;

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
    private static string Digits(int n) => string.Concat(Enumerable.Range(0, n).Select(_ => Random.Shared.Next(10)));

    private static async Task<string> PatientAsync(HttpClient c, string last, string first, string birth, string? taxId = null, string? phone = null) =>
        S((await Json(await c.PostAsJsonAsync($"{Base}/patients", new { lastName = last, firstName = first, birthDate = birth, gender = "F", taxId, phone })))["id"]);

    private static async Task TenantLabAsync(HttpClient admin, string tag)
    {
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code = "CRP", name = "С-реактивний білок " + tag, unit = "мг/л", decimalPlaces = 1, biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM" }));
    }

    private static async Task<(string OrderId, string TestId)> OrderAsync(HttpClient admin, string patientId)
    {
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId, testIds = new[] { "CRP" } }));
        foreach (var s in order["samples"]!.AsArray())
        {
            await Json(await admin.PostAsJsonAsync($"{Base}/samples/{S(s!["barcode"])}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
            await Json(await admin.PostAsJsonAsync($"{Base}/samples/{S(s["barcode"])}/receive", new { }));
        }
        var detail = await Json(await admin.GetAsync($"{Base}/orders/{S(order["id"])}"));
        return (S(order["id"]), S(detail["tests"]![0]!["id"]));
    }

    [Fact]
    public async Task Duplicate_search_by_name_and_birthday_tax_number_and_phone_masks_the_tax_number_and_stays_in_the_tenant()
    {
        var tag = Tag();
        var admin = _f.As(DemoDataSeeder.Admin);
        var reg = _f.As(DemoDataSeeder.Registrar);
        var tech = _f.As(DemoDataSeeder.Technician);
        var last = "Дублікат" + tag;
        var ipn = "37" + Digits(8);
        var phone = "067" + Digits(7);
        var p1 = await PatientAsync(admin, last, "Ірина", "1980-02-03", ipn, phone);
        var p2 = await PatientAsync(admin, last, "Ірина", "1980-02-03");

        var found = await Json(await reg.GetAsync($"{Base}/patients/duplicates?lastName={Uri.EscapeDataString(last)}&firstName={Uri.EscapeDataString("Ірина")}&birthday=1980-02-03"));
        var items = found["items"]!.AsArray();
        Assert.Contains(items, i => S(i!["patientId"]) == p1 && i["reasons"]!.AsArray().Any(r => S(r).Contains("ПІБ")));
        Assert.Contains(items, i => S(i!["patientId"]) == p2);
        Assert.Equal(ipn, S(items.Single(i => S(i!["patientId"]) == p1)!["ipn"]));

        var masked = (await Json(await tech.GetAsync($"{Base}/patients/duplicates?lastName={Uri.EscapeDataString(last)}&firstName={Uri.EscapeDataString("Ірина")}&birthday=1980-02-03")))["items"]!.AsArray();
        Assert.Equal("********" + ipn[^2..], S(masked.Single(i => S(i!["patientId"]) == p1)!["ipn"]));

        var own = await Json(await reg.GetAsync($"{Base}/patients/{p1}/duplicates"));
        Assert.DoesNotContain(own["items"]!.AsArray(), i => S(i!["patientId"]) == p1);
        Assert.Contains(own["items"]!.AsArray(), i => S(i!["patientId"]) == p2);

        var byIpn = await Json(await reg.GetAsync($"{Base}/patients/duplicates?ipn={ipn}"));
        Assert.Contains(byIpn["items"]!.AsArray(), i => S(i!["patientId"]) == p1 && i["reasons"]!.AsArray().Any(r => S(r) == "збіг ІПН"));
        var byPhone = await Json(await reg.GetAsync($"{Base}/patients/duplicates?phone={Uri.EscapeDataString("+38" + phone)}&birthday=1980-02-03"));
        Assert.Contains(byPhone["items"]!.AsArray(), i => S(i!["patientId"]) == p1 && i["reasons"]!.AsArray().Any(r => S(r) == "збіг телефону"));

        await Problem(await reg.GetAsync($"{Base}/patients/duplicates?firstName={Uri.EscapeDataString("Ірина")}"), HttpStatusCode.BadRequest);
        Assert.Equal(0, (await Json(await reg.GetAsync($"{Base}/patients/duplicates?lastName={Uri.EscapeDataString("Неіснуючий" + tag)}&firstName=Ніхто&birthday=1900-01-01")))["total"]!.GetValue<int>());
        await Problem(await _f.As(DemoDataSeeder.Courier).GetAsync($"{Base}/patients/duplicates?ipn={ipn}"), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Courier).GetAsync($"{Base}/patients/{p1}/duplicates"), HttpStatusCode.Forbidden);
        Assert.True((await _f.As(DemoDataSeeder.Nurse).GetAsync($"{Base}/patients/{p1}/duplicates")).IsSuccessStatusCode);
        Assert.True((await _f.As(DemoDataSeeder.Doctor).GetAsync($"{Base}/patients/{p1}/duplicates")).IsSuccessStatusCode);

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        Assert.Equal(0, (await Json(await adminB.GetAsync($"{Base}/patients/duplicates?lastName={Uri.EscapeDataString(last)}&firstName={Uri.EscapeDataString("Ірина")}&birthday=1980-02-03")))["total"]!.GetValue<int>());
        Assert.Equal(0, (await Json(await adminB.GetAsync($"{Base}/patients/duplicates?ipn={ipn}")))["total"]!.GetValue<int>());
        await Problem(await adminB.GetAsync($"{Base}/patients/{p1}/duplicates"), HttpStatusCode.NotFound);
        var b1 = await PatientAsync(adminB, last, "Ірина", "1980-02-03");
        var inB = (await Json(await adminB.GetAsync($"{Base}/patients/{b1}/duplicates")))["items"]!.AsArray();
        Assert.Empty(inB);
    }

    [Fact]
    public async Task Consents_are_granted_revoked_validated_and_kept_per_tenant()
    {
        var tag = Tag();
        var admin = _f.As(DemoDataSeeder.Admin);
        var reg = _f.As(DemoDataSeeder.Registrar);
        var patient = await PatientAsync(admin, "Згода" + tag, "Олена", "1985-05-06");
        var initial = await Json(await reg.GetAsync($"{Base}/patients/{patient}/consents"));
        Assert.Equal(5, initial["items"]!.AsArray().Count);
        Assert.All(initial["items"]!.AsArray(), i => Assert.False(i!["recorded"]!.GetValue<bool>()));

        var granted = await Json(await reg.PutAsJsonAsync($"{Base}/patients/{patient}/consents", new { kind = "RESULTS_VIBER", isGranted = true, source = "PAPER", note = "Підписано при реєстрації" }));
        Assert.True(granted["isGranted"]!.GetValue<bool>());
        Assert.Null(granted["revokedAt"]);
        var revoked = await Json(await reg.PutAsJsonAsync($"{Base}/patients/{patient}/consents", new { kind = "RESULTS_VIBER", isGranted = false }));
        Assert.False(revoked["isGranted"]!.GetValue<bool>());
        Assert.NotNull(revoked["revokedAt"]);
        Assert.Equal(S(granted["id"]), S(revoked["id"]));
        var after = await Json(await reg.GetAsync($"{Base}/patients/{patient}/consents"));
        var viber = after["items"]!.AsArray().Single(i => S(i!["kind"]) == "RESULTS_VIBER")!;
        Assert.True(viber["recorded"]!.GetValue<bool>());
        Assert.False(viber["isGranted"]!.GetValue<bool>());
        await Json(await _f.As(DemoDataSeeder.Nurse).PutAsJsonAsync($"{Base}/patients/{patient}/consents", new { kind = "data_processing", isGranted = true, source = "electronic" }));
        var dp = (await Json(await _f.As(DemoDataSeeder.Nurse).GetAsync($"{Base}/patients/{patient}/consents")))["items"]!.AsArray().Single(i => S(i!["kind"]) == "DATA_PROCESSING")!;
        Assert.True(dp["isGranted"]!.GetValue<bool>());
        Assert.Equal("ELECTRONIC", S(dp["source"]));

        await Problem(await reg.PutAsJsonAsync($"{Base}/patients/{patient}/consents", new { kind = "TELEPATHY", isGranted = true }), HttpStatusCode.BadRequest);
        await Problem(await reg.PutAsJsonAsync($"{Base}/patients/{patient}/consents", new { kind = "RESULTS_SMS", isGranted = true, source = "FAX" }), HttpStatusCode.BadRequest);
        await Problem(await reg.GetAsync($"{Base}/patients/{Guid.NewGuid()}/consents"), HttpStatusCode.NotFound);
        await Problem(await _f.As(DemoDataSeeder.Courier).PutAsJsonAsync($"{Base}/patients/{patient}/consents", new { kind = "RESULTS_SMS", isGranted = true }), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Courier).GetAsync($"{Base}/patients/{patient}/consents"), HttpStatusCode.Forbidden);
        Assert.True(await _f.Db(db => db.AuditLog.AnyAsync(a => a.Action == "CONSENT_REVOKE" && a.Entity == "lab_patient_consent" && a.EntityId == S(granted["id"]))));

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Problem(await adminB.GetAsync($"{Base}/patients/{patient}/consents"), HttpStatusCode.NotFound);
        await Problem(await adminB.PutAsJsonAsync($"{Base}/patients/{patient}/consents", new { kind = "RESULTS_SMS", isGranted = true }), HttpStatusCode.NotFound);
        var patientB = await PatientAsync(adminB, "Згода" + tag, "Олена", "1985-05-06");
        await Json(await adminB.PutAsJsonAsync($"{Base}/patients/{patientB}/consents", new { kind = "RESULTS_SMS", isGranted = true }));
        Assert.Equal(2, await _f.Db(db => db.PatientConsents.CountAsync(c => c.PatientId == patient)));
        Assert.Equal(0, await _f.Db(db => db.PatientConsents.CountAsync(c => c.PatientId == patientB)));
        Assert.Equal(1, await _f.Db(db => db.PatientConsents.CountAsync(c => c.PatientId == patientB), tenantB.TenantId));
    }

    [Fact]
    public async Task New_SOP_version_archives_the_old_one_and_needs_a_new_acknowledgement_per_tenant()
    {
        var tag = Tag();
        var admin = _f.As(DemoDataSeeder.Admin);
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var tech = _f.As(DemoDataSeeder.Technician);
        var courier = _f.As(DemoDataSeeder.Courier);
        var code = "SOP-" + tag;
        var screen = "scr-" + tag.ToLowerInvariant();

        await Problem(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Base}/sops", new { code, title = "Забір крові" }), HttpStatusCode.Forbidden);
        await Problem(await tech.PostAsJsonAsync($"{Base}/sops", new { code, title = "Забір крові" }), HttpStatusCode.Forbidden);
        await Problem(await admin.PostAsJsonAsync($"{Base}/sops", new { code, title = "" }), HttpStatusCode.BadRequest);
        await Problem(await admin.PostAsJsonAsync($"{Base}/sops", new { code, title = "Без цілі", targetKind = "SCREEN" }), HttpStatusCode.BadRequest);
        await Problem(await admin.PostAsJsonAsync($"{Base}/sops", new { code, title = "Чужа ціль", targetKind = "PLANET", targetCode = "X" }), HttpStatusCode.BadRequest);
        var v1 = await Json(await doctor.PostAsJsonAsync($"{Base}/sops", new { code, title = "Повідомлення про критичні значення", version = "1.0", targetKind = "SCREEN", targetCode = screen, documentUrl = "https://docs.example.org/sop-crit-v1.pdf" }));
        Assert.Equal("DRAFT", S(v1["status"]));
        Assert.Equal(code, S(v1["code"]));
        await Problem(await admin.PostAsJsonAsync($"{Base}/sops", new { code, title = "Дубль", version = "1.0" }), HttpStatusCode.Conflict);

        Assert.Equal(0, (await Json(await tech.GetAsync($"{Base}/sops/for-screen/{screen}")))["total"]!.GetValue<int>());
        await Problem(await tech.PostAsJsonAsync($"{Base}/sops/{S(v1["id"])}/acknowledge", new { }), HttpStatusCode.Conflict);
        await Problem(await tech.PostAsJsonAsync($"{Base}/sops/{S(v1["id"])}/activate", new { }), HttpStatusCode.Forbidden);
        await Json(await doctor.PostAsJsonAsync($"{Base}/sops/{S(v1["id"])}/activate", new { }));
        await Problem(await doctor.PostAsJsonAsync($"{Base}/sops/{S(v1["id"])}/activate", new { }), HttpStatusCode.Conflict);

        var list = await Json(await tech.GetAsync($"{Base}/sops/for-screen/{screen}"));
        var item = list["items"]!.AsArray().Single()!;
        Assert.Equal("1.0", S(item["version"]));
        Assert.False(item["acknowledged"]!.GetValue<bool>());
        Assert.Equal(1, list["notAcknowledged"]!.GetValue<int>());
        await Json(await tech.PostAsJsonAsync($"{Base}/sops/{S(v1["id"])}/acknowledge", new { }));
        await Json(await tech.PostAsJsonAsync($"{Base}/sops/{S(v1["id"])}/acknowledge", new { }));
        Assert.True((await Json(await tech.GetAsync($"{Base}/sops/for-screen/{screen}")))["items"]!.AsArray().Single()!["acknowledged"]!.GetValue<bool>());
        Assert.False((await Json(await courier.GetAsync($"{Base}/sops/for-screen/{screen}")))["items"]!.AsArray().Single()!["acknowledged"]!.GetValue<bool>());
        await Json(await courier.PostAsJsonAsync($"{Base}/sops/{S(v1["id"])}/acknowledge", new { }));
        var acks = await Json(await doctor.GetAsync($"{Base}/sops/{S(v1["id"])}/acknowledgements"));
        Assert.Single(acks["items"]!.AsArray(), a => S(a!["employeeId"]) == DemoDataSeeder.Technician);
        Assert.Single(acks["items"]!.AsArray(), a => S(a!["employeeId"]) == DemoDataSeeder.Courier);
        await Problem(await tech.GetAsync($"{Base}/sops/{S(v1["id"])}/acknowledgements"), HttpStatusCode.Forbidden);

        var v2 = await Json(await doctor.PostAsJsonAsync($"{Base}/sops", new { code, title = "Повідомлення про критичні значення (ред. 2)", version = "2.0", targetKind = "SCREEN", targetCode = screen }));
        await Json(await doctor.PostAsJsonAsync($"{Base}/sops/{S(v2["id"])}/activate", new { }));
        var afterV2 = await Json(await tech.GetAsync($"{Base}/sops/for-screen/{screen}"));
        var current = afterV2["items"]!.AsArray().Single()!;
        Assert.Equal("2.0", S(current["version"]));
        Assert.False(current["acknowledged"]!.GetValue<bool>());
        Assert.Equal(1, afterV2["notAcknowledged"]!.GetValue<int>());
        await Problem(await doctor.PostAsJsonAsync($"{Base}/sops/{S(v1["id"])}/activate", new { }), HttpStatusCode.Conflict);
        await Problem(await tech.PostAsJsonAsync($"{Base}/sops/{S(v1["id"])}/acknowledge", new { }), HttpStatusCode.Conflict);

        var all = await Json(await tech.GetAsync($"{Base}/sops?targetKind=SCREEN&targetCode={screen}"));
        Assert.Contains(all.AsArray(), s => S(s!["version"]) == "1.0" && S(s["status"]) == "ARCHIVED");
        Assert.Single((await Json(await tech.GetAsync($"{Base}/sops?status=ACTIVE&targetCode={screen}"))).AsArray());
        await Problem(await courier.GetAsync($"{Base}/sops"), HttpStatusCode.Forbidden);

        var testSop = await Json(await admin.PostAsJsonAsync($"{Base}/sops", new { code = code + "T", title = "Калій: преаналітика", targetKind = "TEST", targetCode = "K" + tag }));
        await Json(await admin.PostAsJsonAsync($"{Base}/sops/{S(testSop["id"])}/activate", new { }));
        Assert.Equal(1, (await Json(await tech.GetAsync($"{Base}/sops/for-screen/{screen}")))["total"]!.GetValue<int>());
        Assert.Equal(2, (await Json(await tech.GetAsync($"{Base}/sops/for-screen/{screen}?testCode=K{tag}")))["total"]!.GetValue<int>());
        Assert.True(await _f.Db(db => db.AuditLog.AnyAsync(a => a.Action == "ARCHIVE" && a.Entity == "lab_sop" && a.EntityId == S(v1["id"]))));

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        Assert.Empty((await Json(await adminB.GetAsync($"{Base}/sops"))).AsArray());
        Assert.Equal(0, (await Json(await adminB.GetAsync($"{Base}/sops/for-screen/{screen}")))["total"]!.GetValue<int>());
        await Problem(await adminB.PostAsJsonAsync($"{Base}/sops/{S(v2["id"])}/acknowledge", new { }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/sops/{S(v2["id"])}/activate", new { }), HttpStatusCode.NotFound);
        await Problem(await adminB.GetAsync($"{Base}/sops/{S(v2["id"])}/acknowledgements"), HttpStatusCode.NotFound);
        var b1 = await Json(await adminB.PostAsJsonAsync($"{Base}/sops", new { code, title = "Власна СОП", version = "1.0", targetKind = "SCREEN", targetCode = screen }));
        await Json(await adminB.PostAsJsonAsync($"{Base}/sops/{S(b1["id"])}/activate", new { }));
        var forB = (await Json(await adminB.GetAsync($"{Base}/sops/for-screen/{screen}")))["items"]!.AsArray().Single()!;
        Assert.Equal(S(b1["id"]), S(forB["id"]));
        Assert.Equal("2.0", S((await Json(await tech.GetAsync($"{Base}/sops/for-screen/{screen}")))["items"]!.AsArray().Single()!["version"]));
        Assert.Equal(2, await _f.Db(db => db.Sops.CountAsync(s => s.Code == code)));
        Assert.Equal(1, await _f.Db(db => db.Sops.CountAsync(s => s.Code == code), tenantB.TenantId));
    }

    [Fact]
    public async Task Staff_competency_grant_check_expiry_revoke_and_the_verify_check_per_tenant()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var tag = Tag();
        var emp = DemoDataSeeder.Technician;
        var target = "ANZ-" + tag;
        Assert.False((await Json(await admin.GetAsync($"{Base}/competencies/check?employeeId={emp}&kind=ANALYZER&targetCode={target}")))["allowed"]!.GetValue<bool>());
        var g = await Json(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Base}/competencies", new { employeeId = emp, kind = "ANALYZER", targetCode = target, validUntil = DateTime.UtcNow.AddMonths(6) }));
        Assert.True((await Json(await _f.As(DemoDataSeeder.Technician).GetAsync($"{Base}/competencies/check?employeeId={emp}&kind=analyzer&targetCode={target}")))["allowed"]!.GetValue<bool>());

        var glu = "T" + tag;
        await Json(await admin.PostAsJsonAsync($"{Base}/competencies", new { employeeId = emp, kind = "TEST", targetCode = glu, assessedAt = DateTime.UtcNow.AddYears(-2), validUntil = DateTime.UtcNow.AddDays(-1) }));
        var exp = await Json(await admin.GetAsync($"{Base}/competencies/check?employeeId={emp}&kind=TEST&targetCode={glu}"));
        Assert.False(exp["allowed"]!.GetValue<bool>());
        Assert.Contains("закінчився", S(exp["reason"]));
        await Problem(await admin.PostAsJsonAsync($"{Base}/competencies", new { employeeId = emp, kind = "TEST", targetCode = "ALT", validUntil = DateTime.UtcNow.AddYears(-5) }), HttpStatusCode.BadRequest);
        await Problem(await admin.PostAsJsonAsync($"{Base}/competencies", new { employeeId = emp, kind = "MAGIC", targetCode = "ALT" }), HttpStatusCode.BadRequest);
        await Problem(await admin.PostAsJsonAsync($"{Base}/competencies", new { employeeId = Guid.NewGuid().ToString(), kind = "TEST", targetCode = "ALT" }), HttpStatusCode.BadRequest);
        await Problem(await admin.PostAsJsonAsync($"{Base}/competencies", new { employeeId = emp, kind = "TEST", targetCode = "" }), HttpStatusCode.BadRequest);
        await Problem(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Base}/competencies", new { employeeId = emp, kind = "TEST", targetCode = "ALT" }), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Base}/competencies"), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Nurse).GetAsync($"{Base}/competencies/check?employeeId={emp}&kind=TEST&targetCode={glu}"), HttpStatusCode.Forbidden);

        await Problem(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Base}/competencies/{S(g["id"])}/revoke", new { reason = "Не пройшов переоцінку" }), HttpStatusCode.Forbidden);
        await Problem(await admin.PostAsJsonAsync($"{Base}/competencies/{S(g["id"])}/revoke", new { reason = "" }), HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.NoContent, (await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Base}/competencies/{S(g["id"])}/revoke", new { reason = "Не пройшов переоцінку" })).StatusCode);
        Assert.False((await Json(await admin.GetAsync($"{Base}/competencies/check?employeeId={emp}&kind=ANALYZER&targetCode={target}")))["allowed"]!.GetValue<bool>());
        var list = await Json(await _f.As(DemoDataSeeder.Technician).GetAsync($"{Base}/competencies?employeeId={emp}"));
        Assert.Contains(list.AsArray(), c => S(c!["targetCode"]) == glu && !c["isValid"]!.GetValue<bool>() && c["isActive"]!.GetValue<bool>());
        Assert.Contains(list.AsArray(), c => S(c!["targetCode"]) == target && !c["isActive"]!.GetValue<bool>() && !string.IsNullOrEmpty(S(c["employeeName"])));
        Assert.True(await _f.Db(db => db.AuditLog.AnyAsync(a => a.Action == "REVOKE_COMPETENCY" && a.EntityId == S(g["id"]))));

        var tenantA = await _f.CreateTenantAsync();
        var adminA = await _f.AsAsync(tenantA);
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await TenantLabAsync(adminA, tag);
        var patientA = await PatientAsync(adminA, "Допуск" + tag, "Марія", "1990-01-01");
        var (_, testA) = await OrderAsync(adminA, patientA);

        var off = await Json(await adminA.GetAsync($"{Base}/competencies/verify-check/{testA}"));
        Assert.True(off["allowed"]!.GetValue<bool>());
        Assert.Equal("OFF", S(off["mode"]));
        await Json(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { competencyCheckMode = "STRICT" }));
        var strict = await Json(await adminA.GetAsync($"{Base}/competencies/verify-check/{testA}"));
        Assert.False(strict["allowed"]!.GetValue<bool>());
        Assert.Equal("COMPETENCY_REQUIRED", S(strict["code"]));
        Assert.Equal("STRICT", S(strict["mode"]));
        var grantA = await Json(await adminA.PostAsJsonAsync($"{Base}/competencies", new { employeeId = tenantA.EmployeeId, kind = "TEST", targetCode = "CRP", validUntil = DateTime.UtcNow.AddMonths(6) }));
        Assert.True((await Json(await adminA.GetAsync($"{Base}/competencies/verify-check/{testA}?employeeId={tenantA.EmployeeId}")))["allowed"]!.GetValue<bool>());

        await Problem(await adminB.GetAsync($"{Base}/competencies/verify-check/{testA}"), HttpStatusCode.NotFound);
        Assert.Empty((await Json(await adminB.GetAsync($"{Base}/competencies"))).AsArray());
        Assert.False((await Json(await adminB.GetAsync($"{Base}/competencies/check?employeeId={tenantA.EmployeeId}&kind=TEST&targetCode=CRP")))["allowed"]!.GetValue<bool>());
        await Problem(await adminB.PostAsJsonAsync($"{Base}/competencies/{S(grantA["id"])}/revoke", new { reason = "Чужий" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/competencies", new { employeeId = tenantA.EmployeeId, kind = "TEST", targetCode = "CRP" }), HttpStatusCode.BadRequest);
        Assert.Equal(1, await _f.Db(db => db.Competencies.CountAsync(), tenantA.TenantId));
        Assert.Equal(0, await _f.Db(db => db.Competencies.CountAsync(), tenantB.TenantId));
    }

    [Fact]
    public async Task Merge_moves_orders_results_and_consents_admin_only_cannot_repeat_or_cycle_and_stays_in_the_tenant()
    {
        var tag = Tag();
        var tenantA = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenantA);
        await TenantLabAsync(admin, tag);
        var dup = await PatientAsync(admin, "Дубленко" + tag, "Злиття", "1979-03-03");
        var main = await PatientAsync(admin, "Дубленко" + tag, "Злиття", "1979-03-03");
        var (orderId, testId) = await OrderAsync(admin, dup);
        await Json(await admin.PutAsJsonAsync($"{Base}/results/{testId}", new { numericValue = 5.1 }));
        await Json(await admin.PutAsJsonAsync($"{Base}/patients/{dup}/consents", new { kind = "RESULTS_EMAIL", isGranted = true }));
        await Json(await admin.PutAsJsonAsync($"{Base}/patients/{dup}/consents", new { kind = "RESULTS_SMS", isGranted = true }));
        await Json(await admin.PutAsJsonAsync($"{Base}/patients/{main}/consents", new { kind = "RESULTS_SMS", isGranted = false }));

        await Problem(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Base}/patients/{DemoPatient}/merge-preview?targetId={DemoPatient}"), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Base}/patients/{DemoPatient}/merge", new { targetId = DemoPatient, reason = "дубль", confirm = true }), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Courier).GetAsync($"{Base}/patients/merges"), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Technician).GetAsync($"{Base}/patients/merges"), HttpStatusCode.Forbidden);
        Assert.True((await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Base}/patients/merges")).IsSuccessStatusCode);

        var preview = await Json(await admin.GetAsync($"{Base}/patients/{dup}/merge-preview?targetId={main}"));
        Assert.Equal(1, preview["moves"]!["orders"]!.GetValue<int>());
        Assert.Equal(1, preview["moves"]!["results"]!.GetValue<int>());
        Assert.Equal(2, preview["moves"]!["consents"]!.GetValue<int>());
        Assert.True(preview["irreversible"]!.GetValue<bool>());
        Assert.False(preview["ipnDiffers"]!.GetValue<bool>());
        await Problem(await admin.GetAsync($"{Base}/patients/{dup}/merge-preview"), HttpStatusCode.BadRequest);

        await Problem(await admin.PostAsJsonAsync($"{Base}/patients/{dup}/merge", new { targetId = main, reason = "дубль" }), HttpStatusCode.BadRequest);
        await Problem(await admin.PostAsJsonAsync($"{Base}/patients/{dup}/merge", new { targetId = main, confirm = true }), HttpStatusCode.BadRequest);

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Problem(await adminB.GetAsync($"{Base}/patients/{dup}/merge-preview?targetId={main}"), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/patients/{dup}/merge", new { targetId = main, reason = "чужий", confirm = true }), HttpStatusCode.NotFound);
        var ownB = await PatientAsync(adminB, "Власна" + tag, "Б", "1979-03-03");
        await Problem(await adminB.PostAsJsonAsync($"{Base}/patients/{ownB}/merge", new { targetId = main, reason = "чужа основна", confirm = true }), HttpStatusCode.NotFound);

        var merged = await Json(await admin.PostAsJsonAsync($"{Base}/patients/{dup}/merge", new { targetId = main, reason = "Подвійна реєстрація в реєстратурі", confirm = true }));
        Assert.Equal(main, S(merged["targetPatientId"]));
        Assert.Equal(1, merged["moved"]!["consents"]!.GetValue<int>());

        Assert.Equal(main, S((await Json(await admin.GetAsync($"{Base}/orders/{orderId}")))["patientId"]));
        await Problem(await admin.GetAsync($"{Base}/patients/{dup}"), HttpStatusCode.NotFound);
        Assert.Contains(orderId, (await Json(await admin.GetAsync($"{Base}/patients/{main}/history"))).ToJsonString());

        var consents = (await Json(await admin.GetAsync($"{Base}/patients/{main}/consents")))["items"]!.AsArray();
        Assert.False(consents.Single(c => S(c!["kind"]) == "RESULTS_SMS")!["isGranted"]!.GetValue<bool>());
        Assert.True(consents.Single(c => S(c!["kind"]) == "RESULTS_EMAIL")!["isGranted"]!.GetValue<bool>());

        var portal = await Json(await admin.GetAsync($"{Base}/portal/{dup}/orders"));
        Assert.Contains(portal.AsArray(), x => S(x!["id"]) == orderId);

        await Problem(await admin.PostAsJsonAsync($"{Base}/patients/{dup}/merge", new { targetId = main, reason = "ще раз", confirm = true }), HttpStatusCode.Conflict, "MERGE_ALREADY");
        await Problem(await admin.PostAsJsonAsync($"{Base}/patients/{main}/merge", new { targetId = dup, reason = "назад", confirm = true }), HttpStatusCode.Conflict, "MERGE_CYCLE");
        await Problem(await admin.PostAsJsonAsync($"{Base}/patients/{main}/merge", new { targetId = main, reason = "сам", confirm = true }), HttpStatusCode.Conflict, "MERGE_SAME");

        var journal = await Json(await admin.GetAsync($"{Base}/patients/merges?patientId={main}"));
        var entry = journal.AsArray().Single(j => S(j!["sourcePatientId"]) == dup)!;
        Assert.Equal(1, entry["moved"]!["orders"]!.GetValue<int>());
        Assert.Equal("Подвійна реєстрація в реєстратурі", S(entry["reason"]));
        Assert.False(string.IsNullOrEmpty(S(entry["mergedBy"])));
        Assert.Empty((await Json(await adminB.GetAsync($"{Base}/patients/merges"))).AsArray());
        Assert.True(await _f.Db(db => db.AuditLog.AnyAsync(a => a.Action == "MERGE_PATIENT" && a.Entity == "ord_patient" && a.EntityId == dup && a.UserId == tenantA.EmployeeId), tenantA.TenantId));
        Assert.Equal(1, await _f.Db(db => db.PatientMerges.CountAsync(), tenantA.TenantId));
        Assert.Equal(0, await _f.Db(db => db.PatientMerges.CountAsync(), tenantB.TenantId));
        Assert.Equal(RecordStates.Deleted, await _f.Db(db => db.Patients.Where(p => p.Id == dup).Select(p => p.RecordState).SingleAsync(), tenantA.TenantId));
    }

    [Fact]
    public async Task Different_tax_numbers_refuse_the_merge_without_the_extra_confirmation_and_mask_the_preview()
    {
        var tag = Tag();
        var admin = _f.As(DemoDataSeeder.Admin);
        var ipnA = "21" + Digits(8);
        var ipnB = "22" + Digits(8);
        var a = await PatientAsync(admin, "Різноіпн" + tag, "Анна", "1979-03-03", ipnA);
        var b = await PatientAsync(admin, "Різноіпн" + tag, "Анна", "1979-03-04", ipnB);

        var preview = await Json(await admin.GetAsync($"{Base}/patients/{a}/merge-preview?targetId={b}"));
        Assert.True(preview["ipnDiffers"]!.GetValue<bool>());
        Assert.Contains(preview["warnings"]!.AsArray(), w => S(w).Contains("ІПН"));
        Assert.Contains(preview["warnings"]!.AsArray(), w => S(w).Contains("дати народження"));
        Assert.Equal(ipnA, S(preview["source"]!["ipn"]));

        await Problem(await admin.PostAsJsonAsync($"{Base}/patients/{a}/merge", new { targetId = b, reason = "та сама особа", confirm = true }), HttpStatusCode.Conflict, "IPN_MISMATCH");
        Assert.Equal(0, await _f.Db(db => db.PatientMerges.CountAsync(m => m.SourcePatientId == a)));
        var ok = await Json(await admin.PostAsJsonAsync($"{Base}/patients/{a}/merge", new { targetId = b, reason = "Перевірено паспорт: помилка в ІПН", confirm = true, confirmDifferentIpn = true }));
        Assert.True(ok["differentIpnConfirmed"]!.GetValue<bool>());
        await Problem(await admin.GetAsync($"{Base}/patients/{a}/merge-preview?targetId={Guid.NewGuid()}"), HttpStatusCode.Conflict, "MERGE_ALREADY");
        var journal = await Json(await _f.As(DemoDataSeeder.Doctor).GetAsync($"{Base}/patients/merges?patientId={a}"));
        Assert.True(journal.AsArray().Single()!["differentIpnConfirmed"]!.GetValue<bool>());

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var c = await PatientAsync(adminB, "Різноіпн" + tag, "Анна", "1979-03-03", ipnA);
        var d = await PatientAsync(adminB, "Різноіпн" + tag, "Анна", "1979-03-03", ipnB);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/patients/{c}/merge", new { targetId = d, reason = "та сама особа", confirm = true }), HttpStatusCode.Conflict, "IPN_MISMATCH");
        await Problem(await adminB.GetAsync($"{Base}/patients/{a}/merge-preview?targetId={b}"), HttpStatusCode.NotFound);
        Assert.Empty((await Json(await adminB.GetAsync($"{Base}/patients/merges?patientId={a}"))).AsArray());
    }
}
