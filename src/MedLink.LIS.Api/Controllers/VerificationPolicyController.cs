// Політика верифікації і критичні значення (рішення 1 і 2 наради з ХОКЛ 04.12.2026)
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class VerificationPolicyController : LisControllerBase
{
    private readonly VerificationPolicyService _policy;
    private readonly CriticalNotificationService _critical;
    private readonly ResultPipelineService _pipeline;

    public VerificationPolicyController(VerificationPolicyService policy, CriticalNotificationService critical, ResultPipelineService pipeline)
    { _policy = policy; _critical = critical; _pipeline = pipeline; }

    [HttpGet("settings/verification")]
    public async Task<IActionResult> Verification() => Ok(await _policy.GetAsync());

    /// <summary>Зміна режиму автоверифікації чи призупинення — з причиною (аудит VERIFICATION_MODE_CHANGED).</summary>
    [HttpPut("settings/verification")]
    [OperationRight(nameof(ApplicationOperations.LabSettingsUpdate))]
    public async Task<IActionResult> UpdateVerification([FromBody] VerificationSettingsDto req) => Ok(await _policy.UpdateAsync(req));

    /// <summary>Верифікувати направлення однією дією: чисті — без умов, відхилення й ручні — переглянуті, критичні — переглянуті з коментарем.</summary>
    [HttpPost("orders/{orderId}/verify")]
    public async Task<IActionResult> VerifyOrder(string orderId, [FromBody] VerifyOrderRequest? req) => Ok(await _pipeline.VerifyOrderAsync(orderId, req ?? new VerifyOrderRequest()));

    [HttpGet("settings/critical")]
    public async Task<IActionResult> Critical() => Ok(await _critical.GetSettingsAsync());

    [HttpPut("settings/critical")]
    [OperationRight(nameof(ApplicationOperations.LabSettingsUpdate))]
    public async Task<IActionResult> UpdateCritical([FromBody] CriticalSettingsDto req) => Ok(await _critical.UpdateSettingsAsync(req));

    /// <summary>Запис сповіщення про критичне значення будь-яким дозволеним способом (синонім старого /panic-calls).</summary>
    [HttpPost("critical-notifications")]
    [OperationRight(nameof(ApplicationOperations.PanicCallCreate))]
    public async Task<IActionResult> RecordNotice([FromBody] CriticalNoticeRequest req) => StatusCode(201, await _critical.RecordAsync(req));

    /// <summary>Журнал критичних значень; format=xlsx — вивантаження.</summary>
    [HttpGet("critical-notifications/journal")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Journal([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? testCode, [FromQuery] bool late = false, [FromQuery] string? format = null)
    {
        var (rows, summary) = await _critical.JournalAsync(from, to, testCode, late);
        if (string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase))
            return File(CriticalNotificationService.JournalXlsx(rows), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "critical-values.xlsx");
        return Ok(new { rows, summary });
    }
}
