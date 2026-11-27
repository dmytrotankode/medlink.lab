using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.AspNetCore.Hosting;

namespace MedLink.LIS.Tests.Api;

/// <summary>Stand test sign-in switched on (Stand:LoginEnabled=true); everything else as in the hybrid-auth tests.</summary>
public sealed class StandLoginLisApiFactory : RealAuthLisApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Stand:LoginEnabled", "true");
    }
}

public class StandAuthApiTests : IClassFixture<StandLoginLisApiFactory>
{
    private readonly StandLoginLisApiFactory _f;
    public StandAuthApiTests(StandLoginLisApiFactory f) => _f = f;

    [Fact]
    public async Task Stand_token_goes_through_the_regular_redis_chain()
    {
        var anon = _f.CreateClient();
        var users = JsonNode.Parse(await anon.GetStringAsync("/api/stand/users"))!.AsArray();
        var admin = users.Single(u => u!["employeeId"]!.GetValue<string>() == DemoDataSeeder.Admin)!;
        Assert.Contains("LAB_ADMIN", admin["roles"]!.AsArray().Select(r => r!.GetValue<string>()));

        var login = await anon.PostAsJsonAsync("/api/stand/login", new { employeeId = DemoDataSeeder.Admin });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var token = JsonNode.Parse(await login.Content.ReadAsStringAsync())!;
        Assert.Equal(LisApiFactory.AdminIdentityUserId, token["sub"]!.GetValue<string>());

        var c = _f.WithToken(token["access_token"]!.GetValue<string>());
        var r = await c.PostAsync("/api/account/try-authenticate/", null);
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        var me = JsonNode.Parse(await c.GetStringAsync("/api/v1/lab/context/me"))!;
        Assert.Equal(DemoDataSeeder.Admin, me["employee"]!["id"]!.GetValue<string>());
        Assert.Equal(0, _f.IdentityServer.IntrospectionCalls);
    }

    [Fact]
    public async Task Unknown_employee_gets_no_token()
    {
        var r = await _f.CreateClient().PostAsJsonAsync("/api/stand/login", new { employeeId = "no-such-employee" });
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task Auth_config_announces_the_stand_page()
    {
        var js = await _f.CreateClient().GetStringAsync("/api/auth/config.js");
        Assert.StartsWith("window.LAB_AUTH=", js);
        var cfg = JsonNode.Parse(await _f.CreateClient().GetStringAsync("/api/auth/config"))!;
        Assert.True(cfg["stubEnabled"]!.GetValue<bool>());
    }
}

/// <summary>Default configuration: the stand sign-in does not exist.</summary>
public class StandAuthDisabledTests : IClassFixture<RealAuthLisApiFactory>
{
    private readonly RealAuthLisApiFactory _f;
    public StandAuthDisabledTests(RealAuthLisApiFactory f) => _f = f;

    [Fact]
    public async Task Stand_endpoints_are_404_and_config_has_stub_off()
    {
        var c = _f.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/stand/users")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync("/api/stand/login", new { employeeId = DemoDataSeeder.Admin })).StatusCode);
        var cfg = JsonNode.Parse(await c.GetStringAsync("/api/auth/config"))!;
        Assert.False(cfg["stubEnabled"]!.GetValue<bool>());
        Assert.True(cfg["medlink"]!["enabled"]!.GetValue<bool>());
    }
}
