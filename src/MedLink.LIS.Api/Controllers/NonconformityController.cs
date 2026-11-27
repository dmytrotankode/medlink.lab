// Журнал невідповідностей і коригувальних дій (CAPA): ISO 15189 §7.5, §8.7; FR-GAP-034.
// Перегляд — право NonconformityRead (адмін, лікар-лаборант, лаборант); реєстрація — право NonconformityCreate (і лаборант);
// аналіз причин, CAPA і зміна стану — NonconformityUpdate / NonconformityTransition (адмін, лікар-лаборант). Модуля-перемикача немає:
// журнал невідповідностей обов'язковий для акредитованої лабораторії.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class NonconformityController : LisControllerBase
{
    private readonly NonconformityService _svc;
    public NonconformityController(NonconformityService svc) => _svc = svc;

    /// <summary>
    /// Журнал: status/source/stage/severity — коди через кому; from/to — дата виявлення («по» без часу включає весь день);
    /// overdue=true — незакриті з минулим строком; search — номер, опис, штрихкод, причина, CAPA. Пагінація page/pageSize.
    /// </summary>
    [HttpGet("nonconformities")]
    [OperationRight(nameof(ApplicationOperations.NonconformityRead))]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] string? source, [FromQuery] string? stage, [FromQuery] string? severity,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] bool? overdue, [FromQuery] string? search, [FromQuery] PagingQuery paging,
        [FromQuery] string? category, [FromQuery] string? responsibleId, [FromQuery] bool? mine)
        => Ok(await _svc.ListAsync(status, source, stage, severity, from, to, overdue, search, paging, category, responsibleId, mine));

    /// <summary>«Мої дії» (FR-GAP-034.7): коригувальні дії поточного співробітника; includeDone=true — разом із виконаними.</summary>
    [HttpGet("nonconformities/my-actions")]
    [OperationRight(nameof(ApplicationOperations.NonconformityRead))]
    public async Task<IActionResult> MyActions([FromQuery] bool includeDone = false) => Ok(await _svc.MyActionsAsync(includeDone));

    /// <summary>Бейдж меню «Якість»: прострочені дії й записи, мої відкриті дії.</summary>
    [HttpGet("nonconformities/badge")]
    [OperationRight(nameof(ApplicationOperations.NonconformityRead))]
    public async Task<IActionResult> Badge() => Ok(await _svc.BadgeAsync());

    /// <summary>Звіт для аналізу з боку керівництва (FR-GAP-034.8, ISO 15189 8.9): format=json|xlsx|pdf; формування — в lab_report_run.</summary>
    [HttpGet("nonconformities/review-report")]
    [OperationRight(nameof(ApplicationOperations.NonconformityRead))]
    public async Task<IActionResult> ReviewReport([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string format = "json")
    {
        var table = await _svc.ReviewReportAsync(from, to);
        await _svc.LogReviewRunAsync(from, to, format.ToLowerInvariant(), table.Rows.Count);
        return ReportTableResults.Render(this, table, format, "capa-review");
    }

    /// <summary>Налаштування журналу: відповідальний за якість, реєстрація відбраковок (усі / зі списку / жодна, групування за добу), нагадування.</summary>
    [HttpGet("nonconformities/settings")]
    [OperationRight(nameof(ApplicationOperations.NonconformityRead))]
    public async Task<IActionResult> Settings() => Ok(await _svc.SettingsAsync());

    [HttpPut("nonconformities/settings")]
    [OperationRight(nameof(ApplicationOperations.NonconformityClose))]
    public async Task<IActionResult> UpdateSettings([FromBody] NonconformitySettingsRequest req) => Ok(await _svc.UpdateSettingsAsync(req));

    /// <summary>Поставити нагадування відповідальним зараз (те саме робить фонова служба щогодини).</summary>
    [HttpPost("nonconformities/reminders/run")]
    [OperationRight(nameof(ApplicationOperations.NonconformityClose))]
    public async Task<IActionResult> RunReminders() => Ok(new { queued = await _svc.SendRemindersAsync() });

    /// <summary>Лічильники: відкриті, прострочені, за джерелом/етапом/тяжкістю/станом.</summary>
    [HttpGet("nonconformities/summary")]
    [OperationRight(nameof(ApplicationOperations.NonconformityRead))]
    public async Task<IActionResult> Summary() => Ok(await _svc.SummaryAsync());

    /// <summary>Запис журналу з дозволеними переходами й історією змін (аудит).</summary>
    [HttpGet("nonconformities/{id}")]
    [OperationRight(nameof(ApplicationOperations.NonconformityRead))]
    public async Task<IActionResult> Get(string id) => Ok(await _svc.GetAsync(id));

    /// <summary>Реєстрація вручну (джерела SAMPLE_REJECTION і QC_LOCKOUT реєструє лише система).</summary>
    [HttpPost("nonconformities")]
    [OperationRight(nameof(ApplicationOperations.NonconformityCreate))]
    public async Task<IActionResult> Create([FromBody] NonconformityRequest req) => StatusCode(201, await _svc.CreateAsync(req));

    /// <summary>Зміна полів (null — без змін, порожній рядок — очистити). Закриті записи не змінюються (409 NC_CLOSED).</summary>
    [HttpPut("nonconformities/{id}")]
    [OperationRight(nameof(ApplicationOperations.NonconformityUpdate))]
    public async Task<IActionResult> Update(string id, [FromBody] NonconformityRequest req) => Ok(await _svc.UpdateAsync(id, req));

    /// <summary>Перехід стану {to, comment, correctiveAction?, effectivenessNote?}. Недозволений перехід — 409 NC_TRANSITION_NOT_ALLOWED.</summary>
    [HttpPost("nonconformities/{id}/transition")]
    [OperationRight(nameof(ApplicationOperations.NonconformityTransition))]
    public async Task<IActionResult> Transition(string id, [FromBody] NonconformityTransitionRequest req) => Ok(await _svc.TransitionAsync(id, req));

    /// <summary>Нова коригувальна дія (FR-GAP-034.4): опис, відповідальний, строк. Запис OPEN переходить у IN_PROGRESS.</summary>
    [HttpPost("nonconformities/{id}/actions")]
    [OperationRight(nameof(ApplicationOperations.NonconformityUpdate))]
    public async Task<IActionResult> AddAction(string id, [FromBody] NonconformityActionRequest req) => StatusCode(201, await _svc.AddActionAsync(id, req));

    /// <summary>Зміна дії: стан PLANNED → DONE | CANCELLED (з коментарем). Відповідальний без права редагування може лише позначити свою дію виконаною.</summary>
    [HttpPut("nonconformities/{id}/actions/{actionId}")]
    [OperationRight(nameof(ApplicationOperations.NonconformityRead))]
    public async Task<IActionResult> UpdateAction(string id, string actionId, [FromBody] NonconformityActionRequest req) => Ok(await _svc.UpdateActionAsync(id, actionId, req));

    /// <summary>Файл-доказ виконання дії (до 5 МБ, form-data «file»).</summary>
    [HttpPost("nonconformities/{id}/actions/{actionId}/evidence")]
    [OperationRight(nameof(ApplicationOperations.NonconformityRead))]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6_000_000)]
    public async Task<IActionResult> Evidence(string id, string actionId, IFormFile file)
    {
        if (file == null || file.Length == 0) throw new ValidationException("Файл не передано (поле form-data «file»)");
        await using var s = file.OpenReadStream();
        return Ok(await _svc.AddEvidenceAsync(id, actionId, s, file.FileName, file.ContentType));
    }

    [HttpGet("nonconformities/{id}/actions/{actionId}/evidence")]
    [OperationRight(nameof(ApplicationOperations.NonconformityRead))]
    public async Task<IActionResult> EvidenceContent(string id, string actionId)
    {
        var (content, type, name) = await _svc.EvidenceAsync(id, actionId);
        return File(content, type, name);
    }
}
