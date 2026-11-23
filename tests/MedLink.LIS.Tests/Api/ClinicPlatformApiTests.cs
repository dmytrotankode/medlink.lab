using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ClinicPlatformApiTests
{
    private const string TenantUrl = "/api/v1/lab/context/tenant";
    private readonly LisApiFactory _f;
    public ClinicPlatformApiTests(LisApiFactory f) => _f = f;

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

    private static IConfiguration Cfg(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build();

    private sealed class Env : IHostEnvironment
    {
        public Env(string name) => EnvironmentName = name;
        public string EnvironmentName { get; set; }
        public string ApplicationName { get; set; } = "MedLink.LIS.Api";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
    public async Task Weak_verify_secret_outside_development_is_a_warning_in_health_and_the_application_keeps_running()
    {
        var weak = StartupConfigCheck.Evaluate(Cfg(("Lab:VerifySecret", "short-secret"), ("Lab:PublicBaseUrl", "https://lab.hospital.ua"), ("Identity:Authority", "https://identity.hospital.ua"), ("Identity:JwtBearerAudience", "MisApiScope")), new Env("Production"));
        Assert.Equal(new[] { "VERIFY_SECRET" }, weak.Select(w => w.Code).ToArray());
        Assert.Empty(StartupConfigCheck.Evaluate(Cfg(("Lab:VerifySecret", "short")), new Env("Development")));
        var strong = StartupConfigCheck.Evaluate(Cfg(("Lab:VerifySecret", "k8Qz1vN7xP0aLm3RtYw5HbJd9GfCs2Ue"), ("Lab:PublicBaseUrl", "https://lab.hospital.ua"), ("Identity:Authority", "https://identity.hospital.ua"), ("Identity:JwtBearerAudience", "MisApiScope")), new Env("Production"));
        Assert.Empty(strong);
        var open = StartupConfigCheck.Evaluate(Cfg(("Lab:VerifySecret", "k8Qz1vN7xP0aLm3RtYw5HbJd9GfCs2Ue"), ("Lab:PublicBaseUrl", "http://lab.hospital.ua"), ("Identity:Authority", "http://identity.hospital.ua"), ("Cors:AllowedOrigins:0", "*")), new Env("Production")).Select(w => w.Code).ToList();
        Assert.Equal(new[] { "PUBLIC_BASE_URL_HTTP", "OIDC_AUTHORITY_HTTP", "OIDC_AUDIENCE", "CORS_ANY_ORIGIN" }, open);

        var health = await Json(await _f.CreateClient().GetAsync("/health"));
        Assert.Equal("Healthy", S(health["status"]));
        var codes = health["configWarnings"]!.AsArray().Select(w => S(w!["code"])).ToList();
        Assert.Contains("VERIFY_SECRET", codes);
        Assert.Contains("PUBLIC_BASE_URL", codes);
        Assert.All(health["configWarnings"]!.AsArray(), w => Assert.False(string.IsNullOrWhiteSpace(S(w!["message"]))));
    }

    [Fact]
    public async Task Form_time_is_shown_in_the_tenant_time_zone_kyiv_by_default()
    {
        Assert.Equal(new DateTime(2026, 1, 15, 12, 0, 0), new DateTime(2026, 1, 15, 10, 0, 0, DateTimeKind.Utc).ToLab((string?)null));
        Assert.Equal(new DateTime(2026, 7, 15, 13, 0, 0), new DateTime(2026, 7, 15, 10, 0, 0, DateTimeKind.Utc).ToLab(LabClock.DefaultTimeZone));

        var kyivTenant = await _f.CreateTenantAsync();
        var utcTenant = await _f.CreateTenantAsync();
        await SetTimeZoneAsync(utcTenant.TenantId, "Etc/UTC");
        var kyiv = await _f.AsAsync(kyivTenant);
        var utc = await _f.AsAsync(utcTenant);
        var at = new DateTime(2026, 1, 15, 10, 0, 0, DateTimeKind.Utc);

        var kyivReport = await ReportWithResultAsync(kyiv, "TZK", "Київська", at);
        var utcReport = await ReportWithResultAsync(utc, "TZU", "Гринвіцька", at);
        Assert.Contains("15.01.2026 12:00", kyivReport);
        Assert.DoesNotContain("15.01.2026 10:00", kyivReport);
        Assert.Contains("15.01.2026 10:00", utcReport);
        Assert.DoesNotContain("15.01.2026 12:00", utcReport);
    }

    private async Task SetTimeZoneAsync(string tenantId, string timeZone)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            var tenant = await db.Tenants.SingleAsync(t => t.Id == tenantId);
            tenant.TimeZone = timeZone;
            await db.SaveChangesAsync();
        });
    }

    private static async Task<string> ReportWithResultAsync(HttpClient admin, string code, string lastName, DateTime orderDatetime)
    {
        await Json(await admin.PostAsJsonAsync("/api/v1/lab/payers", new { code = "PATIENT", name = "Пацієнт, " + lastName, kind = "PATIENT", isActive = true }));
        var biomaterial = (await Json(await admin.GetAsync("/api/v1/lab/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync("/api/v1/lab/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        await Json(await admin.PostAsJsonAsync("/api/v1/lab/dictionaries/tests", new { code, name = "Час бланка " + code, unit = "ммоль/л", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM", price = 120.0 }));
        var patient = await Json(await admin.PostAsJsonAsync("/api/v1/lab/patients", new { lastName, firstName = "Бланк", birthDate = "1981-02-03", gender = "F" }));
        var order = await Json(await admin.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = S(patient["id"]), testIds = new[] { code }, orderDatetime }));
        var barcode = S(order["samples"]![0]!["barcode"]);
        await Json(await admin.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        await Json(await admin.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/receive", new { }));
        await Json(await admin.PutAsJsonAsync($"/api/v1/lab/results/{S(order["tests"]![0]!["id"])}", new { numericValue = 5.1 }));
        var r = await admin.GetAsync($"/api/v1/lab/orders/{S(order["id"])}/report");
        var html = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {html}");
        return html;
    }

    [Fact]
    public async Task Report_of_an_order_without_results_names_its_status_in_ukrainian()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var order = await Json(await admin.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = "0b000000-0000-0000-0000-000000000001", testIds = new[] { "GLU" } }));
        var problem = await Problem(await admin.GetAsync($"/api/v1/lab/orders/{S(order["id"])}/report"), HttpStatusCode.Conflict);
        Assert.Contains("має статус «Нове»", problem.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    [Fact]
    public async Task Current_tenant_is_returned_to_every_lab_role_and_only_its_own_tenant()
    {
        var first = await _f.CreateTenantAsync();
        var second = await _f.CreateTenantAsync();
        var a = await Json(await (await _f.AsAsync(first)).GetAsync(TenantUrl));
        var b = await Json(await (await _f.AsAsync(second)).GetAsync(TenantUrl));
        Assert.Equal(first.TenantId, S(a["tenantId"]));
        Assert.Equal("Тестова організація " + first.TenantId[..8], S(a["tenantName"]));
        Assert.Equal(LabClock.DefaultTimeZone, S(a["timeZone"]));
        Assert.Equal(second.TenantId, S(b["tenantId"]));
        Assert.Equal("Тестова організація " + second.TenantId[..8], S(b["tenantName"]));

        foreach (var employee in new[] { DemoDataSeeder.Admin, DemoDataSeeder.Doctor, DemoDataSeeder.Technician, DemoDataSeeder.Nurse, DemoDataSeeder.Courier, DemoDataSeeder.Registrar })
            Assert.Equal(_f.TenantId, S((await Json(await _f.As(employee).GetAsync(TenantUrl)))["tenantId"]));

        Assert.Equal(HttpStatusCode.Unauthorized, (await _f.CreateClient().GetAsync(TenantUrl)).StatusCode);
    }

    [Fact]
    public async Task Patient_search_ignores_case_sorts_in_ukrainian_order_and_stays_in_its_tenant()
    {
        var first = await _f.AsAsync(await _f.CreateTenantAsync());
        var second = await _f.AsAsync(await _f.CreateTenantAsync());
        foreach (var lastName in new[] { "Їжак", "Ґава", "Іванів", "Гаврилюк", "Абрамов" })
            await Json(await first.PostAsJsonAsync("/api/v1/lab/patients", new { lastName, firstName = "Регістрова", birthDate = "1975-04-05", gender = "M" }));
        await Json(await first.PostAsJsonAsync("/api/v1/lab/patients", new { lastName = "Іваненко", firstName = "Пошукова", birthDate = "1970-01-01", gender = "M" }));

        var found = (await Json(await first.GetAsync("/api/v1/lab/patients?search=іваненко")))["items"]!.AsArray();
        Assert.Equal("Іваненко", S(Assert.Single(found)!["lastName"]));
        var upper = (await Json(await first.GetAsync("/api/v1/lab/patients?search=ІВАНЕНКО")))["items"]!.AsArray();
        Assert.Single(upper);
        var sorted = (await Json(await first.GetAsync("/api/v1/lab/patients?search=регістрова&pageSize=50")))["items"]!.AsArray().Select(p => S(p!["lastName"])).ToArray();
        Assert.Equal(new[] { "Абрамов", "Гаврилюк", "Ґава", "Іванів", "Їжак" }, sorted);

        Assert.Empty((await Json(await second.GetAsync("/api/v1/lab/patients?search=іваненко")))["items"]!.AsArray());
    }

    [Fact]
    public async Task Technician_sees_a_masked_tax_number_and_a_courier_sees_initials_only()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var tech = _f.As(DemoDataSeeder.Technician);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var courier = _f.As(DemoDataSeeder.Courier);
        var registrar = _f.As(DemoDataSeeder.Registrar);
        var other = await _f.AsAsync(await _f.CreateTenantAsync());
        const string ipn = "3012456789";
        var patient = await Json(await admin.PostAsJsonAsync("/api/v1/lab/patients", new { lastName = "Маскована", firstName = "Оксана", secondName = "Петрівна", birthDate = "1988-09-10", gender = "F", phone = "+380671112233", email = "maska@example.ua", taxId = ipn }));
        var id = S(patient["id"]);
        var url = $"/api/v1/lab/patients/{id}";

        var full = await Json(await admin.GetAsync(url));
        Assert.Equal(ipn, S(full["taxId"]));
        Assert.Equal(ipn, S((await Json(await registrar.GetAsync(url)))["taxId"]));

        var masked = await Json(await tech.GetAsync(url));
        Assert.Equal("********89", S(masked["taxId"]));
        Assert.Equal("Маскована", S(masked["lastName"]));
        Assert.Equal("+380671112233", S(masked["phone"]));
        Assert.Equal("********89", S((await Json(await nurse.GetAsync(url)))["taxId"]));

        var minimal = await Json(await courier.GetAsync(url));
        Assert.Equal("М.", S(minimal["lastName"]));
        Assert.Equal("О.", S(minimal["firstName"]));
        Assert.Equal("П.", S(minimal["secondName"]));
        Assert.Equal("М. О. П.", S(minimal["fullName"]));
        Assert.Null(minimal["taxId"]);
        Assert.Null(minimal["phone"]);
        Assert.Null(minimal["email"]);
        Assert.Null(minimal["birthDate"]);

        Assert.Contains((await Json(await admin.GetAsync($"/api/v1/lab/patients?search={ipn}")))["items"]!.AsArray(), p => S(p!["id"]) == id);
        Assert.DoesNotContain((await Json(await tech.GetAsync($"/api/v1/lab/patients?search={ipn}")))["items"]!.AsArray(), p => S(p!["id"]) == id);

        await Json(await nurse.PutAsJsonAsync(url, new { lastName = "Маскована", firstName = "Оксана", secondName = "Петрівна", birthDate = "1988-09-10", gender = "F", phone = "+380671112244", taxId = "********89" }));
        var afterNurse = await Json(await admin.GetAsync(url));
        Assert.Equal(ipn, S(afterNurse["taxId"]));
        Assert.Equal("+380671112244", S(afterNurse["phone"]));

        var order = await Json(await admin.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = id, testIds = new[] { "GLU" } }));
        var courierOrders = (await Json(await courier.GetAsync($"/api/v1/lab/orders?search={S(order["orderNumber"])}")))["items"]!.AsArray();
        Assert.Equal("М. О. П.", S(Assert.Single(courierOrders)!["patientName"]));
        var adminOrders = (await Json(await admin.GetAsync($"/api/v1/lab/orders?search={S(order["orderNumber"])}")))["items"]!.AsArray();
        Assert.Equal("Маскована Оксана Петрівна", S(Assert.Single(adminOrders)!["patientName"]));

        await Problem(await other.GetAsync(url), HttpStatusCode.NotFound);
    }
}
