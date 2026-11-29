using System.Net;
using System.Text;
using MedLink.LIS.Api.Services.Ehealth;

namespace MedLink.LIS.Tests.Api;

public class EhealthProxyResponseTests
{
    private static HttpResponseMessage Json(int status, string json) =>
        new((HttpStatusCode)status) { Content = new StringContent(json, new UTF8Encoding(false), "application/json") };

    private static EhealthClient Client(Func<HttpRequestMessage, int, HttpResponseMessage> respond)
    {
        var options = new EhealthOptions
        {
            Provider = EhealthModes.MedLinkSdk,
            MedLink = new EhealthMedLinkSdkOptions { BaseUrl = "https://ehealth-service.test/", UserId = "identity-1", Operations = new EhealthOperationFlags { SearchRead = true } }
        };
        return new EhealthClient(new EhealthContractTests.StubFactory(new EhealthContractTests.StubHandler(respond)), options, new EhealthContractTests.CapturingLog(),
            new StaticEhealthTokenProvider(options), null, null, new FixedEhealthIdentity("org-1"));
    }

    [Fact]
    public async Task Medlink_reads_a_referral_from_Data_and_an_error_envelope_is_not_an_empty_success()
    {
        var client = Client((_, _) => Json(200, """{"Data":[{"id":"sr-9","requisition":"R-9","status":"active"}]}"""));
        var referral = Assert.Single(await client.SearchServiceRequestsAsync("R-9"));
        Assert.Equal(("sr-9", "R-9", "active"), (referral.Id, referral.Requisition, referral.Status));

        var failed = Client((_, _) => Json(200, """{"HasException":true,"InternalMessage":"fail","StatusCode":400,"EhealthResponse":{"error":{"type":"validation_failed","message":"Помилка даних"}}}"""));
        var error = await Assert.ThrowsAsync<EhealthException>(() => failed.SearchServiceRequestsAsync("R-9"));
        Assert.Contains("Помилка даних", error.Message);
    }
}
