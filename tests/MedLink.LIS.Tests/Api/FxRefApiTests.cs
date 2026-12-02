// Потік FX-ref: преаналітика й логістика без заглушок та наповнені довідники — пункти забору (створення/вимкнення),
// маршрути кур'єра (прив'язка, мої маршрути, геомітки), акт утилізації з комісією, масове розміщення в біобанку,
// робочі штативи з розподілом на аналізатор і worklist, план пробірок після поділу, вузол SignalR диспетчерського посту, стандартні довідники.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class FxRefApiTests
{
    private const string Api = "/api/v1/lab/";
    private readonly LisApiFactory _f;
    public FxRefApiTests(LisApiFactory f) => _f = f;

    private static string S(JsonNode? n) => n!.ToString();
    private static string Uniq() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    // ---------- пункти забору: створення й вимкнення ----------
    [Fact]
    public async Task Collection_point_is_created_with_profile_and_deactivated_by_admin_only()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var code = "CP-" + Uniq();
        await Problem(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync(Api + "collection-points", new { code, name = "Пункт без прав" }), HttpStatusCode.Forbidden);
        await Problem(await admin.PostAsJsonAsync(Api + "collection-points", new { code = "", name = "" }), HttpStatusCode.BadRequest);
        var created = await Json(await admin.PostAsJsonAsync(Api + "collection-points", new { code, name = "Новий пункт " + code, phone = "+380441112233", address = "вул. Нова, 5", workSchedule = "Пн–Пт 08:00–14:00" }));
        var id = S(created["divisionId"]);
        Assert.Equal("вул. Нова, 5", S(created["address"]));
        Assert.Contains((await Json(await admin.GetAsync(Api + "collection-points"))).AsArray(), p => S(p!["divisionId"]) == id);

        var off = await Json(await admin.PutAsJsonAsync(Api + $"collection-points/{id}/active", new { isActive = false }));
        Assert.False(off["isActive"]!.GetValue<bool>());
        Assert.DoesNotContain((await Json(await admin.GetAsync(Api + "collection-points"))).AsArray(), p => S(p!["divisionId"]) == id);
        Assert.Contains((await Json(await admin.GetAsync(Api + "collection-points?includeInactive=true"))).AsArray(), p => S(p!["divisionId"]) == id);
        await Problem(await _f.As(DemoDataSeeder.Nurse).PutAsJsonAsync(Api + $"collection-points/{id}/active", new { isActive = true }), HttpStatusCode.Forbidden);
        var on = await Json(await admin.PutAsJsonAsync(Api + $"collection-points/{id}/active", new { isActive = true }));
        Assert.True(on["isActive"]!.GetValue<bool>());
    }

    // ---------- маршрут кур'єра: прив'язка до співробітника, «мої маршрути», геомітки ----------
    [Fact]
    public async Task Route_is_bound_to_a_courier_employee_and_listed_in_my_routes_with_geo_endpoint()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        // маршрути кур'єра — модуль «Розширена преаналітика» (за замовчуванням вимкнений)
        var before = (await Json(await admin.GetAsync(Api + "settings/lab")))["modulePreanalytics"]!.GetValue<bool>();
        await Json(await admin.PutAsJsonAsync(Api + "settings/lab", new { modules = new Dictionary<string, bool> { ["preanalytics"] = true } }));
        try { await RouteScenario(admin); }
        finally { await Json(await admin.PutAsJsonAsync(Api + "settings/lab", new { modules = new Dictionary<string, bool> { ["preanalytics"] = before } })); }
    }

    private async Task RouteScenario(HttpClient admin)
    {
        var points = new[]
        {
            new { departmentId = _f.DivisionId(DemoDataSeeder.CollectionPointCode), plannedOffsetMinutes = 0 },
            new { departmentId = _f.DivisionId(DemoDataSeeder.DeptCode), plannedOffsetMinutes = 40 }
        };
        // кур'єром може бути лише співробітник з роллю COURIER (DemoDataSeeder.Courier — це LOGISTICS_MAN, справжній кур'єр — CourierMan)
        await Problem(await admin.PostAsJsonAsync(Api + "logistics/routes", new { code = "RT-" + Uniq(), name = "Невірний кур'єр", courierEmployeeId = DemoDataSeeder.Nurse, points }), HttpStatusCode.BadRequest);
        var code = "RT-" + Uniq();
        var route = await Json(await admin.PostAsJsonAsync(Api + "logistics/routes", new { code, name = "Маршрут кур'єра", courierEmployeeId = DemoDataSeeder.CourierMan, points }));
        var id = S(route["id"]);
        Assert.Equal(DemoDataSeeder.CourierMan, S(route["courierEmployeeId"]));

        var mine = await Json(await _f.As(DemoDataSeeder.CourierMan).GetAsync(Api + "courier/my-routes"));
        var row = mine.AsArray().Single(r => S(r!["id"]) == id)!;
        Assert.Equal(2, row["points"]!.AsArray().Count);

        var geo = await Json(await admin.GetAsync(Api + $"logistics/routes/{id}/geo"));
        Assert.Equal(id, S(geo["routeId"]));
        Assert.NotNull(geo["points"]);
        await Problem(await admin.GetAsync(Api + "logistics/routes/no-such-route/geo"), HttpStatusCode.NotFound);
    }

    // ---------- біобанк: масове розміщення сканером ----------
    [Fact]
    public async Task Biobank_place_batch_puts_scanned_samples_into_next_free_cells_and_reports_failures()
    {
        var tech = _f.As(DemoDataSeeder.Technician);
        var rack = await Json(await tech.PostAsJsonAsync(Api + "biobank/racks", new { code = "RB-" + Uniq(), name = "Штатив серії", temperatureCelsius = -20, rowsCount = 2, colsCount = 2 }));
        var a = await ReceivedOrder(_f, new[] { "GLU" });
        var b = await ReceivedOrder(_f, new[] { "GLU" });
        var res = await Json(await tech.PostAsJsonAsync(Api + "biobank/cells/place-batch", new { rackId = S(rack["id"]), barcodes = new[] { a.Barcode, "NO-SUCH-" + Uniq(), b.Barcode } }));
        Assert.Equal(3, res["total"]!.GetValue<int>());
        Assert.Equal(2, res["placed"]!.GetValue<int>());
        Assert.Equal(1, res["failed"]!.GetValue<int>());
        var results = res["results"]!.AsArray();
        Assert.Equal("A01", S(results[0]!["coordinate"]));
        Assert.False(results[1]!["ok"]!.GetValue<bool>());
        // наступна вільна комірка — за рядками (контракт place-batch): A01 → A02
        Assert.Equal("A02", S(results[2]!["coordinate"]));
        await Problem(await tech.PostAsJsonAsync(Api + "biobank/cells/place-batch", new { rackId = S(rack["id"]), barcodes = Array.Empty<string>() }), HttpStatusCode.BadRequest);
        // BiobankPlace: LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, LAB_HEAD — реєстратор не розміщує
        await Problem(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync(Api + "biobank/cells/place-batch", new { rackId = S(rack["id"]), barcodes = new[] { a.Barcode } }), HttpStatusCode.Forbidden);
    }

    // ---------- акт утилізації: комісія й підписи ----------
    [Fact]
    public async Task Disposal_act_requires_a_commission_and_becomes_signed_when_every_member_signs()
    {
        var tech = _f.As(DemoDataSeeder.Technician);
        var rack = await Json(await tech.PostAsJsonAsync(Api + "biobank/racks", new { code = "RD-" + Uniq(), name = "Штатив акта", temperatureCelsius = -20, rowsCount = 2, colsCount = 2 }));
        var order = await ReceivedOrder(_f, new[] { "GLU" });
        var placed = await Json(await tech.PostAsJsonAsync(Api + "biobank/cells/place", new { rackId = S(rack["id"]), row = "A", col = 1, barcode = order.Barcode }));
        var later = DateTime.UtcNow.AddDays(placed["retentionDays"]!.GetValue<int>() + 1);
        var due = await Json(await tech.GetAsync(Api + $"biobank/disposal-due?date={later:yyyy-MM-dd}"));
        var cell = S(due["items"]!.AsArray().Single(i => S(i!["barcode"]) == order.Barcode)!["cellId"]);

        var act = await Json(await tech.PostAsJsonAsync(Api + "biobank/disposal-acts", new { cellIds = new[] { cell }, asOf = later, method = "Автоклавування", commissionEmployeeIds = new[] { DemoDataSeeder.Technician, DemoDataSeeder.Admin } }));
        var id = S(act["id"]);
        Assert.Equal("COMPOSED", S(act["status"]));
        Assert.Equal(2, act["commission"]!.AsArray().Count);
        Assert.Contains(S(act["number"]), await (await tech.GetAsync(Api + $"biobank/disposal-acts/{id}/html")).Content.ReadAsStringAsync());

        // не член комісії підписати не може; комісія — щонайменше двоє
        await Problem(await _f.As(DemoDataSeeder.Registrar).PostAsync(Api + $"biobank/disposal-acts/{id}/sign", null), HttpStatusCode.Forbidden);
        await Problem(await tech.PutAsJsonAsync(Api + $"biobank/disposal-acts/{id}/commission", new { employeeIds = new[] { DemoDataSeeder.Technician } }), HttpStatusCode.BadRequest);

        var first = await Json(await tech.PostAsync(Api + $"biobank/disposal-acts/{id}/sign", null));
        Assert.Equal("COMPOSED", S(first["status"]));
        var second = await Json(await _f.As(DemoDataSeeder.Admin).PostAsync(Api + $"biobank/disposal-acts/{id}/sign", null));
        Assert.Equal("SIGNED", S(second["status"]));
        Assert.NotNull(second["signedAt"]);
        // після підписання склад комісії не змінюється
        await Problem(await tech.PutAsJsonAsync(Api + $"biobank/disposal-acts/{id}/commission", new { employeeIds = new[] { DemoDataSeeder.Technician, DemoDataSeeder.Admin } }), HttpStatusCode.Conflict);
    }

    // ---------- робочі штативи: розподіл на аналізатор і worklist ----------
    [Fact]
    public async Task Analyzer_rack_assigns_open_tests_to_its_analyzer_and_builds_the_worklist()
    {
        var tech = _f.As(DemoDataSeeder.Technician);
        await Problem(await tech.PostAsJsonAsync(Api + "work-racks", new { code = "AR-" + Uniq(), name = "Без аналізатора", kind = "ANALYZER", positionsCount = 4 }), HttpStatusCode.BadRequest);
        await Problem(await tech.PostAsJsonAsync(Api + "work-racks", new { code = "AR-" + Uniq(), name = "Чужий аналізатор", kind = "ANALYZER", analyzerId = "no-such-analyzer", positionsCount = 4 }), HttpStatusCode.BadRequest);

        var connector = await NewConnector(_f);
        var analyzerId = await NewAnalyzer(_f, connector.Id, ("A" + Uniq(), "GLU", 1.0, 0.0));
        var rack = await Json(await tech.PostAsJsonAsync(Api + "work-racks", new { code = "AR-" + Uniq(), name = "Штатив аналізатора", kind = "ANALYZER", analyzerId, positionsCount = 4 }));
        var order = await ReceivedOrder(_f, new[] { "GLU" });
        // у спільній організації інші тести створюють прилади з GLU — автомаршрутизація могла закріпити тест за чужим приладом; знімаємо закріплення
        var routed = await Json(await _f.As(DemoDataSeeder.Admin).GetAsync(Api + $"orders/{order.OrderId}"));
        var glu = routed["tests"]!.AsArray().Single(t => S(t!["testCode"]) == "GLU")!;
        if (glu["assignedAnalyzerId"] is JsonNode other && other.GetValue<string>() != analyzerId)
            await Json(await _f.As(DemoDataSeeder.Admin).PostAsJsonAsync(Api + $"results/{order.Test("GLU")}/assign-analyzer", new { analyzerId = (string?)null }));
        var placed = await Json(await tech.PostAsJsonAsync(Api + $"work-racks/{S(rack["id"])}/place", new { barcode = order.Barcode }));
        Assert.Contains(placed["assignedTests"]!.AsArray(), t => S(t) == "GLU");

        var detail = await Json(await _f.As(DemoDataSeeder.Admin).GetAsync(Api + $"orders/{order.OrderId}"));
        Assert.Equal(analyzerId, S(detail["tests"]!.AsArray().Single(t => S(t!["testCode"]) == "GLU")!["assignedAnalyzerId"]));

        var worklist = await Json(await tech.GetAsync(Api + $"work-racks/{S(rack["id"])}/worklist"));
        Assert.Equal(analyzerId, S(worklist["analyzer"]!["id"]));
        Assert.True(worklist["pendingTests"]!.GetValue<int>() >= 1);
        var row = worklist["positions"]!.AsArray().Single(p => S(p!["barcode"]) == order.Barcode)!;
        Assert.Contains(row["tests"]!.AsArray(), t => S(t!["testCode"]) == "GLU");
    }

    // ---------- поділ проби повертає перерахований план пробірок ----------
    [Fact]
    public async Task Split_returns_the_recalculated_tube_plan()
    {
        var order = await ReceivedOrder(_f, new[] { "GLU" });
        var split = await Json(await _f.As(DemoDataSeeder.Admin).PostAsJsonAsync(Api + $"samples/{order.Barcode}/split", new { count = 2, volumeEachMl = 1.0, derivationType = "ALIQUOT" }));
        var plan = split["tubePlan"]!;
        Assert.NotNull(plan["tubes"]);
        Assert.True(plan["tubes"]!.AsArray().Count >= 2);
    }

    // ---------- SignalR: вузол диспетчерського посту ----------
    [Fact]
    public async Task Dispatch_hub_negotiates_for_an_authenticated_user_only()
    {
        var url = Api + "hubs/dispatch/negotiate?negotiateVersion=1";
        var ok = await _f.As(DemoDataSeeder.Admin).PostAsync(url, null);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var body = await Json(ok);
        Assert.NotNull(body["connectionId"] ?? body["connectionToken"]);
        var anonymous = await _f.CreateClient().PostAsync(url, null);
        Assert.True(anonymous.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest);
    }

    // ---------- стандартні довідники після засівання ----------
    [Fact]
    public async Task Reference_directories_are_populated_for_a_new_tenant()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var policies = (await Json(await admin.GetAsync(Api + "biobank/retention-policies"))).AsArray();
        Assert.True(policies.Count >= 15);
        Assert.All(policies, p => Assert.True(p!["retentionDays"]!.GetValue<int>() > 0));
        Assert.Contains(policies, p => !string.IsNullOrWhiteSpace(S(p!["storageTemperature"])));

        var profiles = (await Json(await admin.GetAsync(Api + "microbiology/instrument-profiles"))).AsArray();
        foreach (var name in new[] { "VITEK2", "PHOENIX", "MALDI", "BACTALERT" })
            Assert.Contains(profiles, p => S(p!["code"]).Contains(name, StringComparison.OrdinalIgnoreCase) || S(p!["name"]).Contains(name, StringComparison.OrdinalIgnoreCase));

        Assert.True((await Json(await admin.GetAsync(Api + "microbiology/expert-rules"))).AsArray().Count >= 10);
        Assert.NotEmpty((await Json(await admin.GetAsync(Api + "qc/tea"))).AsArray());
    }
}
