// Обладнання лабораторії (FR-GAP-032.1…032.6, FR-TL-017/018, FR-GAP-030).
// Перегляд — лабораторний персонал; паспорт, статус і плани ТО — EquipmentManage (адмін, лікар-лаборант);
// записи журналу, відмітка ТО і перегляд look-back — EquipmentEventCreate (і лаборант); повернення в роботу без ВКЯ — EquipmentReturnOverride.
// Записи журналу не видаляються: DELETE /equipment/events/{id} → 405 EQUIPMENT_EVENT_IMMUTABLE.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class EquipmentController : LisControllerBase
{
    private readonly EquipmentService _svc;
    private readonly ResultExtrasService _extras;
    public EquipmentController(EquipmentService svc, ResultExtrasService extras) { _svc = svc; _extras = extras; }

    /// <summary>Прилади з паспортом, статусом, простоєм, бейджем ТО і технічним станом.</summary>
    [HttpGet("equipment")]
    public async Task<IActionResult> List() => Ok(await _svc.ListAsync());

    /// <summary>Картка приладу: паспорт, документи, технічний стан, поточний простій, стан планів ТО, дозволені статуси.</summary>
    [HttpGet("equipment/{analyzerId}")]
    public async Task<IActionResult> Get(string analyzerId) => Ok(await _svc.GetAsync(analyzerId));

    [HttpPut("equipment/{analyzerId}/passport")]
    [OperationRight(nameof(ApplicationOperations.EquipmentManage))]
    public async Task<IActionResult> SavePassport(string analyzerId, [FromBody] EquipmentPassportRequest req) => Ok(await _svc.SavePassportAsync(analyzerId, req));

    /// <summary>Документ приладу (акт введення, протокол верифікації методик, інструкція) — base64, до 10 МБ.</summary>
    [HttpPost("equipment/{analyzerId}/documents")]
    [OperationRight(nameof(ApplicationOperations.EquipmentManage))]
    public async Task<IActionResult> AddDocument(string analyzerId, [FromBody] EquipmentDocumentRequest req) => StatusCode(201, await _svc.AddDocumentAsync(analyzerId, req));

    [HttpGet("equipment/documents/{id}")]
    public async Task<IActionResult> Document(string id)
    {
        var d = await _svc.DocumentAsync(id);
        return File(d.Content, d.ContentType, d.FileName);
    }

    [HttpDelete("equipment/documents/{id}")]
    [OperationRight(nameof(ApplicationOperations.EquipmentManage))]
    public async Task<IActionResult> DeleteDocument(string id) { await _svc.DeleteDocumentAsync(id); return NoContent(); }

    /// <summary>Зміна статусу {to, reason, justification}: ACTIVE | MAINTENANCE | REPAIR | RETIRED | WRITTEN_OFF. Повернення після ремонту без ВКЯ — 409 EQUIPMENT_QC_REQUIRED.</summary>
    [HttpPost("equipment/{analyzerId}/status")]
    [OperationRight(nameof(ApplicationOperations.EquipmentManage))]
    public async Task<IActionResult> Status(string analyzerId, [FromBody] EquipmentStatusRequest req) => Ok(await _svc.ChangeStatusAsync(analyzerId, req));

    /// <summary>Чи можна повернути прилад у роботу: рівні ВКЯ після початку простою, чого бракує.</summary>
    [HttpGet("equipment/{analyzerId}/return-check")]
    public async Task<IActionResult> ReturnCheck(string analyzerId) => Ok(await _svc.ReturnCheckAsync(analyzerId));

    /// <summary>Мітки подій приладу для карти Леві-Дженнінгса (FR-GAP-032.5): ТО, калібрування, ремонт, інцидент, ПЗ, повірка, повернення в роботу.</summary>
    [HttpGet("equipment/{analyzerId}/qc-markers")]
    public async Task<IActionResult> QcMarkers(string analyzerId, [FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.QcMarkersAsync(analyzerId, from, to));

    /// <summary>Простої приладів за період (для звіту навантаження FR-RPT-002).</summary>
    [HttpGet("equipment/downtime-report")]
    public async Task<IActionResult> DowntimeReport([FromQuery] DateTime from, [FromQuery] DateTime to, [FromQuery] string? analyzerId) => Ok(await _svc.DowntimeReportAsync(from, to, analyzerId));

    // ------------------------------------------------------------------ журнал подій

    /// <summary>Журнал подій: analyzerId, from/to (дата початку), kinds (через кому), affectsResults; пагінація.</summary>
    [HttpGet("equipment/events")]
    public async Task<IActionResult> Events([FromQuery] string? analyzerId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? kinds,
        [FromQuery] bool? affectsResults, [FromQuery] PagingQuery paging) => Ok(await _svc.EventsAsync(analyzerId, from, to, kinds, affectsResults, paging));

    [HttpGet("equipment/events/{id}")]
    public async Task<IActionResult> Event(string id) => Ok(await _svc.EventAsync(id));

    /// <summary>Запис події (ТО, калібрування, ремонт, інцидент, ПЗ, переміщення, повірка). affectsResults=true — CAPA і look-back.</summary>
    [HttpPost("equipment/events")]
    [OperationRight(nameof(ApplicationOperations.EquipmentEventCreate))]
    public async Task<IActionResult> CreateEvent([FromBody] EquipmentEventRequest req) => StatusCode(201, await _svc.CreateEventAsync(req));

    /// <summary>Виправлення запису з обов'язковою причиною (correctionReason); історія — в аудиті.</summary>
    [HttpPut("equipment/events/{id}")]
    [OperationRight(nameof(ApplicationOperations.EquipmentEventCreate))]
    public async Task<IActionResult> CorrectEvent(string id, [FromBody] EquipmentEventRequest req) => Ok(await _svc.CorrectEventAsync(id, req));

    [HttpPost("equipment/events/{id}/sign")]
    [OperationRight(nameof(ApplicationOperations.EquipmentEventCreate))]
    public async Task<IActionResult> SignEvent(string id) => Ok(await _svc.SignEventAsync(id));

    /// <summary>Записи журналу приладу не видаляються (FR-GAP-032.2).</summary>
    [HttpDelete("equipment/events/{id}")]
    public IActionResult DeleteEvent(string id) => StatusCode(405, new Microsoft.AspNetCore.Mvc.ProblemDetails
    {
        Status = 405, Title = "Видалення заборонено",
        Detail = "Записи журналу приладу не видаляються — виправте запис із зазначенням причини",
        Extensions = { ["code"] = "EQUIPMENT_EVENT_IMMUTABLE" }
    });

    /// <summary>Результати під підозрою після події з впливом (look-back).</summary>
    [HttpGet("equipment/events/{id}/lookback")]
    public async Task<IActionResult> Lookback(string id) => Ok(await _svc.LookbackAsync(id));

    /// <summary>Позначка результату look-back: REVIEWED | CORRECTED (з описом) | PENDING.</summary>
    [HttpPost("equipment/lookback/{itemId}/review")]
    [OperationRight(nameof(ApplicationOperations.EquipmentEventCreate))]
    public async Task<IActionResult> Review(string itemId, [FromBody] LookbackReviewRequest req) => Ok(await _svc.ReviewLookbackAsync(itemId, req));

    // ------------------------------------------------------------------ план ТО

    [HttpGet("equipment/maintenance-plans")]
    public async Task<IActionResult> Plans([FromQuery] string? analyzerId) => Ok(await _svc.PlansAsync(analyzerId));

    [HttpPost("equipment/maintenance-plans")]
    [OperationRight(nameof(ApplicationOperations.EquipmentManage))]
    public async Task<IActionResult> CreatePlan([FromBody] MaintenancePlanRequest req) => StatusCode(201, await _svc.SavePlanAsync(null, req));

    [HttpPut("equipment/maintenance-plans/{id}")]
    [OperationRight(nameof(ApplicationOperations.EquipmentManage))]
    public async Task<IActionResult> UpdatePlan(string id, [FromBody] MaintenancePlanRequest req) => Ok(await _svc.SavePlanAsync(id, req));

    [HttpDelete("equipment/maintenance-plans/{id}")]
    [OperationRight(nameof(ApplicationOperations.EquipmentManage))]
    public async Task<IActionResult> DeletePlan(string id) { await _svc.DeletePlanAsync(id); return NoContent(); }

    /// <summary>Стан планів ТО: бейдж RED (прострочено) | YELLOW (сьогодні, час минув) | DUE | NONE — для робочого столу й картки приладу.</summary>
    [HttpGet("equipment/maintenance-status")]
    public async Task<IActionResult> MaintenanceStatus([FromQuery] string? analyzerId) => Ok((await _svc.MaintenanceStatusAsync(analyzerId, null)).Select(s => s.ToDto()));

    /// <summary>Відмітка виконання ТО за чек-листом (усі пункти — done).</summary>
    [HttpPost("equipment/maintenance-plans/{id}/complete")]
    [OperationRight(nameof(ApplicationOperations.EquipmentEventCreate))]
    public async Task<IActionResult> Complete(string id, [FromBody] MaintenanceCompleteRequest req) => Ok(await _svc.CompleteMaintenanceAsync(id, req));

    // ------------------------------------------------------------------ результат: графіки й простежуваність

    /// <summary>Гістограми, скатерограми й зображення з приладу для результату (FR-TL-017).</summary>
    [HttpGet("results/{orderTestId}/attachments")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Attachments(string orderTestId) => Ok(await _extras.AttachmentsAsync(orderTestId));

    /// <summary>Лот реагенту, калібрування й контрольні матеріали, що діяли на приладі в момент вимірювання (FR-GAP-030).</summary>
    [HttpGet("results/{orderTestId}/traceability")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Traceability(string orderTestId) => Ok(await _extras.TraceabilityAsync(orderTestId));
}

/// <summary>API коннектора для стану приладу й графіків (авторизація X-MedLink-ApiKey, як /connector/*).</summary>
[Microsoft.AspNetCore.Authorization.AllowAnonymous]
[ServiceFilter(typeof(ConnectorApiKeyFilter))]
public sealed class ConnectorDeviceController : LisControllerBase
{
    private readonly EquipmentService _equipment;
    private readonly ResultExtrasService _extras;
    public ConnectorDeviceController(EquipmentService equipment, ResultExtrasService extras) { _equipment = equipment; _extras = extras; }

    /// <summary>Технічний стан приладу (помилки, рівні реагентів) — FR-TL-018.</summary>
    [HttpPost("connector/device-status")]
    public async Task<IActionResult> DeviceStatus([FromBody] DeviceStatusRequest req) => Ok(await _equipment.DeviceStatusAsync(HttpContext.CurrentConnector(), req));

    /// <summary>Графіки до результату: HL7 OBX ED/NA або масиви каналів/точок — FR-TL-017.</summary>
    [HttpPost("connector/result-attachments")]
    public async Task<IActionResult> Attachments([FromBody] ResultAttachmentUpload req) => Ok(await _extras.AcceptFromConnectorAsync(HttpContext.CurrentConnector(), req));
}
