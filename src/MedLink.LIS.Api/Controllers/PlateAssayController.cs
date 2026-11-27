// ПЛР / ІФА (FR-TL-031, FR-TL-032): протоколи — PlateAssaySettings; імпорт серій і перенесення результатів — PlateAssayRun.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class PlateAssayController : LisControllerBase
{
    private readonly PlateAssayService _svc;
    public PlateAssayController(PlateAssayService svc) => _svc = svc;

    [HttpGet("plate-assays/protocols")]
    public async Task<IActionResult> Protocols([FromQuery] string? kind) => Ok(await _svc.ProtocolsAsync(kind));

    [HttpPost("plate-assays/protocols")]
    [OperationRight(nameof(ApplicationOperations.PlateAssaySettings))]
    public async Task<IActionResult> Create([FromBody] AssayProtocolRequest req) => StatusCode(201, await _svc.SaveProtocolAsync(null, req));

    [HttpPut("plate-assays/protocols/{id}")]
    [OperationRight(nameof(ApplicationOperations.PlateAssaySettings))]
    public async Task<IActionResult> Update(string id, [FromBody] AssayProtocolRequest req) => Ok(await _svc.SaveProtocolAsync(id, req));

    [HttpGet("plate-assays/runs")]
    public async Task<IActionResult> Runs([FromQuery] string? kind) => Ok(await _svc.RunsAsync(kind));

    [HttpGet("plate-assays/runs/{id}")]
    public async Task<IActionResult> Run(string id) => Ok(await _svc.RunAsync(id));

    /// <summary>Імпорт файлу ампліфікатора/рідера й розрахунок серії.</summary>
    [HttpPost("plate-assays/runs")]
    [OperationRight(nameof(ApplicationOperations.PlateAssayRun))]
    public async Task<IActionResult> Import([FromBody] PlateRunRequest req) => StatusCode(201, await _svc.ImportAsync(req));

    /// <summary>Перенесення валідних результатів лунок у замовлення.</summary>
    [HttpPost("plate-assays/runs/{id}/apply")]
    [OperationRight(nameof(ApplicationOperations.PlateAssayRun))]
    public async Task<IActionResult> Apply(string id) => Ok(await _svc.ApplyAsync(id));
}
