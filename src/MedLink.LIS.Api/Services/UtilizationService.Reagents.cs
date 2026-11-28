// Аналіз зайнятості: прогноз потреби в реагентах (FR-UTL-004) — темп витрати за списаннями лотів (запасний варіант — за кількістю результатів
// приладу й нормою витрати лоту), залишки наявних лотів і норм витрати складу, дата вичерпання, рекомендований обсяг заявки, втрати через строк придатності.
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ReagentRow
{
    public string? AnalyzerId { get; set; }
    public string? AnalyzerName { get; set; }
    public string ReagentName { get; set; } = "";
    public string? TestCode { get; set; }
    public int Lots { get; set; }
    public int Remaining { get; set; }
    public int Initial { get; set; }
    public int Minimum { get; set; }
    public bool BelowMinimum { get; set; }
    /// <summary>Темп витрати, одиниць на добу (за списаннями у вікні або — запасний варіант — за кількістю результатів).</summary>
    public double DailyRate { get; set; }
    /// <summary>CONSUMPTION | RESULTS | NONE.</summary>
    public string RateSource { get; set; } = "NONE";
    public double? DaysLeft { get; set; }
    public DateTime? RunOutDate { get; set; }
    public DateTime EarliestExpiry { get; set; }
    public int ExpiredUnits { get; set; }
    /// <summary>Одиниць, які не встигнуть використати до кінця терміну придатності за поточного темпу.</summary>
    public int WasteUnits { get; set; }
    public int SuggestedOrder { get; set; }
    /// <summary>OK | WARNING | CRITICAL.</summary>
    public string Severity { get; set; } = "OK";
}

public sealed class StockForecastRow
{
    public string ItemId { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    public double Balance { get; set; }
    public double DailyRate { get; set; }
    public double? DaysLeft { get; set; }
    public double SuggestedOrder { get; set; }
    public string Severity { get; set; } = "OK";
}

public sealed class ReagentForecastResult
{
    public UtilParams Parameters { get; set; } = null!;
    public int WindowDays { get; set; }
    public int HorizonDays { get; set; }
    public List<ReagentRow> Lots { get; set; } = new();
    public List<StockForecastRow> StockItems { get; set; } = new();
    public Dictionary<string, object?> Totals { get; set; } = new();
}

public sealed partial class UtilizationService
{
    public async Task<ReagentForecastResult> ReagentForecastAsync(UtilizationFilter f, UtilParams? resolved = null)
    {
        var p = resolved ?? await ResolveAsync(f);
        var now = DateTime.UtcNow;
        var windowFrom = now.AddDays(-p.WindowDays);
        var lots = await _db.ReagentLots.AsNoTracking().Where(l => l.IsActive).ToListAsync();
        var analyzers = await _db.Analyzers.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Name);
        var lotIds = lots.Select(l => l.Id).ToList();
        var consumed = (await _db.ReagentConsumptions.AsNoTracking().Where(c => lotIds.Contains(c.LotId) && c.At >= windowFrom).Select(c => new { c.LotId, c.Units }).ToListAsync())
            .GroupBy(c => c.LotId).ToDictionary(g => g.Key, g => g.Sum(c => c.Units));
        // запасний темп: кількість результатів приладу (і показника) × норма витрати лоту, якщо списань у вікні немає
        var resultCounts = await _db.Results.AsNoTracking().Where(r => r.AnalyzerId != null && r.AnnulledAt == null && (r.MeasuredAt ?? r.EnteredAt) >= windowFrom)
            .Select(r => new { r.AnalyzerId, Code = r.OrderTest != null ? r.OrderTest.TestCode : null }).ToListAsync();
        var perAnalyzer = resultCounts.GroupBy(r => r.AnalyzerId!).ToDictionary(g => g.Key, g => g.Count());
        var perAnalyzerTest = resultCounts.Where(r => r.Code != null).GroupBy(r => (r.AnalyzerId!, r.Code!)).ToDictionary(g => g.Key, g => g.Count());

        var rows = new List<ReagentRow>();
        foreach (var g in lots.GroupBy(l => (l.AnalyzerId ?? "", l.ReagentItemId ?? l.ReagentName, l.TestCode ?? "")))
        {
            var list = g.OrderBy(l => l.ExpiryDate).ToList();
            var any = list[0];
            var rateConsumed = list.Sum(l => (double)consumed.GetValueOrDefault(l.Id)) / p.WindowDays;
            double rateFallback = 0;
            if (rateConsumed <= 0 && any.AnalyzerId != null)
            {
                var n = any.TestCode != null ? perAnalyzerTest.GetValueOrDefault((any.AnalyzerId, any.TestCode)) : perAnalyzer.GetValueOrDefault(any.AnalyzerId);
                rateFallback = n * Math.Max(1, any.UnitsPerTest) / (double)p.WindowDays;
            }
            var rate = rateConsumed > 0 ? rateConsumed : rateFallback;
            var usable = list.Where(l => l.ExpiryDate >= now).ToList();
            var remaining = usable.Sum(l => l.TestsRemaining);
            // FEFO: скільки одиниць кожного лота встигнуть витратити до закінчення терміну придатності
            double usedBefore = 0, waste = 0;
            foreach (var l in usable)
            {
                var capacityToExpiry = rate * Math.Max(0, (l.ExpiryDate - now).TotalDays);
                var use = Math.Min(l.TestsRemaining, Math.Max(0, capacityToExpiry - usedBefore));
                waste += l.TestsRemaining - use; usedBefore += use;
            }
            double? daysLeft = rate <= 0 ? null : R1(remaining / rate);
            var minimum = list.Sum(l => l.MinimumTests);
            rows.Add(new ReagentRow
            {
                AnalyzerId = any.AnalyzerId, AnalyzerName = any.AnalyzerId == null ? null : analyzers.GetValueOrDefault(any.AnalyzerId), ReagentName = any.ReagentName, TestCode = any.TestCode, Lots = list.Count,
                Remaining = remaining, Initial = list.Sum(l => l.TestsInitial), Minimum = minimum, BelowMinimum = remaining < minimum, DailyRate = R1(rate),
                RateSource = rateConsumed > 0 ? "CONSUMPTION" : rateFallback > 0 ? "RESULTS" : "NONE", DaysLeft = daysLeft, RunOutDate = daysLeft == null ? null : now.AddDays(daysLeft.Value).Date,
                EarliestExpiry = list.Min(l => l.ExpiryDate), ExpiredUnits = list.Where(l => l.ExpiryDate < now).Sum(l => l.TestsRemaining), WasteUnits = (int)Math.Round(waste),
                SuggestedOrder = (int)Math.Max(0, Math.Ceiling(rate * p.HorizonDays - (remaining - waste))), Severity = SeverityOf(remaining, daysLeft, p.HorizonDays, rate)
            });
        }
        rows = rows.OrderBy(r => r.Severity == "CRITICAL" ? 0 : r.Severity == "WARNING" ? 1 : 2).ThenBy(r => r.DaysLeft ?? double.MaxValue).ThenBy(r => r.ReagentName).ToList();

        // норми витрати складу (cost norms) × кількість тестів у вікні → потреба в позиціях складу і залишок за рухами
        var norms = await _db.CostNorms.AsNoTracking().ToListAsync();
        var items = await _db.StockItems.AsNoTracking().Where(i => i.IsActive && i.Category == StockCategories.Reagent).ToDictionaryAsync(i => i.Id);
        var testsByCode = resultCounts.Where(r => r.Code != null).GroupBy(r => r.Code!).ToDictionary(g => g.Key, g => g.Count());
        var itemIds = items.Keys.ToList();
        var balances = (await _db.StockMovements.AsNoTracking().Where(m => itemIds.Contains(m.ItemId)).Select(m => new { m.ItemId, m.Qty }).ToListAsync())
            .GroupBy(m => m.ItemId).ToDictionary(g => g.Key, g => g.Sum(m => m.Qty));
        var stock = norms.Where(n => items.ContainsKey(n.ItemId)).GroupBy(n => n.ItemId).Select(g =>
        {
            var item = items[g.Key];
            var rate = g.Sum(n => (double)n.QtyPerTest * testsByCode.GetValueOrDefault(n.TestCode)) / p.WindowDays;
            var balance = (double)balances.GetValueOrDefault(g.Key);
            double? daysLeft = rate <= 0 ? null : R1(balance / rate);
            return new StockForecastRow
            {
                ItemId = item.Id, Code = item.Code, Name = item.Name, Unit = item.Unit, Balance = Math.Round(balance, 2), DailyRate = Math.Round(rate, 2), DaysLeft = daysLeft,
                SuggestedOrder = Math.Max(0, Math.Ceiling(rate * p.HorizonDays - balance)), Severity = SeverityOf(balance, daysLeft, p.HorizonDays, rate)
            };
        }).OrderBy(x => x.DaysLeft ?? double.MaxValue).ThenBy(x => x.Name).ToList();

        return new ReagentForecastResult
        {
            Parameters = p, WindowDays = p.WindowDays, HorizonDays = p.HorizonDays, Lots = rows, StockItems = stock,
            Totals = new() { ["groups"] = rows.Count, ["critical"] = rows.Count(r => r.Severity == "CRITICAL"), ["warning"] = rows.Count(r => r.Severity == "WARNING"), ["stockItems"] = stock.Count, ["wasteUnits"] = rows.Sum(r => r.WasteUnits) }
        };
    }

    private static string SeverityOf(double remaining, double? daysLeft, int horizon, double rate) =>
        remaining <= 0 && rate > 0 ? "CRITICAL" : daysLeft is { } d && d < 7 ? "CRITICAL" : daysLeft is { } d2 && d2 < horizon ? "WARNING" : "OK";
}
