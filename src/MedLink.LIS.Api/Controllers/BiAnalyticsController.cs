// BI-аналітика лабораторії: дашборд «Показники лабораторії», антибіотикограма закладу, епідмоніторинг кластерів резистентності.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Bi;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class BiAnalyticsController : LisControllerBase
{
    private readonly LabKpiService _kpi;
    public BiAnalyticsController(LabKpiService kpi) => _kpi = kpi;

    /// <summary>Показники лабораторії за період: TAT, CITO, навантаження, брак і повтори, автоверифікація, критичні, структура замовлень, ВКЯ.</summary>
    [HttpGet("analytics/kpi")]
    [OperationRight(nameof(ApplicationOperations.AnalyticsKpiView))]
    public async Task<IActionResult> Kpi([FromQuery] KpiQuery q) => Ok(await _kpi.KpiAsync(q));
}

[LabModule(LabModules.Microbiology)]
public sealed class AntibiogramController : LisControllerBase
{
    private readonly AntibiogramService _svc;
    private readonly EpiSignalService _epi;
    public AntibiogramController(AntibiogramService svc, EpiSignalService epi) { _svc = svc; _epi = epi; }

    /// <summary>Антибіотикограма закладу: n, %S/%I/%R за парою мікроорганізм × антибіотик, перший ізолят від пацієнта, позначка n &lt; minN.</summary>
    [HttpGet("microbiology/antibiogram")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologyAntibiogramView))]
    public async Task<IActionResult> Antibiogram([FromQuery] AntibiogramQuery q) => Ok(await _svc.ComputeAsync(q));

    /// <summary>Ізоляти клітинки антибіотикограми (або всі ізоляти виду, якщо антибіотик не вказано).</summary>
    [HttpGet("microbiology/antibiogram/isolates")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologyAntibiogramView))]
    public async Task<IActionResult> Isolates([FromQuery] AntibiogramQuery q, [FromQuery] string organismCode, [FromQuery] string? antibioticCode) => Ok(await _svc.IsolatesAsync(q, organismCode, antibioticCode));

    /// <summary>Звіт «Антибіотикограма закладу»: format=json|pdf|xlsx.</summary>
    [HttpGet("microbiology/antibiogram/report")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologyAntibiogramView))]
    public async Task<IActionResult> Report([FromQuery] AntibiogramQuery q, [FromQuery] string format = "pdf") =>
        ReportTableResults.Render(this, await _svc.ReportAsync(q), format, $"antibiogram-{DateTime.UtcNow:yyyyMMdd}");

    [HttpGet("microbiology/epi-signals")]
    [OperationRight(nameof(ApplicationOperations.EpiSignalsView))]
    public async Task<IActionResult> Signals([FromQuery] string? status, [FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _epi.ListAsync(status, from, to));

    [HttpGet("microbiology/epi-signals/{id}/isolates")]
    [OperationRight(nameof(ApplicationOperations.EpiSignalsView))]
    public async Task<IActionResult> SignalIsolates(string id) => Ok(await _epi.IsolatesAsync(id));

    [HttpPost("microbiology/epi-signals/{id}/status")]
    [OperationRight(nameof(ApplicationOperations.EpiSignalsManage))]
    public async Task<IActionResult> SetStatus(string id, [FromBody] EpiStatusRequest req) => Ok(await _epi.SetStatusAsync(id, req));

    /// <summary>Повторна перевірка кластерів за останні 90 днів.</summary>
    [HttpPost("microbiology/epi-signals/scan")]
    [OperationRight(nameof(ApplicationOperations.EpiSignalsManage))]
    public async Task<IActionResult> Scan() => Ok(await _epi.ScanAsync());

    [HttpGet("microbiology/epi-rules")]
    [OperationRight(nameof(ApplicationOperations.EpiSignalsView))]
    public async Task<IActionResult> Rules() => Ok(await _epi.RulesAsync());

    [HttpPut("microbiology/epi-rules")]
    [OperationRight(nameof(ApplicationOperations.EpiSignalsManage))]
    public async Task<IActionResult> SaveRules([FromBody] List<EpiRuleRequest> rules) => Ok(await _epi.SaveRulesAsync(rules));
}
