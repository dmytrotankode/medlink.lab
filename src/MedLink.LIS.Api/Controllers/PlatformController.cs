// Платформні функції адміністратора за тендером UA-2026-11-12-003902-a (ТЗ розд. 29): обслуговування БД (FR-TND-005), версії й оновлення
// (FR-TND-021), облік ліцензій і використання (FR-TND-038), звернення до підтримки (FR-TND-036).
using Core.Security;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Platform;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

[Route("api/v1/lab/system")]
public sealed class SystemMaintenanceController : LisControllerBase
{
    private readonly DbMaintenanceService _maintenance;
    private readonly SystemUpdateService _updates;
    private readonly LicensingService _licensing;

    public SystemMaintenanceController(DbMaintenanceService maintenance, SystemUpdateService updates, LicensingService licensing)
    {
        _maintenance = maintenance; _updates = updates; _licensing = licensing;
    }

    // ----- обслуговування БД (FR-TND-005) -----

    /// <summary>Огляд: каталог копій, розклад, час останньої копії, кількість рядків аудиту й архіву.</summary>
    [HttpGet("db/overview")]
    [OperationRight(nameof(ApplicationOperations.DbMaintenanceManage))]
    public async Task<IActionResult> Overview() => Ok(await _maintenance.OverviewAsync());

    [HttpGet("db/backups")]
    [OperationRight(nameof(ApplicationOperations.DbMaintenanceManage))]
    public async Task<IActionResult> Backups() => Ok(new { items = await _maintenance.ListBackupsAsync() });

    /// <summary>Резервна копія за запитом {note?}. Помилка запису повертається записом зі станом FAILED, а не зникає.</summary>
    [HttpPost("db/backups")]
    [OperationRight(nameof(ApplicationOperations.DbMaintenanceManage))]
    public async Task<IActionResult> CreateBackup([FromBody] BackupRequest? req, CancellationToken ct)
        => StatusCode(201, DbMaintenanceService.Map(await _maintenance.CreateBackupAsync(DbBackupKinds.Manual, req?.Note, ct)));

    [HttpGet("db/backups/{id}/download")]
    [OperationRight(nameof(ApplicationOperations.DbMaintenanceManage))]
    public async Task<IActionResult> Download(string id)
    {
        var (path, name) = await _maintenance.GetFileAsync(id);
        return PhysicalFile(path, "application/zip", name);
    }

    /// <summary>Перевірка відновлення копії в тимчасові таблиці: {ok, tables, rows, problems[]}.</summary>
    [HttpPost("db/backups/{id}/verify")]
    [OperationRight(nameof(ApplicationOperations.DbMaintenanceManage))]
    public async Task<IActionResult> Verify(string id, CancellationToken ct) => Ok(await _maintenance.VerifyBackupAsync(id, ct));

    [HttpDelete("db/backups/{id}")]
    [OperationRight(nameof(ApplicationOperations.DbMaintenanceManage))]
    public async Task<IActionResult> DeleteBackup(string id) { await _maintenance.DeleteBackupAsync(id); return NoContent(); }

    [HttpPost("db/integrity")]
    [OperationRight(nameof(ApplicationOperations.DbMaintenanceManage))]
    public async Task<IActionResult> Integrity(CancellationToken ct) => Ok(await _maintenance.IntegrityAsync(ct));

    [HttpGet("db/table-sizes")]
    [OperationRight(nameof(ApplicationOperations.DbMaintenanceManage))]
    public async Task<IActionResult> TableSizes(CancellationToken ct) => Ok(await _maintenance.TableSizesAsync(ct));

    /// <summary>{mode: ANALYZE | VACUUM_ANALYZE}. Виконується з'єднанням власника схеми (ConnectionStrings:MigratorConnection).</summary>
    [HttpPost("db/vacuum")]
    [OperationRight(nameof(ApplicationOperations.DbMaintenanceManage))]
    public async Task<IActionResult> Vacuum([FromBody] VacuumRequest? req, CancellationToken ct) => Ok(await _maintenance.VacuumAsync(req?.Mode, ct));

    /// <summary>Архівування журналу аудиту старшого за {years} років у lab_audit_log_archive.</summary>
    [HttpPost("db/archive")]
    [OperationRight(nameof(ApplicationOperations.DbMaintenanceManage))]
    public async Task<IActionResult> Archive([FromBody] ArchiveRequest req, CancellationToken ct) => Ok(await _maintenance.ArchiveAuditAsync(req.Years, ct));

    // ----- версія й оновлення (FR-TND-021) -----

    [HttpGet("version")]
    public async Task<IActionResult> Version() => Ok(await _updates.CurrentAsync());

    [HttpPost("updates/check")]
    [OperationRight(nameof(ApplicationOperations.SystemUpdateManage))]
    public async Task<IActionResult> Check(CancellationToken ct) => Ok(await _updates.CheckAsync(ct));

    /// <summary>Підготовка оновлення {packageName | version, comment?}: пакет, резервна копія, запит для скрипта хоста.</summary>
    [HttpPost("updates/install")]
    [OperationRight(nameof(ApplicationOperations.SystemUpdateManage))]
    public async Task<IActionResult> Install([FromBody] InstallUpdateRequest req, CancellationToken ct) => Ok(await _updates.InstallAsync(req, ct));

    [HttpPost("updates/cancel")]
    [OperationRight(nameof(ApplicationOperations.SystemUpdateManage))]
    public async Task<IActionResult> CancelUpdate() => Ok(await _updates.CancelStagedAsync());

    [HttpGet("updates")]
    [OperationRight(nameof(ApplicationOperations.SystemUpdateManage))]
    public async Task<IActionResult> Journal([FromQuery] string? kind, [FromQuery] PagingQuery paging) => Ok(await _updates.JournalAsync(kind, paging));

    // ----- ліцензування й облік (FR-TND-038) -----

    [HttpGet("licensing")]
    [OperationRight(nameof(ApplicationOperations.SystemUpdateManage))]
    public async Task<IActionResult> Licensing(CancellationToken ct) => Ok(await _licensing.GetAsync(ct));
}

public sealed class BackupRequest { public string? Note { get; set; } }
public sealed class VacuumRequest { public string? Mode { get; set; } }
public sealed class ArchiveRequest { public int Years { get; set; } }

/// <summary>Звернення до підтримки (FR-TND-036): створює будь-який співробітник, бачить своє; адміністратор — усі й змінює стан.</summary>
[Route("api/v1/lab/support")]
public sealed class SupportController : LisControllerBase
{
    private readonly SupportRequestService _svc;
    public SupportController(SupportRequestService svc) => _svc = svc;

    /// <summary>Регламент (строки реакції) і канали зв'язку з підтримкою.</summary>
    [HttpGet("info")]
    public IActionResult Info() => Ok(_svc.Info());

    [HttpGet("requests")]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] PagingQuery paging) => Ok(await _svc.ListAsync(status, paging));

    [HttpGet("requests/{id}")]
    public async Task<IActionResult> Get(string id) => Ok(await _svc.GetAsync(id));

    [HttpPost("requests")]
    public async Task<IActionResult> Create([FromBody] SupportRequestInput req, CancellationToken ct) => StatusCode(201, await _svc.CreateAsync(req, ct));

    [HttpPut("requests/{id}/status")]
    [OperationRight(nameof(ApplicationOperations.SupportManage))]
    public async Task<IActionResult> SetStatus(string id, [FromBody] SupportStatusInput req) => Ok(await _svc.SetStatusAsync(id, req));
}
