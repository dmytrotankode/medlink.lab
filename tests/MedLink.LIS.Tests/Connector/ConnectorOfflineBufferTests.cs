using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedLink.LabConnector.Configuration;
using MedLink.LabConnector.Logging;
using MedLink.LabConnector.Pipeline;
using MedLink.LabConnector.Server;
using MedLink.LabConnector.Services;
using MedLink.LabConnector.Status;
using MedLink.LabConnector.Storage;
using MedLink.LIS.Core.Contracts;
using MedLink.LIS.Core.Protocols;
using MedLink.LIS.Core.Protocols.Parsers;
using MedLink.LIS.Tests.Api;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using static MedLink.LIS.Tests.Api.ConnectorTestLab;

namespace MedLink.LIS.Tests.Connector;

[Collection("api")]
public class ConnectorOfflineBufferTests
{
    private readonly LisApiFactory _f;
    public ConnectorOfflineBufferTests(LisApiFactory f) => _f = f;

    private sealed class Monitor<T> : IOptionsMonitor<T>
    {
        public Monitor(T value) => CurrentValue = value;
        public T CurrentValue { get; }
        public T Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    private sealed class SwitchableHandler : DelegatingHandler
    {
        public bool Offline { get; set; }
        public SwitchableHandler(HttpMessageHandler inner) : base(inner) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Offline) throw new HttpRequestException("Імітація: сервер недоступний (немає зв'язку)");
            return base.SendAsync(request, ct);
        }
    }

    private sealed class Rig : IAsyncDisposable
    {
        public required string DataDir { get; init; }
        public required string BufferDatabase { get; init; }
        public required ConnectorPaths Paths { get; init; }
        public required SwitchableHandler Net { get; init; }
        public required LisApiClient Api { get; init; }
        public required OfflineBuffer Buffer { get; init; }
        public required StatusState Status { get; init; }
        public required ResultPipeline Pipeline { get; init; }
        public required BufferRetryService Retry { get; init; }
        public required IOptionsMonitor<ConnectorOptions> Options { get; init; }
        public ValueTask DisposeAsync()
        {
            try { Directory.Delete(DataDir, true); } catch { }
            TestDatabase.Drop(BufferDatabase);
            return ValueTask.CompletedTask;
        }
    }

    private async Task<Rig> NewRig(string apiKey, string? bufferDatabase = null)
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "medlink-conn-" + Guid.NewGuid().ToString("N"));
        bufferDatabase ??= TestDatabase.Create();
        var paths = new ConnectorPaths(dataDir);
        var options = new Monitor<ConnectorOptions>(new ConnectorOptions { Server = new ServerOptions { BaseUrl = "http://localhost", ApiKey = apiKey }, Local = new LocalOptions { DataDir = dataDir } });
        var net = new SwitchableHandler(_f.Server.CreateHandler());
        var api = new LisApiClient(options, NullLogger<LisApiClient>.Instance)
        {
            ClientFactory = s =>
            {
                var c = new HttpClient(net, disposeHandler: false) { BaseAddress = new Uri(ServerOptions.NormalizeBaseUrl(s.BaseUrl!)) };
                c.DefaultRequestHeaders.Add("X-MedLink-ApiKey", s.ApiKey);
                return c;
            }
        };
        var buffer = new OfflineBuffer(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:OfflineBuffer"] = bufferDatabase }).Build(), new LocalPostgres(paths, NullLogger<LocalPostgres>.Instance), NullLogger<OfflineBuffer>.Instance);
        await buffer.InitializeAsync(CancellationToken.None);
        var status = new StatusState();
        var pipeline = new ResultPipeline(api, buffer, status, new RawTrafficLog(paths.LogsDir, 1, false), NullLogger<ResultPipeline>.Instance);
        var retry = new BufferRetryService(buffer, api, status, options, NullLogger<BufferRetryService>.Instance);
        return new Rig { DataDir = dataDir, BufferDatabase = bufferDatabase, Paths = paths, Net = net, Api = api, Buffer = buffer, Status = status, Pipeline = pipeline, Retry = retry, Options = options };
    }

    [Fact]
    public async Task Results_are_written_to_the_buffer_first_and_redelivered_after_reconnect_without_duplicates()
    {
        var a = await ConnectorTestLab.CreateAsync(_f);
        var b = await ConnectorTestLab.CreateAsync(_f);
        var code = await a.NewTestAsync("PH");
        var analyzerId = await a.NewAnalyzerAsync("MINDRAY240", ("16611", code, 1.0));
        var o = await a.ReceivedOrderAsync(code);
        await using var rig = await NewRig(a.ApiKey);
        var cfg = new AnalyzerConfigDto { AnalyzerId = analyzerId, Code = "EU5600", TypeCode = "MINDRAY240", Protocol = "HL7", ParameterMap = new() { new AnalyzerParameterMapDto { AnalyzerCode = "16611", TestCode = code } } };
        var raw = "MSH|^~\\&|LabXpert|Mindray|||20261110101500||ORU^R01|42|P|2.3.1||||||UNICODE\rPID|1||^^^^MR\r" +
                  $"OBR|1||{o.Barcode}|00001^Automated Count^99MRC\rOBX|16|NM|16611^PH^99MRC||6.5||5.0-8.0|N|||F\r";
        var parsed = ParserFactory.ForConfig(cfg).Parse(cfg, raw);

        rig.Net.Offline = true;
        await rig.Pipeline.PostResultsAsync(cfg, parsed, CancellationToken.None);
        Assert.Equal(1, rig.Buffer.Count);
        var pending = Assert.Single(await rig.Buffer.PeekAsync(10, CancellationToken.None));
        var batch = JsonSerializer.Deserialize<AnalyzerResultsBatchDto>(pending.Json, LisApiClient.Json)!;
        Assert.False(string.IsNullOrEmpty(batch.RawMessageId));
        Assert.True(batch.ValuesConverted);
        Assert.Equal("PH", batch.Results[0].AlternateCode);
        var before = await Json(await a.Admin.GetAsync($"/api/v1/lab/results/{o.Test(code)}"));
        Assert.Null(before["numericValue"]);
        var drainOffline = await rig.Retry.DrainOnceAsync(CancellationToken.None);
        Assert.True(drainOffline.Failed);
        Assert.Equal(1, rig.Buffer.Count);

        rig.Net.Offline = false;
        var drain = await rig.Retry.DrainOnceAsync(CancellationToken.None);
        Assert.Equal(1, drain.Sent);
        Assert.Equal(0, rig.Buffer.Count);
        Assert.Equal(6.5, (await Json(await a.Admin.GetAsync($"/api/v1/lab/results/{o.Test(code)}")))["numericValue"]!.GetValue<double>());

        await rig.Buffer.EnqueueAsync("results", "connector/results", analyzerId, pending.Json, null, CancellationToken.None);
        Assert.Equal(1, (await rig.Retry.DrainOnceAsync(CancellationToken.None)).Sent);
        var again = await (await a.Connector.PostAsync("/api/v1/lab/connector/results", new StringContent(pending.Json, System.Text.Encoding.UTF8, "application/json"))).Content.ReadFromJsonAsync<AnalyzerResultsAcceptedDto>(LisApiClient.Json);
        Assert.Equal(0, again!.Matched);
        Assert.Equal(1, again.Duplicates);
        Assert.Empty(again.Unmatched);
        Assert.Single((await Json(await a.Admin.GetAsync($"/api/v1/lab/results/{o.Test(code)}/history"))).AsArray());

        await using var rigB = await NewRig(b.ApiKey);
        await rigB.Buffer.EnqueueAsync("results", "connector/results", analyzerId, pending.Json, null, CancellationToken.None);
        var drainB = await rigB.Retry.DrainOnceAsync(CancellationToken.None);
        Assert.Equal(0, drainB.Sent);
        Assert.Equal(1, drainB.Rejected);
        Assert.Equal(1, rigB.Buffer.FailedCount);
        Assert.Single((await Json(await a.Admin.GetAsync($"/api/v1/lab/results/{o.Test(code)}/history"))).AsArray());
    }

    [Fact]
    public async Task Buffer_is_fifo_rejected_items_become_failed_and_old_buffer_file_is_upgraded()
    {
        var a = await ConnectorTestLab.CreateAsync(_f);
        var bufferDatabase = TestDatabase.Create();
        await using (var old = new NpgsqlConnection(bufferDatabase))
        {
            await old.OpenAsync();
            var cmd = old.CreateCommand();
            cmd.CommandText = "CREATE TABLE outbox (id BIGINT GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, kind TEXT NOT NULL, path TEXT NOT NULL, analyzer_id TEXT NOT NULL DEFAULT '', payload_json TEXT NOT NULL, created_at TEXT NOT NULL, retry_count INTEGER NOT NULL DEFAULT 0, last_error TEXT NULL);" +
                              "INSERT INTO outbox(kind, path, payload_json, created_at) VALUES('message', 'connector/messages', '{\"analyzerId\":\"ghost\",\"direction\":\"IN\",\"protocol\":\"ASTM\",\"rawText\":\"x\"}', '2026-11-10T08:00:00Z');";
            await cmd.ExecuteNonQueryAsync();
        }
        await using var rig = await NewRig(a.ApiKey, bufferDatabase);
        Assert.Equal(1, rig.Buffer.Count);

        await rig.Buffer.EnqueueAsync("message", "connector/messages", "", "{}", null, CancellationToken.None, TimeSpan.FromMinutes(5));
        var third = await rig.Buffer.EnqueueAsync("message", "connector/messages", "", "{}", null, CancellationToken.None);
        var due = await rig.Buffer.PeekAsync(10, CancellationToken.None);
        Assert.Equal(2, due.Count);
        Assert.True(due[0].Id < due[1].Id);
        Assert.Equal(third, due[1].Id);

        var r = await rig.Retry.DrainOnceAsync(CancellationToken.None);
        Assert.False(r.Failed);
        Assert.Equal(2, r.Rejected);
        Assert.Equal(1, rig.Buffer.Count);
        Assert.Equal(2, rig.Buffer.FailedCount);
        Assert.All(await rig.Buffer.FailedAsync(10, CancellationToken.None), i => Assert.Contains("HTTP 400", i.LastError));
        var html = StatusEndpoints.RenderHtml(new StatusSnapshot { BufferedCount = rig.Buffer.Count, BufferFailedCount = rig.Buffer.FailedCount });
        Assert.Contains("2 відхилено сервером (failed)", html);
    }

    [Fact]
    public async Task First_start_with_no_setting_sets_up_the_built_in_postgres_and_keeps_the_buffer_after_restart()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "medlink-conn-" + Guid.NewGuid().ToString("N"));
        var paths = new ConnectorPaths(dataDir);
        paths.EnsureDirectories();
        var noSetting = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:OfflineBuffer"] = "" }).Build();
        var first = new LocalPostgres(paths, NullLogger<LocalPostgres>.Instance);
        var second = new LocalPostgres(paths, NullLogger<LocalPostgres>.Instance);
        try
        {
            Assert.False(Directory.Exists(paths.PostgresDataDir));
            var buffer = new OfflineBuffer(noSetting, first, NullLogger<OfflineBuffer>.Instance);
            await buffer.InitializeAsync(CancellationToken.None);
            var versionFile = Path.Combine(paths.PostgresDataDir, "PG_VERSION");
            Assert.True(File.Exists(versionFile));
            Assert.Equal(LocalPostgres.DatabaseName, new NpgsqlConnectionStringBuilder(first.ConnectionString).Database);
            Assert.Equal(0, buffer.Count);
            var id = await buffer.EnqueueAsync("message", "connector/messages", "", "{}", null, CancellationToken.None);
            Assert.Equal(id, Assert.Single(await buffer.PeekAsync(10, CancellationToken.None)).Id);
            var initialized = File.GetLastWriteTimeUtc(versionFile);
            await first.StopServerAsync();
            Assert.Null(first.ConnectionString);

            var restarted = new OfflineBuffer(noSetting, second, NullLogger<OfflineBuffer>.Instance);
            await restarted.InitializeAsync(CancellationToken.None);
            Assert.Equal(1, restarted.Count);
            Assert.Equal(id, Assert.Single(await restarted.PeekAsync(10, CancellationToken.None)).Id);
            Assert.Equal(initialized, File.GetLastWriteTimeUtc(versionFile));
            await using var conn = new NpgsqlConnection(second.ConnectionString);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("SELECT current_database(), (SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'outbox')", conn);
            await using var row = await cmd.ExecuteReaderAsync();
            Assert.True(await row.ReadAsync());
            Assert.Equal(LocalPostgres.DatabaseName, row.GetString(0));
            Assert.Equal(1L, row.GetInt64(1));
        }
        finally
        {
            await first.StopServerAsync();
            await second.StopServerAsync();
            NpgsqlConnection.ClearAllPools();
            try { Directory.Delete(dataDir, true); } catch { }
        }
    }

    [Fact]
    public async Task Buffer_database_is_created_at_start_when_it_does_not_exist()
    {
        var owner = TestDatabase.Create();
        var missing = new NpgsqlConnectionStringBuilder(owner) { Database = $"medlink_lab_test_{Guid.NewGuid():N}" }.ConnectionString;
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:OfflineBuffer"] = missing }).Build();
        var dataDir = Path.Combine(Path.GetTempPath(), "medlink-conn-" + Guid.NewGuid().ToString("N"));
        var local = new LocalPostgres(new ConnectorPaths(dataDir), NullLogger<LocalPostgres>.Instance);
        try
        {
            var buffer = new OfflineBuffer(settings, local, NullLogger<OfflineBuffer>.Instance);
            await buffer.InitializeAsync(CancellationToken.None);
            Assert.Null(local.ConnectionString);
            Assert.Equal(0, buffer.Count);
            var id = await buffer.EnqueueAsync("message", "connector/messages", "", "{}", null, CancellationToken.None);
            Assert.Equal(id, Assert.Single(await buffer.PeekAsync(10, CancellationToken.None)).Id);

            var restarted = new OfflineBuffer(settings, local, NullLogger<OfflineBuffer>.Instance);
            await restarted.InitializeAsync(CancellationToken.None);
            Assert.Equal(1, restarted.Count);
        }
        finally
        {
            TestDatabase.Drop(missing);
            TestDatabase.Drop(owner);
            try { Directory.Delete(dataDir, true); } catch { }
        }
    }

    [Fact]
    public void Batch_maps_by_mnemonic_only_when_numeric_code_is_absent_and_marks_values_converted()
    {
        var cfg = new AnalyzerConfigDto { AnalyzerId = "a1", ParameterMap = new() { new AnalyzerParameterMapDto { AnalyzerCode = "PH", TestCode = "U_PH", Factor = 2.0 }, new AnalyzerParameterMapDto { AnalyzerCode = "17511", TestCode = "U_SG", Factor = 10.0 } } };
        var parsed = new AnalyzerInboundMessage { Kind = InboundMessageKind.Results };
        parsed.AddResult("12345678", "16611", "6.5", alternateCode: "PH");
        parsed.AddResult("12345678", "17511", "1.013", alternateCode: "SGP");
        var batch = ResultPipeline.BuildBatch(cfg, parsed, DateTime.UtcNow);
        Assert.True(batch.ValuesConverted);
        Assert.Equal(32, batch.RawMessageId!.Length);
        Assert.Equal("13", batch.Results[0].Value);
        Assert.Equal("PH", batch.Results[0].AlternateCode);
        Assert.Equal("10.13", batch.Results[1].Value);
        Assert.NotEqual(batch.RawMessageId, ResultPipeline.BuildBatch(cfg, parsed, DateTime.UtcNow).RawMessageId);
    }

    [Fact]
    public void Retry_delay_is_exponential_1_2_4_up_to_300_seconds_and_only_4xx_data_errors_are_permanent()
    {
        var seq = Enumerable.Range(1, 11).Select(n => (int)BufferRetryService.NextDelay(n, 15, 300).TotalSeconds).ToArray();
        Assert.Equal(new[] { 1, 2, 4, 8, 16, 32, 64, 128, 256, 300, 300 }, seq);
        Assert.Equal(15, BufferRetryService.NextDelay(0, 15, 300).TotalSeconds);
        Assert.True(BufferRetryService.IsPermanentRejection(HttpStatusCode.BadRequest));
        Assert.True(BufferRetryService.IsPermanentRejection(HttpStatusCode.RequestEntityTooLarge));
        foreach (var c in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.TooManyRequests, HttpStatusCode.RequestTimeout, HttpStatusCode.InternalServerError, HttpStatusCode.ServiceUnavailable })
            Assert.False(BufferRetryService.IsPermanentRejection(c));
        Assert.Equal(200, BufferRetryService.BatchSize);
    }

    [Fact]
    public async Task Config_cache_is_used_when_server_is_unreachable_at_start_and_without_cache_only_heartbeat_remains()
    {
        var a = await ConnectorTestLab.CreateAsync(_f);
        var b = await ConnectorTestLab.CreateAsync(_f);
        var code = await a.NewTestAsync("GL");
        var analyzerId = await a.NewAnalyzerAsync("MINDRAY240", ("AA1", code, 1.0));
        var analyzerB = await b.NewAnalyzerAsync("MINDRAY240", ("BB1", await b.NewTestAsync("GL"), 1.0));

        await using var rig = await NewRig(a.ApiKey);
        var store = new ConfigStore(rig.Options, rig.Paths, rig.Api, NullLogger<ConfigStore>.Instance);
        await store.InitializeAsync(CancellationToken.None);
        Assert.Equal("server", store.Source);
        Assert.Null(store.Notice);
        Assert.True(File.Exists(rig.Paths.ConfigCacheFile));
        Assert.Contains(store.Current.Analyzers, x => x.AnalyzerId == analyzerId);
        Assert.DoesNotContain(store.Current.Analyzers, x => x.AnalyzerId == analyzerB);

        rig.Net.Offline = true;
        var offline = new ConfigStore(rig.Options, rig.Paths, rig.Api, NullLogger<ConfigStore>.Instance);
        await offline.InitializeAsync(CancellationToken.None);
        Assert.Equal("cache", offline.Source);
        Assert.Contains("config.cache.json", offline.Notice);
        Assert.Contains(offline.Current.Analyzers, x => x.AnalyzerId == analyzerId && x.ParameterMap.Any(m => m.AnalyzerCode == "AA1"));
        Assert.Equal(store.ServerConfigVersion, offline.ServerConfigVersion);

        File.Delete(rig.Paths.ConfigCacheFile);
        var empty = new ConfigStore(rig.Options, rig.Paths, rig.Api, NullLogger<ConfigStore>.Instance);
        await empty.InitializeAsync(CancellationToken.None);
        Assert.Equal("none", empty.Source);
        Assert.Empty(empty.Current.Analyzers);
        Assert.Contains("лише спроби heartbeat", empty.Notice);
        var snap = StatusEndpoints.Snapshot(rig.Status, empty, rig.Api, rig.Buffer, rig.Options.CurrentValue, rig.Paths);
        Assert.Equal("none", snap.ConfigSource);
        Assert.Contains("лише спроби heartbeat", StatusEndpoints.RenderHtml(snap));

        rig.Net.Offline = false;
        Assert.True(await empty.RefreshFromServerAsync(CancellationToken.None));
        Assert.Equal("server", empty.Source);
    }

    private sealed class Lifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public bool StopRequested;
        public void StopApplication() => StopRequested = true;
    }

    [Fact]
    public async Task Reload_config_command_restarts_only_changed_sessions_and_is_delivered_once()
    {
        var a = await ConnectorTestLab.CreateAsync(_f);
        var b = await ConnectorTestLab.CreateAsync(_f);
        var typeId = await _f.Db(db => db.AnalyzerTypes.AsNoTracking().Where(t => t.Code == "MINDRAY240").Select(t => t.Id).SingleAsync());
        var root = Path.Combine(Path.GetTempPath(), "medlink-drop-" + Guid.NewGuid().ToString("N"));
        string dirA = Path.Combine(root, "a"), dirB = Path.Combine(root, "b");
        Directory.CreateDirectory(dirA); Directory.CreateDirectory(dirB);
        async Task<string> FileAnalyzer(string dir) => S((await Json(await a.Admin.PostAsJsonAsync("/api/v1/lab/analyzers", new
        {
            code = "FD" + Guid.NewGuid().ToString("N")[..8].ToUpper(), name = "Каталог " + Path.GetFileName(dir), analyzerTypeId = typeId, connectorId = a.ConnectorId,
            connectionMode = "FILE", filePath = dir, filePollSec = 60
        })))["id"]);
        var first = await FileAnalyzer(dirA);
        var second = await FileAnalyzer(dirB);

        await using var rig = await NewRig(a.ApiKey);
        var store = new ConfigStore(rig.Options, rig.Paths, rig.Api, NullLogger<ConfigStore>.Instance);
        var manager = new AnalyzerManager(store, rig.Pipeline, rig.Status, rig.Options, NullLoggerFactory.Instance, NullLogger<AnalyzerManager>.Instance);
        var heartbeat = new HeartbeatService(rig.Api, store, rig.Status, rig.Buffer, manager, new Lifetime(), NullLogger<HeartbeatService>.Instance);
        await manager.StartAsync(CancellationToken.None);
        try
        {
            var sessionA = manager.Find(first); var sessionB = manager.Find(second);
            Assert.NotNull(sessionA); Assert.NotNull(sessionB);
            var v1 = store.ServerConfigVersion;
            await rig.Api.HeartbeatAsync(new ConnectorHeartbeatRequest { Version = ConnectorInfo.Version }, CancellationToken.None);

            var bDto = await Json(await a.Admin.GetAsync($"/api/v1/lab/analyzers/{second}"));
            await Json(await a.Admin.PutAsJsonAsync($"/api/v1/lab/analyzers/{second}", new
            {
                code = S(bDto["code"]), name = "Каталог B (змінено)", analyzerTypeId = typeId, connectorId = a.ConnectorId, connectionMode = "FILE", filePath = dirB, filePollSec = 30
            }));
            var hb = await rig.Api.HeartbeatAsync(new ConnectorHeartbeatRequest { Version = ConnectorInfo.Version }, CancellationToken.None);
            var reload = Assert.Single(hb!.Commands, c => c.Type == "RELOAD_CONFIG");
            await heartbeat.ExecuteCommandAsync(reload, CancellationToken.None);

            Assert.True(store.ServerConfigVersion > v1);
            Assert.Same(sessionA, manager.Find(first));
            Assert.NotSame(sessionB, manager.Find(second));
            Assert.Equal(30, manager.Find(second)!.Config.Connection.FilePollSec);
            var hb2 = await rig.Api.HeartbeatAsync(new ConnectorHeartbeatRequest { Version = ConnectorInfo.Version }, CancellationToken.None);
            Assert.DoesNotContain(hb2!.Commands, c => c.Type == "RELOAD_CONFIG");

            Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.PutAsJsonAsync($"/api/v1/lab/analyzers/{first}", new
            {
                code = "FDX", name = "Чужий", analyzerTypeId = typeId, connectionMode = "FILE", filePath = dirA, filePollSec = 5
            })).StatusCode);
            var hbB = await Json(await b.Connector.PostAsJsonAsync("/api/v1/lab/connector/heartbeat", new { version = ConnectorInfo.Version, uptimeSec = 1, bufferedCount = 0, analyzers = Array.Empty<object>() }));
            Assert.Empty(hbB["commands"]!.AsArray());
            var hb3 = await rig.Api.HeartbeatAsync(new ConnectorHeartbeatRequest { Version = ConnectorInfo.Version }, CancellationToken.None);
            Assert.Empty(hb3!.Commands);
            Assert.Same(sessionA, manager.Find(first));
        }
        finally
        {
            await manager.StopAsync(CancellationToken.None);
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
