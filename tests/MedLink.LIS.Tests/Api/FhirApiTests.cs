// HL7 FHIR R4 (/fhir/r4) і екран «Інтеграції»: прийом замовлення transaction Bundle, ідемпотентність, скасування, DiagnosticReport з Observation,
// валідація SDK, підписка rest-hook до тестового приймача, вебхуки подій з підписом HMAC, тестова подія й повтор доставки, відмова без ключа.
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Hl7.Fhir.Model;
using Hl7.Fhir.Serialization;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services.Fhir;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.LabFlow;
using Task = System.Threading.Tasks.Task;

namespace MedLink.LIS.Tests.Api;

/// <summary>Мінімальний HTTP-приймач на 127.0.0.1 (адреса МІС у довірених хостах Lab:Fhir:TrustedHosts).</summary>
public sealed class TestReceiver : IDisposable
{
    public sealed record Request(string Method, string Path, Dictionary<string, string> Headers, string Body);

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    public List<Request> Requests { get; } = new();
    public int StatusCode { get; set; } = 200;
    public int Port { get; }
    public string Url(string path = "") => $"http://127.0.0.1:{Port}{path}";

    public TestReceiver()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = System.Threading.Tasks.Task.Run(LoopAsync);
    }

    private async Task LoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_cts.Token); } catch { return; }
            _ = System.Threading.Tasks.Task.Run(() => HandleAsync(client));
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using (client)
        {
            var stream = client.GetStream();
            var buffer = new List<byte>();
            var chunk = new byte[8192];
            int headerEnd = -1;
            while (headerEnd < 0)
            {
                var n = await stream.ReadAsync(chunk);
                if (n == 0) return;
                buffer.AddRange(chunk.Take(n));
                headerEnd = IndexOf(buffer, "\r\n\r\n"u8.ToArray());
            }
            var head = Encoding.ASCII.GetString(buffer.Take(headerEnd).ToArray()).Split("\r\n");
            var parts = head[0].Split(' ');
            var headers = head.Skip(1).Select(h => h.Split(':', 2)).Where(h => h.Length == 2).GroupBy(h => h[0].Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First()[1].Trim(), StringComparer.OrdinalIgnoreCase);
            var length = headers.TryGetValue("Content-Length", out var cl) ? int.Parse(cl) : 0;
            while (buffer.Count - headerEnd - 4 < length)
            {
                var n = await stream.ReadAsync(chunk);
                if (n == 0) break;
                buffer.AddRange(chunk.Take(n));
            }
            var body = Encoding.UTF8.GetString(buffer.Skip(headerEnd + 4).Take(length).ToArray());
            lock (Requests) Requests.Add(new Request(parts[0], parts[1], headers, body));
            var code = StatusCode;
            var resp = Encoding.ASCII.GetBytes($"HTTP/1.1 {code} {(code < 400 ? "OK" : "Error")}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(resp);
        }
    }

    private static int IndexOf(List<byte> data, byte[] pattern)
    {
        for (var i = 0; i <= data.Count - pattern.Length; i++)
        {
            var ok = true;
            for (var j = 0; j < pattern.Length && ok; j++) ok = data[i + j] == pattern[j];
            if (ok) return i;
        }
        return -1;
    }

    public void Dispose() { _cts.Cancel(); _listener.Stop(); }
}

public sealed class FhirApiFactory : LisApiFactory
{
    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?>
    {
        ["Lab:Fhir:TrustedHosts:0"] = "127.0.0.1", ["Lab:Fhir:AllowHttp"] = "true", ["Lab:Fhir:PublicBaseUrl"] = "http://lis.test/fhir/r4"
    };
}

public class FhirApiTests : IClassFixture<FhirApiFactory>, IDisposable
{
    private const string Lab = "/api/v1/lab";
    private const string Fhir = "/fhir/r4";
    private const string MisSystem = "http://mis.test/fhir/sid/service-request";
    private readonly FhirApiFactory _f;
    private readonly TestReceiver _receiver = new();

    public FhirApiTests(FhirApiFactory f) => _f = f;
    public void Dispose() => _receiver.Dispose();

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    private async Task<(string ClientId, string Key)> NewClientAsync(string scope = "OWN")
    {
        var r = await Json(await Admin.PostAsJsonAsync($"{Lab}/integrations/clients", new { name = "МІС " + Guid.NewGuid().ToString("N")[..6], scope }));
        var key = r["key"]!.GetValue<string>();
        Assert.StartsWith("mlf_", key);
        return (r["id"]!.GetValue<string>(), key);
    }

    private HttpClient FhirClient(string key)
    {
        var c = _f.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/fhir+json"));
        return c;
    }

    private static StringContent Body(Resource r) => new(r.ToJson(), Encoding.UTF8, "application/fhir+json");

    private static async Task<T> Read<T>(HttpResponseMessage r, HttpStatusCode? expected = null) where T : Resource
    {
        var text = await r.Content.ReadAsStringAsync();
        if (expected != null) Assert.True(r.StatusCode == expected, $"очікувався {(int)expected}, отримано {(int)r.StatusCode}: {text}");
        else Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {text}");
        Assert.StartsWith("application/fhir+json", r.Content.Headers.ContentType!.ToString());
        // відповідь розбирається SDK у строгому режимі — тобто відповідає специфікації R4
        var res = FhirJsonDeserializer.STRICT.DeserializeResource(text);
        return Assert.IsType<T>(res);
    }

    private static Bundle OrderBundle(string identifier, string lastName, params string[] codes)
    {
        var b = new Bundle { Type = Bundle.BundleType.Transaction };
        var patientUrl = "urn:uuid:" + Guid.NewGuid();
        var p = new Patient { BirthDate = "1980-03-04", Gender = AdministrativeGender.Female };
        p.Name.Add(new HumanName { Family = lastName, Given = new[] { "Олена" } });
        p.Identifier.Add(new Identifier("http://mis.test/fhir/sid/patient", Guid.NewGuid().ToString("N")[..10]));
        b.Entry.Add(new Bundle.EntryComponent { FullUrl = patientUrl, Resource = p, Request = new Bundle.RequestComponent { Method = Bundle.HTTPVerb.POST, Url = "Patient" } });
        foreach (var code in codes)
        {
            var sr = new ServiceRequest { Status = RequestStatus.Active, Intent = RequestIntent.Order, Subject = new ResourceReference(patientUrl), Requisition = new Identifier(MisSystem, identifier) };
            sr.Identifier.Add(new Identifier(MisSystem, identifier + "-" + code));
            sr.Code = new CodeableConcept(FhirSystems.TestCode, code);
            b.Entry.Add(new Bundle.EntryComponent { FullUrl = "urn:uuid:" + Guid.NewGuid(), Resource = sr, Request = new Bundle.RequestComponent { Method = Bundle.HTTPVerb.POST, Url = "ServiceRequest" } });
        }
        return b;
    }

    private async Task<(string OrderId, List<string> RequestIds)> CreateOrderAsync(HttpClient fhir, string identifier, params string[] codes)
    {
        var resp = await Read<Bundle>(await fhir.PostAsync(Fhir, Body(OrderBundle(identifier, "Фхірова" + Guid.NewGuid().ToString("N")[..5], codes))));
        Assert.Equal(Bundle.BundleType.TransactionResponse, resp.Type);
        var srs = resp.Entry.Select(e => e.Resource).OfType<ServiceRequest>().ToList();
        Assert.Equal(codes.Length, srs.Count);
        var orderNumber = srs[0].Identifier.First(i => i.System == FhirSystems.OrderNumber).Value;
        var orderId = await _f.InTenantAsync(db => db.Orders.Where(o => o.OrderNumber == orderNumber).Select(o => o.Id).SingleAsync());
        return (orderId, srs.Select(s => s.Id).ToList());
    }

    /// <summary>Пробірки забрано й прийнято, результати введено й верифіковано, замовлення видано.</summary>
    private async Task ReleaseAsync(string orderId, params (string Code, double Value)[] values)
    {
        var detail = await Json(await Admin.GetAsync($"{Lab}/orders/{orderId}"));
        foreach (var b in detail["samples"]!.AsArray().Select(s => s!["barcode"]!.GetValue<string>()))
        {
            await Json(await Admin.PostAsJsonAsync($"{Lab}/samples/{b}/collect", new { volumeMl = 4.0 }));
            await Json(await Admin.PostAsJsonAsync($"{Lab}/samples/{b}/receive", new { }));
        }
        var map = detail["tests"]!.AsArray().ToDictionary(t => t!["testCode"]!.GetValue<string>(), t => t!["id"]!.GetValue<string>());
        var flow = new FlowOrder(orderId, detail["patientId"]?.GetValue<string>() ?? "", new(), map);
        foreach (var (code, value) in values) await MisLabKit.EnterVerified(_f, flow, code, value);
        await Json(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Lab}/orders/{orderId}/release", new { }));
    }

    private Task<int> RunDeliveryAsync() =>
        _f.Services.GetRequiredService<IntegrationDeliveryEngine>().RunDueAsync(DateTime.UtcNow.AddMinutes(1), default, _f.TenantId);

    [Fact]
    public async Task Without_a_key_or_with_a_wrong_key_requests_are_refused_with_operation_outcome_and_metadata_is_public()
    {
        var anon = _f.CreateClient();
        var r = await anon.GetAsync($"{Fhir}/DiagnosticReport");
        var outcome = await Read<OperationOutcome>(r, HttpStatusCode.Unauthorized);
        Assert.Equal(OperationOutcome.IssueType.Login, outcome.Issue[0].Code);

        var wrong = await FhirClient("mlf_" + Guid.NewGuid().ToString("N")).GetAsync($"{Fhir}/Patient?identifier=x");
        await Read<OperationOutcome>(wrong, HttpStatusCode.Unauthorized);

        var cs = await Read<CapabilityStatement>(await anon.GetAsync($"{Fhir}/metadata"));
        Assert.Equal(FHIRVersion.N4_0_1, cs.FhirVersion);
        Assert.Contains(cs.Rest[0].Resource, x => x.Type == "DiagnosticReport");
        Assert.Contains(cs.Rest[0].Resource, x => x.Type == "Subscription");

        // ключ FHIR не відкриває портал партнера
        var (_, key) = await NewClientAsync();
        var partner = _f.CreateClient();
        partner.DefaultRequestHeaders.Add("X-MedLink-Partner-Key", key);
        Assert.False((await partner.GetAsync($"{Lab}/partner/me")).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Transaction_bundle_creates_one_order_and_resending_it_is_idempotent()
    {
        var (_, key) = await NewClientAsync();
        var fhir = FhirClient(key);
        var ident = "REF-" + Guid.NewGuid().ToString("N")[..8];
        var (orderId, srIds) = await CreateOrderAsync(fhir, ident, "GLU", "K");
        Assert.Equal(2, srIds.Distinct().Count());
        var tests = await _f.InTenantAsync(db => db.OrderTests.Where(t => t.OrderId == orderId).Select(t => t.Test!.Code).ToListAsync());
        Assert.Contains("GLU", tests);
        Assert.Contains("K", tests);

        // повтор того самого Bundle — нових замовлень немає, ті самі ServiceRequest
        var again = await Read<Bundle>(await fhir.PostAsync(Fhir, Body(OrderBundle(ident, "Інша", "GLU", "K"))));
        Assert.All(again.Entry.Where(e => e.Resource is ServiceRequest), e => Assert.StartsWith("200", e.Response.Status));
        Assert.Equal(srIds.OrderBy(x => x), again.Entry.Select(e => e.Resource).OfType<ServiceRequest>().Select(s => s.Id).OrderBy(x => x));
        Assert.Equal(1, await _f.InTenantAsync(db => db.FhirServiceRequests.Where(s => s.IdentifierValue == ident + "-GLU").Select(s => s.OrderId).Distinct().CountAsync()));

        // пошук за identifier і читання
        var found = await Read<Bundle>(await fhir.GetAsync($"{Fhir}/ServiceRequest?identifier={Uri.EscapeDataString(MisSystem + "|" + ident + "-K")}"));
        Assert.Equal(1, found.Total);
        await Read<ServiceRequest>(await fhir.GetAsync($"{Fhir}/ServiceRequest/{srIds[0]}"));

        // інший клієнт з областю OWN замовлення не бачить
        var (_, other) = await NewClientAsync();
        await Read<OperationOutcome>(await FhirClient(other).GetAsync($"{Fhir}/ServiceRequest/{srIds[0]}"), HttpStatusCode.NotFound);
        await Read<OperationOutcome>(await FhirClient(other).GetAsync($"{Fhir}/DiagnosticReport/{orderId}"), HttpStatusCode.NotFound);

        // звернення записано в журнал
        var calls = await Json(await Admin.GetAsync($"{Lab}/integrations/calls"));
        Assert.Contains(calls.AsArray(), c => (string?)c!["method"] == "POST" && (int?)c["status"] == 200);
    }

    [Fact]
    public async Task Revoked_service_request_cancels_the_order_tests()
    {
        var (_, key) = await NewClientAsync();
        var fhir = FhirClient(key);
        var (orderId, srIds) = await CreateOrderAsync(fhir, "REV-" + Guid.NewGuid().ToString("N")[..8], "GLU");
        var sr = await Read<ServiceRequest>(await fhir.GetAsync($"{Fhir}/ServiceRequest/{srIds[0]}"));
        sr.Status = RequestStatus.Revoked;
        var revoked = await Read<ServiceRequest>(await fhir.PutAsync($"{Fhir}/ServiceRequest/{srIds[0]}", Body(sr)));
        Assert.Equal(RequestStatus.Revoked, revoked.Status);
        var statuses = await _f.InTenantAsync(db => db.OrderTests.Where(t => t.OrderId == orderId).Select(t => t.Status).ToListAsync());
        Assert.All(statuses, s => Assert.Equal(MedLink.LIS.Api.Data.Entities.OrderTestStatuses.Rejected, s));
    }

    [Fact]
    public async Task Invalid_resources_are_rejected_by_sdk_validation_with_operation_outcome()
    {
        var (_, key) = await NewClientAsync();
        var fhir = FhirClient(key);
        // невідомий елемент — строгий розбір SDK
        var bad = await fhir.PostAsync($"{Fhir}/ServiceRequest", new StringContent("{\"resourceType\":\"ServiceRequest\",\"status\":\"active\",\"intent\":\"order\",\"foo\":1}", Encoding.UTF8, "application/fhir+json"));
        var o1 = await Read<OperationOutcome>(bad, HttpStatusCode.BadRequest);
        Assert.NotEmpty(o1.Issue);
        // відсутні обов'язкові status/intent/subject — валідація SDK
        var sr = new ServiceRequest();
        sr.Identifier.Add(new Identifier(MisSystem, "X1"));
        var o2 = await Read<OperationOutcome>(await fhir.PostAsync($"{Fhir}/ServiceRequest", Body(sr)), HttpStatusCode.BadRequest);
        // строгий розбір SDK відхиляє ресурс без обов'язкового intent ще до доменної валідації
        Assert.Contains(o2.Issue, i => (i.Diagnostics ?? "").Contains("intent"));
        // невідомий код дослідження
        var unknown = OrderBundle("UNK-" + Guid.NewGuid().ToString("N")[..6], "Невідома", "NO_SUCH_TEST");
        await Read<OperationOutcome>(await fhir.PostAsync(Fhir, Body(unknown)), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Released_order_is_a_final_diagnostic_report_with_observations_ucum_and_pdf_link()
    {
        var (_, key) = await NewClientAsync();
        var fhir = FhirClient(key);
        var (orderId, srIds) = await CreateOrderAsync(fhir, "DR-" + Guid.NewGuid().ToString("N")[..8], "GLU");
        var registered = await Read<DiagnosticReport>(await fhir.GetAsync($"{Fhir}/DiagnosticReport/{orderId}"));
        Assert.Equal(DiagnosticReport.DiagnosticReportStatus.Registered, registered.Status);
        Assert.Empty(registered.Result);

        await ReleaseAsync(orderId, ("GLU", 5.4));
        var bundle = await Read<Bundle>(await fhir.GetAsync($"{Fhir}/DiagnosticReport?based-on=ServiceRequest/{srIds[0]}&_include=DiagnosticReport:result"));
        Assert.Equal(1, bundle.Total);
        var report = bundle.Entry.Select(e => e.Resource).OfType<DiagnosticReport>().Single();
        Assert.Equal(DiagnosticReport.DiagnosticReportStatus.Final, report.Status);
        Assert.Contains(report.BasedOn, r => r.Reference == "ServiceRequest/" + srIds[0]);
        Assert.Equal("http://lis.test/fhir/r4/Binary/" + orderId, report.PresentedForm.Single().Url);
        var obs = bundle.Entry.Where(e => e.Search.Mode == Bundle.SearchEntryMode.Include).Select(e => e.Resource).OfType<Observation>().Single();
        Assert.Equal(ObservationStatus.Final, obs.Status);
        var q = Assert.IsType<Quantity>(obs.Value);
        Assert.Equal(5.4m, q.Value);
        Assert.Equal("http://unitsofmeasure.org", q.System);
        Assert.Equal("mmol/L", q.Code);
        Assert.NotEmpty(obs.ReferenceRange);
        Assert.Empty(FhirJson.Validate(report));
        Assert.Empty(FhirJson.Validate(obs));

        var byPatient = await Read<Bundle>(await fhir.GetAsync($"{Fhir}/Observation?subject={report.Subject.Reference}&_lastUpdated=ge{DateTime.UtcNow.AddHours(-1):yyyy-MM-ddTHH:mm:ss}Z"));
        Assert.Contains(byPatient.Entry, e => e.Resource.Id == obs.Id);

        var pdf = await fhir.GetAsync($"{Fhir}/Binary/{orderId}");
        Assert.True(pdf.IsSuccessStatusCode);
        Assert.Equal("application/fhir+json; charset=utf-8", pdf.Content.Headers.ContentType!.ToString());
        var binary = await Read<Binary>(pdf);
        Assert.NotEmpty(binary.Data);
    }

    [Fact]
    public async Task Lis_order_without_fhir_requests_is_visible_as_service_request_for_all_scope_client()
    {
        var flow = await ReceivedOrder(_f, new[] { "GLU" });
        var number = await _f.InTenantAsync(db => db.Orders.Where(o => o.Id == flow.OrderId).Select(o => o.OrderNumber).SingleAsync());

        var (_, allKey) = await NewClientAsync("ALL");
        var fhir = FhirClient(allKey);
        var bySubject = await Read<Bundle>(await fhir.GetAsync($"{Fhir}/ServiceRequest?subject=Patient/{flow.PatientId}"));
        Assert.True(bySubject.Total > 0);
        var sr = bySubject.Entry.Select(e => e.Resource).OfType<ServiceRequest>().Single(s => s.Id == flow.OrderId);
        Assert.Contains(sr.Identifier, i => i.System == FhirSystems.OrderNumber && i.Value == number);
        Assert.Empty(FhirJson.Validate(sr));

        await Read<ServiceRequest>(await fhir.GetAsync($"{Fhir}/ServiceRequest/{flow.OrderId}"));
        var byNumber = await Read<Bundle>(await fhir.GetAsync($"{Fhir}/ServiceRequest?identifier={Uri.EscapeDataString(FhirSystems.OrderNumber + "|" + number)}"));
        Assert.Equal(1, byNumber.Total);

        // результати замовлення знаходяться за based-on синтетичного запиту
        await MisLabKit.EnterVerified(_f, flow, "GLU", 5.1);
        var obs = await Read<Bundle>(await fhir.GetAsync($"{Fhir}/Observation?based-on=ServiceRequest/{flow.OrderId}"));
        Assert.Equal(1, obs.Total);

        // пробірки замовлення — за based-on синтетичного запиту; Specimen.request посилається на нього
        var specimens = await Read<Bundle>(await fhir.GetAsync($"{Fhir}/Specimen?based-on=ServiceRequest/{flow.OrderId}"));
        Assert.True(specimens.Total > 0);
        Assert.All(specimens.Entry.Select(e => e.Resource).OfType<Specimen>(), sp => Assert.Contains(sp.Request, r => r.Reference == $"ServiceRequest/{flow.OrderId}"));
        var noSpecimens = await Read<Bundle>(await fhir.GetAsync($"{Fhir}/Specimen?based-on=ServiceRequest/no-such-request"));
        Assert.Equal(0, noSpecimens.Total);

        // клієнт з областю OWN чужого замовлення не бачить
        var (_, ownKey) = await NewClientAsync();
        var own = await Read<Bundle>(await FhirClient(ownKey).GetAsync($"{Fhir}/ServiceRequest?subject=Patient/{flow.PatientId}"));
        Assert.Equal(0, own.Total);
        await Read<OperationOutcome>(await FhirClient(ownKey).GetAsync($"{Fhir}/ServiceRequest/{flow.OrderId}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Rest_hook_subscription_is_delivered_to_the_receiver_when_the_report_is_released()
    {
        var (clientId, key) = await NewClientAsync();
        var fhir = FhirClient(key);
        var sub = new Subscription
        {
            Status = Subscription.SubscriptionStatus.Requested, Criteria = "DiagnosticReport?status=final", Reason = "Результати в МІС",
            Channel = new Subscription.ChannelComponent { Type = Subscription.SubscriptionChannelType.RestHook, Endpoint = _receiver.Url("/fhir"), Payload = "application/fhir+json", Header = new[] { "Authorization: Bearer mis-token" } }
        };
        var created = await Read<Subscription>(await fhir.PostAsync($"{Fhir}/Subscription", Body(sub)), HttpStatusCode.Created);
        Assert.Equal(Subscription.SubscriptionStatus.Active, created.Status);
        Assert.DoesNotContain("mis-token", created.ToJson()); // значення заголовків назовні не повертаються

        // адреса у приватній мережі, якої немає в довірених, — відмова
        var blocked = new Subscription { Status = Subscription.SubscriptionStatus.Requested, Criteria = "DiagnosticReport", Reason = "x", Channel = new Subscription.ChannelComponent { Type = Subscription.SubscriptionChannelType.RestHook, Endpoint = "http://10.0.0.5/fhir" } };
        await Read<OperationOutcome>(await fhir.PostAsync($"{Fhir}/Subscription", Body(blocked)), HttpStatusCode.UnprocessableEntity);

        var (orderId, _) = await CreateOrderAsync(fhir, "SUB-" + Guid.NewGuid().ToString("N")[..8], "GLU");
        await ReleaseAsync(orderId, ("GLU", 4.9));
        await RunDeliveryAsync();

        var hit = Assert.Single(_receiver.Requests.Where(r => r.Path == "/fhir/DiagnosticReport/" + orderId));
        Assert.Equal("PUT", hit.Method);
        Assert.Equal("Bearer mis-token", hit.Headers["Authorization"]);
        var report = Assert.IsType<DiagnosticReport>(FhirJsonDeserializer.STRICT.DeserializeResource(hit.Body));
        Assert.Equal(DiagnosticReport.DiagnosticReportStatus.Final, report.Status);

        // повторний прохід — без дублювання; в журналі доставки — доставлено
        await RunDeliveryAsync();
        Assert.Single(_receiver.Requests.Where(r => r.Path == "/fhir/DiagnosticReport/" + orderId));
        var deliveries = await Json(await Admin.GetAsync($"{Lab}/integrations/deliveries"));
        Assert.Contains(deliveries.AsArray(), d => (string?)d!["kind"] == "FHIR" && (string?)d["orderId"] == orderId && (string?)d["status"] == "DELIVERED");
        var summary = await Json(await Admin.GetAsync($"{Lab}/integrations"));
        Assert.Equal("http://lis.test/fhir/r4", (string?)summary["fhirEndpoint"]);
        Assert.Contains(summary["fhirSubscriptions"]!.AsArray(), s => (string?)s!["clientId"] == clientId && (int?)s["deliveredCount"] == 1);
    }

    [Fact]
    public async Task Event_webhook_sends_signed_test_event_and_lis_events_with_retry_after_failure()
    {
        var created = await Json(await Admin.PostAsJsonAsync($"{Lab}/integrations/webhooks", new { name = "МІС клініки", url = _receiver.Url("/hooks"), events = new[] { "COMPLETED", "RESULT_FINAL" } }));
        var id = created["id"]!.GetValue<string>();
        var secret = created["secret"]!.GetValue<string>();
        Assert.StartsWith("whs_", secret);
        var list = await Json(await Admin.GetAsync($"{Lab}/integrations"));
        Assert.DoesNotContain(secret, list.ToJsonString()); // секрет показується лише раз
        Assert.Equal(12, list["eventTypes"]!.AsArray().Count);

        // перевірка адреси через ReportWebhookGuard: приватна мережа й невідомі події — відмова
        await Problem(await Admin.PostAsJsonAsync($"{Lab}/integrations/webhooks", new { name = "x", url = "http://192.168.1.10/hooks", events = new[] { "COMPLETED" } }), HttpStatusCode.BadRequest);
        await Problem(await Admin.PostAsJsonAsync($"{Lab}/integrations/webhooks", new { name = "x", url = _receiver.Url("/hooks"), events = new[] { "NOPE" } }), HttpStatusCode.BadRequest);

        // тестова подія з підписом HMAC
        var test = await Json(await Admin.PostAsync($"{Lab}/integrations/webhooks/{id}/test", null));
        Assert.Equal("DELIVERED", (string?)test["status"]);
        var t = Assert.Single(_receiver.Requests);
        Assert.Equal("TEST", t.Headers["X-MedLink-Event"]);
        Assert.Equal(MisSignature.Sign(secret, t.Headers["X-MedLink-Timestamp"], t.Body), t.Headers["X-MedLink-Signature"]);

        // подія ЛІС (видача замовлення з направлення МІС) — приймач спершу недоступний
        _receiver.StatusCode = 503;
        var o = await MisLabKit.MisOrder(_f, new[] { "GLU" });
        await MisLabKit.EnterVerified(_f, o, "GLU", 5.0);
        await Json(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/release", new { }));
        await RunDeliveryAsync();
        var failed = (await Json(await Admin.GetAsync($"{Lab}/integrations/deliveries?status=QUEUED"))).AsArray()
            .Single(d => (string?)d!["orderId"] == o.OrderId && (string?)d["event"] == "COMPLETED")!;
        Assert.Equal(503, (int?)failed["httpStatus"]);
        Assert.Equal(1, (int?)failed["attempts"]);

        // повтор після відновлення приймача
        _receiver.StatusCode = 200;
        var retried = await Json(await Admin.PostAsync($"{Lab}/integrations/deliveries/WEBHOOK/{failed["id"]!.GetValue<string>()}/retry", null));
        Assert.Equal("DELIVERED", (string?)retried["status"]);
        var ev = _receiver.Requests.Last(r => r.Headers["X-MedLink-Event"] == "COMPLETED");
        Assert.Equal(MisSignature.Sign(secret, ev.Headers["X-MedLink-Timestamp"], ev.Body), ev.Headers["X-MedLink-Signature"]);
        Assert.Equal(o.OrderId, (string?)JsonNode.Parse(ev.Body)!["orderId"]);
        Assert.Equal(ev.Headers["X-MedLink-Event-Id"], ev.Headers["Idempotency-Key"]);
    }
}
