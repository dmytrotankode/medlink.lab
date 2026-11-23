using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class NotificationsController : LisControllerBase
{
    private readonly NotificationAdminService _svc;
    public NotificationsController(NotificationAdminService svc) => _svc = svc;

    [HttpGet("mis-events")]
    [OperationRight(nameof(ApplicationOperations.MisEventsRead))]
    public async Task<IActionResult> MisEventsList([FromQuery] string? status, [FromQuery(Name = "event")] string? eventName, [FromQuery] string? search, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] PagingQuery paging)
        => Ok(await _svc.MisListAsync(status, eventName, search, from, to, paging));

    [HttpGet("mis-events/status")]
    [OperationRight(nameof(ApplicationOperations.MisEventsRead))]
    public async Task<IActionResult> MisStatus() => Ok(await _svc.MisStatusAsync());

    [HttpPost("mis-events/{id}/retry")]
    [OperationRight(nameof(ApplicationOperations.MisEventRetry))]
    public async Task<IActionResult> MisRetry(string id) => Ok(await _svc.MisRetryAsync(id));
}
