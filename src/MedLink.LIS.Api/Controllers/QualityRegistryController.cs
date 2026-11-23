using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class QualityRegistryController : LisControllerBase
{
    private readonly QualityRegistryService _svc;
    public QualityRegistryController(QualityRegistryService svc) => _svc = svc;

    [HttpGet("patients/duplicates")]
    [OperationRight(nameof(ApplicationOperations.PatientDuplicatesRead))]
    public async Task<IActionResult> Duplicates([FromQuery] string? lastName, [FromQuery] string? firstName, [FromQuery] DateTime? birthday, [FromQuery] string? phone, [FromQuery] string? ipn)
        => Ok(await _svc.FindDuplicatesAsync(lastName, firstName, birthday, phone, ipn));

    [HttpGet("patients/{id}/duplicates")]
    [OperationRight(nameof(ApplicationOperations.PatientDuplicatesRead))]
    public async Task<IActionResult> DuplicatesOf(string id) => Ok(await _svc.DuplicatesOfAsync(id));

    [HttpGet("patients/{id}/consents")]
    [OperationRight(nameof(ApplicationOperations.PatientConsentsRead))]
    public async Task<IActionResult> Consents(string id) => Ok(await _svc.ConsentsAsync(id));

    [HttpPut("patients/{id}/consents")]
    [OperationRight(nameof(ApplicationOperations.PatientConsentSet))]
    public async Task<IActionResult> SetConsent(string id, [FromBody] ConsentRequest req) => Ok(await _svc.SetConsentAsync(id, req));

    [HttpGet("sops")]
    [OperationRight(nameof(ApplicationOperations.SopsRead))]
    public async Task<IActionResult> Sops([FromQuery] string? status, [FromQuery] string? targetKind, [FromQuery] string? targetCode) => Ok(await _svc.SopsAsync(status, targetKind, targetCode));

    [HttpPost("sops")]
    [OperationRight(nameof(ApplicationOperations.SopCreate))]
    public async Task<IActionResult> CreateSop([FromBody] SopRequest req) => StatusCode(201, await _svc.CreateSopAsync(req));

    [HttpPost("sops/{id}/activate")]
    [OperationRight(nameof(ApplicationOperations.SopActivate))]
    public async Task<IActionResult> ActivateSop(string id) => Ok(await _svc.ActivateSopAsync(id));

    [HttpGet("competencies")]
    [OperationRight(nameof(ApplicationOperations.CompetenciesRead))]
    public async Task<IActionResult> Competencies([FromQuery] string? employeeId, [FromQuery] string? kind, [FromQuery] string? targetCode) => Ok(await _svc.CompetenciesAsync(employeeId, kind, targetCode));

    [HttpPost("competencies")]
    [OperationRight(nameof(ApplicationOperations.CompetencyGrant))]
    public async Task<IActionResult> Grant([FromBody] CompetencyRequest req) => StatusCode(201, await _svc.GrantCompetencyAsync(req));

    [HttpPost("competencies/{id}/revoke")]
    [OperationRight(nameof(ApplicationOperations.CompetencyRevoke))]
    public async Task<IActionResult> Revoke(string id, [FromBody] ReasonBody? body) { await _svc.RevokeCompetencyAsync(id, body?.Reason); return NoContent(); }

    [HttpGet("competencies/check")]
    [OperationRight(nameof(ApplicationOperations.CompetenciesRead))]
    public async Task<IActionResult> Check([FromQuery] string employeeId, [FromQuery] string kind, [FromQuery] string targetCode) => Ok(await _svc.CheckCompetencyAsync(employeeId, kind, targetCode));

    [HttpGet("competencies/verify-check/{orderTestId}")]
    [OperationRight(nameof(ApplicationOperations.CompetenciesRead))]
    public async Task<IActionResult> VerifyCheck(string orderTestId, [FromQuery] string? employeeId) => Ok(await _svc.VerifyCompetencyAsync(orderTestId, employeeId));

    [HttpGet("sops/for-screen/{screen}")]
    [OperationRight(nameof(ApplicationOperations.SopsForScreenRead))]
    public async Task<IActionResult> SopsForScreen(string screen, [FromQuery] string? testCode, [FromQuery] string? analyzerCode, [FromQuery] string? sectionCode)
        => Ok(await _svc.SopsForScreenAsync(screen, testCode, analyzerCode, sectionCode));

    [HttpPost("sops/{id}/acknowledge")]
    [OperationRight(nameof(ApplicationOperations.SopAcknowledge))]
    public async Task<IActionResult> AcknowledgeSop(string id) => Ok(await _svc.AcknowledgeSopAsync(id));

    [HttpGet("sops/{id}/acknowledgements")]
    [OperationRight(nameof(ApplicationOperations.SopAcknowledgementsRead))]
    public async Task<IActionResult> SopAcknowledgements(string id) => Ok(await _svc.SopAcknowledgementsAsync(id));
}

public sealed class PatientMergeController : LisControllerBase
{
    private readonly PatientMergeService _svc;
    public PatientMergeController(PatientMergeService svc) => _svc = svc;

    [HttpGet("patients/{id}/merge-preview")]
    [OperationRight(nameof(ApplicationOperations.PatientMergePreview))]
    public async Task<IActionResult> Preview(string id, [FromQuery] string? targetId) => Ok(await _svc.PreviewAsync(id, targetId ?? ""));

    [HttpPost("patients/{id}/merge")]
    [OperationRight(nameof(ApplicationOperations.PatientMerge))]
    public async Task<IActionResult> Merge(string id, [FromBody] PatientMergeRequest req) => Ok(await _svc.MergeAsync(id, req));

    [HttpGet("patients/merges")]
    [OperationRight(nameof(ApplicationOperations.PatientMergesRead))]
    public async Task<IActionResult> Journal([FromQuery] string? patientId) => Ok(await _svc.JournalAsync(patientId));
}
