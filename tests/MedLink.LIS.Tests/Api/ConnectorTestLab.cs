using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

public sealed record ConnectorTestOrder(string OrderId, string Barcode, Dictionary<string, string> Tests)
{
    public string Test(string code) => Tests[code];
}

public sealed class ConnectorTestLab
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;

    public required HttpClient Admin { get; init; }
    public required string TenantId { get; init; }
    public required string ConnectorId { get; init; }
    public required string ApiKey { get; init; }
    public required HttpClient Connector { get; init; }
    public required string PatientId { get; init; }

    private ConnectorTestLab(LisApiFactory f) => _f = f;

    public static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    public static string S(JsonNode? n) => n!.GetValue<string>();

    public static async Task<ConnectorTestLab> CreateAsync(LisApiFactory f, string connectorVersion = "4.0.0")
    {
        var tenant = await f.CreateTenantAsync();
        var admin = await f.AsAsync(tenant);
        var tag = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        var created = await Json(await admin.PostAsJsonAsync($"{Base}/connectors", new { name = "Коннектор " + tag, pollIntervalSec = 30, heartbeatIntervalSec = 30 }));
        var registered = await Json(await f.CreateClient().PostAsJsonAsync($"{Base}/connector/register", new { installKey = S(created["installKey"]), hostName = "PC-" + tag, osDescription = "Windows 11", version = connectorVersion }));
        var connector = f.CreateClient();
        connector.DefaultRequestHeaders.Add("X-MedLink-ApiKey", S(registered["apiKey"]));
        var patient = await Json(await admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Шлюзова", firstName = "Пацієнтка " + tag, birthDate = "1975-05-06", gender = "F" }));
        return new ConnectorTestLab(f) { Admin = admin, TenantId = tenant.TenantId, ConnectorId = S(created["id"]), ApiKey = S(registered["apiKey"]), Connector = connector, PatientId = S(patient["id"]) };
    }

    public async Task<string> NewTestAsync(string prefix)
    {
        var code = prefix + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var biomaterial = (await Json(await Admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await Admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        await Json(await Admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code, name = "Показник шлюзу " + code, unit = "од", decimalPlaces = 1, biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM" }));
        return code;
    }

    public async Task<string> NewAnalyzerAsync(string typeCode, params (string AnalyzerCode, string TestCode, double Factor)[] map)
    {
        var typeId = await _f.Db(db => db.AnalyzerTypes.AsNoTracking().Where(t => t.Code == typeCode).Select(t => t.Id).SingleAsync());
        var a = await Json(await Admin.PostAsJsonAsync($"{Base}/analyzers", new
        {
            code = "GW" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), name = "Прилад " + typeCode, analyzerTypeId = typeId,
            connectorId = ConnectorId, connectionMode = "TCP", tcpHost = "127.0.0.1", tcpPort = 5100,
            parameterMap = map.Select(m => new { analyzerCode = m.AnalyzerCode, testCode = m.TestCode, factor = m.Factor, offset = 0.0 }).ToArray()
        }));
        return S(a["id"]);
    }

    public async Task<ConnectorTestOrder> ReceivedOrderAsync(params string[] tests)
    {
        var order = await Json(await Admin.PostAsJsonAsync($"{Base}/orders", new { patientId = PatientId, testIds = tests }));
        foreach (var s in order["samples"]!.AsArray())
        {
            await Json(await Admin.PostAsJsonAsync($"{Base}/samples/{S(s!["barcode"])}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
            await Json(await Admin.PostAsJsonAsync($"{Base}/samples/{S(s["barcode"])}/receive", new { }));
        }
        var detail = await Json(await Admin.GetAsync($"{Base}/orders/{S(order["id"])}"));
        var map = detail["tests"]!.AsArray().ToDictionary(t => S(t!["testCode"]), t => S(t!["id"]));
        return new ConnectorTestOrder(S(order["id"]), S(order["samples"]![0]!["barcode"]), map);
    }
}
