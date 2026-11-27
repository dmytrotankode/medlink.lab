// Конструктор звітів (FR-TL-019, FR-TND-018): набори даних, збережені звіти з ролями доступу, формування в усіх форматах (FR-TND-008).
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;


public sealed class ReportDesignerController : LisControllerBase
{
    private readonly ReportDesignerService _svc;
    public ReportDesignerController(ReportDesignerService svc) => _svc = svc;

    /// <summary>Набори даних і поля, доступні для побудови звіту.</summary>
    [HttpGet("report-designer/datasets")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public IActionResult Datasets() => Ok(_svc.Catalog());

    /// <summary>Звіти конструктора, доступні поточній ролі (меню звітів).</summary>
    [HttpGet("report-designer/reports")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> List() => Ok(await _svc.ListAsync());

    [HttpGet("report-designer/reports/{id}")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Get(string id) => Ok(await _svc.GetAsync(id));

    [HttpPost("report-designer/reports")]
    [OperationRight(nameof(ApplicationOperations.ReportDesigner))]
    public async Task<IActionResult> Create([FromBody] ReportDefinitionRequest r) => Ok(await _svc.SaveAsync(null, r));

    [HttpPut("report-designer/reports/{id}")]
    [OperationRight(nameof(ApplicationOperations.ReportDesigner))]
    public async Task<IActionResult> Update(string id, [FromBody] ReportDefinitionRequest r) => Ok(await _svc.SaveAsync(id, r));

    [HttpDelete("report-designer/reports/{id}")]
    [OperationRight(nameof(ApplicationOperations.ReportDesigner))]
    public async Task<IActionResult> Delete(string id) { await _svc.DeleteAsync(id); return NoContent(); }

    /// <summary>Формування звіту: from/to та додаткові фільтри-параметри; format=json|pdf|xlsx|csv|html|docx|rtf|odt|ods|jpeg|png|dbf.</summary>
    [HttpGet("report-designer/reports/{id}/run")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Run(string id, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string format = "json", [FromQuery] int? codePage = null)
    {
        var table = await _svc.RunAsync(id, new ReportRunRequest { From = from, To = to }, format);
        return TableResult(table, format, "report-" + id[..Math.Min(8, id.Length)], codePage);
    }

    [HttpPost("report-designer/reports/{id}/run")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> RunWithFilters(string id, [FromBody] ReportRunRequest req, [FromQuery] string format = "json", [FromQuery] int? codePage = null)
    {
        var table = await _svc.RunAsync(id, req ?? new(), format);
        return TableResult(table, format, "report-" + id[..Math.Min(8, id.Length)], codePage);
    }
}
