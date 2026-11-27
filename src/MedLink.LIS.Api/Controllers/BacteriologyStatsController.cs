// Статистика бактеріологічних результатів (FR-TND-019): збудники, чутливість, відділення, внутрішньолікарняні.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

[LabModule(LabModules.Microbiology)]
public sealed class BacteriologyStatsController : LisControllerBase
{
    private readonly BacteriologyStatsService _svc;
    public BacteriologyStatsController(BacteriologyStatsService svc) => _svc = svc;

    [HttpGet("microbiology/statistics")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Stats([FromQuery] BacteriologyStatsQuery q) => Ok(await _svc.StatsAsync(q));
}
