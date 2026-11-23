using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class TransportContainersController : LisControllerBase
{
    private readonly LogisticsService _logistics;
    public TransportContainersController(LogisticsService logistics) => _logistics = logistics;

    [HttpGet("logistics/container-types")]
    [OperationRight(nameof(ApplicationOperations.TransportContainersRead))]
    public async Task<IActionResult> ListTypes([FromQuery] bool includeInactive = false) => Ok(await _logistics.ListContainerTypesAsync(includeInactive));

    [HttpPost("logistics/container-types")]
    [OperationRight(nameof(ApplicationOperations.ContainerTypeCreate))]
    public async Task<IActionResult> CreateType([FromBody] ContainerTypeRequest req) => StatusCode(201, await _logistics.CreateContainerTypeAsync(req));

    [HttpPut("logistics/container-types/{id}")]
    [OperationRight(nameof(ApplicationOperations.ContainerTypeUpdate))]
    public async Task<IActionResult> UpdateType(string id, [FromBody] ContainerTypeRequest req) => Ok(await _logistics.UpdateContainerTypeAsync(id, req));

    [HttpDelete("logistics/container-types/{id}")]
    [OperationRight(nameof(ApplicationOperations.ContainerTypeDelete))]
    public async Task<IActionResult> DeleteType(string id) => Ok(await _logistics.DeleteContainerTypeAsync(id));

    [HttpGet("logistics/containers")]
    [OperationRight(nameof(ApplicationOperations.TransportContainersRead))]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] string? search, [FromQuery] string? originDepartmentId, [FromQuery] string? destinationDepartmentId, [FromQuery] string? typeId, [FromQuery] int take = 200)
        => Ok(await _logistics.ListContainersAsync(status, search, originDepartmentId, destinationDepartmentId, typeId, take));

    [HttpGet("logistics/containers/by-barcode/{barcode}")]
    [OperationRight(nameof(ApplicationOperations.TransportContainersRead))]
    public async Task<IActionResult> ByBarcode(string barcode) => Ok(await _logistics.GetContainerByBarcodeAsync(barcode));

    [HttpGet("logistics/containers/{id}")]
    [OperationRight(nameof(ApplicationOperations.TransportContainersRead))]
    public async Task<IActionResult> Get(string id) => Ok(await _logistics.GetContainerAsync(id));

    [HttpGet("logistics/containers/{id}/events")]
    [OperationRight(nameof(ApplicationOperations.TransportContainersRead))]
    public async Task<IActionResult> Events(string id) => Ok(await _logistics.ListContainerEventsAsync(id));

    [HttpPost("logistics/containers")]
    [OperationRight(nameof(ApplicationOperations.ContainerCreate))]
    public async Task<IActionResult> Create([FromBody] ContainerCreateRequest req) => StatusCode(201, await _logistics.CreateContainerAsync(req));

    [HttpDelete("logistics/containers/{id}")]
    [OperationRight(nameof(ApplicationOperations.ContainerDelete))]
    public async Task<IActionResult> Delete(string id) { await _logistics.DeleteContainerAsync(id); return NoContent(); }

    [HttpPost("logistics/containers/{id}/pack")]
    [OperationRight(nameof(ApplicationOperations.ContainerPack))]
    public async Task<IActionResult> Pack(string id, [FromBody] ContainerPackRequest req) => Ok(await _logistics.PackContainerAsync(id, req));

    [HttpDelete("logistics/containers/{id}/items/{barcode}")]
    [OperationRight(nameof(ApplicationOperations.ContainerUnpack))]
    public async Task<IActionResult> Unpack(string id, string barcode) => Ok(await _logistics.UnpackContainerAsync(id, barcode));

    [HttpPost("logistics/containers/{id}/seal")]
    [OperationRight(nameof(ApplicationOperations.ContainerSeal))]
    public async Task<IActionResult> Seal(string id, [FromBody] ContainerSealRequest req) => Ok(await _logistics.SealContainerAsync(id, req));

    [HttpPost("logistics/containers/{id}/dispatch")]
    [OperationRight(nameof(ApplicationOperations.ContainerDispatch))]
    public async Task<IActionResult> Dispatch(string id, [FromBody] ContainerDispatchRequest? req) => Ok(await _logistics.DispatchContainerAsync(id, req));

    [HttpPost("logistics/containers/{id}/receive")]
    [OperationRight(nameof(ApplicationOperations.ContainerReceive))]
    public async Task<IActionResult> Receive(string id, [FromBody] ContainerReceiveRequest req) => Ok(await _logistics.ReceiveContainerAsync(id, req));

    [HttpPost("logistics/containers/{id}/return")]
    [OperationRight(nameof(ApplicationOperations.ContainerReturn))]
    public async Task<IActionResult> Return(string id, [FromBody] ContainerNoteRequest? req) => Ok(await _logistics.ReturnContainerAsync(id, req));

    [HttpPost("logistics/containers/{id}/lost")]
    [OperationRight(nameof(ApplicationOperations.ContainerMarkLost))]
    public async Task<IActionResult> Lost(string id, [FromBody] ReasonRequest req) => Ok(await _logistics.MarkContainerLostAsync(id, req.Reason));
}
