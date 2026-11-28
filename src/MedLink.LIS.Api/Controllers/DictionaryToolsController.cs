// Пакет 3.9 «Довідники-службові»: кошик і відновлення (FR-TND-003), експорт таблиць (FR-TND-007), нумератори й кольори статусів (FR-TND-013),
// майстер першого запуску (FR-ADM-007). Права — OperationRight: кошик — RecycleBinManage / RecycleBinPurge, кольори — LabSettingsUpdate,
// майстер — FirstRunSetup; експорт таблиці й перегляд нумераторів/кольорів — будь-який співробітник з обраним профілем.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class DictionaryToolsController : LisControllerBase
{
    private readonly DictionaryToolsService _svc;
    private readonly FirstRunService _firstRun;
    public DictionaryToolsController(DictionaryToolsService svc, FirstRunService firstRun) { _svc = svc; _firstRun = firstRun; }

    // ------------------------------------------------------------------ кошик (FR-TND-003)
    /// <summary>Типи записів, що потрапляють у кошик, і кількість видалених.</summary>
    [HttpGet("admin/recycle-bin/kinds")] [OperationRight(nameof(ApplicationOperations.RecycleBinManage))]
    public async Task<IActionResult> BinKinds() => Ok(await _svc.RecycleBinKindsAsync());

    /// <summary>Видалені записи (?entity=biomaterials|units|…, ?search=).</summary>
    [HttpGet("admin/recycle-bin")] [OperationRight(nameof(ApplicationOperations.RecycleBinManage))]
    public async Task<IActionResult> Bin([FromQuery] string? entity, [FromQuery] string? search) => Ok(await _svc.RecycleBinAsync(entity, search));

    /// <summary>Відновити запис із кошика (аудит RESTORE).</summary>
    [HttpPost("admin/recycle-bin/{entity}/{id}/restore")] [OperationRight(nameof(ApplicationOperations.RecycleBinManage))]
    public async Task<IActionResult> Restore(string entity, string id) => Ok(await _svc.RestoreAsync(entity, id));

    /// <summary>Остаточно видалити запис із кошика (окреме право, аудит PURGE).</summary>
    [HttpDelete("admin/recycle-bin/{entity}/{id}")] [OperationRight(nameof(ApplicationOperations.RecycleBinPurge))]
    public async Task<IActionResult> Purge(string entity, string id) => Ok(await _svc.PurgeAsync(entity, id));

    // ------------------------------------------------------------------ експорт (FR-TND-007)
    /// <summary>Експорт таблиці, як її бачить користувач (колонки, фільтри, сортування): XLSX або CSV; числа — числовими клітинками.</summary>
    [HttpPost("export/table")]
    public IActionResult ExportTable([FromBody] TableExportRequest req)
    {
        var (bytes, type, file) = DictionaryToolsService.ExportTable(req);
        return File(bytes, type, file);
    }

    // ------------------------------------------------------------------ нумератори й кольори (FR-TND-013)
    /// <summary>Нумератори з прикладом наступного номера (відсутні стандартні створюються з типовим шаблоном). Зміна — PUT /settings/numerators/{code}.</summary>
    [HttpGet("settings/numerators/overview")]
    public async Task<IActionResult> Numerators() => Ok(await _svc.NumeratorsAsync());

    /// <summary>Перевірка й приклад шаблону номера.</summary>
    [HttpGet("settings/numerators/preview")]
    public IActionResult NumeratorPreview([FromQuery] string mask, [FromQuery] bool resetByPeriod = true) => Ok(DictionaryToolsService.PreviewMask(mask, resetByPeriod));

    [HttpGet("settings/status-colors")]
    public async Task<IActionResult> StatusColors() => Ok(await _svc.StatusColorsAsync());

    [HttpPut("settings/status-colors")] [OperationRight(nameof(ApplicationOperations.LabSettingsUpdate))]
    public async Task<IActionResult> SaveStatusColors([FromBody] StatusColorsRequest req) => Ok(await _svc.SaveStatusColorsAsync(req));

    // ------------------------------------------------------------------ майстер першого запуску (FR-ADM-007)
    /// <summary>Кроки майстра: реквізити, довідники, перше замовлення (done/не done) і лічильники довідників організації.</summary>
    [HttpGet("setup/first-run")] [OperationRight(nameof(ApplicationOperations.FirstRunSetup))]
    public async Task<IActionResult> FirstRunStatus() => Ok(await _firstRun.StatusAsync());

    /// <summary>Завантажити системний шаблон довідників у поточну організацію (лише в порожні групи; повторний виклик безпечний).</summary>
    [HttpPost("setup/first-run/dictionaries")] [OperationRight(nameof(ApplicationOperations.FirstRunSetup))]
    public async Task<IActionResult> FirstRunCopy() => Ok(await _firstRun.CopyTemplateAsync());
}
