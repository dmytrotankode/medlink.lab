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

    /// <summary>Пікова пам'ять процесу (сервер API в тому ж процесі), МБ: робочий набір і приватні байти; знімається кожні 2 с.</summary>
    public long PeakWorkingSetMb, PeakPrivateMb;
    private readonly Timer _memory;
    private readonly string? _logFile = Environment.GetEnvironmentVariable("LIS_PERF_LOG");

    /// <summary>LIS_PERF_DB=&lt;ім'я&gt;: БД зберігається після прогону й використовується повторно (засівання повного обсягу ≈ 1 год виконується один раз).</summary>
    protected override (string ConnectionString, bool Keep) OpenDatabase() =>
        Environment.GetEnvironmentVariable("LIS_PERF_DB") is { Length: > 0 } name ? (TestDatabase.Create(name: name), true) : base.OpenDatabase();

    public HoklPerfApiFactory()
    {
        _memory = new Timer(_ => SampleMemory(), null, 0, 2000);
    }

    public sealed record Measure(long Ms, int Bytes, int Status, string Body, List<(double Ms, string Sql)> Commands, double SqlMs, double GcPauseMs, int Gen2, double CpuMs)
    {
        public override string ToString() => $"{Ms} мс (SQL {SqlMs:0} мс у {Commands.Count} запитах, паузи GC {GcPauseMs:0} мс, gen2 {Gen2}, CPU процесу {CpuMs:0} мс)";
    }

    /// <summary>Замір запиту: загальний час, сума часу SQL-команд, паузи збирача сміття, процесорний час процесу.</summary>
    public async Task<Measure> MeasureAsync(HttpClient c, string url)
    {
        lock (Commands) Commands.Clear();
        Capture = true;
        var pause0 = GC.GetTotalPauseDuration();
        var gen2 = GC.CollectionCount(2);
        using var p = Process.GetCurrentProcess();
        var cpu0 = p.TotalProcessorTime;
        var sw = Stopwatch.StartNew();
        var r = await c.GetAsync(url);
        var body = await r.Content.ReadAsStringAsync();
        sw.Stop();
        Capture = false;
        p.Refresh();
        List<(double Ms, string Sql)> cmds;
        lock (Commands) cmds = Commands.ToList();
        return new Measure(sw.ElapsedMilliseconds, body.Length, (int)r.StatusCode, body, cmds, cmds.Sum(x => x.Ms),
            (GC.GetTotalPauseDuration() - pause0).TotalMilliseconds, GC.CollectionCount(2) - gen2, (p.TotalProcessorTime - cpu0).TotalMilliseconds);
    }

    private int _analyzed;

    /// <summary>
    /// Один раз після засівання — ANALYZE власником БД (на стенді статистику після масового завантаження оновлює autovacuum): без неї планувальник
    /// недооцінює кількість рядків і вибирає вкладені цикли на сотні тисяч рядків, тож заміри залежали б від того, чи встиг автоаналіз.
    /// </summary>
    public async Task AnalyzeOnceAsync()
    {
        if (Interlocked.Exchange(ref _analyzed, 1) == 1) return;
        var sw = Stopwatch.StartNew();
        await using var cn = new Npgsql.NpgsqlConnection(OwnerConnectionString);
        await cn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand("ANALYZE", cn) { CommandTimeout = 900 };
        await cmd.ExecuteNonQueryAsync();
        Note($"ANALYZE після засівання — {sw.ElapsedMilliseconds} мс");
    }

    public void SampleMemory()
    {
        using var p = Process.GetCurrentProcess();
        var ws = p.WorkingSet64 / (1024 * 1024);
        var priv = p.PrivateMemorySize64 / (1024 * 1024);
        lock (SeederLog) { PeakWorkingSetMb = Math.Max(PeakWorkingSetMb, ws); PeakPrivateMb = Math.Max(PeakPrivateMb, priv); }
    }

    /// <summary>Скидає піки (наприклад, після засівання — щоб окремо виміряти роботу запитів).</summary>
    public (long Ws, long Priv) TakePeaks()
    {
        SampleMemory();
        lock (SeederLog) { var r = (PeakWorkingSetMb, PeakPrivateMb); PeakWorkingSetMb = 0; PeakPrivateMb = 0; return r; }
    }

    public void Note(string msg)
    {
        var line = $"{DateTime.Now:HH:mm:ss} {msg}";
        lock (SeederLog)
        {
            SeederLog.Add(line);
            if (_logFile != null) try { File.AppendAllText(_logFile, line + Environment.NewLine); } catch (IOException) { }
        }
    }

    protected override void Dispose(bool disposing)
    {
        _memory.Dispose();
        base.Dispose(disposing);
    }

    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?>
    {
        ["Lab:Hokl:Enabled"] = "true", ["Lab:Hokl:Days"] = "90", ["Lab:Hokl:OrdersPerDay"] = "450", ["Lab:Hokl:KpiYears"] = "3", ["Lab:StandConsole:Enabled"] = "true",
        ["Lab:Kpi:CacheSeconds"] = "60", // як на стенді: заміряються і холодний (обчислення), і теплий (кеш) виклики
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
        // журнал сідера ХОКЛ і всі помилки/попередження (зокрема «Демо-організацію ХОКЛ не створено») — у SeederLog; SQL — лише під час заміру
        private bool Seeder => _category.EndsWith("HoklDemoSeeder") || _category.Contains(".Seed.Hokl.");
        private bool Problem(LogLevel l) => l >= LogLevel.Error || (l == LogLevel.Warning && !_category.StartsWith("Microsoft."));
        public bool IsEnabled(LogLevel logLevel) => Seeder || Problem(logLevel) || (_f.Capture && _category.EndsWith("Database.Command"));
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var msg = formatter(state, exception);
            if (Seeder || Problem(logLevel))
            {
                if (logLevel >= LogLevel.Warning) msg = $"[{logLevel}] {_category}: {msg}{(exception == null ? "" : " | " + exception.GetType().Name + ": " + exception.Message)}";
                _f.Note(msg);
                return;
            }
            // час понад 999 мс EF пише з розділювачем груп розрядів за культурою («1,234ms», «1 234ms») — лише цифри
            var m = Regex.Match(msg, @"\(([\d\s,.  ]+)ms\)");
            if (m.Success) lock (_f.Commands) _f.Commands.Add((double.Parse(Regex.Replace(m.Groups[1].Value, @"\D", "")), msg));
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

    private async Task<HoklPerfApiFactory.Measure> Time(HttpClient c, string url)
    {
        var m = await _f.MeasureAsync(c, url);
        Assert.True(m.Status is >= 200 and < 300, m.Body);
        return m;
    }

    [Fact]
    public async Task Kpi_and_trends_answer_fast_on_hokl_volume()
    {
        if (Environment.GetEnvironmentVariable("LIS_PERF") != "1") return;
        lock (_f.SeederLog) foreach (var line in _f.SeederLog) _out.WriteLine(line);
        var c = await _f.HoklAsync("admin");
        await _f.AnalyzeOnceAsync();
        var to = DateTime.UtcNow.Date.AddDays(1);
        string Kpi(int fromDays, int toDays) => $"/api/v1/lab/analytics/kpi?from={to.AddDays(-fromDays):yyyy-MM-dd}&to={to.AddDays(-toDays):yyyy-MM-dd}";
        var trendsUrl = $"/api/v1/lab/analytics/kpi/trends?mode=years3&from={to.AddDays(-90):yyyy-MM-dd}&to={to:yyyy-MM-dd}";
        var trendsCold = await Time(c, trendsUrl);
        var first = await Time(c, Kpi(31, 1)); // перший виклик KPI у процесі: компіляція запитів EF
        // холодний — інший період (промах кешу) після прогріву; теплий — той самий період повторно (кеш)
        var kpi = await Time(c, Kpi(29, 0));
        var kpiWarm = await Time(c, Kpi(29, 0));
        var trends = await Time(c, trendsUrl);
        _out.WriteLine($"KPI перший: {first}");
        _out.WriteLine($"KPI холодний: {kpi}; {kpi.Bytes} байт");
        _out.WriteLine($"KPI теплий (кеш): {kpiWarm}");
        _out.WriteLine($"trends холодний: {trendsCold}");
        _out.WriteLine($"trends теплий: {trends}");
        foreach (var (ms, sql) in kpi.Commands.OrderByDescending(x => x.Ms).Take(8))
            _out.WriteLine($"  {ms} мс: {Regex.Replace(sql, @"\s+", " ")[..Math.Min(1500, Regex.Replace(sql, @"\s+", " ").Length)]}");
        Assert.True(trends.Ms < 1000, $"trends {trends.Ms} мс");
        Assert.True(kpi.Ms < 1500, $"kpi (холодний) {kpi.Ms} мс");
        Assert.True(kpiWarm.Ms < 200, $"kpi (теплий) {kpiWarm.Ms} мс");
    }
}
