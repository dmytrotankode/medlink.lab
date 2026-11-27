// FR-TND-032…035 (ТЗ розд. 29.3.5): драйвер «База даних» (ODBC/SQLite), сканер штрихкодів із позиціями стійки,
// початок аналітичного процесу (час передачі завдання / з повідомлення приладу) і етап «аналітика» в TAT,
// оновлення коннектора через канал сервера з перевіркою підпису та відкатом.
// Клієнтська частина коннектора працює проти справжнього API (TestServer), БД приладу — справжній файл SQLite.
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LabConnector.Cli;
using MedLink.LabConnector.Configuration;
using MedLink.LabConnector.DbPolling;
using MedLink.LabConnector.Logging;
using MedLink.LabConnector.Pipeline;
using MedLink.LabConnector.Scanner;
using MedLink.LabConnector.Server;
using MedLink.LabConnector.Services;
using MedLink.LabConnector.Status;
using MedLink.LabConnector.Storage;
using MedLink.LabConnector.Transport;
using MedLink.LabConnector.Update;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Core.Clinical;
using MedLink.LIS.Core.Contracts;
using MedLink.LIS.Core.Protocols;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static MedLink.LIS.Tests.Api.LabFlow;
using MedLink.LIS.Tests.Api;

namespace MedLink.LIS.Tests.Connector;

internal sealed class TndMonitor<T> : IOptionsMonitor<T>
{
    public TndMonitor(T value) => CurrentValue = value;
    public T CurrentValue { get; }
    public T Get(string? name) => CurrentValue;
    public IDisposable? OnChange(Action<T, string?> listener) => null;
}

internal sealed class TndRig : IAsyncDisposable
{
    public required string DataDir { get; init; }
    public required string BufferDatabase { get; init; }
    public required ConnectorPaths Paths { get; init; }
    public required LisApiClient Api { get; init; }
    public required OfflineBuffer Buffer { get; init; }
    public required StatusState Status { get; init; }
    public required ResultPipeline Pipeline { get; init; }
    public required IOptionsMonitor<ConnectorOptions> Options { get; init; }

    public static async Task<TndRig> Create(LisApiFactory f, string apiKey)
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "medlink-tnd-" + Guid.NewGuid().ToString("N"));
        var bufferDatabase = TestDatabase.Create();
        var paths = new ConnectorPaths(dataDir);
        var options = new TndMonitor<ConnectorOptions>(new ConnectorOptions { Server = new ServerOptions { BaseUrl = "http://localhost", ApiKey = apiKey }, Local = new LocalOptions { DataDir = dataDir } });
        var handler = f.Server.CreateHandler();
        var api = new LisApiClient(options, NullLogger<LisApiClient>.Instance)
        {
            ClientFactory = s =>
            {
                var c = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri(ServerOptions.NormalizeBaseUrl(s.BaseUrl!)) };
                c.DefaultRequestHeaders.Add("X-MedLink-ApiKey", s.ApiKey);
                return c;
            }
        };
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:OfflineBuffer"] = bufferDatabase }).Build();
        var buffer = new OfflineBuffer(settings, new LocalPostgres(paths, NullLogger<LocalPostgres>.Instance), NullLogger<OfflineBuffer>.Instance);
        await buffer.InitializeAsync(CancellationToken.None);
        var status = new StatusState();
        var pipeline = new ResultPipeline(api, buffer, status, new RawTrafficLog(paths.LogsDir, 1, false), NullLogger<ResultPipeline>.Instance);
        return new TndRig { DataDir = dataDir, BufferDatabase = bufferDatabase, Paths = paths, Api = api, Buffer = buffer, Status = status, Pipeline = pipeline, Options = options };
    }

    public ValueTask DisposeAsync()
    {
        TestDatabase.Drop(BufferDatabase);
        try { Directory.Delete(DataDir, true); } catch { }
        return ValueTask.CompletedTask;
    }
}

internal static class TndHelpers
{
    public static async Task<JsonElement> GetJson(HttpClient c, string url) => JsonDocument.Parse(await c.GetStringAsync(url)).RootElement.Clone();

    public static async Task<HttpResponseMessage> Ok(Task<HttpResponseMessage> call)
    {
        var r = await call;
        if (!r.IsSuccessStatusCode) throw new Xunit.Sdk.XunitException($"HTTP {(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return r;
    }

    public static async Task<JsonElement> Row(HttpClient admin, FlowOrder o, string code) => await GetJson(admin, $"/api/v1/lab/results/{o.Test(code)}");

    public static void SetServerConfig(LisApiFactory f, string key, string? value)
        => ((IConfigurationBuilder)f.Services.GetRequiredService<IConfiguration>()).AddInMemoryCollection(new[] { new KeyValuePair<string, string?>(key, value) });

    public static async Task<int> MindrayTypeId(LisApiFactory f)
        => (await GetJson(f.As(DemoDataSeeder.Admin), $"/api/v1/lab/analyzers/{f.AnalyzerId(DemoDataSeeder.MindrayCode)}")).GetProperty("analyzerTypeId").GetInt32();

    /// <summary>БД «програми приладу»: таблиця результатів і таблиця завдань (файл SQLite).</summary>
    public static string NewInstrumentDb(string dir, params (int Id, string Sample, string Param, string Value)[] rows)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "instrument.db");
        using var c = new SqliteConnection($"Data Source={path}");
        c.Open();
        var cmd = c.CreateCommand();
        cmd.CommandText = "CREATE TABLE instr_results (id INTEGER PRIMARY KEY, sample TEXT, param TEXT, val TEXT, unit TEXT, done INTEGER NOT NULL DEFAULT 0, ts TEXT);" +
                          "CREATE TABLE instr_tasks (task_id INTEGER PRIMARY KEY AUTOINCREMENT, barcode TEXT, test_code TEXT, analyzer_code TEXT, priority TEXT);";
        cmd.ExecuteNonQuery();
        foreach (var r in rows) AddRow(path, r.Id, r.Sample, r.Param, r.Value);
        return path;
    }

    public static void AddRow(string dbPath, int id, string sample, string param, string value)
    {
        using var c = new SqliteConnection($"Data Source={dbPath}");
        c.Open();
        var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO instr_results(id, sample, param, val, unit, ts) VALUES($i,$s,$p,$v,'ммоль/л',$t)";
        cmd.Parameters.AddWithValue("$i", id); cmd.Parameters.AddWithValue("$s", sample); cmd.Parameters.AddWithValue("$p", param); cmd.Parameters.AddWithValue("$v", value);
        cmd.Parameters.AddWithValue("$t", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        cmd.ExecuteNonQuery();
    }

    public static long Scalar(string dbPath, string sql)
    {
        using var c = new SqliteConnection($"Data Source={dbPath}");
        c.Open();
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }
}

// ====================================================================== FR-TND-032: ODBC / БД приладу

[Collection("api")]
public class TenderDbPollingTests
{
    private readonly LisApiFactory _f;
    public TenderDbPollingTests(LisApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    private static AnalyzerConfigDto DbConfig(string analyzerId, string dbPath, string query, string? markRead, string? tasksSql, params (string Code, string Test)[] map) => new()
    {
        AnalyzerId = analyzerId, Code = "DBPOLL", Protocol = "DB", TypeCode = "DB_GENERIC",
        Connection = new AnalyzerConnectionDto { Mode = "DB" },
        DbPoll = new AnalyzerDbPollDto { Provider = "sqlite", ConnectionString = $"Data Source={dbPath}", PollSec = 2, ResultsQuery = query, MarkReadSql = markRead, TasksInsertSql = tasksSql },
        ParameterMap = map.Select(m => new AnalyzerParameterMapDto { AnalyzerCode = m.Code, TestCode = m.Test }).ToList(),
    };

    private const string QueryUndone = "SELECT id, sample AS barcode, param AS code, val AS value, unit, ts AS measured_at FROM instr_results WHERE done = 0 ORDER BY id";

    [Fact]
    public async Task Db_driver_reads_three_results_marks_them_read_and_repeat_poll_does_not_duplicate()
    {
        var (connectorId, key, _) = await NewConnector(_f);
        string c1 = await NewCustomTest(_f, manual: true), c2 = await NewCustomTest(_f, manual: true), c3 = await NewCustomTest(_f, manual: true);
        var analyzerId = await NewAnalyzer(_f, connectorId, ("P1", c1, 1.0, 0.0), ("P2", c2, 1.0, 0.0), ("P3", c3, 1.0, 0.0));
        var o = await ReceivedOrder(_f, new[] { c1, c2, c3 });
        await using var rig = await TndRig.Create(_f, key);
        var db = TndHelpers.NewInstrumentDb(rig.DataDir, (1, o.Barcode, "P1", "4.5"), (2, o.Barcode, "P2", "5,5"), (3, o.Barcode, "P3", "6.5"));
        var cfg = DbConfig(analyzerId, db, QueryUndone, "UPDATE instr_results SET done = 1 WHERE id = @id", null, ("P1", c1), ("P2", c2), ("P3", c3));
        await using var session = new DbPollingSession(cfg, rig.Pipeline, rig.Pipeline, rig.DataDir, NullLogger.Instance);

        var first = await session.PollOnceAsync(CancellationToken.None);
        Assert.Null(first.Error);
        Assert.Equal(3, first.Results);
        Assert.Equal(4.5, (await TndHelpers.Row(Admin, o, c1)).GetProperty("numericValue").GetDouble());
        Assert.Equal(5.5, (await TndHelpers.Row(Admin, o, c2)).GetProperty("numericValue").GetDouble()); // десяткова кома нормалізована
        Assert.Equal(6.5, (await TndHelpers.Row(Admin, o, c3)).GetProperty("numericValue").GetDouble());
        Assert.Equal(3, TndHelpers.Scalar(db, "SELECT COUNT(*) FROM instr_results WHERE done = 1")); // позначено прочитаним у БД приладу
        Assert.True(session.IsConnected);

        var second = await session.PollOnceAsync(CancellationToken.None);
        Assert.Equal(0, second.Results);
        // повторне опитування не створило других версій
        var hist = JsonDocument.Parse(await Admin.GetStringAsync($"/api/v1/lab/results/{o.Test(c1)}/history")).RootElement;
        Assert.Equal(1, hist.GetArrayLength());

        // нова порція з'являється лише для нового id
        var o2 = await ReceivedOrder(_f, new[] { c1 });
        TndHelpers.AddRow(db, 4, o2.Barcode, "P1", "3.3");
        Assert.Equal(1, (await session.PollOnceAsync(CancellationToken.None)).Results);
        Assert.Equal(3.3, (await TndHelpers.Row(Admin, o2, c1)).GetProperty("numericValue").GetDouble());
    }

    [Fact]
    public async Task Db_driver_without_update_uses_watermark_and_state_survives_restart_and_writes_tasks_once()
    {
        var (connectorId, key, _) = await NewConnector(_f);
        string c1 = await NewCustomTest(_f, manual: true), c2 = await NewCustomTest(_f, manual: true);
        var analyzerId = await NewAnalyzer(_f, connectorId, ("Q1", c1, 1.0, 0.0), ("Q2", c2, 1.0, 0.0));
        var o = await ReceivedOrder(_f, new[] { c1, c2 });
        await using var rig = await TndRig.Create(_f, key);
        var db = TndHelpers.NewInstrumentDb(rig.DataDir);
        // БД лише для читання: прочитане не позначається, використовується водяний знак @lastId
        const string watermarkQuery = "SELECT id, sample AS barcode, param AS code, val AS value, unit FROM instr_results WHERE id > @lastId ORDER BY id";
        const string insertTask = "INSERT INTO instr_tasks(barcode, test_code, analyzer_code, priority) VALUES (@barcode, @test_code, @analyzer_code, @priority)";
        var cfg = DbConfig(analyzerId, db, watermarkQuery, null, insertTask, ("Q1", c1), ("Q2", c2));

        await using (var s1 = new DbPollingSession(cfg, rig.Pipeline, rig.Pipeline, rig.DataDir, NullLogger.Instance))
        {
            // спершу в БД приладу лише завдання: замовлення очікує на приладі → по завданню на тест
            var r0 = await s1.PollOnceAsync(CancellationToken.None);
            Assert.Null(r0.Error);
            Assert.Equal(0, r0.Results);
            Assert.Equal(2, r0.Tasks);
            Assert.Equal(2, TndHelpers.Scalar(db, "SELECT COUNT(*) FROM instr_tasks WHERE barcode = '" + o.Barcode + "'"));
            // прилад виконав завдання й записав результати
            TndHelpers.AddRow(db, 10, o.Barcode, "Q1", "7.1"); TndHelpers.AddRow(db, 11, o.Barcode, "Q2", "8.2");
            var r1 = await s1.PollOnceAsync(CancellationToken.None);
            Assert.Equal(2, r1.Results);
            Assert.Equal(0, r1.Tasks);
            Assert.Equal(0, TndHelpers.Scalar(db, "SELECT COUNT(*) FROM instr_results WHERE done = 1"));
            var again = await s1.PollOnceAsync(CancellationToken.None);
            Assert.Equal(0, again.Results); Assert.Equal(0, again.Tasks);
        }
        // «перезапуск» коннектора: стан читається з data/dbpoll_*.json → дублів немає ні для результатів, ні для завдань
        await using (var s2 = new DbPollingSession(cfg, rig.Pipeline, rig.Pipeline, rig.DataDir, NullLogger.Instance))
        {
            var r2 = await s2.PollOnceAsync(CancellationToken.None);
            Assert.Equal(0, r2.Results); Assert.Equal(0, r2.Tasks);
        }
        // навіть запит без @lastId, що повертає всі рядки, не дублює: журнал оброблених id
        var allRows = cfg.DbPoll!;
        allRows.ResultsQuery = "SELECT id, sample AS barcode, param AS code, val AS value, unit FROM instr_results ORDER BY id";
        await using (var s3 = new DbPollingSession(cfg, rig.Pipeline, rig.Pipeline, rig.DataDir, NullLogger.Instance))
            Assert.Equal(0, (await s3.PollOnceAsync(CancellationToken.None)).Results);
        Assert.Equal(2, TndHelpers.Scalar(db, "SELECT COUNT(*) FROM instr_tasks"));

        // запис завдання = передача приладу: початок аналітичного процесу зафіксовано (FR-TND-034)
        var row = await TndHelpers.Row(Admin, o, c1);
        Assert.Equal("DISPATCH", row.GetProperty("analysisStartSource").GetString());
        Assert.True(row.TryGetProperty("analysisStartedAt", out var st) && st.ValueKind == JsonValueKind.String);
        Assert.Equal(7.1, row.GetProperty("numericValue").GetDouble());
        Assert.Equal("DISPATCH", row.GetProperty("analysisStartSource").GetString()); // у результатах часу початку немає — лишається момент запису завдання
    }

    [Fact]
    public async Task Db_driver_reports_error_for_unreachable_database_and_missing_columns()
    {
        var (connectorId, key, _) = await NewConnector(_f);
        var analyzerId = await NewAnalyzer(_f, connectorId, ("Z1", "GLU", 1.0, 0.0));
        await using var rig = await TndRig.Create(_f, key);
        var db = TndHelpers.NewInstrumentDb(rig.DataDir);
        // запит без колонки value → зрозуміла помилка, стан «немає зв'язку», сесія не падає
        var bad = DbConfig(analyzerId, db, "SELECT id, sample AS barcode, param AS code FROM instr_results", null, null);
        await using var s1 = new DbPollingSession(bad, rig.Pipeline, rig.Pipeline, rig.DataDir, NullLogger.Instance);
        var r = await s1.PollOnceAsync(CancellationToken.None);
        Assert.Contains("value", r.Error);
        Assert.False(s1.IsConnected);
        // рядок підключення до неіснуючого каталогу
        var missing = DbConfig(analyzerId, Path.Combine(rig.DataDir, "no", "such", "x.db"), QueryUndone, null, null);
        await using var s2 = new DbPollingSession(missing, rig.Pipeline, rig.Pipeline, rig.DataDir, NullLogger.Instance);
        Assert.NotNull((await s2.PollOnceAsync(CancellationToken.None)).Error);
        Assert.Contains("недоступна", await s2.LinkTestAsync(CancellationToken.None));
    }

    [Fact]
    public void Odbc_provider_uses_positional_markers_in_order_of_appearance_and_columns_can_be_remapped()
    {
        using var conn = new SqliteConnection("Data Source=:memory:");
        using var odbc = DbProviders.CreateCommand(conn, "odbc", "UPDATE t SET a=@x, b=@y WHERE id=@id AND z=@x", new Dictionary<string, object?> { ["x"] = 1, ["y"] = "b", ["id"] = 7L });
        Assert.Equal("UPDATE t SET a=?, b=? WHERE id=? AND z=?", odbc.CommandText);
        Assert.Equal(new object?[] { 1, "b", 7L, 1 }, odbc.Parameters.Cast<System.Data.Common.DbParameter>().Select(p => p.Value).ToArray());
        using var named = DbProviders.CreateCommand(conn, "sqlite", "SELECT 1 WHERE @a = @a AND @b = 2", new Dictionary<string, object?> { ["a"] = 1 });
        Assert.Equal(2, named.Parameters.Count);                       // @a один раз, @b = NULL
        Assert.True(DbProviders.UsesParameter("x > @lastId", "lastId"));
        Assert.False(DbProviders.UsesParameter("x > 1", "lastId"));
        Assert.Throws<NotSupportedException>(() => DbProviders.Factory("oracle"));
    }

    [Fact]
    public async Task Db_driver_maps_custom_column_names_and_instrument_start_time()
    {
        var (connectorId, key, _) = await NewConnector(_f);
        var c1 = await NewCustomTest(_f, manual: true);
        var analyzerId = await NewAnalyzer(_f, connectorId, ("W1", c1, 1.0, 0.0));
        var o = await ReceivedOrder(_f, new[] { c1 });
        await using var rig = await TndRig.Create(_f, key);
        var db = TndHelpers.NewInstrumentDb(rig.DataDir);
        using (var c = new SqliteConnection($"Data Source={db}"))
        {
            c.Open();
            var cmd = c.CreateCommand();
            cmd.CommandText = $"CREATE TABLE vendor_res (rid INTEGER PRIMARY KEY, tube TEXT, assay TEXT, reading REAL, started TEXT); INSERT INTO vendor_res VALUES (5, '{o.Barcode}', 'W1', 9.5, '{DateTime.Now.AddMinutes(-12):yyyy-MM-dd HH:mm:ss}');";
            cmd.ExecuteNonQuery();
        }
        var cfg = DbConfig(analyzerId, db, "SELECT rid, tube, assay, reading, started FROM vendor_res", null, null);
        cfg.DbPoll!.Columns = new() { ["id"] = "rid", ["barcode"] = "tube", ["code"] = "assay", ["value"] = "reading", ["started_at"] = "started" };
        await using var session = new DbPollingSession(cfg, rig.Pipeline, rig.Pipeline, rig.DataDir, NullLogger.Instance);
        Assert.Equal(1, (await session.PollOnceAsync(CancellationToken.None)).Results);
        var row = await TndHelpers.Row(Admin, o, c1);
        Assert.Equal(9.5, row.GetProperty("numericValue").GetDouble());
        // час початку взято з колонки БД приладу, а не з моменту опитування
        Assert.Equal("INSTRUMENT", row.GetProperty("analysisStartSource").GetString());
        var started = row.GetProperty("analysisStartedAt").GetDateTime().ToUniversalTime();
        Assert.InRange((DateTime.UtcNow - started).TotalMinutes, 10, 14);
    }
}

// ====================================================================== FR-TND-033: сканер штрихкодів

[Collection("api")]
public class TenderScannerTests
{
    private readonly LisApiFactory _f;
    public TenderScannerTests(LisApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    private sealed class FakeScannerTransport : ITransport
    {
        public string Description => "fake COM scanner";
        public bool IsConnected => true;
        public event Action<byte[]>? DataReceived;
        public event Action<bool>? ConnectionChanged { add { } remove { } }
        public void Scan(string text) => DataReceived?.Invoke(System.Text.Encoding.ASCII.GetBytes(text));
        public Task StartAsync(CancellationToken ct) => Task.CompletedTask;
        public Task StopAsync() => Task.CompletedTask;
        public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Scanning_three_tubes_sends_tasks_for_positions_1_to_3_and_results_by_position_land_on_the_right_tubes()
    {
        var (connectorId, key, _) = await NewConnector(_f);
        string c1 = await NewCustomTest(_f, manual: true), c2 = await NewCustomTest(_f, manual: true), c3 = await NewCustomTest(_f, manual: true);
        var o1 = await ReceivedOrder(_f, new[] { c1 }); var o2 = await ReceivedOrder(_f, new[] { c2 }); var o3 = await ReceivedOrder(_f, new[] { c3 });
        var dir = Path.Combine(Path.GetTempPath(), "medlink-scan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var typeId = await TndHelpers.MindrayTypeId(_f);
        // сервер зберігає налаштування сканера в analyzer.driver_config_json і віддає їх коннектору
        var created = await Json(await Admin.PostAsJsonAsync("/api/v1/lab/analyzers", new
        {
            code = "SC" + Guid.NewGuid().ToString("N")[..6].ToUpper(), name = "Прилад без зчитувача", analyzerTypeId = typeId, connectorId, connectionMode = "FILE", filePath = dir, filePollSec = 60,
            scanner = new { mode = "COM", comPort = "COM_TEST", baudRate = 9600, firstPosition = 1, maxPositions = 5, sampleIdFormat = "{pos}" },
            parameterMap = new[] { new { analyzerCode = "S1", testCode = c1, factor = 1.0, offset = 0.0 }, new { analyzerCode = "S2", testCode = c2, factor = 1.0, offset = 0.0 }, new { analyzerCode = "S3", testCode = c3, factor = 1.0, offset = 0.0 } }
        }));
        var analyzerId = created["id"]!.GetValue<string>();
        Assert.Equal(5, created["scanner"]!["maxPositions"]!.GetValue<int>());

        await using var rig = await TndRig.Create(_f, key);
        var store = new ConfigStore(rig.Options, rig.Paths, rig.Api, NullLogger<ConfigStore>.Instance);
        var manager = new AnalyzerManager(store, rig.Pipeline, rig.Status, rig.Options, NullLoggerFactory.Instance, NullLogger<AnalyzerManager>.Instance);
        await manager.StartAsync(CancellationToken.None);
        try
        {
            Assert.Equal("COM_TEST", manager.Find(analyzerId)!.Config.Scanner!.ComPort);   // налаштування дійшли до коннектора
            var map = new RackPositionMap(Path.Combine(rig.DataDir, "racks.json"));
            var scanner = new ScannerService(store, manager, rig.Pipeline, map, NullLogger<ScannerService>.Instance);
            var fake = new FakeScannerTransport();
            await scanner.SyncReadersAsync(CancellationToken.None, (_, _) => fake);

            // перша пробірка — через «COM-сканер» (байти з CR/LF), інші — через HID/сторінку /scan
            fake.Scan(o1.Barcode + "\r\n");
            for (int i = 0; i < 100 && map.Entries(analyzerId).Count == 0; i++) await Task.Delay(50);
            var r2 = await scanner.HandleScanAsync(analyzerId, o2.Barcode, CancellationToken.None);
            var rUnknown = await scanner.HandleScanAsync(analyzerId, "NO-SUCH-TUBE", CancellationToken.None);   // позицію не споживає
            var r3 = await scanner.HandleScanAsync(analyzerId, o3.Barcode, CancellationToken.None);
            Assert.True(r2.Ok, r2.Message); Assert.True(r3.Ok, r3.Message);
            Assert.False(rUnknown.Ok);
            Assert.Equal(new[] { 1, 2, 3 }, map.Entries(analyzerId).Select(e => e.Position).ToArray());
            Assert.Equal(new[] { o1.Barcode, o2.Barcode, o3.Barcode }, map.Entries(analyzerId).Select(e => e.Barcode).ToArray());
            Assert.Equal(2, r2.Position);
            Assert.Equal(3, r3.Position);
            // повторний скан тієї ж пробірки не займає нову позицію
            Assert.Equal(2, (await scanner.HandleScanAsync(analyzerId, o2.Barcode, CancellationToken.None)).Position);

            // прилад отримав три завдання (файли в каталозі out), ідентифікатор проби — позиція, а не штрихкод
            var sent = Directory.GetFiles(Path.Combine(dir, "out")).OrderBy(f => f).Select(File.ReadAllText).ToList();
            Assert.True(sent.Count >= 3, $"файлів завдань: {sent.Count}");
            Assert.All(new[] { o1, o2, o3 }, o => Assert.DoesNotContain(sent, s => s.Contains(o.Barcode)));

            // початок аналітичного процесу зафіксовано за справжнім штрихкодом пробірки
            Assert.Equal("DISPATCH", (await TndHelpers.Row(Admin, o2, c2)).GetProperty("analysisStartSource").GetString());

            // результати прийшли за позицією: «2» → пробірка 2, «3» → пробірка 3, «1» → пробірка 1
            var cfg = manager.Find(analyzerId)!.Config;
            var parsed = new AnalyzerInboundMessage { Kind = InboundMessageKind.Results, Raw = "POS" };
            parsed.AddResult("2", "S2", "7.5"); parsed.AddResult("3", "S3", "8.5"); parsed.AddResult("1", "S1", "6.5");
            await rig.Pipeline.OnInboundAsync(cfg, "POS", parsed, CancellationToken.None);
            Assert.Equal(6.5, (await TndHelpers.Row(Admin, o1, c1)).GetProperty("numericValue").GetDouble());
            Assert.Equal(7.5, (await TndHelpers.Row(Admin, o2, c2)).GetProperty("numericValue").GetDouble());
            Assert.Equal(8.5, (await TndHelpers.Row(Admin, o3, c3)).GetProperty("numericValue").GetDouble());

            // нова стійка: позиції починаються спочатку
            map.Reset(analyzerId);
            Assert.Empty(map.Entries(analyzerId));
            Assert.False(map.TryResolve(analyzerId, "2", out _));
        }
        finally
        {
            await manager.StopAsync(CancellationToken.None);
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void Rack_positions_roll_over_resolve_by_position_or_sample_id_and_persist()
    {
        var path = Path.Combine(Path.GetTempPath(), "rack-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var cfg = new AnalyzerScannerDto { FirstPosition = 1, MaxPositions = 3, SampleIdFormat = "R{pos}-{seq}" };
            var map = new RackPositionMap(path);
            var e = new[] { "B1", "B2", "B3", "B4" }.Select(b => map.Assign("A", b, cfg)).ToList();
            Assert.Equal(new[] { 1, 2, 3, 1 }, e.Select(x => x.Position).ToArray());       // після останньої позиції — спочатку
            Assert.Equal("R2-2", e[1].SampleId);
            Assert.True(map.TryResolve("A", "R2-2", out var b2)); Assert.Equal("B2", b2);   // за ідентифікатором проби
            Assert.True(map.TryResolve("A", "02", out var b2n)); Assert.Equal("B2", b2n);    // за номером позиції
            Assert.True(map.TryResolve("A", "1", out var b4)); Assert.Equal("B4", b4);       // позицію 1 зайняла нова пробірка
            Assert.False(map.TryResolve("A", "B1", out _));                                  // витіснена
            Assert.False(map.TryResolve("OTHER", "1", out _));
            Assert.Equal(e[3], map.Assign("A", "B4", cfg));                                  // той самий штрихкод → та сама позиція
            var reloaded = new RackPositionMap(path);                                        // стан стійки переживає перезапуск
            Assert.True(reloaded.TryResolve("A", "R3-3", out var b3)); Assert.Equal("B3", b3);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public void Com_scanner_bytes_are_split_into_barcodes_by_cr_lf_even_when_split_across_reads()
    {
        var lines = new List<string>();
        var asm = new ScanLineAssembler();
        asm.LineScanned += lines.Add;
        asm.Feed(System.Text.Encoding.ASCII.GetBytes("20012"));
        asm.Feed(System.Text.Encoding.ASCII.GetBytes("3456789\r\n\r\n 20098"));
        asm.Feed(System.Text.Encoding.ASCII.GetBytes("7654321 \n"));
        Assert.Equal(new[] { "200123456789", "200987654321" }, lines);
    }
}

// ====================================================================== FR-TND-034: початок аналітичного процесу

[Collection("api")]
public class TenderAnalysisStartTests
{
    private readonly LisApiFactory _f;
    public TenderAnalysisStartTests(LisApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    [Fact]
    public void Tat_calculator_reports_analytics_stage_from_start_to_result_and_null_without_start()
    {
        var t0 = new DateTime(2026, 11, 20, 8, 0, 0, DateTimeKind.Utc);
        var tat = TatCalculator.Compute(new TatTimestamps { OrderedAt = t0, CollectedAt = t0.AddMinutes(10), ReceivedAt = t0.AddMinutes(30), AnalysisStartedAt = t0.AddMinutes(50), ResultedAt = t0.AddMinutes(95), VerifiedAt = t0.AddMinutes(100) });
        Assert.Equal(45, tat.AnalyticsMinutes);
        Assert.Equal(5, TatCalculator.StageNames.Length);   // етапи «Направлення → видача» незмінні
        Assert.Null(TatCalculator.Compute(new TatTimestamps { OrderedAt = t0, ResultedAt = t0.AddMinutes(5) }).AnalyticsMinutes);
        Assert.Equal(0, TatCalculator.Compute(new TatTimestamps { OrderedAt = t0, AnalysisStartedAt = t0.AddMinutes(9), ResultedAt = t0.AddMinutes(5) }).AnalyticsMinutes); // не від'ємний
    }

    [Fact]
    public async Task Dispatch_time_is_recorded_then_instrument_time_overrides_it_and_tat_shows_analytics_stage()
    {
        var (connectorId, key, _) = await NewConnector(_f);
        var code = await NewCustomTest(_f, manual: true);
        var analyzerId = await NewAnalyzer(_f, connectorId, ("X1", code, 1.0, 0.0));
        var other = await NewAnalyzer(_f, (await NewConnector(_f)).Id, ("X1", code, 1.0, 0.0));
        var o = await ReceivedOrder(_f, new[] { code }, orderedAt: new DateTime(2016, 3, 14, 8, 0, 0, DateTimeKind.Utc));
        var c = ConnectorClient(_f, key);
        var window = "from=2016-03-14T00:00:00Z&to=2016-03-14T23:59:59Z";

        // до передачі завдання часу початку немає і етап «аналітика» порожній
        Assert.Equal(JsonValueKind.Null, (await TndHelpers.Row(Admin, o, code)).GetProperty("analysisStartedAt").ValueKind);

        // коннектор передав завдання приладу 20 хв тому → час початку = момент передачі (джерело DISPATCH)
        var dispatchedAt = DateTime.UtcNow.AddMinutes(-20);
        var resp = await TndHelpers.Ok(c.PostAsJsonAsync("/api/v1/lab/connector/orders/dispatched", new { analyzerId, dispatchedAt, barcodes = new[] { o.Barcode, "UNKNOWN-BARCODE" } }));
        Assert.Equal(1, (await Json(resp))["marked"]!.GetValue<int>());
        var row = await TndHelpers.Row(Admin, o, code);
        Assert.Equal("DISPATCH", row.GetProperty("analysisStartSource").GetString());
        Assert.InRange(Math.Abs((row.GetProperty("analysisStartedAt").GetDateTime().ToUniversalTime() - dispatchedAt).TotalSeconds), 0, 2);
        // чужий коннектор не може відмічати проби іншого приладу
        await Problem(await ConnectorClient(_f, (await NewConnector(_f)).ApiKey).PostAsJsonAsync("/api/v1/lab/connector/orders/dispatched", new { analyzerId, dispatchedAt, barcodes = new[] { o.Barcode } }), System.Net.HttpStatusCode.Unauthorized);
        // повторна передача не зсуває вже зафіксований час (крім RERUN)
        await TndHelpers.Ok(c.PostAsJsonAsync("/api/v1/lab/connector/orders/dispatched", new { analyzerId, dispatchedAt = DateTime.UtcNow, barcodes = new[] { o.Barcode } }));
        Assert.InRange(Math.Abs((( await TndHelpers.Row(Admin, o, code)).GetProperty("analysisStartedAt").GetDateTime().ToUniversalTime() - dispatchedAt).TotalSeconds), 0, 2);

        // прилад у повідомленні передав власний час початку (15 хв тому) — він має пріоритет над часом передачі
        var instrumentStart = DateTime.UtcNow.AddMinutes(-15);
        await TndHelpers.Ok(c.PostAsJsonAsync("/api/v1/lab/connector/results", new
        {
            analyzerId, receivedAt = DateTime.UtcNow, rawMessageId = Guid.NewGuid().ToString("N"), valuesConverted = true,
            results = new[] { new { barcode = o.Barcode, analyzerCode = "X1", value = "5.5", measuredAt = DateTime.UtcNow, startedAt = instrumentStart } }
        }));
        var after = await TndHelpers.Row(Admin, o, code);
        Assert.Equal("INSTRUMENT", after.GetProperty("analysisStartSource").GetString());
        Assert.InRange(Math.Abs((after.GetProperty("analysisStartedAt").GetDateTime().ToUniversalTime() - instrumentStart).TotalSeconds), 0, 2);
        // показується в картці замовлення (історія тесту)
        var detail = await Json(await Admin.GetAsync($"/api/v1/lab/orders/{o.OrderId}"));
        var test = detail["tests"]!.AsArray().First(t => t!["testCode"]!.GetValue<string>() == code)!;
        Assert.Equal("INSTRUMENT", test["analysisStartSource"]!.GetValue<string>());

        // TAT: етап «аналітика» = від початку до результату ≈ 15 хв
        var tat = await Json(await Admin.GetAsync($"/api/v1/lab/analytics/tat?{window}"));
        Assert.Equal(1, tat["analytics"]!["n"]!.GetValue<int>());
        Assert.InRange(tat["analytics"]!["medianMin"]!.GetValue<double>(), 14.0, 16.5);
        Assert.Equal(5, tat["waterfall"]!.AsArray().Count);
    }

    [Fact]
    public async Task Rerun_dispatch_overwrites_start_time_but_wrong_analyzer_tests_are_ignored()
    {
        var (connectorId, key, _) = await NewConnector(_f);
        var code = await NewCustomTest(_f, manual: true);
        var analyzerId = await NewAnalyzer(_f, connectorId, ("R1", code, 1.0, 0.0));
        var o = await ReceivedOrder(_f, new[] { code });
        var c = ConnectorClient(_f, key);
        var first = DateTime.UtcNow.AddMinutes(-30);
        await TndHelpers.Ok(c.PostAsJsonAsync("/api/v1/lab/connector/orders/dispatched", new { analyzerId, dispatchedAt = first, barcodes = new[] { o.Barcode } }));
        await Enter(_f, DemoDataSeeder.Technician, o, code, 5.0, analyzerId);
        await Json(await Admin.PostAsJsonAsync("/api/v1/lab/results/" + o.Test(code) + "/rerun", new { reason = "повтор для перевірки часу початку" }));
        var second = DateTime.UtcNow.AddMinutes(-5);
        var r = await Json(await TndHelpers.Ok(c.PostAsJsonAsync("/api/v1/lab/connector/orders/dispatched", new { analyzerId, dispatchedAt = second, barcodes = new[] { o.Barcode } })));
        Assert.Equal(1, r["marked"]!.GetValue<int>());
        Assert.InRange(Math.Abs(((await TndHelpers.Row(Admin, o, code)).GetProperty("analysisStartedAt").GetDateTime().ToUniversalTime() - second).TotalSeconds), 0, 2);
    }
}

// ====================================================================== FR-TND-035: оновлення коннектора

[Collection("api")]
public class TenderConnectorUpdateTests
{
    private readonly LisApiFactory _f;
    public TenderConnectorUpdateTests(LisApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    /// <summary>Пакет оновлення: zip зі збіркою + підписаний manifest.json у каналі (каталог версій) через CLI sign-package.</summary>
    private static string MakeChannel(string root, string version, string privateKeyPem, Action<string>? tamper = null, string? fakeKeyForSigning = null)
    {
        var work = Path.Combine(root, "work-" + version); Directory.CreateDirectory(work);
        var zip = Path.Combine(work, $"MedLink.LabConnector-{version}.zip");
        using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
        {
            void Add(string name, string text) { var e = z.CreateEntry(name); using var w = new StreamWriter(e.Open()); w.Write(text); }
            Add("MedLink.LabConnector.dll", "NEW-" + version);
            Add("lib/helper.dll", "HELPER-" + version);
            Add("appsettings.local.json", "{\"overwritten\":true}");
        }
        var keyFile = Path.Combine(work, "key.pem"); File.WriteAllText(keyFile, fakeKeyForSigning ?? privateKeyPem);
        var channel = Path.Combine(root, "channel"); Directory.CreateDirectory(channel);
        Assert.Equal(0, UpdateCommands.SignPackage(CommandLine.Parse(new[] { "sign-package", "--zip", zip, "--version", version, "--key", keyFile, "--out", channel })));
        tamper?.Invoke(Path.Combine(channel, version, Path.GetFileName(zip)));
        return channel;
    }

    private static string MakeInstall(string root)
    {
        var dir = Path.Combine(root, "install"); Directory.CreateDirectory(Path.Combine(dir, "lib"));
        File.WriteAllText(Path.Combine(dir, "MedLink.LabConnector.dll"), "OLD");
        File.WriteAllText(Path.Combine(dir, "appsettings.local.json"), "{\"local\":true}");
        return dir;
    }

    private ConnectorUpdater Updater(TndRig rig, string publicKey)
        => new(rig.Api, rig.Paths, new TndMonitor<UpdateOptions>(new UpdateOptions { PublicKeyPem = publicKey }), rig.Status, NullLogger<ConnectorUpdater>.Instance);

    [Fact]
    public async Task New_version_on_server_is_verified_installed_and_rolled_back_from_backup()
    {
        var root = Path.Combine(Path.GetTempPath(), "medlink-upd-" + Guid.NewGuid().ToString("N"));
        var (priv, pub) = PackageSigner.GenerateKeyPair();
        TndHelpers.SetServerConfig(_f, "Lab:ConnectorUpdateDir", MakeChannel(root, "9.8.7", priv));
        try
        {
            var (_, key, _) = await NewConnector(_f);
            await using var rig = await TndRig.Create(_f, key);
            var updater = Updater(rig, pub);

            // версія актуальна — оновлення не потрібне; старіша — є пакет, підпис і хеш перевірено
            Assert.Equal(UpdateOutcomeKind.NoUpdate, (await updater.CheckAndStageAsync("9.8.7", CancellationToken.None)).Kind);
            var staged = await updater.CheckAndStageAsync("4.0.0", CancellationToken.None);
            Assert.Equal(UpdateOutcomeKind.Staged, staged.Kind);
            Assert.True(File.Exists(staged.PackagePath));

            // заміна файлів: збірка оновлена, локальні налаштування збережені, нові файли додані
            var install = MakeInstall(root);
            var extracted = UpdateApplier.Extract(staged.PackagePath!, Path.Combine(rig.DataDir, "staging"));
            var res = UpdateApplier.Apply(extracted, install, Path.Combine(rig.DataDir, "backup"), "4.0.0", "9.8.7");
            Assert.True(res.Ok, res.Message);
            Assert.Equal("NEW-9.8.7", File.ReadAllText(Path.Combine(install, "MedLink.LabConnector.dll")));
            Assert.Equal("HELPER-9.8.7", File.ReadAllText(Path.Combine(install, "lib", "helper.dll")));
            Assert.Equal("{\"local\":true}", File.ReadAllText(Path.Combine(install, "appsettings.local.json")));

            // відкат за журналом резерву повертає попередню збірку й прибирає додані файли
            var rb = UpdateApplier.Rollback(install, Path.Combine(rig.DataDir, "backup"));
            Assert.True(rb.Ok, rb.Message);
            Assert.Equal("OLD", File.ReadAllText(Path.Combine(install, "MedLink.LabConnector.dll")));
            Assert.False(File.Exists(Path.Combine(install, "lib", "helper.dll")));
        }
        finally { TndHelpers.SetServerConfig(_f, "Lab:ConnectorUpdateDir", ""); try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public async Task Damaged_or_wrongly_signed_package_is_rejected_and_never_applied()
    {
        var root = Path.Combine(Path.GetTempPath(), "medlink-upd-" + Guid.NewGuid().ToString("N"));
        var (priv, pub) = PackageSigner.GenerateKeyPair();
        var (otherPriv, _) = PackageSigner.GenerateKeyPair();
        try
        {
            var (_, key, _) = await NewConnector(_f);
            await using var rig = await TndRig.Create(_f, key);

            // 1) пакет пошкоджено після підпису (змінено байти на сервері/в дорозі)
            TndHelpers.SetServerConfig(_f, "Lab:ConnectorUpdateDir", MakeChannel(Path.Combine(root, "t1"), "9.8.8", priv, tamper: p => File.AppendAllText(p, "garbage")));
            var damaged = await Updater(rig, pub).CheckAndStageAsync("4.0.0", CancellationToken.None);
            Assert.Equal(UpdateOutcomeKind.Rejected, damaged.Kind);
            Assert.Contains("контрольна сума", damaged.Status);
            Assert.Contains("REJECTED", damaged.Status);
            Assert.Empty(Directory.GetFiles(Path.Combine(rig.DataDir, "update"), "package-*.zip")); // відхилений файл видалено
            // повторна перевірка того ж пакета не качає його вдруге
            Assert.Contains("раніше відхилено", (await Updater(rig, pub).CheckAndStageAsync("4.0.0", CancellationToken.None)).Status);

            // 2) пакет підписано чужим ключем
            TndHelpers.SetServerConfig(_f, "Lab:ConnectorUpdateDir", MakeChannel(Path.Combine(root, "t2"), "9.8.9", priv, fakeKeyForSigning: otherPriv));
            var forged = await Updater(rig, pub).CheckAndStageAsync("4.0.0", CancellationToken.None);
            Assert.Equal(UpdateOutcomeKind.Rejected, forged.Kind);
            Assert.Contains("підпис", forged.Status);

            // 3) на коннекторі не налаштовано відкритий ключ — жоден пакет не встановлюється
            await using var rig2 = await TndRig.Create(_f, key);   // чистий стан: пакет 9.8.9 у першому коннекторі вже відхилено
            var noKey = await Updater(rig2, "").CheckAndStageAsync("4.0.0", CancellationToken.None);
            Assert.Equal(UpdateOutcomeKind.Rejected, noKey.Kind);
            Assert.Contains("відкритий ключ", noKey.Status);
        }
        finally { TndHelpers.SetServerConfig(_f, "Lab:ConnectorUpdateDir", ""); try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public void Failure_in_the_middle_of_copying_restores_all_files_automatically()
    {
        var root = Path.Combine(Path.GetTempPath(), "medlink-upd-" + Guid.NewGuid().ToString("N"));
        try
        {
            var staging = Path.Combine(root, "staging"); Directory.CreateDirectory(staging);
            var install = Path.Combine(root, "install"); Directory.CreateDirectory(install);
            File.WriteAllText(Path.Combine(staging, "MedLink.LabConnector.dll"), "NEW");
            File.WriteAllText(Path.Combine(staging, "a.bin"), "A-NEW");
            File.WriteAllText(Path.Combine(staging, "z.bin"), "Z-NEW");
            File.WriteAllText(Path.Combine(install, "MedLink.LabConnector.dll"), "OLD");
            File.WriteAllText(Path.Combine(install, "a.bin"), "A-OLD");
            Directory.CreateDirectory(Path.Combine(install, "z.bin"));   // на місці файлу — каталог: копіювання z.bin неможливе
            var res = UpdateApplier.Apply(staging, install, Path.Combine(root, "backup"), "4.0.0", "9.9.9");
            Assert.False(res.Ok);
            Assert.Contains("відкат", res.Message);
            Assert.Equal("OLD", File.ReadAllText(Path.Combine(install, "MedLink.LabConnector.dll")));
            Assert.Equal("A-OLD", File.ReadAllText(Path.Combine(install, "a.bin")));
            // архів без збірки коннектора і архів зі шляхом поза каталогом відхиляються ще до заміни файлів
            var junk = Path.Combine(root, "junk.zip");
            using (var z = System.IO.Compression.ZipFile.Open(junk, System.IO.Compression.ZipArchiveMode.Create)) { using var w = new StreamWriter(z.CreateEntry("readme.txt").Open()); w.Write("x"); }
            Assert.Throws<InvalidDataException>(() => UpdateApplier.Extract(junk, Path.Combine(root, "st2")));
            var evil = Path.Combine(root, "evil.zip");
            using (var z = System.IO.Compression.ZipFile.Open(evil, System.IO.Compression.ZipArchiveMode.Create)) { using var w = new StreamWriter(z.CreateEntry("../evil.dll").Open()); w.Write("x"); }
            Assert.Throws<InvalidDataException>(() => UpdateApplier.Extract(evil, Path.Combine(root, "st3")));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public async Task Heartbeat_carries_version_and_update_status_and_server_reports_newer_version_in_channel()
    {
        var root = Path.Combine(Path.GetTempPath(), "medlink-upd-" + Guid.NewGuid().ToString("N"));
        var (priv, _) = PackageSigner.GenerateKeyPair();
        try
        {
            var (id, key, _) = await NewConnector(_f);
            var c = ConnectorClient(_f, key);
            // канал порожній
            TndHelpers.SetServerConfig(_f, "Lab:ConnectorUpdateDir", "");
            var empty = await Json(await TndHelpers.Ok(c.PostAsJsonAsync("/api/v1/lab/connector/heartbeat", new { version = "4.0.0", uptimeSec = 5, analyzers = Array.Empty<object>() })));
            Assert.False(empty["updateAvailable"]!.GetValue<bool>());
            Assert.Equal(System.Net.HttpStatusCode.NoContent, (await c.GetAsync("/api/v1/lab/connector/update/latest")).StatusCode);

            TndHelpers.SetServerConfig(_f, "Lab:ConnectorUpdateDir", MakeChannel(root, "9.7.0", priv));
            var hb = await Json(await TndHelpers.Ok(c.PostAsJsonAsync("/api/v1/lab/connector/heartbeat", new { version = "4.0.0", uptimeSec = 5, updateStatus = "ROLLED_BACK: версія 9.6.0 не підтвердила працездатність", analyzers = Array.Empty<object>() })));
            Assert.Equal("9.7.0", hb["latestVersion"]!.GetValue<string>());
            Assert.True(hb["updateAvailable"]!.GetValue<bool>());
            var manifest = await Json(await TndHelpers.Ok(c.GetAsync("/api/v1/lab/connector/update/latest")));
            Assert.Equal("9.7.0", manifest["version"]!.GetValue<string>());
            // пакет завантажується лише за іменем з каналу (без виходу з каталогу) і лише коннектором із ключем
            Assert.Equal(System.Net.HttpStatusCode.OK, (await c.GetAsync($"/api/v1/lab/connector/update/package/9.7.0/{manifest["fileName"]!.GetValue<string>()}")).StatusCode);
            Assert.Equal(System.Net.HttpStatusCode.NotFound, (await c.GetAsync("/api/v1/lab/connector/update/package/9.7.0/..%2F..%2Fmanifest.json")).StatusCode);
            Assert.NotEqual(System.Net.HttpStatusCode.OK, (await _f.CreateClient().GetAsync("/api/v1/lab/connector/update/latest")).StatusCode);

            // екран коннекторів: версія, остання версія в каналі і результат останнього оновлення
            var dto = await Json(await Admin.GetAsync($"/api/v1/lab/connectors/{id}"));
            Assert.Equal("4.0.0", dto["version"]!.GetValue<string>());
            Assert.Equal("9.7.0", dto["latestVersion"]!.GetValue<string>());
            Assert.True(dto["updateAvailable"]!.GetValue<bool>());
            Assert.StartsWith("ROLLED_BACK", dto["updateStatus"]!.GetValue<string>());

            // після оновлення коннектор повідомляє нову версію — «оновлення доступне» зникає
            var done = await Json(await TndHelpers.Ok(c.PostAsJsonAsync("/api/v1/lab/connector/heartbeat", new { version = "9.7.0", uptimeSec = 1, updateStatus = "OK: оновлено 4.0.0 → 9.7.0", analyzers = Array.Empty<object>() })));
            Assert.False(done["updateAvailable"]!.GetValue<bool>());
            Assert.Equal("9.7.0", (await Json(await Admin.GetAsync($"/api/v1/lab/connectors/{id}")))["version"]!.GetValue<string>());
        }
        finally { TndHelpers.SetServerConfig(_f, "Lab:ConnectorUpdateDir", ""); try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public void Package_signature_covers_version_and_hash_and_key_pairs_do_not_cross()
    {
        var root = Path.Combine(Path.GetTempPath(), "medlink-sig-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var (priv, pub) = PackageSigner.GenerateKeyPair();
            var (_, pub2) = PackageSigner.GenerateKeyPair();
            var zip = Path.Combine(root, "p.zip"); File.WriteAllText(zip, "package bytes");
            var m = PackageSigner.Sign(zip, "5.0.0", priv);
            Assert.Null(PackageSigner.Verify(m, zip, pub));
            Assert.Contains("підпис", PackageSigner.Verify(m, zip, pub2));
            m.Version = "5.0.1";                                              // підміна версії
            Assert.Contains("підпис", PackageSigner.Verify(m, zip, pub));
            m.Version = "5.0.0";
            File.AppendAllText(zip, "!");                                      // підміна вмісту
            Assert.Contains("контрольна сума", PackageSigner.Verify(m, zip, pub));
            Assert.Contains("ключ", PackageSigner.Verify(m, zip, null));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public async Task Server_update_command_is_delivered_to_connector_through_heartbeat()
    {
        var (id, key, _) = await NewConnector(_f);
        var c = ConnectorClient(_f, key);
        await TndHelpers.Ok(c.PostAsJsonAsync("/api/v1/lab/connector/heartbeat", new { version = "4.0.0", analyzers = Array.Empty<object>() })); // забирає команди реєстрації
        var cmd = await Admin.PostAsJsonAsync($"/api/v1/lab/connectors/{id}/commands", new { type = "UPDATE" });
        Assert.True(cmd.IsSuccessStatusCode, await cmd.Content.ReadAsStringAsync());
        var hb = await Json(await TndHelpers.Ok(c.PostAsJsonAsync("/api/v1/lab/connector/heartbeat", new { version = "4.0.0", analyzers = Array.Empty<object>() })));
        Assert.Contains(hb["commands"]!.AsArray(), x => x!["type"]!.GetValue<string>() == "UPDATE");
        // ... і виконується: ставить запит на перевірку каналу
        var rigStatus = new StatusState();
        var hbs = new HeartbeatService(new LisApiClient(new TndMonitor<ConnectorOptions>(new ConnectorOptions()), NullLogger<LisApiClient>.Instance), null!, rigStatus, null!, null!, null!, NullLogger<HeartbeatService>.Instance);
        await hbs.ExecuteCommandAsync(new ConnectorCommandDto { Type = "UPDATE" }, CancellationToken.None);
        Assert.True(rigStatus.UpdateRequested);
    }

    [Fact]
    public async Task Analyzer_api_stores_db_driver_masks_password_and_validates_driver_settings()
    {
        var (connectorId, key, _) = await NewConnector(_f);
        var typeId = await TndHelpers.MindrayTypeId(_f);
        object Body(string code, string cs, string query) => new
        {
            code, name = "БД-прилад", analyzerTypeId = typeId, connectorId, connectionMode = "DB",
            dbPoll = new { provider = "odbc", connectionString = cs, pollSec = 5, resultsQuery = query, markReadSql = "UPDATE r SET done=1 WHERE id=@id", columns = new Dictionary<string, string> { ["barcode"] = "tube" } },
            parameterMap = Array.Empty<object>()
        };
        var code = "DB" + Guid.NewGuid().ToString("N")[..6].ToUpper();
        // валідація: режим DB без запиту / з невідомим драйвером / з надто частим опитуванням
        await Problem(await Admin.PostAsJsonAsync("/api/v1/lab/analyzers", new { code, name = "x", analyzerTypeId = typeId, connectorId, connectionMode = "DB" }), System.Net.HttpStatusCode.BadRequest);
        await Problem(await Admin.PostAsJsonAsync("/api/v1/lab/analyzers", new { code, name = "x", analyzerTypeId = typeId, connectorId, connectionMode = "DB", dbPoll = new { provider = "oracle", connectionString = "x", resultsQuery = "select 1", pollSec = 5 } }), System.Net.HttpStatusCode.BadRequest);
        await Problem(await Admin.PostAsJsonAsync("/api/v1/lab/analyzers", new { code, name = "x", analyzerTypeId = typeId, connectorId, connectionMode = "DB", dbPoll = new { provider = "odbc", connectionString = "x", resultsQuery = "select 1", pollSec = 1 } }), System.Net.HttpStatusCode.BadRequest);
        await Problem(await Admin.PostAsJsonAsync("/api/v1/lab/analyzers", new { code, name = "x", analyzerTypeId = typeId, connectorId, connectionMode = "TCP", tcpPort = 5100, scanner = new { mode = "COM", maxPositions = 10 } }), System.Net.HttpStatusCode.BadRequest);

        var created = await Json(await Admin.PostAsJsonAsync("/api/v1/lab/analyzers", Body(code, "DSN=lab;UID=svc;Pwd=Secret123;", "SELECT id, tube AS barcode FROM r")));
        var id = created["id"]!.GetValue<string>();
        // UI не бачить пароля, коннектор отримує повний рядок підключення
        Assert.Equal("DSN=lab;UID=svc;Pwd=***;", created["dbPoll"]!["connectionString"]!.GetValue<string>());
        var cfg = await Json(await ConnectorClient(_f, key).GetAsync("/api/v1/lab/connector/config"));
        var mine = cfg["analyzers"]!.AsArray().First(a => a!["analyzerId"]!.GetValue<string>() == id)!;
        Assert.Equal("DSN=lab;UID=svc;Pwd=Secret123;", mine["dbPoll"]!["connectionString"]!.GetValue<string>());
        Assert.Equal("DB", mine["connection"]!["mode"]!.GetValue<string>());
        Assert.Equal("tube", mine["dbPoll"]!["columns"]!["barcode"]!.GetValue<string>());
        // збереження форми з маскою не затирає збережений пароль
        var upd = await Json(await TndHelpers.Ok(Admin.PutAsJsonAsync($"/api/v1/lab/analyzers/{id}", Body(code, "DSN=lab;UID=svc;Pwd=***;", "SELECT id, tube AS barcode, v AS value FROM r"))));
        Assert.Contains("v AS value", upd["dbPoll"]!["resultsQuery"]!.GetValue<string>());
        var cfg2 = await Json(await ConnectorClient(_f, key).GetAsync("/api/v1/lab/connector/config"));
        Assert.Equal("DSN=lab;UID=svc;Pwd=Secret123;", cfg2["analyzers"]!.AsArray().First(a => a!["analyzerId"]!.GetValue<string>() == id)!["dbPoll"]!["connectionString"]!.GetValue<string>());
    }
}
