// Біобанк, реагенти, мікробіологія, аналітика/аудит, налаштування, портал пацієнта, імпорт результатів
using Core.Security;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Controllers;

[LabModule(LabModules.Biobank)]
public sealed class BiobankController : LisControllerBase
{
    private readonly BiobankService _biobank;
    public BiobankController(BiobankService biobank) => _biobank = biobank;

    [HttpGet("biobank/racks")] public async Task<IActionResult> Racks() => Ok(await _biobank.RacksAsync());
    [HttpGet("biobank/racks/{id}")] public async Task<IActionResult> Rack(string id) => Ok(await _biobank.RackAsync(id));
    [HttpPost("biobank/racks")] [OperationRight(nameof(ApplicationOperations.RackCreate))] public async Task<IActionResult> CreateRack([FromBody] RackRequest req) => StatusCode(201, await _biobank.CreateRackAsync(req));
    [HttpPut("biobank/racks/{id}")] [OperationRight(nameof(ApplicationOperations.RackUpdate))] public async Task<IActionResult> UpdateRack(string id, [FromBody] RackRequest req) => Ok(await _biobank.UpdateRackAsync(id, req));
    [HttpDelete("biobank/racks/{id}")] [OperationRight(nameof(ApplicationOperations.RackDelete))] public async Task<IActionResult> DeleteRack(string id) { await _biobank.DeleteRackAsync(id); return NoContent(); }
    /// <summary>Матриця комірок штатива (A01..H12).</summary>
    [HttpGet("biobank/racks/{id}/cells")] public async Task<IActionResult> Cells(string id) => Ok(await _biobank.CellsAsync(id));
    [HttpPost("biobank/cells/place")] [OperationRight(nameof(ApplicationOperations.BiobankPlace))] public async Task<IActionResult> Place([FromBody] PlaceCellRequest req) => StatusCode(201, await _biobank.PlaceAsync(req));
    [HttpPost("biobank/cells/place-batch")] [OperationRight(nameof(ApplicationOperations.BiobankPlace))] public async Task<IActionResult> PlaceBatch([FromBody] PlaceBatchRequest req) => Ok(await _biobank.PlaceBatchAsync(req));
    [HttpPost("biobank/cells/{id}/remove")] [OperationRight(nameof(ApplicationOperations.BiobankRemove))] public async Task<IActionResult> Remove(string id, [FromBody] ReasonRequest req) => Ok(await _biobank.RemoveAsync(id, req.Reason));
    [HttpPost("biobank/cells/{id}/retrieve")] [OperationRight(nameof(ApplicationOperations.BiobankRetrieve))] public async Task<IActionResult> Retrieve(string id, [FromBody] ReasonRequest req) => Ok(await _biobank.RetrieveAsync(id, req.Reason));
    [HttpGet("biobank/cells/{id}/disposal-act")] [OperationRight(nameof(ApplicationOperations.BiobankDisposalActRead))] [Produces("text/html")] public async Task<IActionResult> DisposalAct(string id) => Content(await _biobank.DisposalActAsync(id), "text/html; charset=utf-8");
    [HttpPut("biobank/cells/{id}")] [OperationRight(nameof(ApplicationOperations.BiobankCellUpdate))] public async Task<IActionResult> UpdateCell(string id, [FromBody] CellUpdateRequest req) => Ok(await _biobank.UpdateCellAsync(id, req.ExpiryAt));
    [HttpDelete("biobank/cells/{id}")] [OperationRight(nameof(ApplicationOperations.BiobankCellDelete))] public async Task<IActionResult> DeleteCell(string id) { await _biobank.DeleteCellAsync(id); return NoContent(); }
    [HttpGet("biobank/search")] public async Task<IActionResult> Search([FromQuery] string barcode) => Ok(await _biobank.SearchAsync(barcode) ?? throw NotFoundException.For("Зразок у біобанку", barcode));
    [HttpGet("biobank/expired")] public async Task<IActionResult> Expired() => Ok(await _biobank.ExpiredAsync());
}

public sealed class CellUpdateRequest { public DateTime? ExpiryAt { get; set; } }


[LabModule(LabModules.Reagents)]
public sealed class ReagentsController : LisControllerBase
{
    private readonly ReagentService _reagents;
    public ReagentsController(ReagentService reagents) => _reagents = reagents;

    [HttpGet("reagents/lots")] [OperationRight(nameof(ApplicationOperations.ReagentConsumptionRead))] public async Task<IActionResult> List([FromQuery] string? analyzerId, [FromQuery] bool? isActive) => Ok(await _reagents.ListAsync(analyzerId, isActive));
    [HttpGet("reagents/lots/{id}")] [OperationRight(nameof(ApplicationOperations.ReagentConsumptionRead))] public async Task<IActionResult> Get(string id) => Ok(await _reagents.GetAsync(id));
    [HttpPost("reagents/lots")] [OperationRight(nameof(ApplicationOperations.ReagentLotCreate))] public async Task<IActionResult> Create([FromBody] ReagentLotRequest req) => StatusCode(201, await _reagents.CreateAsync(req));
    [HttpPut("reagents/lots/{id}")] [OperationRight(nameof(ApplicationOperations.ReagentLotUpdate))] public async Task<IActionResult> Update(string id, [FromBody] ReagentLotRequest req) => Ok(await _reagents.UpdateAsync(id, req));
    [HttpDelete("reagents/lots/{id}")] [OperationRight(nameof(ApplicationOperations.ReagentLotDelete))] public async Task<IActionResult> Delete(string id) { await _reagents.DeleteAsync(id); return NoContent(); }
    /// <summary>Списання тест-доз.</summary>
    [HttpPost("reagents/lots/{id}/consume")]
    [OperationRight(nameof(ApplicationOperations.ReagentConsume))]
    public async Task<IActionResult> Consume(string id, [FromBody] ConsumeRequest req)
    {
        var (lot, warning, shortfall) = await _reagents.ConsumeAsync(id, req.Tests);
        var node = System.Text.Json.JsonSerializer.SerializeToNode(lot, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web) { ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles })!.AsObject();
        node["warning"] = warning; node["shortfall"] = shortfall;
        return Ok(node);
    }
    [HttpGet("reagents/consumption")]
    [OperationRight(nameof(ApplicationOperations.ReagentConsumptionRead))]
    public async Task<IActionResult> Consumption([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? lotId, [FromQuery] string? analyzerId, [FromQuery] string? testCode)
        => Ok(await _reagents.ConsumptionReportAsync(from, to, lotId, analyzerId, testCode));
    [HttpGet("reagents/by-result/{orderTestId}")] [OperationRight(nameof(ApplicationOperations.ReagentConsumptionRead))] public async Task<IActionResult> ByResult(string orderTestId) => Ok(await _reagents.ByResultAsync(orderTestId));
    /// <summary>Попередження: мінімум/термін/on-board стабільність.</summary>
    [HttpGet("reagents/alerts")] [OperationRight(nameof(ApplicationOperations.ReagentConsumptionRead))] public async Task<IActionResult> Alerts() => Ok(await _reagents.AlertsAsync());
}

public sealed class ConsumeRequest { public int Tests { get; set; } }

[LabModule(LabModules.Microbiology)]
public sealed class MicrobiologyController : LisControllerBase
{
    private readonly MicrobiologyService _micro;
    public MicrobiologyController(MicrobiologyService micro) => _micro = micro;

    [HttpGet("microbiology/cultures")] [OperationRight(nameof(ApplicationOperations.ResultsRead))] public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] string? search) => Ok(await _micro.ListAsync(status, search));
    [HttpGet("microbiology/cultures/{id}")] [OperationRight(nameof(ApplicationOperations.ResultsRead))] public async Task<IActionResult> Get(string id) => Ok(await _micro.GetAsync(id));
    [HttpPost("microbiology/cultures")] [OperationRight(nameof(ApplicationOperations.CultureCreate))] public async Task<IActionResult> Create([FromBody] CultureRequest req) => StatusCode(201, await _micro.CreateAsync(req));
    [HttpPut("microbiology/cultures/{id}")] public async Task<IActionResult> Update(string id, [FromBody] CultureRequest req) => Ok(await _micro.UpdateAsync(id, req));
    [HttpDelete("microbiology/cultures/{id}")] public async Task<IActionResult> Delete(string id) { await _micro.DeleteAsync(id); return NoContent(); }
    /// <summary>Перехід статусу посіву: PRELIMINARY | ISOLATE | COMPLETE.</summary>
    [HttpPost("microbiology/cultures/{id}/transition")] public async Task<IActionResult> Transition(string id, [FromBody] Models.TransitionRequest req) => Ok(await _micro.TransitionAsync(id, req.Status, req.Comment));
    [HttpPost("microbiology/cultures/{id}/isolates")] public async Task<IActionResult> AddIsolate(string id, [FromBody] IsolateRequest req) => StatusCode(201, await _micro.AddIsolateAsync(id, req));
    [HttpPut("microbiology/isolates/{id}")] public async Task<IActionResult> UpdateIsolate(string id, [FromBody] IsolateRequest req) => Ok(await _micro.UpdateIsolateAsync(id, req));
    [HttpDelete("microbiology/isolates/{id}")] public async Task<IActionResult> DeleteIsolate(string id) { await _micro.DeleteIsolateAsync(id); return NoContent(); }
    /// <summary>Антибіотикограма → S/I/R за EUCAST + фенотипи MRSA/ESBL/CRE/VRE.</summary>
    [HttpPost("microbiology/isolates/{id}/susceptibility")] public async Task<IActionResult> AddSusceptibility(string id, [FromBody] SusceptibilityRequest req) => StatusCode(201, await _micro.AddSusceptibilityAsync(id, req));
    [HttpDelete("microbiology/susceptibility/{id}")] public async Task<IActionResult> DeleteSusceptibility(string id) { await _micro.DeleteSusceptibilityAsync(id); return NoContent(); }
    [HttpGet("microbiology/cultures/{id}/report")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    [Produces("text/html")]
    public async Task<IActionResult> Report(string id) => Content(await _micro.ReportHtmlAsync(id), "text/html; charset=utf-8");
}

public sealed class AnalyticsController : LisControllerBase
{
    private readonly AnalyticsService _analytics;
    private readonly RetentionCleanupService _retention;
    private readonly ITenantContext _tenant;
    public AnalyticsController(AnalyticsService analytics, RetentionCleanupService retention, ITenantContext tenant) { _analytics = analytics; _retention = retention; _tenant = tenant; }

    /// <summary>TAT: медіана/P90 за етапами, профілями, CITO; порушення SLA.</summary>
    [HttpGet("analytics/tat")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Tat([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? profileId, [FromQuery] bool? cito) => Ok(await _analytics.TatAsync(from, to, profileId, cito));

    /// <summary>Нормативи етапів TAT для waterfall дашборду (FR-TAT-006): {"order→collected": 15, ...}, хвилини або null.</summary>
    [HttpGet("analytics/tat/norms")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> TatNorms() => Ok(await _analytics.TatNormsAsync());

    [HttpPut("analytics/tat/norms")]
    [OperationRight(nameof(ApplicationOperations.LabSettingsUpdate))]
    public async Task<IActionResult> SaveTatNorms([FromBody] Dictionary<string, int?> norms) => Ok(await _analytics.SaveTatNormsAsync(norms));

    /// <summary>Статистика патологічних результатів (FR-TND-019): відхилення й критичні за показником, підрозділом, днем; groupBy=test|section|day|method|payer.</summary>
    [HttpGet("analytics/abnormal")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Abnormal([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string groupBy = "test") => Ok(await _analytics.AbnormalStatsAsync(from, to, groupBy));

    /// <summary>Обсяги: groupBy=profile|analyzer|employee|day|test|department.</summary>
    [HttpGet("analytics/volume")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Volume([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string groupBy = "profile") => Ok(await _analytics.VolumeAsync(from, to, groupBy));

    /// <summary>Зведення по філіях/відділеннях організації: замовлення, показники, видані, CITO, виторг (FR-GAP-075).</summary>
    [HttpGet("analytics/branches")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Branches([FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _analytics.BranchesAsync(from, to));

    /// <summary>Експорт XLSX: report=orders|tat|volume|qc.</summary>
    [HttpGet("analytics/export.xlsx")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Export([FromQuery] string report = "orders", [FromQuery] DateTime? from = null, [FromQuery] DateTime? to = null)
        => File(await _analytics.ExportXlsxAsync(report, from, to), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"medlink-{report}-{DateTime.UtcNow:yyyyMMdd}.xlsx");

    [HttpGet("analytics/export.csv")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> ExportCsv([FromQuery] string report = "orders", [FromQuery] DateTime? from = null, [FromQuery] DateTime? to = null)
        => File(await _analytics.ExportCsvAsync(report, from, to), "text/csv; charset=utf-8", $"medlink-{report}-{DateTime.UtcNow:yyyyMMdd}.csv");

    [HttpGet("analytics/export.pdf")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> ExportPdf([FromQuery] string report = "orders", [FromQuery] DateTime? from = null, [FromQuery] DateTime? to = null)
        => File(await _analytics.ExportPdfAsync(report, from, to), "application/pdf", $"medlink-{report}-{DateTime.UtcNow:yyyyMMdd}.pdf");

    [HttpGet("audit")]
    [OperationRight(nameof(ApplicationOperations.ReportsRead))]
    public async Task<IActionResult> Audit([FromQuery] string? entity, [FromQuery] string? entityId, [FromQuery] string? userId, [FromQuery] string? action, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] PagingQuery paging)
        => Ok(await _analytics.AuditAsync(entity, entityId, userId, action, from, to, paging));

    /// <summary>Негайне очищення журналів за політикою зберігання (LAB_ADMIN).</summary>
    [HttpPost("maintenance/retention/run")]
    [OperationRight(nameof(ApplicationOperations.LogsRetentionRun))]
    public async Task<IActionResult> RunRetention() { var (m, l) = await _retention.RunForTenantAsync(TenantIds.Require(_tenant.TenantId)); return Ok(new { deletedMessages = m, deletedLogs = l }); }
}

public sealed class SettingsController : LisControllerBase
{
    private readonly SettingsService _settings;
    private readonly DictionaryService _dict;
    public SettingsController(SettingsService settings, DictionaryService dict) { _settings = settings; _dict = dict; }

    /// <summary>Реквізити лабораторії, принтер етикеток (TCP/RAW 9100), шаблони бланків. Читання без окремого права: контекст кожного профілю бере звідси принтер, бланки й модулі.</summary>
    [HttpGet("settings/lab")] public async Task<IActionResult> Lab() => Ok(await _settings.GetAsync());
    [HttpPut("settings/lab")] [OperationRight(nameof(ApplicationOperations.LabSettingsUpdate))] public async Task<IActionResult> UpdateLab([FromBody] LabSettingsRequest req) => Ok(await _settings.UpdateAsync(req));
    [HttpGet("settings/lab/profiles")] [OperationRight(nameof(ApplicationOperations.ClinicProfilesRead))] [OperationRight(nameof(ApplicationOperations.LabSettingsRead))] public IActionResult Profiles() => Ok(SettingsService.Profiles());
    [HttpPost("settings/lab/profiles/{code}/apply")] [OperationRight(nameof(ApplicationOperations.ClinicProfileApply))] public async Task<IActionResult> ApplyProfile(string code) => Ok(await _settings.ApplyProfileAsync(code));

    /// <summary>Користувачі = org_employee (CRUD, LAB_ADMIN).</summary>
    [HttpGet("settings/users")] [OperationRight(nameof(ApplicationOperations.EmployeeSave))] public async Task<IActionResult> Users([FromQuery] string? search, [FromQuery] bool? isActive, [FromQuery] PagingQuery paging) => Ok(await _dict.ListAsync("employees", search, isActive, paging));
    [HttpGet("settings/users/{id}")] [OperationRight(nameof(ApplicationOperations.EmployeeSave))] public async Task<IActionResult> User(string id) => Ok(await _dict.GetAsync("employees", id));
    [HttpPost("settings/users")] public async Task<IActionResult> CreateUser([FromBody] System.Text.Json.JsonElement body) => StatusCode(201, await _dict.CreateAsync("employees", body));
    [HttpPut("settings/users/{id}")] public async Task<IActionResult> UpdateUser(string id, [FromBody] System.Text.Json.JsonElement body) => Ok(await _dict.UpdateAsync("employees", id, body));
    [HttpDelete("settings/users/{id}")] [OperationRight(nameof(ApplicationOperations.DictionaryEntryDelete))] public async Task<IActionResult> DeleteUser(string id) => Ok(await _dict.DeleteAsync("employees", id));

    [HttpGet("settings/numerators")] [OperationRight(nameof(ApplicationOperations.LabSettingsRead))] [OperationRight(nameof(ApplicationOperations.NumeratorUpdate))] public async Task<IActionResult> Numerators() => Ok(await _settings.NumeratorsAsync());
    [HttpPut("settings/numerators/{code}")] [OperationRight(nameof(ApplicationOperations.NumeratorUpdate))] public async Task<IActionResult> UpdateNumerator(string code, [FromBody] NumeratorRequest req) => Ok(await _settings.UpdateNumeratorAsync(code, req));
    [HttpGet("settings/counters")] public async Task<IActionResult> Counters() => Ok(await _settings.CountersAsync());
}

public sealed class PortalLinksController : LisControllerBase
{
    private readonly PatientService _patients;
    private readonly IConfiguration _config;
    public PortalLinksController(PatientService patients, IConfiguration config) { _patients = patients; _config = config; }

    [HttpGet("portal-links/{patientId}")]
    [OperationRight(nameof(ApplicationOperations.PortalLinkIssue))]
    public async Task<IActionResult> Link(string patientId)
    {
        await _patients.LoadAsync(patientId);
        var token = PortalAccess.CreateToken(_config, patientId, DateTime.UtcNow);
        var path = $"/portal/{patientId}/orders?{PortalAccess.QueryParam}={Uri.EscapeDataString(token)}";
        return Ok(new { patientId, access = token, expiresAt = PortalAccess.ExpiresAt(token), path, url = (_config["Lab:PublicBaseUrl"] ?? "").TrimEnd('/') + path });
    }
}

/// <summary>Кабінет пацієнта: лише відкриті (released) результати, прогрес виконання, тренди, PDF.</summary>
[Microsoft.AspNetCore.Authorization.AllowAnonymous]
[ServiceFilter(typeof(PortalAccessFilter))]
public sealed class PortalController : LisControllerBase
{
    private readonly LisDbContext _db;
    private readonly OrderService _orders;
    private readonly PatientService _patients;
    private readonly ReportService _reports;
    public PortalController(LisDbContext db, OrderService orders, PatientService patients, ReportService reports) { _db = db; _orders = orders; _patients = patients; _reports = reports; }

    private const int DefaultEnvelopeLimit = 100, MaxLimit = 500;

    /// <summary>Шлях до PDF бланка (від кореня API) з кодом доступу з поточного запиту; без коду (співробітник) — без параметра access.</summary>
    private string ReportUrl(string patientId, string orderId)
    {
        var path = Request.Path.Value ?? "";
        var i = path.IndexOf("/portal/", StringComparison.OrdinalIgnoreCase);
        var url = Request.PathBase + (i < 0 ? "" : path[..i]) + $"/portal/{patientId}/orders/{orderId}/report.pdf";
        var token = PortalAccess.FromRequest(Request);
        return string.IsNullOrWhiteSpace(token) ? url : url + "?" + PortalAccess.QueryParam + "=" + Uri.EscapeDataString(token.Trim());
    }

    /// <summary>
    /// Список замовлень пацієнта. За замовчуванням — масив у старому форматі. Параметри (всі необов'язкові): updatedSince (ISO, суворо пізніше statusChangedAt),
    /// status (список через кому: stage або status), from/to (дата замовлення), limit, cursor. ?envelope=1 — обгортка {items, nextCursor, hasMore, serverTime}.
    /// </summary>
    [HttpGet("portal/{patientId}/orders")]
    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    public async Task<IActionResult> Orders(string patientId, [FromQuery] DateTime? updatedSince = null, [FromQuery] string? status = null, [FromQuery] DateTime? from = null, [FromQuery] DateTime? to = null,
        [FromQuery] int? limit = null, [FromQuery] string? cursor = null, [FromQuery] int envelope = 0)
    {
        var requestedPid = patientId;
        patientId = await PatientMergeService.ResolveAsync(_db, patientId);
        await _patients.LoadAsync(patientId);
        var wanted = (status ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.ToUpperInvariant()).ToHashSet();
        var q = _orders.HeaderQuery().Where(o => o.PatientId == patientId && !o.IsAnonymous);
        if (!wanted.Contains(PatientPortalStages.Cancelled)) q = q.Where(o => o.Status != OrderStatuses.Cancelled);
        if (from != null) q = q.Where(o => o.OrderDatetime >= from.Value);
        if (to != null) q = q.Where(o => o.OrderDatetime <= to.Value);
        // Без фільтрів за етапом/зміною вибірка обмежується в БД (limit+1): кабінет не вантажить усю історію, коли потрібна перша сторінка
        var take = limit != null ? Math.Clamp(limit.Value, 1, MaxLimit) : envelope == 1 ? DefaultEnvelopeLimit : int.MaxValue;
        var dbPaged = wanted.Count == 0 && updatedSince == null;
        DateTime? cursorAt = null; string? cursorId = null;
        if (cursor != null) { (var cdt0, cursorId) = DecodeCursor(cursor); cursorAt = cdt0; }
        if (dbPaged && cursorAt != null) q = q.Where(o => o.OrderDatetime <= cursorAt.Value);
        var ordered = q.OrderByDescending(o => o.OrderDatetime).ThenByDescending(o => o.Id);
        var orders = dbPaged && cursor == null && take < int.MaxValue ? await ordered.Take(take + 1).ToListAsync() : await ordered.ToListAsync();
        await _orders.LoadChildrenAsync(orders);
        var extras = await PatientPortalProjection.LoadExtrasAsync(_db, orders);
        var rows = orders.Select(o => (Order: o, X: extras[o.Id], Changed: PatientPortalProjection.StatusChangedAt(o, extras[o.Id]))).ToList();
        if (wanted.Count > 0) rows = rows.Where(r => wanted.Contains(PatientPortalProjection.Stage(r.Order)) || wanted.Contains(ProgressiveReleaseService.PortalStatus(r.Order)) || wanted.Contains(r.Order.Status)).ToList();
        if (updatedSince != null)
        {
            var since = updatedSince.Value.Kind == DateTimeKind.Local ? updatedSince.Value.ToUniversalTime() : DateTime.SpecifyKind(updatedSince.Value, DateTimeKind.Utc);
            rows = rows.Where(r => r.Changed > since).ToList();
        }
        var serverTime = DateTime.UtcNow;
        var hasMore = false; string? next = null;
        if (cursor != null)
            rows = rows.Where(r => r.Order.OrderDatetime < cursorAt!.Value || (r.Order.OrderDatetime == cursorAt.Value && string.CompareOrdinal(r.Order.Id, cursorId) < 0)).ToList();
        if (rows.Count > take)
        {
            hasMore = true; rows = rows.Take(take).ToList();
            var last = rows[^1].Order; next = EncodeCursor(last.OrderDatetime, last.Id);
        }
        var ready = await ReadyDatePlanner.LoadContextAsync(_db);
        var items = rows.Select(r => PatientPortalProjection.Project(r.Order, includeTests: false, ready, r.X, ReportUrl(requestedPid, r.Order.Id))).ToList();
        return envelope == 1 ? Ok(new { items, nextCursor = next, hasMore, serverTime }) : Ok(items);
    }

    private static string EncodeCursor(DateTime dt, string id) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(dt.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + id)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    private static (DateTime, string) DecodeCursor(string cursor)
    {
        try
        {
            var b = cursor.Replace('-', '+').Replace('_', '/'); b = b.PadRight(b.Length + (4 - b.Length % 4) % 4, '=');
            var parts = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(b)).Split('|', 2);
            return (new DateTime(long.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc), parts[1]);
        }
        catch (Exception) { throw ValidationException.Field("cursor", "Некоректний курсор сторінки"); }
    }

    /// <summary>Шапка кабінету пацієнта: ПІБ, дата народження, стать (без контактів, ІПН і адреси).</summary>
    [HttpGet("portal/{patientId}/profile")]
    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    public async Task<IActionResult> Profile(string patientId)
    {
        patientId = await PatientMergeService.ResolveAsync(_db, patientId);
        var p = DtoMapper.ToDto(await _patients.LoadAsync(patientId));
        return Ok(new { p.Id, p.LastName, p.FirstName, p.SecondName, p.FullName, p.LastNameLatin, p.FirstNameLatin, p.BirthDate, p.Gender });
    }

    [HttpGet("portal/{patientId}/orders/{id}")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Order(string patientId, string id)
    {
        var requestedPid = patientId;
        patientId = await PatientMergeService.ResolveAsync(_db, patientId);
        var order = await _orders.HeaderQuery().FirstOrDefaultAsync(o => o.Id == id && o.PatientId == patientId && !o.IsAnonymous) ?? throw NotFoundException.For("Замовлення пацієнта", id);
        await _orders.LoadChildrenAsync(new[] { order });
        var extras = await PatientPortalProjection.LoadExtrasAsync(_db, new[] { order });
        return Ok(PatientPortalProjection.Project(order, includeTests: true, await ReadyDatePlanner.LoadContextAsync(_db), extras[order.Id], ReportUrl(requestedPid, order.Id)));
    }

    /// <summary>PDF бланка для пацієнта: доступний після повної видачі; інакше — попередній (лише відкриті тести). ?version=N — збережена копія версії з архіву (final).</summary>
    [HttpGet("portal/{patientId}/orders/{id}/report.pdf")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> ReportPdf(string patientId, string id, [FromQuery] int? version = null)
    {
        patientId = await PatientMergeService.ResolveAsync(_db, patientId);
        var order = await _db.Orders.AsNoTracking().Include(o => o.Tests).FirstOrDefaultAsync(o => o.Id == id && o.PatientId == patientId && !o.IsAnonymous) ?? throw NotFoundException.For("Замовлення пацієнта", id);
        var file = await PortalReportBuilder.BuildAsync(_db, _reports, order, version, Request.Host.Value);
        if (file.Version != null) Response.Headers["X-Report-Version"] = file.Version;
        if (file.Hash != null) Response.Headers["X-MedLink-Content-Hash"] = file.Hash;
        return File(file.Pdf, "application/pdf", file.FileName);
    }

    /// <summary>Однаковий для /trend, /trend/view і /history набір результатів: відкриті пацієнту тести, не відхилені, не анонімні, не конфіденційні (FR-GAP-004).</summary>
    private async Task<List<TrendPointInput>> TrendPointsAsync(string patientId, string testCode)
    {
        var results = await _db.Results.AsNoTracking().Include(r => r.OrderTest).ThenInclude(t => t!.Order).Include(r => r.Analyzer)
            .Where(r => r.OrderTest!.TestCode == testCode && r.OrderTest.Order!.PatientId == patientId && r.OrderTest.ReleasedAt != null && r.OrderTest.Status != OrderTestStatuses.Rejected)
            .Where(r => !r.OrderTest!.Order!.IsAnonymous && !r.OrderTest.Test!.IsConfidential && (r.OrderTest.Profile == null || !r.OrderTest.Profile.IsConfidential))
            .OrderBy(r => r.EnteredAt).ToListAsync();
        var performerIds = results.Select(r => r.PerformerId ?? r.OrderTest?.PerformerId).Where(x => x != null).Cast<string>().Distinct().ToList();
        var performers = performerIds.Count == 0 ? new Dictionary<string, string>() : await _db.Performers.AsNoTracking().Where(p => performerIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name);
        return results.Select(r =>
        {
            var pid = r.PerformerId ?? r.OrderTest?.PerformerId;
            return new TrendPointInput(r.EnteredAt, r.NumericValue, r.StringValue, r.NormLow, r.NormHigh, r.Flag, r.Unit, r.OrderTest?.Order?.OrderNumber,
                r.MethodCode, pid != null && performers.TryGetValue(pid, out var pn) ? pn : null, r.Analyzer?.Code, r.CritLow, r.CritHigh);
        }).ToList();
    }

    [HttpGet("portal/{patientId}/trend/{testCode}")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Trend(string patientId, string testCode)
    {
        patientId = await PatientMergeService.ResolveAsync(_db, patientId);
        await _patients.LoadAsync(patientId);
        var points = await TrendPointsAsync(patientId, testCode);
        return Ok(points.Select(r => new
        {
            at = r.At, value = r.Value, stringValue = r.StringValue, normLow = r.NormLow, normHigh = r.NormHigh, flag = r.Flag, unit = r.Unit, orderNumber = r.OrderNumber, method = r.Method, performer = r.Performer, analyzer = r.Analyzer,
            refLow = PortalTrend.Bounds(r).RefLow, refHigh = PortalTrend.Bounds(r).RefHigh, criticalLow = PortalTrend.Bounds(r).CriticalLow, criticalHigh = PortalTrend.Bounds(r).CriticalHigh
        }));
    }

    /// <summary>
    /// Динаміка показника з правилами відображення (FR-PORT-003…005): режим (графік ≥ 3 точок / порівняння при 2 / без графіка при 1),
    /// текст порівняння, межі норми кожної точки, колір точки за схемою ЛІС.
    /// </summary>
    [HttpGet("portal/{patientId}/trend/{testCode}/view")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> TrendView(string patientId, string testCode)
    {
        patientId = await PatientMergeService.ResolveAsync(_db, patientId);
        await _patients.LoadAsync(patientId);
        return Ok(PortalTrend.Build(testCode, await TrendPointsAsync(patientId, testCode)));
    }

    [HttpGet("portal/{patientId}/history")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> History(string patientId) { patientId = await PatientMergeService.ResolveAsync(_db, patientId); return Ok(await _patients.HistoryAsync(patientId, releasedOnly: true)); }

    [HttpGet("portal/{patientId}/notifications")]
    public async Task<IActionResult> Notifications(string patientId)
    {
        patientId = await PatientMergeService.ResolveAsync(_db, patientId);
        await _patients.LoadAsync(patientId);
        var rows = await _db.Notifications.AsNoTracking()
            .Where(n => n.PatientId == patientId && n.RecipientType == Services.Notifications.NotifyRecipients.Patient && n.Status == Services.Notifications.NotifyStatuses.Sent)
            .OrderByDescending(n => n.SentAt).Take(100).ToListAsync();
        return Ok(rows.Select(n => new
        {
            n.Id, n.OrderId, n.RecipientType, n.Channel, channelLabel = Services.Notifications.NotifyChannels.Label(n.Channel),
            title = Services.Notifications.NotifyTemplates.Label(n.TemplateCode), n.SentAt
        }));
    }

    /// <summary>Месенджери (Telegram, Viber), які пацієнт може підключити для сповіщень: стан прив'язки і посилання на бота.</summary>
    [HttpGet("portal/{patientId}/messengers")]
    public async Task<IActionResult> Messengers(string patientId, [FromServices] Services.Notifications.MessengerLinkService links)
    {
        patientId = await PatientMergeService.ResolveAsync(_db, patientId);
        await _patients.LoadAsync(patientId);
        return Ok(await links.ListAsync(patientId));
    }

    [HttpDelete("portal/{patientId}/messengers/{channel}")]
    public async Task<IActionResult> MessengerUnlink(string patientId, string channel, [FromServices] Services.Notifications.MessengerLinkService links)
    {
        patientId = await PatientMergeService.ResolveAsync(_db, patientId);
        await _patients.LoadAsync(patientId);
        return Ok(await links.UnlinkAsync(patientId, channel));
    }
}

public sealed class ImportController : LisControllerBase
{
    private readonly ImportService _import;
    public ImportController(ImportService import) => _import = import;

    /// <summary>Імпорт результатів із CSV/XLSX/XML (multipart "file"), ?dryRun=true → попередній перегляд.</summary>
    [HttpPost("import/results")]
    [OperationRight(nameof(ApplicationOperations.ResultsImport))]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(20_000_000)]
    public async Task<IActionResult> Results(IFormFile file, [FromQuery] bool dryRun = true, [FromQuery] string? analyzerId = null)
    {
        if (file == null || file.Length == 0) throw new ValidationException("Файл не передано (поле form-data «file»)");
        await using var s = file.OpenReadStream();
        return Ok(await _import.ImportAsync(s, file.FileName, dryRun, analyzerId));
    }
}
