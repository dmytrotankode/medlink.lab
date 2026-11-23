using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

[LabModule(LabModules.Queue)]
public sealed class QueueController : LisControllerBase
{
    private readonly ElectronicQueueService _queue;
    public QueueController(ElectronicQueueService queue) => _queue = queue;

    [HttpGet("queue/services")]
    [OperationRight(nameof(ApplicationOperations.QueueSetupRead))]
    public async Task<IActionResult> Services([FromQuery] bool activeOnly = false) => Ok(await _queue.ServicesAsync(activeOnly));

    [HttpPost("queue/services")]
    [OperationRight(nameof(ApplicationOperations.QueueServiceEdit))]
    public async Task<IActionResult> CreateService([FromBody] QueueServiceRequest req) => StatusCode(201, await _queue.SaveServiceAsync(null, req));

    [HttpPut("queue/services/{id}")]
    [OperationRight(nameof(ApplicationOperations.QueueServiceEdit))]
    public async Task<IActionResult> UpdateService(string id, [FromBody] QueueServiceRequest req) => Ok(await _queue.SaveServiceAsync(id, req));

    [HttpGet("queue/rooms")]
    [OperationRight(nameof(ApplicationOperations.QueueSetupRead))]
    public async Task<IActionResult> Rooms([FromQuery] bool activeOnly = false) => Ok(await _queue.RoomsAsync(activeOnly));

    [HttpPost("queue/rooms")]
    [OperationRight(nameof(ApplicationOperations.QueueRoomEdit))]
    public async Task<IActionResult> CreateRoom([FromBody] QueueRoomRequest req) => StatusCode(201, await _queue.SaveRoomAsync(null, req));

    [HttpPut("queue/rooms/{id}")]
    [OperationRight(nameof(ApplicationOperations.QueueRoomEdit))]
    public async Task<IActionResult> UpdateRoom(string id, [FromBody] QueueRoomRequest req) => Ok(await _queue.SaveRoomAsync(id, req));

    [HttpGet("queue/tickets")]
    [OperationRight(nameof(ApplicationOperations.QueueTicketsRead))]
    public async Task<IActionResult> Tickets([FromQuery] string? status, [FromQuery] string? number, [FromQuery] string? day) => Ok(await _queue.TicketsAsync(status, number, day));

    [HttpPost("queue/tickets")]
    [OperationRight(nameof(ApplicationOperations.QueueTicketIssue))]
    public async Task<IActionResult> Issue([FromBody] IssueTicketRequest req) => StatusCode(201, await _queue.IssueFromDeskAsync(req));

    [HttpPost("queue/call-next")]
    [OperationRight(nameof(ApplicationOperations.QueueCallNext))]
    public async Task<IActionResult> CallNext([FromBody] CallNextRequest req) => Ok(await _queue.CallNextAsync(req));

    [HttpPost("queue/tickets/{id}/recall")]
    [OperationRight(nameof(ApplicationOperations.QueueTicketRecall))]
    public async Task<IActionResult> Recall(string id) => Ok(await _queue.RecallAsync(id));

    [HttpPost("queue/tickets/{id}/start")]
    [OperationRight(nameof(ApplicationOperations.QueueTicketStart))]
    public async Task<IActionResult> Start(string id) => Ok(await _queue.StartAsync(id));

    [HttpPost("queue/tickets/{id}/done")]
    [OperationRight(nameof(ApplicationOperations.QueueTicketDone))]
    public async Task<IActionResult> Done(string id) => Ok(await _queue.DoneAsync(id));

    [HttpPost("queue/tickets/{id}/no-show")]
    [OperationRight(nameof(ApplicationOperations.QueueTicketNoShow))]
    public async Task<IActionResult> NoShow(string id) => Ok(await _queue.NoShowAsync(id));

    [HttpPost("queue/tickets/{id}/return")]
    [OperationRight(nameof(ApplicationOperations.QueueTicketReturn))]
    public async Task<IActionResult> Return(string id) => Ok(await _queue.ReturnAsync(id));

    [HttpPost("queue/tickets/{id}/cancel")]
    [OperationRight(nameof(ApplicationOperations.QueueTicketCancel))]
    public async Task<IActionResult> Cancel(string id) => Ok(await _queue.CancelAsync(id));

    [HttpPost("queue/tickets/{id}/link-order")]
    [OperationRight(nameof(ApplicationOperations.QueueTicketLinkOrder))]
    public async Task<IActionResult> LinkOrder(string id, [FromBody] LinkTicketRequest req) => Ok(await _queue.LinkOrderAsync(id, req));

    [HttpGet("queue/report")]
    [OperationRight(nameof(ApplicationOperations.QueueSetupRead))]
    public async Task<IActionResult> Report([FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _queue.ReportAsync(from, to));
}

[Microsoft.AspNetCore.Authorization.AllowAnonymous]
[ServiceFilter(typeof(QueuePublicAccessFilter))]
public sealed class QueuePublicController : LisControllerBase
{
    private readonly ElectronicQueueService _queue;
    public QueuePublicController(ElectronicQueueService queue) => _queue = queue;

    [HttpGet("queue/public/{tenantId:guid}/services")]
    public async Task<IActionResult> Services() => Ok(await _queue.PublicServicesAsync());

    [HttpPost("queue/public/{tenantId:guid}/tickets")]
    public async Task<IActionResult> Take([FromBody] IssueTicketRequest req) => StatusCode(201, await _queue.IssueFromKioskAsync(req));

    [HttpPost("queue/public/{tenantId:guid}/check-in")]
    public async Task<IActionResult> CheckIn([FromBody] CheckInRequest req) => Ok(await _queue.CheckInAsync(req.Code));

    [HttpGet("queue/public/{tenantId:guid}/board")]
    public async Task<IActionResult> Board() => Ok(await _queue.BoardAsync());

    [HttpGet("queue/public/{tenantId:guid}/rooms/{id}")]
    public async Task<IActionResult> Room(string id) => Ok(await _queue.RoomBoardAsync(id));

    [HttpGet("queue/public/tickets/{accessCode}")]
    public async Task<IActionResult> Ticket(string accessCode) => Ok(await _queue.TicketByAccessAsync(accessCode));
}
