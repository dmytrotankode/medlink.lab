// Диспетчерський пост (FR-TND-015): табло оперативного контролю й налаштування панелей.
// Перегляд табло й налаштувань — право DispatchRead (адміністратор, лікар-лаборант, фельдшер-лаборант, завідувач); склад панелей і пороги — право DispatchConfigure.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class DispatchPostController : LisControllerBase
{
    private readonly DispatchPostService _svc;
    public DispatchPostController(DispatchPostService svc) => _svc = svc;

    /// <summary>
    /// Табло: панелі STAGES (етапи направлень і проб), OVERDUE (прострочені за TAT), CITO, ANALYZERS (прилади й коннектори),
    /// SECTIONS (черги підрозділів), CRITICALS (відкриті критичні), QUEUE (електронна черга); рівні severity ok|warn|crit за порогами.
    /// </summary>
    [HttpGet("dispatch/board")]
    [OperationRight(nameof(ApplicationOperations.DispatchRead))]
    public async Task<IActionResult> Board() => Ok(await _svc.BoardAsync());

    /// <summary>Склад панелей, пороги й інтервал автооновлення.</summary>
    [HttpGet("dispatch/config")]
    [OperationRight(nameof(ApplicationOperations.DispatchRead))]
    public async Task<IActionResult> Config() => Ok(await _svc.ConfigAsync());

    /// <summary>Зміна налаштувань {refreshSeconds?, defaultSlaHours?, citoSlaHours?, panels?[{code, title?, isEnabled?, displayOrder?, warnMinutes?, critMinutes?, maxRows?}]}.</summary>
    [HttpPut("dispatch/config")]
    [OperationRight(nameof(ApplicationOperations.DispatchConfigure))]
    public async Task<IActionResult> SaveConfig([FromBody] DispatchConfigRequest req) => Ok(await _svc.SaveConfigAsync(req));
}
