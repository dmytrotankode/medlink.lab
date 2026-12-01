// Взаємодія із сутностями МІС MedLink: стан моста, пошук і імпорт пацієнтів, підрозділи організації.
// Вимкнено за замовчуванням (Lab:MedLink:Enabled=false): пошук повертає порожній список, імпорт — 409.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.MedLinkBridge;
using MedLink.LIS.Api.Tenancy;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class MedLinkController : LisControllerBase
{
    private readonly IMedLinkDirectory _directory;
    private readonly MedLinkSyncService _sync;
    private readonly ITenantContext _tenant;

    public MedLinkController(IMedLinkDirectory directory, MedLinkSyncService sync, ITenantContext tenant)
    {
        _directory = directory; _sync = sync; _tenant = tenant;
    }

    /// <summary>Стан моста (будь-який співробітник): enabled=false, поки міст не ввімкнено в конфігурації.</summary>
    [HttpGet("medlink/status")]
    public IActionResult Status() => Ok(new { enabled = _directory.Enabled, shared = _directory.Shared, organizationId = _tenant.TenantId });

    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    [HttpGet("medlink/patients")]
    public async Task<IActionResult> Patients([FromQuery] string? q, [FromQuery] int take = 20)
    {
        if (!_directory.Enabled) return Ok(Array.Empty<object>());
        if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 2) throw ValidationException.Field("q", "Вкажіть щонайменше 2 символи");
        return Ok(await _directory.SearchPatientsAsync(TenantIds.Require(_tenant.TenantId), q, take));
    }

    [OperationRight(nameof(ApplicationOperations.PatientCreate))]
    [HttpPost("medlink/patients/{cardId}/import")]
    public async Task<IActionResult> Import(string cardId)
    {
        if (!_directory.Enabled) throw new ConflictException("Зв'язок із MedLink вимкнено");
        if (!Guid.TryParse(cardId, out _)) throw ValidationException.Field("cardId", "Ідентифікатор картки має бути GUID");
        var patient = await _sync.ImportPatientAsync(cardId) ?? throw NotFoundException.For("Картка пацієнта MedLink", cardId);
        return Ok(MedLinkPeople.ToDto(patient));
    }

    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    [HttpGet("medlink/departments")]
    public async Task<IActionResult> Departments() =>
        Ok(_directory.Enabled ? await _directory.DepartmentsAsync(TenantIds.Require(_tenant.TenantId)) : Array.Empty<MedLinkDepartment>());
}
