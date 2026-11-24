using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MedLink.LIS.Tests.Api;

public class DemoWriteOffSettingTests : IClassFixture<LisApiFactory>
{
    private readonly LisApiFactory _f;
    public DemoWriteOffSettingTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    [Fact]
    public async Task A_new_demo_database_has_reagent_write_off_on_and_a_later_start_keeps_the_tenant_edit()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        Assert.True((await Json(await admin.GetAsync("/api/v1/lab/settings/lab")))["reagentWriteOff"]!.GetValue<bool>());

        Assert.False((await Json(await admin.PutAsJsonAsync("/api/v1/lab/settings/lab", new { reagentWriteOff = false })))["reagentWriteOff"]!.GetValue<bool>());
        await TenantSeeder.SeedTenantAsync(_f.Services, _f.TenantId, _f.Services.GetRequiredService<IConfiguration>(), NullLogger.Instance);

        Assert.False((await Json(await admin.GetAsync("/api/v1/lab/settings/lab")))["reagentWriteOff"]!.GetValue<bool>());
    }
}
