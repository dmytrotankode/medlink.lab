// Дефекти з живої перевірки стенду: необов'язкові згоди й стать, українські помилки валідації, дозабір решти пробірок з картки
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class StandDefectsApiTests
{
    private const string Base = "/api/v1/lab";
    private const string Patient = "0b000000-0000-0000-0000-000000000003";
    private readonly LisApiFactory _f;
    public StandDefectsApiTests(LisApiFactory f) => _f = f;

    private static Task<JsonNode> Json(HttpResponseMessage r) => LabFlow.Json(r);

    private static bool HasAction(JsonNode node, string action) =>
        node["allowedActions"]!.AsArray().Any(a => a!["action"]!.GetValue<string>() == action);

    [Fact]
    public async Task Order_without_consents_null_is_created()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var order = await Json(await reg.PostAsJsonAsync($"{Base}/orders", new { patientId = Patient, testIds = new[] { "GLU" }, consents = (object?)null }));
        Assert.False(string.IsNullOrEmpty(order["id"]!.GetValue<string>()));
        var empty = await Json(await reg.PostAsJsonAsync($"{Base}/orders", new { patientId = Patient, testIds = new[] { "GLU" }, consents = Array.Empty<object>() }));
        Assert.False(string.IsNullOrEmpty(empty["id"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Patient_without_gender_is_created_as_unknown()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var p = await Json(await admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Безстатенко" + Guid.NewGuid().ToString("N")[..5], firstName = "Тест", birthDate = "1990-01-01", gender = (string?)null }));
        Assert.Equal("U", p["gender"]!.GetValue<string>());
        // зміна без статі не стирає стать, що вже є
        var id = p["id"]!.GetValue<string>();
        await Json(await admin.PutAsJsonAsync($"{Base}/patients/{id}", new { lastName = p["lastName"]!.GetValue<string>(), firstName = "Тест", gender = "F" }));
        var upd = await Json(await admin.PutAsJsonAsync($"{Base}/patients/{id}", new { lastName = p["lastName"]!.GetValue<string>(), firstName = "Тест", gender = (string?)null }));
        Assert.Equal("F", upd["gender"]!.GetValue<string>());
    }

    [Fact]
    public async Task Validation_errors_are_ukrainian_not_raw_aspnet_text()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        // тип не той (рядок замість числа) — технічний текст серіалізатора не повертається
        var bad = await admin.PostAsync($"{Base}/orders", new StringContent("{\"patientId\":\"" + Patient + "\",\"testIds\":[\"GLU\"],\"isUrgentCito\":\"так\"}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var text = await bad.Content.ReadAsStringAsync();
        Assert.DoesNotContain("could not be converted", text);
        Assert.DoesNotContain("field is required", text);
        var errors = JsonNode.Parse(text)!["errors"]!.AsObject();
        Assert.NotEmpty(errors);
        Assert.All(errors.SelectMany(e => e.Value!.AsArray()), m => Assert.Matches("[Ѐ-ӿ]", m!.GetValue<string>()));

        // неявно обов'язкове поле (ненульовий тип) — «Обов'язкове поле»
        var nullList = await admin.PostAsync($"{Base}/orders", new StringContent("{\"patientId\":\"" + Patient + "\",\"testIds\":null}", Encoding.UTF8, "application/json"));
        var nullText = await nullList.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.BadRequest, nullList.StatusCode);
        Assert.DoesNotContain("field is required", nullText);
        Assert.Contains("Обов'язкове поле", nullText);
    }

    [Fact]
    public async Task Portal_profile_opens_by_patient_code_without_lab_rights_and_hides_contacts()
    {
        var link = await Json(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Base}/portal-links/{Patient}"));
        var token = link["access"]!.GetValue<string>();
        var anon = _f.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"{Base}/portal/{Patient}/profile")).StatusCode);
        var withCode = _f.CreateClient();
        withCode.DefaultRequestHeaders.Add(MedLink.LIS.Api.Infrastructure.PortalAccess.Header, token);
        var profile = await Json(await withCode.GetAsync($"{Base}/portal/{Patient}/profile"));
        Assert.Equal(Patient, profile["id"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(profile["lastName"]!.GetValue<string>()));
        Assert.Null(profile["phone"]);
        Assert.Null(profile["taxId"]);
    }

    [Fact]
    public async Task Collect_stays_available_while_tubes_are_pending_after_first_receipt()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId = Patient, profileIds = new[] { "PROF_URINE", "PROF_BIOCHEM_BASE" }, testIds = new[] { "URINE_CULTURE" } }));
        var id = order["id"]!.GetValue<string>();
        var barcodes = order["samples"]!.AsArray().Select(s => s!["barcode"]!.GetValue<string>()).ToList();
        Assert.True(barcodes.Count >= 2);

        await Json(await admin.PostAsJsonAsync($"{Base}/samples/{barcodes[0]}/collect", new { volumeMl = 4.0 }));
        await Json(await admin.PostAsJsonAsync($"{Base}/samples/{barcodes[0]}/receive", new { }));
        var card = await Json(await admin.GetAsync($"{Base}/orders/{id}"));
        Assert.Equal("RECEIVED", card["status"]!.GetValue<string>());
        Assert.True(HasAction(card, "COLLECT"), card["allowedActions"]!.ToJsonString());
        Assert.True(HasAction(await Json(await admin.GetAsync($"{Base}/orders/{id}/transitions")), "COLLECT"));

        // решту пробірок дозабирають з картки; коли незабраних немає — дія зникає
        foreach (var b in barcodes.Skip(1)) await Json(await admin.PostAsJsonAsync($"{Base}/samples/{b}/collect", new { volumeMl = 4.0 }));
        var after = await Json(await admin.GetAsync($"{Base}/orders/{id}"));
        Assert.Equal("RECEIVED", after["status"]!.GetValue<string>());
        Assert.False(HasAction(after, "COLLECT"));
    }
}
