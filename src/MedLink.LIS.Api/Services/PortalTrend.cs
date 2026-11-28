// Динаміка показника в кабінеті пацієнта (FR-PORT-003…005): правила побудови графіка на боці API,
// щоб кабінет пацієнта, портал лікаря й мобільна верстка показували однакову картину.
//   ≥ 3 точок — графік (mode = CHART); 2 — текстове порівняння «↑ вище попереднього на X %» (COMPARISON); 1 — графік не показується (SINGLE); 0 — NONE.
//   Межі норми — ті, що застосовано до кожної точки (normLow/normHigh результату): коридор може змінюватися в часі (вік, вагітність).
//   Колір точки — схема ЛІС: зелений (у нормі), жовтий (поза нормою), червоний (критичне).
using System.Globalization;
using MedLink.LIS.Core.Clinical;

namespace MedLink.LIS.Api.Services;

public sealed record TrendPointInput(DateTime At, double? Value, string? StringValue, double? NormLow, double? NormHigh, string? Flag, string? Unit, string? OrderNumber, string? Method = null, string? Performer = null, string? Analyzer = null, double? CritLow = null, double? CritHigh = null);

public static class PortalTrend
{
    public const string Chart = "CHART", Comparison = "COMPARISON", Single = "SINGLE", None = "NONE";
    public const int MinChartPoints = 3;

    /// <summary>Колір точки за прапорцем результату: green | yellow | red (як у ЛІС: норма / поза нормою / критичне).</summary>
    public static string Color(string? flag) => ResultFlags.IsCritical(flag) ? "red" : ResultFlags.IsAbnormal(flag) ? "yellow" : "green";

    public static object Build(string testCode, IEnumerable<TrendPointInput> input)
    {
        var points = input.Where(p => p.Value.HasValue).OrderBy(p => p.At).ToList();
        var mode = points.Count >= MinChartPoints ? Chart : points.Count == 2 ? Comparison : points.Count == 1 ? Single : None;
        string? comparison = null;
        double? deltaPercent = null;
        if (points.Count >= 2)
        {
            var prev = points[^2].Value!.Value; var cur = points[^1].Value!.Value;
            if (prev != 0)
            {
                deltaPercent = Math.Round((cur - prev) / Math.Abs(prev) * 100, 1);
                var abs = Math.Abs(deltaPercent.Value).ToString("0.#", CultureInfo.GetCultureInfo("uk-UA"));
                comparison = deltaPercent > 0 ? $"↑ вище попереднього на {abs} %" : deltaPercent < 0 ? $"↓ нижче попереднього на {abs} %" : "= без змін відносно попереднього";
            }
            else comparison = cur > prev ? "↑ вище попереднього" : cur < prev ? "↓ нижче попереднього" : "= без змін відносно попереднього";
        }
        // коридор норми змінювався: межі хоча б двох точок різні
        var corridorChanges = points.Select(p => (p.NormLow, p.NormHigh)).Distinct().Count() > 1;
        return new
        {
            testCode, mode, showChart = mode == Chart, minChartPoints = MinChartPoints, comparison, deltaPercent, corridorChanges,
            unit = points.LastOrDefault()?.Unit,
            points = points.Select(p => new
            {
                at = p.At, value = p.Value, stringValue = p.StringValue, normLow = p.NormLow, normHigh = p.NormHigh, flag = p.Flag, color = Color(p.Flag), unit = p.Unit, orderNumber = p.OrderNumber, method = p.Method, performer = p.Performer, analyzer = p.Analyzer,
                refLow = Bounds(p).RefLow, refHigh = Bounds(p).RefHigh, criticalLow = Bounds(p).CriticalLow, criticalHigh = Bounds(p).CriticalHigh
            })
        };
    }

    /// <summary>Межі точки тренда (refLow/refHigh/criticalLow/criticalHigh); для текстової точки (без числа) — null.</summary>
    public static PortalBoundsValues Bounds(TrendPointInput p) => p.Value == null ? PortalBoundsValues.None : PortalBounds.From(p.NormLow, p.NormHigh, p.CritLow, p.CritHigh);
}
