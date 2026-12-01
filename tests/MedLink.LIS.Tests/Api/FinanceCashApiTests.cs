using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class FinanceCashApiTests
{
    private const string Base = "/api/v1/lab";
    private const string PatientCash = "0b000000-0000-0000-0000-000000000004";
    private readonly LisApiFactory _f;
    public FinanceCashApiTests(LisApiFactory f) => _f = f;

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
    private static string Uniq() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private static Task<HttpResponseMessage> SetFinance(HttpClient admin, bool on) =>
        admin.PutAsJsonAsync($"{Base}/settings/lab", new { modules = new Dictionary<string, bool> { ["finance"] = on } });

    private async Task WithDemoFinance(bool on, Func<Task> body)
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var before = (await Json(await admin.GetAsync($"{Base}/settings/lab")))["moduleFinance"]!.GetValue<bool>();
        await Json(await SetFinance(admin, on));
        try { await body(); } finally { await Json(await SetFinance(admin, before)); }
    }

    private static object Today => new { from = DateTime.UtcNow.AddDays(-1), to = DateTime.UtcNow };

    [Fact]
    public async Task Finance_off_answers_404_module_disabled_before_the_right_and_payment_without_a_register_still_works()
    {
        string registerId = "";
        await WithDemoFinance(true, async () =>
        {
            var register = await Json(await _f.As(DemoDataSeeder.Admin).PostAsJsonAsync($"{Base}/cash/registers", new { code = "OFF" + Uniq(), name = "Каса вимкненого модуля", fiscalMode = "NONE" }));
            registerId = S(register["id"]);
        });
        await WithDemoFinance(false, async () =>
        {
            var admin = _f.As(DemoDataSeeder.Admin);
            Assert.False((await Json(await admin.GetAsync($"{Base}/settings/lab")))["moduleFinance"]!.GetValue<bool>());
            Assert.False((await Json(await admin.GetAsync($"{Base}/context/me")))["clinic"]!["modules"]!["finance"]!.GetValue<bool>());
            await Problem(await admin.PostAsJsonAsync($"{Base}/cash/registers/{registerId}/shifts", new { openingCash = 100 }), HttpStatusCode.NotFound, "MODULE_DISABLED");
            await Problem(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync($"{Base}/cash/registers/{registerId}/shifts", new { openingCash = 100 }), HttpStatusCode.NotFound, "MODULE_DISABLED");
            foreach (var path in new[] { "preauths", "cash/registers", "cash/adapters", "cash/shifts", "cash/fiscal-receipts", "finance/exports" })
                await Problem(await admin.GetAsync($"{Base}/{path}"), HttpStatusCode.NotFound, "MODULE_DISABLED");
            await Problem(await admin.PostAsJsonAsync($"{Base}/finance/exports", Today), HttpStatusCode.NotFound, "MODULE_DISABLED");
            Assert.Equal(0, await _f.Db(db => db.CashShifts.AsNoTracking().CountAsync(s => s.RegisterId == registerId)));

            var reg = _f.As(DemoDataSeeder.Registrar);
            var order = await Json(await reg.PostAsJsonAsync($"{Base}/orders", new { patientId = PatientCash, testIds = new[] { "GLU" } }));
            var orderId = S(order["id"]);
            await Problem(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 10, method = "CASH", registerId }), HttpStatusCode.NotFound, "MODULE_DISABLED");
            var bill = await Json(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 10, method = "CASH" }));
            Assert.Equal(10m, D(bill["paidAmount"]));
            Assert.Null(await _f.Db(db => db.Payments.AsNoTracking().Where(p => p.OrderId == orderId).Select(p => p.ShiftId).SingleAsync()));
        });
    }

    [Fact]
    public async Task Cash_register_shift_fiscal_receipts_z_report_and_finance_export()
    {
        await WithDemoFinance(true, async () =>
        {
            var admin = _f.As(DemoDataSeeder.Admin);
            var reg = _f.As(DemoDataSeeder.Registrar);
            var code = "K" + Uniq();

            await Problem(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code, name = "Каса 1", fiscalMode = "PRRO", adapterCode = "MANUAL" }), HttpStatusCode.BadRequest);
            await Problem(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code, name = "Каса 1", fiscalMode = "NONE", adapterCode = "NO-SUCH" }), HttpStatusCode.BadRequest);
            await Problem(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code, name = "Каса 1", fiscalMode = "FAKE" }), HttpStatusCode.BadRequest);
            await Problem(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code, name = "Каса 1", fiscalMode = "NONE", departmentId = "no-such-division" }), HttpStatusCode.BadRequest);
            await Problem(await reg.PostAsJsonAsync($"{Base}/cash/registers", new { code, name = "Каса 1", fiscalMode = "NONE" }), HttpStatusCode.Forbidden);
            var adapters = (await Json(await reg.GetAsync($"{Base}/cash/adapters"))).AsArray();
            Assert.Contains(adapters, a => S(a!["code"]) == "MANUAL");
            var divisionId = await _f.Db(db => db.Divisions.AsNoTracking().OrderBy(d => d.Code).Select(d => d.Id).FirstAsync());
            var register = await Json(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code, name = "Каса прийому", fiscalMode = "PRRO", fiscalNumber = "4000123456", adapterCode = "MANUAL", departmentId = divisionId }));
            Assert.Equal(divisionId, S(register["departmentId"]));
            var registerId = S(register["id"]);
            Assert.Equal(code, S(register["code"]));
            await Problem(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code, name = "Дубль", fiscalMode = "NONE" }), HttpStatusCode.Conflict);

            var order = await Json(await reg.PostAsJsonAsync($"{Base}/orders", new { patientId = PatientCash, testIds = new[] { "GLU", "CHOL" } }));
            var orderId = S(order["id"]);
            Assert.True(D((await Json(await reg.GetAsync($"{Base}/orders/{orderId}/billing")))["patientAmount"]) > 60);
            await Problem(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 50, method = "CASH", registerId }), HttpStatusCode.Conflict, "NO_OPEN_SHIFT");
            Assert.Equal(0m, D((await Json(await reg.GetAsync($"{Base}/orders/{orderId}/billing")))["paidAmount"]));

            var shift = await Json(await reg.PostAsJsonAsync($"{Base}/cash/registers/{registerId}/shifts", new { openingCash = 500 }));
            var shiftId = S(shift["id"]);
            Assert.Matches($@"^SH-{code}-\d{{4}}$", S(shift["number"]));
            Assert.Equal("OPEN", S(shift["status"]));
            await Problem(await reg.PostAsJsonAsync($"{Base}/cash/registers/{registerId}/shifts", new { openingCash = 0 }), HttpStatusCode.Conflict);
            Assert.Equal(S(shift["number"]), S((await Json(await reg.GetAsync($"{Base}/cash/registers"))).AsArray().First(r => S(r!["id"]) == registerId)!["openShift"]!["number"]));
            await Problem(await admin.PutAsJsonAsync($"{Base}/cash/registers/{registerId}", new { code, name = "Каса прийому", fiscalMode = "PRRO", fiscalNumber = "4000123456", isActive = false }), HttpStatusCode.Conflict);

            await Json(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 50, method = "CASH", registerId }));
            await Json(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 20, method = "CARD", registerId = code, terminalAuthCode = "A1B2C3" }));
            var receipts = (await Json(await reg.GetAsync($"{Base}/cash/fiscal-receipts?shiftId={shiftId}"))).AsArray();
            Assert.Equal(2, receipts.Count);
            Assert.All(receipts, r => Assert.Equal("PENDING", S(r!["status"])));
            Assert.All(receipts, r => Assert.StartsWith("Q-", S(r!["receiptNumber"])));
            Assert.Equal(2, await _f.Db(db => db.Payments.AsNoTracking().CountAsync(p => p.OrderId == orderId && p.ShiftId == shiftId && p.RegisterId == registerId)));

            await Problem(await reg.PostAsJsonAsync($"{Base}/cash/shifts/{shiftId}/close", new { actualCash = 550 }), HttpStatusCode.Conflict, "UNFISCALIZED_RECEIPTS");
            var cashReceipt = receipts.First(r => S(r!["method"]) == "CASH")!;
            var cardReceipt = receipts.First(r => S(r!["method"]) == "CARD")!;
            await Problem(await reg.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{S(cashReceipt["id"])}/confirm", new { }), HttpStatusCode.BadRequest);
            var confirmed = await Json(await reg.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{S(cashReceipt["id"])}/confirm", new { fiscalNumber = " 1234567890 " }));
            Assert.Equal("FISCALIZED", S(confirmed["status"]));
            Assert.Equal("1234567890", S(confirmed["fiscalNumber"]));
            Assert.NotNull(confirmed["fiscalAt"]);
            await Problem(await reg.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{S(cashReceipt["id"])}/confirm", new { fiscalNumber = "1" }), HttpStatusCode.Conflict);
            await Problem(await reg.PostAsync($"{Base}/cash/fiscal-receipts/{S(cardReceipt["id"])}/retry", null), HttpStatusCode.Conflict);
            await Problem(await reg.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{S(cardReceipt["id"])}/fail", new { }), HttpStatusCode.BadRequest);
            Assert.Equal("FAILED", S((await Json(await reg.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{S(cardReceipt["id"])}/fail", new { reason = "Немає зв'язку з ДПС" })))["status"]));
            Assert.Equal("PENDING", S((await Json(await reg.PostAsync($"{Base}/cash/fiscal-receipts/{S(cardReceipt["id"])}/retry", null)))["status"]));
            await Json(await reg.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{S(cardReceipt["id"])}/confirm", new { fiscalNumber = "1234567891" }));

            await Json(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 10, method = "REFUND", registerId }));
            var refund = (await Json(await reg.GetAsync($"{Base}/cash/fiscal-receipts?shiftId={shiftId}&status=PENDING"))).AsArray().Single();
            Assert.Equal("REFUND", S(refund!["kind"]));
            Assert.Equal(10m, D(refund["amount"]));
            await Json(await reg.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{S(refund["id"])}/confirm", new { fiscalNumber = "1234567892" }));

            var live = await Json(await reg.GetAsync($"{Base}/cash/shifts/{shiftId}"));
            Assert.Equal(540m, D(live["expectedCash"]));
            Assert.Equal(0, live["unfiscalized"]!.GetValue<int>());
            await Problem(await reg.GetAsync($"{Base}/cash/shifts/{shiftId}/z-report"), HttpStatusCode.Conflict);
            await Problem(await reg.PostAsJsonAsync($"{Base}/cash/shifts/{shiftId}/close", new { actualCash = -1 }), HttpStatusCode.BadRequest);
            var z = await Json(await reg.PostAsJsonAsync($"{Base}/cash/shifts/{shiftId}/close", new { actualCash = 538 }));
            Assert.Equal(1, z["zNumber"]!.GetValue<int>());
            Assert.Equal(50m, D(z["salesCash"])); Assert.Equal(20m, D(z["salesCard"])); Assert.Equal(10m, D(z["refundsTotal"]));
            Assert.Equal(540m, D(z["expectedCash"])); Assert.Equal(-2m, D(z["difference"]));
            Assert.Equal(0, z["unfiscalized"]!.GetValue<int>());
            Assert.Equal(3, z["receipts"]!.GetValue<int>());
            Assert.Equal(1, (await Json(await reg.GetAsync($"{Base}/cash/shifts/{shiftId}/z-report")))["zNumber"]!.GetValue<int>());
            Assert.Equal("CLOSED", S((await Json(await reg.GetAsync($"{Base}/cash/shifts?registerId={code}&status=CLOSED"))).AsArray().Single()!["status"]));
            await Problem(await reg.PostAsJsonAsync($"{Base}/cash/shifts/{shiftId}/close", new { actualCash = 540 }), HttpStatusCode.Conflict);
            await Problem(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 5, method = "CASH", registerId }), HttpStatusCode.Conflict, "NO_OPEN_SHIFT");

            var shift2 = await Json(await reg.PostAsJsonAsync($"{Base}/cash/registers/{registerId}/shifts", new { openingCash = 540 }));
            Assert.NotEqual(S(shift["number"]), S(shift2["number"]));
            await Json(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 5, method = "CASH", registerId }));
            var z2 = await Json(await reg.PostAsJsonAsync($"{Base}/cash/shifts/{S(shift2["id"])}/close", new { actualCash = 545, force = true }));
            Assert.Equal(2, z2["zNumber"]!.GetValue<int>());
            Assert.Equal(1, z2["unfiscalized"]!.GetValue<int>());
            Assert.True(z2["forcedWithUnfiscalized"]!.GetValue<bool>());

            var plain = await Json(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code = "N" + Uniq(), name = "Безготівкова", fiscalMode = "NONE" }));
            var plainShift = await Json(await reg.PostAsJsonAsync($"{Base}/cash/registers/{S(plain["id"])}/shifts", new { openingCash = 0 }));
            await Json(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 5, method = "CARD", registerId = S(plain["id"]), terminalAuthCode = "778899" }));
            var notRequired = (await Json(await reg.GetAsync($"{Base}/cash/fiscal-receipts?shiftId={S(plainShift["id"])}"))).AsArray().Single()!;
            Assert.Equal("NOT_REQUIRED", S(notRequired["status"]));
            await Problem(await reg.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{S(notRequired["id"])}/confirm", new { fiscalNumber = "9" }), HttpStatusCode.Conflict);
            var plainZ = await Json(await reg.PostAsJsonAsync($"{Base}/cash/shifts/{S(plainShift["id"])}/close", new { actualCash = 0 }));
            Assert.Equal(1, plainZ["zNumber"]!.GetValue<int>());
            Assert.Equal(5m, D(plainZ["salesCard"]));

            await Problem(await reg.PostAsJsonAsync($"{Base}/finance/exports", new { from = DateTime.UtcNow, to = DateTime.UtcNow.AddDays(-2) }), HttpStatusCode.BadRequest);
            var exp = await Json(await reg.PostAsJsonAsync($"{Base}/finance/exports", Today));
            Assert.Matches(@"^FX-\d{4}-\d{4}$", S(exp["number"]));
            Assert.Equal("READY", S(exp["status"]));
            Assert.True(exp["paymentsCount"]!.GetValue<int>() >= 5);
            var payload = await reg.GetStringAsync($"{Base}/finance/exports/{S(exp["id"])}/payload");
            Assert.Contains("1234567890", payload);
            Assert.Contains(code, payload);
            Assert.Contains(S(shift["number"]), payload);
            await Problem(await reg.PostAsJsonAsync($"{Base}/finance/exports", Today), HttpStatusCode.Conflict);

            var shift3 = await Json(await reg.PostAsJsonAsync($"{Base}/cash/registers/{S(plain["id"])}/shifts", new { openingCash = 0 }));
            var later = await Json(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 3, method = "CASH", registerId = S(plain["id"]) }));
            var laterReceipt = S(later["payments"]!.AsArray().Last()!["receiptNumber"]);
            var second = await Json(await reg.PostAsJsonAsync($"{Base}/finance/exports", Today));
            Assert.Equal(1, second["paymentsCount"]!.GetValue<int>());
            Assert.Equal(0, second["chargesCount"]!.GetValue<int>());
            Assert.Equal(3m, D(second["paymentsAmount"]));
            var secondPayload = JsonNode.Parse(await reg.GetStringAsync($"{Base}/finance/exports/{S(second["id"])}/payload"))!;
            Assert.Equal(laterReceipt, S(secondPayload["payments"]!.AsArray().Single()!["ReceiptNumber"]));
            Assert.Equal(S(shift3["number"]), S(secondPayload["payments"]![0]!["shiftNumber"]));
            Assert.DoesNotContain("1234567890", secondPayload.ToJsonString());

            var fin = await _f.AsNewEmployeeAsync(LabRoles.Financier);
            await Problem(await reg.PostAsync($"{Base}/finance/exports/{S(exp["id"])}/confirm", null), HttpStatusCode.Forbidden);
            await Problem(await fin.PostAsync($"{Base}/finance/exports/{S(exp["id"])}/confirm", null), HttpStatusCode.Conflict);
            var sent = await Json(await reg.PostAsJsonAsync($"{Base}/finance/exports/{S(exp["id"])}/sent", new { externalRef = "MIS-778" }));
            Assert.Equal("SENT", S(sent["status"]));
            Assert.Equal("MIS-778", S(sent["externalRef"]));
            await Problem(await reg.PostAsJsonAsync($"{Base}/finance/exports/{S(exp["id"])}/sent", new { }), HttpStatusCode.Conflict);
            await Problem(await reg.PostAsync($"{Base}/finance/exports/{S(exp["id"])}/cancel", null), HttpStatusCode.Forbidden);
            Assert.Equal("CANCELLED", S((await Json(await admin.PostAsync($"{Base}/finance/exports/{S(exp["id"])}/cancel", null)))["status"]));
            await Problem(await admin.PostAsync($"{Base}/finance/exports/{S(exp["id"])}/cancel", null), HttpStatusCode.Conflict);
            var again = await Json(await reg.PostAsJsonAsync($"{Base}/finance/exports", Today));
            Assert.Equal(exp["paymentsCount"]!.GetValue<int>(), again["paymentsCount"]!.GetValue<int>());
            await Json(await reg.PostAsJsonAsync($"{Base}/finance/exports/{S(again["id"])}/sent", new { externalRef = "MIS-1" }));
            Assert.Equal("CONFIRMED", S((await Json(await fin.PostAsync($"{Base}/finance/exports/{S(again["id"])}/confirm", null)))["status"]));
            await Problem(await admin.PostAsync($"{Base}/finance/exports/{S(again["id"])}/cancel", null), HttpStatusCode.Conflict);
            Assert.Contains((await Json(await reg.GetAsync($"{Base}/finance/exports?status=CONFIRMED"))).AsArray(), e => S(e!["id"]) == S(again["id"]));
            Assert.True(await _f.Db(db => db.Payments.AsNoTracking().AnyAsync(p => p.OrderId == orderId && p.ExportBatchId == S(again["id"]))));
        });
    }

    [Fact]
    public async Task Cash_rights_follow_the_roles()
    {
        await WithDemoFinance(true, async () =>
        {
            var admin = _f.As(DemoDataSeeder.Admin);
            var register = await Json(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code = "R" + Uniq(), name = "Каса ролей", fiscalMode = "RRO", fiscalNumber = "3000111222" }));
            var registerId = S(register["id"]);

            foreach (var reader in new[] { DemoDataSeeder.Admin, DemoDataSeeder.Nurse, DemoDataSeeder.Registrar })
                foreach (var path in new[] { "cash/registers", "cash/adapters", "cash/shifts", "cash/fiscal-receipts", "finance/exports" })
                    await Json(await _f.As(reader).GetAsync($"{Base}/{path}"));
            foreach (var denied in new[] { DemoDataSeeder.Doctor, DemoDataSeeder.Technician, DemoDataSeeder.Courier })
                await Problem(await _f.As(denied).GetAsync($"{Base}/cash/registers"), HttpStatusCode.Forbidden);

            var tech = _f.As(DemoDataSeeder.Technician);
            var nurse = _f.As(DemoDataSeeder.Nurse);
            await Problem(await nurse.PostAsJsonAsync($"{Base}/cash/registers", new { code = "X" + Uniq(), name = "x", fiscalMode = "NONE" }), HttpStatusCode.Forbidden);
            await Problem(await nurse.PutAsJsonAsync($"{Base}/cash/registers/{registerId}", new { code = "X", name = "x", fiscalMode = "NONE" }), HttpStatusCode.Forbidden);
            await Problem(await tech.PostAsJsonAsync($"{Base}/cash/registers/{registerId}/shifts", new { openingCash = 0 }), HttpStatusCode.Forbidden);
            var shift = await Json(await nurse.PostAsJsonAsync($"{Base}/cash/registers/{registerId}/shifts", new { openingCash = 0 }));
            var order = await Json(await nurse.PostAsJsonAsync($"{Base}/orders", new { patientId = PatientCash, testIds = new[] { "GLU" } }));
            await Problem(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync($"{Base}/orders/{S(order["id"])}/payments", new { amount = 5, method = "CASH", registerId }), HttpStatusCode.Forbidden);
            await Json(await nurse.PostAsJsonAsync($"{Base}/orders/{S(order["id"])}/payments", new { amount = 5, method = "CASH", registerId }));
            var receipt = (await Json(await nurse.GetAsync($"{Base}/cash/fiscal-receipts?shiftId={S(shift["id"])}"))).AsArray().Single()!;
            await Problem(await tech.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{S(receipt["id"])}/confirm", new { fiscalNumber = "1" }), HttpStatusCode.Forbidden);
            await Problem(await tech.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{S(receipt["id"])}/fail", new { reason = "x" }), HttpStatusCode.Forbidden);
            await Problem(await tech.PostAsync($"{Base}/cash/fiscal-receipts/{S(receipt["id"])}/retry", null), HttpStatusCode.Forbidden);
            await Json(await nurse.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{S(receipt["id"])}/fail", new { reason = "Збій зв'язку" }));
            await Json(await nurse.PostAsync($"{Base}/cash/fiscal-receipts/{S(receipt["id"])}/retry", null));
            await Json(await nurse.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{S(receipt["id"])}/confirm", new { fiscalNumber = "77" }));
            await Problem(await tech.PostAsJsonAsync($"{Base}/cash/shifts/{S(shift["id"])}/close", new { actualCash = 5 }), HttpStatusCode.Forbidden);
            await Json(await nurse.PostAsJsonAsync($"{Base}/cash/shifts/{S(shift["id"])}/close", new { actualCash = 5 }));

            await Problem(await nurse.PostAsJsonAsync($"{Base}/finance/exports", Today), HttpStatusCode.Forbidden);
            await Problem(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Base}/finance/exports", Today), HttpStatusCode.Forbidden);
            var exp = await Json(await admin.PostAsJsonAsync($"{Base}/finance/exports", Today));
            await Problem(await nurse.PostAsJsonAsync($"{Base}/finance/exports/{S(exp["id"])}/sent", new { }), HttpStatusCode.Forbidden);
            await Json(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Base}/finance/exports/{S(exp["id"])}/sent", new { }));
            await Problem(await nurse.PostAsync($"{Base}/finance/exports/{S(exp["id"])}/confirm", null), HttpStatusCode.Forbidden);
            await Problem(await nurse.PostAsync($"{Base}/finance/exports/{S(exp["id"])}/cancel", null), HttpStatusCode.Forbidden);
            await Json(await admin.PostAsync($"{Base}/finance/exports/{S(exp["id"])}/cancel", null));
        });
    }

    private static async Task<(string OrderId, string RegisterId)> TenantCashAsync(HttpClient admin, string tag)
    {
        await Json(await SetFinance(admin, true));
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code = "KS1", name = "Касовий показник " + tag, unit = "ммоль/л", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM", price = 200.0 }));
        var patient = await Json(await admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Касова", firstName = "Тенант " + tag, birthDate = "1983-02-03", gender = "F" }));
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId = S(patient["id"]), testIds = new[] { "KS1" } }));
        var register = await Json(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code = "K1", name = "Каса тенанта " + tag, fiscalMode = "PRRO", fiscalNumber = "4000" + tag[..4] }));
        return (S(order["id"]), S(register["id"]));
    }

    [Fact]
    public async Task Registers_shifts_receipts_and_exports_stay_in_their_tenant()
    {
        var tenantA = await _f.CreateTenantAsync();
        var tenantB = await _f.CreateTenantAsync();
        var adminA = await _f.AsAsync(tenantA);
        var adminB = await _f.AsAsync(tenantB);
        var a = await TenantCashAsync(adminA, "A" + Uniq());
        var b = await TenantCashAsync(adminB, "B" + Uniq());
        Assert.NotEqual(a.RegisterId, b.RegisterId);

        var results = new Dictionary<string, (string ShiftId, string ReceiptId, string ExportId, string ReceiptNumber)>();
        foreach (var (key, client, data) in new[] { ("A", adminA, a), ("B", adminB, b) })
        {
            var shift = await Json(await client.PostAsJsonAsync($"{Base}/cash/registers/K1/shifts", new { openingCash = 100 }));
            Assert.Equal("SH-K1-0001", S(shift["number"]));
            var bill = await Json(await client.PostAsJsonAsync($"{Base}/orders/{data.OrderId}/payments", new { amount = 200, method = "CASH", registerId = data.RegisterId }));
            var receiptNumber = S(bill["payments"]![0]!["receiptNumber"]);
            var receipt = (await Json(await client.GetAsync($"{Base}/cash/fiscal-receipts"))).AsArray().Single()!;
            await Json(await client.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{S(receipt["id"])}/confirm", new { fiscalNumber = "FN-" + key }));
            var z = await Json(await client.PostAsJsonAsync($"{Base}/cash/shifts/{S(shift["id"])}/close", new { actualCash = 300 }));
            Assert.Equal(1, z["zNumber"]!.GetValue<int>());
            Assert.Equal(200m, D(z["salesCash"]));
            var exp = await Json(await client.PostAsJsonAsync($"{Base}/finance/exports", Today));
            Assert.EndsWith("-0001", S(exp["number"]));
            Assert.Equal(1, exp["paymentsCount"]!.GetValue<int>());
            var payload = await client.GetStringAsync($"{Base}/finance/exports/{S(exp["id"])}/payload");
            Assert.Contains("FN-" + key, payload);
            Assert.Contains(receiptNumber, payload);
            results[key] = (S(shift["id"]), S(receipt["id"]), S(exp["id"]), receiptNumber);
        }
        Assert.DoesNotContain("FN-A", await adminB.GetStringAsync($"{Base}/finance/exports/{results["B"].ExportId}/payload"));

        var ra = results["A"];
        Assert.DoesNotContain((await Json(await adminB.GetAsync($"{Base}/cash/registers?includeInactive=true"))).AsArray(), r => S(r!["id"]) == a.RegisterId);
        Assert.DoesNotContain((await Json(await adminB.GetAsync($"{Base}/cash/shifts"))).AsArray(), s => S(s!["id"]) == ra.ShiftId);
        Assert.DoesNotContain((await Json(await adminB.GetAsync($"{Base}/cash/fiscal-receipts"))).AsArray(), r => S(r!["id"]) == ra.ReceiptId);
        Assert.DoesNotContain((await Json(await adminB.GetAsync($"{Base}/finance/exports"))).AsArray(), e => S(e!["id"]) == ra.ExportId);
        await Problem(await adminB.PutAsJsonAsync($"{Base}/cash/registers/{a.RegisterId}", new { code = "K9", name = "чужа", fiscalMode = "NONE" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/cash/registers/{a.RegisterId}/shifts", new { openingCash = 0 }), HttpStatusCode.NotFound);
        await Problem(await adminB.GetAsync($"{Base}/cash/shifts/{ra.ShiftId}"), HttpStatusCode.NotFound);
        await Problem(await adminB.GetAsync($"{Base}/cash/shifts/{ra.ShiftId}/z-report"), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/cash/shifts/{ra.ShiftId}/close", new { actualCash = 0 }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{ra.ReceiptId}/confirm", new { fiscalNumber = "x" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/cash/fiscal-receipts/{ra.ReceiptId}/fail", new { reason = "x" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsync($"{Base}/cash/fiscal-receipts/{ra.ReceiptId}/retry", null), HttpStatusCode.NotFound);
        await Problem(await adminB.GetAsync($"{Base}/finance/exports/{ra.ExportId}/payload"), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/finance/exports/{ra.ExportId}/sent", new { }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsync($"{Base}/finance/exports/{ra.ExportId}/confirm", null), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsync($"{Base}/finance/exports/{ra.ExportId}/cancel", null), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/orders/{b.OrderId}/payments", new { amount = 1, method = "REFUND", registerId = a.RegisterId }), HttpStatusCode.NotFound);

        Assert.Equal(new[] { tenantA.TenantId }, await _f.Db(db => db.CashShifts.AsNoTracking().Where(s => s.Id == ra.ShiftId).Select(s => s.TenantId).ToListAsync(), tenantA.TenantId));
        Assert.Empty(await _f.Db(db => db.FiscalReceipts.AsNoTracking().Where(r => r.Id == ra.ReceiptId).Select(r => r.Id).ToListAsync(), tenantB.TenantId));
        Assert.Equal("READY", await _f.Db(db => db.FinanceExports.AsNoTracking().Where(e => e.Id == ra.ExportId).Select(e => e.Status).SingleAsync(), tenantA.TenantId));
    }
}
