// Правило B1 «людські назви замість службових кодів» і мікробіологія (дефекти П1/П11 сухого прогону 2026-12-02):
// пошук посівів на сервері, номер замовлення/штрихкод у картці замість службового id, антибіотикограма в полі susceptibilities,
// назви методик у робочому списку (HEX_IFCC → назва), назви складу профілів у матриці, назви в журналах реєстрації.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class HumanNamesApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public HumanNamesApiTests(LisApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private static string? S(JsonNode? n) => n?.GetValue<string>();

    private async Task<List<string>> CultureIds(string query)
    {
        var list = await Json(await Tech.GetAsync($"{Base}/microbiology/cultures?{query}"));
        return list.AsArray().Select(x => S(x!["id"])!).ToList();
    }

    private async Task Transition(string cultureId, string action)
    {
        var r = await Tech.PostAsJsonAsync($"{Base}/microbiology/cultures/{cultureId}/transition", new { status = action });
        if (r.StatusCode == HttpStatusCode.Forbidden) r = await Doctor.PostAsJsonAsync($"{Base}/microbiology/cultures/{cultureId}/transition", new { status = action });
        await Json(r);
    }

    [Fact]
    public async Task Cultures_are_searched_on_server_and_completed_card_shows_order_number_names_and_antibiogram()
    {
        var o = await ReceivedOrder(_f, new[] { "URINE_CULTURE" });
        var order = await Json(await Admin.GetAsync($"{Base}/orders/{o.OrderId}"));
        var orderNumber = S(order["orderNumber"])!;
        var c = await Json(await Tech.PostAsJsonAsync($"{Base}/microbiology/cultures", new { orderTestId = o.Test("URINE_CULTURE"), specimenLocus = "Сеча середня порція", cultureMedium = "CLED" }));
        var id = S(c["id"])!;
        await Json(await Tech.PutAsJsonAsync($"{Base}/microbiology/cultures/{id}", new { growthDetected = true, growthIntensity = "HEAVY_3+" }));
        var orgs = await Json(await Admin.GetAsync($"{Base}/dictionaries/organisms?pageSize=500"));
        var orgId = orgs["items"]!.AsArray().First(x => S(x!["code"]) == "ECOL")!["id"]!.GetValue<int>();
        var withIso = await Json(await Tech.PostAsJsonAsync($"{Base}/microbiology/cultures/{id}/isolates", new { organismId = orgId, quantitativeCount = "10^5 КУО/мл" }));
        var isolateId = S(withIso["isolates"]![0]!["id"])!;
        var abs = await Json(await Admin.GetAsync($"{Base}/dictionaries/antibiotics?pageSize=500"));
        var abId = abs["items"]!.AsArray().First(a => S(a!["code"]) == "CTX")!["id"]!.GetValue<int>();
        await Json(await Tech.PostAsJsonAsync($"{Base}/microbiology/isolates/{isolateId}/susceptibility", new { antibioticId = abId, zoneMm = 25 }));
        // переходи — від поточного статусу (додавання ізоляту вже може зрушити посів з інкубації)
        var next = new Dictionary<string, string> { ["INCUBATING"] = "PRELIMINARY", ["PRELIMINARY"] = "ISOLATE", ["ISOLATED"] = "COMPLETE" };
        for (var step = 0; step < 3; step++)
        {
            var status = S((await Json(await Tech.GetAsync($"{Base}/microbiology/cultures/{id}")))["status"])!;
            if (status == "COMPLETED") break;
            await Transition(id, next[status]);
        }

        // картка завершеного посіву: номер замовлення і штрихкод (заголовок без службового id), назви, антибіотикограма
        var card = await Json(await Tech.GetAsync($"{Base}/microbiology/cultures/{id}"));
        Assert.Equal("COMPLETED", S(card["status"]));
        Assert.Equal(orderNumber, S(card["orderNumber"]));
        Assert.Equal(o.Barcode, S(card["barcode"]));
        var testName = S(card["testName"]);
        Assert.False(string.IsNullOrWhiteSpace(testName));
        Assert.False(DisplayNames.IsInternalCode(testName), testName);
        Assert.Equal("Рясний ріст (3+)", S(card["growthIntensityLabel"]));
        var susc = card["isolates"]![0]!["susceptibilities"]!.AsArray();
        var ctx = susc.First(s => S(s!["antibioticCode"]) == "CTX")!;
        Assert.False(string.IsNullOrWhiteSpace(S(ctx["antibioticName"])));
        Assert.Equal(25, ctx["zoneDiameterMm"]!.GetValue<decimal>());
        Assert.False(string.IsNullOrWhiteSpace(S(ctx["interpretationLabel"])));

        // пошук на сервері: номер замовлення, штрихкод, мікроорганізм (інший регістр), локус (кирилиця, інший регістр)
        foreach (var q in new[] { orderNumber, o.Barcode, "escherichia", "СЕЧА СЕРЕДНЯ", "ecol" })
            Assert.Contains(id, await CultureIds("search=" + Uri.EscapeDataString(q)));
        Assert.DoesNotContain(id, await CultureIds("search=" + Uri.EscapeDataString("немає-такого-посіву-zz")));
        Assert.Contains(id, await CultureIds("status=COMPLETED&search=" + Uri.EscapeDataString(o.Barcode)));
        Assert.DoesNotContain(id, await CultureIds("status=INCUBATING&search=" + Uri.EscapeDataString(o.Barcode)));
        Assert.Contains(id, await CultureIds("status=completed"));
    }

    [Fact]
    public async Task Worklist_rows_get_method_and_group_names_instead_of_codes()
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        using var tenant = TestTenantScope.Enter(db, _f.TenantId);
        var names = await DisplayNames.MethodNamesAsync(db, new[] { "HEX_IFCC", "NO_SUCH_METHOD", null, "" });
        Assert.False(string.IsNullOrWhiteSpace(names["HEX_IFCC"]));
        Assert.False(DisplayNames.IsInternalCode(names["HEX_IFCC"]), names["HEX_IFCC"]);
        Assert.Null(names["NO_SUCH_METHOD"]); // невідомий службовий код не показується як «назва»

        var rows = new List<WorklistRowDto>
        {
            new() { TestCode = "GLU", TestName = "Глюкоза", MethodCode = "HEX_IFCC" },
            new() { TestCode = "NEUT_PCT", TestName = "Нейтрофіли", MethodCode = "NO_SUCH_METHOD", GroupCode = "CBC" }
        };
        await DisplayNames.FillWorklistAsync(db, rows);
        Assert.Equal(names["HEX_IFCC"], rows[0].MethodName);
        Assert.Null(rows[1].MethodName);
        Assert.True(rows[1].GroupName is null || !DisplayNames.IsInternalCode(rows[1].GroupName), rows[1].GroupName);
    }

    [Fact]
    public async Task Order_matrix_profiles_carry_member_test_names()
    {
        var matrix = await Json(await Admin.GetAsync($"{Base}/dictionaries/order-matrix"));
        var profiles = matrix["allProfiles"]!.AsArray().Where(p => p!["isProfile"]?.GetValue<bool>() == true && p["memberTestCodes"]!.AsArray().Count > 0).ToList();
        Assert.NotEmpty(profiles);
        foreach (var p in profiles)
        {
            var codes = p!["memberTestCodes"]!.AsArray();
            var names = p["memberTestNames"]!.AsArray().Select(n => S(n)!).ToList();
            Assert.Equal(codes.Count, names.Count);
            Assert.All(names, n => Assert.False(DisplayNames.IsInternalCode(n), $"{S(p["code"])}: {n}"));
        }
    }

    [Fact]
    public void Display_texts_use_names_and_words_not_codes()
    {
        Assert.Equal("Глюкоза", RegistrationJournalEngine.TestTitle(" Глюкоза ", "GLU"));
        Assert.Equal("GLU", RegistrationJournalEngine.TestTitle(null, "GLU"));
        Assert.Equal("критично високо", WorklistDisplay.FlagText("CRIT_HIGH"));
        Assert.Equal("критично низько", WorklistDisplay.FlagText("CRIT_LOW"));
        Assert.Equal("Росту немає", MicrobiologyService.GrowthIntensityLabel("NO_GROWTH"));
        Assert.Null(MicrobiologyService.GrowthIntensityLabel(null));
        Assert.True(DisplayNames.IsInternalCode("PROF_CBC"));
        Assert.False(DisplayNames.IsInternalCode("GLU"));
        Assert.All(DisplayNames.MethodCatalog.Values, v => Assert.False(DisplayNames.IsInternalCode(v), v));
    }
}
