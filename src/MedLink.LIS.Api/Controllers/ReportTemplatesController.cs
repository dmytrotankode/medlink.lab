using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class ReportTemplatesController : LisControllerBase
{
    private readonly ReportTemplateService _svc;
    public ReportTemplatesController(ReportTemplateService svc) => _svc = svc;

    [HttpGet("report-templates")]
    [OperationRight(nameof(ApplicationOperations.ReportTemplatesRead))]
    public async Task<IActionResult> List([FromQuery] string? variant) => Ok(await _svc.ListAsync(variant));

    [HttpGet("report-templates/{id}")]
    [OperationRight(nameof(ApplicationOperations.ReportTemplatesRead))]
    public async Task<IActionResult> Get(string id) => Ok(await _svc.GetAsync(id));

    /// <summary>Журнал версії шаблону бланка (FR-TL-020): скільки бланків випущено, чи можна редагувати, історія змін.</summary>
    [HttpGet("report-templates/{id}/history")]
    [OperationRight(nameof(ApplicationOperations.ReportTemplatesRead))]
    public async Task<IActionResult> History(string id) => Ok(await _svc.HistoryAsync(id));

    [HttpPost("report-templates")]
    [OperationRight(nameof(ApplicationOperations.ReportTemplateCreate))]
    public async Task<IActionResult> Create([FromBody] ReportTemplateRequest req) => StatusCode(201, await _svc.CreateAsync(req));

    [HttpPut("report-templates/{id}")]
    [OperationRight(nameof(ApplicationOperations.ReportTemplateUpdate))]
    public async Task<IActionResult> Update(string id, [FromBody] ReportTemplateRequest req) => Ok(await _svc.UpdateAsync(id, req));

    [HttpPost("report-templates/{id}/activate")]
    [OperationRight(nameof(ApplicationOperations.ReportTemplateActivate))]
    public async Task<IActionResult> Activate(string id) => Ok(await _svc.ActivateAsync(id));

    [HttpDelete("report-templates/{id}")]
    [OperationRight(nameof(ApplicationOperations.ReportTemplateDelete))]
    public async Task<IActionResult> Delete(string id) => Ok(await _svc.DeleteAsync(id));
}
