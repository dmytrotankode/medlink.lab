using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.AspNetCore.Hosting;

namespace MedLink.LIS.Tests.Api;

/// <summary>Тестовий вхід стенду увімкнено (Stand:LoginEnabled=true); решта — як у тестах гібридної автентифікації.</summary>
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

    [Theory]
    [InlineData(DemoDataSeeder.Technician, "LAB_TECHNICIAN")]
    [InlineData(DemoDataSeeder.Doctor, "LAB_DOCTOR")]
    public async Task Direct_login_issues_a_session_for_the_chosen_role(string employeeId, string role)
    {
        var anon = _f.CreateClient();
        var users = JsonNode.Parse(await anon.GetStringAsync("/api/stand/users"))!.AsArray();
        var u = users.Single(x => x!["employeeId"]!.GetValue<string>() == employeeId)!;
        Assert.Contains(role, u["roles"]!.AsArray().Select(r => r!.GetValue<string>()));

        var login = await anon.PostAsJsonAsync("/api/stand/login", new { employeeId });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var token = JsonNode.Parse(await login.Content.ReadAsStringAsync())!;
        var c = _f.WithToken(token["access_token"]!.GetValue<string>());
        var auth = await c.PostAsync("/api/account/try-authenticate/", null);   // як у SPA: спершу try-authenticate, далі звичайні запити
        Assert.True(auth.IsSuccessStatusCode, await auth.Content.ReadAsStringAsync());
        var me = JsonNode.Parse(await c.GetStringAsync("/api/v1/lab/context/me"))!;
        Assert.Equal(employeeId, me["employee"]!["id"]!.GetValue<string>());
    }

    [Fact]
    public async Task Role_switch_gives_a_different_identity_without_logout()
    {
        var anon = _f.CreateClient();
        async Task<string> Sub(string id) => JsonNode.Parse(await (await anon.PostAsJsonAsync("/api/stand/login", new { employeeId = id })).Content.ReadAsStringAsync())!["sub"]!.GetValue<string>();
        Assert.NotEqual(await Sub(DemoDataSeeder.Technician), await Sub(DemoDataSeeder.Doctor));
    }
}

/// <summary>Прямий вхід без identity у продуктивній конфігурації вимкнений: у файлах налаштувань (типово і Docker-Prod) прапорець false.</summary>
public class StandAuthShippedConfigTests
{
    private static string ApiDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "src", "MedLink.LIS.Api"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "src", "MedLink.LIS.Api");
    }

    [Theory]
    [InlineData("appsettings.json")]
    [InlineData("appsettings.Docker-Prod.json")]
    public void Direct_login_flag_is_off_in_shipped_prod_settings(string file)
    {
        var cfg = JsonNode.Parse(File.ReadAllText(Path.Combine(ApiDir(), file)))!;
        var flag = cfg["Stand"]?["LoginEnabled"];
        Assert.False(flag != null && flag.GetValue<bool>());
    }

    [Fact]
    public void Docker_prod_states_the_flag_explicitly()
    {
        var cfg = JsonNode.Parse(File.ReadAllText(Path.Combine(ApiDir(), "appsettings.Docker-Prod.json")))!;
        Assert.NotNull(cfg["Stand"]?["LoginEnabled"]);
    }
}

/// <summary>Конфігурація за замовчуванням: входу стенду немає.</summary>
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
