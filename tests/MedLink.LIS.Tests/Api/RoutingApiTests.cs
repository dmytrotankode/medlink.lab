using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class RoutingApiTests
{
    private const string Lab = "/api/v1/lab";
    private const string Dict = "/api/v1/lab/dictionaries";
    private readonly LisApiFactory _f;
    public RoutingApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Technician => _f.As(DemoDataSeeder.Technician);
    private HttpClient Registrar => _f.As(DemoDataSeeder.Registrar);

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode?> Problem(HttpResponseMessage r, HttpStatusCode expected)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == expected, $"Очікувано {(int)expected}, отримано {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
    }

    private static async Task Denied(HttpResponseMessage r, string operationName)
    {
        var body = await Problem(r, HttpStatusCode.Forbidden);
        Assert.Contains("«" + ApplicationOperations.GetDeclaredOperations().Single(o => o.OperationName == operationName).OperationCaption + "»", body!["detail"]!.GetValue<string>());
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private async Task InTenantAsync(string tenantId, Func<LisDbContext, Task> write)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () => { await write(db); await db.SaveChangesAsync(); });
    }

    private async Task<T> ReadInTenantAsync<T>(string tenantId, Func<LisDbContext, Task<T>> read)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, () => read(db));
    }

    private static async Task CreateTestAsync(HttpClient admin, string code, string name)
    {
        var biomaterial = (await Json(await admin.GetAsync($"{Dict}/biomaterials?pageSize=1")))["items"]![0]!["id"]!.GetValue<int>();
        var tube = (await Json(await admin.GetAsync($"{Dict}/tube-types?pageSize=1")))["items"]![0]!["id"]!.GetValue<int>();
        await Json(await admin.PostAsJsonAsync($"{Dict}/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code, name, unit = "г/л", biomaterialTypeId = biomaterial, tubeTypeId = tube, category = "HEMATOLOGY", price = 90.0 }));
    }

    private static async Task<string> CreateAnalyzerAsync(HttpClient admin, string code, int tcpPort, params (string AnalyzerCode, string TestCode)[] map)
    {
        var analyzerType = (await Json(await admin.GetAsync($"{Dict}/analyzer-types?pageSize=1")))["items"]![0]!["id"]!.GetValue<int>();
        var analyzer = await Json(await admin.PostAsJsonAsync($"{Lab}/analyzers", new
        {
            code, name = "Аналізатор " + code, analyzerTypeId = analyzerType, tcpHost = "127.0.0.1", tcpPort,
            parameterMap = map.Select(m => new { analyzerCode = m.AnalyzerCode, testCode = m.TestCode }).ToArray()
        }));
        return S(analyzer["id"]);
    }

    [Fact]
    public async Task Orders_are_routed_automatically_rerouted_only_with_a_reason_to_capable_analyzers_and_queues_and_log_stay_in_their_tenant()
    {
        var admin = Admin;
        string a = "G25THGB", b = "G25TWBC", c = "G25TESR";
        await CreateTestAsync(admin, a, "Гемоглобін G25T");
        await CreateTestAsync(admin, b, "Лейкоцити G25T");
        await CreateTestAsync(admin, c, "Швидкість осідання G25T");
        await Json(await admin.PostAsJsonAsync($"{Dict}/profiles", new { code = "G25TPROF", name = "Загальний аналіз крові G25T", category = "Гематологія", items = new object[] { new { testCode = a, isRequired = true }, new { testCode = b, isRequired = false } } }));
        var an1 = await CreateAnalyzerAsync(admin, "G25T-AN1", 6301, ("G25T-H", a), ("G25T-W", b));
        var an2 = await CreateAnalyzerAsync(admin, "G25T-AN2", 6302, ("G25T-H2", a), ("G25T-E2", c));
        var an3 = await CreateAnalyzerAsync(admin, "G25T-AN3", 6303);
        await Json(await Doctor.PutAsJsonAsync($"{Lab}/analyzers/{an1}/services", new[] { new { profileId = "G25TPROF", isEnabled = true, priority = 1 } }));
        await Json(await Doctor.PutAsJsonAsync($"{Lab}/analyzers/{an2}/services", new[] { new { profileId = "G25TPROF", isEnabled = true, priority = 2 } }));
        var other = await _f.AsAsync(await _f.CreateTenantAsync());

        var patient = await Json(await admin.PostAsJsonAsync($"{Lab}/patients", new { lastName = "Маршрутна", firstName = "Олена", birthDate = "1983-07-21", gender = "F" }));
        var order = await Json(await admin.PostAsJsonAsync($"{Lab}/orders", new { patientId = S(patient["id"]), profileIds = new[] { "G25TPROF" } }));
        var orderId = S(order["id"]);
        var tests = order["tests"]!.AsArray().Select(t => t!).ToList();
        Assert.All(tests, t => { Assert.Equal(an1, S(t["assignedAnalyzerId"])); Assert.Equal(RoutingStatuses.Routed, S(t["routingStatus"])); });
        var hgbId = S(tests.First(t => S(t["testCode"]) == a)["id"]);
        var wbcId = S(tests.First(t => S(t["testCode"]) == b)["id"]);

        var log = await Json(await Technician.GetAsync($"{Lab}/routing/log?orderId={orderId}"));
        Assert.Equal(2, log.AsArray().Count);
        Assert.All(log.AsArray(), l => { Assert.Equal(RoutingEvents.Route, S(l!["event"])); Assert.Equal("PRIORITY_THEN_LOAD", S(l["rule"])); Assert.Equal("Аналізатор G25T-AN1", S(l["analyzer"])); });
        Assert.Contains(log.AsArray()[0]!["candidates"]!.AsArray(), c => S(c!["analyzerId"]) == an1);
        await Denied(await Registrar.GetAsync($"{Lab}/routing/log?orderId={orderId}"), nameof(ApplicationOperations.RoutingRead));
        Assert.Empty((await Json(await other.GetAsync($"{Lab}/routing/log?orderId={orderId}"))).AsArray());

        var queue = await Json(await Technician.GetAsync($"{Lab}/analyzers/{an1}/queue"));
        var mine = queue["items"]!.AsArray().Where(i => S(i!["orderId"]) == orderId).ToList();
        Assert.Equal(2, mine.Count);
        Assert.All(mine, i => Assert.True(i!["position"]!.GetValue<int>() >= 1));
        await Problem(await other.GetAsync($"{Lab}/analyzers/{an1}/queue"), HttpStatusCode.NotFound);

        var candidates = await Json(await Technician.GetAsync($"{Lab}/order-tests/{hgbId}/analyzer-candidates"));
        Assert.True(candidates["movable"]!.GetValue<bool>());
        Assert.True(candidates["candidates"]!.AsArray().First(c => S(c!["analyzerId"]) == an1)!["current"]!.GetValue<bool>());
        Assert.Contains(candidates["candidates"]!.AsArray(), c => S(c!["analyzerId"]) == an2);
        await Problem(await other.GetAsync($"{Lab}/order-tests/{hgbId}/analyzer-candidates"), HttpStatusCode.NotFound);

        await Problem(await Technician.PostAsJsonAsync($"{Lab}/orders/{orderId}/reroute", new { analyzerId = an2 }), HttpStatusCode.BadRequest);
        await Problem(await Technician.PostAsJsonAsync($"{Lab}/orders/{orderId}/reroute", new { analyzerId = an2, reason = "  " }), HttpStatusCode.BadRequest);
        await Problem(await Technician.PostAsJsonAsync($"{Lab}/orders/{orderId}/reroute", new { analyzerId = an3, reason = "Прилад не виконує" }), HttpStatusCode.Conflict);
        await Denied(await Registrar.PostAsJsonAsync($"{Lab}/orders/{orderId}/reroute", new { analyzerId = an2, reason = "Черга" }), nameof(ApplicationOperations.OrderReroute));
        await Problem(await other.PostAsJsonAsync($"{Lab}/orders/{orderId}/reroute", new { analyzerId = an2, reason = "Чужий тенант" }), HttpStatusCode.NotFound);
        Assert.Equal(an1, await ReadInTenantAsync(_f.TenantId, db => db.OrderTests.AsNoTracking().Where(t => t.Id == hgbId).Select(t => t.AssignedAnalyzerId).SingleAsync()));

        var rerouted = await Json(await Technician.PostAsJsonAsync($"{Lab}/orders/{orderId}/reroute", new { analyzerId = an2, reason = "Велика черга на першому приладі" }));
        Assert.Equal(new[] { a }, rerouted["moved"]!.AsArray().Select(m => S(m!["testCode"])).ToArray());
        Assert.Equal(new[] { b }, rerouted["skipped"]!.AsArray().Select(m => S(m!["testCode"])).ToArray());
        var moved = await ReadInTenantAsync(_f.TenantId, db => db.OrderTests.AsNoTracking().Where(t => t.Id == hgbId).Select(t => new { t.AssignedAnalyzerId, t.RoutedBy }).SingleAsync());
        Assert.Equal(an2, moved.AssignedAnalyzerId);
        Assert.Equal("MANUAL", moved.RoutedBy);
        var reroute = (await Json(await Technician.GetAsync($"{Lab}/routing/log?orderTestId={hgbId}"))).AsArray().First(l => S(l!["event"]) == RoutingEvents.Reroute)!;
        Assert.Equal("Велика черга на першому приладі", S(reroute["reason"]));
        Assert.Equal(an1, S(reroute["fromAnalyzerId"]));

        await Problem(await Technician.PutAsJsonAsync($"{Lab}/order-tests/{hgbId}/analyzer", new { analyzerId = an1 }), HttpStatusCode.BadRequest);
        await Problem(await Technician.PutAsJsonAsync($"{Lab}/order-tests/{wbcId}/analyzer", new { analyzerId = an2, reason = "Спроба" }), HttpStatusCode.BadRequest);
        await Denied(await Registrar.PutAsJsonAsync($"{Lab}/order-tests/{hgbId}/analyzer", new { analyzerId = an1, reason = "Назад" }), nameof(ApplicationOperations.OrderTestReroute));
        await Problem(await other.PutAsJsonAsync($"{Lab}/order-tests/{hgbId}/analyzer", new { analyzerId = an1, reason = "Чужий тенант" }), HttpStatusCode.NotFound);
        var back = await Json(await Doctor.PutAsJsonAsync($"{Lab}/order-tests/{hgbId}/analyzer", new { analyzerId = an1, reason = "Черга звільнилась" }));
        Assert.Equal(an1, S(back["analyzerId"]));
        Assert.Equal("MANUAL", S(back["routedBy"]));

        await InTenantAsync(_f.TenantId, async db => (await db.Analyzers.FirstAsync(x => x.Id == an2)).AvgTatMinutes = 10);
        var courier = await _f.AsNewEmployeeAsync(LabRoles.Courier);
        var routine = await Json(await courier.PostAsJsonAsync($"{Lab}/routing/preview", new { profileId = "G25TPROF", testCodes = new[] { a }, cito = false }));
        var cito = await Json(await courier.PostAsJsonAsync($"{Lab}/routing/preview", new { profileId = "G25TPROF", testCodes = new[] { a }, cito = true }));
        Assert.Equal(an1, S(routine["tests"]![0]!["analyzerId"]));
        Assert.Equal(an2, S(cito["tests"]![0]!["analyzerId"]));
        var none = await Json(await courier.PostAsJsonAsync($"{Lab}/routing/preview", new { testCodes = new[] { "G25T-NONE" } }));
        Assert.Equal(RoutingStatuses.NoEquipment, S(none["tests"]![0]!["routingStatus"]));
        Assert.Empty((await Json(await other.PostAsJsonAsync($"{Lab}/routing/preview", new { profileId = "G25TPROF", testCodes = new[] { a } })))["tests"]![0]!["candidates"]!.AsArray());

        await Json(await Doctor.PostAsJsonAsync($"{Lab}/qc/lockouts", new { analyzerId = an1, testCode = a, reason = "Порушення правил Вестгарда" }));
        var afterLockout = await ReadInTenantAsync(_f.TenantId, db => db.OrderTests.AsNoTracking().Where(t => t.Id == hgbId).Select(t => t.AssignedAnalyzerId).SingleAsync());
        Assert.Equal(an2, afterLockout);
        var lockoutLog = (await Json(await Technician.GetAsync($"{Lab}/routing/log?orderTestId={hgbId}"))).AsArray().First(l => S(l!["reason"]) == "Блокування ВКЯ: Порушення правил Вестгарда")!;
        Assert.Equal("AUTO", S(lockoutLog["routedBy"]));

        await InTenantAsync(_f.TenantId, async db =>
        {
            (await db.Analyzers.FirstAsync(x => x.Id == an1)).IsOnline = true;
            (await db.Analyzers.FirstAsync(x => x.Id == an2)).IsOnline = false;
        });
        await Denied(await Registrar.PostAsJsonAsync($"{Lab}/analyzers/{an2}/reroute", new { reason = "Без зв'язку" }), nameof(ApplicationOperations.AnalyzerQueueReroute));
        await Problem(await other.PostAsJsonAsync($"{Lab}/analyzers/{an2}/reroute", new { reason = "Чужий тенант" }), HttpStatusCode.OK);
        Assert.Equal(an2, await ReadInTenantAsync(_f.TenantId, db => db.OrderTests.AsNoTracking().Where(t => t.Id == hgbId).Select(t => t.AssignedAnalyzerId).SingleAsync()));
        var queueReroute = await Json(await Technician.PostAsJsonAsync($"{Lab}/analyzers/{an2}/reroute", new { reason = "Без зв'язку" }));
        Assert.Equal(1, queueReroute["affected"]!.GetValue<int>());
        Assert.Equal(0, queueReroute["moved"]!.GetValue<int>());
        Assert.Equal(1, queueReroute["stuck"]!.GetValue<int>());
        Assert.Equal(an2, await ReadInTenantAsync(_f.TenantId, db => db.OrderTests.AsNoTracking().Where(t => t.Id == hgbId).Select(t => t.AssignedAnalyzerId).SingleAsync()));

        var withAdded = await Json(await admin.PostAsJsonAsync($"{Lab}/orders/{orderId}/tests", new { testIds = new[] { c } }));
        var esr = withAdded["tests"]!.AsArray().First(t => S(t!["testCode"]) == c)!;
        Assert.Equal(an2, S(esr["assignedAnalyzerId"]));
        Assert.Equal(RoutingStatuses.Routed, S(esr["routingStatus"]));
        Assert.Single((await Json(await Technician.GetAsync($"{Lab}/routing/log?orderTestId={S(esr["id"])}"))).AsArray(), l => S(l!["event"]) == RoutingEvents.Route);
    }
}
