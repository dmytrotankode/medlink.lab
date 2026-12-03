// FR-PERF-026 (потік K4): агрегати «Показників лабораторії» в SQL дають ті самі числа, що й попереднє групування в пам'яті.
// Тест читає ті самі рядки «показник ↔ результат», що читав старий код, групує їх у пам'яті за старими правилами
// і порівнює з новими SQL-агрегатами: по замовленню, по приладу×годині, по показнику×причині ручної верифікації.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services.Bi;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class KpiSqlAggregatesTests
{
    private readonly LisApiFactory _f;
    public KpiSqlAggregatesTests(LisApiFactory f) => _f = f;

    [Fact, Trait("TZ", "FR-PERF-026")]
    public async Task Kpi_sql_aggregates_equal_the_previous_in_memory_grouping_of_the_same_rows()
    {
        // свіжі дані: результати з приладом і без, автоматична й ручна верифікація, показник без результату
        var a = await ReceivedOrder(_f, new[] { "GLU", "CREAT" });
        await Enter(_f, DemoDataSeeder.Technician, a, "GLU", 5.2);
        var b = await ReceivedOrder(_f, new[] { "GLU" }, cito: true);
        await Enter(_f, DemoDataSeeder.Technician, b, "GLU", 25.0);

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        using var tenant = TestTenantScope.Enter(db, _f.TenantId);
        var ids = await db.Orders.AsNoTracking().Select(o => o.Id).ToListAsync();
        Assert.Contains(a.OrderId, ids);

        // попередній спосіб: кожен показник — рядком у пам'ять, групування тут
        var rows = await (from t in db.OrderTests.AsNoTracking()
                          where ids.Contains(t.OrderId)
                          join r in db.Results.AsNoTracking() on t.Id equals r.OrderTestId into rj
                          from r in rj.DefaultIfEmpty()
                          select new
                          {
                              t.OrderId, t.TestCode, t.RerunCount, HasResult = r != null,
                              EnteredAt = r != null ? (DateTime?)r.EnteredAt : null, VerifiedAt = r != null ? r.VerifiedAt : null,
                              AnalyzerId = r != null ? r.AnalyzerId : null, BlockReason = r != null ? r.AutoVerifyBlockReason : null, IsAuto = r != null && r.IsAutoVerified
                          }).ToListAsync();
        var withResult = rows.Where(r => r.HasResult).ToList();
        Assert.True(withResult.Count >= 2);
        var oldOrders = rows.GroupBy(t => t.OrderId).Select(g => $"{g.Key}|{g.Count()}|{g.Max(x => x.EnteredAt):O}|{g.Max(x => x.VerifiedAt):O}").OrderBy(x => x, StringComparer.Ordinal).ToList();
        var oldHours = withResult.GroupBy(r => new { r.AnalyzerId, r.EnteredAt!.Value.Date, r.EnteredAt.Value.Hour })
            .Select(g => $"{g.Key.AnalyzerId}|{g.Key.Date:O}|{g.Key.Hour}|{g.Count()}|{g.Count(r => r.VerifiedAt != null || r.IsAuto)}|{g.Count(r => r.IsAuto)}").OrderBy(x => x, StringComparer.Ordinal).ToList();
        var oldTests = withResult.GroupBy(r => new { r.TestCode, Reason = r.BlockReason })
            .Select(g => $"{g.Key.TestCode}|{g.Key.Reason}|{g.Count()}|{g.Sum(r => r.RerunCount)}|{g.Count(r => (r.VerifiedAt != null || r.IsAuto) && !r.IsAuto)}").OrderBy(x => x, StringComparer.Ordinal).ToList();

        // новий спосіб: агрегати в SQL (клітинки «замовлення × прилад × година» і показник × причина), зведення клітинок — як у сервісі
        var kpi = new LabKpiService(db, null!, null!, null!);
        var cells = await kpi.OrderAnalyzerHourQuery(ids).ToListAsync();
        Assert.True(cells.Count <= rows.Count);
        var newOrders = cells.GroupBy(x => x.OrderId).Select(g => $"{g.Key}|{g.Sum(x => x.Tests)}|{g.Max(x => x.ResultedAt):O}|{g.Max(x => x.VerifiedAt):O}").OrderBy(x => x, StringComparer.Ordinal).ToList();
        var newHours = cells.Where(x => x.Results > 0).GroupBy(x => new { x.AnalyzerId, Date = x.Date!.Value, Hour = x.Hour!.Value })
            .Select(g => $"{g.Key.AnalyzerId}|{g.Key.Date:O}|{g.Key.Hour}|{g.Sum(x => x.Results)}|{g.Sum(x => x.Verified)}|{g.Sum(x => x.Auto)}").OrderBy(x => x, StringComparer.Ordinal).ToList();
        var newTests = (await kpi.ResultsByTestQuery(ids).ToListAsync()).Select(x => $"{x.TestCode}|{x.Reason}|{x.Results}|{x.Reruns}|{x.Manual}").OrderBy(x => x, StringComparer.Ordinal).ToList();

        Assert.Equal(oldOrders, newOrders);
        Assert.Equal(oldHours, newHours);
        Assert.Equal(oldTests, newTests);
    }
}
