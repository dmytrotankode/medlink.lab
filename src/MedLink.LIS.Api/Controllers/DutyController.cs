// Чергування відділень і дзвінок черговому лікарю (панічні значення, FR-GAP-020).
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class DutyController : LisControllerBase
{
    private readonly DutyService _svc;
    public DutyController(DutyService svc) => _svc = svc;

    /// <summary>Черговий лікар відділення зараз (departmentId, або orderId, або resultId) і лікарі відділення з телефонами.</summary>
    [HttpGet("duty/current")]
    [OperationRight(nameof(ApplicationOperations.PanicCallCreate))]
    public async Task<IActionResult> Current([FromQuery] string? departmentId, [FromQuery] string? orderId, [FromQuery] string? resultId) => Ok(await _svc.CurrentAsync(departmentId, orderId, resultId));

    /// <summary>Графік чергувань за період (типово — 7 діб від сьогодні).</summary>
    [HttpGet("duty/shifts")]
    [OperationRight(nameof(ApplicationOperations.PanicCallCreate))]
    public async Task<IActionResult> Shifts([FromQuery] string? departmentId, [FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.ShiftsAsync(departmentId, from, to));

    [HttpPost("duty/shifts")]
    [OperationRight(nameof(ApplicationOperations.LabSettingsUpdate))]
    public async Task<IActionResult> SaveShift([FromBody] DutyShiftRequest req) => StatusCode(201, await _svc.SaveShiftAsync(req));

    [HttpDelete("duty/shifts/{id}")]
    [OperationRight(nameof(ApplicationOperations.LabSettingsUpdate))]
    public async Task<IActionResult> DeleteShift(string id) { await _svc.DeleteShiftAsync(id); return NoContent(); }

    /// <summary>Початок дзвінка черговому: час і спосіб (TEL | PBX) записуються в журнал; відповідь містить telUri для набору з пристрою.</summary>
    [HttpPost("calls/dial")]
    [OperationRight(nameof(ApplicationOperations.PanicCallCreate))]
    public async Task<IActionResult> Dial([FromBody] DialRequest req, CancellationToken ct) => StatusCode(201, await _svc.DialAsync(req, ct));

    /// <summary>Стан дзвінка через АТС: ЛІС дочитує його в АТС, доки дзвінок не завершено (answered | busy | no_answer | failed).</summary>
    [HttpGet("calls/{id}/status")]
    [OperationRight(nameof(ApplicationOperations.PanicCallCreate))]
    public async Task<IActionResult> CallStatus(string id, CancellationToken ct) => Ok(await _svc.CallStatusAsync(id, ct));

    /// <summary>Журнал початку дзвінків (за замовленням, результатом або періодом).</summary>
    [HttpGet("calls/attempts")]
    [OperationRight(nameof(ApplicationOperations.PanicCallCreate))]
    public async Task<IActionResult> Attempts([FromQuery] string? orderId, [FromQuery] string? resultId, [FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.AttemptsAsync(orderId, resultId, from, to));
}
