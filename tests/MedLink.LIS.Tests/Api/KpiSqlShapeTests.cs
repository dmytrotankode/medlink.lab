// FR-PERF-026 (потік K4): «Показники лабораторії» рахують показники замовлень агрегатами в SQL, а не читають кожен показник
// періоду в пам'ять (≈120 тис. рядків за місяць на даних ХОКЛ). Тест фіксує форму SQL (Npgsql, без підключення до БД):
// один GROUP BY, умовні лічильники — FILTER, без корельованих агрегатних підзапитів.
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Services.Bi;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

public class KpiSqlShapeTests
{
    private static readonly Regex CorrelatedAggregate = new(@"\(\s*SELECT\s+(count|COALESCE\(sum|sum|max|min)\b", RegexOptions.IgnoreCase);
    private static readonly List<string> Ids = new() { "00000000-0000-4000-8000-000000000001", "00000000-0000-4000-8000-000000000002" };

    private static string Sql(Func<LabKpiService, IQueryable> build)
    {
        using var db = TestDatabase.Context("Host=localhost;Database=none;Username=none;Password=none");
        using var _ = db.Tenant.RunAs("0c0f1a00-0000-4000-8000-0000000000c1");
        var sql = build(new LabKpiService(db, null!, null!, null!)).ToQueryString();
        var dump = Environment.GetEnvironmentVariable("K2_SQL_DUMP_DIR");
        if (!string.IsNullOrEmpty(dump)) File.AppendAllText(Path.Combine(dump, "k4_kpi_sql.txt"), "=== " + sql.Length + "\n" + sql + "\n\n");
        return sql;
    }

    private static void AssertAggregatedInSql(string sql)
    {
        Assert.DoesNotMatch(CorrelatedAggregate, sql);
        Assert.Single(Regex.Matches(sql, @"\bGROUP BY\b"));
    }

    [Fact, Trait("TZ", "FR-PERF-026")]
    public void Kpi_order_rows_and_analyzer_hours_come_from_one_aggregate_in_sql()
    {
        var sql = Sql(s => s.OrderAnalyzerHourQuery(Ids));
        AssertAggregatedInSql(sql);
        Assert.Contains("FILTER (WHERE", sql);
    }

    [Fact, Trait("TZ", "FR-PERF-026")]
    public void Kpi_results_are_counted_per_test_and_block_reason_in_sql() => AssertAggregatedInSql(Sql(s => s.ResultsByTestQuery(Ids)));
}
