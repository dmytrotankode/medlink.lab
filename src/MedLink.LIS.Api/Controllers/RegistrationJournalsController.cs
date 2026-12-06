// Реєстраційні журнали лабораторії (потік R4): журнали, записи, виправлення, друк PDF.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class RegistrationJournalsController : LisControllerBase
{
    private readonly RegJournalService _journals;
    public RegistrationJournalsController(RegJournalService journals) => _journals = journals;

    [HttpGet("registration-journals")]
    public async Task<IActionResult> List([FromQuery] string? kind, [FromQuery] string? sectionId, [FromQuery] bool? isActive) => Ok(await _journals.ListAsync(kind, sectionId, isActive));

    [HttpPost("registration-journals")]
    [OperationRight(nameof(ApplicationOperations.SectionUpdate))]
    public async Task<IActionResult> Create([FromBody] RegJournalRequest req) => StatusCode(201, await _journals.CreateAsync(req));

    [HttpPut("registration-journals/{id}")]
    [OperationRight(nameof(ApplicationOperations.SectionUpdate))]
    public async Task<IActionResult> Update(string id, [FromBody] RegJournalRequest req) => Ok(await _journals.UpdateAsync(id, req));

    /// <summary>Записи журналів за період і підрозділом (journalId — один журнал).</summary>
    [HttpGet("registration-journal-entries")]
    public async Task<IActionResult> Entries([FromQuery] string? journalId, [FromQuery] string? kind, [FromQuery] string? sectionId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? search, [FromQuery] PagingQuery paging, [FromQuery] string? status)
        => Ok(await _journals.EntriesAsync(journalId, kind, sectionId, from, to, search, paging, status));

    /// <summary>Виправлення — новий запис журналу з посиланням на виправлений і причиною; запис не змінюється й не видаляється.</summary>
    [HttpPost("registration-journal-entries/{id}/corrections")]
    [OperationRight(nameof(ApplicationOperations.JournalEntryStatusChange))]
    public async Task<IActionResult> Correct(string id, [FromBody] RegCorrectionRequest req) => StatusCode(201, await _journals.CorrectAsync(id, req));

    [HttpGet("registration-journals/{id}/print")]
    public async Task<IActionResult> Print(string id, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] DateTime? date, [FromQuery] int? shiftFromHour, [FromQuery] int? shiftToHour, [FromQuery] string? format)
    {
        if (string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase))
        {
            var (xlsx, xname) = await _journals.XlsxAsync(id, from, to, date, shiftFromHour, shiftToHour);
            return File(xlsx, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xname);
        }
        var (pdf, name) = await _journals.PdfAsync(id, from, to, date, shiftFromHour, shiftToHour);
        return File(pdf, "application/pdf", name);
    }

    [HttpGet("orders/{id}/registrations")]
    public async Task<IActionResult> OrderRegistrations(string id) => Ok(await _journals.OrderRegistrationsAsync(id));
}
