// Аналіз зайнятості обладнання й інших ресурсів (FR-UTL-001…010, ТЗ розд. 39.1): завантаженість приладів, навантаження персоналу,
// пункти забору й черга, прогноз реагентів, теплові карти, рекомендації. Лише читання наявних даних; експорт CSV/XLSX (format=csv|xlsx|…) —
// за правом UtilizationExport. Параметри (from, to, dayStart, dayEnd, capacity, minutesPerAction, shiftHours, lowPct, highPct, peakFactor,
// dayFrom, eveningFrom, nightFrom, windowDays, horizonDays) — необов'язкові; докладно в docs/API_CONTRACT.md.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class UtilizationController : LisControllerBase
{
    private readonly UtilizationService _svc;
    private readonly IRolePolicy _policy;
    public UtilizationController(UtilizationService svc, IRolePolicy policy) { _svc = svc; _policy = policy; }

    /// <summary>Таблиця у форматі запиту: json (типово) | csv | xlsx | pdf. CSV захищено від формул (=, +, -, @ на початку клітинки).</summary>
    private IActionResult TableResult(ReportTable table, string? format, string fileName)
    {
        switch ((format ?? "json").Trim().ToLowerInvariant())
        {
            case "csv":
                var sb = new System.Text.StringBuilder();
                sb.Append(string.Join(",", table.Columns.Select(c => Csv(c.Label)))).Append("\r\n");
                foreach (var r in table.Rows)
                    sb.Append(string.Join(",", table.Columns.Select(c => Csv(Convert.ToString(r.GetValueOrDefault(c.Key), System.Globalization.CultureInfo.InvariantCulture))))).Append("\r\n");
                return File(new System.Text.UTF8Encoding(true).GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv; charset=utf-8", fileName + ".csv");
            case "xlsx": return File(WorkReportsService.Xlsx(table), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName + ".xlsx");
            case "pdf": return File(WorkReportsService.Pdf(table), "application/pdf", fileName + ".pdf");
            default: return Ok(table);
        }
    }

    private static string Csv(string? v)
    {
        v ??= "";
        if (v.Length > 0 && "=+-@\t\r".Contains(v[0])) v = "'" + v;
        return "\"" + v.Replace("\"", "\"\"") + "\"";
    }

    private bool Export(string? format)
    {
        var f = (format ?? "json").Trim().ToLowerInvariant();
        if (f == "json") return false;
        _policy.Require(nameof(ApplicationOperations.UtilizationExport));
        return true;
    }

    /// <summary>Завантаженість приладів: показників і годин роботи, відсоток від потужності, простої, ТО, lockout ВКЯ, доступність, пікові години.</summary>
    [HttpGet("utilization/equipment")]
    [OperationRight(nameof(ApplicationOperations.UtilizationRead))]
    public async Task<IActionResult> Equipment([FromQuery] UtilizationFilter f, [FromQuery] string format = "json")
    {
        var export = Export(format);
        var r = await _svc.EquipmentAsync(f);
        return export ? TableResult(UtilizationTables.Equipment(r), format, "utilization-equipment") : Ok(r);
    }

    /// <summary>Навантаження персоналу за змінами й ролями: кількість дій, оцінені хвилини за нормою на дію, відсоток зайнятості.</summary>
    [HttpGet("utilization/staff")]
    [OperationRight(nameof(ApplicationOperations.UtilizationRead))]
    public async Task<IActionResult> Staff([FromQuery] UtilizationFilter f, [FromQuery] string format = "json")
    {
        var export = Export(format);
        var r = await _svc.StaffAsync(f);
        return export ? TableResult(UtilizationTables.Staff(r), format, "utilization-staff") : Ok(r);
    }

    /// <summary>Пункти забору (навантаження за годинами) і електронна черга (талони, очікування, порушення SLA).</summary>
    [HttpGet("utilization/collection-points")]
    [OperationRight(nameof(ApplicationOperations.UtilizationRead))]
    public async Task<IActionResult> CollectionPoints([FromQuery] UtilizationFilter f, [FromQuery] string format = "json")
    {
        var export = Export(format);
        var r = await _svc.PointsAsync(f);
        return export ? TableResult(UtilizationTables.Points(r), format, "utilization-collection-points") : Ok(r);
    }

    /// <summary>Прогноз потреби в реагентах: темп витрати, залишки лотів і норм витрати складу, дата вичерпання, рекомендована заявка.</summary>
    [HttpGet("utilization/forecast/reagents")]
    [OperationRight(nameof(ApplicationOperations.UtilizationRead))]
    public async Task<IActionResult> ReagentForecast([FromQuery] UtilizationFilter f, [FromQuery] string format = "json")
    {
        var export = Export(format);
        var r = await _svc.ReagentForecastAsync(f);
        return export ? TableResult(UtilizationTables.Reagents(r), format, "utilization-reagents") : Ok(r);
    }

    /// <summary>Рекомендації щодо розкладу змін і графіків ТО (пікові години, простої, ТО у пік, lockout, SLA черги, реагенти).</summary>
    [HttpGet("utilization/recommendations")]
    [OperationRight(nameof(ApplicationOperations.UtilizationRead))]
    public async Task<IActionResult> Recommendations([FromQuery] UtilizationFilter f, [FromQuery] string format = "json")
    {
        var export = Export(format);
        var r = await _svc.RecommendationsAsync(f);
        return export ? TableResult(UtilizationTables.Recommendations(r), format, "utilization-recommendations") : Ok(r);
    }

    /// <summary>Теплова карта «година × ресурс»: kind=equipment|staff|collection-points|queue.</summary>
    [HttpGet("utilization/heatmap")]
    [OperationRight(nameof(ApplicationOperations.UtilizationRead))]
    public async Task<IActionResult> Heatmap([FromQuery] UtilizationFilter f, [FromQuery] string format = "json")
    {
        var export = Export(format);
        var r = await _svc.HeatmapAsync(f);
        return export ? TableResult(UtilizationTables.Heatmap(r), format, "utilization-heatmap-" + r.Kind) : Ok(r);
    }
}
