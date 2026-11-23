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

    [HttpGet("notifications")]
    [OperationRight(nameof(ApplicationOperations.NotificationsRead))]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] string? channel, [FromQuery] string? search, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] PagingQuery paging)
        => Ok(await _svc.ListAsync(status, channel, search, from, to, paging));

    [HttpGet("notifications/summary")]
    [OperationRight(nameof(ApplicationOperations.NotificationsRead))]
    public async Task<IActionResult> Summary() => Ok(await _svc.SummaryAsync());

    [HttpPost("notifications/{id}/retry")]
    [OperationRight(nameof(ApplicationOperations.NotificationRetry))]
    public async Task<IActionResult> Retry(string id) => Ok(await _svc.RetryAsync(id));

    [HttpPost("notifications/run")]
    [OperationRight(nameof(ApplicationOperations.NotificationsRun))]
    public async Task<IActionResult> Run() => Ok(await _svc.RunNowAsync());

    [HttpGet("notifications/channels")]
    [OperationRight(nameof(ApplicationOperations.NotificationsRead))]
    public async Task<IActionResult> Channels() => Ok(await _svc.ChannelsAsync());

    [HttpPut("notifications/channels/{channel}")]
    [OperationRight(nameof(ApplicationOperations.NotificationChannelSet))]
    public async Task<IActionResult> SetChannel(string channel, [FromBody] SetChannelRequest req) => Ok(await _svc.SetChannelAsync(channel, req.Enabled));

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

public sealed class SetChannelRequest { public bool Enabled { get; set; } }
