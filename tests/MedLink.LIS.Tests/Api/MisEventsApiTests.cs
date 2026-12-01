using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class MisEventsApiTests
{
    private const string Lab = "/api/v1/lab";
    private const string Dict = "/api/v1/lab/dictionaries";
    private const string Secret = "test-mis-secret";
    private readonly LisApiFactory _f;
    public MisEventsApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Technician => _f.As(DemoDataSeeder.Technician);
    private HttpClient Registrar => _f.As(DemoDataSeeder.Registrar);

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly Queue<HttpStatusCode> _answers;
        public List<(Dictionary<string, string> Headers, string Body)> Requests { get; } = new();
        public ScriptedHandler(params HttpStatusCode[] answers) => _answers = new Queue<HttpStatusCode>(answers);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value));
            Requests.Add((headers, await request.Content!.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(_answers.Dequeue());
        }
    }

    private sealed class Factory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;
        public Factory(HttpMessageHandler handler) => _handler = handler;
        public HttpClient CreateClient(string name) => new(_handler, false);
    }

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

    private async Task<LabMisEventLog> EventAsync(string tenantId, string id)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, () => db.MisEvents.AsNoTracking().SingleAsync(e => e.Id == id));
    }

    private MisDeliveryEngine Engine(MisDeliveryOptions options, HttpMessageHandler handler) =>
        new(_f.Services.GetRequiredService<IServiceScopeFactory>(), options, new Factory(handler), NullLogger<MisDeliveryEngine>.Instance);

    private static MisDeliveryOptions Webhook() => new() { Mode = "Webhook", Url = "http://mis.test/lab-events", AllowHttp = true, AllowInternal = true, Secret = Secret, BackoffBaseSeconds = 30, MaxAttempts = 8 };

    [Fact]
    public async Task Mis_event_is_retried_after_503_with_the_same_id_signed_body_and_delivered_in_its_tenant_only()
    {
        var tenant = await _f.CreateTenantAsync();
        var other = await _f.CreateTenantAsync();
        const string eventId = "0c250000-0000-4000-8000-000000000401", otherId = "0c250000-0000-4000-8000-000000000402", badId = "0c250000-0000-4000-8000-000000000403";
        var at = new DateTime(2026, 11, 23, 8, 0, 0, DateTimeKind.Utc);
        await InTenantAsync(tenant.TenantId, db =>
        {
            db.MisEvents.Add(new LabMisEventLog { Id = eventId, OrderId = "0c250000-0000-4000-8000-000000000410", MisReferralId = "0c250000-0000-4000-8000-000000000411", Event = MisEvents.ResultReady, Payload = "{\"interventionCode\":\"G25E-CBC\"}", At = at });
            return Task.CompletedTask;
        });
        await InTenantAsync(other.TenantId, db =>
        {
            db.MisEvents.Add(new LabMisEventLog { Id = otherId, Event = MisEvents.Received, Payload = "{}", At = at });
            return Task.CompletedTask;
        });

        var off = new ScriptedHandler();
        await Engine(new MisDeliveryOptions(), off).RunDueAsync(at, default, tenant.TenantId);
        var notConfigured = await EventAsync(tenant.TenantId, eventId);
        Assert.Equal(MisDeliveryStatuses.NotConfigured, notConfigured.Status);
        Assert.Equal("Доставку подій у МІС не налаштовано", notConfigured.LastError);
        Assert.Empty(off.Requests);

        var handler = new ScriptedHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        var engine = Engine(Webhook(), handler);
        await engine.RunDueAsync(at, default, tenant.TenantId);
        var afterFirst = await EventAsync(tenant.TenantId, eventId);
        Assert.Equal(MisDeliveryStatuses.Queued, afterFirst.Status);
        Assert.Equal(1, afterFirst.Attempts);
        Assert.Equal(503, afterFirst.HttpStatus);
        Assert.Equal("МІС повернув помилку 503", afterFirst.LastError);
        Assert.Equal(at.AddSeconds(30), afterFirst.NextAttemptAt);

        await engine.RunDueAsync(at.AddSeconds(10), default, tenant.TenantId);
        Assert.Single(handler.Requests);

        await engine.RunDueAsync(at.AddSeconds(31), default, tenant.TenantId);
        var delivered = await EventAsync(tenant.TenantId, eventId);
        Assert.Equal(MisDeliveryStatuses.Delivered, delivered.Status);
        Assert.Equal(2, delivered.Attempts);
        Assert.Equal(200, delivered.HttpStatus);
        Assert.Null(delivered.LastError);
        Assert.Equal(2, handler.Requests.Count);
        foreach (var (headers, body) in handler.Requests)
        {
            Assert.Equal(eventId, headers["X-MedLink-Event-Id"]);
            Assert.Equal(eventId, headers["Idempotency-Key"]);
            Assert.Equal(MisEvents.ResultReady, headers["X-MedLink-Event"]);
            Assert.Equal(MisSignature.Sign(Secret, headers["X-MedLink-Timestamp"], body), headers["X-MedLink-Signature"]);
            var json = JsonNode.Parse(body)!;
            Assert.Equal(eventId, S(json["id"]));
            Assert.Equal("G25E-CBC", S(json["payload"]!["interventionCode"]));
            Assert.Equal(at.ToString("o"), S(json["occurredAt"]));
        }
        Assert.Equal(handler.Requests[0].Body, handler.Requests[1].Body);
        Assert.Equal(MisDeliveryStatuses.Queued, (await EventAsync(other.TenantId, otherId)).Status);

        await InTenantAsync(tenant.TenantId, db =>
        {
            db.MisEvents.Add(new LabMisEventLog { Id = badId, Event = MisEvents.Completed, Payload = "{}", At = at });
            return Task.CompletedTask;
        });
        var rejecting = new ScriptedHandler(HttpStatusCode.BadRequest);
        await Engine(Webhook(), rejecting).RunDueAsync(at, default, tenant.TenantId);
        var failed = await EventAsync(tenant.TenantId, badId);
        Assert.Equal(MisDeliveryStatuses.Failed, failed.Status);
        Assert.Null(failed.NextAttemptAt);
        Assert.Single(rejecting.Requests);
    }

    [Fact]
    public async Task Mis_receiver_in_internal_network_or_over_http_is_blocked_without_a_request()
    {
        var tenant = await _f.CreateTenantAsync();
        const string internalId = "0c250000-0000-4000-8000-0000000004a1", httpId = "0c250000-0000-4000-8000-0000000004a2";
        var at = new DateTime(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);
        await InTenantAsync(tenant.TenantId, db =>
        {
            db.MisEvents.Add(new LabMisEventLog { Id = internalId, Event = MisEvents.Received, Payload = "{}", At = at });
            return Task.CompletedTask;
        });
        var handler = new ScriptedHandler(HttpStatusCode.OK);
        await Engine(new MisDeliveryOptions { Mode = "Webhook", Url = "https://169.254.169.254/latest", Secret = Secret }, handler).RunDueAsync(at, default, tenant.TenantId);
        var blocked = await EventAsync(tenant.TenantId, internalId);
        Assert.Equal(MisDeliveryStatuses.Failed, blocked.Status);
        Assert.Contains("внутрішню мережу", blocked.LastError);

        await InTenantAsync(tenant.TenantId, db =>
        {
            db.MisEvents.Add(new LabMisEventLog { Id = httpId, Event = MisEvents.Received, Payload = "{}", At = at });
            return Task.CompletedTask;
        });
        await Engine(new MisDeliveryOptions { Mode = "Webhook", Url = "http://mis.example.org/lab-events", Secret = Secret }, handler).RunDueAsync(at, default, tenant.TenantId);
        Assert.Contains("https", (await EventAsync(tenant.TenantId, httpId)).LastError);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Mis_referral_events_reach_the_event_log_on_receipt_and_release_and_are_listed_and_retried_by_right_in_their_tenant()
    {
        var admin = Admin;
        await Json(await admin.PostAsJsonAsync($"{Dict}/tests", new
        { labSectionId = "05ec0000-0000-0000-0000-000000000001",
            code = "G25EGLU", name = "Глюкоза G25E", unit = "ммоль/л", category = "BIOCHEM", price = 50.0,
            biomaterialTypeId = (await Json(await admin.GetAsync($"{Dict}/biomaterials?pageSize=1")))["items"]![0]!["id"]!.GetValue<int>(),
            tubeTypeId = (await Json(await admin.GetAsync($"{Dict}/tube-types?pageSize=1")))["items"]![0]!["id"]!.GetValue<int>()
        }));
        await InTenantAsync(_f.TenantId, db =>
        {
            db.Interventions.Add(new LabEhealthIntervention { Id = "0c250000-0000-4000-8000-000000000421", Code = "G25E-GLU", Name = "Глюкоза крові G25E", Category = "laboratory_procedure" });
            return Task.CompletedTask;
        });
        await Json(await admin.PostAsJsonAsync($"{Lab}/intervention-map", new { interventionId = "G25E-GLU", testIds = new[] { "G25EGLU" }, indicatorSelectionMode = SelectionModes.Fixed }));
        var patient = await Json(await admin.PostAsJsonAsync($"{Lab}/patients", new { lastName = "Подієва", firstName = "Ірина", birthDate = "1990-01-15", gender = "F" }));
        var referral = await Json(await Doctor.PostAsJsonAsync($"{Lab}/mis/referrals", new
        {
            misReferralId = "0c250000-0000-4000-8000-000000000422", referralNumber = "НП-G25E-1", context = "INPATIENT", priority = "CITO", patientId = S(patient["id"]), doctorId = DemoDataSeeder.Doctor,
            items = new[] { new { interventionCode = "G25E-GLU", indicators = Array.Empty<string>() } }
        }));
        var orderId = S(referral["orderId"]);
        var order = await Json(await Doctor.GetAsync($"{Lab}/orders/{orderId}"));
        var barcode = S(order["samples"]![0]!["barcode"]);
        var testId = S(order["tests"]![0]!["id"]);
        await Json(await admin.PostAsJsonAsync($"{Lab}/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        await Json(await admin.PostAsJsonAsync($"{Lab}/samples/{barcode}/receive", new { }));
        await Json(await Technician.PutAsJsonAsync($"{Lab}/results/{testId}", new { numericValue = 5.2 }));
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/results/{testId}/verify", new { comment = "Перевірено" }));
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/orders/{orderId}/release", new { }));

        var after = await Json(await Technician.GetAsync($"{Lab}/mis/referrals/{orderId}"));
        Assert.Equal(new[] { MisEvents.Received, MisEvents.ResultReady, MisEvents.Completed }, after["events"]!.AsArray().Select(e => S(e!["event"])).ToArray());
        Assert.Equal("DONE", S(after["items"]![0]!["status"]));
        Assert.Equal("Виконано", S(after["misStatus"]));

        var byReferral = await Json(await Registrar.GetAsync($"{Lab}/mis-events?search=0c250000-0000-4000-8000-000000000422"));
        var rows = byReferral["items"]!.AsArray().Select(r => r!).ToList();
        Assert.Equal(3, rows.Count);
        Assert.All(rows, r => { Assert.Equal(orderId, S(r["orderId"])); Assert.Equal(S(order["orderNumber"]), S(r["orderNumber"])); });
        Assert.Contains(rows, r => S(r["event"]) == MisEvents.ResultReady && S(r["eventLabel"]) == "Результат готовий");
        await Denied(await Technician.GetAsync($"{Lab}/mis-events"), nameof(ApplicationOperations.MisEventsRead));
        var status = await Json(await Doctor.GetAsync($"{Lab}/mis-events/status"));
        Assert.False(status["configured"]!.GetValue<bool>());
        Assert.Equal("Disabled", S(status["mode"]));
        await Denied(await Technician.GetAsync($"{Lab}/mis-events/status"), nameof(ApplicationOperations.MisEventsRead));

        var completedId = S(rows.First(r => S(r["event"]) == MisEvents.Completed)["id"]);
        await Problem(await Doctor.PostAsync($"{Lab}/mis-events/{completedId}/retry", null), HttpStatusCode.Conflict);
        await InTenantAsync(_f.TenantId, async db =>
        {
            var e = await db.MisEvents.FirstAsync(x => x.Id == completedId);
            e.Status = MisDeliveryStatuses.Failed; e.Attempts = 8; e.LastError = "МІС повернув помилку 500";
        });
        await Denied(await Technician.PostAsync($"{Lab}/mis-events/{completedId}/retry", null), nameof(ApplicationOperations.MisEventRetry));
        var otherTenant = await _f.AsAsync(await _f.CreateTenantAsync());
        await Problem(await otherTenant.PostAsync($"{Lab}/mis-events/{completedId}/retry", null), HttpStatusCode.NotFound);
        Assert.Empty((await Json(await otherTenant.GetAsync($"{Lab}/mis-events?search=0c250000-0000-4000-8000-000000000422")))["items"]!.AsArray());
        var retried = await Json(await Registrar.PostAsync($"{Lab}/mis-events/{completedId}/retry", null));
        Assert.Equal(MisDeliveryStatuses.Queued, S(retried["status"]));
        var reset = await EventAsync(_f.TenantId, completedId);
        Assert.Equal(0, reset.Attempts);
        Assert.Null(reset.LastError);
        Assert.NotNull(reset.NextAttemptAt);
    }
}
