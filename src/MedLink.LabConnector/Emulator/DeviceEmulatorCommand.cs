// =============================================================================
// MedLink LIS Analyzer Connector — команда simulate-device: запуск емулятора приладу
// як окремого процесу (стенд, сервіс systemd). Див. tools/deploy/README_DEVICE_EMULATOR.md.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using MedLink.LabConnector.Cli;
using MedLink.LabConnector.Server;
using MedLink.LIS.Core.Contracts;

namespace MedLink.LabConnector.Emulator;

public static class DeviceEmulatorCommand
{
    public static async Task<int> RunAsync(CommandLine cli)
    {
        var profile = DeviceProfiles.Find(cli.Get("profile"));
        if (profile == null)
        {
            Console.Error.WriteLine("Вкажіть --profile: " + string.Join(" | ", DeviceProfiles.All.Select(p => p.Key)));
            return 2;
        }
        int? listen = int.TryParse(cli.Get("listen"), out var lp) ? lp : null;
        string? host = null; int port = 0;
        if (cli.Get("connect") is { } connect)
        {
            var i = connect.LastIndexOf(':');
            if (i <= 0 || !int.TryParse(connect[(i + 1)..], out port)) { Console.Error.WriteLine("--connect має формат HOST:PORT"); return 2; }
            host = connect[..i];
        }
        if (listen == null && host == null) { Console.Error.WriteLine("Вкажіть --listen PORT (прилад — сервер) або --connect HOST:PORT (прилад — клієнт)"); return 2; }

        using var loggerFactory = LoggerFactory.Create(b => b
            .AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "yyyy-MM-dd HH:mm:ss "; })
            .SetMinimumLevel(cli.Has("verbose") ? LogLevel.Debug : LogLevel.Information));
        var log = loggerFactory.CreateLogger("Device." + profile.Key);

        var mode = (cli.Get("mode") ?? profile.DefaultMode).ToLowerInvariant();
        if (mode is not ("query" or "download")) { Console.Error.WriteLine("--mode: query | download"); return 2; }

        Func<CancellationToken, Task<IReadOnlyList<string>>>? feed = null;
        HttpClient? http = null;
        // --lis-feed DIR: пробірки з ЛІС (режим query) і облікові дані коннектора; --lis-data DIR — лише облікові дані (лоти ВКЯ з ЛІС)
        var dataDir = cli.Get("lis-feed") ?? cli.Get("lis-data");
        var analyzerId = cli.Get("analyzer-id");
        if (dataDir != null)
        {
            if (string.IsNullOrWhiteSpace(analyzerId)) { Console.Error.WriteLine("Для --lis-feed / --lis-data потрібен --analyzer-id"); return 2; }
            var (baseUrl, apiKey) = ReadConnectorSettings(dataDir);
            if (baseUrl == null || apiKey == null) { Console.Error.WriteLine($"Коннектор у {dataDir} не зареєстровано (виконайте setup)"); return 2; }
            http = LisApiClient.CreateClient(baseUrl, apiKey);
        }
        if (cli.Get("lis-feed") != null && mode == "query")
        {
            var receivedOnly = cli.Has("received-only");
            feed = ct => PendingBarcodesAsync(http!, analyzerId!, receivedOnly, ct);
        }
        else if (cli.Get("barcodes-file") is { } file)
            feed = async ct => File.Exists(file) ? (await File.ReadAllLinesAsync(file, ct)).Where(l => l.Trim().Length > 0).ToList() : Array.Empty<string>();

        var lotsArg = cli.Get("qc-lots");
        Func<CancellationToken, Task<IReadOnlyList<QcLevelSpec>>>? qcSource = null;
        if (string.Equals(lotsArg, "lis", StringComparison.OrdinalIgnoreCase))
        {
            if (http == null) { Console.Error.WriteLine("--qc-lots lis потребує --lis-feed або --lis-data з --analyzer-id"); return 2; }
            qcSource = ct => QcLevelsFromLisAsync(http, analyzerId!, ct);
            lotsArg = null;
        }

        QcSchedule? schedule = null;
        if (cli.Get("qc-at") is { } at)
        {
            if (!QcSchedule.TryParseSlots(at, out var slots)) { Console.Error.WriteLine("--qc-at має формат ГГ:ХХ[,ГГ:ХХ…], напр. 07:40,13:40"); return 2; }
            int failIndex = -1, failEvery = 0;
            if (cli.Get("qc-fail-rota") is { } rota && !QcSchedule.TryParseRota(rota, out failIndex, out failEvery)) { Console.Error.WriteLine("--qc-fail-rota має формат I/K, напр. 0/3"); return 2; }
            schedule = new QcSchedule(slots, QcSchedule.ResolveZone(cli.Get("qc-tz")), failIndex, failEvery, (int)Num(cli.Get("qc-fail-slot"), 0));
        }
        else if (cli.Get("qc-fail-rota") != null) { Console.Error.WriteLine("--qc-fail-rota діє лише з --qc-at"); return 2; }

        var options = new DeviceEmulatorOptions
        {
            Profile = profile, Mode = mode, ListenPort = listen, ListenAddress = cli.Get("listen-address") ?? "127.0.0.1",
            ConnectHost = host, ConnectPort = port,
            RunSec = Num(cli.Get("run-sec"), 20), QcMin = Num(cli.Get("qc-min"), 30), StatusMin = Num(cli.Get("status-min"), 10),
            QcSchedule = schedule, QcSource = qcSource,
            QcLots = lotsArg?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            SendDerived = cli.Has("send-derived"), ControlFile = cli.Get("control-file"),
            Seed = int.TryParse(cli.Get("seed"), out var seed) ? seed : null,
            TubeFeed = feed, TubeFeedSec = Num(cli.Get("feed-sec"), 30),
        };
        var emulator = new DeviceEmulator(options, log);
        if (cli.Get("barcodes") is { } list) emulator.LoadTubes(list.Split(',', StringSplitOptions.RemoveEmptyEntries));

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => cts.Cancel();
        log.LogInformation("Емулятор {Model} ({Protocol}, режим {Mode}) запущено", profile.Model, profile.Protocol, mode);
        try { await emulator.RunAsync(cts.Token); }
        finally { http?.Dispose(); }
        log.LogInformation("Емулятор зупинено: запитів {Q}, замовлень {O}, результатів {R}, контролів {C}, станів {S}",
            emulator.Stats.Queries, emulator.Stats.OrdersReceived, emulator.Stats.ResultsSent, emulator.Stats.QcSent, emulator.Stats.StatusSent);
        return 0;
    }

    private static double Num(string? s, double def) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : def;

    /// <summary>Server:BaseUrl і Server:ApiKey з data/appsettings.local.json коннектора.</summary>
    public static (string? BaseUrl, string? ApiKey) ReadConnectorSettings(string dataDir)
    {
        var path = Directory.Exists(dataDir) ? Path.Combine(dataDir, "appsettings.local.json") : dataDir;
        if (!File.Exists(path)) return (null, null);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (!doc.RootElement.TryGetProperty("Server", out var s)) return (null, null);
        string? Str(string n) => s.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        return (Str("BaseUrl"), Str("ApiKey"));
    }

    /// <summary>Штрихкоди пробірок, що чекають на цьому приладі (лише штрихкоди: склад замовлення прилад отримує протоколом).</summary>
    /// <remarks>--received-only: прилад бере лише пробірки, вже прийняті в лабораторії (фізично доставлені), а не одразу після забору.</remarks>
    private static async Task<IReadOnlyList<string>> PendingBarcodesAsync(HttpClient http, string analyzerId, bool receivedOnly, CancellationToken ct)
    {
        var orders = await http.GetFromJsonAsync<List<AnalyzerOrderDto>>($"connector/orders/pending?analyzerId={Uri.EscapeDataString(analyzerId)}{(receivedOnly ? "&receivedOnly=true" : "")}", LisApiClient.Json, ct);
        return orders?.Select(o => o.Barcode).Where(b => !string.IsNullOrWhiteSpace(b)).Distinct().ToList() ?? new List<string>();
    }

    /// <summary>Активні лоти ВКЯ приладу з ЛІС (GET connector/qc/materials) — цілі вже в одиницях приладу, за кодами каналів.</summary>
    public static async Task<IReadOnlyList<QcLevelSpec>> QcLevelsFromLisAsync(HttpClient http, string analyzerId, CancellationToken ct)
    {
        var materials = await http.GetFromJsonAsync<List<AnalyzerQcMaterialDto>>($"connector/qc/materials?analyzerId={Uri.EscapeDataString(analyzerId)}", LisApiClient.Json, ct);
        return ToQcLevels(materials ?? new List<AnalyzerQcMaterialDto>());
    }

    public static IReadOnlyList<QcLevelSpec> ToQcLevels(IEnumerable<AnalyzerQcMaterialDto> materials) => materials
        .Where(m => !string.IsNullOrWhiteSpace(m.Lot) && m.Targets.Count > 0)
        .Select(m => new QcLevelSpec(m.Lot, m.Targets.Where(t => t.Sd > 0 && !string.IsNullOrWhiteSpace(t.AnalyzerCode))
            .GroupBy(t => t.AnalyzerCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (g.First().Mean, g.First().Sd), StringComparer.OrdinalIgnoreCase)))
        .Where(l => l.Targets.Count > 0).ToList();
}
