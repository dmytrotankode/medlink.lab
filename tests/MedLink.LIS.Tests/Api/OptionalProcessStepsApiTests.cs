using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class OptionalProcessStepsApiTests
{
    private const string SettingsUrl = "/api/v1/lab/settings/lab";
    private readonly LisApiFactory _f;
    public OptionalProcessStepsApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static async Task<string> TenantTestAsync(HttpClient admin, string code, string label)
    {
        await Json(await admin.PostAsJsonAsync("/api/v1/lab/payers", new { code = "PATIENT", name = "Пацієнт, " + label, kind = "PATIENT", isActive = true }));
        var biomaterial = (await Json(await admin.GetAsync("/api/v1/lab/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync("/api/v1/lab/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        await Json(await admin.PostAsJsonAsync("/api/v1/lab/dictionaries/tests", new { code, name = "Крок процесу " + label, unit = "ммоль/л", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM", price = 100.0 }));
        return code;
    }

    private static async Task<JsonNode> OrderAsync(HttpClient admin, string testCode, string lastName)
    {
        var patient = await Json(await admin.PostAsJsonAsync("/api/v1/lab/patients", new { lastName, firstName = "Процес", birthDate = "1979-08-14", gender = "M" }));
        return await Json(await admin.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = S(patient["id"]), testIds = new[] { testCode } }));
    }

    [Fact]
    public async Task Simplified_process_receives_new_orders_at_once_only_in_its_tenant_and_only_an_admin_sets_it()
    {
        var hoco = await _f.AsAsync(await _f.CreateTenantAsync());
        var other = await _f.AsAsync(await _f.CreateTenantAsync());
        var hocoTest = await TenantTestAsync(hoco, "SIMPL-A", "А");
        var otherTest = await TenantTestAsync(other, "SIMPL-B", "Б");

        var profiles = (await Json(await hoco.GetAsync(SettingsUrl + "/profiles"))).AsArray();
        Assert.True(profiles.Single(p => S(p!["code"]) == "HOCO")!["rules"]!["simplifiedProcess"]!.GetValue<bool>());
        Assert.False(profiles.Single(p => S(p!["code"]) == "STANDARD")!["rules"]!["simplifiedProcess"]!.GetValue<bool>());

        await Json(await hoco.PostAsync(SettingsUrl + "/profiles/HOCO/apply", null));
        Assert.True((await Json(await hoco.GetAsync("/api/v1/lab/context/me")))["clinic"]!["simplifiedProcess"]!.GetValue<bool>());
        var received = await OrderAsync(hoco, hocoTest, "Спрощена");
        Assert.Equal("RECEIVED", S(received["status"]));
        Assert.All(received["samples"]!.AsArray(), s =>
        {
            Assert.Equal("RECEIVED", S(s!["status"]));
            Assert.NotNull(s["collectedAt"]);
            Assert.NotNull(s["receivedAt"]);
        });

        var untouched = await OrderAsync(other, otherTest, "Повна");
        Assert.Equal("NEW", S(untouched["status"]));
        Assert.All(untouched["samples"]!.AsArray(), s => Assert.Equal("PENDING", S(s!["status"])));
        Assert.False((await Json(await other.GetAsync(SettingsUrl)))["simplifiedProcess"]!.GetValue<bool>());

        await Json(await hoco.PostAsync(SettingsUrl + "/profiles/STANDARD/apply", null));
        var standard = await OrderAsync(hoco, hocoTest, "Стандартна");
        Assert.Equal("NEW", S(standard["status"]));
        Assert.All(standard["samples"]!.AsArray(), s => Assert.Equal("PENDING", S(s!["status"])));

        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).PutAsJsonAsync(SettingsUrl, new { simplifiedProcess = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Doctor).PutAsJsonAsync(SettingsUrl, new { simplifiedProcess = true })).StatusCode);
        Assert.False((await Json(await _f.As(DemoDataSeeder.Admin).GetAsync(SettingsUrl)))["simplifiedProcess"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Required_collect_checklist_refuses_a_collect_without_it_only_in_its_tenant_and_only_an_admin_sets_it()
    {
        var first = await _f.AsAsync(await _f.CreateTenantAsync());
        var second = await _f.AsAsync(await _f.CreateTenantAsync());
        var firstTest = await TenantTestAsync(first, "CHKL-A", "А");
        var secondTest = await TenantTestAsync(second, "CHKL-B", "Б");

        var profiles = (await Json(await first.GetAsync(SettingsUrl + "/profiles"))).AsArray();
        Assert.False(profiles.Single(p => S(p!["code"]) == "HOCO")!["rules"]!["requireCollectChecklist"]!.GetValue<bool>());
        Assert.True(profiles.Single(p => S(p!["code"]) == "STANDARD")!["rules"]!["requireCollectChecklist"]!.GetValue<bool>());

        Assert.True((await Json(await first.PutAsJsonAsync(SettingsUrl, new { requireCollectChecklist = true })))["requireCollectChecklist"]!.GetValue<bool>());
        Assert.True((await Json(await first.GetAsync("/api/v1/lab/context/me")))["clinic"]!["requireCollectChecklist"]!.GetValue<bool>());
        var order = await OrderAsync(first, firstTest, "Чеклістова");
        var barcode = S(order["samples"]![0]!["barcode"]);
        var refused = await first.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 4.0 });
        var refusedText = await refused.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("checklist", refusedText);
        var collected = await Json(await first.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { checklist = new { idVerified = true, fasting = true, orderOfDraw = true, mixing = true }, volumeMl = 4.0 }));
        Assert.Equal("COLLECTED", S(collected["status"]));

        var secondOrder = await OrderAsync(second, secondTest, "Безчеклістова");
        var secondCollected = await Json(await second.PostAsJsonAsync($"/api/v1/lab/samples/{S(secondOrder["samples"]![0]!["barcode"])}/collect", new { volumeMl = 4.0 }));
        Assert.Equal("COLLECTED", S(secondCollected["status"]));

        await Json(await first.PutAsJsonAsync(SettingsUrl, new { requireCollectChecklist = false }));
        var freeOrder = await OrderAsync(first, firstTest, "Вільна");
        Assert.Equal("COLLECTED", S((await Json(await first.PostAsJsonAsync($"/api/v1/lab/samples/{S(freeOrder["samples"]![0]!["barcode"])}/collect", new { volumeMl = 4.0 })))["status"]));

        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).PutAsJsonAsync(SettingsUrl, new { requireCollectChecklist = true })).StatusCode);
        Assert.False((await Json(await _f.As(DemoDataSeeder.Admin).GetAsync(SettingsUrl)))["requireCollectChecklist"]!.GetValue<bool>());
    }
}
