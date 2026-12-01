// CITO КДЛ наживо (FR-REG-004): відкриті CITO-замовлення зі строком видачі, залишком часу й поступом показників.
// Читання — право OrdersRead (як список замовлень).
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class CitoSlaController : LisControllerBase
{
    private readonly CitoSlaService _svc;
    public CitoSlaController(CitoSlaService svc) => _svc = svc;

    /// <summary>Відкриті CITO-замовлення КДЛ за строком: dueAt, remainingMinutes (від'ємне — прострочено), breachedAt, поступ показників.</summary>
    [HttpGet("cito/sla")]
    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    public async Task<IActionResult> Live() => Ok(await _svc.LiveAsync());

    /// <summary>Довідник нормативів CITO (хв): DEFAULT, DEPARTMENT (відділення-замовник), CATEGORY (група досліджень).</summary>
    [HttpGet("cito/sla-rules")]
    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    public async Task<IActionResult> Rules() => Ok(await _svc.RulesAsync());

    [HttpPut("cito/sla-rules")]
    [OperationRight(nameof(ApplicationOperations.LabSettingsUpdate))]
    public async Task<IActionResult> SaveRules([FromBody] List<CitoSlaRuleRequest> items) => Ok(await _svc.SaveRulesAsync(items));

    /// <summary>Журнал прострочень CITO за період: норматив, строк, видача, запізнення, момент повідомлення завідувача.</summary>
    [HttpGet("cito/sla-breaches")]
    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    public async Task<IActionResult> Breaches([FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.BreachesAsync(from, to));
}
