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
}
