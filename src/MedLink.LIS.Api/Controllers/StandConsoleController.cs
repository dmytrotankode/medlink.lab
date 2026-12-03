using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MedLink.LIS.Api.Controllers;

/// <summary>Пульт показу: доступний лише адміністратору і лише коли ввімкнено Lab:StandConsole:Enabled (інакше стан — enabled=false, дії — 404).</summary>
public sealed class StandConsoleController : LisControllerBase, IActionFilter
{
    private readonly StandConsoleService _svc;
    private readonly IConfiguration _cfg;
    public StandConsoleController(StandConsoleService svc, IConfiguration cfg) { _svc = svc; _cfg = cfg; }

    [NonAction]
    public void OnActionExecuting(ActionExecutingContext context)
    {
        // стан відповідає завжди (меню ховає пункт), решта дій без увімкнення не існує
        if (!StandConsoleService.Enabled(_cfg))
            context.Result = context.ActionDescriptor.RouteValues.TryGetValue("action", out var a) && a == nameof(Status) ? Ok(new { enabled = false }) : NotFound();
    }

    [NonAction]
    public void OnActionExecuted(ActionExecutedContext context) { }

    [HttpGet("stand-console/status")]
    [OperationRight(nameof(ApplicationOperations.StandConsoleManage))]
    public async Task<IActionResult> Status() => Ok(await _svc.StatusAsync());

    [HttpPost("stand-console/reset")]
    [OperationRight(nameof(ApplicationOperations.StandConsoleManage))]
    public async Task<IActionResult> Reset() => Ok(await _svc.ResetAsync());

    [HttpPost("stand-console/prepare")]
    [OperationRight(nameof(ApplicationOperations.StandConsoleManage))]
    public async Task<IActionResult> Prepare() => Ok(await _svc.PrepareAsync());

    [HttpPost("stand-console/events/mis-referral")]
    [OperationRight(nameof(ApplicationOperations.StandConsoleManage))]
    public async Task<IActionResult> MisReferral([FromBody] StandEventRequest? req) => Ok(await _svc.MisReferralAsync(req ?? new StandEventRequest()));

    [HttpPost("stand-console/events/analyzer-result")]
    [OperationRight(nameof(ApplicationOperations.StandConsoleManage))]
    public async Task<IActionResult> AnalyzerResult() => Ok(await _svc.AnalyzerResultAsync(false));

    [HttpPost("stand-console/events/critical")]
    [OperationRight(nameof(ApplicationOperations.StandConsoleManage))]
    public async Task<IActionResult> Critical() => Ok(await _svc.AnalyzerResultAsync(true));

    [HttpPost("stand-console/events/mass-casualty")]
    [OperationRight(nameof(ApplicationOperations.StandConsoleManage))]
    public async Task<IActionResult> MassCasualty([FromBody] StandEventRequest? req) => Ok(await _svc.MassCasualtyAsync(req ?? new StandEventRequest()));
}
