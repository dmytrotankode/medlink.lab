using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class EhealthSignController : LisControllerBase
{
    private readonly EhealthSignService _svc;
    public EhealthSignController(EhealthSignService svc) => _svc = svc;

    [HttpGet("ehealth/session")]
    [OperationRight(nameof(ApplicationOperations.EhealthRead))]
    public async Task<IActionResult> Session() => Ok(await _svc.StatusAsync());

    [HttpPost("ehealth/session/link")]
    [OperationRight(nameof(ApplicationOperations.EhealthSessionLink))]
    public async Task<IActionResult> AuthLink() => Ok(await _svc.AuthLinkAsync());

    [HttpPost("ehealth/session/callback")]
    [OperationRight(nameof(ApplicationOperations.EhealthSessionCallback))]
    public async Task<IActionResult> Callback([FromBody] EhealthAuthCallbackRequest req) => Ok(await _svc.AuthCallbackAsync(req));

    [HttpPost("ehealth/session/refresh")]
    [OperationRight(nameof(ApplicationOperations.EhealthSessionRefresh))]
    public async Task<IActionResult> Refresh() => Ok(await _svc.RefreshSessionAsync());

    [HttpDelete("ehealth/session")]
    [OperationRight(nameof(ApplicationOperations.EhealthSessionLogout))]
    public async Task<IActionResult> Logout() { await _svc.LogoutAsync(); return NoContent(); }

    [HttpPost("orders/{id}/ehealth/prepare")]
    [OperationRight(nameof(ApplicationOperations.EhealthReportPrepare))]
    public async Task<IActionResult> Prepare(string id) => Ok(await _svc.PrepareAsync(id));

    [HttpPost("orders/{id}/ehealth/submit")]
    [OperationRight(nameof(ApplicationOperations.EhealthReportSubmit))]
    public async Task<IActionResult> Submit(string id, [FromBody] EhealthSubmitRequest req) => Ok(await _svc.SubmitAsync(id, req));

    [HttpPost("orders/{id}/ehealth/retry")]
    [OperationRight(nameof(ApplicationOperations.EhealthReportRetry))]
    public async Task<IActionResult> Retry(string id) => Ok(await _svc.RetryAsync(id));

    [HttpGet("orders/{id}/ehealth/status")]
    [OperationRight(nameof(ApplicationOperations.EhealthRead))]
    public async Task<IActionResult> Status(string id) => Ok(await _svc.OrderStatusAsync(id));

    [HttpPost("orders/{id}/ehealth/annul")]
    [OperationRight(nameof(ApplicationOperations.EhealthReportAnnul))]
    public async Task<IActionResult> Annul(string id, [FromBody] EhealthSubmitRequest req) => Ok(await _svc.AnnulAsync(id, req));

    [HttpPost("orders/{id}/ehealth/annul/prepare")]
    [OperationRight(nameof(ApplicationOperations.EhealthReportAnnulPrepare))]
    public async Task<IActionResult> AnnulPrepare(string id, [FromBody] EhealthSubmitRequest req) => Ok(await _svc.AnnulPrepareAsync(id, req));

    [HttpPost("orders/{id}/ehealth/mock-sign")]
    [OperationRight(nameof(ApplicationOperations.EhealthReportMockSign))]
    public async Task<IActionResult> MockSign(string id, [FromBody] EhealthMockSignRequest req) => Ok(await _svc.MockSignAsync(id, req));

    [HttpGet("ehealth/submissions")]
    [OperationRight(nameof(ApplicationOperations.EhealthSubmissionsRead))]
    public async Task<IActionResult> Submissions([FromQuery] string? status, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? search, [FromQuery] string? kind)
        => Ok(await _svc.SubmissionsAsync(status, from, to, search, kind));

    [HttpGet("ehealth/sign-queue")]
    [OperationRight(nameof(ApplicationOperations.EhealthRead))]
    public async Task<IActionResult> SignQueue([FromQuery] string? search, [FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.SignQueueAsync(search, from, to));

    [HttpPost("ehealth/sign-queue/prepare")]
    [OperationRight(nameof(ApplicationOperations.EhealthSignQueuePrepare))]
    public async Task<IActionResult> SignQueuePrepare([FromBody] SignQueuePrepareRequest req) => Ok(await _svc.SignQueuePrepareAsync(req));

    [HttpPost("ehealth/sign-queue/submit")]
    [OperationRight(nameof(ApplicationOperations.EhealthSignQueueSubmit))]
    public async Task<IActionResult> SignQueueSubmit([FromBody] SignQueueSubmitRequest req) => Ok(await _svc.SignQueueSubmitAsync(req));

    [HttpPost("ehealth/sign-queue/sign")]
    [OperationRight(nameof(ApplicationOperations.EhealthSignQueueSign))]
    public async Task<IActionResult> SignQueueSign([FromBody] SignQueuePrepareRequest req) => Ok(await _svc.SignQueueSignAsync(req));

    [HttpGet("ehealth/signers")]
    [OperationRight(nameof(ApplicationOperations.EhealthRead))]
    public IActionResult Signers() => Ok(_svc.Signers());

    [HttpPost("ehealth/sign-sessions")]
    [OperationRight(nameof(ApplicationOperations.EhealthSignSessionStart))]
    public async Task<IActionResult> BeginSignSession([FromBody] EhealthSignSessionRequest req) => Ok(await _svc.BeginSignSessionAsync(req));

    [HttpGet("ehealth/sign-sessions/{id}")]
    [OperationRight(nameof(ApplicationOperations.EhealthRead))]
    public async Task<IActionResult> GetSignSession(string id) => Ok(await _svc.GetSignSessionAsync(id));

    [HttpPost("orders/{id}/ehealth/specimens/prepare")]
    [OperationRight(nameof(ApplicationOperations.EhealthSpecimensPrepare))]
    public async Task<IActionResult> PrepareSpecimens(string id) => Ok(await _svc.PrepareSpecimensAsync(id));

    [HttpPost("orders/{id}/ehealth/specimens/submit")]
    [OperationRight(nameof(ApplicationOperations.EhealthSpecimensSubmit))]
    public async Task<IActionResult> SubmitSpecimens(string id, [FromBody] EhealthSpecimenSubmitRequest req) => Ok(await _svc.SubmitSpecimensAsync(id, req));

    [HttpPost("ehealth/outbox/run")]
    [OperationRight(nameof(ApplicationOperations.EhealthOutboxRun))]
    public async Task<IActionResult> RunOutbox() => Ok(await _svc.RunNowAsync());

    [HttpPost("ehealth/outbox/{id}/retry")]
    [OperationRight(nameof(ApplicationOperations.EhealthOutboxTaskRetry))]
    public async Task<IActionResult> RetryTask(string id) => Ok(await _svc.RetryTaskAsync(id));

    [HttpPost("ehealth/outbox/{id}/cancel")]
    [OperationRight(nameof(ApplicationOperations.EhealthOutboxTaskCancel))]
    public async Task<IActionResult> CancelTask(string id) => Ok(await _svc.CancelTaskAsync(id));

    [HttpPost("ehealth/service-requests/find")]
    [OperationRight(nameof(ApplicationOperations.EhealthReferralFind))]
    public async Task<IActionResult> FindReferrals([FromBody] EhealthReferralFindRequest req) => Ok(await _svc.FindReferralsAsync(req));
}
