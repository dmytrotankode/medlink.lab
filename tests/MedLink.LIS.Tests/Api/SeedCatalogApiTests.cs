using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class SeedCatalogApiTests
{
    private const string Lab = "/api/v1/lab";
    private const string Dict = Lab + "/dictionaries";
    private const string Catalog = "/api/v1/guide/apps/lab/catalog";
    private readonly LisApiFactory _f;
    public SeedCatalogApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<List<JsonNode>> Rows(HttpClient c, string dictionary) =>
        (await Json(await c.GetAsync($"{Dict}/{dictionary}?pageSize=500")))["items"]!.AsArray().Select(x => x!).ToList();

    private static async Task<HashSet<string>> Codes(HttpClient c, string dictionary) =>
        (await Rows(c, dictionary)).Select(x => x["code"]!.GetValue<string>()).ToHashSet();

    private static HashSet<string> ScenarioCodes(JsonNode catalog) => catalog["scenarios"]!.AsArray().Select(s => s!["code"]!.GetValue<string>()).ToHashSet();

    private async Task SeedTenantAsync(string tenantId) =>
        await TenantSeeder.SeedTenantAsync(_f.Services, tenantId, _f.Services.GetRequiredService<IConfiguration>(), NullLogger.Instance);

    [Fact]
    public async Task Seeding_tenant_B_leaves_tenant_A_edits_unchanged_and_gives_B_the_seed_units()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var unit = (await Rows(admin, "units")).First(u => u["code"]!.GetValue<string>() == "MMOL_L");
        var edited = unit.DeepClone().AsObject();
        edited["fullName"] = "Ммоль на літр (редакція тенанта A)";
        await Json(await admin.PutAsJsonAsync($"{Dict}/units/{unit["id"]}", edited));

        var tenantB = await _f.CreateTenantAsync();
        await SeedTenantAsync(tenantB.TenantId);
        var b = await _f.AsAsync(tenantB);

        var afterA = (await Rows(admin, "units")).First(u => u["code"]!.GetValue<string>() == "MMOL_L");
        Assert.Equal("Ммоль на літр (редакція тенанта A)", afterA["fullName"]!.GetValue<string>());
        var unitsB = await Rows(b, "units");
        var mmolB = unitsB.First(u => u["code"]!.GetValue<string>() == "MMOL_L");
        Assert.NotEqual("Ммоль на літр (редакція тенанта A)", mmolB["fullName"]?.GetValue<string>());
        Assert.NotEqual(unit["id"]!.GetValue<int>(), mmolB["id"]!.GetValue<int>());
        Assert.True(unitsB.Count >= 34, $"units in tenant B: {unitsB.Count}");
    }

    [Fact]
    public async Task A_new_tenant_gets_the_catalog_reference_dictionaries_and_first_start_fills_in_its_own_tenant()
    {
        var tenantB = await _f.CreateTenantAsync();
        await SeedTenantAsync(tenantB.TenantId);
        await SeedTenantAsync(tenantB.TenantId);
        var b = await _f.AsAsync(tenantB);

        Assert.True((await Rows(b, "age-groups")).Count >= 14);
        Assert.True((await Rows(b, "rejection-reasons")).Count >= 22);
        Assert.True((await Rows(b, "cancel-reasons")).Count >= 15);
        var tests = await Codes(b, "tests");
        foreach (var code in new[] { "GLU", "WBC", "HCT", "ESR", "LACTATE", "BLOOD_ABO", "RH_FACTOR", "NEUT_ABS", "CA125" }) Assert.Contains(code, tests);
        var sectionsPage = await Json(await b.GetAsync($"{Lab}/sections"));
        var sections = (sectionsPage is JsonArray arr ? arr : sectionsPage["items"]!.AsArray()).Select(x => x!["code"]!.GetValue<string>()).ToHashSet();
        Assert.Contains("HEMA", sections);
        Assert.DoesNotContain("HEM", sections);
        Assert.Contains("CYTO", sections);
        var biomaterials = await Codes(b, "biomaterials");
        foreach (var code in new[] { "BM_04", "BM_05", "BM_07", "BM_12", "BM_18", "BM_19", "BM_20" }) Assert.Contains(code, biomaterials);
        var tubes = await Codes(b, "tube-types");
        Assert.Contains("SLIDE", tubes);
        Assert.Contains("SWAB", tubes);
        var analyzersPage = await Json(await b.GetAsync($"{Lab}/analyzers"));
        Assert.Contains("MANUAL", (analyzersPage is JsonArray an ? an : analyzersPage["items"]!.AsArray()).Select(x => x!["code"]!.GetValue<string>()));
        var containerTypes = (await Json(await b.GetAsync($"{Lab}/logistics/container-types"))).AsArray().Select(x => x!["code"]!.GetValue<string>()).ToHashSet();
        foreach (var code in new[] { "TB-24", "TB-48", "BAG-12", "AMB-24", "PKG-10" }) Assert.Contains(code, containerTypes);
        Assert.True((await Rows(b, "path-prices")).Count >= 7);
        Assert.True((await Rows(b, "path-cytology")).Count >= 18);
        Assert.True((await Rows(b, "path-material-types")).Count >= 5);
        var templates = (await Json(await b.GetAsync($"{Lab}/report-templates"))).AsArray().Select(x => x!["variant"]!.GetValue<string>()).ToHashSet();
        Assert.Superset(new HashSet<string> { "final", "preliminary", "cito" }, templates);
        Assert.True(ScenarioCodes(await Json(await b.GetAsync(Catalog))).Count > 200);

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var markers = await db.RunAsTenantAsync(tenantB.TenantId, () => db.SeedMarkers.AsNoTracking().Select(m => m.Code).ToListAsync());
        foreach (var pack in new[] { BiochemCatalogSeeder.PackReference, BiochemCatalogSeeder.PackCatalog, BiochemCatalogSeeder.PackBloodGroup })
            Assert.Single(markers, SeedService.MarkerCode(pack));
        var testRows = await db.RunAsTenantAsync(tenantB.TenantId, () => db.Tests.AsNoTracking().CountAsync(t => t.Code == "GLU"));
        Assert.Equal(1, testRows);
    }

    [Fact]
    public async Task The_blood_group_journal_default_test_codes_are_seeded_tests()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var settings = await Json(await admin.GetAsync($"{Lab}/settings/lab"));
        var tests = await Rows(admin, "tests");
        foreach (var code in new[] { settings["bloodGroupTestCodes"]!.GetValue<string>(), settings["rhTestCodes"]!.GetValue<string>() }.SelectMany(c => c.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)))
        {
            var test = tests.Single(t => t["code"]!.GetValue<string>() == code);
            Assert.Equal("DROPDOWN", test["resultType"]!.GetValue<string>());
        }
        Assert.Contains(tests, t => t["code"]!.GetValue<string>() == "BLOOD_ABO");
        Assert.Contains(tests, t => t["code"]!.GetValue<string>() == "RH_FACTOR");
    }

    [Fact]
    public async Task The_first_start_fills_pathology_prices_cytology_items_and_report_templates()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var prices = (await Rows(admin, "path-prices")).Select(x => x["code"]!.GetValue<string>()).ToHashSet();
        foreach (var code in new[] { "FIRST_BLOCK", "NEXT_BLOCK", "IHC", "CONSULT_SLIDE", "CITO", "CYTO_SLIDE", "IHC_EXTRA_DAYS" }) Assert.Contains(code, prices);
        var cyto = await Rows(admin, "path-cytology");
        Assert.Contains(cyto, x => x["code"]!.GetValue<string>() == "NILM");
        Assert.Contains(cyto, x => x["code"]!.GetValue<string>() == "SATISFACTORY");
        Assert.Contains(cyto, x => x["code"]!.GetValue<string>() == "GYN");
        var templates = (await Json(await admin.GetAsync($"{Lab}/report-templates"))).AsArray().Select(x => x!["variant"]!.GetValue<string>()).ToHashSet();
        Assert.Superset(new HashSet<string> { "final", "preliminary", "cito" }, templates);
        var materialTypes = await Codes(admin, "path-material-types");
        Assert.Contains("CYTO", materialTypes);
    }

    [Fact]
    public async Task Every_seeded_instruction_has_roles_and_the_admin_sees_all()
    {
        var cat = await Json(await _f.As(DemoDataSeeder.Admin).GetAsync(Catalog));
        var list = cat["scenarios"]!.AsArray();
        Assert.True(list.Count > 200, "каталог має містити засіяні інструкції");
        Assert.All(list, s => Assert.True(s!["requiredRoles"]!.AsArray().Count > 0, $"{s["code"]}: ролі не задано"));
        Assert.Contains("lab.orders.reroute-order", ScenarioCodes(cat));
    }

    [Fact]
    public async Task The_catalog_hides_instructions_for_screens_the_role_cannot_open()
    {
        var nurse = ScenarioCodes(await Json(await _f.As(DemoDataSeeder.Nurse).GetAsync(Catalog)));
        Assert.Contains("lab.phlebotomy.collect-full", nurse);
        Assert.DoesNotContain("lab.mis.distribute", nurse);
        Assert.DoesNotContain("lab.ws.enter-result", nurse);
        Assert.DoesNotContain("lab.set.numerators", nurse);

        var logisticsMan = ScenarioCodes(await Json(await _f.As(DemoDataSeeder.Courier).GetAsync(Catalog)));
        Assert.NotEmpty(logisticsMan);   // логіст бачить інструкції логістики, але не екрани лаборанта й флеботомії
        Assert.DoesNotContain("lab.ws.enter-result", logisticsMan);
        Assert.DoesNotContain("lab.phlebotomy.collect-full", logisticsMan);

        var tech = ScenarioCodes(await Json(await _f.As(DemoDataSeeder.Technician).GetAsync(Catalog)));
        Assert.Contains("lab.ws.enter-result", tech);
        Assert.DoesNotContain("lab.phlebotomy.collect-full", tech);
        Assert.DoesNotContain("lab.esoz.submit-report", tech);
    }

    [Fact]
    public void Every_seeded_instruction_of_a_module_screen_is_marked_with_required_module()
    {
        var root = typeof(SeedCatalogApiTests).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false).Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "LabRoot").Value!;
        var routes = new Dictionary<string, string> { ["/laboratory/quality-control"] = "qc", ["/laboratory/biobank"] = "biobank", ["/laboratory/reagents"] = "reagents", ["/laboratory/microbiology"] = "microbiology", ["/laboratory/courier-routes"] = "preanalytics" };
        var checkedCount = 0;
        foreach (var file in Directory.GetFiles(Path.Combine(root, "src", "MedLink.Guide", "Seed"), "*.json"))
            foreach (var s in JsonNode.Parse(File.ReadAllText(file))!["scenarios"]?.AsArray() ?? new JsonArray())
            {
                var start = s!["startRoute"]?.GetValue<string>() ?? "";
                var module = routes.FirstOrDefault(r => start.StartsWith(r.Key, StringComparison.OrdinalIgnoreCase)).Value;
                if (module == null) continue;
                checkedCount++;
                Assert.True(s["requiredModule"]?.GetValue<string>() == module, $"{Path.GetFileName(file)}: {s["code"]} має requiredModule = {module}");
            }
        Assert.True(checkedCount >= 20);
    }

    [Fact]
    public async Task Switched_off_modules_hide_their_seeded_instructions_even_for_the_admin()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var before = ScenarioCodes(await Json(await admin.GetAsync(Catalog)));
        foreach (var code in new[] { "lab.qc.westgard", "lab.bb.rack-create", "lab.rg.lot-create", "lab.mb.culture-register" }) Assert.Contains(code, before);
        var settings = await Json(await admin.GetAsync($"{Lab}/settings/lab"));
        await Json(await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { modules = new Dictionary<string, bool> { ["qc"] = false, ["reagents"] = false, ["biobank"] = false, ["microbiology"] = false } }));
        try
        {
            var off = ScenarioCodes(await Json(await admin.GetAsync(Catalog)));
            foreach (var code in new[] { "lab.qc.westgard", "lab.nav.qc-lockout-chip", "lab.bb.rack-create", "lab.rg.lot-create", "lab.reagents.consumption", "lab.mb.culture-register" }) Assert.DoesNotContain(code, off);
            Assert.Contains("lab.settings.modules", off);
            Assert.True(off.Count < before.Count);
        }
        finally
        {
            await Json(await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { modules = new Dictionary<string, bool>
            {
                ["qc"] = settings["moduleQc"]!.GetValue<bool>(), ["reagents"] = settings["moduleReagents"]!.GetValue<bool>(),
                ["biobank"] = settings["moduleBiobank"]!.GetValue<bool>(), ["microbiology"] = settings["moduleMicrobiology"]!.GetValue<bool>()
            } }));
        }
        Assert.Contains("lab.qc.westgard", ScenarioCodes(await Json(await admin.GetAsync(Catalog))));
    }
}
