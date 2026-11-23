using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class ConclusionController : LisControllerBase
{
    private readonly ConclusionService _svc;
    public ConclusionController(ConclusionService svc) => _svc = svc;

    [HttpGet("conclusion-templates")]
    [OperationRight(nameof(ApplicationOperations.ConclusionTemplatesRead))]
    public async Task<IActionResult> Templates([FromQuery] string? search, [FromQuery] string? profileId, [FromQuery] string? serviceId, [FromQuery] bool includeInactive = false)
        => Ok(await _svc.TemplatesAsync(search, profileId, serviceId, includeInactive));

    [HttpGet("conclusion-templates/{id}")]
    [OperationRight(nameof(ApplicationOperations.ConclusionTemplatesRead))]
    public async Task<IActionResult> Template(string id) => Ok(await _svc.TemplateAsync(id));

    [HttpPost("conclusion-templates")]
    [OperationRight(nameof(ApplicationOperations.ConclusionTemplateEdit))]
    public async Task<IActionResult> Create([FromBody] ConclusionTemplateRequest req) => StatusCode(201, await _svc.SaveTemplateAsync(null, req));

    [HttpPut("conclusion-templates/{id}")]
    [OperationRight(nameof(ApplicationOperations.ConclusionTemplateEdit))]
    public async Task<IActionResult> Update(string id, [FromBody] ConclusionTemplateRequest req) => Ok(await _svc.SaveTemplateAsync(id, req));

    [HttpDelete("conclusion-templates/{id}")]
    [OperationRight(nameof(ApplicationOperations.ConclusionTemplateDelete))]
    public async Task<IActionResult> Delete(string id) { await _svc.DeleteTemplateAsync(id); return NoContent(); }

    [HttpGet("orders/{id}/ehealth/conclusion")]
    [OperationRight(nameof(ApplicationOperations.OrderConclusionRead))]
    public async Task<IActionResult> Get(string id) => Ok(await _svc.GetOrderAsync(id));

    [HttpPut("orders/{id}/ehealth/conclusion")]
    [OperationRight(nameof(ApplicationOperations.OrderConclusionSave))]
    public async Task<IActionResult> Save(string id, [FromBody] OrderConclusionRequest req) => Ok(await _svc.SaveOrderAsync(id, req));

    [HttpPost("orders/{id}/ehealth/conclusion/indicators-text")]
    [OperationRight(nameof(ApplicationOperations.OrderConclusionRead))]
    public async Task<IActionResult> IndicatorsText(string id, [FromBody] IndicatorsTextRequest req) => Ok(await _svc.IndicatorsTextAsync(id, req));
}
