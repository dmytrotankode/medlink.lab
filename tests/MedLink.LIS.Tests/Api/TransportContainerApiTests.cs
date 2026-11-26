using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class TransportContainerApiTests
{
    private const string Lab = "/api/v1/lab";
    private const string Base = "/api/v1/lab/logistics";
    private readonly LisApiFactory _f;
    public TransportContainerApiTests(LisApiFactory f) => _f = f;

    private string CollectionPoint => _f.DivisionId(DemoDataSeeder.CollectionPointCode);
    private string Dept => _f.DivisionId(DemoDataSeeder.DeptCode);
    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static string Tag() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task AssertProblem(HttpResponseMessage r, HttpStatusCode status, string? contains = null)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        if (contains != null) Assert.Contains(contains, JsonNode.Parse(text)!["detail"]!.GetValue<string>());
    }

    private static string[] Strings(JsonNode? arr) => arr!.AsArray().Select(x => x!.GetValue<string>()).ToArray();

    private async Task<JsonNode> OrderAsync(string departmentId)
    {
        var patient = await Json(await _f.As(DemoDataSeeder.Admin).PostAsJsonAsync($"{Lab}/patients", new { lastName = "Контейнерна", firstName = "Ірина " + Tag(), birthDate = "1982-04-05", gender = "F" }));
        return await Json(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Lab}/orders",
            new { patientId = S(patient["id"]), doctorId = DemoDataSeeder.Doctor, departmentId, profileIds = new[] { "PROF_BIOCHEM_BASE" } }));
    }

    private async Task<string> CollectedTubeAsync(string? departmentId = null)
    {
        var order = await OrderAsync(departmentId ?? CollectionPoint);
        var barcode = S(order["samples"]![0]!["barcode"]);
        await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Lab}/samples/{barcode}/collect",
            new { checklist = new { idVerified = true, fasting = true, orderOfDraw = true, mixing = true }, volumeMl = 4.0 }));
        return barcode;
    }

    private async Task<string> TypeAsync(int capacity = 24, double? min = 2.0, double? max = 8.0, bool reusable = true, HttpClient? admin = null)
    {
        var t = await Json(await (admin ?? _f.As(DemoDataSeeder.Admin)).PostAsJsonAsync($"{Base}/container-types", new { code = "TB-" + Tag(), name = "Термобокс " + capacity, capacity, tempMinC = min, tempMaxC = max, isReusable = reusable }));
        return S(t["id"]);
    }

    private HttpClient? _courier;
    private async Task<HttpClient> CourierAsync() => _courier ??= await _f.AsNewEmployeeAsync(LabRoles.Courier);

    private async Task<JsonNode> NewContainerAsync(string? typeId = null) =>
        await Json(await (await CourierAsync()).PostAsJsonAsync($"{Base}/containers", new { typeId = typeId ?? await TypeAsync(), originDepartmentId = CollectionPoint, destinationDepartmentId = Dept }));

    private async Task<string> SampleStatusAsync(string barcode) => S((await Json(await _f.As(DemoDataSeeder.Admin).GetAsync($"{Lab}/samples/{barcode}")))["status"]);

    [Fact]
    public async Task Full_cycle_pack_seal_creates_a_manifest_dispatch_whole_receipt_with_missing_extra_and_damaged_then_return()
    {
        var courier = await CourierAsync();
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var admin = _f.As(DemoDataSeeder.Admin);
        var a = await CollectedTubeAsync(); var b = await CollectedTubeAsync(); var c = await CollectedTubeAsync();

        var created = await NewContainerAsync();
        Assert.Matches(@"^TC\d{8}$", S(created["barcode"]));
        Assert.Equal("FREE", S(created["status"]));
        Assert.Equal(24, created["capacity"]!.GetValue<int>());
        var id = S(created["id"]);

        var p1 = await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/pack", new { barcode = a }));
        Assert.Equal("PACKING", S(p1["status"]));
        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/pack", new { barcode = b }));
        var p3 = await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/pack", new { barcode = c, position = 10 }));
        Assert.Equal(3, p3["itemsCount"]!.GetValue<int>());
        Assert.Equal(21, p3["freeSlots"]!.GetValue<int>());
        Assert.Equal(new[] { 1, 2, 10 }, p3["items"]!.AsArray().Select(i => i!["position"]!.GetValue<int>()).ToArray());

        var unpacked = await Json(await nurse.DeleteAsync($"{Base}/containers/{id}/items/{b}"));
        Assert.Equal(2, unpacked["itemsCount"]!.GetValue<int>());
        var repacked = await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/pack", new { barcode = b }));
        Assert.Equal(2, repacked["items"]!.AsArray().Single(i => S(i!["barcode"]) == b)!["position"]!.GetValue<int>());

        var sealedC = await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/seal", new { temperatureSeal = 4.5 }));
        Assert.Equal("SEALED", S(sealedC["status"]));
        Assert.Equal(4.5, sealedC["temperatureSeal"]!.GetValue<double>());
        Assert.False(sealedC["isColdChainViolated"]!.GetValue<bool>());
        var manifestId = S(sealedC["manifestId"]);
        Assert.False(string.IsNullOrWhiteSpace(S(sealedC["manifestNumber"])));
        var manifest = await Json(await admin.GetAsync($"{Base}/manifests/{manifestId}"));
        Assert.Equal("CREATED", S(manifest["status"]));
        Assert.Equal(new[] { a, b, c }.OrderBy(x => x), manifest["items"]!.AsArray().Select(i => S(i!["barcode"])).OrderBy(x => x));
        Assert.Equal("2…8 °C", S(manifest["temperatureRegime"]));
        Assert.Equal("COLLECTED", await SampleStatusAsync(a));
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/pack", new { barcode = await CollectedTubeAsync() }), HttpStatusCode.Conflict);
        await AssertProblem(await nurse.DeleteAsync($"{Base}/containers/{id}/items/{a}"), HttpStatusCode.Conflict);

        var sent = await Json(await courier.PostAsJsonAsync($"{Base}/containers/{id}/dispatch", new { courierName = "Ткаченко А.М.", courierPhone = "+380671000005" }));
        Assert.Equal("IN_TRANSIT", S(sent["status"]));
        var dispatched = await Json(await admin.GetAsync($"{Base}/manifests/{manifestId}"));
        Assert.Equal("DISPATCHED", S(dispatched["status"]));
        Assert.Equal("Ткаченко А.М.", S(dispatched["courierName"]));
        Assert.Equal("IN_TRANSIT", await SampleStatusAsync(a));

        var lookup = await Json(await tech.GetAsync($"{Base}/containers/by-barcode/{S(created["barcode"]).ToLowerInvariant()}"));
        Assert.Equal(id, S(lookup["id"]));
        Assert.Equal(3, lookup["items"]!.AsArray().Count);

        var received = await Json(await tech.PostAsJsonAsync($"{Base}/containers/{id}/receive",
            new { temperatureReceipt = 5.0, scannedBarcodes = new[] { a, b, "99999999" }, damagedBarcodes = new[] { b }, notes = "Пакет мокрий" }));
        Assert.Equal("RECEIVED", S(received["status"]));
        Assert.True(received["hasDiscrepancies"]!.GetValue<bool>());
        Assert.Equal(new[] { c }, Strings(received["discrepancies"]!["missing"]));
        Assert.Equal(new[] { b }, Strings(received["discrepancies"]!["damaged"]));
        Assert.Equal(new[] { "99999999" }, Strings(received["discrepancies"]!["extra"]));
        Assert.Equal(1, received["missingCount"]!.GetValue<int>());
        Assert.Equal(1, received["damagedCount"]!.GetValue<int>());
        Assert.Equal(1, received["extraCount"]!.GetValue<int>());
        Assert.False(received["isColdChainViolated"]!.GetValue<bool>());
        Assert.Contains("Пакет мокрий", S(received["notes"]));
        Assert.Contains("Розбіжності при прийомі", S(received["notes"]));
        string ItemStatus(string bc) => S(received["items"]!.AsArray().Single(i => S(i!["barcode"]) == bc)!["status"]);
        Assert.Equal("RECEIVED", ItemStatus(a)); Assert.Equal("DAMAGED", ItemStatus(b)); Assert.Equal("MISSING", ItemStatus(c));
        Assert.Equal("RECEIVED", await SampleStatusAsync(a));
        Assert.Equal("IN_TRANSIT", await SampleStatusAsync(c));

        var damagedSample = await Json(await admin.GetAsync($"{Lab}/samples/{b}"));
        Assert.Equal("REJECTED", S(damagedSample["status"]));
        Assert.Equal("Пошкоджено під час транспортування", S(damagedSample["rejectReason"]));
        var order = await Json(await admin.GetAsync($"{Lab}/orders/{S(damagedSample["orderId"])}"));
        var damagedTests = order["tests"]!.AsArray().Where(t => S(t!["sampleId"]) == S(damagedSample["id"])).ToList();
        Assert.NotEmpty(damagedTests);
        Assert.All(damagedTests, t => Assert.Equal("REJECTED", S(t!["status"])));

        var mf = await Json(await admin.GetAsync($"{Base}/manifests/{manifestId}"));
        Assert.Equal("RECEIVED", S(mf["status"]));
        Assert.Equal("MISSING", S(mf["items"]!.AsArray().Single(i => S(i!["barcode"]) == c)!["status"]));
        Assert.Equal("DAMAGED", S(mf["items"]!.AsArray().Single(i => S(i!["barcode"]) == b)!["status"]));
        Assert.Equal("RECEIVED", S(mf["items"]!.AsArray().Single(i => S(i!["barcode"]) == a)!["status"]));

        var returned = await Json(await tech.PostAsJsonAsync($"{Base}/containers/{id}/return", new { notes = "Здано на мийку" }));
        Assert.Equal("RETURNED", S(returned["status"]));
        Assert.NotNull(returned["returnedAt"]);

        var events = await Json(await admin.GetAsync($"{Base}/containers/{id}/events"));
        var types = events.AsArray().Select(e => S(e!["eventType"])).ToList();
        Assert.Equal("CREATED", types.First());
        Assert.Equal("RETURNED", types.Last());
        foreach (var t in new[] { "PACKED", "UNPACKED", "SEALED", "DISPATCHED", "RECEIVED" }) Assert.Contains(t, types);
        Assert.Equal(4.5, events.AsArray().Single(e => S(e!["eventType"]) == "SEALED")!["temperature"]!.GetValue<double>());
        var audit = (await Json(await admin.GetAsync($"{Lab}/audit?entity=lab_transport_container&entityId={id}"))).ToJsonString();
        foreach (var action in new[] { "CREATE", "PACK", "UNPACK", "SEAL", "DISPATCH", "RECEIVE", "RETURN" }) Assert.Contains(action, audit);
    }

    [Fact]
    public async Task Pack_rejects_duplicate_other_container_other_department_uncollected_and_overflow()
    {
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var x = await CollectedTubeAsync();
        var container = await NewContainerAsync();
        var id = S(container["id"]);
        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/pack", new { barcode = x }));

        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/pack", new { barcode = x }), HttpStatusCode.Conflict, "уже лежить");
        var second = await NewContainerAsync();
        var secondId = S(second["id"]);
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{secondId}/pack", new { barcode = x }), HttpStatusCode.Conflict, S(container["barcode"]));

        var foreign = await CollectedTubeAsync(Dept);
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{secondId}/pack", new { barcode = foreign }), HttpStatusCode.Conflict, "іншому пункту");

        var fresh = await OrderAsync(CollectionPoint);
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{secondId}/pack", new { barcode = S(fresh["samples"]![0]!["barcode"]) }), HttpStatusCode.Conflict, "ще не забрана");
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{secondId}/pack", new { barcode = "00000000" }), HttpStatusCode.NotFound);
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{secondId}/pack", new { barcode = "" }), HttpStatusCode.BadRequest);

        var drafted = await CollectedTubeAsync();
        await Json(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync($"{Base}/manifests", new { originDepartmentId = CollectionPoint, destinationDepartmentId = Dept, courierName = "Кур'єр", temperatureDispatch = 4.0, barcodes = new[] { drafted }, dispatchNow = false }));
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{secondId}/pack", new { barcode = drafted }), HttpStatusCode.Conflict, "чернетку маніфесту");

        var tinyId = S((await NewContainerAsync(await TypeAsync(2)))["id"]);
        var t1 = await CollectedTubeAsync(); var t2 = await CollectedTubeAsync(); var t3 = await CollectedTubeAsync();
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{tinyId}/pack", new { barcode = t1, position = 3 }), HttpStatusCode.BadRequest);
        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{tinyId}/pack", new { barcode = t1, position = 2 }));
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{tinyId}/pack", new { barcode = t2, position = 2 }), HttpStatusCode.Conflict, "зайняте");
        var full = await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{tinyId}/pack", new { barcode = t2 }));
        Assert.Equal(1, full["items"]!.AsArray().Single(i => S(i!["barcode"]) == t2)!["position"]!.GetValue<int>());
        Assert.Equal(0, full["freeSlots"]!.GetValue<int>());
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{tinyId}/pack", new { barcode = t3 }), HttpStatusCode.Conflict, "заповнений");
        Assert.DoesNotContain(full["allowedActions"]!.AsArray(), a => S(a!["action"]) == "DELETE");

        await AssertProblem(await nurse.DeleteAsync($"{Base}/containers/{tinyId}"), HttpStatusCode.Conflict);
        var empty = await NewContainerAsync();
        Assert.DoesNotContain(empty["allowedActions"]!.AsArray(), a => S(a!["action"]) == "SEAL");
        Assert.Equal(HttpStatusCode.NoContent, (await nurse.DeleteAsync($"{Base}/containers/{S(empty["id"])}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await nurse.GetAsync($"{Base}/containers/{S(empty["id"])}")).StatusCode);
    }

    [Fact]
    public async Task Receive_and_dispatch_require_a_sealed_container_and_states_are_enforced()
    {
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var container = await NewContainerAsync();
        var id = S(container["id"]);

        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/seal", new { temperatureSeal = 5.0 }), HttpStatusCode.Conflict);
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/dispatch", new { }), HttpStatusCode.Conflict);
        await AssertProblem(await tech.PostAsJsonAsync($"{Base}/containers/{id}/receive", new { temperatureReceipt = 5.0, scannedBarcodes = Array.Empty<string>() }), HttpStatusCode.Conflict);

        var x = await CollectedTubeAsync();
        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/pack", new { barcode = x }));
        await AssertProblem(await tech.PostAsJsonAsync($"{Base}/containers/{id}/receive", new { temperatureReceipt = 5.0, scannedBarcodes = new[] { x } }), HttpStatusCode.Conflict);
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/dispatch", new { }), HttpStatusCode.Conflict);
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/seal", new { }), HttpStatusCode.BadRequest);

        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/seal", new { temperatureSeal = 5.0 }));
        await AssertProblem(await tech.PostAsJsonAsync($"{Base}/containers/{id}/receive", new { temperatureReceipt = 5.0, scannedBarcodes = new[] { x } }), HttpStatusCode.Conflict);
        await AssertProblem(await tech.PostAsJsonAsync($"{Base}/containers/{id}/return", new { }), HttpStatusCode.Conflict);

        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/dispatch", new { }));
        await AssertProblem(await tech.PostAsJsonAsync($"{Base}/containers/{id}/receive", new { scannedBarcodes = new[] { x } }), HttpStatusCode.BadRequest);
        var ok = await Json(await tech.PostAsJsonAsync($"{Base}/containers/{id}/receive", new { temperatureReceipt = 5.0, scannedBarcodes = new[] { x } }));
        Assert.False(ok["hasDiscrepancies"]!.GetValue<bool>());
        Assert.Equal("RECEIVED", await SampleStatusAsync(x));
        await AssertProblem(await tech.PostAsJsonAsync($"{Base}/containers/{id}/receive", new { temperatureReceipt = 5.0, scannedBarcodes = new[] { x } }), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Cold_chain_violation_by_seal_receipt_and_the_type_regime()
    {
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);

        var hotId = S((await NewContainerAsync())["id"]);
        var h = await CollectedTubeAsync();
        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{hotId}/pack", new { barcode = h }));
        var sealedHot = await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{hotId}/seal", new { temperatureSeal = 12.0 }));
        Assert.True(sealedHot["isColdChainViolated"]!.GetValue<bool>());
        Assert.Contains("поза режимом 2..8°C", S(sealedHot["notes"]));
        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{hotId}/dispatch", new { }));
        var recvHot = await Json(await tech.PostAsJsonAsync($"{Base}/containers/{hotId}/receive", new { temperatureReceipt = 5.0, scannedBarcodes = new[] { h } }));
        Assert.True(recvHot["isColdChainViolated"]!.GetValue<bool>());
        Assert.Equal("RECEIVED", await SampleStatusAsync(h));
        Assert.Contains("холодового ланцюга", S(recvHot["notes"]));

        var warmId = S((await NewContainerAsync(await TypeAsync(6, null, null)))["id"]);
        var w = await CollectedTubeAsync();
        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{warmId}/pack", new { barcode = w }));
        Assert.False((await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{warmId}/seal", new { temperatureSeal = 5.0 })))["isColdChainViolated"]!.GetValue<bool>());
        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{warmId}/dispatch", new { }));
        Assert.True((await Json(await tech.PostAsJsonAsync($"{Base}/containers/{warmId}/receive", new { temperatureReceipt = 11.0, scannedBarcodes = new[] { w } })))["isColdChainViolated"]!.GetValue<bool>());

        var ambId = S((await NewContainerAsync(await TypeAsync(6, 15.0, 25.0, reusable: false)))["id"]);
        var a = await CollectedTubeAsync();
        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{ambId}/pack", new { barcode = a }));
        var sealedAmb = await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{ambId}/seal", new { temperatureSeal = 20.0 }));
        Assert.False(sealedAmb["isColdChainViolated"]!.GetValue<bool>());
        Assert.Equal("15…25 °C", S((await Json(await _f.As(DemoDataSeeder.Admin).GetAsync($"{Base}/manifests/{S(sealedAmb["manifestId"])}")))["temperatureRegime"]));
        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{ambId}/dispatch", new { }));
        var recvAmb = await Json(await tech.PostAsJsonAsync($"{Base}/containers/{ambId}/receive", new { temperatureReceipt = 5.0, scannedBarcodes = new[] { a } }));
        Assert.True(recvAmb["isColdChainViolated"]!.GetValue<bool>());
        Assert.DoesNotContain(recvAmb["allowedActions"]!.AsArray(), x => S(x!["action"]) == "RETURN");
        await AssertProblem(await tech.PostAsJsonAsync($"{Base}/containers/{ambId}/return", new { }), HttpStatusCode.Conflict, "одноразовий");
    }

    [Fact]
    public async Task Types_are_admin_only_validated_and_a_used_type_is_archived_instead_of_deleted()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var code = "ROLE-" + Tag();
        var typeBody = new { code, name = "Тест ролей", capacity = 4, isReusable = true };
        foreach (var denied in new[] { _f.As(DemoDataSeeder.Technician), await CourierAsync(), _f.As(DemoDataSeeder.Doctor), _f.As(DemoDataSeeder.Nurse), _f.As(DemoDataSeeder.Registrar) })
            await AssertProblem(await denied.PostAsJsonAsync($"{Base}/container-types", typeBody), HttpStatusCode.Forbidden);
        var createdType = await Json(await admin.PostAsJsonAsync($"{Base}/container-types", typeBody));
        var typeId = S(createdType["id"]);
        Assert.Equal(code, S(createdType["code"]));
        await AssertProblem(await admin.PostAsJsonAsync($"{Base}/container-types", typeBody), HttpStatusCode.Conflict);
        await AssertProblem(await admin.PostAsJsonAsync($"{Base}/container-types", new { code = "BAD-" + Tag(), name = "Без місць", capacity = 0 }), HttpStatusCode.BadRequest);
        await AssertProblem(await admin.PostAsJsonAsync($"{Base}/container-types", new { code = "BAD-" + Tag(), name = "Режим", capacity = 3, tempMinC = 9.0, tempMaxC = 3.0 }), HttpStatusCode.BadRequest);
        await AssertProblem(await admin.PostAsJsonAsync($"{Base}/container-types", new { code = "BAD-" + Tag(), name = "Пів режиму", capacity = 3, tempMinC = 9.0 }), HttpStatusCode.BadRequest);
        await AssertProblem(await _f.As(DemoDataSeeder.Technician).PutAsJsonAsync($"{Base}/container-types/{typeId}", new { name = "x" }), HttpStatusCode.Forbidden);
        await AssertProblem(await _f.As(DemoDataSeeder.Technician).DeleteAsync($"{Base}/container-types/{typeId}"), HttpStatusCode.Forbidden);

        var x = await CollectedTubeAsync();
        var used = S((await NewContainerAsync(typeId))["id"]);
        await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/containers/{used}/pack", new { barcode = x, position = 3 }));
        await AssertProblem(await admin.PutAsJsonAsync($"{Base}/container-types/{typeId}", new { capacity = 2 }), HttpStatusCode.Conflict, "зайнято місце 3");
        var edited = await Json(await admin.PutAsJsonAsync($"{Base}/container-types/{typeId}", new { name = "Тест ролей (змінено)", capacity = 8, tempMinC = 15.0, tempMaxC = 25.0 }));
        Assert.Equal(8, edited["capacity"]!.GetValue<int>());
        Assert.Equal(15.0, edited["tempMinC"]!.GetValue<double>());

        var archived = await Json(await admin.DeleteAsync($"{Base}/container-types/{typeId}"));
        Assert.False(archived["deleted"]!.GetValue<bool>());
        Assert.True(archived["deactivated"]!.GetValue<bool>());
        Assert.Equal(1, archived["dependencies"]!.GetValue<int>());
        string[] TypeCodes(JsonNode list) => list.AsArray().Select(t => S(t!["code"])).ToArray();
        Assert.DoesNotContain(code, TypeCodes(await Json(await _f.As(DemoDataSeeder.Courier).GetAsync($"{Base}/container-types"))));
        Assert.Contains(code, TypeCodes(await Json(await _f.As(DemoDataSeeder.Courier).GetAsync($"{Base}/container-types?includeInactive=true"))));
        await AssertProblem(await (await CourierAsync()).PostAsJsonAsync($"{Base}/containers", new { typeId, originDepartmentId = CollectionPoint, destinationDepartmentId = Dept }), HttpStatusCode.BadRequest);
        Assert.Equal("PACKING", S((await Json(await admin.GetAsync($"{Base}/containers/{used}")))["status"]));

        var spare = await TypeAsync(3);
        var deleted = await Json(await admin.DeleteAsync($"{Base}/container-types/{spare}"));
        Assert.True(deleted["deleted"]!.GetValue<bool>());
        Assert.DoesNotContain(spare, (await Json(await admin.GetAsync($"{Base}/container-types?includeInactive=true"))).AsArray().Select(t => S(t!["id"])));
        var audit = (await Json(await admin.GetAsync($"{Lab}/audit?entity=lab_transport_container_type"))).ToJsonString();
        Assert.Contains("SOFT_DELETE", audit);
    }

    [Fact]
    public async Task Container_rights_follow_the_roles_and_the_lab_doctor_only_views()
    {
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var registrar = _f.As(DemoDataSeeder.Registrar);
        var courier = await CourierAsync();
        var tech = _f.As(DemoDataSeeder.Technician);
        var typeId = await TypeAsync();
        var body = new { typeId, originDepartmentId = CollectionPoint, destinationDepartmentId = Dept };

        await Json(await doctor.GetAsync($"{Base}/containers"));
        await Json(await doctor.GetAsync($"{Base}/container-types"));
        await AssertProblem(await doctor.PostAsJsonAsync($"{Base}/containers", body), HttpStatusCode.Forbidden);
        await AssertProblem(await courier.PostAsJsonAsync($"{Base}/containers", new { typeId, originDepartmentId = Dept, destinationDepartmentId = Dept }), HttpStatusCode.BadRequest);
        var container = await Json(await registrar.PostAsJsonAsync($"{Base}/containers", body));
        var id = S(container["id"]);
        var x = await CollectedTubeAsync();
        await AssertProblem(await doctor.PostAsJsonAsync($"{Base}/containers/{id}/pack", new { barcode = x }), HttpStatusCode.Forbidden);
        await Json(await registrar.PostAsJsonAsync($"{Base}/containers/{id}/pack", new { barcode = x }));
        await AssertProblem(await doctor.DeleteAsync($"{Base}/containers/{id}/items/{x}"), HttpStatusCode.Forbidden);
        await AssertProblem(await doctor.PostAsJsonAsync($"{Base}/containers/{id}/seal", new { temperatureSeal = 6.0 }), HttpStatusCode.Forbidden);
        await Json(await registrar.PostAsJsonAsync($"{Base}/containers/{id}/seal", new { temperatureSeal = 6.0 }));
        await AssertProblem(await doctor.PostAsJsonAsync($"{Base}/containers/{id}/dispatch", new { }), HttpStatusCode.Forbidden);
        await Json(await courier.PostAsJsonAsync($"{Base}/containers/{id}/dispatch", new { courierName = "Ткаченко А.М." }));

        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/receive", new { temperatureReceipt = 6.0, scannedBarcodes = new[] { x } }), HttpStatusCode.Forbidden);
        await AssertProblem(await doctor.PostAsJsonAsync($"{Base}/containers/{id}/receive", new { temperatureReceipt = 6.0, scannedBarcodes = new[] { x } }), HttpStatusCode.Forbidden);
        await AssertProblem(await courier.PostAsJsonAsync($"{Base}/containers/{id}/lost", new { reason = "Не знайдено" }), HttpStatusCode.Forbidden);
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/lost", new { reason = "Не знайдено" }), HttpStatusCode.Forbidden);
        await AssertProblem(await registrar.PostAsJsonAsync($"{Base}/containers/{id}/receive", new { temperatureReceipt = 6.0, scannedBarcodes = new[] { x } }), HttpStatusCode.Forbidden);
        var done = await Json(await tech.PostAsJsonAsync($"{Base}/containers/{id}/receive", new { temperatureReceipt = 6.0, scannedBarcodes = new[] { x } }));
        Assert.Equal("RECEIVED", S(done["status"]));
        Assert.Contains(done["allowedActions"]!.AsArray(), a => S(a!["action"]) == "RETURN");
        await AssertProblem(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/return", new { }), HttpStatusCode.Forbidden);
        var nurseView = await Json(await nurse.GetAsync($"{Base}/containers/{id}"));
        Assert.DoesNotContain(nurseView["allowedActions"]!.AsArray(), a => S(a!["action"]) == "RETURN");
        Assert.Equal("RETURNED", S((await Json(await courier.PostAsJsonAsync($"{Base}/containers/{id}/return", new { })))["status"]));
    }

    [Fact]
    public async Task Journal_filters_search_by_tube_barcode_and_lost_container()
    {
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var container = await NewContainerAsync(await TypeAsync(12));
        var id = S(container["id"]);
        var barcode = S(container["barcode"]);
        var x = await CollectedTubeAsync();
        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/pack", new { barcode = x }));

        Assert.Single((await Json(await tech.GetAsync($"{Base}/containers?search={barcode}"))).AsArray());
        Assert.Equal(id, S((await Json(await tech.GetAsync($"{Base}/containers?search={x}")))[0]!["id"]));
        Assert.Contains(id, (await Json(await tech.GetAsync($"{Base}/containers?status=packing"))).AsArray().Select(c => S(c!["id"])));
        Assert.DoesNotContain(id, (await Json(await tech.GetAsync($"{Base}/containers?status=SEALED"))).AsArray().Select(c => S(c!["id"])));
        Assert.Contains(id, (await Json(await tech.GetAsync($"{Base}/containers?originDepartmentId={CollectionPoint}&destinationDepartmentId={Dept}&typeId={S(container["typeId"])}"))).AsArray().Select(c => S(c!["id"])));
        Assert.Empty((await Json(await tech.GetAsync($"{Base}/containers?originDepartmentId={Dept}&search={barcode}"))).AsArray());
        Assert.Empty((await Json(await tech.GetAsync($"{Base}/containers?search=TC00000000x"))).AsArray());
        await AssertProblem(await tech.GetAsync($"{Base}/containers/by-barcode/TC99999999"), HttpStatusCode.NotFound);
        await AssertProblem(await tech.GetAsync($"{Base}/containers/00000000-0000-0000-0000-00000000dead/events"), HttpStatusCode.NotFound);

        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/seal", new { temperatureSeal = 5.0 }));
        await Json(await nurse.PostAsJsonAsync($"{Base}/containers/{id}/dispatch", new { }));
        await AssertProblem(await tech.PostAsJsonAsync($"{Base}/containers/{id}/lost", new { reason = "" }), HttpStatusCode.BadRequest);
        var lost = await Json(await tech.PostAsJsonAsync($"{Base}/containers/{id}/lost", new { reason = "Не доставлено кур'єром" }));
        Assert.Equal("LOST", S(lost["status"]));
        Assert.Contains("Втрачено: Не доставлено кур'єром", S(lost["notes"]));
        await AssertProblem(await tech.PostAsJsonAsync($"{Base}/containers/{id}/receive", new { temperatureReceipt = 5.0, scannedBarcodes = new[] { x } }), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Containers_and_types_stay_in_their_tenant_with_their_own_barcode_counter()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var typeA = await TypeAsync();
        var codeA = S((await Json(await _f.As(DemoDataSeeder.Admin).GetAsync($"{Base}/container-types?includeInactive=true"))).AsArray().Single(t => S(t!["id"]) == typeA)!["code"]);
        var containerA = await NewContainerAsync(typeA);
        var idA = S(containerA["id"]);
        var x = await CollectedTubeAsync();
        await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/containers/{idA}/pack", new { barcode = x }));

        Assert.Empty((await Json(await adminB.GetAsync($"{Base}/containers"))).AsArray());
        Assert.DoesNotContain(typeA, (await Json(await adminB.GetAsync($"{Base}/container-types?includeInactive=true"))).AsArray().Select(t => S(t!["id"])));
        await AssertProblem(await adminB.GetAsync($"{Base}/containers/{idA}"), HttpStatusCode.NotFound);
        await AssertProblem(await adminB.GetAsync($"{Base}/containers/by-barcode/{S(containerA["barcode"])}"), HttpStatusCode.NotFound);
        await AssertProblem(await adminB.GetAsync($"{Base}/containers/{idA}/events"), HttpStatusCode.NotFound);
        await AssertProblem(await adminB.PostAsJsonAsync($"{Base}/containers/{idA}/pack", new { barcode = x }), HttpStatusCode.NotFound);
        await AssertProblem(await adminB.DeleteAsync($"{Base}/containers/{idA}/items/{x}"), HttpStatusCode.NotFound);
        await AssertProblem(await adminB.PutAsJsonAsync($"{Base}/container-types/{typeA}", new { name = "чужий" }), HttpStatusCode.NotFound);
        await AssertProblem(await adminB.DeleteAsync($"{Base}/container-types/{typeA}"), HttpStatusCode.NotFound);
        await AssertProblem(await adminB.PostAsJsonAsync($"{Base}/containers", new { typeId = typeA, originDepartmentId = tenantB.DepartmentId, destinationDepartmentId = tenantB.DepartmentId }), HttpStatusCode.BadRequest);

        var typeB = S((await Json(await adminB.PostAsJsonAsync($"{Base}/container-types", new { code = codeA, name = "Тип B", capacity = 4 })))["id"]);
        await AssertProblem(await adminB.PostAsJsonAsync($"{Base}/containers", new { typeId = typeB, originDepartmentId = tenantB.DepartmentId, destinationDepartmentId = Dept }), HttpStatusCode.BadRequest);
        var labB = await _f.Db(async db =>
        {
            var d = new MedLink.LIS.Api.Data.Entities.TnDivision { Code = "LAB2", Name = "Лабораторія B-2", Type = "LABORATORY", DepartmentTypeId = await db.EnumRecordIdAsync("DepartmentType", "02") };
            db.Divisions.Add(d);
            await db.SaveChangesAsync();
            return d.Id;
        }, tenantB.TenantId);
        var containerB = await Json(await adminB.PostAsJsonAsync($"{Base}/containers", new { typeId = typeB, originDepartmentId = tenantB.DepartmentId, destinationDepartmentId = labB }));
        Assert.Matches(@"^TC\d{8}$", S(containerB["barcode"]));
        await AssertProblem(await adminB.PostAsJsonAsync($"{Base}/containers/{S(containerB["id"])}/pack", new { barcode = x }), HttpStatusCode.NotFound);
        Assert.Single((await Json(await adminB.GetAsync($"{Base}/containers"))).AsArray());
        Assert.DoesNotContain(S(containerB["id"]), (await Json(await _f.As(DemoDataSeeder.Admin).GetAsync($"{Base}/containers?take=1000"))).AsArray().Select(c => S(c!["id"])));
        Assert.Equal(1, await _f.Db(db => db.TransportContainers.AsNoTracking().CountAsync(), tenantB.TenantId));
        Assert.Equal(0, await _f.Db(db => db.ContainerItems.AsNoTracking().CountAsync(), tenantB.TenantId));
        Assert.Equal(1, await _f.Db(db => db.ContainerEvents.AsNoTracking().CountAsync(), tenantB.TenantId));
    }
}
