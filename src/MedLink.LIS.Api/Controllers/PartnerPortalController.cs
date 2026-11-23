using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class PartnerKeysController : LisControllerBase
{
    private readonly PartnerPortalService _svc;
    public PartnerKeysController(PartnerPortalService svc) => _svc = svc;

    [HttpGet("partner-keys")]
    [OperationRight(nameof(ApplicationOperations.PartnerKeysRead))]
    public async Task<IActionResult> Keys([FromQuery] string? kind) => Ok(await _svc.KeysAsync(kind));

    [HttpPost("partner-keys")]
    [OperationRight(nameof(ApplicationOperations.PartnerKeyIssue))]
    public async Task<IActionResult> Issue([FromBody] IssuePartnerKeyRequest req) => StatusCode(201, await _svc.IssueKeyAsync(req));

    [HttpPost("partner-keys/{id}/revoke")]
    [OperationRight(nameof(ApplicationOperations.PartnerKeyRevoke))]
    public async Task<IActionResult> Revoke(string id) => Ok(await _svc.RevokeKeyAsync(id));
}

[Microsoft.AspNetCore.Authorization.AllowAnonymous]
[ServiceFilter(typeof(PartnerKeyFilter))]
public sealed class PartnerPortalController : LisControllerBase
{
    private readonly PartnerPortalService _svc;
    public PartnerPortalController(PartnerPortalService svc) => _svc = svc;

    private Data.Entities.LabPartnerAccess Partner => HttpContext.CurrentPartner();

    [HttpGet("partner/me")] public IActionResult Me() => Ok(_svc.Me(Partner));

    [HttpGet("partner/orders")] public async Task<IActionResult> Orders([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? search) => Ok(await _svc.OrdersAsync(Partner, from, to, search));

    [HttpGet("partner/orders/{id}")] public async Task<IActionResult> Order(string id) => Ok(await _svc.OrderAsync(Partner, id));

    [HttpGet("partner/orders/{id}/report.pdf")]
    public async Task<IActionResult> Report(string id)
    {
        var (pdf, html, name) = await _svc.ReportAsync(Partner, id, Request.Host.Value);
        if (pdf == null) { Response.Headers["X-MedLink-Pdf-Fallback"] = "html"; return Content(html!, "text/html; charset=utf-8"); }
        return File(pdf, "application/pdf", name);
    }

    [HttpGet("partner/critical")] public async Task<IActionResult> Critical([FromQuery] int days = 7) => Ok(await _svc.CriticalAsync(Partner, days));

    [HttpGet("partner/catalog")] public async Task<IActionResult> Catalog() => Ok(await _svc.CatalogAsync(Partner));

    [HttpPost("partner/orders")] public async Task<IActionResult> Create([FromBody] PartnerOrderRequest req) => StatusCode(201, await _svc.CreateOrderAsync(Partner, req));

    [HttpGet("partner/orders/{id}/labels")] public async Task<IActionResult> Labels(string id) => Ok(await _svc.LabelsAsync(Partner, id));

    [HttpGet("partner/invoices")] public async Task<IActionResult> Invoices() => Ok(await _svc.InvoicesAsync(Partner));

    [HttpGet("partner/invoices/{id}/print")] public async Task<IActionResult> InvoicePrint(string id) => Content(await _svc.InvoiceHtmlAsync(Partner, id), "text/html; charset=utf-8");
}
