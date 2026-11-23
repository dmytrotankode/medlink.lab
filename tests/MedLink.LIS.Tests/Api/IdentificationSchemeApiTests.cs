using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class IdentificationSchemeApiTests
{
    private const string SettingsUrl = "/api/v1/lab/settings/lab";
    private readonly LisApiFactory _f;
    public IdentificationSchemeApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Problem(HttpResponseMessage r, HttpStatusCode status)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static List<string> SampleBarcodes(JsonNode order) => order["samples"]!.AsArray().Select(s => S(s!["barcode"])).OrderBy(b => b, StringComparer.Ordinal).ToList();

    private static List<string> Suffixed(string digits, int from, int count) => Enumerable.Range(from, count).Select(i => digits + i.ToString("00")).ToList();

    private static async Task WithPreanalytics(HttpClient admin, Func<Task> body)
    {
        var before = await Json(await admin.GetAsync(SettingsUrl));
        await Json(await admin.PutAsJsonAsync(SettingsUrl, new { modules = new Dictionary<string, bool> { ["preanalytics"] = true } }));
        try { await body(); }
        finally
        {
            await Json(await admin.PutAsJsonAsync(SettingsUrl, new
            {
                identificationScheme = S(before["identificationScheme"]),
                acceptLongBarcodes = before["acceptLongBarcodes"]!.GetValue<bool>(),
                preprintedBarcodes = before["preprintedBarcodes"]!.GetValue<bool>(),
                modules = new Dictionary<string, bool> { ["preanalytics"] = before["modulePreanalytics"]!.GetValue<bool>() }
            }));
        }
    }

    [Fact]
    public async Task Identification_scheme_is_validated_the_suffix_scheme_needs_long_barcodes_and_the_setting_stays_in_its_tenant()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var otherTenant = await _f.AsAsync(await _f.CreateTenantAsync());
        await WithPreanalytics(admin, async () =>
        {
            var unknown = await Problem(await admin.PutAsJsonAsync(SettingsUrl, new { identificationScheme = "NOPE" }), HttpStatusCode.BadRequest);
            Assert.NotNull(unknown["errors"]!["identificationScheme"]);
            await Json(await admin.PutAsJsonAsync(SettingsUrl, new { acceptLongBarcodes = false }));
            var withoutLong = await Problem(await admin.PutAsJsonAsync(SettingsUrl, new { identificationScheme = "ORDER_PLUS_SUFFIX" }), HttpStatusCode.BadRequest);
            Assert.NotNull(withoutLong["errors"]!["identificationScheme"]);
            Assert.Equal("TUBE_UNIQUE", S((await Json(await admin.GetAsync(SettingsUrl)))["identificationScheme"]));

            await Problem(await _f.As(DemoDataSeeder.Technician).PutAsJsonAsync(SettingsUrl, new { acceptLongBarcodes = true, identificationScheme = "ORDER_PLUS_SUFFIX" }), HttpStatusCode.Forbidden);
            var saved = await Json(await admin.PutAsJsonAsync(SettingsUrl, new { acceptLongBarcodes = true, identificationScheme = "order_plus_suffix" }));
            Assert.Equal("ORDER_PLUS_SUFFIX", S(saved["identificationScheme"]));
            Assert.True(saved["acceptLongBarcodes"]!.GetValue<bool>());

            var other = await Json(await otherTenant.GetAsync(SettingsUrl));
            Assert.Equal("TUBE_UNIQUE", S(other["identificationScheme"]));
            Assert.False(other["acceptLongBarcodes"]!.GetValue<bool>());
        });
    }

    [Fact]
    public async Task Suffix_scheme_gives_order_digits_with_tube_suffixes_and_the_default_stays_one_barcode_per_tube()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var registrar = _f.As(DemoDataSeeder.Registrar);
        var patient = await Json(await admin.PostAsJsonAsync("/api/v1/lab/patients", new { lastName = "Суфіксна", firstName = "Ганна", birthDate = "1985-03-14", gender = "F" }));
        var orderBody = new { patientId = S(patient["id"]), doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.CollectionPointCode), profileIds = new[] { "PROF_BIOCHEM_BASE" } };

        var defaultOrder = await Json(await registrar.PostAsJsonAsync("/api/v1/lab/orders", orderBody));
        Assert.All(SampleBarcodes(defaultOrder), b => Assert.Equal(10, b.Length));

        await WithPreanalytics(admin, async () =>
        {
            await Json(await admin.PutAsJsonAsync(SettingsUrl, new { acceptLongBarcodes = true, identificationScheme = "ORDER_PLUS_SUFFIX" }));
            var order = await Json(await registrar.PostAsJsonAsync("/api/v1/lab/orders", orderBody));
            var orderId = S(order["id"]);
            var digits = new string(S(order["orderNumber"]).Where(char.IsDigit).ToArray());
            var tubes = order["samples"]!.AsArray().Count;
            Assert.Equal(Suffixed(digits, 1, tubes), SampleBarcodes(order));

            var first = order["samples"]![0]!;
            await Json(await admin.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/samples", new { tubeTypeId = first["tubeTypeId"]!.GetValue<int>(), biomaterialTypeId = first["biomaterialTypeId"]!.GetValue<int>(), orderTestIds = Array.Empty<string>() }));
            Assert.Equal(Suffixed(digits, 1, tubes + 1), SampleBarcodes(await Json(await admin.GetAsync($"/api/v1/lab/orders/{orderId}"))));

            await Json(await admin.PostAsync($"/api/v1/lab/samples/{digits}01/replace", null));
            Assert.Equal(Suffixed(digits, 2, tubes + 1), SampleBarcodes(await Json(await admin.GetAsync($"/api/v1/lab/orders/{orderId}"))));
        });
    }

    [Fact]
    public async Task Preprinted_mode_refuses_collect_without_a_roll_barcode_is_off_by_default_and_stays_in_its_tenant()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var registrar = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var otherTenant = await _f.AsAsync(await _f.CreateTenantAsync());
        Assert.False((await Json(await admin.GetAsync(SettingsUrl)))["preprintedBarcodes"]!.GetValue<bool>());
        var patient = await Json(await admin.PostAsJsonAsync("/api/v1/lab/patients", new { lastName = "Рулонна", firstName = "Олена", birthDate = "1990-07-02", gender = "F" }));
        var order = await Json(await registrar.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = S(patient["id"]), doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.CollectionPointCode), profileIds = new[] { "PROF_BIOCHEM_BASE" } }));
        var barcode = SampleBarcodes(order)[0];

        await WithPreanalytics(admin, async () =>
        {
            await Problem(await _f.As(DemoDataSeeder.Technician).PutAsJsonAsync(SettingsUrl, new { preprintedBarcodes = true }), HttpStatusCode.Forbidden);
            Assert.True((await Json(await admin.PutAsJsonAsync(SettingsUrl, new { preprintedBarcodes = true })))["preprintedBarcodes"]!.GetValue<bool>());

            var refused = await Problem(await nurse.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 4.0 }), HttpStatusCode.Conflict);
            Assert.Equal("EXTERNAL_BARCODE_REQUIRED", S(refused["code"]));
            Assert.Equal("PENDING", S((await Json(await admin.GetAsync($"/api/v1/lab/samples/{barcode}")))["status"]));

            Assert.False((await Json(await admin.PutAsJsonAsync(SettingsUrl, new { preprintedBarcodes = false })))["preprintedBarcodes"]!.GetValue<bool>());
            Assert.Equal("COLLECTED", S((await Json(await nurse.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 4.0 })))["status"]));

            await Json(await admin.PutAsJsonAsync(SettingsUrl, new { preprintedBarcodes = true }));
            Assert.False((await Json(await otherTenant.GetAsync(SettingsUrl)))["preprintedBarcodes"]!.GetValue<bool>());
        });
        Assert.False((await Json(await admin.GetAsync(SettingsUrl)))["preprintedBarcodes"]!.GetValue<bool>());
    }
}
