using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Stand;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MedLink.LIS.Api.Controllers;

/// <summary>Пульт показу: доступний лише адміністратору і лише коли ввімкнено Lab:StandConsole:Enabled (інакше стан — enabled=false, дії — 404).</summary>
public sealed class StandConsoleController : LisControllerBase, IActionFilter
{
    private readonly StandConsoleService _svc;
    private readonly IConfiguration _cfg;
    private readonly StandRollForwardService _roll;
    private readonly StandFreezeService _freeze;
    private readonly LisDbContext _db;
    private readonly ICurrentEmployee _current;
    public StandConsoleController(StandConsoleService svc, IConfiguration cfg, StandRollForwardService roll, StandFreezeService freeze, LisDbContext db, ICurrentEmployee current)
    {
        _svc = svc; _cfg = cfg; _roll = roll; _freeze = freeze; _db = db; _current = current;
    }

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

    /// <summary>Свіжість стенду для поточної організації: інваріанти «на ранок» (без змін), заморозка, останній прогін.</summary>
    [HttpGet("stand-console/freshness")]
    [OperationRight(nameof(ApplicationOperations.StandConsoleManage))]
    public async Task<IActionResult> Freshness()
    {
        var tenant = _roll.TenantFor(_db.CurrentTenantId);
        var report = await _roll.FreshnessAsync(_db, HttpContext.RequestServices, tenant);
        return Ok(new { freeze = await _freeze.GetAsync(), lastRun = await _roll.LastRunAsync(_db), tenant = report });
    }

    /// <summary>«Прокрутити зараз»: прокрутка вперед поточної організації (dryRun — лише звіт).</summary>
    [HttpPost("stand-console/roll-forward")]
    [OperationRight(nameof(ApplicationOperations.StandConsoleManage))]
    public async Task<IActionResult> RollForward([FromQuery] bool dryRun = false) =>
        Ok(await _roll.RollForwardCurrentAsync(_db, HttpContext.RequestServices, dryRun, HttpContext.RequestAborted));

    /// <summary>Заморозка стенду на час запису відео (за замовчуванням 24 год).</summary>
    [HttpPost("stand-console/freeze")]
    [OperationRight(nameof(ApplicationOperations.StandConsoleManage))]
    public async Task<IActionResult> Freeze([FromBody] StandFreezeRequest? req) => Ok(await _freeze.SetAsync(req ?? new StandFreezeRequest(), _current.FullName));

    [HttpDelete("stand-console/freeze")]
    [OperationRight(nameof(ApplicationOperations.StandConsoleManage))]
    public async Task<IActionResult> Unfreeze() => Ok(await _freeze.ClearAsync(_current.FullName));
}

/// <summary>
/// Автоматика стенду (нічна задача сервера, диригент пісочниці): ключ X-MedLink-Stand-Key (Lab:StandConsole:AutomationKey), без користувача.
/// Без Lab:StandConsole:Enabled або ключа маршрутів немає (404).
/// </summary>
[Microsoft.AspNetCore.Authorization.AllowAnonymous]
[ServiceFilter(typeof(StandAutomationKeyFilter))]
public sealed class StandAutomationController : LisControllerBase
{
    private readonly StandRollForwardService _roll;
    private readonly StandFreezeService _freeze;
    public StandAutomationController(StandRollForwardService roll, StandFreezeService freeze) { _roll = roll; _freeze = freeze; }

    /// <summary>Прокрутка вперед усіх організацій стенду (або однієї — tenantId).</summary>
    [HttpPost("stand-console/automation/roll-forward")]
    public async Task<IActionResult> RollForward([FromQuery] bool dryRun = false, [FromQuery] string? tenantId = null) =>
        Ok(await _roll.RollForwardAllAsync(dryRun, tenantId, HttpContext.RequestAborted));

    [HttpGet("stand-console/automation/freshness")]
    public async Task<IActionResult> Freshness() => Ok(await _roll.FreshnessAllAsync(HttpContext.RequestAborted));

    /// <summary>Стан заморозки — диригент пісочниці перевіряє його перед кожною хвилею.</summary>
    [HttpGet("stand-console/automation/status")]
    public async Task<IActionResult> Status() => Ok(new { freeze = await _freeze.GetAsync(HttpContext.RequestAborted) });

    [HttpPost("stand-console/automation/freeze")]
    public async Task<IActionResult> Freeze([FromBody] StandFreezeRequest? req) => Ok(await _freeze.SetAsync(req ?? new StandFreezeRequest(), "автоматика стенду"));

    [HttpDelete("stand-console/automation/freeze")]
    public async Task<IActionResult> Unfreeze() => Ok(await _freeze.ClearAsync("автоматика стенду"));
}
