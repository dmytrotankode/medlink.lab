// Реєстраційні номери (RN1): ручний номер, зміна номера з історією, анулювання, «почати з номера», наступний і останні номери.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class RegEntriesController : LisControllerBase
{
    private readonly RegNumberService _numbers;
    public RegEntriesController(RegNumberService numbers) => _numbers = numbers;

    /// <summary>Номер направлення в журналі вручну або з фактичним часом (запис після простою).</summary>
    [HttpPost("reg-entries")]
    [OperationRight(nameof(ApplicationOperations.JournalEntryStatusChange))]
    public async Task<IActionResult> Create([FromBody] RegManualNumberRequest req) => StatusCode(201, await _numbers.CreateManualAsync(req));

    /// <summary>Зміна присвоєного номера: причина обов'язкова, історія було → стало.</summary>
    [HttpPut("reg-entries/{id}/number")]
    [OperationRight(nameof(ApplicationOperations.JournalEntryStatusChange))]
    public async Task<IActionResult> ChangeNumber(string id, [FromBody] RegNumberChangeRequest req) => Ok(await _numbers.ChangeNumberAsync(id, req));

    [HttpGet("reg-entries/{id}/number-history")]
    public async Task<IActionResult> History(string id) => Ok(await _numbers.HistoryAsync(id));

    [HttpPost("reg-entries/{id}/annul")]
    [OperationRight(nameof(ApplicationOperations.JournalEntryStatusChange))]
    public async Task<IActionResult> Annul(string id, [FromBody] RegAnnulRequest req) => Ok(await _numbers.AnnulAsync(id, req.Reason));

    [HttpGet("reg-number-reasons")]
    public IActionResult Reasons() => Ok(RegNumberService.Reasons());

    /// <summary>Перевірка номера під час набору: вільний / зайнятий / звільнений / не за форматом.</summary>
    [HttpGet("registration-journals/{id}/check-number")]
    public async Task<IActionResult> Check(string id, [FromQuery] string number, [FromQuery] DateTime? at, [FromQuery] string? entryId) => Ok(await _numbers.CheckAsync(id, number ?? "", at, entryId));

    [HttpGet("registration-journals/{id}/next-number")]
    public async Task<IActionResult> Next(string id, [FromQuery] DateTime? at) => Ok(await _numbers.NextNumberAsync(id, at));

    [HttpPost("registration-journals/{id}/start-value")]
    [OperationRight(nameof(ApplicationOperations.SectionUpdate))]
    public async Task<IActionResult> StartValue(string id, [FromBody] RegStartValueRequest req) => Ok(await _numbers.StartValueAsync(id, req));

    [HttpGet("registration-journals/last-numbers")]
    public async Task<IActionResult> LastNumbers() => Ok(await _numbers.LastNumbersAsync());

    [HttpGet("registration-journals/{id}/freed-numbers")]
    public async Task<IActionResult> Freed(string id, [FromQuery] string? periodKey) => Ok(await _numbers.FreedNumbersAsync(id, periodKey));
}
