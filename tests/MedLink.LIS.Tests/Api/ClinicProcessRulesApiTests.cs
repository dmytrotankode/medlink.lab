using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ClinicProcessRulesApiTests
{
    private const string SettingsUrl = "/api/v1/lab/settings/lab";
    private static readonly DateTime ReceivedAt = new(2026, 11, 23, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime OldOrderAt = new(2025, 1, 15, 9, 0, 0, DateTimeKind.Utc);
    private readonly LisApiFactory _f;
    public ClinicProcessRulesApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Problem(HttpResponseMessage r, HttpStatusCode status)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static bool HasAction(JsonNode dto, string action) => dto["allowedActions"]!.AsArray().Any(a => S(a!["action"]) == action);

    private static async Task WithRules(HttpClient admin, object rules, Func<Task> body)
    {
        var before = await Json(await admin.GetAsync(SettingsUrl));
        await Json(await admin.PutAsJsonAsync(SettingsUrl, rules));
        try { await body(); }
        finally
        {
            await Json(await admin.PutAsJsonAsync(SettingsUrl, new
            {
                resultAcceptWindowDays = before["resultAcceptWindowDays"]!.GetValue<int>(),
                lockClosedOrders = before["lockClosedOrders"]!.GetValue<bool>(),
                requireDoctorVerification = before["requireDoctorVerification"]!.GetValue<bool>()
            }));
        }
    }

    private static async Task ManualTestAsync(HttpClient admin, string code, string name)
    {
        var biomaterial = (await Json(await admin.GetAsync("/api/v1/lab/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync("/api/v1/lab/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        await Json(await admin.PostAsJsonAsync("/api/v1/lab/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code, name, unit = "ммоль/л", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM", price = 120.0, requiresManualVerification = true }));
    }

    private async Task<(string OrderId, string Barcode, string TestId)> ReceivedOrderAsync(HttpClient admin, string lastName, string testCode, DateTime? orderDatetime)
    {
        var patient = await Json(await admin.PostAsJsonAsync("/api/v1/lab/patients", new { lastName, firstName = "Правило", birthDate = "1980-05-20", gender = "F" }));
        var order = await Json(await admin.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = S(patient["id"]), doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.CollectionPointCode), testIds = new[] { testCode }, orderDatetime }));
        var barcode = S(order["samples"]![0]!["barcode"]);
        await Json(await admin.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        await Json(await admin.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/receive", new { }));
        return (S(order["id"]), barcode, S(order["tests"]![0]!["id"]));
    }

    private async Task<(string AnalyzerId, HttpClient Connector)> AnalyzerAsync(HttpClient admin, string code, int tcpPort, string analyzerCode, string testCode)
    {
        var created = await Json(await admin.PostAsJsonAsync("/api/v1/lab/connectors", new { name = "Коннектор " + code, pollIntervalSec = 30, heartbeatIntervalSec = 30 }));
        var registered = await Json(await _f.CreateClient().PostAsJsonAsync("/api/v1/lab/connector/register", new { installKey = S(created["installKey"]), hostName = code, osDescription = "Windows 11", version = "4.0.0" }));
        var connector = _f.CreateClient();
        connector.DefaultRequestHeaders.Add("X-MedLink-ApiKey", S(registered["apiKey"]));
        var analyzerType = (await Json(await admin.GetAsync("/api/v1/lab/dictionaries/analyzer-types?pageSize=1")))["items"]![0]!;
        var analyzer = await Json(await admin.PostAsJsonAsync("/api/v1/lab/analyzers", new { code, name = "Аналізатор " + code, analyzerTypeId = analyzerType["id"]!.GetValue<int>(), connectorId = S(created["id"]), tcpHost = "127.0.0.1", tcpPort, parameterMap = new[] { new { analyzerCode, testCode } } }));
        return (S(analyzer["id"]), connector);
    }

    private static Task<HttpResponseMessage> SendResults(HttpClient connector, string analyzerId, params (string Barcode, string AnalyzerCode, string Value)[] results) =>
        connector.PostAsJsonAsync("/api/v1/lab/connector/results", new { analyzerId, receivedAt = ReceivedAt, isQc = false, results = results.Select(r => new { barcode = r.Barcode, analyzerCode = r.AnalyzerCode, value = r.Value }).ToArray() });

    [Fact]
    public async Task Technician_verifies_a_result_while_doctor_verification_is_off_and_the_setting_stays_in_its_tenant()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var tech = _f.As(DemoDataSeeder.Technician);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var otherTenant = await _f.AsAsync(await _f.CreateTenantAsync());
        await ManualTestAsync(admin, "OPS-MANUAL", "Показник з ручною верифікацією");
        var first = await ReceivedOrderAsync(admin, "Верифікаційна", "OPS-MANUAL", null);
        var second = await ReceivedOrderAsync(admin, "Медсестринська", "OPS-MANUAL", null);
        Assert.Equal("RESULTED", S((await Json(await tech.PutAsJsonAsync($"/api/v1/lab/results/{first.TestId}", new { numericValue = 5.4 })))["status"]));
        Assert.Equal("RESULTED", S((await Json(await tech.PutAsJsonAsync($"/api/v1/lab/results/{second.TestId}", new { numericValue = 5.5 })))["status"]));

        await Problem(await tech.PostAsJsonAsync($"/api/v1/lab/results/{first.TestId}/verify", new { comment = "Перевірено лаборантом" }), HttpStatusCode.Forbidden);
        Assert.False(HasAction(await Json(await tech.GetAsync($"/api/v1/lab/results/{first.TestId}")), "VERIFY"));
        await Problem(await tech.PutAsJsonAsync(SettingsUrl, new { requireDoctorVerification = false }), HttpStatusCode.Forbidden);

        await WithRules(admin, new { requireDoctorVerification = false }, async () =>
        {
            Assert.True(HasAction(await Json(await tech.GetAsync($"/api/v1/lab/results/{first.TestId}")), "VERIFY"));
            var verified = await Json(await tech.PostAsJsonAsync($"/api/v1/lab/results/{first.TestId}/verify", new { comment = "Перевірено лаборантом" }));
            Assert.Equal("VERIFIED", S(verified["status"]));
            await Problem(await nurse.PostAsJsonAsync($"/api/v1/lab/results/{second.TestId}/verify", new { comment = "Перевірено" }), HttpStatusCode.Forbidden);
            Assert.True((await Json(await otherTenant.GetAsync(SettingsUrl)))["requireDoctorVerification"]!.GetValue<bool>());
        });
        Assert.True((await Json(await admin.GetAsync(SettingsUrl)))["requireDoctorVerification"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Released_order_lock_refuses_reopen_and_analyzer_results_and_stays_in_its_tenant()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var tech = _f.As(DemoDataSeeder.Technician);
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var otherTenant = await _f.AsAsync(await _f.CreateTenantAsync());
        await ManualTestAsync(admin, "OPS-LOCKED", "Показник закритого замовлення");
        var (analyzerId, connector) = await AnalyzerAsync(admin, "OPS-LOCK", 5111, "OPS-L", "OPS-LOCKED");
        var order = await ReceivedOrderAsync(admin, "Закрита", "OPS-LOCKED", null);
        Assert.Equal("RESULTED", S((await Json(await tech.PutAsJsonAsync($"/api/v1/lab/results/{order.TestId}", new { numericValue = 5.2 })))["status"]));
        Assert.Equal("VERIFIED", S((await Json(await doctor.PostAsJsonAsync($"/api/v1/lab/results/{order.TestId}/verify", new { comment = "Перевірено лікарем" })))["status"]));
        Assert.Equal("RELEASED", S((await Json(await doctor.PostAsJsonAsync($"/api/v1/lab/orders/{order.OrderId}/release", new { })))["status"]));
        var valueBefore = (await Json(await doctor.GetAsync($"/api/v1/lab/results/{order.TestId}")))["numericValue"]!.GetValue<double>();
        await Problem(await tech.PutAsJsonAsync(SettingsUrl, new { lockClosedOrders = true }), HttpStatusCode.Forbidden);

        await WithRules(admin, new { lockClosedOrders = true }, async () =>
        {
            Assert.False(HasAction(await Json(await doctor.GetAsync($"/api/v1/lab/orders/{order.OrderId}")), "REOPEN"));
            var refused = await Problem(await doctor.PostAsJsonAsync($"/api/v1/lab/orders/{order.OrderId}/reopen", new { reason = "Виправлення результату" }), HttpStatusCode.Conflict);
            Assert.Equal("ORDER_CLOSED", S(refused["code"]));
            Assert.Contains("закрите", S(refused["detail"]));
            var batch = await Json(await SendResults(connector, analyzerId, (order.Barcode, "OPS-L", "7.7")));
            Assert.Equal(0, batch["matched"]!.GetValue<int>());
            Assert.Contains("закрите", S(Assert.Single(batch["unmatched"]!.AsArray())!["reason"]));
            Assert.Equal(valueBefore, (await Json(await doctor.GetAsync($"/api/v1/lab/results/{order.TestId}")))["numericValue"]!.GetValue<double>());
            Assert.False((await Json(await otherTenant.GetAsync(SettingsUrl)))["lockClosedOrders"]!.GetValue<bool>());
        });

        Assert.True(HasAction(await Json(await doctor.GetAsync($"/api/v1/lab/orders/{order.OrderId}")), "REOPEN"));
        var reopened = await Json(await doctor.PostAsJsonAsync($"/api/v1/lab/orders/{order.OrderId}/reopen", new { reason = "Виправлення результату" }));
        Assert.Equal("IN_PROGRESS", S(reopened["status"]));
    }

    [Fact]
    public async Task Analyzer_result_of_an_order_older_than_the_window_is_not_attached_and_zero_means_no_limit()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var tech = _f.As(DemoDataSeeder.Technician);
        var otherTenant = await _f.AsAsync(await _f.CreateTenantAsync());
        var (analyzerId, connector) = await AnalyzerAsync(admin, "OPS-WINDOW", 5112, "OPS-W", "GLU");
        var old = await ReceivedOrderAsync(admin, "Давня", "GLU", OldOrderAt);
        var fresh = await ReceivedOrderAsync(admin, "Свіжа", "GLU", null);

        var invalid = await Problem(await admin.PutAsJsonAsync(SettingsUrl, new { resultAcceptWindowDays = 366 }), HttpStatusCode.BadRequest);
        Assert.NotNull(invalid["errors"]!["resultAcceptWindowDays"]);
        await Problem(await tech.PutAsJsonAsync(SettingsUrl, new { resultAcceptWindowDays = 30 }), HttpStatusCode.Forbidden);

        await WithRules(admin, new { resultAcceptWindowDays = 30 }, async () =>
        {
            var batch = await Json(await SendResults(connector, analyzerId, (old.Barcode, "OPS-W", "5.3"), (fresh.Barcode, "OPS-W", "5.4")));
            Assert.Equal(1, batch["matched"]!.GetValue<int>());
            var unmatched = Assert.Single(batch["unmatched"]!.AsArray())!;
            Assert.Equal(old.Barcode, S(unmatched["barcode"]));
            Assert.Contains("30 діб", S(unmatched["reason"]));
            Assert.Contains("вікном прийому", S(unmatched["reason"]));
            Assert.Null((await Json(await admin.GetAsync($"/api/v1/lab/results/{old.TestId}")))["numericValue"]);
            Assert.NotNull((await Json(await admin.GetAsync($"/api/v1/lab/results/{fresh.TestId}")))["numericValue"]);
            Assert.Contains((await Json(await admin.GetAsync("/api/v1/lab/results/unmatched"))).AsArray(), u => S(u!["barcode"]) == old.Barcode);
            Assert.Equal(0, (await Json(await otherTenant.GetAsync(SettingsUrl)))["resultAcceptWindowDays"]!.GetValue<int>());
        });

        var again = await Json(await SendResults(connector, analyzerId, (old.Barcode, "OPS-W", "5.3")));
        Assert.Equal(1, again["matched"]!.GetValue<int>());
        Assert.NotNull((await Json(await admin.GetAsync($"/api/v1/lab/results/{old.TestId}")))["numericValue"]);
    }
}
