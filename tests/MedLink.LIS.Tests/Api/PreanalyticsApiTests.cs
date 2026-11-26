using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class PreanalyticsApiTests
{
    private const string Base = "/api/v1/lab";
    private const string Settings = "/api/v1/lab/settings/lab";
    private readonly LisApiFactory _f;
    public PreanalyticsApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private string CollectionPoint => _f.DivisionId(DemoDataSeeder.CollectionPointCode);
    private string Dept => _f.DivisionId(DemoDataSeeder.DeptCode);
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode?> Code(HttpResponseMessage r, HttpStatusCode status, string? code = null)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        var json = string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
        if (code != null) Assert.Equal(code, json!["code"]?.GetValue<string>());
        return json;
    }

    private async Task WithModule(Dictionary<string, object?> extra, Func<Task> body)
    {
        var before = await Json(await Admin.GetAsync(Settings));
        var rules = new Dictionary<string, object?>(extra) { ["modules"] = new Dictionary<string, bool> { ["preanalytics"] = true } };
        await Json(await Admin.PutAsJsonAsync(Settings, rules));
        try { await body(); }
        finally
        {
            await Json(await Admin.PutAsJsonAsync(Settings, new
            {
                identificationScheme = S(before["identificationScheme"]), preprintedBarcodes = before["preprintedBarcodes"]!.GetValue<bool>(),
                acceptLongBarcodes = before["acceptLongBarcodes"]!.GetValue<bool>(), courierMaxTransitMinutes = before["courierMaxTransitMinutes"]!.GetValue<int>(),
                modules = new Dictionary<string, bool> { ["preanalytics"] = before["modulePreanalytics"]!.GetValue<bool>() }
            }));
        }
    }

    private static readonly Dictionary<string, object?> NoExtra = new();

    private async Task<JsonNode> NewOrderAsync()
    {
        var patient = await Json(await Admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Преаналітична", firstName = "Ірина " + Guid.NewGuid().ToString("N")[..4], birthDate = "1984-05-06", gender = "F" }));
        return await Json(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Base}/orders",
            new { patientId = S(patient["id"]), doctorId = DemoDataSeeder.Doctor, departmentId = CollectionPoint, profileIds = new[] { "PROF_BIOCHEM_BASE" } }));
    }

    private static string FirstBarcode(JsonNode order) => S(order["samples"]![0]!["barcode"]);

    private Task<HttpResponseMessage> Bind(string sample, string code, string employee = DemoDataSeeder.Nurse)
        => _f.As(employee).PostAsJsonAsync($"{Base}/samples/{sample}/external-barcode", new { barcode = code });

    private static string Roll() => "R" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();

    private async Task<string> CollectAsync(string barcode)
    {
        await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/samples/{barcode}/collect",
            new { checklist = new { idVerified = true, fasting = true, orderOfDraw = true, mixing = true }, volumeMl = 4.0 }));
        return barcode;
    }

    private async Task<JsonNode> NewRouteAsync(int? maxTransit = null, params (string Dept, int? Offset)[] points)
    {
        var body = new
        {
            code = "R-" + Guid.NewGuid().ToString("N")[..6], name = "Маршрут тест", courierName = "Кур'єр", maxTransitMinutes = maxTransit,
            points = points.Select(p => new { departmentId = p.Dept, plannedOffsetMinutes = p.Offset }).ToArray()
        };
        return await Json(await Admin.PostAsJsonAsync($"{Base}/logistics/routes", body));
    }

    private async Task<string> DispatchedManifestAsync(string? routeId = null, string? barcode = null)
    {
        barcode ??= await CollectAsync(FirstBarcode(await NewOrderAsync()));
        var m = await Json(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync($"{Base}/logistics/manifests", new
        {
            originDepartmentId = CollectionPoint, destinationDepartmentId = Dept, courierName = "Кур'єр", temperatureDispatch = 4.0, barcodes = new[] { barcode }
        }));
        var id = S(m["id"]);
        if (routeId != null) await Json(await Admin.PutAsJsonAsync($"{Base}/logistics/manifests/{id}/route", new { routeId }));
        return id;
    }

    [Fact]
    public async Task Module_off_answers_module_disabled_and_the_courier_transit_setting_is_validated_per_tenant()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        Assert.False((await Json(await adminB.GetAsync(Settings)))["modulePreanalytics"]!.GetValue<bool>());
        await Code(await adminB.GetAsync($"{Base}/logistics/routes"), HttpStatusCode.NotFound, "MODULE_DISABLED");
        await Code(await adminB.PostAsJsonAsync($"{Base}/samples/any/external-barcode", new { barcode = "ABCD1234" }), HttpStatusCode.NotFound, "MODULE_DISABLED");
        await Code(await adminB.GetAsync($"{Base}/logistics/rejection-stats"), HttpStatusCode.NotFound, "MODULE_DISABLED");
        await Code(await adminB.GetAsync($"{Base}/preanalytics/scan?code=ABCD1234"), HttpStatusCode.NotFound, "MODULE_DISABLED");

        await WithModule(NoExtra, async () =>
        {
            await Code(await Admin.PutAsJsonAsync(Settings, new { courierMaxTransitMinutes = 5 }), HttpStatusCode.BadRequest);
            await Code(await Admin.PutAsJsonAsync(Settings, new { courierMaxTransitMinutes = 3000 }), HttpStatusCode.BadRequest);
            Assert.Equal(90, (await Json(await Admin.PutAsJsonAsync(Settings, new { courierMaxTransitMinutes = 90 })))["courierMaxTransitMinutes"]!.GetValue<int>());
            await Code(await _f.As(DemoDataSeeder.Technician).PutAsJsonAsync(Settings, new { courierMaxTransitMinutes = 60 }), HttpStatusCode.Forbidden);
            Assert.Equal(240, (await Json(await adminB.GetAsync(Settings)))["courierMaxTransitMinutes"]!.GetValue<int>());
            await Code(await adminB.GetAsync($"{Base}/logistics/routes"), HttpStatusCode.NotFound, "MODULE_DISABLED");
        });
    }

    [Fact]
    public async Task Roll_barcode_binds_resolves_scans_is_unique_and_adds_the_tube_to_a_manifest()
    {
        await WithModule(NoExtra, async () =>
        {
            var o1 = await NewOrderAsync(); var o2 = await NewOrderAsync();
            var b1 = FirstBarcode(o1); var b2 = FirstBarcode(o2);
            var roll = Roll();

            var bound = await Json(await Bind(b1, roll));
            Assert.Equal("BOUND", S(bound["result"]));
            Assert.Equal(roll, S(bound["externalBarcode"]));
            await Json(await Bind(b1, roll));

            var sample = await Json(await Admin.GetAsync($"{Base}/samples/{roll}"));
            Assert.Equal(b1, S(sample["barcode"]));
            Assert.Equal(roll, S(sample["externalBarcode"]));
            var scan = await Json(await Admin.GetAsync($"{Base}/preanalytics/scan?code={roll}"));
            Assert.Equal("EXTERNAL", S(scan["matchedBy"]));
            Assert.Equal(b1, S(scan["barcode"]));
            Assert.Equal(S(o1["orderNumber"]), S(scan["orderNumber"]));
            Assert.Equal("INTERNAL", S((await Json(await Admin.GetAsync($"{Base}/preanalytics/scan?code={b1}")))["matchedBy"]));
            await Code(await Admin.GetAsync($"{Base}/preanalytics/scan?code=NO-SUCH-CODE"), HttpStatusCode.NotFound);
            await Code(await Admin.GetAsync($"{Base}/preanalytics/scan?code="), HttpStatusCode.BadRequest);

            await Code(await Bind(b2, roll), HttpStatusCode.Conflict, "BARCODE_IN_USE");
            await Code(await Bind(b2, b1), HttpStatusCode.Conflict, "BARCODE_IN_USE");
            await Code(await Bind(b1, "OTHER-" + Roll()), HttpStatusCode.Conflict, "EXTERNAL_BARCODE_BOUND");
            await Code(await Bind(b2, "ab"), HttpStatusCode.BadRequest);
            await Code(await Bind(b2, "bad code!"), HttpStatusCode.BadRequest);
            await Code(await Bind(b2, b2), HttpStatusCode.Conflict, "BARCODE_IN_USE");

            Assert.Equal("UNBOUND", S((await Json(await _f.As(DemoDataSeeder.Nurse).DeleteAsync($"{Base}/samples/{b1}/external-barcode")))["result"]));
            await Json(await Bind(b2, roll));
            await Code(await _f.As(DemoDataSeeder.Nurse).DeleteAsync($"{Base}/samples/{b1}/external-barcode"), HttpStatusCode.Conflict);

            await CollectAsync(b2);
            var manifest = await Json(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync($"{Base}/logistics/manifests", new
            {
                originDepartmentId = CollectionPoint, destinationDepartmentId = Dept, courierName = "Кур'єр", temperatureDispatch = 4.0, barcodes = new[] { roll }
            }));
            Assert.Equal(b2, S(manifest["items"]![0]!["barcode"]));
            await Json(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Base}/logistics/manifests/{S(manifest["id"])}/receive", new { temperatureReceipt = 5.0 }));
            Assert.Equal("RECEIVED", S((await Json(await Admin.GetAsync($"{Base}/samples/{b2}")))["status"]));
            await Code(await _f.As(DemoDataSeeder.Nurse).DeleteAsync($"{Base}/samples/{b2}/external-barcode"), HttpStatusCode.Conflict, "SAMPLE_STATE");
            await Code(await Bind(b2, Roll()), HttpStatusCode.Conflict, "SAMPLE_STATE");
            await Json(await Bind(b1, Roll()));
            var audit = await Json(await Admin.GetAsync($"{Base}/audit?entity=lab_order_sample&action=BIND_EXTERNAL_BARCODE"));
            Assert.NotEmpty(audit["items"]!.AsArray());
        });
    }

    [Fact]
    public async Task Roll_barcode_rights_follow_the_roles_and_the_codes_stay_in_their_tenant()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Json(await adminB.PutAsJsonAsync(Settings, new { modules = new Dictionary<string, bool> { ["preanalytics"] = true } }));
        await WithModule(NoExtra, async () =>
        {
            var o = await NewOrderAsync();
            var b = FirstBarcode(o);
            var roll = Roll();

            await Code(await Bind(b, roll, DemoDataSeeder.Courier), HttpStatusCode.Forbidden);
            await Code(await _f.As(DemoDataSeeder.Courier).DeleteAsync($"{Base}/samples/{b}/external-barcode"), HttpStatusCode.Forbidden);
            await Code(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Base}/preanalytics/scan?code={b}"), HttpStatusCode.Forbidden);
            await Json(await _f.As(DemoDataSeeder.Technician).GetAsync($"{Base}/preanalytics/scan?code={b}"));
            await Json(await Bind(b, roll, DemoDataSeeder.Registrar));
            Assert.Equal("EXTERNAL", S((await Json(await _f.As(DemoDataSeeder.Doctor).GetAsync($"{Base}/preanalytics/scan?code={roll}")))["matchedBy"]));

            await Code(await adminB.GetAsync($"{Base}/preanalytics/scan?code={roll}"), HttpStatusCode.NotFound);
            await Code(await adminB.GetAsync($"{Base}/preanalytics/scan?code={b}"), HttpStatusCode.NotFound);
            await Code(await adminB.PostAsJsonAsync($"{Base}/samples/{b}/external-barcode", new { barcode = Roll() }), HttpStatusCode.NotFound);
            await Code(await adminB.DeleteAsync($"{Base}/samples/{roll}/external-barcode"), HttpStatusCode.NotFound);
            await Code(await adminB.GetAsync($"{Base}/orders/{S(o["id"])}/referral-sheet"), HttpStatusCode.NotFound);
            Assert.Equal(roll, await _f.Db(db => db.Samples.AsNoTracking().Where(s => s.Barcode == b).Select(s => s.ExternalBarcode).SingleAsync()));
            Assert.Equal(0, await _f.Db(db => db.Samples.AsNoTracking().CountAsync(s => s.ExternalBarcode == roll), tenantB.TenantId));
        });
    }

    [Fact]
    public async Task Preprinted_mode_requires_roll_barcode_at_collection_and_accepts_it_in_the_same_request()
    {
        await WithModule(new Dictionary<string, object?> { ["preprintedBarcodes"] = true }, async () =>
        {
            var b = FirstBarcode(await NewOrderAsync());
            await Code(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/samples/{b}/collect", new { volumeMl = 4.0 }), HttpStatusCode.Conflict, "EXTERNAL_BARCODE_REQUIRED");
            var roll = Roll();
            var collected = await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/samples/{b}/collect", new { volumeMl = 4.0, externalBarcode = roll }));
            Assert.Equal("COLLECTED", S(collected["status"]));
            Assert.Equal(roll, S(collected["externalBarcode"]));

            var b2 = FirstBarcode(await NewOrderAsync());
            await Code(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/samples/{b2}/collect", new { volumeMl = 4.0, externalBarcode = roll }), HttpStatusCode.Conflict, "BARCODE_IN_USE");
            Assert.Equal("PENDING", S((await Json(await Admin.GetAsync($"{Base}/samples/{b2}")))["status"]));

            var b3 = FirstBarcode(await NewOrderAsync());
            var preBound = Roll();
            await Json(await Bind(b3, preBound));
            Assert.Equal("COLLECTED", S((await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/samples/{preBound}/collect", new { volumeMl = 4.0 })))["status"]));
        });

        var plain = FirstBarcode(await NewOrderAsync());
        Assert.Equal("COLLECTED", S((await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/samples/{plain}/collect", new { volumeMl = 4.0, externalBarcode = Roll() })))["status"]));
        Assert.Null(await _f.Db(db => db.Samples.AsNoTracking().Where(s => s.Barcode == plain).Select(s => s.ExternalBarcode).SingleAsync()));
    }

    [Fact]
    public async Task Referral_sheet_prints_roll_code_barcodes_and_order_qr_for_the_print_roles()
    {
        await WithModule(NoExtra, async () =>
        {
            var o = await NewOrderAsync();
            var b = FirstBarcode(o);
            var roll = Roll();
            await Json(await Bind(b, roll));
            var sheet = await Json(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Base}/orders/{S(o["id"])}/referral-sheet"));
            Assert.Equal(S(o["orderNumber"]), S(sheet["orderNumber"]));
            Assert.StartsWith("<svg", S(sheet["qrSvg"]));
            Assert.StartsWith("<svg", S(sheet["orderBarcodeSvg"]));
            Assert.Equal("MEDLINK-LIS:" + S(o["orderNumber"]), S(sheet["qrText"]));
            var tube = sheet["tubes"]!.AsArray().Single(t => S(t!["barcode"]) == b)!;
            Assert.Equal(roll, S(tube["printedCode"]));
            Assert.StartsWith("<svg", S(tube["svg"]));
            Assert.NotEmpty(tube["testCodes"]!.AsArray());
            var other = sheet["tubes"]!.AsArray().FirstOrDefault(t => S(t!["barcode"]) != b);
            if (other != null) Assert.Equal(S(other["barcode"]), S(other["printedCode"]));
            Assert.Equal(S(o["orderNumber"]), S((await Json(await Admin.GetAsync($"{Base}/orders/{S(o["orderNumber"])}/referral-sheet")))["orderNumber"]));
            await Code(await _f.As(DemoDataSeeder.Courier).GetAsync($"{Base}/orders/{S(o["id"])}/referral-sheet"), HttpStatusCode.Forbidden);
        });
    }

    [Fact]
    public async Task Routes_are_managed_by_admin_only_with_validation_and_stay_in_their_tenant()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Json(await adminB.PutAsJsonAsync(Settings, new { modules = new Dictionary<string, bool> { ["preanalytics"] = true } }));
        await WithModule(NoExtra, async () =>
        {
            var route = await NewRouteAsync(120, (CollectionPoint, 0), (Dept, 90));
            var id = S(route["id"]);
            Assert.Equal(2, route["points"]!.AsArray().Count);
            Assert.Equal(1, route["points"]![0]!["seq"]!.GetValue<int>());

            foreach (var denied in new[] { _f.As(DemoDataSeeder.Doctor), await _f.AsNewEmployeeAsync(LabRoles.Courier), _f.As(DemoDataSeeder.Nurse) })
            {
                await Code(await denied.PostAsJsonAsync($"{Base}/logistics/routes", new { code = "X1", name = "Х" }), HttpStatusCode.Forbidden);
                await Code(await denied.PutAsJsonAsync($"{Base}/logistics/routes/{id}", new { name = "Х" }), HttpStatusCode.Forbidden);
                await Code(await denied.DeleteAsync($"{Base}/logistics/routes/{id}"), HttpStatusCode.Forbidden);
            }
            await Code(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Base}/logistics/routes"), HttpStatusCode.Forbidden);
            foreach (var allowed in new[] { DemoDataSeeder.Courier, DemoDataSeeder.Technician })
                Assert.Contains((await Json(await _f.As(allowed).GetAsync($"{Base}/logistics/routes"))).AsArray(), r => S(r!["id"]) == id);
            Assert.Contains((await Json(await _f.As(DemoDataSeeder.Doctor).GetAsync($"{Base}/logistics/routes"))).AsArray(), r => S(r!["id"]) == id);

            await Code(await Admin.PostAsJsonAsync($"{Base}/logistics/routes", new { code = S(route["code"]), name = "Дубль" }), HttpStatusCode.Conflict);
            await Code(await Admin.PostAsJsonAsync($"{Base}/logistics/routes", new { code = "BAD1", name = "Х", points = new[] { new { departmentId = Guid.NewGuid().ToString(), plannedOffsetMinutes = (int?)5 } } }), HttpStatusCode.BadRequest);
            await Code(await Admin.PostAsJsonAsync($"{Base}/logistics/routes", new { code = "BAD2", name = "Х", maxTransitMinutes = 1 }), HttpStatusCode.BadRequest);
            await Code(await Admin.PostAsJsonAsync($"{Base}/logistics/routes", new
            {
                code = "BAD3", name = "Х", points = new[] { new { departmentId = Dept, plannedOffsetMinutes = (int?)1 }, new { departmentId = Dept, plannedOffsetMinutes = (int?)2 } }
            }), HttpStatusCode.BadRequest);
            await Code(await Admin.PostAsJsonAsync($"{Base}/logistics/routes", new { code = "BAD4", name = "Х", points = new[] { new { departmentId = tenantB.DepartmentId, plannedOffsetMinutes = (int?)5 } } }), HttpStatusCode.BadRequest);

            var upd = await Json(await Admin.PutAsJsonAsync($"{Base}/logistics/routes/{id}", new { name = "Нова назва", points = new[] { new { departmentId = Dept, plannedOffsetMinutes = (int?)30 } } }));
            Assert.Equal("Нова назва", S(upd["name"]));
            Assert.Single(upd["points"]!.AsArray());

            var routeB = await Json(await adminB.PostAsJsonAsync($"{Base}/logistics/routes", new { code = S(route["code"]), name = "Маршрут B", points = new[] { new { departmentId = tenantB.DepartmentId, plannedOffsetMinutes = (int?)10 } } }));
            await Code(await adminB.PostAsJsonAsync($"{Base}/logistics/routes", new { code = "BADB", name = "Х", points = new[] { new { departmentId = Dept, plannedOffsetMinutes = (int?)5 } } }), HttpStatusCode.BadRequest);
            await Code(await adminB.GetAsync($"{Base}/logistics/routes/{id}"), HttpStatusCode.NotFound);
            await Code(await adminB.PutAsJsonAsync($"{Base}/logistics/routes/{id}", new { name = "Чужий" }), HttpStatusCode.NotFound);
            await Code(await adminB.DeleteAsync($"{Base}/logistics/routes/{id}"), HttpStatusCode.NotFound);
            Assert.DoesNotContain((await Json(await adminB.GetAsync($"{Base}/logistics/routes?includeInactive=true"))).AsArray(), r => S(r!["id"]) == id);
            Assert.DoesNotContain((await Json(await Admin.GetAsync($"{Base}/logistics/routes?includeInactive=true"))).AsArray(), r => S(r!["id"]) == S(routeB["id"]));
            Assert.Equal("Нова назва", S((await Json(await Admin.GetAsync($"{Base}/logistics/routes/{id}")))["name"]));

            var manifest = await DispatchedManifestAsync(id);
            Assert.Equal(id, S((await Json(await Admin.GetAsync($"{Base}/logistics/manifests/{manifest}")))["routeId"]));
            Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Base}/logistics/routes/{id}")).StatusCode);
            Assert.False((await Json(await Admin.GetAsync($"{Base}/logistics/routes/{id}")))["isActive"]!.GetValue<bool>());
            Assert.DoesNotContain((await Json(await Admin.GetAsync($"{Base}/logistics/routes"))).AsArray(), r => S(r!["id"]) == id);
            await Code(await Admin.PutAsJsonAsync($"{Base}/logistics/manifests/{await DispatchedManifestAsync()}/route", new { routeId = id }), HttpStatusCode.Conflict);

            var spare = await NewRouteAsync();
            Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Base}/logistics/routes/{S(spare["id"])}")).StatusCode);
            await Code(await Admin.GetAsync($"{Base}/logistics/routes/{S(spare["id"])}"), HttpStatusCode.NotFound);
            Assert.Equal(1, await _f.Db(db => db.CourierRoutes.AsNoTracking().CountAsync(), tenantB.TenantId));
        });
    }

    [Fact]
    public async Task Courier_scans_checkpoints_and_a_clean_trip_has_no_violations()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Json(await adminB.PutAsJsonAsync(Settings, new { modules = new Dictionary<string, bool> { ["preanalytics"] = true } }));
        await WithModule(NoExtra, async () =>
        {
            var route = await NewRouteAsync(240, (CollectionPoint, 0), (Dept, 120));
            var manifest = await DispatchedManifestAsync();
            var logist = _f.As(DemoDataSeeder.Courier);
            var courier = await _f.AsNewEmployeeAsync(LabRoles.Courier);

            await Code(await _f.As(DemoDataSeeder.Registrar).PutAsJsonAsync($"{Base}/logistics/manifests/{manifest}/route", new { routeId = S(route["id"]) }), HttpStatusCode.Forbidden);
            var assigned = await Json(await logist.PutAsJsonAsync($"{Base}/logistics/manifests/{manifest}/route", new { routeId = S(route["id"]) }));
            Assert.Equal(S(route["id"]), S(assigned["routeId"]));
            await Code(await adminB.PutAsJsonAsync($"{Base}/logistics/manifests/{manifest}/route", new { routeId = (string?)null }), HttpStatusCode.NotFound);

            await Code(await courier.PostAsJsonAsync($"{Base}/logistics/manifests/{manifest}/checkpoints", new { departmentId = Guid.NewGuid().ToString() }), HttpStatusCode.BadRequest);
            await Code(await courier.PostAsJsonAsync($"{Base}/logistics/manifests/{manifest}/checkpoints", new { departmentId = tenantB.DepartmentId }), HttpStatusCode.BadRequest);
            await Code(await courier.PostAsJsonAsync($"{Base}/logistics/manifests/{manifest}/checkpoints", new { departmentId = Dept, kind = "WRONG" }), HttpStatusCode.BadRequest);
            await Code(await courier.PostAsJsonAsync($"{Base}/logistics/manifests/{manifest}/checkpoints", new { departmentId = Dept, scannedAt = DateTime.UtcNow.AddHours(2) }), HttpStatusCode.BadRequest);
            await Code(await courier.PostAsJsonAsync($"{Base}/logistics/manifests/{manifest}/checkpoints", new { departmentId = Dept, scannedAt = DateTime.UtcNow.AddHours(-2) }), HttpStatusCode.BadRequest);
            await Code(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Base}/logistics/manifests/{manifest}/checkpoints", new { departmentId = Dept }), HttpStatusCode.Forbidden);
            await Code(await adminB.PostAsJsonAsync($"{Base}/logistics/manifests/{manifest}/checkpoints", new { departmentId = tenantB.DepartmentId }), HttpStatusCode.NotFound);

            await Json(await courier.PostAsJsonAsync($"{Base}/logistics/manifests/{manifest}/checkpoints", new { departmentId = CollectionPoint, kind = "pickup", temperature = 4.5 }));
            var track = await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Base}/logistics/manifests/{manifest}/checkpoints", new { departmentId = Dept, kind = "ARRIVAL", note = " прибув " }));
            Assert.Equal(2, track["checkpoints"]!.AsArray().Count);
            Assert.Equal("PICKUP", S(track["checkpoints"]![0]!["kind"]));
            Assert.Equal("прибув", S(track["checkpoints"]![1]!["note"]));
            Assert.Empty(track["violations"]!.AsArray());
            Assert.True(track["inProgress"]!.GetValue<bool>());
            Assert.NotNull(track["transitMinutes"]);
            Assert.Equal(240, track["maxTransitMinutes"]!.GetValue<int>());

            Assert.Equal(2, (await Json(await courier.GetAsync($"{Base}/logistics/manifests/{manifest}/track")))["checkpoints"]!.AsArray().Count);
            await Code(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Base}/logistics/manifests/{manifest}/track"), HttpStatusCode.Forbidden);
            await Code(await adminB.GetAsync($"{Base}/logistics/manifests/{manifest}/track"), HttpStatusCode.NotFound);

            await Json(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Base}/logistics/manifests/{manifest}/receive", new { temperatureReceipt = 5.0 }));
            await Code(await courier.PostAsJsonAsync($"{Base}/logistics/manifests/{manifest}/checkpoints", new { departmentId = Dept }), HttpStatusCode.Conflict, "MANIFEST_STATE");
            await Code(await logist.PutAsJsonAsync($"{Base}/logistics/manifests/{manifest}/route", new { routeId = (string?)null }), HttpStatusCode.Conflict);
            var after = await Json(await _f.As(DemoDataSeeder.Doctor).GetAsync($"{Base}/logistics/manifests/{manifest}/track"));
            Assert.False(after["inProgress"]!.GetValue<bool>());
            Assert.Empty(after["violations"]!.AsArray());

            var report = await Json(await Admin.GetAsync($"{Base}/logistics/route-report?from={DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}&onlyViolations=false&routeId={S(route["id"])}"));
            Assert.Equal(1, report["manifests"]!.GetValue<int>());
            Assert.Equal(0, report["withViolations"]!.GetValue<int>());
            Assert.Equal(2, await _f.Db(db => db.CourierCheckpoints.AsNoTracking().CountAsync(c => c.ManifestId == manifest)));
            Assert.Equal(0, await _f.Db(db => db.CourierCheckpoints.AsNoTracking().CountAsync(), tenantB.TenantId));
        });
    }

    [Fact]
    public async Task Report_flags_missed_out_of_order_unknown_late_and_slow_trips()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Json(await adminB.PutAsJsonAsync(Settings, new { modules = new Dictionary<string, bool> { ["preanalytics"] = true } }));
        await WithModule(NoExtra, async () =>
        {
            var route = await NewRouteAsync(60, (CollectionPoint, 10), (Dept, 30));
            var rid = S(route["id"]);
            var courier = await _f.AsNewEmployeeAsync(LabRoles.Courier);

            var missed = await DispatchedManifestAsync(rid);
            await Json(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Base}/logistics/manifests/{missed}/receive", new { temperatureReceipt = 5.0 }));

            var order = await DispatchedManifestAsync(rid);
            await Json(await courier.PostAsJsonAsync($"{Base}/logistics/manifests/{order}/checkpoints", new { departmentId = Dept }));
            await Json(await courier.PostAsJsonAsync($"{Base}/logistics/manifests/{order}/checkpoints", new { departmentId = CollectionPoint }));

            var narrow = await NewRouteAsync(60, (CollectionPoint, null));
            var unknown = await DispatchedManifestAsync(S(narrow["id"]));
            await Json(await courier.PostAsJsonAsync($"{Base}/logistics/manifests/{unknown}/checkpoints", new { departmentId = Dept }));

            var slow = await DispatchedManifestAsync(rid);
            await _f.Db(async db =>
            {
                var m = await db.Logistics.FirstAsync(x => x.Id == slow);
                m.DispatchedAt = DateTime.UtcNow.AddHours(-5);
                return await db.SaveChangesAsync();
            });
            await Json(await courier.PostAsJsonAsync($"{Base}/logistics/manifests/{slow}/checkpoints", new { departmentId = CollectionPoint, scannedAt = DateTime.UtcNow.AddHours(-3) }));

            var cold = await DispatchedManifestAsync(rid);
            await Json(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Base}/logistics/manifests/{cold}/receive", new { temperatureReceipt = 15.0 }));

            var report = await Json(await _f.As(DemoDataSeeder.Doctor).GetAsync($"{Base}/logistics/route-report?from={DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}&to={DateTime.UtcNow.AddDays(1):yyyy-MM-dd}"));
            var items = report["items"]!.AsArray();
            string[] CodesOf(string id) => items.Single(i => S(i!["manifestId"]) == id)!["violations"]!.AsArray().Select(v => S(v!["code"])).ToArray();

            Assert.Contains("MISSED_CHECKPOINT", CodesOf(missed));
            Assert.Contains("OUT_OF_ORDER", CodesOf(order));
            Assert.Contains("UNKNOWN_POINT", CodesOf(unknown));
            var slowCodes = CodesOf(slow);
            Assert.Contains("TRANSIT_TOO_LONG", slowCodes);
            Assert.Contains("LATE_CHECKPOINT", slowCodes);
            Assert.Contains("MISSED_CHECKPOINT", slowCodes);
            Assert.Contains("COLD_CHAIN", CodesOf(cold));
            Assert.True(report["withViolations"]!.GetValue<int>() >= 5);
            Assert.Contains(report["byCode"]!.AsArray(), c => S(c!["code"]) == "TRANSIT_TOO_LONG" && S(c["label"]) == "Перевищено час у дорозі");
            Assert.NotNull(report["maxTransitMinutes"]);

            var narrowOnly = await Json(await Admin.GetAsync($"{Base}/logistics/route-report?routeId={S(narrow["id"])}&from={DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}"));
            Assert.Equal(1, narrowOnly["manifests"]!.GetValue<int>());
            await Code(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Base}/logistics/route-report"), HttpStatusCode.Forbidden);
            await Json(await courier.GetAsync($"{Base}/logistics/route-report"));
            await Json(await _f.As(DemoDataSeeder.Technician).GetAsync($"{Base}/logistics/route-report"));

            var reportB = await Json(await adminB.GetAsync($"{Base}/logistics/route-report?onlyViolations=false"));
            Assert.Equal(0, reportB["manifests"]!.GetValue<int>());
            Assert.Empty(reportB["items"]!.AsArray());
            await Code(await adminB.GetAsync($"{Base}/logistics/route-report?routeId={rid}"), HttpStatusCode.NotFound);
        });
    }

    [Fact]
    public async Task Rejection_stats_group_by_reason_department_and_nurse_within_the_tenant()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Json(await adminB.PutAsJsonAsync(Settings, new { modules = new Dictionary<string, bool> { ["preanalytics"] = true } }));
        await WithModule(NoExtra, async () =>
        {
            var from = DateTime.UtcNow.Date;
            var before = await Json(await Admin.GetAsync($"{Base}/logistics/rejection-stats?from={from:yyyy-MM-dd}&to={from:yyyy-MM-dd}"));
            var b1 = await CollectAsync(FirstBarcode(await NewOrderAsync()));
            var b2 = await CollectAsync(FirstBarcode(await NewOrderAsync()));
            await Json(await Admin.PostAsJsonAsync($"{Base}/samples/{b1}/reject", new { reason = "Гемоліз зразка" }));
            await Json(await Admin.PostAsJsonAsync($"{Base}/samples/{b2}/reject", new { reason = "Гемоліз зразка" }));

            var after = await Json(await _f.As(DemoDataSeeder.Doctor).GetAsync($"{Base}/logistics/rejection-stats?from={from:yyyy-MM-dd}&to={from:yyyy-MM-dd}"));
            Assert.Equal(before["rejected"]!.GetValue<int>() + 2, after["rejected"]!.GetValue<int>());
            Assert.True(after["samples"]!.GetValue<int>() >= after["rejected"]!.GetValue<int>());
            Assert.NotEmpty(after["byReason"]!.AsArray());
            Assert.Equal(100.0, after["byReason"]!.AsArray().Sum(r => r!["percent"]!.GetValue<double>()), 0);
            var dep = after["byDepartment"]!.AsArray().Single(d => S(d!["departmentId"]) == CollectionPoint)!;
            Assert.True(dep["rejected"]!.GetValue<int>() >= 2);
            var nurse = after["byNurse"]!.AsArray().Single(n => S(n!["employeeId"]) == DemoDataSeeder.Nurse)!;
            Assert.True(nurse["rejected"]!.GetValue<int>() >= 2);
            Assert.True(nurse["rate"]!.GetValue<double>() > 0);
            Assert.False(string.IsNullOrWhiteSpace(S(nurse["name"])));

            await Code(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Base}/logistics/rejection-stats"), HttpStatusCode.Forbidden);
            await Json(await _f.As(DemoDataSeeder.Technician).GetAsync($"{Base}/logistics/rejection-stats"));
            var statsB = await Json(await adminB.GetAsync($"{Base}/logistics/rejection-stats"));
            Assert.Equal(0, statsB["samples"]!.GetValue<int>());
            Assert.Equal(0, statsB["rejected"]!.GetValue<int>());
            Assert.Empty(statsB["byNurse"]!.AsArray());
        });
    }
}
