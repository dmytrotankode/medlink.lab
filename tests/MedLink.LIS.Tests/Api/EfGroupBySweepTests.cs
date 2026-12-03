// Потік K3 (03.12.2026): охорона від «пастки EF Core 8» на екранах аналітики, KPI, утилізації, дашборда і звітів.
// EF не піднімає агрегат з умовою в GROUP BY, якщо умова звертається до колонки з навігаційного з'єднання, і генерує на кожну
// групу (або рядок) корельований агрегатний підзапит, що повторно проходить увесь період (на стенді — секунди замість десятих).
// Тест перехоплює SQL, який сервер справді надсилає до PostgreSQL під час кожного запиту, і перевіряє, що жодна команда не містить
// корельованого агрегатного підзапиту. Для розбору SQL зберігається у файл, якщо задано K2_SQL_DUMP_DIR.
using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Text.Json.Nodes;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

/// <summary>Фабрика, що збирає текст кожної виконаної EF-команди (подія CommandExecuted).</summary>
public sealed class SqlCaptureApiFactory : LisApiFactory
{
    public ConcurrentQueue<string> Commands { get; } = new();

    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?>
    {
        ["Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command"] = "Information"
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(s => s.AddSingleton<ILoggerProvider>(new CaptureProvider(Commands)));
    }

    private sealed class CaptureProvider(ConcurrentQueue<string> sink) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => categoryName == "Microsoft.EntityFrameworkCore.Database.Command" ? new CaptureLogger(sink) : NullLogger;
        public void Dispose() { }
        private static readonly ILogger NullLogger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
    }

    private sealed class CaptureLogger(ConcurrentQueue<string> sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (eventId.Name?.EndsWith("CommandExecuted", StringComparison.Ordinal) != true) return;
            if (state is IReadOnlyList<KeyValuePair<string, object?>> kv && kv.FirstOrDefault(p => p.Key == "commandText").Value is string sql) sink.Enqueue(sql);
        }
    }
}

public class EfGroupBySweepTests : IClassFixture<SqlCaptureApiFactory>
{
    private const string Lab = "/api/v1/lab";
    private const string Period = "from=2020-01-01&to=2030-12-31";
    // утилізація й райони обмежують довжину періоду — останні 30 днів
    private static readonly string Month = $"from={DateTime.UtcNow.AddDays(-29):yyyy-MM-dd}&to={DateTime.UtcNow:yyyy-MM-dd}";
    // сторінкові списки: підрахунки для кожного рядка сторінки (LIMIT) — не агрегат періоду, вартість обмежена розміром сторінки
    private const string PagedOrders = "orders?cito=true&pageSize=8&status=NEW,COLLECTED,IN_TRANSIT,RECEIVED,IN_PROGRESS";
    private static readonly Regex CorrelatedAggregate = new(@"\(\s*SELECT\s+(count|COALESCE\(sum|sum|max|min|avg)\b", RegexOptions.IgnoreCase);
    private readonly SqlCaptureApiFactory _f;
    public EfGroupBySweepTests(SqlCaptureApiFactory f) => _f = f;
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static readonly string[] Screens =
    {
        // дашборд і робочий список
        "worklist/summary", $"analytics/tat?from={DateTime.UtcNow:yyyy-MM-dd}&to={DateTime.UtcNow:yyyy-MM-dd}",
        PagedOrders,
        // аналітика і KPI
        "analytics/kpi", $"analytics/kpi?{Period}", $"analytics/kpi/trends?{Period}", $"analytics/tat?{Period}", $"analytics/tat?{Period}&cito=true",
        $"analytics/volume?{Period}&groupBy=profile", $"analytics/volume?{Period}&groupBy=section", $"analytics/abnormal?{Period}&groupBy=test", $"analytics/abnormal?{Period}&groupBy=section",
        $"analytics/branches?{Period}", $"analytics/districts?{Month}", $"work/summary?{Period}",
        // утилізація ресурсів
        $"utilization/equipment?{Month}", $"utilization/staff?{Month}", $"utilization/collection-points?{Month}", $"utilization/forecast/reagents?{Month}",
        $"utilization/recommendations?{Month}", $"utilization/heatmap?{Month}",
        // інша статистика
        $"microbiology/statistics?{Period}", $"pathology/analytics?{Period}", $"route-analytics/bottlenecks?{Period}",
        "nonconformities/summary", "calibrations/summary", "notifications/summary", "pathology/summary"
    };

    private static readonly string[] ManagementReports = { "workload", "departments", "critical", "cito", "rejections", "management", "critical-notify", "quality-finance", "nszu", "moh-volume", "moh-period", "moh-payer" };

    [Fact, Trait("TZ", "FR-PERF-025")]
    public async Task Analytics_kpi_utilization_dashboard_and_report_screens_send_no_correlated_aggregate_subqueries()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        await _f.ReleasedOrderAsync(new { });
        var paths = new List<string>(Screens);
        var catalogue = (await Json(await admin.GetAsync($"{Lab}/reports"))).AsArray().Select(x => S(x!["type"])).Where(t => t != "cumulative");
        paths.AddRange(catalogue.Concat(ManagementReports).Distinct().Select(t => $"reports/{t}?{Period}&status=all"));

        var dump = Environment.GetEnvironmentVariable("K2_SQL_DUMP_DIR");
        var log = new StringBuilder();
        var offenders = new List<string>();
        foreach (var path in paths)
        {
            _f.Commands.Clear();
            var resp = await admin.GetAsync($"{Lab}/{path}");
            var sqls = _f.Commands.ToArray();
            var bad = sqls.Where(s => CorrelatedAggregate.IsMatch(s)).ToList();
            log.AppendLine($"### {path} -> {(int)resp.StatusCode} commands={sqls.Length} correlated={bad.Count}");
            foreach (var s in bad) log.AppendLine("--- correlated\n" + s + "\n");
            if (resp.StatusCode != HttpStatusCode.OK) { log.AppendLine("!!! status " + (int)resp.StatusCode + " " + await resp.Content.ReadAsStringAsync()); offenders.Add($"{path} -> HTTP {(int)resp.StatusCode}"); }
            if (bad.Count > 0 && path != PagedOrders) offenders.Add($"{path} ({bad.Count})");
        }
        if (!string.IsNullOrEmpty(dump)) File.WriteAllText(Path.Combine(dump, "k3_sweep.txt"), log.ToString());
        Assert.True(offenders.Count == 0, "Корельовані агрегатні підзапити або помилки: " + string.Join(", ", offenders));
    }
}
