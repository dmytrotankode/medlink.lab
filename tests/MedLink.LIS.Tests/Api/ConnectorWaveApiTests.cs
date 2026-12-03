// FR-GW-009: бейдж шапки «Шлюз аналізаторів: Онлайн (N/M)» — прилади на зв'язку / активні прилади, з урахуванням heartbeat коннектора.
// FR-GW-010: ZIP для ПК лабораторії — appsettings.json у форматі коннектора, README_UA.md, без apiKey.
// Пакет 2.5 (коннектор): API шлюзу й архіву; інтеграційні тести коннектора — у Connector/TenderConnectorTests і Connector/ConnectorJournalAndUtcTests.
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.LabConnector.Configuration;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ConnectorWaveApiTests
{
    private readonly LisApiFactory _f;
    public ConnectorWaveApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    private async Task<JsonNode> Status() => (await Json(await Admin.GetAsync("/api/v1/lab/gateway/status")))!;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static int N(JsonNode s) => s["analyzersOnline"]!.GetValue<int>();
    private static int M(JsonNode s) => s["analyzersActive"]!.GetValue<int>();

    private async Task Heartbeat(string apiKey, params (string AnalyzerId, bool Connected)[] analyzers)
    {
        var r = await ConnectorClient(_f, apiKey).PostAsJsonAsync("/api/v1/lab/connector/heartbeat", new
        {
            version = "4.0.0", uptimeSec = 60, bufferedCount = 0,
            analyzers = analyzers.Select(a => new { analyzerId = a.AnalyzerId, isConnected = a.Connected }).ToArray()
        });
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Badge_counts_connected_analyzers_of_live_connectors_over_active_analyzers()
    {
        var before = await Status();
        var (connectorId, apiKey, _) = await NewConnector(_f);
        var a1 = await NewAnalyzer(_f, connectorId);
        var a2 = await NewAnalyzer(_f, connectorId);

        // 1) свіжий heartbeat: перший прилад на зв'язку, другий — ні → N+1 / M+2
        await Heartbeat(apiKey, (a1, true), (a2, false));
        var s = await Status();
        Assert.Equal(M(before) + 2, M(s));
        Assert.Equal(N(before) + 1, N(s));
        Assert.Equal($"Шлюз аналізаторів: Онлайн ({N(s)}/{M(s)})", s["label"]!.GetValue<string>());
        Assert.True(s["connectorsOnline"]!.GetValue<int>() >= 1);

        // 2) обидва на зв'язку
        await Heartbeat(apiKey, (a1, true), (a2, true));
        Assert.Equal(N(before) + 2, N(await Status()));

        // 3) коннектор позначено офлайн — його прилади не рахуються як онлайн, хоч прилад і повідомляв «підключено»
        await Json(await Admin.PostAsync($"/api/v1/lab/connectors/{connectorId}/mark-offline", null));
        s = await Status();
        Assert.Equal(N(before), N(s));
        Assert.Equal(M(before) + 2, M(s));

        // 4) heartbeat відновлює зв'язок; прилад у техобслуговуванні чи вимкнений не входить у M
        await Heartbeat(apiKey, (a1, true), (a2, true));
        await _f.InTenantAsync(async db =>
        {
            var a = await db.Analyzers.FirstAsync(x => x.Id == a2);
            a.IsActive = false;
            await db.SaveChangesAsync();
            return true;
        });
        s = await Status();
        Assert.Equal(M(before) + 1, M(s));
        Assert.Equal(N(before) + 1, N(s));

        // 5) heartbeat застарів (понад три інтервали) — коннектор не на зв'язку, бейдж повертається до N
        await _f.InTenantAsync(async db =>
        {
            var c = await db.Connectors.FirstAsync(x => x.Id == connectorId);
            c.LastHeartbeatAt = DateTime.UtcNow.AddHours(-1);
            await db.SaveChangesAsync();
            return true;
        });
        s = await Status();
        Assert.Equal(N(before), N(s));
        Assert.Contains(s["level"]!.GetValue<string>(), new[] { "PARTIAL", "DOWN" });
    }

    [Fact]
    public async Task Analyzer_without_a_connector_is_not_counted_as_gateway_analyzer()
    {
        var before = await Status();
        await NewAnalyzer(_f, null!);
        var s = await Status();
        Assert.Equal(M(before), M(s));
        Assert.Equal(N(before), N(s));
    }

    [Fact]
    public async Task Analyzer_assigned_to_a_connector_without_connection_settings_is_not_counted_as_gateway_analyzer()
    {
        // S1: на стенді прилад, призначений коннектору без адреси й порту, давав «Онлайн (3/5)» — коннектор його не відкриває, тож він ніколи не на зв'язку
        var before = await Status();
        var (connectorId, _, _) = await NewConnector(_f);
        var id = await NewAnalyzer(_f, connectorId);
        // форма вимагає порт; прилад без параметрів з'єднання на стенді створено сідером — відтворюємо цей стан у БД
        await _f.InTenantAsync(async db =>
        {
            var a = await db.Analyzers.FirstAsync(x => x.Id == id);
            a.TcpHost = null; a.TcpPort = null;
            await db.SaveChangesAsync();
            return true;
        });
        var created = await Json(await Admin.GetAsync($"/api/v1/lab/analyzers/{id}"));
        Assert.False(created["connectionConfigured"]!.GetValue<bool>());
        var s = await Status();
        Assert.Equal(M(before), M(s));
        Assert.Equal(N(before), N(s));
    }

    [Fact]
    public async Task Badge_is_tenant_scoped_and_empty_for_an_organization_without_analyzers()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var s = await Json(await adminB.GetAsync("/api/v1/lab/gateway/status"));
        Assert.Equal(0, M(s));
        Assert.Equal(0, N(s));
        Assert.Equal("NONE", s["level"]!.GetValue<string>());
        Assert.Equal("Шлюз аналізаторів: не налаштовано", s["label"]!.GetValue<string>());
    }

    private static Dictionary<string, string> Entries(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        return archive.Entries.ToDictionary(e => e.FullName, e => { using var r = new StreamReader(e.Open(), Encoding.UTF8); return r.ReadToEnd(); });
    }

    [Fact]
    public async Task Zip_contains_connector_appsettings_readme_and_no_api_key()
    {
        var admin = Admin;
        var name = "ZIP-" + Guid.NewGuid().ToString("N")[..6];
        var created = await Json(await admin.PostAsJsonAsync("/api/v1/lab/connectors", new { name, heartbeatIntervalSec = 45 }));
        var id = created["id"]!.GetValue<string>();
        var installKey = created["installKey"]!.GetValue<string>();
        // ключ API існує, але в архів не потрапляє
        var registered = await Json(await _f.CreateClient().PostAsJsonAsync("/api/v1/lab/connector/register", new { installKey, hostName = "ZIP-PC", osDescription = "test", version = "4.0.0" }));
        var apiKey = registered["apiKey"]!.GetValue<string>();

        var response = await admin.GetAsync($"/api/v1/lab/connectors/{id}/download");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/zip", response.Content.Headers.ContentType!.MediaType);
        var files = Entries(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(new[] { "README_UA.md", "appsettings.json", "install-linux.sh", "install-windows.cmd" }, files.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());

        // appsettings.json читається тим самим зв'язуванням конфігурації, що й коннектор
        var options = new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(files["appsettings.json"]))).Build().Get<ConnectorOptions>()!;
        Assert.Equal("http://localhost:5055", options.Server.BaseUrl);
        Assert.Equal(name, options.Local.ConnectorName);
        Assert.Equal(45, options.Local.HeartbeatIntervalSec);
        Assert.Null(options.Server.ApiKey);
        var json = JsonNode.Parse(files["appsettings.json"])!;
        Assert.Equal(installKey, json["Server"]!["InstallKey"]!.GetValue<string>());

        Assert.Contains(installKey, files["README_UA.md"]);
        Assert.Contains($"--install-key {installKey}", files["install-windows.cmd"]);
        foreach (var (file, text) in files)
        {
            Assert.DoesNotContain(apiKey, text);
            Assert.DoesNotContain("\"ApiKey\"", text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
