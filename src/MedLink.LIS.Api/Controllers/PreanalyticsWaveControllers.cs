// Преаналітика-хвиля (пакет 3.5): пункти забору (FR-PRE-001), PWA кур'єра (FR-GAP-071), простій ЛІС і резервні штрихкоди (FR-TL-022…024),
// робочі штативи (FR-TND-025), офлайн-синхронізація пункту забору (FR-TND-006), політика зберігання зразків і акти утилізації (FR-GAP-050).
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class CollectionPointActiveRequest { public bool IsActive { get; set; } }

public sealed class CollectionPointsController : LisControllerBase
{
    private readonly CollectionPointService _svc;
    public CollectionPointsController(CollectionPointService svc) => _svc = svc;

    /// <summary>Пункти забору: підрозділи виду COLLECTION_POINT з профілем (адреса, графік, медсестра, маршрут, типовий набір тари).</summary>
    [HttpGet("collection-points")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    [OperationRight(nameof(ApplicationOperations.OrderCreate))]
    public async Task<IActionResult> List([FromQuery] bool includeInactive = false) => Ok(await _svc.ListAsync(includeInactive));

    [HttpGet("collection-points/{id}")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    [OperationRight(nameof(ApplicationOperations.OrderCreate))]
    public async Task<IActionResult> Get(string id) => Ok(await _svc.GetAsync(id));

    [HttpPost("collection-points")]
    [OperationRight(nameof(ApplicationOperations.CollectionPointEdit))]
    public async Task<IActionResult> Create([FromBody] CollectionPointCreateRequest req) => StatusCode(201, await _svc.CreateAsync(req));

    [HttpPut("collection-points/{id}/active")]
    [OperationRight(nameof(ApplicationOperations.CollectionPointEdit))]
    public async Task<IActionResult> SetActive(string id, [FromBody] CollectionPointActiveRequest req) => Ok(await _svc.SetActiveAsync(id, req.IsActive));

    [HttpPut("collection-points/{id}")]
    [OperationRight(nameof(ApplicationOperations.CollectionPointEdit))]
    public async Task<IActionResult> Save(string id, [FromBody] CollectionPointProfileRequest req) => Ok(await _svc.SaveAsync(id, req));
}

[LabModule(LabModules.Preanalytics)]
public sealed class CourierController : LisControllerBase
{
    private readonly CourierService _svc;
    public CourierController(CourierService svc) => _svc = svc;

    /// <summary>FR-GAP-071: синхронізація офлайн-черги PWA кур'єра (до 200 подій; ідемпотентно за clientEventId).</summary>
    [HttpPost("courier/scans")]
    [OperationRight(nameof(ApplicationOperations.CourierSync))]
    public async Task<IActionResult> Sync([FromBody] CourierSyncRequest req) => Ok(await _svc.SyncAsync(req));

    /// <summary>Мої маршрути кур'єра: пункти й відкриті передачі.</summary>
    [HttpGet("courier/my-routes")]
    [OperationRight(nameof(ApplicationOperations.CourierSync))]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    public async Task<IActionResult> MyRoutes() => Ok(await _svc.MyRoutesAsync());

    /// <summary>Геомітки маршруту за період.</summary>
    [HttpGet("logistics/routes/{id}/geo")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    [OperationRight(nameof(ApplicationOperations.CourierSync))]
    public async Task<IActionResult> RouteGeo(string id, [FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.RouteGeoAsync(id, from, to));

    /// <summary>Журнал сканувань кур'єрів: геомітки, температура, офлайн-затримка.</summary>
    [HttpGet("courier/scans")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    [OperationRight(nameof(ApplicationOperations.CourierSync))]
    public async Task<IActionResult> Scans([FromQuery] string? manifestId, [FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.ScansAsync(manifestId, from, to));
}

public sealed class DowntimeController : LisControllerBase
{
    private readonly DowntimeService _svc;
    public DowntimeController(DowntimeService svc) => _svc = svc;

    /// <summary>FR-TL-022: меню «Простій» — СОП простою з реєстру, форми, відкритий інцидент.</summary>
    [HttpGet("downtime")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    [OperationRight(nameof(ApplicationOperations.DowntimeBackdatedEntry))]
    [OperationRight(nameof(ApplicationOperations.DowntimeReconcile))]
    public async Task<IActionResult> Overview() => Ok(await _svc.OverviewAsync());

    /// <summary>Порожня паперова форма: referral | registration-journal | results-journal (HTML для друку).</summary>
    [HttpGet("downtime/forms/{kind}")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    [OperationRight(nameof(ApplicationOperations.DowntimeBackdatedEntry))]
    [OperationRight(nameof(ApplicationOperations.DowntimeReconcile))]
    [Produces("text/html")]
    public async Task<IActionResult> Form(string kind, [FromQuery] int rows = 25) => Content(await _svc.FormHtmlAsync(kind, rows), "text/html; charset=utf-8");

    /// <summary>FR-TL-023: резервні діапазони штрихкодів пунктів забору.</summary>
    [HttpGet("downtime/reserve-ranges")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    [OperationRight(nameof(ApplicationOperations.ReserveBarcodeIssue))]
    [OperationRight(nameof(ApplicationOperations.DowntimeBackdatedEntry))]
    public async Task<IActionResult> Ranges([FromQuery] string? divisionId) => Ok(await _svc.RangesAsync(divisionId));

    [HttpPost("downtime/reserve-ranges")]
    [OperationRight(nameof(ApplicationOperations.ReserveBarcodeIssue))]
    public async Task<IActionResult> Issue([FromBody] ReserveRangeRequest req) => StatusCode(201, await _svc.IssueRangeAsync(req));

    [HttpPost("downtime/reserve-ranges/{id}/close")]
    [OperationRight(nameof(ApplicationOperations.ReserveBarcodeIssue))]
    public async Task<IActionResult> Close(string id) => Ok(await _svc.CloseRangeAsync(id));

    [HttpGet("downtime/reserve-ranges/{id}/labels")]
    [OperationRight(nameof(ApplicationOperations.ReserveBarcodeIssue))]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    [Produces("text/html")]
    public async Task<IActionResult> Labels(string id) => Content(await _svc.RangeLabelsHtmlAsync(id), "text/html; charset=utf-8");

    /// <summary>FR-TL-024: інциденти простою, екран «Після простою», звірка й CAPA.</summary>
    [HttpGet("downtime/incidents")]
    [OperationRight(nameof(ApplicationOperations.DowntimeReconcile))]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    public async Task<IActionResult> Incidents() => Ok(await _svc.IncidentsAsync());

    [HttpPost("downtime/incidents")]
    [OperationRight(nameof(ApplicationOperations.DowntimeReconcile))]
    public async Task<IActionResult> CreateIncident([FromBody] DowntimeIncidentRequest req) => StatusCode(201, await _svc.CreateIncidentAsync(req));

    [HttpPut("downtime/incidents/{id}")]
    [OperationRight(nameof(ApplicationOperations.DowntimeReconcile))]
    public async Task<IActionResult> UpdateIncident(string id, [FromBody] DowntimeIncidentRequest req) => Ok(await _svc.UpdateIncidentAsync(id, req));

    [HttpGet("downtime/incidents/{id}/reconciliation")]
    [OperationRight(nameof(ApplicationOperations.DowntimeReconcile))]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    public async Task<IActionResult> Reconciliation(string id) => Ok(await _svc.ReconciliationAsync(id));

    [HttpPost("downtime/incidents/{id}/reconcile")]
    [OperationRight(nameof(ApplicationOperations.DowntimeReconcile))]
    public async Task<IActionResult> Reconcile(string id, [FromBody] DowntimeReconcileRequest req) => Ok(await _svc.ReconcileAsync(id, req));
}

/// <summary>FR-TND-025: робочі штативи відділення й аналізатора.</summary>
public sealed class WorkRacksController : LisControllerBase
{
    private readonly WorkRackService _svc;
    public WorkRacksController(WorkRackService svc) => _svc = svc;

    [HttpGet("work-racks")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    [OperationRight(nameof(ApplicationOperations.WorkRackManage))]
    public async Task<IActionResult> List([FromQuery] bool includeInactive = false) => Ok(await _svc.ListAsync(includeInactive));

    [HttpGet("work-racks/lookup")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    [OperationRight(nameof(ApplicationOperations.WorkRackManage))]
    public async Task<IActionResult> Lookup([FromQuery] string? rackId, [FromQuery] int? position, [FromQuery] string? barcode) => Ok(await _svc.LookupAsync(rackId, position, barcode));

    [HttpGet("work-racks/{id}")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    [OperationRight(nameof(ApplicationOperations.WorkRackManage))]
    public async Task<IActionResult> Get(string id) => Ok(await _svc.GetAsync(id));

    [HttpGet("work-racks/{id}/worklist")]
    [OperationRight(nameof(ApplicationOperations.WorkRackManage))]
    public async Task<IActionResult> Worklist(string id) => Ok(await _svc.WorklistAsync(id));

    [HttpGet("work-racks/{id}/map")]
    [OperationRight(nameof(ApplicationOperations.PreanalyticsRead))]
    [OperationRight(nameof(ApplicationOperations.WorkRackManage))]
    [Produces("text/html")]
    public async Task<IActionResult> Map(string id) => Content(await _svc.MapHtmlAsync(id), "text/html; charset=utf-8");

    [HttpPost("work-racks")]
    [OperationRight(nameof(ApplicationOperations.WorkRackManage))]
    public async Task<IActionResult> Create([FromBody] WorkRackRequest req) => StatusCode(201, await _svc.SaveAsync(null, req));

    [HttpPut("work-racks/{id}")]
    [OperationRight(nameof(ApplicationOperations.WorkRackManage))]
    public async Task<IActionResult> Update(string id, [FromBody] WorkRackRequest req) => Ok(await _svc.SaveAsync(id, req));

    [HttpPost("work-racks/{id}/place")]
    [OperationRight(nameof(ApplicationOperations.WorkRackManage))]
    public async Task<IActionResult> Place(string id, [FromBody] WorkRackPlaceRequest req) => Ok(await _svc.PlaceAsync(id, req));

    [HttpPost("work-racks/{id}/release")]
    [OperationRight(nameof(ApplicationOperations.WorkRackManage))]
    public async Task<IActionResult> Release(string id, [FromQuery] string? barcode, [FromQuery] int? position) => Ok(await _svc.ReleaseAsync(id, barcode, position));
}

/// <summary>FR-TND-006: офлайн-синхронізація пункту забору й екран звірки конфліктів.</summary>
public sealed class OfflineSyncController : LisControllerBase
{
    private readonly OfflineSyncService _svc;
    public OfflineSyncController(OfflineSyncService svc) => _svc = svc;

    [HttpPost("downtime/offline-sync")]
    [OperationRight(nameof(ApplicationOperations.OfflineSyncManage))]
    public async Task<IActionResult> Sync([FromBody] OfflineSyncRequest req) => Ok(await _svc.SyncAsync(req));

    [HttpGet("downtime/offline-sync")]
    [OperationRight(nameof(ApplicationOperations.OfflineSyncManage))]
    [OperationRight(nameof(ApplicationOperations.DowntimeReconcile))]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] bool unresolvedOnly = false) => Ok(await _svc.ListAsync(status, unresolvedOnly));

    [HttpGet("downtime/offline-sync/summary")]
    [OperationRight(nameof(ApplicationOperations.OfflineSyncManage))]
    [OperationRight(nameof(ApplicationOperations.DowntimeReconcile))]
    public async Task<IActionResult> Summary([FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.SummaryAsync(from, to));

    [HttpGet("downtime/offline-sync/{id}")]
    [OperationRight(nameof(ApplicationOperations.OfflineSyncManage))]
    [OperationRight(nameof(ApplicationOperations.DowntimeReconcile))]
    public async Task<IActionResult> Get(string id) => Ok(await _svc.GetAsync(id));

    [HttpPost("downtime/offline-sync/{id}/resolve")]
    [OperationRight(nameof(ApplicationOperations.OfflineSyncManage))]
    public async Task<IActionResult> Resolve(string id, [FromBody] OfflineSyncResolveRequest req) => Ok(await _svc.ResolveAsync(id, req));
}

/// <summary>FR-GAP-050: політика зберігання зразків за підрозділом, список «до утилізації» й акти утилізації.</summary>
[LabModule(LabModules.Biobank)]
public sealed class RetentionController : LisControllerBase
{
    private readonly RetentionService _svc;
    public RetentionController(RetentionService svc) => _svc = svc;

    [HttpGet("biobank/retention-policies")]
    [OperationRight(nameof(ApplicationOperations.RetentionPolicyManage))]
    [OperationRight(nameof(ApplicationOperations.SampleDisposalAct))]
    [OperationRight(nameof(ApplicationOperations.BiobankDisposalActRead))]
    public async Task<IActionResult> Policies() => Ok(await _svc.PoliciesAsync());

    [HttpPost("biobank/retention-policies")]
    [OperationRight(nameof(ApplicationOperations.RetentionPolicyManage))]
    public async Task<IActionResult> Create([FromBody] RetentionPolicyRequest req) => StatusCode(201, await _svc.SavePolicyAsync(null, req));

    [HttpPut("biobank/retention-policies/{id}")]
    [OperationRight(nameof(ApplicationOperations.RetentionPolicyManage))]
    public async Task<IActionResult> Update(string id, [FromBody] RetentionPolicyRequest req) => Ok(await _svc.SavePolicyAsync(id, req));

    [HttpDelete("biobank/retention-policies/{id}")]
    [OperationRight(nameof(ApplicationOperations.RetentionPolicyManage))]
    public async Task<IActionResult> Delete(string id) { await _svc.DeletePolicyAsync(id); return NoContent(); }

    [HttpGet("biobank/disposal-due")]
    [OperationRight(nameof(ApplicationOperations.SampleDisposalAct))]
    [OperationRight(nameof(ApplicationOperations.BiobankDisposalActRead))]
    public async Task<IActionResult> DisposalDue([FromQuery] DateTime? date, [FromQuery] string? sectionId) => Ok(await _svc.DisposalDueAsync(date, sectionId));

    [HttpPost("biobank/disposal-acts")]
    [OperationRight(nameof(ApplicationOperations.SampleDisposalAct))]
    public async Task<IActionResult> CreateAct([FromBody] DisposalActRequest req) => StatusCode(201, await _svc.CreateActAsync(req ?? new()));

    [HttpGet("biobank/disposal-acts")]
    [OperationRight(nameof(ApplicationOperations.SampleDisposalAct))]
    [OperationRight(nameof(ApplicationOperations.BiobankDisposalActRead))]
    public async Task<IActionResult> Acts() => Ok(await _svc.ActsAsync());

    [HttpGet("biobank/disposal-acts/{id}")]
    [OperationRight(nameof(ApplicationOperations.SampleDisposalAct))]
    [OperationRight(nameof(ApplicationOperations.BiobankDisposalActRead))]
    public async Task<IActionResult> Act(string id) => Ok(await _svc.ActAsync(id));

    [HttpPut("biobank/disposal-acts/{id}/commission")]
    [OperationRight(nameof(ApplicationOperations.SampleDisposalAct))]
    public async Task<IActionResult> Commission(string id, [FromBody] DisposalCommissionRequest req) => Ok(await _svc.SetCommissionAsync(id, req ?? new()));

    [HttpPost("biobank/disposal-acts/{id}/sign")]
    [OperationRight(nameof(ApplicationOperations.SampleDisposalAct))]
    public async Task<IActionResult> Sign(string id) => Ok(await _svc.SignActAsync(id));

    [HttpGet("biobank/disposal-acts/{id}/html")]
    [OperationRight(nameof(ApplicationOperations.SampleDisposalAct))]
    [OperationRight(nameof(ApplicationOperations.BiobankDisposalActRead))]
    [Produces("text/html")]
    public async Task<IActionResult> ActPrint(string id) => Content(await _svc.ActHtmlAsync(id), "text/html; charset=utf-8");
}
