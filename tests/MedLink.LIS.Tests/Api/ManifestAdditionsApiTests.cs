using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ManifestAdditionsApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public ManifestAdditionsApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private string CollectionPoint => _f.DivisionId(DemoDataSeeder.CollectionPointCode);
    private string Dept => _f.DivisionId(DemoDataSeeder.DeptCode);
    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static double D(JsonNode? n) => n!.GetValue<double>();

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task Problem(HttpResponseMessage r, HttpStatusCode status)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
    }

    private async Task<string> CollectedTubeAsync()
    {
        var patient = await Json(await Admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Маршрутна", firstName = "Ганна " + Guid.NewGuid().ToString("N")[..4], birthDate = "1979-02-03", gender = "F" }));
        var order = await Json(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Base}/orders",
            new { patientId = S(patient["id"]), doctorId = DemoDataSeeder.Doctor, departmentId = CollectionPoint, profileIds = new[] { "PROF_BIOCHEM_BASE" } }));
        var barcode = S(order["samples"]![0]!["barcode"]);
        await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/samples/{barcode}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
        return barcode;
    }

    private async Task<JsonNode> ManifestAsync(string barcode, double temperatureDispatch = 4.0) =>
        await Json(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync($"{Base}/logistics/manifests", new
        {
            originDepartmentId = CollectionPoint, destinationDepartmentId = Dept, courierName = "Кур'єр", temperatureDispatch, barcodes = new[] { barcode }
        }));

    private async Task LinkContainerAsync(string manifestId, double? min, double? max)
    {
        await _f.Db(async db =>
        {
            var type = new LabTransportContainerType { Code = "RT-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(), Name = "Термобокс кімнатний", Capacity = 10, TempMinC = min, TempMaxC = max };
            db.ContainerTypes.Add(type);
            db.TransportContainers.Add(new LabTransportContainer
            {
                Barcode = "TC" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), TypeId = type.Id, Status = "SEALED", OriginDepartmentId = CollectionPoint, DestinationDepartmentId = Dept, ManifestId = manifestId
            });
            return await db.SaveChangesAsync();
        });
    }

    [Fact]
    public async Task Manifest_regime_comes_from_the_tenant_cold_chain_or_the_container_type_and_receive_checks_it()
    {
        var plain = await ManifestAsync(await CollectedTubeAsync());
        Assert.Equal(2.0, D(plain["tempMinC"]));
        Assert.Equal(8.0, D(plain["tempMaxC"]));
        Assert.Equal("2…8 °C", S(plain["temperatureRegime"]));

        var room = await ManifestAsync(await CollectedTubeAsync(), 20.0);
        var roomId = S(room["id"]);
        await LinkContainerAsync(roomId, 15, 25);
        var typed = await Json(await Admin.GetAsync($"{Base}/logistics/manifests/{roomId}"));
        Assert.Equal("15…25 °C", S(typed["temperatureRegime"]));
        Assert.Contains((await Json(await Admin.GetAsync($"{Base}/logistics/manifests"))).AsArray(), m => S(m!["id"]) == roomId && D(m["tempMinC"]) == 15 && D(m["tempMaxC"]) == 25);
        Assert.Contains((await Json(await Admin.GetAsync($"{Base}/logistics/manifests"))).AsArray(), m => S(m!["id"]) == S(plain["id"]) && S(m["temperatureRegime"]) == "2…8 °C");

        var untyped = await ManifestAsync(await CollectedTubeAsync());
        await LinkContainerAsync(S(untyped["id"]), 15, null);
        Assert.Equal("2…8 °C", S((await Json(await Admin.GetAsync($"{Base}/logistics/manifests/{S(untyped["id"])}")))["temperatureRegime"]));

        await Problem(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/logistics/manifests/{roomId}/receive", new { temperatureReceipt = 21.0 }), HttpStatusCode.Forbidden);
        var received = await Json(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Base}/logistics/manifests/{roomId}/receive", new { temperatureReceipt = 21.0, notes = "Термобокс цілий" }));
        Assert.False(received["isColdChainViolated"]!.GetValue<bool>());
        Assert.Equal("RECEIVED", S(received["status"]));
        Assert.Equal("15…25 °C", S(received["temperatureRegime"]));
        Assert.Contains("Термобокс цілий", S(received["notes"]));
        Assert.All(received["items"]!.AsArray(), i => Assert.Equal("RECEIVED", S(i!["status"])));

        var roomCold = await ManifestAsync(await CollectedTubeAsync(), 20.0);
        await LinkContainerAsync(S(roomCold["id"]), 15, 25);
        var violated = await Json(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Base}/logistics/manifests/{S(roomCold["id"])}/receive", new { temperatureReceipt = 5.0 }));
        Assert.True(violated["isColdChainViolated"]!.GetValue<bool>());
        Assert.Contains("норма 15..25°C", S(violated["notes"]));

        var plainReceived = await Json(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Base}/logistics/manifests/{S(plain["id"])}/receive", new { temperatureReceipt = 21.0 }));
        Assert.True(plainReceived["isColdChainViolated"]!.GetValue<bool>());
        Assert.Contains("норма 2..8°C", S(plainReceived["notes"]));
    }

    [Fact]
    public async Task Regime_follows_each_tenant_settings_and_receive_reports_missing_tubes()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Json(await adminB.PutAsJsonAsync($"{Base}/settings/lab", new { coldChainMinC = 15.0, coldChainMaxC = 25.0 }));

        var tube1 = await CollectedTubeAsync();
        var tube2 = await CollectedTubeAsync();
        var m = await Json(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync($"{Base}/logistics/manifests", new
        {
            originDepartmentId = CollectionPoint, destinationDepartmentId = Dept, courierName = "Кур'єр", temperatureDispatch = 4.0, barcodes = new[] { tube1, tube2 }
        }));
        Assert.Equal("2…8 °C", S(m["temperatureRegime"]));
        await Problem(await adminB.GetAsync($"{Base}/logistics/manifests/{S(m["id"])}"), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{Base}/logistics/manifests/{S(m["id"])}/receive", new { temperatureReceipt = 20.0 }), HttpStatusCode.NotFound);
        Assert.Empty((await Json(await adminB.GetAsync($"{Base}/logistics/manifests"))).AsArray());

        var received = await Json(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Base}/logistics/manifests/{S(m["id"])}/receive", new { temperatureReceipt = 5.0, receivedBarcodes = new[] { tube1 } }));
        Assert.False(received["isColdChainViolated"]!.GetValue<bool>());
        Assert.Equal("RECEIVED", S(received["items"]!.AsArray().Single(i => S(i!["barcode"]) == tube1)!["status"]));
        Assert.Equal("MISSING", S(received["items"]!.AsArray().Single(i => S(i!["barcode"]) == tube2)!["status"]));
        Assert.Equal("RECEIVED", S((await Json(await Admin.GetAsync($"{Base}/samples/{tube1}")))["status"]));
        Assert.Equal("IN_TRANSIT", S((await Json(await Admin.GetAsync($"{Base}/samples/{tube2}")))["status"]));
        Assert.Equal(15.0, (await Json(await adminB.GetAsync($"{Base}/settings/lab")))["coldChainMinC"]!.GetValue<double>());
        Assert.Equal(2.0, (await Json(await Admin.GetAsync($"{Base}/settings/lab")))["coldChainMinC"]!.GetValue<double>());
        Assert.Equal(0, await _f.Db(db => db.Logistics.AsNoTracking().CountAsync(), tenantB.TenantId));
    }

    [Fact]
    public async Task Collected_samples_carry_the_order_number_patient_and_cito_for_the_manifest_form()
    {
        var tube = await CollectedTubeAsync();
        var list = await Json(await Admin.GetAsync($"{Base}/samples?status=COLLECTED&barcode={tube}"));
        var row = list["items"]!.AsArray().Single(s => S(s!["barcode"]) == tube)!;
        Assert.False(string.IsNullOrWhiteSpace(S(row["orderNumber"])));
        Assert.StartsWith("Маршрутна", S(row["patientName"]));
        Assert.False(row["isUrgentCito"]!.GetValue<bool>());
        Assert.False(string.IsNullOrWhiteSpace(S(row["tubeTypeName"])));
    }
}
