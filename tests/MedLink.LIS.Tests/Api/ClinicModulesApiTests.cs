using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ClinicModulesApiTests
{
    private const string SettingsUrl = "/api/v1/lab/settings/lab";
    private static readonly string[] ModuleReadUrls = { "/api/v1/lab/qc/materials", "/api/v1/lab/biobank/racks", "/api/v1/lab/reagents/lots", "/api/v1/lab/microbiology/cultures" };
    private readonly LisApiFactory _f;
    public ClinicModulesApiTests(LisApiFactory f) => _f = f;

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

    private static async Task ModuleDisabled(HttpResponseMessage r)
    {
        var p = await Problem(r, HttpStatusCode.NotFound);
        Assert.Equal("MODULE_DISABLED", p["code"]!.GetValue<string>());
        Assert.Contains("вимкнено", p["detail"]!.GetValue<string>());
    }

    private static Task<HttpResponseMessage> SetModules(HttpClient client, Dictionary<string, bool> modules) => client.PutAsJsonAsync(SettingsUrl, new { modules });

    private static async Task<JsonObject> ContextModules(HttpClient client) => (await Json(await client.GetAsync("/api/v1/lab/context/me")))["clinic"]!["modules"]!.AsObject();

    [Fact]
    public async Task Unknown_module_code_is_refused_and_a_role_without_the_settings_right_cannot_switch_modules()
    {
        var admin = await _f.AsAsync(await _f.CreateTenantAsync());
        var refused = await Problem(await SetModules(admin, new() { ["pacs"] = false }), HttpStatusCode.BadRequest);
        Assert.NotNull(refused["errors"]!["modules"]);
        Assert.True((await Json(await admin.GetAsync(SettingsUrl)))["moduleQc"]!.GetValue<bool>());

        await Problem(await SetModules(_f.As(DemoDataSeeder.Technician), new() { ["qc"] = false }), HttpStatusCode.Forbidden);
        Assert.True((await Json(await _f.As(DemoDataSeeder.Admin).GetAsync(SettingsUrl)))["moduleQc"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Every_module_state_is_returned_in_the_context_of_its_own_tenant()
    {
        var adminA = await _f.AsAsync(await _f.CreateTenantAsync());
        var adminB = await _f.AsAsync(await _f.CreateTenantAsync());
        await Json(await SetModules(adminA, new() { ["qc"] = false, ["finance"] = true, ["queue"] = true }));

        var modulesA = await ContextModules(adminA);
        var modulesB = await ContextModules(adminB);
        var codes = new[] { "biobank", "blood_group_journal", "clinicPortal", "doctorPortal", "finance", "microbiology", "pathology_ext", "preanalytics", "qc", "queue", "reagents" };
        Assert.Equal(codes, modulesA.Select(m => m.Key).OrderBy(c => c, StringComparer.Ordinal));
        Assert.Equal(codes, modulesB.Select(m => m.Key).OrderBy(c => c, StringComparer.Ordinal));
        Assert.False(modulesA["qc"]!.GetValue<bool>());
        Assert.True(modulesA["finance"]!.GetValue<bool>());
        Assert.True(modulesA["queue"]!.GetValue<bool>());
        Assert.True(modulesB["qc"]!.GetValue<bool>());
        Assert.False(modulesB["finance"]!.GetValue<bool>());
        Assert.False(modulesB["queue"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Disabled_module_answers_404_module_disabled_before_the_right_and_only_in_its_tenant()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var tech = _f.As(DemoDataSeeder.Technician);
        var other = await _f.AsAsync(await _f.CreateTenantAsync());
        const string resolveUrl = "/api/v1/lab/qc/lockouts/00000000-0000-4000-8000-00000000f201/resolve";
        var before = await Json(await admin.GetAsync(SettingsUrl));
        await Json(await SetModules(admin, new() { ["qc"] = false, ["reagents"] = false, ["biobank"] = false, ["microbiology"] = false }));
        try
        {
            foreach (var url in ModuleReadUrls)
            {
                await ModuleDisabled(await admin.GetAsync(url));
                Assert.Equal(HttpStatusCode.OK, (await other.GetAsync(url)).StatusCode);
            }
            await ModuleDisabled(await admin.PostAsJsonAsync("/api/v1/lab/qc/results", new { }));
            await ModuleDisabled(await tech.PostAsJsonAsync(resolveUrl, new { cause = "x", action = "y" }));
        }
        finally
        {
            await Json(await SetModules(admin, new()
            {
                ["qc"] = before["moduleQc"]!.GetValue<bool>(), ["reagents"] = before["moduleReagents"]!.GetValue<bool>(),
                ["biobank"] = before["moduleBiobank"]!.GetValue<bool>(), ["microbiology"] = before["moduleMicrobiology"]!.GetValue<bool>()
            }));
        }
        foreach (var url in ModuleReadUrls)
            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(url)).StatusCode);
        await Problem(await tech.PostAsJsonAsync(resolveUrl, new { cause = "x", action = "y" }), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Analyzer_qc_batch_is_refused_while_the_qc_module_is_off()
    {
        var admin = await _f.AsAsync(await _f.CreateTenantAsync());
        var created = await Json(await admin.PostAsJsonAsync("/api/v1/lab/connectors", new { name = "Коннектор модуля ВКЯ", pollIntervalSec = 30, heartbeatIntervalSec = 30 }));
        var registered = await Json(await _f.CreateClient().PostAsJsonAsync("/api/v1/lab/connector/register", new { installKey = created["installKey"]!.GetValue<string>(), hostName = "LAB-QC-MODULE", osDescription = "Windows 11", version = "4.0.0" }));
        var connector = _f.CreateClient();
        connector.DefaultRequestHeaders.Add("X-MedLink-ApiKey", registered["apiKey"]!.GetValue<string>());
        var analyzerType = (await Json(await admin.GetAsync("/api/v1/lab/dictionaries/analyzer-types?pageSize=1")))["items"]![0]!;
        var analyzer = await Json(await admin.PostAsJsonAsync("/api/v1/lab/analyzers", new { code = "QC-MODULE-1", name = "Аналізатор модуля ВКЯ", analyzerTypeId = analyzerType["id"]!.GetValue<int>(), connectorId = created["id"]!.GetValue<string>(), tcpHost = "127.0.0.1", tcpPort = 5100 }));
        var batch = new { analyzerId = analyzer["id"]!.GetValue<string>(), receivedAt = new DateTime(2026, 11, 22, 8, 0, 0, DateTimeKind.Utc), isQc = true, results = new[] { new { barcode = "QC-LOT-MODULE", analyzerCode = "GLU", value = "4.2" } } };

        await Json(await SetModules(admin, new() { ["qc"] = false }));
        var refused = await Json(await connector.PostAsJsonAsync("/api/v1/lab/connector/results", batch));
        Assert.Equal(0, refused["matched"]!.GetValue<int>());
        Assert.Equal("Модуль «Контроль якості (ВКЯ)» вимкнено в налаштуваннях клініки", Assert.Single(refused["unmatched"]!.AsArray())!["reason"]!.GetValue<string>());

        await Json(await SetModules(admin, new() { ["qc"] = true }));
        var processed = await Json(await connector.PostAsJsonAsync("/api/v1/lab/connector/results", batch));
        Assert.Equal("Лот ВКЯ 'QC-LOT-MODULE' не знайдено", Assert.Single(processed["unmatched"]!.AsArray())!["reason"]!.GetValue<string>());
    }
}
