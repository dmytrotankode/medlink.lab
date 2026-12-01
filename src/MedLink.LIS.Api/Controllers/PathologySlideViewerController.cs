using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Wsi;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace MedLink.LIS.Api.Controllers;

/// <summary>Переглядач скелець: піраміда тайлів DZI, метадані, анотації лікаря, знімки поля зору.</summary>
[LabModule(LabModules.PathologyExt)]
public sealed class PathologySlideViewerController : LisControllerBase
{
    private readonly SlideViewerService _svc;
    public PathologySlideViewerController(SlideViewerService svc) => _svc = svc;

    /// <summary>Дескриптор зображення скельця: стан піраміди, розміри, тайли, мкм/піксель, збільшення, фарбування, блок.
    /// format=xml — стандартний DZI-дескриптор готової піраміди.</summary>
    [HttpGet("pathology/slides/{id}/dzi")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Dzi(string id, [FromQuery] string? format)
    {
        if (string.Equals(format, "xml", StringComparison.OrdinalIgnoreCase)) return Content(await _svc.DziXmlAsync(id), "application/xml");
        return Ok(await _svc.DescriptorAsync(id));
    }

    /// <summary>Тайл піраміди: {level}/{col}_{row}.jpg.</summary>
    [HttpGet("pathology/slides/{id}/tiles/{level:int}/{tile}")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Tile(string id, int level, string tile)
    {
        var (path, imageId) = await _svc.TileAsync(id, level, tile);
        Response.Headers[HeaderNames.CacheControl] = "private, max-age=86400";
        return PhysicalFile(path, "image/jpeg", new DateTimeOffset(System.IO.File.GetLastWriteTimeUtc(path)), new EntityTagHeaderValue($"\"{imageId[..8]}-{level}-{tile}\""));
    }

    [HttpPut("pathology/slides/{id}/wsi/meta")]
    [OperationRight(nameof(ApplicationOperations.PathologyWsiAttach))]
    public async Task<IActionResult> Meta(string id, [FromBody] SlideMetaRequest req) => Ok(await _svc.SetMetaAsync(id, req));

    [HttpGet("pathology/slides/{id}/annotations")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Annotations(string id) => Ok(await _svc.AnnotationsAsync(id));

    [HttpPost("pathology/slides/{id}/annotations")]
    [OperationRight(nameof(ApplicationOperations.PathologyReportSave))]
    public async Task<IActionResult> AddAnnotation(string id, [FromBody] SlideAnnotationRequest req) => StatusCode(201, await _svc.AddAnnotationAsync(id, req));

    [HttpPut("pathology/slide-annotations/{id}")]
    [OperationRight(nameof(ApplicationOperations.PathologyReportSave))]
    public async Task<IActionResult> UpdateAnnotation(string id, [FromBody] SlideAnnotationRequest req) => Ok(await _svc.UpdateAnnotationAsync(id, req));

    [HttpDelete("pathology/slide-annotations/{id}")]
    [OperationRight(nameof(ApplicationOperations.PathologyReportSave))]
    public async Task<IActionResult> DeleteAnnotation(string id) => Ok(await _svc.DeleteAnnotationAsync(id));

    /// <summary>Знімок поточного поля зору для висновку: multipart/form-data, поле file (PNG або JPEG, до 10 МБ).</summary>
    [HttpPost("pathology/slides/{id}/snapshots")]
    [OperationRight(nameof(ApplicationOperations.PathologyReportSave))]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(11_000_000)]
    public async Task<IActionResult> AddSnapshot(string id, IFormFile? file)
    {
        if (file == null || file.Length == 0) throw ValidationException.Field("file", "Файл не передано (поле form-data «file») або він порожній");
        await using var s = file.OpenReadStream();
        return StatusCode(201, await _svc.AddSnapshotAsync(id, s, file.ContentType));
    }

    [HttpGet("pathology/slides/{id}/snapshots")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> SlideSnapshots(string id) => Ok(await _svc.SnapshotsAsync(id, null));

    [HttpGet("pathology/cases/{id}/snapshots")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> CaseSnapshots(string id) => Ok(await _svc.SnapshotsAsync(null, id));

    [HttpGet("pathology/snapshots/{id}")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Snapshot(string id) { var a = await _svc.SnapshotAsync(id); return File(a.Content, a.ContentType, a.FileName); }

    [HttpDelete("pathology/snapshots/{id}")]
    [OperationRight(nameof(ApplicationOperations.PathologyReportSave))]
    public async Task<IActionResult> DeleteSnapshot(string id) => Ok(await _svc.DeleteSnapshotAsync(id));
}
