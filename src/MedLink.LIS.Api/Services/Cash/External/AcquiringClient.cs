// Клієнт платіжного провайдера (еквайра): платіж на POS-терміналі або за посиланням, статус, скасування/повернення, callback з підписом HMAC.
// Адреса й ключі — Lab:Cash:Pos (Provider=ACQUIRING). Перехід на реального еквайра — зміна конфігурації (протокол: amount у копійках, X-Token, X-Signature).
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Services.Integrations;
using Microsoft.Extensions.Options;

namespace MedLink.LIS.Api.Services.Cash.External;

public sealed record AcquiringPayment(string PaymentId, string Status, decimal Amount, string? Reference, string? TerminalId, string? ApprovalCode, string? Rrn,
    string? MaskedPan, string? FailureReason, string? ErrCode, decimal RefundedAmount, string? PageUrl)
{
    public bool IsFinal => Status is "success" or "failure" or "reversed" or "expired";
    public bool IsApproved => Status is "success";

    public static AcquiringPayment From(JsonNode? j, string? pageUrl = null) => new(
        ExternalHttp.Str(j?["paymentId"]) ?? "", ExternalHttp.Str(j?["status"]) ?? "", ExternalHttp.Dec(j?["amount"]) / 100m, ExternalHttp.Str(j?["reference"]), ExternalHttp.Str(j?["terminalId"]),
        ExternalHttp.Str(j?["approvalCode"]), ExternalHttp.Str(j?["rrn"]), ExternalHttp.Str(j?["maskedPan"]), ExternalHttp.Str(j?["failureReason"]), ExternalHttp.Str(j?["errCode"]),
        ExternalHttp.Dec(j?["refundedAmount"]) / 100m, pageUrl ?? ExternalHttp.Str(j?["pageUrl"]));
}

public sealed class AcquiringClient
{
    private const string Service = "Платіжний провайдер";
    private readonly IHttpClientFactory _http;
    private readonly IOptions<CashPosOptions> _options;
    private CashPosOptions _o => _options.Value;

    public AcquiringClient(IHttpClientFactory http, IOptions<CashPosOptions> o) { _http = http; _options = o; }

    /// <summary>Адреса провайдера й токен мерчанта (ApiKey) задано.</summary>
    public bool IsConfigured => Uri.TryCreate(_o.BaseUrl, UriKind.Absolute, out _) && !string.IsNullOrWhiteSpace(_o.ApiKey);
    public CashPosOptions Options => _o;

    public string? TerminalFor(string registerCode) => _o.TerminalFor(registerCode);

    /// <summary>Адреса callback для тенанта (ЛІС визначає організацію з адреси; підпис — HMAC спільним секретом).</summary>
    public string? CallbackUrl(string tenantId) =>
        string.IsNullOrWhiteSpace(_o.CallbackBaseUrl) || string.IsNullOrWhiteSpace(_o.CallbackSecret) ? null
            : ExternalHttp.Url(_o.CallbackBaseUrl!, $"api/v1/lab/integrations/callbacks/payments/{Uri.EscapeDataString(tenantId)}");

    private Task<ExternalResponse> SendAsync(HttpMethod m, string path, object? body, CancellationToken ct)
    {
        if (!IsConfigured) throw ExternalHttp.NotConfigured("Платіжний провайдер");
        return ExternalHttp.SendAsync(_http, Service, m, ExternalHttp.Url(_o.BaseUrl!, path), h => h.TryAddWithoutValidation("X-Token", _o.ApiKey), body, _o.TimeoutSeconds, ct);
    }

    public async Task<AcquiringPayment> CreateAsync(decimal amount, string reference, string destination, string? terminalId, string? webhookUrl, CancellationToken ct = default)
    {
        var kop = (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);
        var r = await SendAsync(HttpMethod.Post, "api/v1/payments", new { amount = kop, ccy = 980, reference, destination, terminalId, webHookUrl = webhookUrl }, ct);
        if (r.Status is < 200 or >= 300) throw ExternalHttp.Fail(Service, r);
        var id = ExternalHttp.Str(r.Json?["paymentId"]) ?? throw new ExternalServiceException($"{Service} не повернув ідентифікатор платежу");
        return await GetAsync(id, ct) with { PageUrl = ExternalHttp.Str(r.Json?["pageUrl"]) };
    }

    public async Task<AcquiringPayment> GetAsync(string paymentId, CancellationToken ct = default)
    {
        var r = await SendAsync(HttpMethod.Get, $"api/v1/payments/{Uri.EscapeDataString(paymentId)}", null, ct);
        if (r.Status is < 200 or >= 300) throw ExternalHttp.Fail(Service, r);
        return AcquiringPayment.From(r.Json);
    }

    /// <summary>Скасування операції, що очікує на терміналі, або повернення (повне чи часткове) успішного платежу.</summary>
    public async Task<AcquiringPayment> CancelAsync(string paymentId, decimal? amount = null, CancellationToken ct = default)
    {
        object body = amount == null ? new { } : new { amount = (long)Math.Round(amount.Value * 100m, MidpointRounding.AwayFromZero) };
        var r = await SendAsync(HttpMethod.Post, $"api/v1/payments/{Uri.EscapeDataString(paymentId)}/cancel", body, ct);
        if (r.Status is < 200 or >= 300) throw ExternalHttp.Fail(Service, r);
        return AcquiringPayment.From(r.Json);
    }

    /// <summary>Очікування результату на терміналі (опитування статусу до фінального або до тайм-ауту).</summary>
    public async Task<AcquiringPayment> WaitAsync(AcquiringPayment p, CancellationToken ct = default)
    {
        var deadline = DateTime.UtcNow.AddSeconds(Math.Max(1, _o.MaxWaitSeconds));
        while (!p.IsFinal && DateTime.UtcNow < deadline)
        {
            await Task.Delay(_o.PollDelay, ct);
            p = await GetAsync(p.PaymentId, ct);
        }
        return p;
    }
}
