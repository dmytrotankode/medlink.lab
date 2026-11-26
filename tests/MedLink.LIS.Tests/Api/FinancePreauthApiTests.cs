using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class FinancePreauthApiTests
{
    private const string Base = "/api/v1/lab";
    private const string DemoPatient = "0b000000-0000-0000-0000-000000000002";
    private const string OtherDemoPatient = "0b000000-0000-0000-0000-000000000004";
    private readonly LisApiFactory _f;
    public FinancePreauthApiTests(LisApiFactory f) => _f = f;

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
    private static decimal D(JsonNode? n) => n!.GetValue<decimal>();
    private static string Tag() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private static Task<HttpResponseMessage> SetFinance(HttpClient admin, bool on) =>
        admin.PutAsJsonAsync($"{Base}/settings/lab", new { modules = new Dictionary<string, bool> { ["finance"] = on } });

    private async Task WithDemoFinance(Func<Task> body)
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var before = (await Json(await admin.GetAsync($"{Base}/settings/lab")))["moduleFinance"]!.GetValue<bool>();
        await Json(await SetFinance(admin, true));
        try { await body(); } finally { await Json(await SetFinance(admin, before)); }
    }

    private static async Task<string> InsurerAsync(HttpClient admin, string tag, Dictionary<string, decimal> prices)
    {
        var list = await Json(await admin.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-PA-" + tag, name = "Прайс погодження " + tag, isDefault = false, isActive = true, items = prices }));
        var payer = await Json(await admin.PostAsJsonAsync($"{Base}/payers", new
        {
            code = "INS-PA-" + tag, name = "Страхова з погодженням " + tag, kind = "INSURANCE", priceListId = S(list["id"]), coveragePct = 100.0,
            requiresAuthorization = true, isActive = true
        }));
        return S(payer["id"]);
    }

    private static JsonNode Charge(JsonNode bill, string code) => bill["charges"]!.AsArray().First(c => S(c!["code"]) == code)!;

    [Fact]
    public async Task Partial_approval_applied_charges_the_third_test_to_the_patient_and_recomputes_totals()
    {
        await WithDemoFinance(async () =>
        {
            var admin = _f.As(DemoDataSeeder.Admin);
            var reg = _f.As(DemoDataSeeder.Registrar);
            var fin = await _f.AsNewEmployeeAsync(LabRoles.Financier);
            var tag = Tag();
            var payerId = await InsurerAsync(admin, tag, new() { ["GLU"] = 100m, ["CREAT"] = 80m });

            await Problem(await reg.PostAsJsonAsync($"{Base}/preauths", new { payerId = "PATIENT", patientId = DemoPatient, testIds = new[] { "GLU" } }), HttpStatusCode.BadRequest);
            await Problem(await reg.PostAsJsonAsync($"{Base}/preauths", new { payerId, patientId = DemoPatient, testIds = Array.Empty<string>() }), HttpStatusCode.BadRequest);
            await Problem(await reg.PostAsJsonAsync($"{Base}/preauths", new { payerId, patientId = DemoPatient, testIds = new[] { "NO-SUCH-TEST" } }), HttpStatusCode.BadRequest);
            await Problem(await reg.PostAsJsonAsync($"{Base}/preauths", new { payerId, patientId = "no-such-patient", testIds = new[] { "GLU" } }), HttpStatusCode.BadRequest);

            var body = new { payerId, patientId = DemoPatient, testIds = new[] { "GLU", "CREAT", "UREA" }, note = "ДМС, планове обстеження " + tag };
            var pa = await Json(await reg.PostAsJsonAsync($"{Base}/preauths", body));
            Assert.Matches(@"^PA-\d{4}-\d{5}$", S(pa["number"]));
            Assert.Equal("REQUESTED", S(pa["status"]));
            Assert.Equal(3, pa["items"]!.AsArray().Count);
            var urea0 = pa["items"]!.AsArray().First(i => S(i!["code"]) == "UREA")!;
            Assert.Equal(100m + 80m + D(urea0["amount"]), D(pa["requestedAmount"]));
            Assert.Equal(100m, D(pa["items"]!.AsArray().First(i => S(i!["code"]) == "GLU")!["amount"]));
            var id = S(pa["id"]);

            await Problem(await fin.PostAsJsonAsync($"{Base}/preauths/{id}/approve", new { }), HttpStatusCode.BadRequest);
            await Problem(await fin.PostAsJsonAsync($"{Base}/preauths/{id}/approve", new { authorizationNumber = "ГЛ-0", validTo = DateTime.UtcNow.AddDays(-2) }), HttpStatusCode.BadRequest);
            await Problem(await fin.PostAsJsonAsync($"{Base}/preauths/{id}/approve", new { authorizationNumber = "ГЛ-0", approvedTestIds = new[] { "ALT" } }), HttpStatusCode.BadRequest);
            await Problem(await fin.PostAsJsonAsync($"{Base}/preauths/{id}/reject", new { }), HttpStatusCode.BadRequest);

            var rejected = await Json(await reg.PostAsJsonAsync($"{Base}/preauths", body));
            var rj = await Json(await fin.PostAsJsonAsync($"{Base}/preauths/{S(rejected["id"])}/reject", new { reason = "Послуга не входить до програми" }));
            Assert.Equal("REJECTED", S(rj["status"]));
            Assert.Equal("Послуга не входить до програми", S(rj["rejectReason"]));
            await Problem(await fin.PostAsJsonAsync($"{Base}/preauths/{S(rejected["id"])}/approve", new { authorizationNumber = "ГЛ-1" }), HttpStatusCode.Conflict);
            await Problem(await reg.PostAsJsonAsync($"{Base}/preauths/{S(rejected["id"])}/apply", new { orderId = "x" }), HttpStatusCode.Conflict);

            var letter = "ГЛ-" + tag;
            var ap = await Json(await fin.PostAsJsonAsync($"{Base}/preauths/{id}/approve", new { authorizationNumber = " " + letter + " ", validTo = DateTime.UtcNow.AddDays(30), approvedTestIds = new[] { "GLU", "CREAT" } }));
            Assert.Equal("APPROVED", S(ap["status"]));
            Assert.Equal(letter, S(ap["authorizationNumber"]));
            Assert.Equal(180m, D(ap["approvedAmount"]));
            Assert.False(ap["isExpired"]!.GetValue<bool>());
            Assert.Equal(new[] { "CREAT", "GLU" }, ap["items"]!.AsArray().Where(i => i!["isApproved"]!.GetValue<bool>()).Select(i => S(i!["code"])).ToArray());
            await Problem(await fin.PostAsJsonAsync($"{Base}/preauths/{id}/reject", new { reason = "пізно" }), HttpStatusCode.Conflict);

            var order = await Json(await reg.PostAsJsonAsync($"{Base}/orders", new { patientId = DemoPatient, testIds = new[] { "GLU", "CREAT", "UREA" } }));
            var orderId = S(order["id"]);
            var before = await Json(await reg.GetAsync($"{Base}/orders/{orderId}/billing"));
            Assert.Equal("PATIENT", S(before["payerKind"]));
            Assert.Equal(D(before["total"]), D(before["patientAmount"]));

            await Problem(await reg.PostAsJsonAsync($"{Base}/preauths/{id}/apply", new { orderId }), HttpStatusCode.Conflict, "PREAUTH_NOT_COVERED");
            var otherOrder = await Json(await reg.PostAsJsonAsync($"{Base}/orders", new { patientId = OtherDemoPatient, testIds = new[] { "GLU" } }));
            await Problem(await reg.PostAsJsonAsync($"{Base}/preauths/{id}/apply", new { orderId = S(otherOrder["id"]) }), HttpStatusCode.Conflict);
            await Problem(await reg.PostAsJsonAsync($"{Base}/preauths/{id}/apply", new { orderId = "no-such-order" }), HttpStatusCode.BadRequest);

            var applied = await Json(await reg.PostAsJsonAsync($"{Base}/preauths/{id}/apply", new { orderId, allowPartial = true }));
            Assert.Equal(new[] { "UREA" }, applied["uncovered"]!.AsArray().Select(S).ToArray());
            Assert.Equal(orderId, S(applied["preauth"]!["orderId"]));

            var bill = await Json(await reg.GetAsync($"{Base}/orders/{orderId}/billing"));
            Assert.Equal("INSURANCE", S(bill["payerKind"]));
            Assert.Equal(payerId, S(bill["payerId"]));
            Assert.Equal(letter, S(bill["authorizationNumber"]));
            var glu = Charge(bill, "GLU");
            var creat = Charge(bill, "CREAT");
            var urea = Charge(bill, "UREA");
            Assert.Equal(100m, D(glu["payerAmount"]));
            Assert.Equal(80m, D(creat["payerAmount"]));
            Assert.Equal("PATIENT", S(urea["payerKind"]));
            Assert.True(urea["isNotCovered"]!.GetValue<bool>());
            Assert.Equal(0m, D(urea["payerAmount"]));
            Assert.Equal(D(urea["amount"]), D(urea["patientAmount"]));
            Assert.Equal(180m, D(bill["payerAmount"]));
            Assert.Equal(D(urea["amount"]), D(bill["patientAmount"]));
            Assert.Equal(180m + D(urea["amount"]), D(bill["total"]));
            Assert.NotEqual(D(before["patientAmount"]), D(bill["patientAmount"]));

            await Problem(await reg.PostAsJsonAsync($"{Base}/preauths/{id}/cancel", new { reason = "помилка" }), HttpStatusCode.Conflict);
            var byOrder = (await Json(await fin.GetAsync($"{Base}/preauths?orderId={orderId}"))).AsArray();
            Assert.Equal(id, S(Assert.Single(byOrder)!["id"]));
            Assert.Equal(id, S((await Json(await fin.GetAsync($"{Base}/preauths/{S(pa["number"])}")))["id"]));
            Assert.Contains((await Json(await fin.GetAsync($"{Base}/preauths?status=REJECTED&payerId={payerId}"))).AsArray(), p => S(p!["id"]) == S(rejected["id"]));
            Assert.All((await Json(await fin.GetAsync($"{Base}/preauths?patientId={DemoPatient}"))).AsArray(), p => Assert.Equal(DemoPatient, S(p!["patientId"])));

            var pending = await Json(await reg.PostAsJsonAsync($"{Base}/preauths", body));
            await Problem(await reg.PostAsJsonAsync($"{Base}/preauths/{S(pending["id"])}/cancel", new { }), HttpStatusCode.BadRequest);
            var cancelled = await Json(await reg.PostAsJsonAsync($"{Base}/preauths/{S(pending["id"])}/cancel", new { reason = "Пацієнт відмовився" }));
            Assert.Equal("CANCELLED", S(cancelled["status"]));
            await Problem(await reg.PostAsJsonAsync($"{Base}/preauths/{S(pending["id"])}/cancel", new { reason = "ще раз" }), HttpStatusCode.Conflict);

            var expiring = await Json(await reg.PostAsJsonAsync($"{Base}/preauths", body));
            await Json(await fin.PostAsJsonAsync($"{Base}/preauths/{S(expiring["id"])}/approve", new { authorizationNumber = letter + "-2", validTo = DateTime.UtcNow.AddDays(1) }));
            await _f.Db(async db =>
            {
                var row = await db.Preauths.SingleAsync(p => p.Id == S(expiring["id"]));
                row.ValidTo = DateTime.UtcNow.AddDays(-3);
                await db.SaveChangesAsync();
                return 0;
            });
            Assert.True((await Json(await fin.GetAsync($"{Base}/preauths/{S(expiring["id"])}")))["isExpired"]!.GetValue<bool>());
            await Problem(await reg.PostAsJsonAsync($"{Base}/preauths/{S(expiring["id"])}/apply", new { orderId, allowPartial = true }), HttpStatusCode.Conflict);

            Assert.True(await _f.Db(db => db.AuditLog.AsNoTracking().AnyAsync(a => a.Action == "PREAUTH_APPLY" && a.EntityId == id)));
            Assert.True(await _f.Db(db => db.AuditLog.AsNoTracking().AnyAsync(a => a.Action == "PREAUTH_APPROVE" && a.EntityId == id)));
        });
    }

    [Fact]
    public async Task Preauth_rights_follow_the_roles()
    {
        await WithDemoFinance(async () =>
        {
            var admin = _f.As(DemoDataSeeder.Admin);
            var tag = Tag();
            var payerId = await InsurerAsync(admin, tag, new() { ["GLU"] = 90m });
            var body = new { payerId, patientId = DemoPatient, testIds = new[] { "GLU" } };

            var fin = await _f.AsNewEmployeeAsync(LabRoles.Financier);
            foreach (var reader in new[] { _f.As(DemoDataSeeder.Admin), _f.As(DemoDataSeeder.Nurse), _f.As(DemoDataSeeder.Registrar), fin })
                await Json(await reader.GetAsync($"{Base}/preauths?payerId={payerId}"));
            foreach (var denied in new[] { DemoDataSeeder.Doctor, DemoDataSeeder.Technician, DemoDataSeeder.Courier })
                await Problem(await _f.As(denied).GetAsync($"{Base}/preauths"), HttpStatusCode.Forbidden);

            var tech = _f.As(DemoDataSeeder.Technician);
            await Problem(await tech.PostAsJsonAsync($"{Base}/preauths", body), HttpStatusCode.Forbidden);
            await Problem(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync($"{Base}/preauths", body), HttpStatusCode.Forbidden);

            var byNurse = await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/preauths", body));
            var id = S(byNurse["id"]);
            await Problem(await tech.PostAsJsonAsync($"{Base}/preauths/{id}/approve", new { authorizationNumber = "ГЛ-Т" }), HttpStatusCode.Forbidden);
            await Problem(await tech.PostAsJsonAsync($"{Base}/preauths/{id}/reject", new { reason = "ні" }), HttpStatusCode.Forbidden);
            await Problem(await tech.PostAsJsonAsync($"{Base}/preauths/{id}/cancel", new { reason = "ні" }), HttpStatusCode.Forbidden);
            await Problem(await tech.PostAsJsonAsync($"{Base}/preauths/{id}/apply", new { orderId = "x" }), HttpStatusCode.Forbidden);
            Assert.Equal("REQUESTED", S((await Json(await fin.GetAsync($"{Base}/preauths/{id}")))["status"]));

            await Problem(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Base}/preauths/{id}/approve", new { authorizationNumber = "ГЛ-" + tag }), HttpStatusCode.Forbidden);
            await Json(await fin.PostAsJsonAsync($"{Base}/preauths/{id}/approve", new { authorizationNumber = "ГЛ-" + tag }));
            var order = await Json(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Base}/orders", new { patientId = DemoPatient, testIds = new[] { "GLU" } }));
            var applied = await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/preauths/{id}/apply", new { orderId = S(order["id"]) }));
            Assert.Empty(applied["uncovered"]!.AsArray());

            await Problem(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Base}/preauths", body), HttpStatusCode.Forbidden);
            var other = await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/preauths", body));
            Assert.Equal("CANCELLED", S((await Json(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Base}/preauths/{S(other["id"])}/cancel", new { reason = "дубль" })))["status"]));
        });
    }

    private static async Task<(string PayerId, string PatientId, string OrderId)> TenantDataAsync(HttpClient admin, string tag)
    {
        await Json(await SetFinance(admin, true));
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        foreach (var (code, price) in new[] { ("PA1", 110.0), ("PA2", 120.0), ("PA3", 130.0) })
            await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code, name = $"Показник {code} {tag}", unit = "ммоль/л", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM", price }));
        var payerId = await InsurerAsync(admin, tag, new() { ["PA1"] = 200m, ["PA2"] = 300m });
        var patient = await Json(await admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Погоджена", firstName = "Тенант " + tag, birthDate = "1984-03-04", gender = "F" }));
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId = S(patient["id"]), testIds = new[] { "PA1", "PA2", "PA3" } }));
        return (payerId, S(patient["id"]), S(order["id"]));
    }

    [Fact]
    public async Task Preauths_numbers_and_orders_stay_in_their_tenant()
    {
        var tenantA = await _f.CreateTenantAsync();
        var tenantB = await _f.CreateTenantAsync();
        var adminA = await _f.AsAsync(tenantA);
        var adminB = await _f.AsAsync(tenantB);
        var a = await TenantDataAsync(adminA, "A" + Tag());
        var b = await TenantDataAsync(adminB, "B" + Tag());

        var paA = await Json(await adminA.PostAsJsonAsync($"{Base}/preauths", new { payerId = a.PayerId, patientId = a.PatientId, testIds = new[] { "PA1", "PA2", "PA3" } }));
        var paB = await Json(await adminB.PostAsJsonAsync($"{Base}/preauths", new { payerId = b.PayerId, patientId = b.PatientId, testIds = new[] { "PA1", "PA2", "PA3" } }));
        Assert.EndsWith("-00001", S(paA["number"]));
        Assert.Equal(S(paA["number"]), S(paB["number"]));
        Assert.Equal(200m + 300m + 130m, D(paA["requestedAmount"]));

        var idA = S(paA["id"]);
        var idB = S(paB["id"]);
        Assert.Equal(new[] { idA }, (await Json(await adminA.GetAsync($"{Base}/preauths"))).AsArray().Select(p => S(p!["id"])).ToArray());
        Assert.Equal(new[] { idB }, (await Json(await adminB.GetAsync($"{Base}/preauths"))).AsArray().Select(p => S(p!["id"])).ToArray());
        await Problem(await adminB.GetAsync($"{Base}/preauths/{idA}"), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/preauths/{idA}/approve", new { authorizationNumber = "ГЛ-Б" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/preauths/{idA}/reject", new { reason = "чужий" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/preauths/{idA}/cancel", new { reason = "чужий" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/preauths/{idA}/apply", new { orderId = b.OrderId, allowPartial = true }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/preauths", new { payerId = a.PayerId, patientId = b.PatientId, testIds = new[] { "PA1" } }), HttpStatusCode.BadRequest);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/preauths", new { payerId = b.PayerId, patientId = a.PatientId, testIds = new[] { "PA1" } }), HttpStatusCode.BadRequest);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/preauths", new { payerId = b.PayerId, patientId = b.PatientId, orderId = a.OrderId, testIds = new[] { "PA1" } }), HttpStatusCode.BadRequest);

        foreach (var (client, id, data) in new[] { (adminA, idA, a), (adminB, idB, b) })
        {
            await Json(await client.PostAsJsonAsync($"{Base}/preauths/{id}/approve", new { authorizationNumber = "ГЛ-" + id[..6], approvedTestIds = new[] { "PA1", "PA2" } }));
            await Problem(await client.PostAsJsonAsync($"{Base}/preauths/{id}/apply", new { orderId = data.OrderId }), HttpStatusCode.Conflict, "PREAUTH_NOT_COVERED");
            var applied = await Json(await client.PostAsJsonAsync($"{Base}/preauths/{id}/apply", new { orderId = data.OrderId, allowPartial = true }));
            Assert.Equal(new[] { "PA3" }, applied["uncovered"]!.AsArray().Select(S).ToArray());
            var bill = await Json(await client.GetAsync($"{Base}/orders/{data.OrderId}/billing"));
            Assert.Equal(500m, D(bill["payerAmount"]));
            Assert.Equal(130m, D(bill["patientAmount"]));
            Assert.Equal(630m, D(bill["total"]));
            var pa3 = Charge(bill, "PA3");
            Assert.True(pa3["isNotCovered"]!.GetValue<bool>());
        }
        await Problem(await adminA.PostAsJsonAsync($"{Base}/preauths/{idA}/apply", new { orderId = b.OrderId, allowPartial = true }), HttpStatusCode.BadRequest);

        Assert.Equal(new[] { tenantA.TenantId }, await _f.Db(db => db.Preauths.AsNoTracking().Where(p => p.Id == idA).Select(p => p.TenantId).ToListAsync(), tenantA.TenantId));
        Assert.Empty(await _f.Db(db => db.Preauths.AsNoTracking().Where(p => p.Id == idA).Select(p => p.TenantId).ToListAsync(), tenantB.TenantId));
        Assert.Equal(3, await _f.Db(db => db.PreauthItems.AsNoTracking().CountAsync(i => i.PreauthId == idB), tenantB.TenantId));
        Assert.Equal(0, await _f.Db(db => db.PreauthItems.AsNoTracking().CountAsync(i => i.PreauthId == idB), tenantA.TenantId));
    }
}
