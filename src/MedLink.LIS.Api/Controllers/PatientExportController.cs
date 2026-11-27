// Вивантаження даних пацієнта (FR-GAP-073).
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;


public sealed class PatientExportController : LisControllerBase
{
    private readonly PatientExportService _svc;
    public PatientExportController(PatientExportService svc) => _svc = svc;

    /// <summary>Усі дані пацієнта поточної організації одним JSON (файл для завантаження).</summary>
    [HttpGet("patients/{id}/export")]
    [OperationRight(nameof(ApplicationOperations.PatientDataExport))]
    public async Task<IActionResult> Export(string id)
    {
        var data = await _svc.ExportAsync(id);
        Response.Headers["Content-Disposition"] = $"attachment; filename=\"patient-{id}.json\"";
        return Ok(data);
    }
}
