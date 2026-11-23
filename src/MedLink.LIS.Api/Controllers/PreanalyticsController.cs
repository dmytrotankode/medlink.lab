using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

[LabModule(LabModules.Preanalytics)]
public sealed class PreanalyticsController : LisControllerBase
{
    private readonly PreanalyticsService _svc;
    public PreanalyticsController(PreanalyticsService svc) => _svc = svc;

    [HttpPost("samples/{barcode}/external-barcode")]
    [OperationRight(nameof(ApplicationOperations.SampleExternalBarcodeBind))]
    public async Task<IActionResult> Bind(string barcode, [FromBody] BindBarcodeRequest req) => Ok(await _svc.BindAsync(barcode, req.Barcode));

    [HttpDelete("samples/{barcode}/external-barcode")]
    [OperationRight(nameof(ApplicationOperations.SampleExternalBarcodeUnbind))]
    public async Task<IActionResult> Unbind(string barcode) => Ok(await _svc.UnbindAsync(barcode));

    [HttpGet("preanalytics/scan")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    public async Task<IActionResult> Scan([FromQuery] string code) => Ok(await _svc.ResolveAsync(code));

    [HttpGet("orders/{id}/referral-sheet")]
    [OperationRight(nameof(ApplicationOperations.OrderPrintReport))]
    public async Task<IActionResult> ReferralSheet(string id) => Ok(await _svc.ReferralSheetAsync(id));

    [HttpGet("logistics/routes")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    public async Task<IActionResult> Routes([FromQuery] bool includeInactive = false) => Ok(await _svc.RoutesAsync(includeInactive));

    [HttpGet("logistics/routes/{id}")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    public async Task<IActionResult> Route(string id) => Ok(await _svc.RouteAsync(id));

    [HttpPost("logistics/routes")]
    [OperationRight(nameof(ApplicationOperations.CourierRouteCreate))]
    public async Task<IActionResult> CreateRoute([FromBody] CourierRouteRequest req) => StatusCode(201, await _svc.CreateRouteAsync(req));

    [HttpPut("logistics/routes/{id}")]
    [OperationRight(nameof(ApplicationOperations.CourierRouteUpdate))]
    public async Task<IActionResult> UpdateRoute(string id, [FromBody] CourierRouteRequest req) => Ok(await _svc.UpdateRouteAsync(id, req));

    [HttpDelete("logistics/routes/{id}")]
    [OperationRight(nameof(ApplicationOperations.CourierRouteDelete))]
    public async Task<IActionResult> DeleteRoute(string id) { await _svc.DeleteRouteAsync(id); return NoContent(); }

    [HttpPut("logistics/manifests/{id}/route")]
    [OperationRight(nameof(ApplicationOperations.ManifestRouteAssign))]
    public async Task<IActionResult> AssignRoute(string id, [FromBody] AssignRouteRequest req) => Ok(await _svc.AssignRouteAsync(id, req.RouteId));

    [HttpPost("logistics/manifests/{id}/checkpoints")]
    [OperationRight(nameof(ApplicationOperations.CourierCheckpointScan))]
    public async Task<IActionResult> Checkpoint(string id, [FromBody] CheckpointRequest req) => StatusCode(201, await _svc.ScanCheckpointAsync(id, req));

    [HttpGet("logistics/manifests/{id}/track")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    public async Task<IActionResult> Track(string id) => Ok(await _svc.TrackAsync(id));

    [HttpGet("logistics/route-report")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    public async Task<IActionResult> RouteReport([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? routeId, [FromQuery] bool onlyViolations = true)
        => Ok(await _svc.ViolationsReportAsync(from, to, routeId, onlyViolations));

    [HttpGet("logistics/rejection-stats")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    public async Task<IActionResult> RejectionStats([FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.RejectionStatsAsync(from, to));
}
