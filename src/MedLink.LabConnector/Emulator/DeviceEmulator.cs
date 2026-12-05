// =============================================================================
// MedLink LIS Analyzer Connector — емулятор приладу для стенду та інтеграційних тестів.
// Говорить справжнім протоколом (ASTM E1381/E1394 або HL7/MLLP) з коннектором по TCP:
//   • режим query — «завантажена пробірка» → запит замовлення за штрихкодом → замовлення від ЛІС;
//   • режим download — прийом пакетів замовлень, які коннектор вичитує з черги ЛІС;
//   • виконання замовлень із правдоподібними значеннями за каналами приладу → результати
//     (розрахункові індекси MCV/MCH/MCHC не надсилаються: у ЛІС це розрахункові показники);
//   • контроль якості: з інтервалом (--qc-min) або за розкладом лабораторії (--qc-at), лоти — з профілю, з аргументу
//     або з ЛІС (--qc-lots lis); раз на добу один навмисний провал Вестгарда (--qc-fail-rota);
//   • повідомлення стану (рівні реагентів);
//   • файл команд оператора стенду (--control-file): ВКЯ зараз, провалити ВКЯ, прилад офлайн, помилка проби.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace MedLink.LabConnector.Emulator;

public sealed class DeviceEmulatorOptions
{
    public required DeviceProfile Profile { get; init; }
    /// <summary>query | download</summary>
    public string Mode { get; init; } = "query";
    /// <summary>Прилад — TCP-сервер (коннектор підключається): порт прослуховування.</summary>
    public int? ListenPort { get; init; }
    public string ListenAddress { get; init; } = "127.0.0.1";
    /// <summary>Прилад — TCP-клієнт (коннектор слухає): адреса коннектора.</summary>
    public string? ConnectHost { get; init; }
    public int ConnectPort { get; init; }
    /// <summary>Тривалість виконання однієї проби, с.</summary>
    public double RunSec { get; init; } = 20;
    /// <summary>Інтервал контролю якості, хв (0 — вимкнено). Не діє, якщо задано QcSchedule.</summary>
    public double QcMin { get; init; } = 30;
    /// <summary>Контроль якості за розкладом лабораторії (усі рівні в кожен час розкладу); null — за інтервалом QcMin.</summary>
    public QcSchedule? QcSchedule { get; init; }
    /// <summary>Інтервал повідомлення стану, хв (0 — вимкнено).</summary>
    public double StatusMin { get; init; } = 10;
    /// <summary>Перше повідомлення контролю (лише за інтервалом) і стану — одразу після підключення.</summary>
    public bool QcAndStatusOnConnect { get; init; } = true;
    public IReadOnlyList<string>? QcLots { get; init; }
    /// <summary>Лоти й цілі контролю з ЛІС (--qc-lots lis): викликається перед кожним контролем; порожньо — контроль пропускається.</summary>
    public Func<CancellationToken, Task<IReadOnlyList<QcLevelSpec>>>? QcSource { get; init; }
    /// <summary>Надсилати розрахункові індекси приладу (DeviceProfile.DerivedCodes) разом із результатами.</summary>
    public bool SendDerived { get; init; }
    /// <summary>Файл команд оператора стенду (рядок — команда); виконується, коли файл змінюється.</summary>
    public string? ControlFile { get; init; }
    public double ControlPollSec { get; init; } = 2;
    public int? Seed { get; init; }
    /// <summary>Джерело штрихкодів «завантажених пробірок» (режим query).</summary>
    public Func<CancellationToken, Task<IReadOnlyList<string>>>? TubeFeed { get; init; }
    public double TubeFeedSec { get; init; } = 30;
    public TimeSpan ProtocolTimeout { get; init; } = TimeSpan.FromSeconds(15);
}

/// <summary>Лічильники емулятора (для тестів і журналу).</summary>
public sealed class DeviceEmulatorStats
{
    public int Queries;
    public int OrdersReceived;
    public int ResultsSent;
    public int QcSent;
    /// <summary>Контролі з навмисним провалом правил Вестгарда.</summary>
    public int QcFailedSent;
    public int StatusSent;
    public int SampleErrors;
    public int Connections;
}

public sealed class DeviceEmulator
{
    private readonly DeviceEmulatorOptions _o;
    private readonly DeviceDialect _dialect;
    private readonly ILogger _log;
    private readonly Random _rnd;
    private readonly ConcurrentQueue<string> _tubes = new();
    private readonly ConcurrentQueue<DeviceOrder> _worklist = new();
    private readonly ConcurrentDictionary<string, DateTime> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _reagents = new();
    private IReadOnlyList<QcLevelSpec> _lastQcLevels = Array.Empty<QcLevelSpec>();
    private int _seq;
    private int _qcIndex;
    private DateTime? _nextScheduledQc;
    private volatile bool _qcNow;
    private volatile bool _failNext;
    private int _sampleErrors;
    private long _offlineUntilTicks;
    private string? _pendingStatus;

    public DeviceEmulator(DeviceEmulatorOptions options, ILogger logger)
    {
        _o = options;
        _dialect = DeviceDialect.For(options.Profile);
        _log = logger;
        _rnd = options.Seed is { } s ? new Random(s) : new Random();
        foreach (var r in options.Profile.Reagents) _reagents[r] = ReagentCapacity;
    }

    private const int ReagentCapacity = 1000;
    /// <summary>Відхилення навмисного провалу контролю, SD (порушення 1_3s).</summary>
    public const double FailZ = 3.6;
    /// <summary>Межа звичайних відхилень контролю, SD: без випадкових 1_3s і 2_2s.</summary>
    public const double NormalZLimit = 1.9;

    public DeviceEmulatorStats Stats { get; } = new();

    /// <summary>Прилад вимкнено командою «offline» до цього часу (UTC).</summary>
    public DateTime OfflineUntil => new(Interlocked.Read(ref _offlineUntilTicks), DateTimeKind.Utc);
    private bool IsOffline => DateTime.UtcNow.Ticks < Interlocked.Read(ref _offlineUntilTicks);

    /// <summary>Завантажити пробірки вручну (режим query).</summary>
    public void LoadTubes(IEnumerable<string> barcodes)
    {
        foreach (var b in barcodes.Select(x => x.Trim()).Where(x => x.Length > 0))
            if (_known.TryAdd(b, DateTime.UtcNow)) _tubes.Enqueue(b);
    }

    public async Task RunAsync(CancellationToken ct)
    {
        var feed = _o.TubeFeed != null ? Task.Run(() => FeedLoopAsync(ct), ct) : Task.CompletedTask;
        var control = _o.ControlFile != null ? Task.Run(() => ControlLoopAsync(_o.ControlFile, ct), ct) : Task.CompletedTask;
        try
        {
            if (_o.ListenPort is { } port)
            {
                var listener = new TcpListener(IPAddress.Parse(_o.ListenAddress), port);
                listener.Start();
                _log.LogInformation("{Model}: очікування підключення коннектора на {Address}:{Port}", _o.Profile.Model, _o.ListenAddress, port);
                try
                {
                    while (!ct.IsCancellationRequested)
                    {
                        if (IsOffline)
                        {
                            // прилад вимкнено: порт не слухається, коннектор бачить «немає зв'язку»
                            listener.Stop();
                            while (IsOffline && !ct.IsCancellationRequested) await Task.Delay(500, ct);
                            listener.Start();
                            _log.LogInformation("{Model}: прилад знову на зв'язку", _o.Profile.Model);
                            continue;
                        }
                        using var acceptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        var accept = listener.AcceptTcpClientAsync(acceptCts.Token).AsTask();
                        while (!accept.IsCompleted && !IsOffline && !ct.IsCancellationRequested) await Task.WhenAny(accept, Task.Delay(500, ct));
                        if (!accept.IsCompleted) { acceptCts.Cancel(); try { await accept; } catch { } continue; }
                        using var client = await accept;
                        await RunConnectionAsync(client, ct);
                    }
                }
                finally { listener.Stop(); }
            }
            else
            {
                while (!ct.IsCancellationRequested)
                {
                    if (!IsOffline)
                        try
                        {
                            using var client = new TcpClient();
                            await client.ConnectAsync(_o.ConnectHost ?? "127.0.0.1", _o.ConnectPort, ct);
                            await RunConnectionAsync(client, ct);
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                        catch (SocketException ex) { _log.LogDebug("Підключення до коннектора {Host}:{Port}: {Error}", _o.ConnectHost, _o.ConnectPort, ex.Message); }
                    try { await Task.Delay(TimeSpan.FromSeconds(5), ct); } catch { break; }
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        try { await feed; } catch { }
        try { await control; } catch { }
    }

    private async Task FeedLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { LoadTubes(await _o.TubeFeed!(ct)); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { _log.LogWarning("Перелік пробірок недоступний: {Error}", ex.Message); }
            foreach (var (b, at) in _known) if (DateTime.UtcNow - at > TimeSpan.FromHours(12)) _known.TryRemove(b, out _);
            try { await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, _o.TubeFeedSec)), ct); } catch { break; }
        }
    }

    // ------------------------------------------------------------------ команди оператора стенду

    /// <summary>
    /// Стежить за файлом команд: коли файл змінено (час запису), виконує всі його рядки. Вміст, що був на момент запуску,
    /// не виконується (перезапуск служби не повторює старих команд). Файл лише читається.
    /// </summary>
    private async Task ControlLoopAsync(string path, CancellationToken ct)
    {
        DateTime? seen = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : null;
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(Math.Max(0.2, _o.ControlPollSec)), ct); } catch { break; }
            try
            {
                if (!File.Exists(path)) continue;
                var at = File.GetLastWriteTimeUtc(path);
                if (seen == at) continue;
                seen = at;
                foreach (var line in await File.ReadAllLinesAsync(path, ct))
                {
                    var done = ApplyCommand(line);
                    if (done != null) _log.LogInformation("{Model}: команда оператора — {Command}", _o.Profile.Model, done);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { _log.LogWarning("Файл команд {Path}: {Error}", path, ex.Message); }
        }
    }

    /// <summary>
    /// Команда оператора: qc-now — контроль зараз (усі рівні); qc-fail — наступний контроль провалює правило 1_3s;
    /// offline [ХВ] — прилад без зв'язку (за замовчуванням 10 хв); online — знову на зв'язку; sample-error [N] — наступні N проб
    /// завершуються помилкою (згусток), без результатів; status-error [ТЕКСТ] — повідомлення стану «помилка».
    /// Повертає опис виконаного або null (порожній рядок, коментар, невідома команда).
    /// </summary>
    public string? ApplyCommand(string? line)
    {
        var parts = (line ?? "").Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts[0].StartsWith('#')) return null;
        var arg = parts.Length > 1 ? parts[1] : null;
        switch (parts[0].ToLowerInvariant())
        {
            case "qc-now":
                _qcNow = true; return "контроль якості зараз";
            case "qc-fail":
                _failNext = true; return "наступний контроль — провал 1_3s";
            case "offline":
                var minutes = double.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out var m) && m > 0 ? m : 10;
                Interlocked.Exchange(ref _offlineUntilTicks, DateTime.UtcNow.AddMinutes(minutes).Ticks);
                return $"прилад без зв'язку {minutes:0.#} хв";
            case "online":
                Interlocked.Exchange(ref _offlineUntilTicks, 0); return "прилад на зв'язку";
            case "sample-error":
                var n = int.TryParse(arg, out var k) && k > 0 ? k : 1;
                Interlocked.Add(ref _sampleErrors, n); return $"помилка проби для наступних {n}";
            case "status-error":
                _pendingStatus = string.IsNullOrWhiteSpace(arg) ? "Hardware error" : arg; return "стан приладу — помилка";
            default:
                _log.LogWarning("{Model}: невідома команда «{Line}»", _o.Profile.Model, line);
                return null;
        }
    }

    // ------------------------------------------------------------------ обмін

    private async Task RunConnectionAsync(TcpClient client, CancellationToken outer)
    {
        Interlocked.Increment(ref Stats.Connections);
        client.NoDelay = true;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(outer);
        var ct = cts.Token;
        var stream = client.GetStream();
        IDeviceLink link = _o.Profile.Protocol == "HL7" ? new MllpDeviceLink(stream, _log, _o.ProtocolTimeout) : new AstmDeviceLink(stream, _log, _o.ProtocolTimeout);
        link.MessageReceived += text => OnMessageAsync(link, text, ct);
        _log.LogInformation("{Model}: з'єднання з коннектором встановлено ({Endpoint})", _o.Profile.Model, client.Client.RemoteEndPoint);
        var reader = Task.Run(async () =>
        {
            try { await link.RunReaderAsync(ct); }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException or SocketException) { }
            finally { cts.Cancel(); }
        }, CancellationToken.None);
        try { await WorkLoopAsync(link, ct); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException or SocketException) { }
        cts.Cancel();
        try { await reader; } catch { }
        _log.LogInformation("{Model}: з'єднання з коннектором закрито", _o.Profile.Model);
    }

    private Task OnMessageAsync(IDeviceLink link, string text, CancellationToken ct)
    {
        if (_dialect is MindrayHl7Dialect hl7 && link is MllpDeviceLink mllp && Hl7IsDsr(text))
            _ = mllp.WriteAsync(hl7.BuildDsrAck(text, DateTime.Now), ct);
        var orders = _dialect.ParseOrders(text);
        foreach (var o in orders)
        {
            if (_worklist.Any(w => string.Equals(w.Barcode, o.Barcode, StringComparison.OrdinalIgnoreCase))) continue;
            if (_o.Mode == "download" && !_known.TryAdd(o.Barcode, DateTime.UtcNow)) continue;
            _worklist.Enqueue(o);
            Interlocked.Increment(ref Stats.OrdersReceived);
            _log.LogInformation("{Model}: отримано замовлення {Barcode}: {Codes}", _o.Profile.Model, o.Barcode, string.Join(",", o.Codes));
        }
        _awaitingOrders = false;
        return Task.CompletedTask;
    }

    private static bool Hl7IsDsr(string text) => text.Contains("|DSR^Q03|", StringComparison.Ordinal);

    private volatile bool _awaitingOrders;

    private bool HasQcLevels => _o.QcSource != null || _o.Profile.QcLevels.Count + (_o.QcLots?.Count ?? 0) > 0;

    private async Task WorkLoopAsync(IDeviceLink link, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var nextRun = now;
        var interval = _o.QcSchedule == null && _o.QcMin > 0;
        var nextQc = interval ? (_o.QcAndStatusOnConnect ? now : now.AddMinutes(_o.QcMin)) : DateTime.MaxValue;
        if (_o.QcSchedule != null && (_nextScheduledQc == null || now - _nextScheduledQc > TimeSpan.FromHours(2)))
            _nextScheduledQc = _o.QcSchedule.NextAfter(now); // пропущений (прилад був без зв'язку довше 2 год) контроль не доганяється
        var nextStatus = _o.StatusMin > 0 ? (_o.QcAndStatusOnConnect ? now : now.AddMinutes(_o.StatusMin)) : DateTime.MaxValue;
        var queryDeadline = DateTime.MinValue;
        while (!ct.IsCancellationRequested)
        {
            now = DateTime.UtcNow;
            if (IsOffline) { _log.LogInformation("{Model}: прилад вимкнено (без зв'язку до {Until:HH:mm} UTC)", _o.Profile.Model, OfflineUntil); return; }
            if (_pendingStatus is { } error)
            {
                _pendingStatus = null;
                await SendStatusAsync(link, ct, "ERROR", "E-HW", error);
            }
            else if (now >= nextStatus)
            {
                await SendStatusAsync(link, ct);
                nextStatus = now.AddMinutes(_o.StatusMin);
            }
            else if (_qcNow && HasQcLevels)
            {
                _qcNow = false;
                await SendQcRunAsync(link, allLevels: true, fail: ConsumeFailNext(), now, ct);
            }
            else if (_o.QcSchedule != null && _nextScheduledQc is { } slot && now >= slot && HasQcLevels)
            {
                var fail = _o.QcSchedule.IsFailRun(slot) | ConsumeFailNext();
                _nextScheduledQc = _o.QcSchedule.NextAfter(slot);
                await SendQcRunAsync(link, allLevels: true, fail, slot, ct);
            }
            else if (interval && now >= nextQc && HasQcLevels)
            {
                await SendQcRunAsync(link, allLevels: false, fail: ConsumeFailNext(), now, ct);
                nextQc = now.AddMinutes(_o.QcMin);
            }
            else if (now >= nextRun && _worklist.TryDequeue(out var order))
            {
                await RunOrderAsync(link, order, ct);
                nextRun = DateTime.UtcNow.AddSeconds(_o.RunSec);
            }
            else if (_o.Mode == "query" && (!_awaitingOrders || now > queryDeadline) && _tubes.TryDequeue(out var tube))
            {
                _awaitingOrders = true;
                queryDeadline = now.Add(_o.ProtocolTimeout * 2);
                Interlocked.Increment(ref Stats.Queries);
                _log.LogInformation("{Model}: запит замовлення для пробірки {Barcode}", _o.Profile.Model, tube);
                await link.SendAsync(_dialect.BuildQuery(tube, NextSeq(), DateTime.Now), ct);
            }
            await Task.Delay(200, ct);
        }
    }

    private bool ConsumeFailNext()
    {
        if (!_failNext) return false;
        _failNext = false;
        return true;
    }

    private int NextSeq() => Interlocked.Increment(ref _seq);

    private async Task RunOrderAsync(IDeviceLink link, DeviceOrder order, CancellationToken ct)
    {
        foreach (var r in _reagents.Keys.ToList()) _reagents[r] = Math.Max(0, _reagents[r] - 1);
        if (Volatile.Read(ref _sampleErrors) > 0 && Interlocked.Decrement(ref _sampleErrors) >= 0)
        {
            // помилка проби: прилад не видає результатів і повідомляє стан «помилка»; пробірка лишається на ЛІС у роботі
            Interlocked.Increment(ref Stats.SampleErrors);
            _log.LogInformation("{Model}: помилка проби {Barcode} — згусток, результатів немає", _o.Profile.Model, order.Barcode);
            await SendStatusAsync(link, ct, "ERROR", "S-CLOT", $"Sample error {order.Barcode}: clot detected");
            return;
        }
        var readings = MeasureOrder(order.Codes);
        if (readings.Count == 0)
        {
            _log.LogInformation("{Model}: у замовленні {Barcode} лише розрахункові індекси — результатів приладу немає", _o.Profile.Model, order.Barcode);
            return;
        }
        if (await link.SendAsync(_dialect.BuildResults(order, readings, NextSeq(), DateTime.Now), ct))
        {
            Interlocked.Increment(ref Stats.ResultsSent);
            _log.LogInformation("{Model}: результати {Barcode} відправлено ({Count} показн.)", _o.Profile.Model, order.Barcode, readings.Count);
        }
        else
        {
            // ЛІС не підтвердила — пробірка повертається в чергу
            _worklist.Enqueue(order);
        }
    }

    private static readonly string[] CbcCodes = { "RBC", "HGB", "HCT", "MCV", "MCH", "MCHC" };

    /// <summary>
    /// Значення каналів замовлення. Розрахункові індекси (DerivedCodes) пропускаються, якщо не задано SendDerived.
    /// Гематологія: еритроцитарні показники узгоджені між собою (HGB, RBC, HCT і прихований MCV/MCHC), щоб розраховані ЛІС
    /// індекси MCV = HCT·10/RBC, MCH = HGB/RBC, MCHC = HGB/HCT лишалися правдоподібними.
    /// </summary>
    public IReadOnlyList<DeviceReading> MeasureOrder(IReadOnlyList<string> codes)
    {
        var send = codes.Where(c => _o.SendDerived || !_o.Profile.IsDerived(c)).ToList();
        Dictionary<string, double>? cbc = null;
        if (_o.Profile.DerivedCodes.Count > 0 && send.Any(c => CbcCodes.Contains(c, StringComparer.OrdinalIgnoreCase)))
        {
            var hgb = double.Parse(Measure("HGB").Value, CultureInfo.InvariantCulture);
            var mcv = _rnd.NextDouble() < 0.08 ? 70 + _rnd.NextDouble() * 9 : 83 + _rnd.NextDouble() * 13;
            var mchc = 322 + _rnd.NextDouble() * 24;
            var mch = mcv * mchc / 1000;
            var rbc = hgb / mch;
            var hct = rbc * mcv / 10;
            cbc = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { ["HGB"] = hgb, ["RBC"] = rbc, ["HCT"] = hct, ["MCV"] = mcv, ["MCH"] = mch, ["MCHC"] = mchc };
        }
        return send.Select(c => cbc != null && cbc.TryGetValue(c, out var v) ? Reading(c, v) : Measure(c)).ToList();
    }

    private DeviceReading Reading(string code, double value)
    {
        var spec = _o.Profile.Channel(code) ?? new ChannelSpec(code, "", 1, 10, 2);
        var v = Math.Max(0, Math.Round(value, spec.Decimals));
        var flag = v < spec.Low ? "L" : v > spec.High ? "H" : "N";
        return new DeviceReading(code, v.ToString("F" + spec.Decimals, CultureInfo.InvariantCulture), spec.Unit, flag, spec.Low, spec.High);
    }

    /// <summary>Правдоподібне значення каналу: здебільшого в межах норми, зрідка — нижче/вище (прапорець L/H).</summary>
    public DeviceReading Measure(string code)
    {
        var spec = _o.Profile.Channel(code) ?? new ChannelSpec(code, "", 1, 10, 2);
        var span = spec.High - spec.Low;
        var roll = _rnd.NextDouble();
        double v; string flag;
        if (roll < 0.08 && spec.Low > 0) { v = spec.Low - span * (0.05 + _rnd.NextDouble() * 0.2); flag = "L"; }
        else if (roll < 0.16) { v = spec.High + span * (0.05 + _rnd.NextDouble() * 0.3); flag = "H"; }
        else { v = spec.Low + span * (0.1 + _rnd.NextDouble() * 0.8); flag = "N"; }
        v = Math.Max(0, Math.Round(v, spec.Decimals));
        if (flag == "L" && v >= spec.Low) flag = "N";
        if (flag == "H" && v <= spec.High) flag = "N";
        return new DeviceReading(code, v.ToString("F" + spec.Decimals, CultureInfo.InvariantCulture), spec.Unit, flag, spec.Low, spec.High);
    }

    // ------------------------------------------------------------------ контроль якості

    /// <summary>Рівні контролю: з ЛІС (QcSource), з аргументу --qc-lots або з профілю.</summary>
    private async Task<IReadOnlyList<QcLevelSpec>> QcLevelsAsync(CancellationToken ct)
    {
        if (_o.QcSource != null)
        {
            try { _lastQcLevels = await _o.QcSource(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { _log.LogWarning("{Model}: лоти контролю з ЛІС недоступні ({Error}), використано останній відомий перелік", _o.Profile.Model, ex.Message); }
            if (_lastQcLevels.Count == 0) _log.LogWarning("{Model}: у ЛІС немає активних контрольних матеріалів приладу — контроль пропущено", _o.Profile.Model);
            return _lastQcLevels;
        }
        return _o.QcLots is { Count: > 0 } lots
            ? lots.Select(l => _o.Profile.QcLevels.FirstOrDefault(q => q.Lot == l) ?? new QcLevelSpec(l, _o.Profile.Channels.Take(4).ToDictionary(c => c.Code, c => ((c.Low + c.High) / 2, (c.High - c.Low) / 20)))).ToList()
            : _o.Profile.QcLevels.ToList();
    }

    /// <summary>Серія контролю: усі рівні (розклад, «ВКЯ зараз») або наступний рівень по колу (інтервал). Провал — на першому рівні.</summary>
    private async Task SendQcRunAsync(IDeviceLink link, bool allLevels, bool fail, DateTime at, CancellationToken ct)
    {
        var levels = await QcLevelsAsync(ct);
        if (levels.Count == 0) return;
        var run = allLevels ? levels : new[] { levels[_qcIndex++ % levels.Count] };
        var day = _o.QcSchedule?.DayNumber(at) ?? at.Date.Ticks / TimeSpan.TicksPerDay;
        for (var i = 0; i < run.Count; i++)
        {
            var failLevel = fail && i == 0;
            var readings = BuildQcReadings(run[i], failLevel, day);
            if (readings.Count == 0) continue;
            if (await link.SendAsync(_dialect.BuildQc(run[i].Lot, readings, NextSeq(), DateTime.Now), ct))
            {
                Interlocked.Increment(ref Stats.QcSent);
                if (failLevel) Interlocked.Increment(ref Stats.QcFailedSent);
                _log.LogInformation("{Model}: контроль якості, лот {Lot} ({Count} показн.){Fail}", _o.Profile.Model, run[i].Lot, readings.Count,
                    failLevel ? " — навмисний провал 1_3s (" + readings.First(r => r.Flag != "N").Code + ")" : "");
            }
        }
    }

    /// <summary>
    /// Значення контролю: z у межах ±NormalZLimit SD (без випадкових відхилень за правилами-відмовами). Провал — один показник
    /// (за номером доби) на ±FailZ SD, знак чергується по днях.
    /// </summary>
    public IReadOnlyList<DeviceReading> BuildQcReadings(QcLevelSpec level, bool fail, long day)
    {
        var codes = level.Targets.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        var failCode = fail && codes.Count > 0 ? codes[(int)(Math.Abs(day) % codes.Count)] : null;
        return codes.Select(code =>
        {
            var (mean, sd) = level.Targets[code];
            var spec = _o.Profile.Channel(code);
            var decimals = Math.Max(spec?.Decimals ?? 2, Decimals(sd));
            var isFail = string.Equals(code, failCode, StringComparison.OrdinalIgnoreCase);
            var z = isFail ? (day % 2 == 0 ? FailZ : -FailZ) : Math.Clamp(Gaussian(), -NormalZLimit, NormalZLimit);
            var v = Math.Round(mean + z * sd, decimals);
            var flag = isFail ? (z > 0 ? "H" : "L") : "N";
            return new DeviceReading(code, v.ToString(CultureInfo.InvariantCulture), spec?.Unit ?? "", flag, mean - 2 * sd, mean + 2 * sd);
        }).ToList();
    }

    /// <summary>Знаків після коми, щоб округлення не з'їдало SD (SD 0.012 → 3 знаки).</summary>
    private static int Decimals(double sd)
    {
        if (sd <= 0) return 1;
        var d = (int)Math.Ceiling(-Math.Log10(sd)) + 1;
        return Math.Clamp(d, 1, 6);
    }

    private async Task SendStatusAsync(IDeviceLink link, CancellationToken ct, string? forceState = null, string? forceCode = null, string? forceText = null)
    {
        var reagents = _reagents.Select(r => new DeviceReagent(r.Key, Math.Round(r.Value * 100.0 / ReagentCapacity, 1), r.Value, ReagentCapacity)).ToList();
        var low = reagents.Where(r => r.Percent < 10).ToList();
        var (state, code, text) = forceState != null
            ? (forceState, forceCode ?? "E", forceText ?? "Error")
            : low.Count > 0
                ? ("WARNING", "R-LOW", "Reagent low: " + string.Join(", ", low.Select(r => r.Name)))
                : ("OK", "0000", "Ready");
        if (await link.SendAsync(_dialect.BuildStatus(state, code, text, reagents, NextSeq(), DateTime.Now), ct))
        {
            Interlocked.Increment(ref Stats.StatusSent);
            _log.LogInformation("{Model}: стан {State} ({Text})", _o.Profile.Model, state, text);
        }
        // Оператор замінює реагент після попередження
        if (forceState == null) foreach (var r in low) _reagents[r.Name] = ReagentCapacity;
    }

    private double Gaussian()
    {
        var u1 = 1.0 - _rnd.NextDouble();
        var u2 = _rnd.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }
}
