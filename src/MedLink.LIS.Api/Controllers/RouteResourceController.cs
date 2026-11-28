// Ресурсна модель послуги (FR-RES) і технологічна карта — маршрут виконання (FR-ROU): ТЗ розд. 40.
// Перегляд — лабораторний персонал; ведення ресурсів і маршрутів — ServiceResourceManage / RouteManage; контроль — RouteControl; експорт журналу подій — RouteAnalyticsExport.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class ServiceResourcesController : LisControllerBase
{
    private readonly ServiceResourceService _svc;
    public ServiceResourcesController(ServiceResourceService svc) => _svc = svc;

    /// <summary>Показники з підсумком вартості ресурсів (onlyConfigured — лише з налаштованими ресурсами).</summary>
    [HttpGet("service-resources")]
    public async Task<IActionResult> List([FromQuery] string? search, [FromQuery] bool onlyConfigured = false) => Ok(await _svc.ListAsync(search, onlyConfigured));

    [HttpGet("service-resources/rates")]
    public async Task<IActionResult> Rates([FromQuery] string? kind) => Ok(await _svc.RatesAsync(kind));

    /// <summary>Створення або зміна ставки за годину (ключ — вид і код).</summary>
    [HttpPut("service-resources/rates")]
    [OperationRight(nameof(ApplicationOperations.ServiceResourceManage))]
    public async Task<IActionResult> SaveRate([FromBody] ResourceRateRequest req) => Ok(await _svc.SaveRateAsync(req));

    [HttpDelete("service-resources/rates/{id}")]
    [OperationRight(nameof(ApplicationOperations.ServiceResourceManage))]
    public async Task<IActionResult> DeleteRate(string id) { await _svc.DeleteRateAsync(id); return NoContent(); }

    /// <summary>Картка ресурсів показника: персонал, обладнання, приміщення, матеріали з норм витрат, собівартість складових.</summary>
    [HttpGet("service-resources/{testCode}")]
    public async Task<IActionResult> Card(string testCode) => Ok(await _svc.CardAsync(testCode));

    /// <summary>Заміна повного набору ресурсів показника.</summary>
    [HttpPut("service-resources/{testCode}")]
    [OperationRight(nameof(ApplicationOperations.ServiceResourceManage))]
    public async Task<IActionResult> Save(string testCode, [FromBody] List<ServiceResourceRequest> resources) => Ok(await _svc.SaveAsync(testCode, resources));

    /// <summary>Перевірка допусків персоналу (FR-GAP-040): з employeeId — чи може співробітник виконувати послугу; без — хто має чинний допуск.</summary>
    [HttpGet("service-resources/{testCode}/competency-check")]
    public async Task<IActionResult> CompetencyCheck(string testCode, [FromQuery] string? employeeId) => Ok(await _svc.CompetencyCheckAsync(testCode, employeeId));
}

public sealed class RouteMapsController : LisControllerBase
{
    private readonly RouteService _routes;
    private readonly RouteControlService _control;
    private readonly RouteAnalyticsService _analytics;

    public RouteMapsController(RouteService routes, RouteControlService control, RouteAnalyticsService analytics) { _routes = routes; _control = control; _analytics = analytics; }

    // ---------------------------------------------------------------- довідник маршрутів

    [HttpGet("route-maps")]
    public async Task<IActionResult> List() => Ok(await _routes.ListAsync());

    [HttpGet("route-maps/options")]
    public async Task<IActionResult> Options() => Ok(await _routes.OptionsAsync());

    [HttpGet("route-maps/{id}")]
    public async Task<IActionResult> Get(string id) => Ok(await _routes.GetAsync(id));

    [HttpPost("route-maps")]
    [OperationRight(nameof(ApplicationOperations.RouteManage))]
    public async Task<IActionResult> Create([FromBody] RouteMapRequest req) => StatusCode(201, await _routes.SaveAsync(null, req));

    [HttpPut("route-maps/{id}")]
    [OperationRight(nameof(ApplicationOperations.RouteManage))]
    public async Task<IActionResult> Update(string id, [FromBody] RouteMapRequest req) => Ok(await _routes.SaveAsync(id, req));

    [HttpDelete("route-maps/{id}")]
    [OperationRight(nameof(ApplicationOperations.RouteManage))]
    public async Task<IActionResult> Delete(string id) { await _routes.DeleteAsync(id); return NoContent(); }

    // ---------------------------------------------------------------- фактичне виконання

    /// <summary>Виконання маршруту пробою: етапи з нормою й фактом, виконавці, прилади, відхилення, реакції, що спрацювали.</summary>
    [HttpGet("route-exec/samples/{barcode}")]
    public async Task<IActionResult> Execution(string barcode) => Ok(await _routes.ExecutionAsync(barcode));

    [HttpPost("route-exec/samples/{barcode}/reactions")]
    [OperationRight(nameof(ApplicationOperations.RouteControl))]
    public async Task<IActionResult> Reaction(string barcode, [FromBody] RouteReactionRequest req) => StatusCode(201, await _control.RecordReactionAsync(barcode, req));

    // ---------------------------------------------------------------- контроль

    /// <summary>Прострочені етапи зараз (реальний час).</summary>
    [HttpGet("route-control/monitor")]
    public async Task<IActionResult> Monitor([FromQuery] string? sectionCode, [FromQuery] string? routeId) => Ok(await _control.MonitorAsync(sectionCode, routeId));

    /// <summary>Позачерговий прохід ескалації (фоновий процес виконує його періодично по кожній організації).</summary>
    [HttpPost("route-control/run")]
    [OperationRight(nameof(ApplicationOperations.RouteControl))]
    public async Task<IActionResult> Run() => Ok(new { changed = await _control.RunEscalationAsync() });

    [HttpGet("route-deviations")]
    public async Task<IActionResult> Deviations([FromQuery] string? status, [FromQuery] string? kind, [FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _control.DeviationsAsync(status, kind, from, to));

    [HttpPut("route-deviations/{id}/reason")]
    [OperationRight(nameof(ApplicationOperations.RouteControl))]
    public async Task<IActionResult> Reason(string id, [FromBody] RouteReasonRequest req) => Ok(await _control.SetReasonAsync(id, req));

    [HttpPost("route-deviations/{id}/resolve")]
    [OperationRight(nameof(ApplicationOperations.RouteControl))]
    public async Task<IActionResult> Resolve(string id, [FromBody] RouteResolveRequest req) => Ok(await _control.ResolveAsync(id, req));

    [HttpPost("route-deviations/{id}/escalate")]
    [OperationRight(nameof(ApplicationOperations.RouteControl))]
    public async Task<IActionResult> Escalate(string id) => Ok(await _control.EscalateAsync(id));

    // ---------------------------------------------------------------- аналіз

    [HttpGet("route-analytics/bottlenecks")]
    public async Task<IActionResult> Bottlenecks([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? routeId, [FromQuery] string? sectionCode)
        => Ok(await _analytics.BottlenecksAsync(from, to, routeId, sectionCode));

    [HttpGet("route-analytics/compare")]
    public async Task<IActionResult> Compare([FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _analytics.CompareAsync(from, to));

    /// <summary>Сценарій «що буде, якщо»: capacityFactor (другий прилад = 2) або extraShiftHours (подовжена зміна) на етапі stageCode.</summary>
    [HttpGet("route-analytics/what-if")]
    public async Task<IActionResult> WhatIf([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? routeId, [FromQuery] string? stageCode,
        [FromQuery] double? capacityFactor, [FromQuery] double? extraShiftHours, [FromQuery] double? baseShiftHours)
        => Ok(await _analytics.WhatIfAsync(from, to, routeId, stageCode, capacityFactor, extraShiftHours, baseShiftHours));

    /// <summary>Журнал подій виконання (case_id, activity, timestamp, resource, …) у CSV для process mining.</summary>
    [HttpGet("route-analytics/events.csv")]
    [OperationRight(nameof(ApplicationOperations.RouteAnalyticsExport))]
    public async Task<IActionResult> EventLog([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? routeId, [FromQuery] string? sectionCode)
        => File(await _analytics.EventLogCsvAsync(from, to, routeId, sectionCode), "text/csv; charset=utf-8", $"route-events-{DateTime.UtcNow:yyyyMMdd-HHmm}.csv");
}
