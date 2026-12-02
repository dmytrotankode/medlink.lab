using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

/// <summary>Масове надходження постраждалих: тимчасові картки, CITO-панель «Травма», етикетки, черга, ідентифікація.</summary>
public sealed class MassCasualtyController : LisControllerBase
{
    private readonly MassCasualtyService _svc;
    public MassCasualtyController(MassCasualtyService svc) => _svc = svc;

    [HttpPost("mass-casualty/register")]
    [OperationRight(nameof(ApplicationOperations.MassCasualtyRegister))]
    public async Task<IActionResult> Register([FromBody] MassCasualtyRequest req) => StatusCode(201, await _svc.RegisterAsync(req));

    [HttpGet("mass-casualty/queue")]
    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    public async Task<IActionResult> Queue([FromQuery] bool includeClosed = false) => Ok(await _svc.QueueAsync(includeClosed));

    [HttpGet("mass-casualty/labels.pdf")]
    [OperationRight(nameof(ApplicationOperations.MassCasualtyRegister))]
    public async Task<IActionResult> Labels([FromQuery] string orderIds, [FromQuery] string? size) =>
        File(await _svc.LabelsPdfAsync((orderIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), size), "application/pdf", "mass-casualty-labels.pdf");

    [HttpPost("mass-casualty/patients/{id}/identify")]
    [OperationRight(nameof(ApplicationOperations.MassCasualtyRegister))]
    public async Task<IActionResult> Identify(string id, [FromBody] MassCasualtyIdentifyRequest req) => Ok(await _svc.IdentifyAsync(id, req));

    [HttpGet("mass-casualty/panel")]
    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    public async Task<IActionResult> Panel() => Ok(await _svc.PanelAsync());

    [HttpPut("mass-casualty/panel")]
    [OperationRight(nameof(ApplicationOperations.MassCasualtyPanelEdit))]
    public async Task<IActionResult> SavePanel([FromBody] MassCasualtyPanelRequest req) => Ok(await _svc.SavePanelAsync(req));
}

/// <summary>Районні лікарні (клієнти-замовники): показники за період і акт виконаних робіт.</summary>
public sealed class DistrictAnalyticsController : LisControllerBase
{
    private readonly DistrictAnalyticsService _svc;
    public DistrictAnalyticsController(DistrictAnalyticsService svc) => _svc = svc;

    [HttpGet("analytics/districts")]
    [OperationRight(nameof(ApplicationOperations.FinanceReportsRead))]
    public async Task<IActionResult> Summary([FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.SummaryAsync(from, to));

    [HttpGet("analytics/districts/{payerId}/act")]
    [OperationRight(nameof(ApplicationOperations.FinanceReportsRead))]
    public async Task<IActionResult> Act(string payerId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? format = "json") =>
        TableResult(await _svc.ActAsync(payerId, from, to), format, $"act-{payerId}");
}
