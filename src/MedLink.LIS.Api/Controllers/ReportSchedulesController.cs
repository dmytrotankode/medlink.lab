// Збережені варіанти параметрів звітів і розсилка за розкладом (FR-RPT-014).
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;


public sealed class ReportSchedulesController : LisControllerBase
{
    private readonly ReportScheduleService _svc;
    public ReportSchedulesController(ReportScheduleService svc) => _svc = svc;

    /// <summary>Мої розсилки та збережені варіанти параметрів (адміністратор бачить усі).</summary>
    [HttpGet("report-schedules")]
    [OperationRight(nameof(ApplicationOperations.ReportSchedules))]
    public async Task<IActionResult> List() => Ok(await _svc.ListAsync());

    [HttpPost("report-schedules")]
    [OperationRight(nameof(ApplicationOperations.ReportSchedules))]
    public async Task<IActionResult> Create([FromBody] ReportScheduleRequest r) => Ok(await _svc.SaveAsync(null, r));

    [HttpPut("report-schedules/{id}")]
    [OperationRight(nameof(ApplicationOperations.ReportSchedules))]
    public async Task<IActionResult> Update(string id, [FromBody] ReportScheduleRequest r) => Ok(await _svc.SaveAsync(id, r));

    [HttpDelete("report-schedules/{id}")]
    [OperationRight(nameof(ApplicationOperations.ReportSchedules))]
    public async Task<IActionResult> Delete(string id) { await _svc.DeleteAsync(id); return NoContent(); }

    /// <summary>Надіслати звіт одержувачам прямо зараз. Відповідь: {status: SENT|FAILED|NOT_CONFIGURED, error, rows}.</summary>
    [HttpPost("report-schedules/{id}/run")]
    [OperationRight(nameof(ApplicationOperations.ReportSchedules))]
    public async Task<IActionResult> Run(string id) => Ok(await _svc.RunNowAsync(id));

    /// <summary>Переглянути звіт за збереженими параметрами без відправки; format=json|xlsx|pdf|…</summary>
    [HttpGet("report-schedules/{id}/preview")]
    [OperationRight(nameof(ApplicationOperations.ReportSchedules))]
    public async Task<IActionResult> Preview(string id, [FromQuery] string format = "json") => TableResult(await _svc.PreviewAsync(id), format, "report-" + id[..Math.Min(8, id.Length)]);
}
