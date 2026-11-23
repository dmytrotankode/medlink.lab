using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class LongBarcodeConnectorConfigApiTests
{
    private const string SettingsUrl = "/api/v1/lab/settings/lab";
    private readonly LisApiFactory _f;
    public LongBarcodeConnectorConfigApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private async Task<HttpClient> ConnectorWithAnalyzerAsync(HttpClient admin, string code, int tcpPort)
    {
        var created = await Json(await admin.PostAsJsonAsync("/api/v1/lab/connectors", new { name = "Коннектор " + code, pollIntervalSec = 30, heartbeatIntervalSec = 30 }));
        var registered = await Json(await _f.CreateClient().PostAsJsonAsync("/api/v1/lab/connector/register", new { installKey = S(created["installKey"]), hostName = code, osDescription = "Windows 11", version = "4.0.0" }));
        var connector = _f.CreateClient();
        connector.DefaultRequestHeaders.Add("X-MedLink-ApiKey", S(registered["apiKey"]));
        var analyzerType = (await Json(await admin.GetAsync("/api/v1/lab/dictionaries/analyzer-types?pageSize=1")))["items"]![0]!;
        await Json(await admin.PostAsJsonAsync("/api/v1/lab/analyzers", new { code, name = "Аналізатор " + code, analyzerTypeId = analyzerType["id"]!.GetValue<int>(), connectorId = S(created["id"]), tcpHost = "127.0.0.1", tcpPort }));
        await Json(await connector.PostAsJsonAsync("/api/v1/lab/connector/heartbeat", new { version = "4.0.0" }));
        return connector;
    }

    [Fact]
    public async Task Accept_long_barcodes_reaches_the_connector_config_of_its_own_tenant_and_triggers_a_reload()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var tech = _f.As(DemoDataSeeder.Technician);
        var otherAdmin = await _f.AsAsync(await _f.CreateTenantAsync());
        var connector = await ConnectorWithAnalyzerAsync(admin, "LONGBC-A", 5301);
        var otherConnector = await ConnectorWithAnalyzerAsync(otherAdmin, "LONGBC-B", 5302);
        var before = await Json(await admin.GetAsync(SettingsUrl));
        Assert.False(before["acceptLongBarcodes"]!.GetValue<bool>());
        var v1 = (await Json(await connector.GetAsync("/api/v1/lab/connector/config")))["configVersion"]!.GetValue<int>();
        var otherV1 = (await Json(await otherConnector.GetAsync("/api/v1/lab/connector/config")))["configVersion"]!.GetValue<int>();

        Assert.Equal(HttpStatusCode.Forbidden, (await tech.PutAsJsonAsync(SettingsUrl, new { acceptLongBarcodes = true })).StatusCode);
        Assert.Equal(v1, (await Json(await connector.GetAsync("/api/v1/lab/connector/config")))["configVersion"]!.GetValue<int>());
        try
        {
            await Json(await admin.PutAsJsonAsync(SettingsUrl, new { acceptLongBarcodes = true }));
            var cfg = await Json(await connector.GetAsync("/api/v1/lab/connector/config"));
            Assert.True(cfg["configVersion"]!.GetValue<int>() > v1);
            Assert.NotEmpty(cfg["analyzers"]!.AsArray());
            Assert.All(cfg["analyzers"]!.AsArray(), a => Assert.True(a!["keepFullBarcode"]!.GetValue<bool>()));
            var hb = await Json(await connector.PostAsJsonAsync("/api/v1/lab/connector/heartbeat", new { version = "4.0.0" }));
            Assert.Contains(hb["commands"]!.AsArray(), c => S(c!["type"]) == "RELOAD_CONFIG");
            Assert.True((await Json(await admin.GetAsync(SettingsUrl)))["acceptLongBarcodes"]!.GetValue<bool>());

            var other = await Json(await otherConnector.GetAsync("/api/v1/lab/connector/config"));
            Assert.Equal(otherV1, other["configVersion"]!.GetValue<int>());
            Assert.All(other["analyzers"]!.AsArray(), a => Assert.False(a!["keepFullBarcode"]!.GetValue<bool>()));
            Assert.False((await Json(await otherAdmin.GetAsync(SettingsUrl)))["acceptLongBarcodes"]!.GetValue<bool>());
        }
        finally
        {
            await Json(await admin.PutAsJsonAsync(SettingsUrl, new { acceptLongBarcodes = false }));
        }
        var off = await Json(await connector.GetAsync("/api/v1/lab/connector/config"));
        Assert.All(off["analyzers"]!.AsArray(), a => Assert.False(a!["keepFullBarcode"]!.GetValue<bool>()));
    }
}
