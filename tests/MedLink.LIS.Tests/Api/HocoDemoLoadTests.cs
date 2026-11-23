using System.Net.Http.Json;
using System.Text.Json.Nodes;
using HocoDemoLoad;
using MedLink.LIS.Api.Data;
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
