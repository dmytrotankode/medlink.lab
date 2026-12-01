using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

[LabModule(LabModules.PathologyExt)]
public sealed class PathologyExtController : LisControllerBase
{
    private readonly PathologyExtService _svc;
    public PathologyExtController(PathologyExtService svc) => _svc = svc;

    [HttpPut("pathology/slides/{id}/wsi")]
    [OperationRight(nameof(ApplicationOperations.PathologyWsiAttach))]
    public async Task<IActionResult> AttachWsi(string id, [FromBody] PathWsiRequest req) => Ok(await _svc.AttachWsiAsync(id, req));

    [HttpDelete("pathology/slides/{id}/wsi")]
    [OperationRight(nameof(ApplicationOperations.PathologyWsiDetach))]
    public async Task<IActionResult> DetachWsi(string id) => Ok(await _svc.DetachWsiAsync(id));

    [HttpGet("pathology/cases/{id}/wsi")]
    [OperationRight(nameof(ApplicationOperations.PathologyJournalRead))]
    public async Task<IActionResult> CaseWsi(string id) => Ok(await _svc.CaseWsiAsync(id));

    /// <summary>Файл зображення скельця, що зберігається в ЛІС (FR-PAT-028): multipart/form-data, поле file; ліміт — Lab:Wsi:MaxUploadMb.
    /// З файлу будується піраміда тайлів для переглядача скелець.</summary>
    [HttpPost("pathology/slides/{id}/wsi/image")]
    [OperationRight(nameof(ApplicationOperations.PathologyWsiAttach))]
    [Consumes("multipart/form-data")]
    [DisableRequestSizeLimit]
    [RequestFormLimits(MultipartBodyLengthLimit = long.MaxValue)]
    public async Task<IActionResult> UploadImage(string id, IFormFile? file)
    {
        if (file == null || file.Length == 0) throw ValidationException.Field("file", "Файл не передано (поле form-data «file») або він порожній");
        await using var s = file.OpenReadStream();
        return StatusCode(201, await _svc.UploadImageAsync(id, s, file.FileName, file.ContentType));
    }

    [HttpGet("pathology/slides/{id}/wsi/image")]
    [OperationRight(nameof(ApplicationOperations.PathologyJournalRead))]
    public async Task<IActionResult> Image(string id)
    {
        var (a, path) = await _svc.ImageAsync(id);
        return path == null ? File(a.Content, a.ContentType, a.FileName) : PhysicalFile(path, a.ContentType, a.FileName, enableRangeProcessing: true);
    }

    [HttpDelete("pathology/slides/{id}/wsi/image")]
    [OperationRight(nameof(ApplicationOperations.PathologyWsiDetach))]
    public async Task<IActionResult> DeleteImage(string id) => Ok(await _svc.DeleteImageAsync(id));

    [HttpPost("pathology/slides/{id}/control")]
    [OperationRight(nameof(ApplicationOperations.PathologyIhcControlSet))]
    public async Task<IActionResult> Control(string id, [FromBody] PathControlRequest req) => Ok(await _svc.SetControlAsync(id, req));

    [HttpPost("pathology/cases/{id}/cito-discrepancy")]
    [OperationRight(nameof(ApplicationOperations.PathologyCitoDiscrepancySet))]
    public async Task<IActionResult> Discrepancy(string id, [FromBody] PathDiscrepancyRequest req) => Ok(await _svc.SetDiscrepancyAsync(id, req));

    [HttpPost("pathology/blocks/{id}/send-out")]
    [OperationRight(nameof(ApplicationOperations.PathologyBlockSendOut))]
    public async Task<IActionResult> SendOut(string id, [FromBody] PathSendOutRequest req) => StatusCode(201, await _svc.SendOutAsync(id, req));

    [HttpGet("pathology/send-outs")]
    [OperationRight(nameof(ApplicationOperations.PathologyJournalRead))]
    public async Task<IActionResult> SendOuts([FromQuery] string? status, [FromQuery] string? caseId) => Ok(await _svc.SendOutsAsync(status, caseId));

    [HttpPost("pathology/send-outs/{id}/return")]
    [OperationRight(nameof(ApplicationOperations.PathologySendOutReturn))]
    public async Task<IActionResult> Return(string id, [FromBody] PathSendOutReturnRequest req) => Ok(await _svc.ReturnAsync(id, req));

    [HttpPost("pathology/send-outs/{id}/cancel")]
    [OperationRight(nameof(ApplicationOperations.PathologySendOutCancel))]
    public async Task<IActionResult> Cancel(string id) => Ok(await _svc.CancelSendOutAsync(id));

    [HttpGet("pathology/devices")]
    [OperationRight(nameof(ApplicationOperations.PathologyJournalRead))]
    public async Task<IActionResult> Devices([FromQuery] bool all = false) => Ok(await _svc.DevicesAsync(all));

    [HttpPost("pathology/devices")]
    [OperationRight(nameof(ApplicationOperations.PathologyDeviceEdit))]
    public async Task<IActionResult> AddDevice([FromBody] PathDeviceRequest req) => StatusCode(201, await _svc.SaveDeviceAsync(null, req));

    [HttpPut("pathology/devices/{id}")]
    [OperationRight(nameof(ApplicationOperations.PathologyDeviceEdit))]
    public async Task<IActionResult> UpdateDevice(string id, [FromBody] PathDeviceRequest req) => Ok(await _svc.SaveDeviceAsync(id, req));

    [HttpGet("pathology/blocks/{id}/history")]
    [OperationRight(nameof(ApplicationOperations.PathologyJournalRead))]
    public async Task<IActionResult> BlockHistory(string id) => Ok(await _svc.BlockHistoryAsync(id));

    [HttpGet("pathology/analytics")]
    [OperationRight(nameof(ApplicationOperations.PathologyJournalRead))]
    public async Task<IActionResult> Analytics([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? kind) => Ok(await _svc.AnalyticsAsync(from, to, kind));
}
