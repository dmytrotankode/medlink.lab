// FR-CON-001: повідомлення приладу записується в журнал прийому офлайн-буфера ДО підтвердження (ACK) приладу;
// після збою між ACK і конвеєром запис відтворюється при запуску рівно один раз.
// FR-CON-006: усі часи коннектора — UTC; час вимірювання береться з мітки приладу (з її зсувом), а не з годинника ПК.
// Залізо не потрібне: сесії працюють на транспорті в пам'яті, буфер — тимчасовий файл SQLite коннектора.
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using MedLink.LabConnector.Configuration;
using MedLink.LabConnector.Logging;
using MedLink.LabConnector.Pipeline;
using MedLink.LabConnector.Server;
using MedLink.LabConnector.Sessions;
using MedLink.LabConnector.Status;
using MedLink.LabConnector.Storage;
using MedLink.LabConnector.Transport;
using MedLink.LIS.Core.Contracts;
using MedLink.LIS.Core.Protocols;
using MedLink.LIS.Core.Protocols.Parsers;
using MedLink.LIS.Tests.Api;
using MedLink.LIS.Tests.Protocols;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MedLink.LIS.Tests.Connector;

public class ConnectorJournalAndUtcTests
{
    /// <summary>Спільний журнал подій: що сталося раніше — запис у журнал прийому чи відправка байтів приладу.</summary>
    private sealed class EventLog
    {
        private readonly List<string> _events = new();
        public void Add(string e) { lock (_events) _events.Add(e); }
        public List<string> Snapshot() { lock (_events) return _events.ToList(); }
    }

    private sealed class RecordingTransport(EventLog log) : ITransport
    {
        private readonly Channel<byte[]> _sent = Channel.CreateUnbounded<byte[]>();
        public string Description => "in-memory";
        public bool IsConnected { get; private set; }
        public event Action<byte[]>? DataReceived;
        public event Action<bool>? ConnectionChanged;
        public Task StartAsync(CancellationToken ct) { IsConnected = true; ConnectionChanged?.Invoke(true); return Task.CompletedTask; }
        public Task StopAsync() { IsConnected = false; return Task.CompletedTask; }
        public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
        {
            var text = Encoding.UTF8.GetString(data.Span);
            log.Add(text == "\u0006" ? "ACK" : text.Contains("MSA|") ? "HL7_ACK" : "OUT");
            _sent.Writer.TryWrite(data.ToArray());
            return Task.CompletedTask;
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public void Feed(string text) => DataReceived?.Invoke(Encoding.UTF8.GetBytes(text));
        public async Task<string> NextSentAsync(int timeoutMs = 5000)
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            return Encoding.UTF8.GetString(await _sent.Reader.ReadAsync(cts.Token));
        }
    }

    /// <summary>Приймач, чий запис у журнал повільний (150 мс): якби ACK ішов паралельно з записом, він випередив би запис.</summary>
    private sealed class SlowJournalSink(EventLog log) : IInboundSink
    {
        public Channel<(AnalyzerInboundMessage Parsed, long? Journal)> Inbound { get; } = Channel.CreateUnbounded<(AnalyzerInboundMessage, long?)>();
        public List<long> Completed { get; } = new();
        private long _next;
        public Task OnInboundAsync(AnalyzerConfigDto cfg, string raw, AnalyzerInboundMessage parsed, CancellationToken ct) { Inbound.Writer.TryWrite((parsed, _next)); return Task.CompletedTask; }
        public void OnOutbound(AnalyzerConfigDto cfg, string raw, string? note = null) { }
        public void OnError(AnalyzerConfigDto cfg, string error) { }
        public void OnConnection(AnalyzerConfigDto cfg, bool connected) { }
        public void OnRawTraffic(AnalyzerConfigDto cfg, string direction, string raw) { }
        public async Task<long?> JournalInboundAsync(AnalyzerConfigDto cfg, string raw, CancellationToken ct)
        {
            await Task.Delay(150, ct);
            log.Add("JOURNAL");
            return Interlocked.Increment(ref _next);
        }
        public Task CompleteInboundAsync(long journalId, CancellationToken ct) { lock (Completed) Completed.Add(journalId); return Task.CompletedTask; }
    }

    private sealed class Monitor<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue { get; } = value;
        public T Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    /// <summary>База офлайн-буфера (PostgreSQL коннектора) для каталогу даних: повторне відкриття того ж каталогу = перезапуск коннектора.</summary>
    private static readonly ConcurrentDictionary<string, string> BufferDatabases = new();

    private static (OfflineBuffer Buffer, ResultPipeline Pipeline, StatusState Status, string Dir) NewPipeline(string? dir = null)
    {
        dir ??= Path.Combine(Path.GetTempPath(), "medlink-journal-" + Guid.NewGuid().ToString("N"));
        var paths = new ConnectorPaths(dir);
        var options = new Monitor<ConnectorOptions>(new ConnectorOptions { Local = new LocalOptions { DataDir = dir } }); // сервер не налаштовано: результати лишаються в outbox
        var api = new LisApiClient(options, NullLogger<LisApiClient>.Instance);
        var bufferDatabase = BufferDatabases.GetOrAdd(dir, _ => TestDatabase.Create());
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:OfflineBuffer"] = bufferDatabase }).Build();
        var buffer = new OfflineBuffer(settings, new LocalPostgres(paths, NullLogger<LocalPostgres>.Instance), NullLogger<OfflineBuffer>.Instance);
        buffer.InitializeAsync(CancellationToken.None).GetAwaiter().GetResult();
        var status = new StatusState();
        return (buffer, new ResultPipeline(api, buffer, status, new RawTrafficLog(paths.LogsDir, 1, false), NullLogger<ResultPipeline>.Instance), status, dir);
    }

    private static void Cleanup(string dir)
    {
        if (BufferDatabases.TryRemove(dir, out var bufferDatabase)) TestDatabase.Drop(bufferDatabase);
        try { Directory.Delete(dir, true); } catch { }
    }

    private const string Oru = "MSH|^~\\&|LabXpert|Mindray|||20261110101500||ORU^R01|42|P|2.3.1||||||UNICODE\rPID|1||^^^^MR\r" +
                               "OBR|1||1026004819|00001^Automated Count^99MRC\rOBX|1|NM|GLU^Glucose^99MRC||5.2|mmol/L|4.1-5.9|N|||F|||20201006155200+0200\r";

    private static AnalyzerConfigDto Mindray() => AnalyzerProfileCatalog.Default.CreateDefaultConfig("MINDRAY240", "mindray-1");

    private static AnalyzerConfigDto Sysmex()
    {
        var cfg = AnalyzerProfileCatalog.Default.CreateDefaultConfig("SYSMEXXN", "sysmex-1");
        cfg.Framing.SleepMs = 0;
        return cfg;
    }

    private static List<string> SplitFrames(string raw)
    {
        var frames = new List<string>();
        int i = 0;
        while ((i = raw.IndexOf('\u0002', i)) >= 0)
        {
            int lf = raw.IndexOf('\n', i);
            if (lf < 0) break;
            frames.Add(raw.Substring(i, lf - i + 1));
            i = lf + 1;
        }
        return frames;
    }

    [Fact]
    public async Task Hl7_ack_is_sent_only_after_the_message_is_written_to_the_receive_journal()
    {
        var log = new EventLog();
        var transport = new RecordingTransport(log);
        var sink = new SlowJournalSink(log);
        await using var session = new Hl7MllpSession(Mindray(), transport, new FakeOrderSource(), sink, new SessionOptions { PacketIdleMs = 200 }, NullLogger.Instance);
        await session.StartAsync(CancellationToken.None);

        transport.Feed(MllpCodec.WrapString(Oru));
        var ack = await transport.NextSentAsync();
        Assert.Contains("MSA|AA|42", ack);
        var events = log.Snapshot();
        Assert.Equal(new[] { "JOURNAL", "HL7_ACK" }, events.Take(2).ToArray());

        // запис журналу закривається лише після передачі повідомлення в конвеєр
        using var cts = new CancellationTokenSource(5000);
        var (parsed, journal) = await sink.Inbound.Reader.ReadAsync(cts.Token);
        Assert.Equal(InboundMessageKind.Results, parsed.Kind);
        for (int i = 0; i < 50 && sink.Completed.Count == 0; i++) await Task.Delay(20);
        Assert.Equal(new[] { journal!.Value }, sink.Completed.ToArray());
    }

    [Fact]
    public async Task Astm_terminator_frame_is_acked_only_after_the_message_is_journaled_and_earlier_frames_are_not_delayed()
    {
        var log = new EventLog();
        var transport = new RecordingTransport(log);
        var sink = new SlowJournalSink(log);
        await using var session = new AstmSession(Sysmex(), transport, new FakeOrderSource(), sink, new SessionOptions { AstmTimeoutSec = 3, AstmMaxRetries = 2, PacketIdleMs = 200 }, NullLogger.Instance);
        await session.StartAsync(CancellationToken.None);

        transport.Feed("\u0005");
        Assert.Equal("\u0006", await transport.NextSentAsync());
        var frames = SplitFrames(SampleFiles.Load("04_astm_results_sysmex_xn.txt"));
        Assert.True(frames.Count > 2);
        foreach (var f in frames)
        {
            transport.Feed(f);
            Assert.Equal("\u0006", await transport.NextSentAsync());
        }
        var events = log.Snapshot();
        // ENQ-ACK і ACK кожного кадру до термінатора; запис у журнал — перед ACK останнього кадру (L-запис), і лише один
        Assert.Equal(frames.Count + 1, events.Count(e => e == "ACK"));
        Assert.Single(events, e => e == "JOURNAL");
        Assert.Equal("JOURNAL", events[^2]);
        Assert.Equal("ACK", events[^1]);

        transport.Feed("\u0004");
        using var cts = new CancellationTokenSource(5000);
        var (parsed, journal) = await sink.Inbound.Reader.ReadAsync(cts.Token);
        Assert.Equal(InboundMessageKind.Results, parsed.Kind);
        Assert.Equal(5, parsed.Results.Count);
        for (int i = 0; i < 50 && sink.Completed.Count == 0; i++) await Task.Delay(20);
        Assert.Equal(new[] { journal!.Value }, sink.Completed.ToArray());
        Assert.Single(log.Snapshot(), e => e == "JOURNAL"); // на EOT повторного запису немає
    }

    [Fact]
    public async Task Real_pipeline_moves_a_journaled_message_into_the_outbox_and_clears_the_journal()
    {
        var (buffer, pipeline, status, dir) = NewPipeline();
        try
        {
            var transport = new InMemoryTransport();
            await using var session = new Hl7MllpSession(Mindray(), transport, new FakeOrderSource(), pipeline, new SessionOptions { PacketIdleMs = 200 }, NullLogger.Instance);
            await session.StartAsync(CancellationToken.None);
            transport.Feed(MllpCodec.WrapString(Oru));
            Assert.Contains("MSA|AA", await transport.NextSentAsync());
            for (int i = 0; i < 100 && (buffer.Count == 0 || buffer.InboundCount > 0); i++) await Task.Delay(20);
            Assert.Equal(1, buffer.Count);
            Assert.Equal(0, buffer.InboundCount);
            Assert.Equal(0, status.InboundPendingCount);
            var item = Assert.Single(await buffer.PeekAsync(10, CancellationToken.None));
            Assert.Equal("results", item.Kind);
        }
        finally { Cleanup(dir); }
    }

    [Fact]
    public async Task Message_acked_before_a_crash_is_replayed_from_the_journal_once_after_restart()
    {
        var dir = Path.Combine(Path.GetTempPath(), "medlink-journal-" + Guid.NewGuid().ToString("N"));
        try
        {
            // 1) до збою: повідомлення записано в журнал (ACK уже пішов), конвеєр не встиг
            var before = NewPipeline(dir);
            await before.Buffer.JournalInboundAsync("mindray-1", Oru, CancellationToken.None);
            await before.Buffer.JournalInboundAsync("mindray-1", "MSH|^~\\&|LabXpert|Mindray|||20261110101500||QRY^Q02|43|P|2.3.1\rQRD|20261110101500|R|D|1|||RD|1026004819|OTH|||T\r", CancellationToken.None);
            await before.Buffer.JournalInboundAsync("unknown-analyzer", Oru, CancellationToken.None);
            Assert.Equal(3, before.Buffer.InboundCount);
            Assert.Equal(0, before.Buffer.Count);

            // 2) новий процес: той самий файл буфера, відтворення журналу
            var after = NewPipeline(dir);
            Assert.Equal(3, after.Buffer.InboundCount);
            var cfg = Mindray();
            var replayed = await after.Pipeline.ReplayJournalAsync(id => id == cfg.AnalyzerId ? cfg : null, CancellationToken.None);
            Assert.Equal(1, replayed);                 // результати — так, запит QRY — ні (застарів)
            Assert.Equal(1, after.Buffer.Count);       // пакет результатів у outbox
            Assert.Equal(1, after.Buffer.InboundCount); // аналізатор без конфігурації — запис лишається до її появи
            var batch = JsonSerializer.Deserialize<AnalyzerResultsBatchDto>(Assert.Single(await after.Buffer.PeekAsync(10, CancellationToken.None)).Json, LisApiClient.Json)!;
            Assert.Equal("GLU", Assert.Single(batch.Results).AnalyzerCode);

            // 3) повторне відтворення нічого не дублює
            Assert.Equal(0, await after.Pipeline.ReplayJournalAsync(id => id == cfg.AnalyzerId ? cfg : null, CancellationToken.None));
            Assert.Equal(1, after.Buffer.Count);
        }
        finally { Cleanup(dir); }
    }

    // ---------------------------------------------------------------- FR-CON-006: UTC

    [Fact]
    public void Instrument_timestamp_is_converted_to_utc_honouring_its_offset_or_the_lab_zone()
    {
        var withOffset = Hl7Parser.ParseInstantUtc("20261006154012+0200")!.Value;
        Assert.Equal(DateTimeKind.Utc, withOffset.Kind);
        Assert.Equal(new DateTime(2026, 10, 6, 13, 40, 12), withOffset);
        Assert.Equal(new DateTime(2026, 10, 6, 18, 10, 12), Hl7Parser.ParseInstantUtc("20261006154012-0230")!.Value);

        // без зсуву — годинник приладу в зоні лабораторії (Київ: UTC+3 влітку, UTC+2 узимку)
        var kyiv = TimeZoneInfo.CreateCustomTimeZone("Kyiv-test", TimeSpan.FromHours(2), "Kyiv", "Kyiv", "Kyiv summer",
            new[] { TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 3, 0, 0), 3, 5, DayOfWeek.Sunday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 4, 0, 0), 10, 5, DayOfWeek.Sunday)) });
        Assert.Equal(new DateTime(2026, 7, 1, 9, 0, 0), Hl7Parser.ParseInstantUtc("202607011200", kyiv));
        Assert.Equal(new DateTime(2026, 12, 1, 10, 0, 0), Hl7Parser.ParseInstantUtc("202612011200", kyiv));
        Assert.Equal(DateTimeKind.Utc, Hl7Parser.ParseInstantUtc("202612011200", kyiv)!.Value.Kind);
        Assert.Null(Hl7Parser.ParseInstantUtc(""));
    }

    [Fact]
    public void Measured_at_comes_from_the_instrument_in_utc_and_received_at_is_utc_now()
    {
        var cfg = Mindray();
        var parsed = ParserFactory.ForConfig(cfg).Parse(cfg, Oru);
        var measured = Assert.Single(parsed.Results).MeasuredAt!.Value;
        Assert.Equal(DateTimeKind.Utc, measured.Kind);
        Assert.Equal(new DateTime(2020, 10, 6, 13, 52, 0), measured); // мітка приладу 2020 р., а не поточний час ПК

        var before = DateTime.UtcNow;
        var batch = ResultPipeline.BuildBatch(cfg, parsed, DateTime.UtcNow);
        Assert.Equal(DateTimeKind.Utc, batch.ReceivedAt.Kind);
        Assert.InRange(batch.ReceivedAt, before.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));
        var json = JsonSerializer.Serialize(batch, LisApiClient.Json);
        Assert.Contains("\"measuredAt\":\"2020-10-06T13:52:00Z\"", json);

        // мітка без зсуву (текстові/ASTM-прилади) теж стає UTC: значення без зони трактується як місцевий час ПК
        var unspecified = AnalyzerInboundMessage.ToUtc(new DateTime(2026, 10, 6, 15, 40, 12, DateTimeKind.Unspecified))!.Value;
        Assert.Equal(DateTimeKind.Utc, unspecified.Kind);
        Assert.Equal(new DateTime(2026, 10, 6, 15, 40, 12, DateTimeKind.Local).ToUniversalTime(), unspecified);
    }

    [Fact]
    public async Task Buffer_and_receive_journal_store_utc_timestamps()
    {
        var (buffer, _, _, dir) = NewPipeline();
        try
        {
            var start = DateTime.UtcNow.AddSeconds(-1);
            await buffer.EnqueueAsync("results", "connector/results", "a1", "{}", null, CancellationToken.None);
            await buffer.JournalInboundAsync("a1", "H|\\^&", CancellationToken.None);
            var item = Assert.Single(await buffer.PeekAsync(10, CancellationToken.None));
            Assert.Equal(DateTimeKind.Utc, item.CreatedAt.ToUniversalTime().Kind);
            Assert.InRange(item.CreatedAt.ToUniversalTime(), start, DateTime.UtcNow.AddSeconds(1));
            var journal = Assert.Single(await buffer.PendingInboundAsync(10, CancellationToken.None));
            Assert.Equal(DateTimeKind.Utc, journal.ReceivedAt.Kind);
            Assert.InRange(journal.ReceivedAt, start, DateTime.UtcNow.AddSeconds(1));

            // у базі буфера — ISO 8601 з «Z» (не місцевий час ПК)
            await using var conn = new Npgsql.NpgsqlConnection(BufferDatabases[dir]);
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT created_at FROM outbox UNION ALL SELECT received_at FROM inbound_journal";
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) Assert.EndsWith("Z", r.GetString(0));
        }
        finally { Cleanup(dir); }
    }
}
