using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

public sealed class MedLinkEhealthApiFactory : LisApiFactory
{
    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?>
    {
        ["Ehealth:Provider"] = "MedLink",
        ["Ehealth:MedLink:BaseUrl"] = "http://127.0.0.1:9/",
        ["Ehealth:MedLink:AuthPortalUrl"] = "https://ehealth.example/sign-in",
        ["Ehealth:MedLink:RedirectUri"] = "http://localhost:8085/laboratory/ehealth-callback",
        ["Ehealth:Http:TimeoutSeconds"] = "1"
    };
}

[CollectionDefinition("ehealth-medlink")]
public class EhealthMedLinkCollection : ICollectionFixture<MedLinkEhealthApiFactory> { }

[Collection("ehealth-medlink")]
public class EhealthMedLinkSessionTests
{
    private readonly MedLinkEhealthApiFactory _f;
    public EhealthMedLinkSessionTests(MedLinkEhealthApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");
        return JsonNode.Parse(text)!;
    }

    [Fact]
    public async Task Session_offers_sign_in_when_addresses_are_set_and_refuses_a_profile_without_an_esoz_role()
    {
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var status = await Json(await doctor.GetAsync("/api/v1/lab/ehealth/session"));
        Assert.True(status["loginAvailable"]!.GetValue<bool>());

        var link = await doctor.PostAsync("/api/v1/lab/ehealth/session/link", null);
        var body = await link.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.Conflict, link.StatusCode);
        var problem = JsonNode.Parse(body)!;
        Assert.Contains("Для профілю не визначено роль ЄСОЗ", problem["detail"]?.GetValue<string>() ?? problem.ToJsonString());

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        using var tenant = TestTenantScope.Enter(db, _f.TenantId);
        Assert.False(await db.EhealthExchangeLog.AsNoTracking().AnyAsync(x => x.Url.Contains("EhealthUILink")));
    }
}
