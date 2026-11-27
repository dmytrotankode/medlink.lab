// Вбудований редактор документів і файлове сховище ЛІС (FR-TND-009).
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;


public sealed class DocumentsController : LisControllerBase
{
    private readonly DocumentStoreService _svc;
    public DocumentsController(DocumentStoreService svc) => _svc = svc;

    /// <summary>Документи, доступні поточній ролі; category = TEMPLATE | SOP | ACT | OTHER.</summary>
    [HttpGet("documents")]
    [OperationRight(nameof(ApplicationOperations.ReportTemplatesRead))]
    public async Task<IActionResult> List([FromQuery] string? category) => Ok(await _svc.ListAsync(category));

    /// <summary>Створити порожній документ (JSON: name, kind) або завантажити файл DOCX/RTF/XLSX (multipart: file + name, category, roles).</summary>
    [HttpPost("documents")]
    [OperationRight(nameof(ApplicationOperations.DocumentsEdit))]
    [RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> Create([FromForm] DocumentCreateRequest r, IFormFile? file)
    {
        byte[]? bytes = null;
        if (file is { Length: > 0 }) { using var ms = new MemoryStream(); await file.CopyToAsync(ms); bytes = ms.ToArray(); }
        return Ok(await _svc.CreateAsync(r, file?.FileName, bytes));
    }

    /// <summary>Вміст для редактора: {body:{html}} для DOCX/RTF або {body:{sheets}} для XLSX; version — певна версія.</summary>
    [HttpGet("documents/{id}/editor")]
    [OperationRight(nameof(ApplicationOperations.ReportTemplatesRead))]
    public async Task<IActionResult> Editor(string id, [FromQuery] int? version) => Ok(await _svc.EditorAsync(id, version));

    /// <summary>Зберегти зміни як нову версію; baseVersion — захист від одночасного редагування (409 DOCUMENT_VERSION_CONFLICT).</summary>
    [HttpPut("documents/{id}")]
    [OperationRight(nameof(ApplicationOperations.DocumentsEdit))]
    public async Task<IActionResult> Save(string id, [FromBody] DocumentSaveRequest r) => Ok(await _svc.SaveAsync(id, r));

    [HttpGet("documents/{id}/versions")]
    [OperationRight(nameof(ApplicationOperations.ReportTemplatesRead))]
    public async Task<IActionResult> Versions(string id) => Ok(await _svc.VersionsAsync(id));

    [HttpPost("documents/{id}/versions/{version:int}/restore")]
    [OperationRight(nameof(ApplicationOperations.DocumentsEdit))]
    public async Task<IActionResult> Restore(string id, int version) => Ok(await _svc.RestoreAsync(id, version));

    /// <summary>Завантажити файл (поточну або вказану версію) у вихідному форматі або як .doc / .xls / .docx / .rtf (format, FR-TND-041).</summary>
    [HttpGet("documents/{id}/file")]
    [OperationRight(nameof(ApplicationOperations.ReportTemplatesRead))]
    public async Task<IActionResult> Download(string id, [FromQuery] int? version, [FromQuery] string? format = null)
    {
        var (content, name, type) = await _svc.DownloadAsync(id, version, format);
        return File(content, type, name);
    }

    [HttpDelete("documents/{id}")]
    [OperationRight(nameof(ApplicationOperations.DocumentsEdit))]
    public async Task<IActionResult> Delete(string id) { await _svc.DeleteAsync(id); return NoContent(); }
}
