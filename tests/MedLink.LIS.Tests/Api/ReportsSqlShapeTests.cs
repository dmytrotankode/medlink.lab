// Дефект П8 (повторно, 03.12, потік K2b): звіти «Критичні значення» (30 днів — 13 с на стенді), «Навантаження: секції та послуги»
// і «Термінові (CITO)». EF Core 8 не піднімає агрегат з умовою в GROUP BY, якщо умова звертається до колонки, приєднаної через
// навігацію, — і генерує на кожну групу корельований підзапит, що заново виконує весь запит періоду. Тест фіксує форму SQL
// (Npgsql, без підключення до БД): одна агрегація, умовні лічильники — FILTER/CASE, без корельованих підзапитів.
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

public class ReportsSqlShapeTests
{
    private static readonly Regex CorrelatedAggregate = new(@"\(\s*SELECT\s+(count|COALESCE\(sum|sum|max|min)\b", RegexOptions.IgnoreCase);

    private static string Sql(Func<WorkReportsService, WorkFilter, IQueryable> build)
    {
        using var db = TestDatabase.Context("Host=localhost;Database=none;Username=none;Password=none");
        using var _ = db.Tenant.RunAs("0c0f1a00-0000-4000-8000-0000000000c1");
        var svc = new WorkReportsService(db, null!, null!, null!, null!, null!);
        var sql = build(svc, new WorkFilter { From = new DateTime(2026, 11, 3), To = new DateTime(2026, 12, 3, 23, 59, 59) }).ToQueryString();
        var dump = Environment.GetEnvironmentVariable("K2_SQL_DUMP_DIR");
        if (!string.IsNullOrEmpty(dump)) File.AppendAllText(Path.Combine(dump, "k2_report_sql.txt"), "=== " + sql.Length + "\n" + sql + "\n\n");
        return sql;
    }

    private static void AssertSinglePass(string sql)
    {
        Assert.DoesNotMatch(CorrelatedAggregate, sql);
        Assert.Single(Regex.Matches(sql, @"\bGROUP BY\b"));
    }

    [Fact, Trait("TZ", "FR-PERF-024")]
    public void Critical_report_aggregates_flags_in_one_pass_without_correlated_subqueries()
    {
        var sql = Sql((s, f) => s.CriticalQuery(f));
        AssertSinglePass(sql);
        Assert.Contains("FILTER (WHERE", sql);
    }

    [Fact, Trait("TZ", "FR-PERF-024")]
    public void Workload_report_counts_results_and_cito_orders_in_one_pass()
    {
        var sql = Sql((s, f) => s.WorkloadQuery(f));
        AssertSinglePass(sql);
        Assert.Contains("count(DISTINCT", sql);
    }

    [Fact, Trait("TZ", "FR-PERF-024")]
    public void Cito_report_counts_urgent_tests_per_month_in_one_pass() => AssertSinglePass(Sql((s, f) => s.CitoTestsQuery(f)));

    [Fact, Trait("TZ", "FR-PERF-025")]
    public void Departments_report_counts_tests_per_department_in_one_pass_instead_of_three_subqueries_per_order() => AssertSinglePass(Sql((s, f) => s.DepartmentTestsQuery(f)));
}
