// Робоче місце лаборанта й лікаря (потік bench, ТЗ 28.9–28.10): лічильник формули й шаблони підрахунку, словник результатів,
// масове й потокове введення, інтерпретації лікаря та їхні шаблони, довідник критичних значень, ланцюг ескалації,
// анулювання результату, особисті налаштування користувача.
using System.Text.Json;
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class BenchController : LisControllerBase
{
    private readonly CountingService _counting;
    private readonly ResultPipelineService _pipeline;
    private readonly ResultDictionaryService _dictionary;
    private readonly InterpretationService _interpretations;
    private readonly ResultAnnulService _annul;
    private readonly FlagOverrideService _flagOverride;
    private readonly TestGroupService _groups;

    public BenchController(CountingService counting, ResultPipelineService pipeline, ResultDictionaryService dictionary, InterpretationService interpretations, ResultAnnulService annul, FlagOverrideService flagOverride, TestGroupService groups)
    { _counting = counting; _pipeline = pipeline; _dictionary = dictionary; _interpretations = interpretations; _annul = annul; _flagOverride = flagOverride; _groups = groups; }

    // ------------------------------------------------------------------ лічильник формули (FR-TL-008…011)
    /// <summary>Шаблони підрахунку (власні + типові). appliesTo — код показника/профілю рядка, з якого відкривається лічильник.</summary>
    [HttpGet("counting-templates")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> CountingTemplates([FromQuery] string? appliesTo, [FromQuery] bool includeInactive = false) => Ok(await _counting.TemplatesAsync(appliesTo, includeInactive));

    [HttpPost("counting-templates")]
    [OperationRight(nameof(ApplicationOperations.CountingTemplateManage))]
    public async Task<IActionResult> CreateCountingTemplate([FromBody] CountingTemplateRequest req) => StatusCode(201, await _counting.CreateTemplateAsync(req));

    [HttpPut("counting-templates/{id}")]
    [OperationRight(nameof(ApplicationOperations.CountingTemplateManage))]
    public async Task<IActionResult> UpdateCountingTemplate(string id, [FromBody] CountingTemplateRequest req) => Ok(await _counting.UpdateTemplateAsync(id, req));

    [HttpDelete("counting-templates/{id}")]
    [OperationRight(nameof(ApplicationOperations.CountingTemplateManage))]
    public async Task<IActionResult> DeleteCountingTemplate(string id) { await _counting.DeleteTemplateAsync(id); return NoContent(); }

    /// <summary>Повтор натискань тим самим алгоритмом, що й у лічильнику: лічильники, %, сигнали, блокування після цілі.</summary>
    [HttpPost("counting-templates/{code}/replay")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Replay(string code, [FromBody] CounterReplayRequest req) => Ok(await _counting.ReplayAsync(code, req));

    /// <summary>Зберегти підрахунок: % і абсолютні значення в показники формули замовлення (єдиний конвеєр).</summary>
    [HttpPost("differential-counts")]
    [OperationRight(nameof(ApplicationOperations.OrderTestEnterResult))]
    public async Task<IActionResult> SaveCount([FromBody] DifferentialSaveRequest req) => Ok(await _counting.SaveAsync(req));

    [HttpGet("orders/{orderId}/differential-counts")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Counts(string orderId) => Ok(await _counting.CountsAsync(orderId));

    // ------------------------------------------------------------------ словник результатів (FR-TL-012)
    [HttpGet("result-dictionary")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Dictionary([FromQuery] string? testCode, [FromQuery] bool includeInactive = false) => Ok(await _dictionary.ListAsync(testCode, includeInactive));

    /// <summary>Автодоповнення значення за коротким кодом при введенні.</summary>
    [HttpGet("result-dictionary/lookup")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Lookup([FromQuery] string testCode, [FromQuery] string? q) => Ok(await _dictionary.LookupAsync(testCode, q));

    [HttpPost("result-dictionary")]
    [OperationRight(nameof(ApplicationOperations.ResultDictionaryManage))]
    public async Task<IActionResult> CreateDictionaryItem([FromBody] ResultDictionaryItemRequest req) => StatusCode(201, await _dictionary.CreateAsync(req));

    [HttpPut("result-dictionary/{id}")]
    [OperationRight(nameof(ApplicationOperations.ResultDictionaryManage))]
    public async Task<IActionResult> UpdateDictionaryItem(string id, [FromBody] ResultDictionaryItemRequest req) => Ok(await _dictionary.UpdateAsync(id, req));

    [HttpDelete("result-dictionary/{id}")]
    [OperationRight(nameof(ApplicationOperations.ResultDictionaryManage))]
    public async Task<IActionResult> DeleteDictionaryItem(string id) { await _dictionary.DeleteAsync(id); return NoContent(); }

    /// <summary>Дозволити значення поза словником для показника: {allow: true|false}.</summary>
    [HttpPut("result-dictionary/free-text/{testCode}")]
    [OperationRight(nameof(ApplicationOperations.ResultDictionaryManage))]
    public async Task<IActionResult> FreeText(string testCode, [FromBody] FreeTextRequest req) => Ok(await _dictionary.SetFreeTextAsync(testCode, req.Allow));

    // ------------------------------------------------------------------ масове й потокове введення (FR-TL-013, FR-TL-014)
    /// <summary>Одне значення для N рядків одного показника; кожен результат — окремо через конвеєр з аудитом. Числове значення для показника з критичними межами — 409.</summary>
    [HttpPost("results/bulk")]
    [OperationRight(nameof(ApplicationOperations.ResultsBulkEnter))]
    public async Task<IActionResult> Bulk([FromBody] BulkResultRequest req) => Ok(await _pipeline.BulkEnterAsync(req));

    /// <summary>Режим «Сканувати — ввести»: рядки зразка за штрихкодом для обраних показників (testCodes через кому). Невідомий штрихкод — 404.</summary>
    [HttpGet("results/scan")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Scan([FromQuery] string barcode, [FromQuery] string? testCodes) => Ok(await _pipeline.ScanAsync(barcode, testCodes));

    // ------------------------------------------------------------------ анулювання (FR-GAP-011)
    /// <summary>Анулювання верифікованого результату (помилковий зразок): REJECTED, відкликання бланка (виправлена версія), подія RESULT_ANNULLED для ЕМК.</summary>
    [HttpPost("results/{orderTestId}/annul")]
    [OperationRight(nameof(ApplicationOperations.ResultAnnul))]
    public async Task<IActionResult> Annul(string orderTestId, [FromBody] AnnulRequest req) => Ok(await _annul.AnnulAsync(orderTestId, req));

    // ------------------------------------------------------------------ дворівневі показники (FR-TND-027)
    [HttpGet("orders/{orderId}/test-groups")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> TestGroups(string orderId) => Ok(await _groups.GroupsAsync(orderId));

    // ------------------------------------------------------------------ ручна валідація референтного прапорця (FR-TND-028)
    /// <summary>Лікар змінює автоматичний прапорець із обов'язковим коментарем; аудит, позначка «оцінено лікарем» на бланку.</summary>
    [HttpPut("results/{orderTestId}/flag")]
    [OperationRight(nameof(ApplicationOperations.ResultInterpretationWrite))]
    public async Task<IActionResult> OverrideFlag(string orderTestId, [FromBody] FlagOverrideRequest req) => Ok(await _flagOverride.OverrideAsync(orderTestId, req));

    // ------------------------------------------------------------------ інтерпретації (FR-GAP-013)
    [HttpGet("orders/{orderId}/interpretations")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Interpretations(string orderId) => Ok(await _interpretations.ListAsync(orderId));

    /// <summary>Загальна інтерпретація (висновок) лікаря до замовлення; порожній текст — прибрати. Після видачі — виправлений бланк.</summary>
    [HttpPut("orders/{orderId}/interpretation")]
    [OperationRight(nameof(ApplicationOperations.ResultInterpretationWrite))]
    public async Task<IActionResult> SetOrderInterpretation(string orderId, [FromBody] InterpretationRequest req) => Ok(await _interpretations.SetForOrderAsync(orderId, req));

    /// <summary>Інтерпретація лікаря до показника (друкується під ним на бланку).</summary>
    [HttpPut("results/{orderTestId}/interpretation")]
    [OperationRight(nameof(ApplicationOperations.ResultInterpretationWrite))]
    public async Task<IActionResult> SetTestInterpretation(string orderTestId, [FromBody] InterpretationRequest req) => Ok(await _interpretations.SetForTestAsync(orderTestId, req));

    /// <summary>Шаблони інтерпретацій, умова яких виконується для результату (і другого показника замовлення).</summary>
    [HttpGet("results/{orderTestId}/interpretation-suggestions")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Suggestions(string orderTestId) => Ok(await _interpretations.SuggestAsync(orderTestId));

    [HttpGet("interpretation-templates")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> InterpretationTemplates([FromQuery] string? testCode, [FromQuery] string? q, [FromQuery] bool includeInactive = false)
        => Ok(await _interpretations.TemplatesAsync(testCode, q, includeInactive));

    [HttpPost("interpretation-templates")]
    [OperationRight(nameof(ApplicationOperations.InterpretationTemplateManage))]
    public async Task<IActionResult> CreateInterpretationTemplate([FromBody] InterpretationTemplateRequest req) => StatusCode(201, await _interpretations.CreateTemplateAsync(req));

    [HttpPut("interpretation-templates/{id}")]
    [OperationRight(nameof(ApplicationOperations.InterpretationTemplateManage))]
    public async Task<IActionResult> UpdateInterpretationTemplate(string id, [FromBody] InterpretationTemplateRequest req) => Ok(await _interpretations.UpdateTemplateAsync(id, req));

    [HttpDelete("interpretation-templates/{id}")]
    [OperationRight(nameof(ApplicationOperations.InterpretationTemplateManage))]
    public async Task<IActionResult> DeleteInterpretationTemplate(string id) { await _interpretations.DeleteTemplateAsync(id); return NoContent(); }
}

public sealed class FreeTextRequest { public bool Allow { get; set; } }

/// <summary>Довідник критичних значень (FR-GAP-021) і ланцюг ескалації (FR-GAP-020).</summary>
public sealed class CriticalValuesController : LisControllerBase
{
    private readonly CriticalValueService _svc;
    private readonly CriticalAlertService _alerts;
    public CriticalValuesController(CriticalValueService svc, CriticalAlertService alerts) { _svc = svc; _alerts = alerts; }

    [HttpGet("critical-values")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> List([FromQuery] bool includeInactive = false) => Ok(await _svc.ListAsync(includeInactive));

    [HttpPost("critical-values")]
    [OperationRight(nameof(ApplicationOperations.CriticalValueManage))]
    public async Task<IActionResult> Create([FromBody] CriticalValueRequest req) => StatusCode(201, await _svc.CreateAsync(req));

    /// <summary>Зміна меж скидає затвердження.</summary>
    [HttpPut("critical-values/{id}")]
    [OperationRight(nameof(ApplicationOperations.CriticalValueManage))]
    public async Task<IActionResult> Update(string id, [FromBody] CriticalValueRequest req) => Ok(await _svc.UpdateAsync(id, req));

    [HttpDelete("critical-values/{id}")]
    [OperationRight(nameof(ApplicationOperations.CriticalValueManage))]
    public async Task<IActionResult> Delete(string id) { await _svc.DeleteAsync(id); return NoContent(); }

    /// <summary>Затвердження завідувачем КДЛ; reviewDueAt — дата наступного перегляду (типово +12 міс.).</summary>
    [HttpPost("critical-values/{id}/approve")]
    [OperationRight(nameof(ApplicationOperations.CriticalValueApprove))]
    public async Task<IActionResult> Approve(string id, [FromBody] ApproveCriticalValueRequest? req) => Ok(await _svc.ApproveAsync(id, req?.ReviewDueAt));

    /// <summary>Імпорт типового переліку панічних значень (FR-VAL-007) як незатверджених записів.</summary>
    [HttpPost("critical-values/import-defaults")]
    [OperationRight(nameof(ApplicationOperations.CriticalValueManage))]
    public async Task<IActionResult> ImportDefaults() => Ok(await _svc.ImportDefaultsAsync());

    [HttpGet("critical-escalation-steps")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Steps() => Ok(await _svc.StepsAsync());

    /// <summary>Замінити ланцюг ескалації: [{title, afterMinutes, employeeId?, isActive}].</summary>
    [HttpPut("critical-escalation-steps")]
    [OperationRight(nameof(ApplicationOperations.CriticalEscalationManage))]
    public async Task<IActionResult> SaveSteps([FromBody] List<EscalationStepRequest> req) => Ok(await _svc.SaveStepsAsync(req));

    /// <summary>Звіт «результат → повідомлено»: медіана/P90 хвилин до дзвінка, частка вчасних, ескалації за ланками.</summary>
    [HttpGet("critical-alerts/report")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Report([FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _alerts.ReportAsync(from, to));
}

public sealed class ApproveCriticalValueRequest { public DateTime? ReviewDueAt { get; set; } }

/// <summary>Особисті налаштування поточного користувача (розріз і фільтри, розкладка лічильника, режим робочого столу).</summary>
public sealed class UserPreferencesController : LisControllerBase
{
    private readonly UserPreferenceService _svc;
    public UserPreferencesController(UserPreferenceService svc) => _svc = svc;

    [HttpGet("me/preferences")]
    public async Task<IActionResult> List([FromQuery] string? prefix) => Ok(await _svc.ListAsync(prefix));

    [HttpGet("me/preferences/{key}")]
    public async Task<IActionResult> Get(string key) => Ok(await _svc.GetAsync(key));

    [HttpPut("me/preferences/{key}")]
    public async Task<IActionResult> Set(string key, [FromBody] JsonElement value) => Ok(await _svc.SetAsync(key, value));

    [HttpDelete("me/preferences/{key}")]
    public async Task<IActionResult> Delete(string key) { await _svc.DeleteAsync(key); return NoContent(); }
}
