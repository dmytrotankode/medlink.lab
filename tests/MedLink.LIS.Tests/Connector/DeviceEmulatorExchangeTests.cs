using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using MedLink.LabConnector.Configuration;
using MedLink.LabConnector.Emulator;
using MedLink.LabConnector.Logging;
using MedLink.LabConnector.Pipeline;
using MedLink.LabConnector.Server;
using MedLink.LabConnector.Services;
using MedLink.LabConnector.Status;
using MedLink.LabConnector.Storage;
using MedLink.LIS.Tests.Api;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static MedLink.LIS.Tests.Api.ConnectorTestLab;

namespace MedLink.LIS.Tests.Connector;

/// <summary>
/// Наскрізний обмін «прилад → коннектор → ЛІС» без живого приладу: емулятор приладу говорить справжнім протоколом
/// (ASTM E1381/E1394 або HL7/MLLP) з робочою сесією коннектора, коннектор — з API ЛІС.
/// </summary>
[Collection("api")]
public class DeviceEmulatorExchangeTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public DeviceEmulatorExchangeTests(LisApiFactory f) => _f = f;

    private sealed class Monitor<T> : IOptionsMonitor<T>
    {
        public Monitor(T value) => CurrentValue = value;
        public T CurrentValue { get; }
        public T Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    [Theory]
    [InlineData("sysmex-xn", "SYSMEXXN", "WBC", "HGB")]
    [InlineData("mindray-bs", "MINDRAY240", "GLU", "ALT")]
    public async Task Emulated_device_queries_order_and_its_results_qc_and_status_reach_lis_through_the_connector(string profileKey, string typeCode, string channel1, string channel2)
    {
        var profile = DeviceProfiles.Find(profileKey)!;
        var lab = await ConnectorTestLab.CreateAsync(_f);
        var test1 = await lab.NewTestAsync("EA");
        var test2 = await lab.NewTestAsync("EB");
        var port = FreePort();
        var typeId = await _f.Db(db => db.AnalyzerTypes.AsNoTracking().Where(t => t.Code == typeCode).Select(t => t.Id).SingleAsync());
        var analyzerId = S((await Json(await lab.Admin.PostAsJsonAsync($"{Base}/analyzers", new
        {
            code = "EM" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), name = profile.Model, analyzerTypeId = typeId, connectorId = lab.ConnectorId,
            connectionMode = "TCP", tcpHost = "127.0.0.1", tcpPort = port, isTcpServer = false, autoQueryOrders = true,
            parameterMap = new[] { new { analyzerCode = channel1, testCode = test1, factor = 1.0, offset = 0.0 }, new { analyzerCode = channel2, testCode = test2, factor = 1.0, offset = 0.0 } }
        })))["id"]);
        var lot = profile.QcLevels[0].Lot;
        var qcTargets = profile.QcLevels[0].Targets;
        var material = S((await Json(await lab.Admin.PostAsJsonAsync($"{Base}/qc/materials", new
        {
            analyzerId, name = "Контроль " + lot, level = "LEVEL_2_NORMAL", lotNumber = lot, expiryDate = DateTime.UtcNow.AddMonths(6),
            targets = new[] { new { testCode = test1, targetMean = qcTargets[channel1].Mean, targetSd = qcTargets[channel1].Sd } }
        })))["id"]);
        var order = await lab.ReceivedOrderAsync(test1, test2);

        // коннектор: робоча сесія приладу + журнал на сервер
        var dataDir = Path.Combine(Path.GetTempPath(), "medlink-emu-" + Guid.NewGuid().ToString("N"));
        var bufferDb = TestDatabase.Create();
        var paths = new ConnectorPaths(dataDir);
        var options = new Monitor<ConnectorOptions>(new ConnectorOptions { Server = new ServerOptions { BaseUrl = "http://localhost", ApiKey = lab.ApiKey }, Local = new LocalOptions { DataDir = dataDir } });
        var handler = _f.Server.CreateHandler();
        var api = new LisApiClient(options, NullLogger<LisApiClient>.Instance)
        {
            ClientFactory = s =>
            {
                var c = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri(ServerOptions.NormalizeBaseUrl(s.BaseUrl!)) };
                c.DefaultRequestHeaders.Add("X-MedLink-ApiKey", s.ApiKey);
                return c;
            }
        };
        var serverLogs = new ServerLogQueue();
        using var loggers = LoggerFactory.Create(b => b.AddProvider(new ServerLogProvider(serverLogs)).SetMinimumLevel(LogLevel.Information));
        var buffer = new OfflineBuffer(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:OfflineBuffer"] = bufferDb }).Build(), new LocalPostgres(paths, NullLogger<LocalPostgres>.Instance), NullLogger<OfflineBuffer>.Instance);
        await buffer.InitializeAsync(CancellationToken.None);
        var status = new StatusState();
        var pipeline = new ResultPipeline(api, buffer, status, new RawTrafficLog(paths.LogsDir, 1, false), loggers.CreateLogger<ResultPipeline>());
        var store = new ConfigStore(options, paths, api, NullLogger<ConfigStore>.Instance);
        var manager = new AnalyzerManager(store, pipeline, status, options, loggers, NullLogger<AnalyzerManager>.Instance);

        // прилад: пробірка з направлення завантажена, контроль і стан — одразу після підключення
        var emulator = new DeviceEmulator(new DeviceEmulatorOptions
        {
            Profile = profile, Mode = "query", ListenPort = port, RunSec = 0, QcMin = 60, StatusMin = 60, QcLots = new[] { lot }, Seed = 7,
            ProtocolTimeout = TimeSpan.FromSeconds(20)
        }, NullLogger.Instance);
        emulator.LoadTubes(new[] { order.Barcode });
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var device = Task.Run(() => emulator.RunAsync(cts.Token));
        await manager.StartAsync(CancellationToken.None);
        try
        {
            await api.HeartbeatAsync(new MedLink.LIS.Core.Contracts.ConnectorHeartbeatRequest { Version = ConnectorInfo.Version }, CancellationToken.None);
            var deadline = DateTime.UtcNow.AddMinutes(3);
            while (DateTime.UtcNow < deadline && (emulator.Stats.ResultsSent < 1 || emulator.Stats.QcSent < 1 || emulator.Stats.StatusSent < 1))
                await Task.Delay(250);
            Assert.True(emulator.Stats.Queries >= 1, "прилад не запитав замовлення");
            Assert.True(emulator.Stats.OrdersReceived >= 1, "прилад не отримав замовлення від ЛІС");
            Assert.Equal(1, emulator.Stats.ResultsSent);
            Assert.Equal(1, emulator.Stats.QcSent);
            Assert.Equal(1, emulator.Stats.StatusSent);

            // результат дійшов до замовлення; джерело — прилад
            JsonNode? result = null;
            for (var i = 0; i < 40 && result?["numericValue"] == null; i++)
            {
                result = await Json(await lab.Admin.GetAsync($"{Base}/results/{order.Test(test1)}"));
                if (result["numericValue"] == null) await Task.Delay(250);
            }
            Assert.NotNull(result!["numericValue"]);
            Assert.Equal(analyzerId, S(result["analyzerId"]));
            var worklist = await Json(await lab.Admin.GetAsync($"{Base}/worklist?orderId={order.OrderId}&resultSource=ANALYZER"));
            var rows = worklist["items"]!.AsArray();
            Assert.Contains(rows, r => S(r!["orderTestId"]) == order.Test(test1));
            Assert.All(rows, r => Assert.Equal("ANALYZER", S(r!["resultSource"])));
            Assert.Empty((await Json(await lab.Admin.GetAsync($"{Base}/worklist?orderId={order.OrderId}&resultSource=MANUAL")))["items"]!.AsArray());

            // контроль якості з приладу — у ВКЯ за лотом
            JsonArray qc = new();
            for (var i = 0; i < 40 && qc.Count == 0; i++)
            {
                qc = (await Json(await lab.Admin.GetAsync($"{Base}/qc/results?materialId={material}"))).AsArray();
                if (qc.Count == 0) await Task.Delay(250);
            }
            var point = Assert.Single(qc);
            Assert.Equal(test1, S(point!["testCode"]));

            // стан приладу — у паспорті обладнання, з рівнями реагентів
            var equipment = await Json(await lab.Admin.GetAsync($"{Base}/equipment/{analyzerId}"));
            Assert.Equal("OK", S(equipment["techState"]!["state"]));
            Assert.Equal(profile.Reagents.Count, equipment["techState"]!["reagentLevels"]!.AsArray().Count);

            // журнал обміну приладу і журнал коннектора на сервері
            var messages = await Json(await lab.Admin.GetAsync($"{Base}/analyzers/{analyzerId}/messages"));
            Assert.True(messages["total"]!.GetValue<int>() >= 4, messages.ToJsonString());
            Assert.True(await new ServerLogShipper(serverLogs, api, store).ShipOnceAsync(CancellationToken.None) > 0);
            var logs = await Json(await lab.Admin.GetAsync($"{Base}/connectors/{lab.ConnectorId}/logs"));
            Assert.True(logs["total"]!.GetValue<int>() > 0);
            Assert.Contains(logs["items"]!.AsArray(), l => l!["analyzerId"]?.GetValue<string>() == analyzerId);

            // на зв'язку — за даними коннектора
            var dto = await Json(await lab.Admin.GetAsync($"{Base}/analyzers/{analyzerId}"));
            Assert.True(dto["isOnline"]!.GetValue<bool>());
            Assert.True(dto["ordersSupported"]!.GetValue<bool>());
        }
        finally
        {
            cts.Cancel();
            await manager.StopAsync(CancellationToken.None);
            try { await device; } catch { }
            TestDatabase.Drop(bufferDb);
            try { Directory.Delete(dataDir, true); } catch { }
        }
    }
}
