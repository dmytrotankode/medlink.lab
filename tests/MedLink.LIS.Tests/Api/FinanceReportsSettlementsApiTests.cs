using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class FinanceReportsSettlementsApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public FinanceReportsSettlementsApiTests(LisApiFactory f) => _f = f;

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

    private sealed record TenantData(string TenantId, HttpClient Admin, string Tag, string InsurerId, string InsurerName, string PerformerId, string PatientId, string DivisionId, string DivisionName);

    private async Task<TenantData> TenantAsync(string tag)
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        await Json(await admin.PutAsJsonAsync($"{Base}/settings/lab", new { modules = new Dictionary<string, bool> { ["finance"] = true } }));
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        foreach (var (code, price) in new[] { ("FR1", 100.0), ("FR2", 50.0) })
            await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code, name = $"Фінансовий показник {code} {tag}", unit = "ммоль/л", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM", price }));
        var list = await Json(await admin.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-FR", name = "Прайс страхової " + tag, isActive = true, items = new Dictionary<string, decimal> { ["FR1"] = 100m } }));
        var insurerName = "Страхова звітів " + tag;
        var insurer = await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "INS-FR", name = insurerName, organizationName = "ПрАТ " + tag, kind = "INSURANCE", priceListId = S(list["id"]), coveragePct = 100.0, isActive = true }));
        var performer = await Json(await admin.PostAsJsonAsync($"{Base}/performers", new { code = "EXT-FR", name = "Зовнішня лабораторія " + tag, kind = "EXTERNAL", exchangeMode = "MANUAL", isActive = true }));
        await Json(await admin.PutAsJsonAsync($"{Base}/performers/{S(performer["id"])}/tests", new[] { new { testId = "FR2", externalCode = "EXT-FR2", cost = 30.0, tatHours = 48, isDefaultRoute = false, isActive = true } }));
        var patient = await Json(await admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Звітна", firstName = "Тенант " + tag, birthDate = "1980-01-02", gender = "F" }));
        var division = await _f.Db(db => db.Divisions.AsNoTracking().Select(d => new { d.Id, d.Name }).SingleAsync(), tenant.TenantId);
        return new TenantData(tenant.TenantId, admin, tag, S(insurer["id"]), insurerName, S(performer["id"]), S(patient["id"]), division.Id, division.Name);
    }

    private static async Task<(string ItemId, string External, string OrderId)> SentOutItemAsync(TenantData t, bool withResult)
    {
        var c = t.Admin;
        var order = await Json(await c.PostAsJsonAsync($"{Base}/orders", new { patientId = t.PatientId, testIds = new[] { "FR2" } }));
        var barcode = S(order["samples"]![0]!["barcode"]);
        await Json(await c.PostAsJsonAsync($"{Base}/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        await Json(await c.PostAsJsonAsync($"{Base}/samples/{barcode}/receive", new { }));
        var orderTestId = S(order["tests"]![0]!["id"]);
        await Json(await c.PutAsJsonAsync($"{Base}/order-tests/{orderTestId}/performer", new { performerId = t.PerformerId, reason = "Відправка партнеру" }));
        var so = await Json(await c.PostAsJsonAsync($"{Base}/send-out", new { performerId = t.PerformerId, orderTestIds = new[] { orderTestId } }));
        so = await Json(await c.PostAsJsonAsync($"{Base}/send-out/{S(so["id"])}/dispatch", new { temperature = 4.5 }));
        var itemId = S(so["items"]![0]!["id"]);
        var ext = "EXT-" + Uniq();
        await Json(await c.PostAsJsonAsync($"{Base}/send-out/{S(so["id"])}/accept", new { externalBatchNumber = "B-" + ext, externalOrderNumbers = new Dictionary<string, string> { [itemId] = ext } }));
        if (withResult) await Json(await c.PostAsJsonAsync($"{Base}/send-out/items/{itemId}/result", new { numericValue = 5.5 }));
        return (itemId, ext, S(order["id"]));
    }

    [Fact]
    public async Task Ageing_revenue_receivables_patient_debt_and_margin_are_computed_per_tenant()
    {
        foreach (var label in new[] { "A", "B" })
        {
            var t = await TenantAsync(label + Uniq());
            var c = t.Admin;
            var from = DateTime.UtcNow.AddDays(-60).ToString("yyyy-MM-dd"); var to = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd");
            await Problem(await c.GetAsync($"{Base}/finance/reports/revenue?groupBy=zzz"), HttpStatusCode.BadRequest);
            await Problem(await c.GetAsync($"{Base}/finance/reports/revenue?from={to}&to={from}"), HttpStatusCode.BadRequest);

            var insured = await Json(await c.PostAsJsonAsync($"{Base}/orders", new { patientId = t.PatientId, payerId = t.InsurerId, testIds = new[] { "FR1" } }));
            var invoice = await Json(await c.PostAsync($"{Base}/orders/{S(insured["id"])}/invoice", null));
            Assert.Equal(100m, D(invoice["amount"]));
            await _f.Db(async db =>
            {
                var row = await db.Invoices.SingleAsync(i => i.Id == S(invoice["id"]));
                row.IssuedAt = DateTime.UtcNow.AddDays(-45);
                await db.SaveChangesAsync();
                return 0;
            }, t.TenantId);
            var sent = await SentOutItemAsync(t, withResult: false);
            await Json(await c.PostAsJsonAsync($"{Base}/orders/{sent.OrderId}/payments", new { amount = 20, method = "CARD" }));

            var rcv = await Json(await c.GetAsync($"{Base}/finance/reports/receivables"));
            var row = Assert.Single(rcv["rows"]!.AsArray())!;
            Assert.Equal(t.InsurerId, S(row["payerId"]));
            Assert.Equal(100m, D(row["invoiced"]));
            Assert.Equal(100m, D(row["outstanding"]));
            Assert.Equal(0m, D(row["age0_30"]));
            Assert.Equal(100m, D(row["age31_60"]));
            Assert.Equal(0m, D(row["age61_90"]));
            Assert.Equal(0m, D(row["age90plus"]));
            Assert.Equal(0m, D(row["notInvoiced"]));
            Assert.Equal(1, rcv["patientDebt"]!["orders"]!.GetValue<int>());
            Assert.Equal(30m, D(rcv["patientDebt"]!["amount"]));
            var older = await Json(await c.GetAsync($"{Base}/finance/reports/receivables?asOf={DateTime.UtcNow.AddDays(30):yyyy-MM-dd}"));
            Assert.Equal(100m, D(older["rows"]![0]!["age61_90"]));

            var byPayer = await Json(await c.GetAsync($"{Base}/finance/reports/revenue?from={from}&to={to}&groupBy=payer"));
            Assert.Equal(150m, D(byPayer["totals"]!["amount"]));
            Assert.Equal(2, byPayer["totals"]!["orders"]!.GetValue<int>());
            Assert.Equal(100m, D(byPayer["totals"]!["payerAmount"]));
            Assert.Equal(20m, D(byPayer["received"]!["card"]));
            Assert.Equal(20m, D(byPayer["received"]!["net"]));
            Assert.Contains(byPayer["rows"]!.AsArray(), r => S(r!["label"]) == "ПрАТ " + t.Tag && D(r["amount"]) == 100m);
            var byProgram = await Json(await c.GetAsync($"{Base}/finance/reports/revenue?from={from}&to={to}&groupBy=program"));
            Assert.Contains(byProgram["rows"]!.AsArray(), r => S(r!["label"]) == t.InsurerName && D(r["payerAmount"]) == 100m);
            var byService = await Json(await c.GetAsync($"{Base}/finance/reports/revenue?from={from}&to={to}&groupBy=service"));
            Assert.Equal(new[] { "FR1", "FR2" }, byService["rows"]!.AsArray().Select(r => S(r!["key"])).OrderBy(x => x).ToArray());
            var byPoint = await Json(await c.GetAsync($"{Base}/finance/reports/revenue?from={from}&to={to}&groupBy=point"));
            var point = Assert.Single(byPoint["rows"]!.AsArray())!;
            Assert.Equal(t.DivisionId, S(point["key"]));
            Assert.Equal(t.DivisionName, S(point["label"]));

            var margin = await Json(await c.GetAsync($"{Base}/finance/reports/margin?from={from}&to={to}"));
            Assert.False(margin["reagentCostIncluded"]!.GetValue<bool>());
            Assert.Equal(150m, D(margin["totals"]!["revenue"]));
            Assert.Equal(30m, D(margin["totals"]!["sendOutCost"]));
            Assert.Equal(120m, D(margin["totals"]!["margin"]));
            Assert.Equal(80m, D(margin["totals"]!["marginPct"]));
            Assert.Equal(20m, D(margin["byService"]!.AsArray().Single(r => S(r!["code"]) == "FR2")!["margin"]));
            var perf = Assert.Single(margin["byPerformer"]!.AsArray())!;
            Assert.Equal(t.PerformerId, S(perf["performerId"]));
            Assert.Equal(30m, D(perf["cost"]));

            await Json(await c.PostAsync($"{Base}/invoices/{S(invoice["id"])}/paid", null));
            var paid = await Json(await c.GetAsync($"{Base}/finance/reports/receivables"));
            Assert.Equal(0m, D(paid["rows"]![0]!["outstanding"]));
            Assert.Equal(100m, D(paid["rows"]![0]!["paid"]));
            Assert.Equal(0m, D(paid["rows"]![0]!["age31_60"]));
        }
    }

    [Fact]
    public async Task Performer_invoices_are_reconciled_paid_only_when_reconciled_and_stay_in_their_tenant()
    {
        var t = await TenantAsync("S" + Uniq());
        var c = t.Admin;
        var good = await SentOutItemAsync(t, withResult: true);
        var diff = await SentOutItemAsync(t, withResult: false);
        var unbilledItem = await SentOutItemAsync(t, withResult: false);

        await Problem(await c.PostAsJsonAsync($"{Base}/performer-invoices", new { performerId = t.PerformerId, number = "BAD", amount = 999, lines = new[] { new { externalOrderNumber = good.External, amount = 30 } } }), HttpStatusCode.BadRequest);
        await Problem(await c.PostAsJsonAsync($"{Base}/performer-invoices", new { performerId = t.PerformerId, number = "", amount = 0 }), HttpStatusCode.BadRequest);
        await Problem(await c.PostAsJsonAsync($"{Base}/performer-invoices", new { performerId = "no-such", number = "X", amount = 0 }), HttpStatusCode.BadRequest);
        await Problem(await c.PostAsJsonAsync($"{Base}/performer-invoices", new { performerId = t.PerformerId, number = "X", amount = 30, lines = new[] { new { sendOutItemId = "no-such-item", amount = 30 } } }), HttpStatusCode.BadRequest);

        var inv = await Json(await c.PostAsJsonAsync($"{Base}/performer-invoices", new { performerId = t.PerformerId, number = "INV-1", invoiceDate = DateTime.UtcNow, amount = 30, lines = new[] { new { externalOrderNumber = good.External, externalCode = "EXT-FR2", description = "Показник FR2", amount = 30 } } }));
        Assert.Equal("RECEIVED", S(inv["status"]));
        await Problem(await c.PostAsJsonAsync($"{Base}/performer-invoices", new { performerId = t.PerformerId, number = "INV-1", amount = 1 }), HttpStatusCode.Conflict);
        await Problem(await c.PostAsJsonAsync($"{Base}/performer-invoices/{S(inv["id"])}/pay", new { }), HttpStatusCode.Conflict, "NOT_RECONCILED");
        var rec = await Json(await c.PostAsync($"{Base}/performer-invoices/{S(inv["id"])}/reconcile", null));
        Assert.Equal("RECONCILED", S(rec["invoice"]!["status"]));
        Assert.Equal(0m, D(rec["invoice"]!["difference"]));
        Assert.Equal("MATCHED", S(rec["invoice"]!["lines"]![0]!["matchStatus"]));
        Assert.Equal(good.ItemId, S(rec["invoice"]!["lines"]![0]!["sendOutItemId"]));
        Assert.Contains(rec["unbilled"]!.AsArray(), u => S(u!["itemId"]) == unbilledItem.ItemId);
        var paid = await Json(await c.PostAsJsonAsync($"{Base}/performer-invoices/{S(inv["id"])}/pay", new { reference = "ПП-1021" }));
        Assert.Equal("PAID", S(paid["status"]));
        Assert.Equal(30m, D(paid["paidAmount"]));
        await Problem(await c.PostAsJsonAsync($"{Base}/performer-invoices/{S(inv["id"])}/pay", new { }), HttpStatusCode.Conflict);
        await Problem(await c.PostAsJsonAsync($"{Base}/performer-invoices/{S(inv["id"])}/cancel", new { reason = "x" }), HttpStatusCode.Conflict);

        var inv2 = await Json(await c.PostAsJsonAsync($"{Base}/performer-invoices", new
        {
            performerId = t.PerformerId, number = "INV-2", amount = 45 + 12 + 30,
            lines = new object[]
            {
                new { externalOrderNumber = diff.External, externalCode = "EXT-FR2", amount = 45 },
                new { externalOrderNumber = "NONE-" + Uniq(), amount = 12 },
                new { sendOutItemId = good.ItemId, amount = 30 }
            }
        }));
        var rec2 = await Json(await c.PostAsync($"{Base}/performer-invoices/{S(inv2["id"])}/reconcile", null));
        var lines = rec2["invoice"]!["lines"]!.AsArray();
        Assert.Equal("DISPUTED", S(rec2["invoice"]!["status"]));
        Assert.Equal("AMOUNT_DIFF", S(lines[0]!["matchStatus"]));
        Assert.Equal(30m, D(lines[0]!["expectedAmount"]));
        Assert.Equal("NOT_IN_REGISTRY", S(lines[1]!["matchStatus"]));
        Assert.Equal("DUPLICATE", S(lines[2]!["matchStatus"]));
        Assert.Equal(30m, D(rec2["invoice"]!["expectedAmount"]));
        Assert.Equal(57m, D(rec2["invoice"]!["difference"]));
        await Problem(await c.PostAsJsonAsync($"{Base}/performer-invoices/{S(inv2["id"])}/pay", new { reference = "ПП-1022" }), HttpStatusCode.Conflict, "NOT_RECONCILED");
        Assert.Equal("DISPUTED", S((await Json(await c.GetAsync($"{Base}/performer-invoices/{S(inv2["id"])}")))["status"]));
        await Problem(await c.PostAsJsonAsync($"{Base}/performer-invoices/{S(inv2["id"])}/resolve", new { }), HttpStatusCode.BadRequest);
        var resolved = await Json(await c.PostAsJsonAsync($"{Base}/performer-invoices/{S(inv2["id"])}/resolve", new { reason = "Акт розбіжностей №4" }));
        Assert.Equal("RECONCILED", S(resolved["status"]));
        Assert.Equal("Акт розбіжностей №4", S(resolved["resolveReason"]));
        Assert.Equal("PAID", S((await Json(await c.PostAsJsonAsync($"{Base}/performer-invoices/{S(inv2["id"])}/pay", new { reference = "ПП-1022" })))["status"]));

        var inv3 = await Json(await c.PostAsJsonAsync($"{Base}/performer-invoices", new { performerId = t.PerformerId, number = "INV-3", amount = 30, lines = new[] { new { sendOutItemId = unbilledItem.ItemId, amount = 30 } } }));
        await Problem(await c.PostAsJsonAsync($"{Base}/performer-invoices/{S(inv3["id"])}/cancel", new { }), HttpStatusCode.BadRequest);
        Assert.Equal("CANCELLED", S((await Json(await c.PostAsJsonAsync($"{Base}/performer-invoices/{S(inv3["id"])}/cancel", new { reason = "Помилковий рахунок" })))["status"]));
        await Problem(await c.PostAsync($"{Base}/performer-invoices/{S(inv3["id"])}/reconcile", null), HttpStatusCode.Conflict);

        var list = (await Json(await c.GetAsync($"{Base}/performer-invoices?performerId={t.PerformerId}&status=PAID"))).AsArray();
        Assert.Equal(new[] { "INV-1", "INV-2" }, list.Select(i => S(i!["number"])).OrderBy(x => x).ToArray());
        Assert.All(list, i => Assert.Null(i!["lines"]));
        var settle = await Json(await c.GetAsync($"{Base}/performer-settlements"));
        var row = Assert.Single(settle["rows"]!.AsArray())!;
        Assert.Equal(3, row["items"]!.GetValue<int>());
        Assert.Equal(90m, D(row["byRegistry"]));
        Assert.Equal(117m, D(row["billed"]));
        Assert.Equal(117m, D(row["paid"]));
        Assert.Equal(0m, D(row["outstanding"]));
        Assert.Equal(30m, D(row["notYetBilled"]));
        var q = (await Json(await c.GetAsync($"{Base}/performer-quality?performerId={t.PerformerId}"))).AsArray().Single()!;
        Assert.Equal(3, q["items"]!.GetValue<int>());
        Assert.Equal(1, q["resulted"]!.GetValue<int>());
        Assert.Equal(2, q["open"]!.GetValue<int>());
        Assert.Equal(2, q["invoices"]!.GetValue<int>());
        Assert.Equal(1, q["disputedInvoices"]!.GetValue<int>());
        Assert.Equal(3, q["discrepancyLines"]!.GetValue<int>());
        Assert.Equal(57m, D(q["discrepancyAmount"]));
        Assert.NotNull(q["tatAvgHours"]);
        Assert.Equal(0m, D(q["rejectRatePct"]));

        var other = await TenantAsync("O" + Uniq());
        var b = other.Admin;
        Assert.Empty((await Json(await b.GetAsync($"{Base}/performer-invoices"))).AsArray());
        Assert.Empty((await Json(await b.GetAsync($"{Base}/performer-settlements")))["rows"]!.AsArray());
        Assert.DoesNotContain((await Json(await b.GetAsync($"{Base}/performer-quality"))).AsArray(), x => S(x!["performerId"]) == t.PerformerId);
        await Problem(await b.GetAsync($"{Base}/performer-invoices/{S(inv["id"])}"), HttpStatusCode.NotFound);
        foreach (var action in new[] { "reconcile", "resolve", "pay", "cancel" })
            await Problem(await b.PostAsJsonAsync($"{Base}/performer-invoices/{S(inv2["id"])}/{action}", new { reason = "чужий" }), HttpStatusCode.NotFound);
        await Problem(await b.PostAsJsonAsync($"{Base}/performer-invoices", new { performerId = t.PerformerId, number = "X", amount = 0 }), HttpStatusCode.BadRequest);
        await Problem(await b.PostAsJsonAsync($"{Base}/performer-invoices", new { performerId = other.PerformerId, number = "X", amount = 30, lines = new[] { new { sendOutItemId = good.ItemId, amount = 30 } } }), HttpStatusCode.BadRequest);
        await Problem(await b.PostAsJsonAsync($"{Base}/performer-evaluations", new { performerId = t.PerformerId, year = DateTime.UtcNow.Year, tatScore = 4, qualityScore = 4, serviceScore = 4, priceScore = 4 }), HttpStatusCode.BadRequest);
        Assert.Equal(new[] { t.TenantId }, await _f.Db(db => db.PerformerInvoices.AsNoTracking().Where(i => i.Id == S(inv["id"])).Select(i => i.TenantId).ToListAsync(), t.TenantId));
        Assert.Empty(await _f.Db(db => db.PerformerInvoiceLines.AsNoTracking().Where(l => l.InvoiceId == S(inv2["id"])).ToListAsync(), other.TenantId));
    }

    [Fact]
    public async Task Evaluation_saved_holds_the_scores_decision_and_the_metrics_of_that_year()
    {
        var t = await TenantAsync("E" + Uniq());
        var c = t.Admin;
        await SentOutItemAsync(t, withResult: true);
        var year = DateTime.UtcNow.Year;
        await Problem(await c.PostAsJsonAsync($"{Base}/performer-evaluations", new { performerId = t.PerformerId, year, tatScore = 6, qualityScore = 4, serviceScore = 4, priceScore = 4 }), HttpStatusCode.BadRequest);
        await Problem(await c.PostAsJsonAsync($"{Base}/performer-evaluations", new { performerId = t.PerformerId, year = year + 1, tatScore = 4, qualityScore = 4, serviceScore = 4, priceScore = 4 }), HttpStatusCode.BadRequest);
        await Problem(await c.PostAsJsonAsync($"{Base}/performer-evaluations", new { performerId = t.PerformerId, year, tatScore = 2, qualityScore = 2, serviceScore = 3, priceScore = 3 }), HttpStatusCode.BadRequest);
        await Problem(await c.PostAsJsonAsync($"{Base}/performer-evaluations", new { performerId = t.PerformerId, year, tatScore = 4, qualityScore = 4, serviceScore = 4, priceScore = 4, decision = "MAYBE" }), HttpStatusCode.BadRequest);

        var ev = await Json(await c.PostAsJsonAsync($"{Base}/performer-evaluations", new { performerId = t.PerformerId, year, tatScore = 5, qualityScore = 4, serviceScore = 4, priceScore = 3 }));
        Assert.Equal(4m, D(ev["totalScore"]));
        Assert.Equal("APPROVED", S(ev["decision"]));
        Assert.Equal(5, ev["tatScore"]!.GetValue<int>());
        Assert.Equal(3, ev["priceScore"]!.GetValue<int>());
        Assert.Equal(1, ev["metrics"]!["items"]!.GetValue<int>());
        Assert.Equal(1, ev["metrics"]!["resulted"]!.GetValue<int>());
        Assert.Equal(new DateTime(year + 1, 12, 31, 0, 0, 0, DateTimeKind.Utc), ev["nextReviewAt"]!.GetValue<DateTime>().ToUniversalTime());

        await SentOutItemAsync(t, withResult: false);
        var ev2 = await Json(await c.PostAsJsonAsync($"{Base}/performer-evaluations", new { performerId = t.PerformerId, year, tatScore = 3, qualityScore = 3, serviceScore = 3, priceScore = 3, note = "Затримки результатів у II кварталі" }));
        Assert.Equal("CONDITIONAL", S(ev2["decision"]));
        Assert.Equal(S(ev["id"]), S(ev2["id"]));
        Assert.Equal(2, ev2["metrics"]!["items"]!.GetValue<int>());
        var saved = Assert.Single((await Json(await c.GetAsync($"{Base}/performer-evaluations?performerId={t.PerformerId}&year={year}"))).AsArray())!;
        Assert.Equal("CONDITIONAL", S(saved["decision"]));
        Assert.Equal(3m, D(saved["totalScore"]));
        Assert.Equal("Затримки результатів у II кварталі", S(saved["note"]));
        Assert.Equal(2, saved["metrics"]!["items"]!.GetValue<int>());
        Assert.Equal(1, await _f.Db(db => db.PerformerEvaluations.AsNoTracking().CountAsync(e => e.PerformerId == t.PerformerId), t.TenantId));
        Assert.Empty((await Json(await c.GetAsync($"{Base}/performer-evaluations?year={year - 1}"))).AsArray());
    }

    [Fact]
    public async Task Reports_and_settlements_rights_follow_the_roles()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var before = (await Json(await admin.GetAsync($"{Base}/settings/lab")))["moduleFinance"]!.GetValue<bool>();
        await Json(await admin.PutAsJsonAsync($"{Base}/settings/lab", new { modules = new Dictionary<string, bool> { ["finance"] = true } }));
        try
        {
            var reads = new[] { "finance/reports/revenue", "finance/reports/receivables", "finance/reports/margin", "performer-invoices", "performer-settlements", "performer-quality", "performer-evaluations" };
            foreach (var reader in new[] { DemoDataSeeder.Admin, DemoDataSeeder.Doctor })
                foreach (var path in reads)
                    await Json(await _f.As(reader).GetAsync($"{Base}/{path}"));
            foreach (var denied in new[] { DemoDataSeeder.Technician, DemoDataSeeder.Nurse, DemoDataSeeder.Registrar, DemoDataSeeder.Courier })
            {
                var client = _f.As(denied);
                foreach (var path in reads)
                    await Problem(await client.GetAsync($"{Base}/{path}"), HttpStatusCode.Forbidden);
                await Problem(await client.PostAsJsonAsync($"{Base}/performer-invoices", new { performerId = "x", number = "X", amount = 1 }), HttpStatusCode.Forbidden);
                foreach (var action in new[] { "reconcile", "resolve", "pay", "cancel" })
                    await Problem(await client.PostAsJsonAsync($"{Base}/performer-invoices/x/{action}", new { reason = "x" }), HttpStatusCode.Forbidden);
                await Problem(await client.PostAsJsonAsync($"{Base}/performer-evaluations", new { performerId = "x", year = 2025, tatScore = 4, qualityScore = 4, serviceScore = 4, priceScore = 4 }), HttpStatusCode.Forbidden);
            }
            var doctor = _f.As(DemoDataSeeder.Doctor);
            var fin = await _f.AsNewEmployeeAsync(LabRoles.Financier);
            await Problem(await doctor.PostAsJsonAsync($"{Base}/performer-invoices", new { performerId = "no-such", number = "X", amount = 1 }), HttpStatusCode.Forbidden);
            await Problem(await fin.PostAsJsonAsync($"{Base}/performer-invoices", new { performerId = "no-such", number = "X", amount = 1 }), HttpStatusCode.BadRequest);
            await Problem(await fin.PostAsync($"{Base}/performer-invoices/no-such/reconcile", null), HttpStatusCode.NotFound);
            await Problem(await doctor.PostAsJsonAsync($"{Base}/performer-evaluations", new { performerId = "no-such", year = 2025, tatScore = 4, qualityScore = 4, serviceScore = 4, priceScore = 4 }), HttpStatusCode.BadRequest);
        }
        finally
        {
            await Json(await admin.PutAsJsonAsync($"{Base}/settings/lab", new { modules = new Dictionary<string, bool> { ["finance"] = before } }));
        }
        await Problem(await _f.As(DemoDataSeeder.Doctor).GetAsync($"{Base}/performer-invoices"), before ? HttpStatusCode.OK : HttpStatusCode.NotFound, before ? null : "MODULE_DISABLED");
    }
}
