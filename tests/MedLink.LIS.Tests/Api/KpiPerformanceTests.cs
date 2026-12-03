// Обсяг ХОКЛ (90 діб × 450 замовлень ≈ 40 тис.): час відповіді «Показники лабораторії» і «Динаміка за роками» на PostgreSQL.
// Довгий тест: запускається лише зі змінною середовища LIS_PERF=1 (інакше пропускається).
using System.Diagnostics;
using System.Net.Http;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace MedLink.LIS.Tests.Api;

public sealed class HoklPerfApiFactory : HoklApiFactory
{
    public readonly List<(double Ms, string Sql)> Commands = new();
    public readonly List<string> SeederLog = new();
    private volatile bool _capture;
    public bool Capture { get => _capture; set => _capture = value; }

    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?>
    {
        ["Lab:Hokl:Enabled"] = "true", ["Lab:Hokl:Days"] = "90", ["Lab:Hokl:OrdersPerDay"] = "450", ["Lab:Hokl:KpiYears"] = "3", ["Lab:StandConsole:Enabled"] = "true",
        ["Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command"] = "Information",
        ["Logging:LogLevel:MedLink.LIS.Api.Data.Seed.Hokl.HoklDemoSeeder"] = "Information"
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureLogging(l => l.ClearProviders().AddProvider(new CaptureProvider(this))); // без консолі: журнал запитів не пишемо у файл
    }

    private sealed class CaptureProvider : ILoggerProvider
    {
        private readonly HoklPerfApiFactory _f;
        public CaptureProvider(HoklPerfApiFactory f) => _f = f;
        public ILogger CreateLogger(string categoryName) => new CaptureLogger(_f, categoryName);
        public void Dispose() { }
    }

    private sealed class CaptureLogger : ILogger
    {
        private readonly HoklPerfApiFactory _f;
        private readonly string _category;
        public CaptureLogger(HoklPerfApiFactory f, string category) { _f = f; _category = category; }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => _category.EndsWith("HoklDemoSeeder") || (_f.Capture && _category.EndsWith("Database.Command"));
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var msg = formatter(state, exception);
            if (_category.EndsWith("HoklDemoSeeder")) { lock (_f.SeederLog) _f.SeederLog.Add(msg); return; }
            var m = Regex.Match(msg, @"\((\d+)ms\)");
            if (m.Success) lock (_f.Commands) _f.Commands.Add((double.Parse(m.Groups[1].Value), msg));
        }
    }
}

[CollectionDefinition("hokl-perf")]
public class HoklPerfCollection : ICollectionFixture<HoklPerfApiFactory> { }

[Collection("hokl-perf")]
public class KpiPerformanceTests
{
    private readonly HoklPerfApiFactory _f;
    private readonly ITestOutputHelper _out;
    public KpiPerformanceTests(HoklPerfApiFactory f, ITestOutputHelper o) { _f = f; _out = o; }

    private async Task<(long Ms, int Bytes)> Time(HttpClient c, string url)
    {
        var sw = Stopwatch.StartNew();
        var r = await c.GetAsync(url);
        var body = await r.Content.ReadAsStringAsync();
        sw.Stop();
        Assert.True(r.IsSuccessStatusCode, body);
        return (sw.ElapsedMilliseconds, body.Length);
    }

    [Fact]
    public async Task Kpi_and_trends_answer_fast_on_hokl_volume()
    {
        if (Environment.GetEnvironmentVariable("LIS_PERF") != "1") return;
        lock (_f.SeederLog) foreach (var line in _f.SeederLog) _out.WriteLine(line);
        var c = await _f.HoklAsync("admin");
        var to = DateTime.UtcNow.Date.AddDays(1);
        var kpiUrl = $"/api/v1/lab/analytics/kpi?from={to.AddDays(-30):yyyy-MM-dd}&to={to:yyyy-MM-dd}";
        var trendsUrl = $"/api/v1/lab/analytics/kpi/trends?mode=years3&from={to.AddDays(-90):yyyy-MM-dd}&to={to:yyyy-MM-dd}";
        await Time(c, trendsUrl);
        await Time(c, kpiUrl);
        _f.Capture = true;
        var kpi = await Time(c, kpiUrl);
        var kpiCommands = _f.Commands.ToList();
        _f.Commands.Clear();
        var trends = await Time(c, trendsUrl);
        _f.Capture = false;
        _out.WriteLine($"KPI: {kpi.Ms} мс ({kpi.Bytes} байт), запитів {kpiCommands.Count}; trends: {trends.Ms} мс, запитів {_f.Commands.Count}");
        foreach (var (ms, sql) in kpiCommands.OrderByDescending(x => x.Ms).Take(8))
            _out.WriteLine($"  {ms} мс: {Regex.Replace(sql, @"\s+", " ")[..Math.Min(420, Regex.Replace(sql, @"\s+", " ").Length)]}");
        Assert.True(trends.Ms < 1000, $"trends {trends.Ms} мс");
        Assert.True(kpi.Ms < 1500, $"kpi {kpi.Ms} мс");
    }
}
