using System.Net;
using System.Net.Http.Json;
using MedLink.LIS.Api.Data.Seed;
using static MedLink.LIS.Tests.Api.ConnectorTestLab;

namespace MedLink.LIS.Tests.Api;

public sealed class PublicUrlFromRequestApiFactory : LisApiFactory
{
    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?> { ["Lab:PublicBaseUrl"] = "" };
}

public class ConnectorPublicUrlApiTests : IClassFixture<PublicUrlFromRequestApiFactory>
{
    private const string Base = "/api/v1/lab";
    private readonly PublicUrlFromRequestApiFactory _f;
    public ConnectorPublicUrlApiTests(PublicUrlFromRequestApiFactory f) => _f = f;

    [Fact]
    public async Task Setup_command_takes_the_server_address_from_the_request_when_no_public_url_is_configured()
    {
        var a = await ConnectorTestLab.CreateAsync(_f);
        var b = await ConnectorTestLab.CreateAsync(_f);

        var created = await Json(await a.Admin.PostAsJsonAsync($"{Base}/connectors", new { name = "Адреса A" }));
        var cmd = S(created["setupCommand"]);
        Assert.Contains("--server http://localhost ", cmd);
        Assert.DoesNotContain("5055", cmd);
        Assert.Contains($"--install-key {S(created["installKey"])} ", cmd);

        var proxied = new HttpRequestMessage(HttpMethod.Post, $"{Base}/connectors") { Content = JsonContent.Create(new { name = "Адреса за проксі" }) };
        proxied.Headers.Add("X-Forwarded-Prefix", "/lab");
        var behindProxy = await Json(await a.Admin.SendAsync(proxied));
        Assert.Contains("--server http://localhost/lab ", S(behindProxy["setupCommand"]));

        var other = await Json(await b.Admin.PostAsJsonAsync($"{Base}/connectors", new { name = "Адреса B" }));
        Assert.Contains("--server http://localhost ", S(other["setupCommand"]));
        await Json(await b.Admin.PostAsync($"{Base}/connectors/{S(other["id"])}/disable", null));
        var enabled = await Json(await b.Admin.PostAsync($"{Base}/connectors/{S(other["id"])}/enable", null));
        Assert.Contains("--server http://localhost ", S(enabled["setupCommand"]));
        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.PostAsync($"{Base}/connectors/{S(created["id"])}/disable", null)).StatusCode);
        Assert.Null((await Json(await a.Admin.GetAsync($"{Base}/connectors/{S(created["id"])}")))["setupCommand"]);

        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Base}/connectors", new { name = "Без права" })).StatusCode);
    }
}
