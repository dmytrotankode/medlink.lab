using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class WorkReportsController : LisControllerBase
{
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private readonly WorkReportsService _svc;
    public WorkReportsController(WorkReportsService svc) => _svc = svc;

    [HttpGet("work/summary")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Summary([FromQuery] WorkFilter f) => Ok(await _svc.SummaryAsync(f));

    [HttpGet("work/by-analyzer/{analyzerId}")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> ByAnalyzer(string analyzerId, [FromQuery] WorkFilter f) => Ok(await _svc.ByAnalyzerAsync(analyzerId, f));

    [HttpGet("work/by-patient")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Patients([FromQuery] WorkFilter f) => Ok(await _svc.PatientsAsync(f));

    [HttpGet("work/by-patient/{patientId}")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> ByPatient(string patientId, [FromQuery] WorkFilter f) => Ok(await _svc.ByPatientAsync(patientId, f));

    [HttpGet("work/by-service")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Services([FromQuery] WorkFilter f) => Ok(await _svc.ServicesAsync(f));

    [HttpGet("work/by-service/{serviceCode}")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> ByService(string serviceCode, [FromQuery] WorkFilter f) => Ok(await _svc.ByServiceAsync(serviceCode, f));

    [HttpGet("work/export")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Export([FromQuery] string view, [FromQuery] string? key, [FromQuery] WorkFilter f) => File(await _svc.ExportAsync(view, key, f), XlsxType, $"work-{view}.xlsx");

    [HttpGet("reports")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Reports() => Ok(await _svc.ListAsync());

    [HttpGet("reports/cumulative/{patientId}")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Cumulative(string patientId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? group, [FromQuery] bool abnormalOnly = false)
        => Ok(await _svc.CumulativeAsync(patientId, from, to, group, abnormalOnly));

    [HttpPost("reports/stat-daily/rebuild")]
    [OperationRight(nameof(ApplicationOperations.StatDailyRebuild))]
    public async Task<IActionResult> Rebuild([FromQuery] DateTime from, [FromQuery] DateTime to) => Ok(await _svc.RebuildStatDailyAsync(from, to));

    [HttpGet("reports/{type}")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Report(string type, [FromQuery] WorkFilter f, [FromQuery] string format = "json")
    {
        var table = await _svc.BuildAsync(type, f, format);
        return format.ToLowerInvariant() switch
        {
            "xlsx" => File(WorkReportsService.Xlsx(table), XlsxType, $"report-{type}.xlsx"),
            "pdf" => File(WorkReportsService.Pdf(table), "application/pdf", $"report-{type}.pdf"),
            _ => Ok(table)
        };
    }
}
