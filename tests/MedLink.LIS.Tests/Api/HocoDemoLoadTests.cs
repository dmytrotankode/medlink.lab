using System.Net.Http.Json;
using System.Text.Json.Nodes;
using HocoDemoLoad;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class HocoDemoLoadTests
{
    private static readonly DateTime Now = new(2026, 11, 2, 15, 0, 0, DateTimeKind.Utc);
    private static readonly string[] Biomaterials = { "BM_04", "BM_05", "BM_07", "BM_12", "BM_18" };
    private static readonly string[] Tubes = { "EDTA_CBC", "CITRATE", "SERUM_GEL", "URINE_CONTAINER", "SLIDE", "SWAB" };
    private static readonly TestTenantValues HocoValues = new(
        "0a7c0000-0000-4000-8000-000000000001", "ХОЦО", "0d7c0000-0000-4000-8000-000000000001", "м. Херсон, вул. Лабораторна, 1", "+380552000071",
        "0e7c0000-0000-4000-8000-000000000001", "test-user-hoco-demo-admin", "0f7c0000-0000-4000-8000-000000000001", "Демонстраційна", "Олена", "Петрівна",
        new DateTime(1984, 5, 12, 0, 0, 0, DateTimeKind.Utc), "F", "3100000071", "+380501000071", "hoco-demo@example.com", "м. Херсон", "Адміністраторка демо-тенанта ХОЦО",
        new DateTime(2022, 2, 1, 0, 0, 0, DateTimeKind.Utc), "Адміністратор лабораторії", "CERT-HOCO-0001", new Guid("0c7c0000-0000-4000-8000-000000000001"));
    private static readonly TestTenantValues ScenarioValues = new(
        "0a7c0000-0000-4000-8000-000000000002", "ХОЦО", "0d7c0000-0000-4000-8000-000000000002", "м. Херсон, вул. Лабораторна, 2", "+380552000072",
        "0e7c0000-0000-4000-8000-000000000002", "test-user-hoco-scenario-admin", "0f7c0000-0000-4000-8000-000000000002", "Сценарна", "Ірина", "Олегівна",
        new DateTime(1986, 7, 14, 0, 0, 0, DateTimeKind.Utc), "F", "3100000072", "+380501000072", "hoco-scenario@example.com", "м. Херсон", "Адміністраторка сценарного тенанта ХОЦО",
        new DateTime(2022, 3, 1, 0, 0, 0, DateTimeKind.Utc), "Адміністратор лабораторії", "CERT-HOCO-0002", new Guid("0c7c0000-0000-4000-8000-000000000002"));
    private readonly LisApiFactory _f;
    public HocoDemoLoadTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task SharedRowAsync(HttpClient c, string dictionary, string code, object body)
    {
        var existing = await c.GetAsync($"/api/v1/lab/dictionaries/{dictionary}/{code}");
        if (existing.IsSuccessStatusCode) return;
        Assert.Equal(404, (int)existing.StatusCode);
        await Json(await c.PostAsJsonAsync($"/api/v1/lab/dictionaries/{dictionary}", body));
    }

    private static async Task DictionariesAsync(HttpClient admin)
    {
        foreach (var code in Biomaterials) await SharedRowAsync(admin, "biomaterials", code, new { code, name = "Біоматеріал ХОЦО " + code, stabilityHours = 24 });
        foreach (var code in Tubes) await SharedRowAsync(admin, "tube-types", code, new { code, name = "Пробірка ХОЦО " + code, colorCode = "#7A7A7A", volumeMl = 5.0 });
        var analyzerType = (await Json(await admin.GetAsync("/api/v1/lab/dictionaries/analyzer-types?pageSize=1")))["items"]![0]!;
        await Json(await admin.PostAsJsonAsync("/api/v1/lab/analyzers", new { code = "MANUAL", name = "Ручне введення", analyzerTypeId = analyzerType["id"]!.GetValue<int>(), connectionMode = "TCP", tcpHost = "127.0.0.1", tcpPort = 5001 }));
    }

    private async Task<Dictionary<string, int>> CountsAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, () => HocoDemoTool.CountsAsync(db));
    }

    private Task<int> RunAsync(StringWriter output, params string[] args) => HocoDemoTool.RunAsync(_f.AppConnectionString, args, output, output, Now);

    [Fact]
    public async Task Demo_load_fills_the_hoco_tenant_only_skips_a_second_run_and_purges_that_tenant_only()
    {
        var hocoTenant = await _f.CreateTenantAsync(values: HocoValues);
        var hoco = await _f.AsAsync(hocoTenant);
        var other = await _f.CreateTenantAsync();
        await DictionariesAsync(hoco);
        var otherBefore = await CountsAsync(other.TenantId);
        var seededBefore = await CountsAsync(_f.TenantId);

        var output = new StringWriter();
        Assert.Equal(0, await RunAsync(output, "load", "--tenant", hocoTenant.TenantId, "--months", "0", "--scale", "0.02"));
        var loaded = await CountsAsync(hocoTenant.TenantId);
        Assert.True(loaded["lab_order"] > 0, output.ToString());
        Assert.True(loaded["ord_patient"] >= 50);
        Assert.True(loaded["lab_test_definition"] > 100);
        Assert.True(loaded["lab_test_profile"] > 100);
        Assert.True(loaded["lab_reference_layer"] > 0);
        Assert.True(loaded["lab_order_item"] >= loaded["lab_order"]);
        Assert.Equal(loaded["lab_order_test"], loaded["lab_order_item_indicator"]);
        Assert.True(loaded["lab_order_sample"] >= loaded["lab_order"]);

        var orders = (await Json(await hoco.GetAsync("/api/v1/lab/orders?pageSize=200")))["items"]!.AsArray();
        Assert.NotEmpty(orders);
        Assert.All(orders, o => Assert.StartsWith("HD2611-", o!["orderNumber"]!.GetValue<string>()));
        var settings = await Json(await hoco.GetAsync("/api/v1/lab/settings/lab"));
        Assert.Equal("HOCO", settings["clinicProfile"]!.GetValue<string>());

        var second = new StringWriter();
        Assert.Equal(0, await RunAsync(second, "load", "--tenant", hocoTenant.TenantId, "--months", "0", "--scale", "0.02"));
        Assert.Contains("Уже завантажено", second.ToString());
        Assert.Equal(loaded, await CountsAsync(hocoTenant.TenantId));

        var status = new StringWriter();
        Assert.Equal(0, await RunAsync(status, "status", "--tenant", hocoTenant.TenantId));
        Assert.Matches($@"(?m)^lab_order\s+{loaded["lab_order"]}\s*$", status.ToString());

        Assert.Equal(otherBefore, await CountsAsync(other.TenantId));
        Assert.Equal(seededBefore, await CountsAsync(_f.TenantId));

        foreach (var refused in new[] { new[] { "purge", "--tenant", _f.TenantId }, new[] { "load", "--tenant", _f.TenantId, "--reload", "--months", "0" }, new[] { "neutralize", "--tenant", other.TenantId } })
        {
            var refusal = new StringWriter();
            Assert.Equal(3, await RunAsync(refusal, refused));
            Assert.Contains("«ХОЦО»", refusal.ToString());
        }
        Assert.Equal(otherBefore, await CountsAsync(other.TenantId));
        Assert.Equal(seededBefore, await CountsAsync(_f.TenantId));

        Assert.Equal(0, await RunAsync(new StringWriter(), "purge", "--tenant", hocoTenant.TenantId));
        Assert.All(await CountsAsync(hocoTenant.TenantId), kv => Assert.True(kv.Value == 0, kv.Key));
        Assert.Equal(otherBefore, await CountsAsync(other.TenantId));
        Assert.Equal(seededBefore, await CountsAsync(_f.TenantId));
    }

    private async Task<T> InTenantAsync<T>(string tenantId, Func<LisDbContext, Task<T>> fn)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, () => fn(db));
    }

    private Task<object> ScenarioRowsAsync(string tenantId) => InTenantAsync<object>(tenantId, async db => new
    {
        orders = await db.Orders.CountAsync(o => o.OrderNumber.StartsWith(ScenarioSeed.OrderPrefix)),
        referrals = await db.Referrals.CountAsync(r => r.RefNumber != null && ScenarioSeed.ReferralNumbers.Contains(r.RefNumber)),
        templates = await db.ConclusionTemplates.CountAsync(t => ScenarioSeed.TemplateCodes.Contains(t.Code)),
        conclusions = await db.ReportConclusions.CountAsync(),
        submissions = await db.EhealthSubmissions.CountAsync(),
        outbox = await db.EhealthOutbox.CountAsync(),
        messages = await db.AnalyzerMessages.CountAsync(),
        analyzers = await db.Analyzers.CountAsync(a => a.Code == ScenarioSeed.AnalyzerHem || a.Code == ScenarioSeed.AnalyzerUrine),
        patients = await db.Patients.CountAsync()
    });

    [Fact]
    public async Task Scenario_checks_its_prerequisites_builds_the_hoco_video_data_in_the_hoco_tenant_only_and_reloads()
    {
        var hocoTenant = await _f.CreateTenantAsync(values: ScenarioValues);
        var hoco = await _f.AsAsync(hocoTenant);
        var other = await _f.CreateTenantAsync();
        await DictionariesAsync(hoco);
        Assert.Equal(0, await RunAsync(new StringWriter(), "load", "--tenant", hocoTenant.TenantId, "--months", "0", "--scale", "0.02"));
        var otherBefore = await CountsAsync(other.TenantId);
        var seededBefore = await CountsAsync(_f.TenantId);

        var missing = new StringWriter();
        Assert.Equal(3, await RunAsync(missing, "scenario", "--tenant", hocoTenant.TenantId));
        Assert.Contains("BLOOD_ABO / RH_FACTOR", missing.ToString());
        Assert.Equal(0, await InTenantAsync(hocoTenant.TenantId, db => db.Orders.CountAsync(o => o.OrderNumber.StartsWith(ScenarioSeed.OrderPrefix))));

        await InTenantAsync(hocoTenant.TenantId, async db =>
        {
            var model = await db.Tests.AsNoTracking().FirstAsync();
            db.Tests.AddRange(
                new LabTestDefinition { Code = "BLOOD_ABO", Name = "Група крові ABO", ResultType = "TEXT", BiomaterialTypeId = model.BiomaterialTypeId, TubeTypeId = model.TubeTypeId, IsActive = true },
                new LabTestDefinition { Code = "RH_FACTOR", Name = "Резус-фактор", ResultType = "TEXT", BiomaterialTypeId = model.BiomaterialTypeId, TubeTypeId = model.TubeTypeId, IsActive = true });
            db.ReferralCategories.Add(new EheMedicalReferralCategory { Code = MedLinkDefaults.ReferralCategoryLaboratoryCode, Name = "Лабораторне дослідження" });
            return await db.SaveChangesAsync();
        });
        var patientsBefore = await InTenantAsync(hocoTenant.TenantId, db => db.Patients.CountAsync());

        var output = new StringWriter();
        Assert.Equal(0, await RunAsync(output, "scenario", "--tenant", hocoTenant.TenantId));
        Assert.Contains("Сценарні дані створено: пацієнтів 6, направлень 14, е-направлень 4, повідомлень приладів 3, шаблонів висновку 3, задач вихідної черги ЄСОЗ 2.", output.ToString());
        var rows = System.Text.Json.JsonSerializer.Serialize(await ScenarioRowsAsync(hocoTenant.TenantId));
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(new { orders = 14, referrals = 4, templates = 3, conclusions = 1, submissions = 1, outbox = 2, messages = 3, analyzers = 2, patients = patientsBefore + 6 }), rows);

        var check = await InTenantAsync(hocoTenant.TenantId, async db =>
        {
            var refs = await db.Referrals.AsNoTracking().Include(r => r.Status).Where(r => r.RefNumber != null && ScenarioSeed.ReferralNumbers.Contains(r.RefNumber)).OrderBy(r => r.RefNumber)
                .Select(r => $"{r.RefNumber}:{r.QuantityIssued:0}/{r.QuantityRemaining:0}:{r.Status!.Code}:{r.EhealthStatus}:{r.UsedInEhealth}").ToListAsync();
            var o7 = await db.Orders.AsNoTracking().Include(o => o.Tests).FirstAsync(o => o.OrderNumber.StartsWith(ScenarioSeed.OrderPrefix) && o.OrderNumber.EndsWith("-0023"));
            var o6 = await db.Orders.AsNoTracking().FirstAsync(o => o.OrderNumber.StartsWith(ScenarioSeed.OrderPrefix) && o.OrderNumber.EndsWith("-0022"));
            var zas = await db.ConclusionTemplates.AsNoTracking().FirstAsync(t => t.Code == "HOCO-ZAS");
            var abo = await db.ConclusionTemplates.AsNoTracking().FirstAsync(t => t.Code == "HOCO-ABO");
            var conclusion = await db.ReportConclusions.AsNoTracking().SingleAsync();
            var outbox = await db.EhealthOutbox.AsNoTracking().OrderBy(x => x.CreatedOn).Select(x => $"{x.Kind}:{x.Status}:{x.OrderId == o7.Id}").ToListAsync();
            var sub = await db.EhealthSubmissions.AsNoTracking().SingleAsync();
            var urineProfile = await db.Profiles.AsNoTracking().Where(p => p.Id == zas.ProfileId).Select(p => p.Name).SingleAsync();
            return new { refs, o7, o6, zas, abo, conclusion, outbox, sub, urineProfile };
        });
        Assert.Equal(new[] { "H0C0-D3M0-0001-A1B2:1/1:active:active:False", "H0C0-D3M0-0002-C3D4:1/0:active:active:True", "H0C0-D3M0-0003-E5F6:1/1:active:active:True", "H0C0-D3M0-0004-G7H8:1/0:completed:completed:False" }, check.refs);
        Assert.Equal(("RELEASED", "COMPLETED"), (check.o7.Status, check.o7.EhealthStatus));
        Assert.All(check.o7.Tests, t => Assert.NotNull(t.ReleasedAt));
        Assert.Equal(("COMPLETED", "READY_TO_SIGN"), (check.o6.Status, check.o6.EhealthStatus));
        Assert.Equal("Загальний аналіз сечі", check.urineProfile);
        Assert.Equal(ScenarioSeed.BloodProfileCode, await InTenantAsync(hocoTenant.TenantId, db => db.Profiles.AsNoTracking().Where(p => p.Id == check.abo.ProfileId).Select(p => p.Code).SingleAsync()));
        var bloodJournal = await Json(await hoco.GetAsync($"/api/v1/lab/reports/blood-group-journal?from={Now.AddDays(-21):yyyy-MM-dd}&to={Now:yyyy-MM-dd}"));
        Assert.Equal(6, bloodJournal["total"]!.GetValue<int>());
        Assert.Equal(new[] { "A(II)/Rh+ (позитивний)", "A(II)/Rh- (негативний)", "AB(IV)/Rh+ (позитивний)", "B(III)/Rh- (негативний)", "O(I)/Rh+ (позитивний)" },
            bloodJournal["rows"]!.AsArray().Select(r => $"{r!["bloodGroup"]!.GetValue<string>()}/{r["rh"]!.GetValue<string>()}").Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray());
        Assert.Equal((check.o7.Id, "TEMPLATE", check.zas.Id, check.zas.Text), (check.conclusion.OrderId, check.conclusion.Source, check.conclusion.TemplateId, check.conclusion.Text));
        Assert.Equal(new[] { "SUBMIT_DR:DONE:True", "COMPLETE_SR:DONE:True" }, check.outbox);
        Assert.Equal(("COMPLETED", check.o7.Id), (check.sub.Status, check.sub.OrderId));

        var concl = await Json(await hoco.GetAsync($"/api/v1/lab/orders/{check.o7.Id}/ehealth/conclusion"));
        Assert.True(concl["locked"]!.GetValue<bool>());
        Assert.Equal("TEMPLATE", concl["source"]!.GetValue<string>());
        var journal = (await Json(await hoco.GetAsync("/api/v1/lab/referrals/journal?search=H0C0-D3M0")))["items"]!.AsArray();
        Assert.Equal(4, journal.Count);
        Assert.Equal(new[] { "H0C0-D3M0-0001-A1B2:1/1:False", "H0C0-D3M0-0002-C3D4:1/0:True", "H0C0-D3M0-0003-E5F6:1/1:False", "H0C0-D3M0-0004-G7H8:1/0:False" },
            journal.Select(i => $"{i!["referralNumber"]!.GetValue<string>()}:{i["quantityIssued"]!.GetValue<decimal>():0}/{i["quantityRemaining"]!.GetValue<decimal>():0}:{i["worked"]!.GetValue<bool>()}").OrderBy(x => x).ToArray());

        var again = new StringWriter();
        Assert.Equal(0, await RunAsync(again, "scenario", "--tenant", hocoTenant.TenantId));
        Assert.Contains("Сценарні дані вже є", again.ToString());
        Assert.Equal(rows, System.Text.Json.JsonSerializer.Serialize(await ScenarioRowsAsync(hocoTenant.TenantId)));

        Assert.Equal(0, await RunAsync(new StringWriter(), "scenario", "--tenant", hocoTenant.TenantId, "--reload"));
        Assert.Equal(rows, System.Text.Json.JsonSerializer.Serialize(await ScenarioRowsAsync(hocoTenant.TenantId)));

        var refused = new StringWriter();
        Assert.Equal(3, await RunAsync(refused, "scenario", "--tenant", _f.TenantId));
        Assert.Contains("«ХОЦО»", refused.ToString());
        Assert.Equal(otherBefore, await CountsAsync(other.TenantId));
        Assert.Equal(seededBefore, await CountsAsync(_f.TenantId));

        Assert.Equal(0, await RunAsync(new StringWriter(), "purge", "--tenant", hocoTenant.TenantId));
        Assert.All(await CountsAsync(hocoTenant.TenantId), kv => Assert.True(kv.Value == 0, kv.Key));
        Assert.Equal(otherBefore, await CountsAsync(other.TenantId));
        Assert.Equal(seededBefore, await CountsAsync(_f.TenantId));
    }

    [Fact]
    public async Task Demo_load_creates_the_hoco_tenant_applies_the_hoco_profile_and_needs_a_tenant()
    {
        var admin = await _f.AsAsync(await _f.CreateTenantAsync());
        foreach (var code in Biomaterials) await SharedRowAsync(admin, "biomaterials", code, new { code, name = "Біоматеріал ХОЦО " + code, stabilityHours = 24 });
        foreach (var code in Tubes) await SharedRowAsync(admin, "tube-types", code, new { code, name = "Пробірка ХОЦО " + code, colorCode = "#7A7A7A", volumeMl = 5.0 });

        var error = new StringWriter();
        Assert.Equal(2, await HocoDemoTool.RunAsync(_f.AppConnectionString, new[] { "load" }, new StringWriter(), error, Now));
        Assert.Contains("--tenant", error.ToString());

        var tenantId = Guid.NewGuid().ToString();
        var output = new StringWriter();
        Assert.Equal(0, await HocoDemoTool.RunAsync(_f.AppConnectionString, new[] { "load", "--tenant", tenantId, "--months", "0", "--scale", "0.02" }, output, output, new DateTime(2027, 6, 1, 12, 0, 0, DateTimeKind.Utc)));
        Assert.Contains("Створено тенант «ХОЦО»", output.ToString());

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var (name, profile) = await db.RunAsTenantAsync(tenantId, async () =>
            (await db.Tenants.Where(t => t.Id == tenantId).Select(t => t.Name).SingleAsync(), await db.Settings.Select(s => s.ClinicProfile).SingleAsync()));
        Assert.Equal("ХОЦО", name);
        Assert.Equal("HOCO", profile);
        var counts = await CountsAsync(tenantId);
        Assert.Equal(0, counts["lab_order"]);
        Assert.True(counts["lab_test_profile"] > 100);
        Assert.True(counts["ord_patient"] >= 50);
    }
}
