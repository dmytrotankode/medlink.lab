using Core.Security;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Controllers;

/// <summary>Керування ключами застосунку пацієнта й чергою прив'язок (співробітник із правами).</summary>
public sealed class PatientAppAdminController : LisControllerBase
{
    private readonly PatientAppService _svc;
    public PatientAppAdminController(PatientAppService svc) => _svc = svc;

    [HttpGet("patient-app-keys")]
    [OperationRight(nameof(ApplicationOperations.PatientAppKeysRead))]
    public async Task<IActionResult> Keys() => Ok(await _svc.KeysAsync());

    [HttpPost("patient-app-keys")]
    [OperationRight(nameof(ApplicationOperations.PatientAppKeyIssue))]
    public async Task<IActionResult> Issue([FromBody] IssuePatientAppKeyRequest req) => StatusCode(201, await _svc.IssueKeyAsync(req));

    [HttpPost("patient-app-keys/{id}/rotate")]
    [OperationRight(nameof(ApplicationOperations.PatientAppKeyIssue))]
    public async Task<IActionResult> Rotate(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RotatePatientAppKeyRequest? req) => Ok(await _svc.RotateKeyAsync(id, req));

    [HttpPost("patient-app-keys/{id}/revoke")]
    [OperationRight(nameof(ApplicationOperations.PatientAppKeyRevoke))]
    public async Task<IActionResult> Revoke(string id) => Ok(await _svc.RevokeKeyAsync(id));

    [HttpGet("patient-app-links")]
    [OperationRight(nameof(ApplicationOperations.PatientAppLinkManage))]
    public async Task<IActionResult> Links([FromQuery] bool includeRevoked = false) => Ok(await _svc.LinksAsync(includeRevoked));

    [HttpGet("patient-app-links/requests")]
    [OperationRight(nameof(ApplicationOperations.PatientAppLinkManage))]
    public async Task<IActionResult> Requests([FromQuery] string? status) => Ok(await _svc.RequestsAsync(status));

    [HttpPost("patient-app-links/requests/{id}/resolve")]
    [OperationRight(nameof(ApplicationOperations.PatientAppLinkManage))]
    public async Task<IActionResult> ResolveRequest(string id, [FromBody] ResolvePatientAppRequest req) => Ok(await _svc.ResolveRequestAsync(id, req));

    [HttpPost("patient-app-links/requests/{id}/reject")]
    [OperationRight(nameof(ApplicationOperations.PatientAppLinkManage))]
    public async Task<IActionResult> RejectRequest(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RejectPatientAppRequest? req) => Ok(await _svc.RejectRequestAsync(id, req));

    [HttpPost("patient-app-links/{id}/revoke")]
    [OperationRight(nameof(ApplicationOperations.PatientAppLinkManage))]
    public async Task<IActionResult> RevokeLink(string id) => Ok(await _svc.RevokeLinkByStaffAsync(id));
}

/// <summary>Служба для шлюзу застосунку пацієнта: службовий ключ (X-MedLink-Patient-App-Key), лише прив'язані пацієнти. PDF — за підписаним коротким посиланням.</summary>
[AllowAnonymous]
public sealed class PatientAppIntegrationController : LisControllerBase
{
    private readonly PatientAppService _svc;
    private readonly LisDbContext _db;
    private readonly ReportService _reports;
    public PatientAppIntegrationController(PatientAppService svc, LisDbContext db, ReportService reports) { _svc = svc; _db = db; _reports = reports; }

    private IActionResult Result(PatientAppOutcome o) =>
        o.IsOk ? StatusCode(o.Status, o.Body) : PatientAppAccess.Problem(HttpContext, o.Status, o.Title!, o.Detail!, o.Code, o.Body);

    [HttpPost("integration/patient-app/link")]
    [ServiceFilter(typeof(PatientAppKeyFilter))]
    public async Task<IActionResult> Link([FromBody] PatientAppLinkRequest req) => Result(await _svc.LinkAsync(HttpContext.CurrentKey(), req));

    [HttpGet("integration/patient-app/resolve")]
    [ServiceFilter(typeof(PatientAppKeyFilter))]
    public async Task<IActionResult> Resolve([FromQuery] string? externalProfileId) => Result(await _svc.ResolveAsync(HttpContext.CurrentKey(), externalProfileId));

    [HttpDelete("integration/patient-app/link")]
    [ServiceFilter(typeof(PatientAppKeyFilter))]
    public async Task<IActionResult> Unlink([FromQuery] string? externalProfileId) => Result(await _svc.RevokeLinkAsync(HttpContext.CurrentKey(), externalProfileId));

    /// <summary>Короткоживуче підписане посилання на PDF бланка (TTL Lab:PatientApp:ReportLinkTtlSeconds, типово 300 с); ?version=N — версія з архіву.</summary>
    [HttpGet("integration/patient-app/orders/{id}/report-link")]
    [ServiceFilter(typeof(PatientAppKeyFilter))]
    public async Task<IActionResult> ReportLink(string id, [FromQuery] int? version = null)
    {
        var path = Request.Path.Value ?? "";
        var i = path.IndexOf("/integration/", StringComparison.OrdinalIgnoreCase);
        var root = (_svc.PublicApiBase() ?? $"{Request.Scheme}://{Request.Host}{Request.PathBase}") + (i < 0 ? "" : path[..i]);
        return Result(await _svc.ReportLinkAsync(HttpContext.CurrentKey(), id, version, root));
    }

    /// <summary>PDF за підписаним посиланням (без ключа в заголовку): підпис, строк, ключ і прив'язка перевіряються; той самий бланк, що й /portal/.../report.pdf.</summary>
    [HttpGet("integration/patient-app/orders/{id}/report.pdf")]
    public async Task<IActionResult> Download(string id, [FromQuery] string? p, [FromQuery] string? k, [FromQuery] int v = 0, [FromQuery] long exp = 0, [FromQuery] string? sig = null)
    {
        var ct = HttpContext.RequestAborted;
        if (!Guid.TryParse(p, out _) || !Guid.TryParse(k, out _) || string.IsNullOrEmpty(sig) || v < 0) throw PatientAppService.LinkInvalid();
        var tenantId = await _db.RunAsPortalPatientAsync(p!, () => _db.Patients.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == p).Select(x => x.TenantId).FirstOrDefaultAsync(ct), ct)
            ?? throw PatientAppService.LinkInvalid();
        return await _db.RunAsTenantAsync(tenantId, async () =>
        {
            var (key, patientId) = await _svc.ValidateReportLinkAsync(id, p!, k!, v, exp, sig!);
            var order = await _db.Orders.AsNoTracking().Include(o => o.Tests).FirstOrDefaultAsync(o => o.Id == id && !o.IsAnonymous, ct);
            if (order == null || await PatientMergeService.ResolveAsync(_db, order.PatientId) != patientId) throw NotFoundException.For("Замовлення пацієнта", id);
            await _svc.AuditCallAsync(key, PatientAppService.ActionCall, "GET", Request.Path.Value ?? "", patientId, "PDF за підписаним посиланням");
            var file = await PortalReportBuilder.BuildAsync(_db, _reports, order, v == 0 ? null : v, Request.Host.Value);
            if (file.Version != null) Response.Headers["X-Report-Version"] = file.Version;
            if (file.Hash != null) Response.Headers["X-MedLink-Content-Hash"] = file.Hash;
            Response.Headers.CacheControl = "private, no-store";
            if (file.Pdf == null) { Response.Headers["X-MedLink-Pdf-Fallback"] = "html"; return Content(file.Html!, "text/html; charset=utf-8"); }
            return (IActionResult)File(file.Pdf, "application/pdf", file.FileName);
        }, ct);
    }
}
