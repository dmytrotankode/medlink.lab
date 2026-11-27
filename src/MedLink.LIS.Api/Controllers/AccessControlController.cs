// Права доступу (FR-TND-014): підрозділи лабораторії співробітників, правила для підрозділів, звітів, довідників і груп функцій.
// Налаштування — право AccessRulesManage (адміністратор лабораторії); «що доступно мені» — будь-який співробітник (власні дані).
// Ролі співробітника ведуться в картці співробітника (профілі безпеки MedLink), тут лише показуються.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class AccessControlController : LisControllerBase
{
    private readonly AccessControlService _svc;
    public AccessControlController(AccessControlService svc) => _svc = svc;

    /// <summary>Мої ролі, доступні підрозділи, приховані звіти, обмежені довідники й групи функцій (для меню й екранів).</summary>
    [HttpGet("access/me")]
    public async Task<IActionResult> Me() => Ok(await _svc.MeAsync());

    /// <summary>Співробітники з ролями та підрозділами.</summary>
    [HttpGet("access/employees")]
    [OperationRight(nameof(ApplicationOperations.AccessRulesManage))]
    public async Task<IActionResult> Employees() => Ok(await _svc.EmployeesAsync());

    /// <summary>Підрозділи співробітника {sectionIds}: повна заміна; порожній список — без обмежень.</summary>
    [HttpPut("access/employees/{employeeId}")]
    [OperationRight(nameof(ApplicationOperations.AccessRulesManage))]
    public async Task<IActionResult> SaveEmployee(string employeeId, [FromBody] EmployeeAccessRequest req) => Ok(await _svc.SaveEmployeeAsync(employeeId, req));

    /// <summary>Правила доступу (?resourceType=SECTION|REPORT|DICTIONARY|GROUP) і каталог: ролі, підрозділи, звіти, довідники, групи.</summary>
    [HttpGet("access/rules")]
    [OperationRight(nameof(ApplicationOperations.AccessRulesManage))]
    public async Task<IActionResult> Rules([FromQuery] string? resourceType) => Ok(await _svc.RulesAsync(resourceType));

    /// <summary>Повна заміна правил одного ресурсу {resourceType, resourceCode, rules[]}; порожній список — обмежень немає.</summary>
    [HttpPut("access/rules")]
    [OperationRight(nameof(ApplicationOperations.AccessRulesManage))]
    public async Task<IActionResult> SaveRules([FromBody] ResourceRulesRequest req) => Ok(await _svc.SaveResourceRulesAsync(req));
}
