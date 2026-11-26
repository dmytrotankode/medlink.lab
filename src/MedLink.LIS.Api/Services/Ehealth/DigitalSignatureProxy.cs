using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace MedLink.LIS.Api.Services.Ehealth;

public sealed class DigitalSignatureProxy
{
    public const string HttpClientName = "DigitalSignatureProxy";

    private const string RequestParameterAddress = "address";
    private const string ContentTypeBase64 = "X-user/base64-data";
    private const int MaxContentSize = 10000000;
    private const int BufferChunk = 0xFFFF;

    public static readonly string[] KnownHosts =
    {
        "czo.gov.ua",
        "acskidd.gov.ua",
        "ca.informjust.ua",
        "csk.uz.gov.ua",
        "masterkey.ua",
        "ocsp.masterkey.ua",
        "tsp.masterkey.ua",
        "ca.ksystems.com.ua",
        "csk.uss.gov.ua",
        "csk.ukrsibbank.com",
        "acsk.privatbank.ua",
        "ca.mil.gov.ua",
        "acsk.dpsu.gov.ua",
        "acsk.er.gov.ua",
        "ca.mvs.gov.ua",
        "canbu.bank.gov.ua",
        "uakey.com.ua",
        "altersign.com.ua",
        "ca.altersign.com.ua",
        "ocsp.altersign.com.ua",
        "acsk.uipv.org",
        "ocsp.acsk.uipv.org",
        "acsk.treasury.gov.ua",
        "ocsp.treasury.gov.ua",
        "ca.oschadbank.ua",
        "ca.gp.gov.ua",
        "zc.bank.gov.ua",
        "ca.tax.gov.ua"
    };

    private readonly IHttpClientFactory _factory;
    private readonly ILogger<DigitalSignatureProxy> _log;

    public DigitalSignatureProxy(IHttpClientFactory factory, ILogger<DigitalSignatureProxy> log)
    {
        _factory = factory;
        _log = log;
    }

    private static string ResolveUpstreamContentType(string requestAddress)
    {
        var address = requestAddress.ToLowerInvariant();
        if (address.Contains("/ocsp")) return "application/ocsp-request";
        if (address.Contains("/tsp")) return "application/timestamp-query";
        return "text/plain";
    }

    public static bool IsKnownHost(string? uriValue)
    {
        if (string.IsNullOrEmpty(uriValue)) return false;
        if (!uriValue.Contains("://")) uriValue = "http://" + uriValue;
        if (!Uri.TryCreate(uriValue, UriKind.Absolute, out var uri)) return false;
        var host = string.IsNullOrEmpty(uri.Host) ? uriValue : uri.Host;
        return KnownHosts.Any(k => k == host);
    }

    private static async Task<byte[]?> SafeReadDataStreamAsync(Stream stream)
    {
        var buffer = new byte[BufferChunk];
        using var memoryStream = new MemoryStream();
        int count;
        while ((count = await stream.ReadAsync(buffer, 0, buffer.Length)) > 0)
        {
            memoryStream.Write(buffer, 0, count);
            if (memoryStream.Length > MaxContentSize) return null;
        }
        return memoryStream.ToArray();
    }

    private async Task<HttpStatusCode> HandleRequestAsync(HttpContext context)
    {
        string? requestAddress = context.Request.Query[RequestParameterAddress];
        if (!string.IsNullOrEmpty(requestAddress)) requestAddress = Uri.UnescapeDataString(requestAddress);
        if (string.IsNullOrEmpty(requestAddress) || !IsKnownHost(requestAddress))
        {
            _log.LogWarning("[DigitalSignature] unknown or empty host: {Method} {Address}", context.Request.Method, requestAddress);
            return HttpStatusCode.BadRequest;
        }
        var client = _factory.CreateClient(HttpClientName);
        HttpResponseMessage response;
        if (context.Request.Method == "POST")
        {
            var requestContentType = context.Request.ContentType;
            if (requestContentType == null || !requestContentType.Contains(ContentTypeBase64, StringComparison.OrdinalIgnoreCase)) return HttpStatusCode.BadRequest;
            var requestData = await SafeReadDataStreamAsync(context.Request.Body);
            if (requestData == null) return HttpStatusCode.RequestEntityTooLarge;
            var serverRequestData = Convert.FromBase64String(Encoding.UTF8.GetString(requestData));
            var content = new ByteArrayContent(serverRequestData);
            content.Headers.ContentType = new MediaTypeHeaderValue(ResolveUpstreamContentType(requestAddress));
            response = await client.PostAsync(requestAddress, content);
        }
        else
        {
            response = await client.GetAsync(requestAddress);
        }
        var clientResponseData = await response.Content.ReadAsByteArrayAsync();
        if (!response.IsSuccessStatusCode)
            _log.LogWarning("[DigitalSignature] upstream error: {Method} {Address} -> {StatusCode}, {ResponseBytes} bytes", context.Request.Method, requestAddress, (int)response.StatusCode, clientResponseData.Length);
        else
            _log.LogInformation("[DigitalSignature] {Method} {Address} -> {StatusCode}, {ResponseBytes} bytes", context.Request.Method, requestAddress, (int)response.StatusCode, clientResponseData.Length);
        context.Response.ContentType = ContentTypeBase64;
        context.Response.StatusCode = (int)response.StatusCode;
        await context.Response.WriteAsync(Convert.ToBase64String(clientResponseData));
        return response.StatusCode;
    }

    public async Task HandleAsync(HttpContext context)
    {
        HttpStatusCode status;
        try
        {
            var requestType = context.Request.Method;
            status = requestType == "GET" || requestType == "POST" ? await HandleRequestAsync(context) : HttpStatusCode.BadRequest;
        }
        catch (Exception e)
        {
            _log.LogError(e, "[DigitalSignature] proxy error: {Method}", context.Request.Method);
            await context.Response.WriteAsync("Виникла помилка при обробці запиту" + e);
            return;
        }
        if (status == HttpStatusCode.BadRequest || status == HttpStatusCode.RequestEntityTooLarge)
        {
            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = (int)status;
                await context.Response.WriteAsync("Виникла помилка при обробці запиту");
            }
        }
    }
}
