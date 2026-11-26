using System.Net;
using System.Text;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class DigitalSignatureProxyTests
{
    private readonly LisApiFactory _f;
    public DigitalSignatureProxyTests(LisApiFactory f) => _f = f;

    private static async Task<(int Status, string Body, string? ContentType)> RunAsync(DigitalSignatureProxy proxy, string method, string address, string? contentType = null, string? body = null)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.QueryString = QueryString.Create("address", address);
        if (contentType != null) context.Request.ContentType = contentType;
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body ?? ""));
        var response = new MemoryStream();
        context.Response.Body = response;
        await proxy.HandleAsync(context);
        return (context.Response.StatusCode, Encoding.UTF8.GetString(response.ToArray()), context.Response.ContentType);
    }

    [Fact]
    public async Task The_proxy_is_anonymous_and_refuses_a_host_outside_the_list()
    {
        var anonymous = _f.CreateClient();
        var route = "/" + PublicAccess.ApiPrefix + "digital-signature";
        Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.GetAsync(route + "?address=" + Uri.EscapeDataString("https://example.com/ocsp"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.GetAsync(route)).StatusCode);
        var post = new StringContent(Convert.ToBase64String(Encoding.UTF8.GetBytes("abc")), Encoding.UTF8, "X-user/base64-data");
        Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.PostAsync(route + "?address=" + Uri.EscapeDataString("http://evil.example.org/tsp"), post)).StatusCode);

        var factory = new FakeHttpFactory();
        var refused = await RunAsync(new DigitalSignatureProxy(factory, NullLogger<DigitalSignatureProxy>.Instance), "GET", "http://czo.gov.ua.example.com/services/ocsp/");
        Assert.Equal(400, refused.Status);
        Assert.Empty(factory.Calls);
    }

    [Fact]
    public async Task The_proxy_forwards_a_listed_host_and_returns_the_answer_in_base64()
    {
        var factory = new FakeHttpFactory();
        var proxy = new DigitalSignatureProxy(factory, NullLogger<DigitalSignatureProxy>.Instance);

        var get = await RunAsync(proxy, "GET", "http://czo.gov.ua/download/certificates/allacskidd.p7b");
        Assert.Equal(200, get.Status);
        Assert.Equal("X-user/base64-data", get.ContentType);
        Assert.Equal("{\"id\":\"gw-1\"}", Encoding.UTF8.GetString(Convert.FromBase64String(get.Body)));
        Assert.Equal("http://czo.gov.ua/download/certificates/allacskidd.p7b", factory.Calls.Single().Url);
        Assert.Equal(DigitalSignatureProxy.HttpClientName, factory.Calls.Single().Client);

        var post = await RunAsync(proxy, "POST", "http://ca.tax.gov.ua/services/tsp/", "X-user/base64-data", Convert.ToBase64String(Encoding.UTF8.GetBytes("tsp-request")));
        Assert.Equal(200, post.Status);
        Assert.Equal("http://ca.tax.gov.ua/services/tsp/", factory.Calls[1].Url);
        Assert.Equal("tsp-request", factory.Calls[1].Body);

        var wrongType = await RunAsync(proxy, "POST", "http://ca.tax.gov.ua/services/tsp/", "application/json", "{}");
        Assert.Equal(400, wrongType.Status);
        Assert.Equal(2, factory.Calls.Count);
    }
}
