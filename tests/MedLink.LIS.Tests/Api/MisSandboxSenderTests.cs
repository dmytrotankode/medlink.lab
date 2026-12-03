// Емулятор МІС (tools/MedLink.ExternalSandbox): відправник направлень у ЛІС без самої ЛІС — перевіряємо, з яким доступом
// він іде в ЛІС і як пояснює відмову (дефект сухого прогону 03.12: 401 від ЛІС маскувався як «немає пацієнта» і віддавався як 502).
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.ExternalSandbox;
using MedLink.ExternalSandbox.Modules;
using Microsoft.Extensions.Logging.Abstractions;

namespace MedLink.LIS.Tests.Api;

public class MisSandboxSenderTests
{
    private sealed class CapturingHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _answer;
        public List<(string Path, string? Authorization, string? Body)> Calls { get; } = new();
        public CapturingHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) => _answer = answer;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls.Add((request.RequestUri!.AbsolutePath, request.Headers.Authorization?.ToString(), request.Content == null ? null : await request.Content.ReadAsStringAsync(ct)));
            return _answer(request);
        }
    }

    private sealed class Factory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _h;
        public Factory(HttpMessageHandler h) => _h = h;
        public HttpClient CreateClient(string name) => new(_h, false);
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string json) => new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static (MisReferralSender Sender, SandboxStore Store) Sender(HttpMessageHandler lis, string? configToken = null)
    {
        var o = new SandboxOptions { StateFile = "" };
        o.Mis.LisBaseUrl = "http://lis.test/lab-v2";
        o.Mis.LisAccessToken = configToken;
        var store = new SandboxStore(o, null!, NullLogger<SandboxStore>.Instance);
        return (new MisReferralSender(o, store, new Factory(lis)), store);
    }

    [Fact]
    public async Task Lis_refusing_access_is_reported_as_an_access_problem_with_409_not_as_a_missing_patient_with_502()
    {
        var lis = new CapturingHandler(_ => Json(HttpStatusCode.Unauthorized, """{"title":"Не авторизовано","status":401}"""));
        var (sender, store) = Sender(lis);

        var rec = await sender.SendAsync(1, CancellationToken.None);

        Assert.Equal(MisSendFailures.LisRejected, rec.Failure);
        Assert.Contains("не прийняла доступ МІС (401)", rec.Error);
        Assert.DoesNotContain("пацієнта для направлення", rec.Error);
        Assert.Equal(409, MisModule.StatusFor(rec));
        Assert.Same(rec, store.State.MisSent.Last());
    }

    [Fact]
    public async Task Referral_from_the_stand_console_uses_the_callers_authorization_and_the_requested_content()
    {
        var lis = new CapturingHandler(r => r.RequestUri!.AbsolutePath.EndsWith("/mis/referrals")
            ? Json(HttpStatusCode.Created, """{"orderId":"ord-1","orderNumber":"2612-000100","referralNumber":"НП-1"}""")
            : Json(HttpStatusCode.OK, "[]"));
        var (sender, store) = Sender(lis, configToken: "config-token");
        var req = new MisSendRequest
        {
            PatientId = "pat-1", ReferralNumber = "НП-261203-1234", Context = "INPATIENT", Department = "Приймальне відділення (ЕМД)", Priority = "CITO",
            Items = new() { new MisReferralTemplateItem { InterventionCode = "DEMO-LAB-ABG", Indicators = { "PH", "LACTATE" } } }
        };

        var rec = await sender.SendAsync(null, CancellationToken.None, req, "Bearer user-token");

        Assert.Null(rec.Error);
        Assert.Equal(200, MisModule.StatusFor(rec));
        Assert.Equal(("НП-261203-1234", "ord-1", "2612-000100", "pat-1"), (rec.Number, rec.OrderId, rec.OrderNumber, rec.PatientId));
        var call = Assert.Single(lis.Calls); // пацієнта передано — пошук пацієнта в ЛІС не потрібен
        Assert.Equal("/lab-v2/api/v1/lab/mis/referrals", call.Path);
        Assert.Equal("Bearer user-token", call.Authorization);
        var body = JsonNode.Parse(call.Body!)!;
        Assert.Equal("INPATIENT", body["context"]!.GetValue<string>());
        Assert.Equal("INPATIENT", body["source"]!.GetValue<string>());
        Assert.Equal("CITO", body["priority"]!.GetValue<string>());
        Assert.Equal("pat-1", body["patientId"]!.GetValue<string>());
        Assert.Equal("DEMO-LAB-ABG", body["items"]![0]!["interventionCode"]!.GetValue<string>());
        // токен користувача ЛІС лише передається далі: у стані пісочниці (файл стану, сторінка /sandbox) і в тілі запиту його немає
        Assert.DoesNotContain("user-token", System.Text.Json.JsonSerializer.Serialize(store.State));
        Assert.DoesNotContain("user-token", call.Body);
    }

    [Fact]
    public async Task Without_a_caller_token_the_configured_token_is_used_and_an_unreachable_lis_is_a_502()
    {
        var lis = new CapturingHandler(_ => throw new HttpRequestException("Connection refused"));
        var (sender, _) = Sender(lis, configToken: "config-token");

        var rec = await sender.SendAsync(0, CancellationToken.None);

        Assert.Equal("Bearer config-token", Assert.Single(lis.Calls).Authorization);
        Assert.Equal(MisSendFailures.LisUnavailable, rec.Failure);
        Assert.Equal(502, MisModule.StatusFor(rec));
    }
}
