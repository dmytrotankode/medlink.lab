// Моніторинг інсталяції (FR-GAP-074) і стан резервного копіювання (FR-GAP-073): зведення, сповіщення адміністратору, ручна перевірка.
// Метрики Prometheus — окремий маршрут /metrics (Program.cs, токен Monitoring:MetricsToken).
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class MonitoringController : LisControllerBase
{
    private readonly MonitoringService _svc;
    public MonitoringController(MonitoringService svc) => _svc = svc;

    /// <summary>Зведення: шлюз (коннектори/аналізатори), резервні копії, відкриті сповіщення за видом, пороги.</summary>
    [HttpGet("monitoring/status")]
    [OperationRight(nameof(ApplicationOperations.MonitoringRead))]
    public async Task<IActionResult> Status() => Ok(await _svc.StatusAsync());

    /// <summary>Сповіщення адміністратору; open=true — лише відкриті.</summary>
    [HttpGet("monitoring/alerts")]
    [OperationRight(nameof(ApplicationOperations.MonitoringRead))]
    public async Task<IActionResult> Alerts([FromQuery] bool open = false) => Ok(await _svc.AlertsAsync(open));

    /// <summary>Позначити сповіщення як побачене (закривається воно лише тоді, коли зникає умова).</summary>
    [HttpPost("monitoring/alerts/{id}/ack")]
    [OperationRight(nameof(ApplicationOperations.MonitoringManage))]
    public async Task<IActionResult> Acknowledge(string id) => Ok(await _svc.AcknowledgeAsync(id));

    /// <summary>Перевірити умови зараз (не чекаючи фонової перевірки).</summary>
    [HttpPost("monitoring/check")]
    [OperationRight(nameof(ApplicationOperations.MonitoringManage))]
    public async Task<IActionResult> Check() => Ok(await _svc.EvaluateAsync(HttpContext.RequestAborted));
}
