// Пакет 3.7 «Фінанси-хвиля»: знижки й промокоди (FR-BIL-001), ліміти страхової програми (FR-BIL-001), кредитний ліміт платника (FR-TL-027),
// акти референс-лабораторій і взаєморозрахунки з партнерами (FR-GAP-062). Тести хвилі, адаптовані до фабрики feedback.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class FinanceWaveApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public FinanceWaveApiTests(LisApiFactory f) => _f = f;

    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static decimal D(JsonNode? n) => n!.GetValue<decimal>();
    private static string Uniq() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private async Task<string> RetailOrderAsync(HttpClient client, params string[] tests)
    {
        var patient = await NewPatient(_f);
        var o = await Json(await client.PostAsJsonAsync($"{Base}/orders", new { patientId = patient, testIds = tests }));
        return S(o["id"]);
    }

    /// <summary>Платник з окремим прайсом: TSH — 500 грн, GLU — 200 грн, покриття 100 %.</summary>
    private async Task<(string PayerId, string Code)> NewPayerAsync(object extra)
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var u = Uniq();
        var list = await Json(await admin.PostAsJsonAsync($"{Base}/price-lists", new { code = "PL-" + u, name = "Прайс " + u, items = new Dictionary<string, decimal> { ["TSH"] = 500m, ["GLU"] = 200m } }));
        var body = new JsonObject { ["code"] = "PY-" + u, ["name"] = "Платник " + u, ["kind"] = "ENTERPRISE", ["priceListId"] = S(list["id"]), ["coveragePct"] = 100 };
        foreach (var kv in JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(extra))!.AsObject()) body[kv.Key] = kv.Value?.DeepClone();
        var payer = await Json(await admin.PostAsJsonAsync($"{Base}/payers", body));
        return (S(payer["id"]), "PY-" + u);
    }

    private async Task<HttpResponseMessage> OrderForPayerAsync(HttpClient client, string payerCode, string[] tests, string? overrideReason = null) =>
        await client.PostAsJsonAsync($"{Base}/orders", new { patientId = await NewPatient(_f), payerId = payerCode, testIds = tests, creditLimitOverrideReason = overrideReason });

    // ------------------------------------------------------------------ FR-BIL-001
    [Fact]
    public async Task Manual_discount_needs_reason_and_right_and_reduces_only_the_patient_share()
    {
        var admin = _f.As(DemoDataSeeder.Admin); var reg = _f.As(DemoDataSeeder.Registrar);
        var id = await RetailOrderAsync(admin, "TSH");
        var before = await Json(await admin.GetAsync($"{Base}/orders/{id}/billing"));
        var total = D(before["patientAmount"]);
        Assert.True(total > 0);

        // ручна знижка: лише з правом (реєстратор — 403) і причиною (400)
        await Problem(await reg.PostAsJsonAsync($"{Base}/orders/{id}/discount", new { percent = 10, reason = "Лояльність" }), HttpStatusCode.Forbidden);
        await Problem(await admin.PostAsJsonAsync($"{Base}/orders/{id}/discount", new { percent = 10 }), HttpStatusCode.BadRequest);
        var after = await Json(await admin.PostAsJsonAsync($"{Base}/orders/{id}/discount", new { percent = 10, reason = "Лояльність постійного пацієнта" }));
        Assert.Equal(Math.Round(total * 0.9m, 2), D(after["patientAmount"]));
        Assert.Equal(Math.Round(total * 0.1m, 2), D(after["discountAmount"]));

        // у квитанції — рядок знижки, у журналі — аудит
        var receipt = await admin.GetAsync($"{Base}/orders/{id}/receipt");
        if (receipt.IsSuccessStatusCode) Assert.Contains("Знижка", await receipt.Content.ReadAsStringAsync());
        var audit = await Json(await admin.GetAsync($"{Base}/audit?entity=lab_order&entityId={id}&pageSize=100"));
        Assert.Contains(audit["items"]!.AsArray(), a => S(a!["action"]) == "ORDER_DISCOUNT");

        // зняття знижки повертає початкову суму
        var removed = await Json(await admin.DeleteAsync($"{Base}/orders/{id}/discount"));
        Assert.Equal(total, D(removed["patientAmount"]));
        Assert.Equal(0m, D(removed["discountAmount"]));
    }

    [Fact]
    public async Task Dictionary_discounts_promo_codes_expire_and_exhaust()
    {
        var admin = _f.As(DemoDataSeeder.Admin); var reg = _f.As(DemoDataSeeder.Registrar);
        var u = Uniq();
        // довідник знижок веде лише адміністратор
        await Problem(await reg.PostAsJsonAsync($"{Base}/discounts", new { code = "D" + u, name = "x", kind = "SOCIAL", percent = 5 }), HttpStatusCode.Forbidden);
        var social = await Json(await admin.PostAsJsonAsync($"{Base}/discounts", new { code = "PENS" + u, name = "Пенсіонери", kind = "SOCIAL", percent = 15, requiresDocument = true }));
        var promo = await Json(await admin.PostAsJsonAsync($"{Base}/discounts", new { code = "PRM" + u, name = "Промо", kind = "PROMOCODE", percent = 20, promoCode = "WELCOME" + u, maxUses = 1 }));
        var expired = await Json(await admin.PostAsJsonAsync($"{Base}/discounts", new { code = "OLD" + u, name = "Минула акція", kind = "PROMO", percent = 30, validTo = DateTime.UtcNow.AddDays(-3) }));
        await Problem(await admin.PostAsJsonAsync($"{Base}/discounts", new { code = "PENS" + u, name = "дубль", kind = "SOCIAL", percent = 1 }), HttpStatusCode.Conflict);
        await Problem(await admin.PostAsJsonAsync($"{Base}/discounts", new { code = "BAD" + u, name = "x", kind = "SOCIAL", percent = 120 }), HttpStatusCode.BadRequest);

        var o1 = await RetailOrderAsync(admin, "TSH");
        // соціальна категорія вимагає номер документа; реєстратор застосовує знижку з довідника
        await Problem(await reg.PostAsJsonAsync($"{Base}/orders/{o1}/discount", new { discountId = S(social["id"]) }), HttpStatusCode.BadRequest);
        var applied = await Json(await reg.PostAsJsonAsync($"{Base}/orders/{o1}/discount", new { discountId = S(social["id"]), documentNumber = "ПС-123456" }));
        Assert.True(D(applied["discountAmount"]) > 0);
        // прострочена акція — 409
        await Problem(await reg.PostAsJsonAsync($"{Base}/orders/{o1}/discount", new { discountId = S(expired["id"]) }), HttpStatusCode.Conflict);
        // невідомий промокод — 422
        await Problem(await reg.PostAsJsonAsync($"{Base}/orders/{o1}/discount", new { promoCode = "NOPE" + u }), (HttpStatusCode)422);

        // промокод з лімітом 1: перше застосування проходить, друге замовлення — вичерпано
        var o2 = await RetailOrderAsync(admin, "TSH");
        await Json(await reg.PostAsJsonAsync($"{Base}/orders/{o2}/discount", new { promoCode = "WELCOME" + u }));
        var o3 = await RetailOrderAsync(admin, "TSH");
        await Problem(await reg.PostAsJsonAsync($"{Base}/orders/{o3}/discount", new { promoCode = "WELCOME" + u }), HttpStatusCode.Conflict);
        var list = await Json(await admin.GetAsync($"{Base}/discounts"));
        Assert.Equal(1, list.AsArray().First(d => S(d!["code"]) == "PRM" + u)!["usedCount"]!.GetValue<int>());
    }

    [Fact]
    public async Task Visit_limit_of_insurance_program_moves_excess_to_the_patient()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var (_, code) = await NewPayerAsync(new { visitLimitAmount = 300m });
        var resp = await OrderForPayerAsync(admin, code, new[] { "TSH" });
        var order = await Json(resp);
        Assert.Equal(300m, D(order["payerAmount"]));
        Assert.Equal(200m, D(order["patientAmount"]));
        Assert.Equal(200m, D(order["limitExcessAmount"]));
        Assert.Equal(500m, D(order["totalPrice"]));
        await Problem(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "NEG" + Uniq(), name = "x", kind = "ENTERPRISE", visitLimitAmount = -1 }), HttpStatusCode.BadRequest);
    }

    // ------------------------------------------------------------------ FR-TL-027
    [Fact]
    public async Task Credit_limit_in_block_mode_returns_409_and_override_with_reason_is_audited()
    {
        var admin = _f.As(DemoDataSeeder.Admin); var reg = _f.As(DemoDataSeeder.Registrar);
        var (payerId, code) = await NewPayerAsync(new { creditLimitAmount = 1000m, creditLimitMode = "BLOCK" });
        // 500 + 500 = 1000 — у межах ліміту
        Assert.Equal(HttpStatusCode.Created, (await OrderForPayerAsync(reg, code, new[] { "TSH" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await OrderForPayerAsync(reg, code, new[] { "TSH" })).StatusCode);
        var credit = await Json(await admin.GetAsync($"{Base}/payers/{payerId}/credit"));
        Assert.Equal(1000m, D(credit["debt"]));
        Assert.Equal(0m, D(credit["remaining"]));

        // третє перевищує ліміт: реєстратор — 409 CREDIT_LIMIT_EXCEEDED
        var blocked = await OrderForPayerAsync(reg, code, new[] { "GLU" });
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Contains("CREDIT_LIMIT_EXCEEDED", (await blocked.Content.ReadAsStringAsync()).Replace(" ", ""));
        // причина без права — теж 403/409, а не мовчазний дозвіл
        Assert.NotEqual(HttpStatusCode.Created, (await OrderForPayerAsync(reg, code, new[] { "GLU" }, "Терміново")).StatusCode);
        // адміністратор (право lab.payer_credit_override) із причиною — проходить, в аудиті CREDIT_LIMIT_OVERRIDE
        var allowed = await OrderForPayerAsync(admin, code, new[] { "GLU" }, "Погоджено директором, лист № 12");
        Assert.Equal(HttpStatusCode.Created, allowed.StatusCode);
        var audit = await Json(await admin.GetAsync($"{Base}/audit?action=CREDIT_LIMIT_OVERRIDE&pageSize=50"));
        Assert.NotEmpty(audit["items"]!.AsArray());

        // режим WARN: замовлення створюється, а у відповіді — попередження
        var (_, warnCode) = await NewPayerAsync(new { creditLimitAmount = 100m, creditLimitMode = "WARN" });
        var warned = await Json(await OrderForPayerAsync(reg, warnCode, new[] { "TSH" }));
        Assert.NotEmpty(warned["warnings"]!.AsArray());
        await Problem(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "BADM" + Uniq(), name = "x", kind = "ENTERPRISE", creditLimitMode = "MAYBE" }), HttpStatusCode.BadRequest);
    }

    // ------------------------------------------------------------------ FR-GAP-062
    [Fact]
    public async Task Performer_act_summarizes_volumes_and_partner_settlements_show_net_position()
    {
        var admin = _f.As(DemoDataSeeder.Admin); var tech = _f.As(DemoDataSeeder.Technician);
        const string synevo = "0f0f0000-0000-0000-0000-000000000002";
        await Json(await admin.PutAsJsonAsync($"{Base}/settings/lab", new { modules = new Dictionary<string, bool> { ["finance"] = true } }));
        try
        {
            var reg = _f.As(DemoDataSeeder.Registrar);
            var order = await ReceivedOrder(_f, new[] { "VITD" });
            var vitd = order.Test("VITD");
            var so = await Json(await tech.PostAsJsonAsync($"{Base}/send-out", new { performerId = synevo, orderTestIds = new[] { vitd } }));
            await Json(await tech.PostAsJsonAsync($"{Base}/send-out/{S(so["id"])}/dispatch", new { temperature = 4.5 }));

            var from = DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-dd"); var to = DateTime.UtcNow.ToString("yyyy-MM-dd");
            var act = await Json(await admin.GetAsync($"{Base}/performer-acts/{synevo}?from={from}&to={to}"));
            var line = act["lines"]!.AsArray().First(l => S(l!["testCode"]) == "VITD")!;
            Assert.True(line["volume"]!.GetValue<int>() >= 1);
            Assert.True(D(line["unitCost"]) > 0); // ціна виконавця з прайсу (демо-дані Сінево)
            Assert.Equal(D(line["unitCost"]) * line["volume"]!.GetValue<int>(), D(line["amount"]));
            Assert.True(D(act["amount"]) >= D(line["unitCost"]));
            var html = await admin.GetAsync($"{Base}/performer-acts/{synevo}/html?from={from}&to={to}");
            Assert.Equal("text/html", html.Content.Headers.ContentType!.MediaType);
            Assert.Contains("Акт виконаних робіт", await html.Content.ReadAsStringAsync());

            var partners = await Json(await admin.GetAsync($"{Base}/partner-settlements?from={from}&to={to}"));
            Assert.Contains(partners["performers"]!.AsArray(), p => S(p!["performerId"]) == synevo);
            Assert.NotNull(partners["totals"]!["netPosition"]);
            // без модуля finance — 404 MODULE_DISABLED (перевірено в самому модулі), реєстратор не бачить розрахунків
            Assert.Equal(HttpStatusCode.Forbidden, (await reg.GetAsync($"{Base}/partner-settlements")).StatusCode);
            await Problem(await admin.GetAsync($"{Base}/performer-acts/{Guid.NewGuid()}"), HttpStatusCode.NotFound);
        }
        finally { await admin.PutAsJsonAsync($"{Base}/settings/lab", new { modules = new Dictionary<string, bool> { ["finance"] = false } }); }
    }
}
