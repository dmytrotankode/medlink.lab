using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;
using static MedLink.LIS.Tests.Api.LabFlow;

// Запит MedOne/PIS (рішення власника продукту 28.11.2026): у кабінеті пацієнта передаються й показуються норми та критичні межі.
// Адитивні nullable-поля refLow/refHigh/criticalLow/criticalHigh у tests[]/pendingTests[] замовлення порталу та в точках тренда.
// Межі паніки — не значення: віддаються і до read-back, значення критичного результату при цьому прихованим лишається.

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class PortalBoundsApiTests
{
    private const string Lab = "/api/v1/lab";
    private const string Section = "05ec0000-0000-0000-0000-000000000001";
    private readonly LisApiFactory _f;
    public PortalBoundsApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static decimal? D(JsonNode? n) => n == null ? null : n.GetValue<decimal>();

    /// <summary>Числовий показник: норма 10–90, критичні межі 5 і 95.</summary>
    private async Task<string> NumericTest()
    {
        var code = "PB" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        await Json(await Admin.PostAsJsonAsync($"{Lab}/dictionaries/tests", new { labSectionId = Section, code, name = "Показник " + code, unit = "ммоль/л", biomaterialTypeId = 4, category = "BIOCHEM", decimalPlaces = 1 }));
        await Json(await Admin.PostAsJsonAsync($"{Lab}/norms/combinations", new { testCode = code, layerType = "BASELINE", normName = "Тестова норма", normLow = 10.0, normHigh = 90.0, critLow = 5.0, critHigh = 95.0 }));
        return code;
    }

    private async Task<string> TextTest()
    {
        var code = "PT" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        await Json(await Admin.PostAsJsonAsync($"{Lab}/dictionaries/tests", new { labSectionId = Section, code, name = "Якісний " + code, unit = "", biomaterialTypeId = 4, category = "BIOCHEM", resultType = "TEXT" }));
        return code;
    }

    private async Task Verify(FlowOrder o, string code, string? comment = null)
        => await Json(await Doctor.PostAsJsonAsync($"{Lab}/results/{o.Test(code)}/verify", new { comment = comment ?? "Перевірено" }));

    private async Task<JsonNode> Portal(FlowOrder o) => await Json(await Admin.GetAsync($"{Lab}/portal/{o.PatientId}/orders/{o.OrderId}"));

    private static JsonNode? FindTest(JsonNode portal, string code, string array = "tests") => portal[array]!.AsArray().SingleOrDefault(t => S(t!["testCode"]) == code);

    [Fact]
    public async Task Order_test_and_trend_points_carry_ref_and_critical_bounds_computed_for_the_patient()
    {
        var code = await NumericTest();
        var o = await ReceivedOrder(_f, new[] { code });
        var row = await Enter(_f, DemoDataSeeder.Technician, o, code, 50);
        if (row["releasedAt"] == null) await Verify(o, code);

        var test = FindTest(await Portal(o), code)!;
        Assert.Equal(10m, D(test["refLow"]));
        Assert.Equal(90m, D(test["refHigh"]));
        Assert.Equal(5m, D(test["criticalLow"]));
        Assert.Equal(95m, D(test["criticalHigh"]));
        Assert.Equal("ммоль/л", S(test["unit"]));
        Assert.False(string.IsNullOrEmpty(S(test["referenceDisplay"])));   // існуюче поле не змінене

        var trend = (await Json(await Admin.GetAsync($"{Lab}/portal/{o.PatientId}/trend/{code}"))).AsArray();
        var p = Assert.Single(trend)!;
        Assert.Equal((10m, 90m, 5m, 95m), (D(p["refLow"])!.Value, D(p["refHigh"])!.Value, D(p["criticalLow"])!.Value, D(p["criticalHigh"])!.Value));
        Assert.Equal(D(p["normLow"]), D(p["refLow"]));   // normLow/normHigh лишились і збігаються з refLow/refHigh
        Assert.Equal(D(p["normHigh"]), D(p["refHigh"]));
        Assert.Equal("ммоль/л", S(p["unit"]));

        var view = await Json(await Admin.GetAsync($"{Lab}/portal/{o.PatientId}/trend/{code}/view"));
        var vp = view["points"]!.AsArray().Single()!;
        Assert.Equal(5m, D(vp["criticalLow"]));
        Assert.Equal(95m, D(vp["criticalHigh"]));
        Assert.Equal(10m, D(vp["refLow"]));
    }

    [Fact]
    public async Task Critical_bounds_are_given_before_readback_while_the_value_stays_hidden()
    {
        var code = await NumericTest();
        var o = await ReceivedOrder(_f, new[] { code });
        var row = await Enter(_f, DemoDataSeeder.Technician, o, code, 98.7);   // > critHigh 95 → CRIT_HIGH
        Assert.Equal("CRIT_HIGH", S(row["flag"]));

        // до дзвінка з read-back: показника немає в tests[] (значення й прапорець приховано), а межі — у pendingTests[]
        var before = await Portal(o);
        Assert.Null(FindTest(before, code));
        var pending = FindTest(before, code, "pendingTests")!;
        Assert.Equal(10m, D(pending["refLow"]));
        Assert.Equal(90m, D(pending["refHigh"]));
        Assert.Equal(5m, D(pending["criticalLow"]));
        Assert.Equal(95m, D(pending["criticalHigh"]));
        Assert.DoesNotContain("98.7", before.ToJsonString());
        Assert.DoesNotContain("CRIT_HIGH", before.ToJsonString());
        Assert.Empty((await Json(await Admin.GetAsync($"{Lab}/portal/{o.PatientId}/trend/{code}"))).AsArray());   // тренд — лише видані

        // після дзвінка з read-back і верифікації показник відкривається разом із межами
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/panic-calls", new { resultId = S(row["resultId"]), doctorName = "Іванчук М.П.", phone = "+380501234567", readbackConfirmed = true }));
        await Verify(o, code, "Гіперпоказник, лікаря повідомлено");
        var after = await Portal(o);
        var test = FindTest(after, code)!;
        Assert.Equal("CRIT_HIGH", S(test["flag"]));
        Assert.Equal(95m, D(test["criticalHigh"]));
        Assert.Equal(5m, D(test["criticalLow"]));
        Assert.Null(FindTest(after, code, "pendingTests"));
    }

    [Fact]
    public async Task Qualitative_test_has_no_numbers_and_confidential_test_has_no_bounds()
    {
        var text = await TextTest();
        var secret = await NumericTest();
        var plain = await NumericTest();
        var o = await ReceivedOrder(_f, new[] { text, secret, plain });
        await Json(await _f.As(DemoDataSeeder.Technician).PutAsJsonAsync($"{Lab}/results/{o.Test(text)}", new { stringValue = "виявлено" }));
        await Enter(_f, DemoDataSeeder.Technician, o, secret, 55);
        await Enter(_f, DemoDataSeeder.Technician, o, plain, 56);
        foreach (var c in new[] { text, secret, plain })
            if ((await Json(await Admin.GetAsync($"{Lab}/orders/{o.OrderId}")))["tests"]!.AsArray().Single(t => S(t!["testCode"]) == c)!["releasedAt"] == null) await Verify(o, c);
        await _f.InTenantAsync(async db => { (await db.Tests.FirstAsync(t => t.Code == secret)).IsConfidential = true; await db.SaveChangesAsync(); return 0; });

        var portal = await Portal(o);
        var q = FindTest(portal, text)!.AsObject();
        foreach (var k in new[] { "refLow", "refHigh", "criticalLow", "criticalHigh" }) { Assert.True(q.ContainsKey(k)); Assert.Null(q[k]); }
        var c1 = FindTest(portal, secret)!.AsObject();
        Assert.True(c1["isConfidential"]!.GetValue<bool>());
        foreach (var k in new[] { "refLow", "refHigh", "criticalLow", "criticalHigh" }) Assert.Null(c1[k]);
        Assert.DoesNotContain("55", S(c1["value"]));   // значення не розкрито: замість нього службове повідомлення
        Assert.Null(c1["flag"]);

        // неконфіденційний числовий у тому ж замовленні — межі є; конфіденційний у тренд не потрапляє
        Assert.Equal(95m, D(FindTest(portal, plain)!["criticalHigh"]));
        Assert.Empty((await Json(await Admin.GetAsync($"{Lab}/portal/{o.PatientId}/trend/{secret}"))).AsArray());
        var tq = (await Json(await Admin.GetAsync($"{Lab}/portal/{o.PatientId}/trend/{text}"))).AsArray().Single()!.AsObject();
        foreach (var k in new[] { "refLow", "refHigh", "criticalLow", "criticalHigh" }) Assert.Null(tq[k]);
    }

    [Fact]
    public async Task Reopened_at_is_the_last_reopen_time_from_audit_null_without_reopen_and_the_same_in_list_and_detail()
    {
        var code = await NumericTest();
        var o = await ReceivedOrder(_f, new[] { code });
        var row = await Enter(_f, DemoDataSeeder.Technician, o, code, 50);
        if (row["releasedAt"] == null) await Verify(o, code);
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/release", new { }));
        var other = await ReceivedOrder(_f, new[] { code });   // інше замовлення без reopen

        var clean = await Portal(o);
        Assert.True(clean.AsObject().ContainsKey("reopenedAt"));
        Assert.Null(clean["reopenedAt"]);
        Assert.Equal("READY", S(clean["stage"]));

        var before = DateTime.UtcNow.AddSeconds(-5);
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/reopen", new { reason = "Виправлення результату" }));

        var detail = await Portal(o);
        Assert.NotNull(detail["reopenedAt"]);
        Assert.True(detail["reopenedAt"]!.GetValue<DateTime>().ToUniversalTime() >= before);
        Assert.NotEqual("READY", S(detail["stage"]));

        var list = (await Json(await Admin.GetAsync($"{Lab}/portal/{o.PatientId}/orders"))).AsArray();
        var item = list.Single(x => S(x!["id"]) == o.OrderId)!;
        Assert.Equal(detail["reopenedAt"]!.GetValue<DateTime>(), item["reopenedAt"]!.GetValue<DateTime>());
        Assert.Null((await Portal(other))["reopenedAt"]);
    }
}
