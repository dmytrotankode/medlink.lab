// =============================================================================
// MedLink LIS Analyzer Connector — емулятор приладу для стенду та інтеграційних тестів.
// Говорить справжнім протоколом (ASTM E1381/E1394 або HL7/MLLP) з коннектором по TCP:
//   • режим query — «завантажена пробірка» → запит замовлення за штрихкодом → замовлення від ЛІС;
//   • режим download — прийом пакетів замовлень, які коннектор вичитує з черги ЛІС;
//   • виконання замовлень із правдоподібними значеннями за каналами приладу → результати;
//   • періодичні результати контролю якості (лоти профілю) і повідомлення стану (рівні реагентів).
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
    /// <summary>Інтервал контролю якості, хв (0 — вимкнено).</summary>
    public double QcMin { get; init; } = 30;
    /// <summary>Інтервал повідомлення стану, хв (0 — вимкнено).</summary>
    public double StatusMin { get; init; } = 10;
    /// <summary>Перше повідомлення контролю/стану — одразу після підключення.</summary>
    public bool QcAndStatusOnConnect { get; init; } = true;
    public IReadOnlyList<string>? QcLots { get; init; }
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
    public int StatusSent;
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
    private int _seq;
    private int _qcIndex;

    public DeviceEmulator(DeviceEmulatorOptions options, ILogger logger)
    {
        _o = options;
        _dialect = DeviceDialect.For(options.Profile);
        _log = logger;
        _rnd = options.Seed is { } s ? new Random(s) : new Random();
        foreach (var r in options.Profile.Reagents) _reagents[r] = ReagentCapacity;
    }

    private const int ReagentCapacity = 1000;

    public DeviceEmulatorStats Stats { get; } = new();

    /// <summary>Завантажити пробірки вручну (режим query).</summary>
    public void LoadTubes(IEnumerable<string> barcodes)
    {
        foreach (var b in barcodes.Select(x => x.Trim()).Where(x => x.Length > 0))
            if (_known.TryAdd(b, DateTime.UtcNow)) _tubes.Enqueue(b);
    }

    public async Task RunAsync(CancellationToken ct)
    {
        var feed = _o.TubeFeed != null ? Task.Run(() => FeedLoopAsync(ct), ct) : Task.CompletedTask;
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
                        using var client = await listener.AcceptTcpClientAsync(ct);
                        await RunConnectionAsync(client, ct);
                    }
                }
                finally { listener.Stop(); }
            }
            else
            {
                while (!ct.IsCancellationRequested)
                {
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

    private async Task WorkLoopAsync(IDeviceLink link, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var nextRun = now;
        var nextQc = _o.QcMin > 0 ? (_o.QcAndStatusOnConnect ? now : now.AddMinutes(_o.QcMin)) : DateTime.MaxValue;
        var nextStatus = _o.StatusMin > 0 ? (_o.QcAndStatusOnConnect ? now : now.AddMinutes(_o.StatusMin)) : DateTime.MaxValue;
        var queryDeadline = DateTime.MinValue;
        while (!ct.IsCancellationRequested)
        {
            now = DateTime.UtcNow;
            if (now >= nextStatus)
            {
                await SendStatusAsync(link, ct);
                nextStatus = now.AddMinutes(_o.StatusMin);
            }
            else if (now >= nextQc && _o.Profile.QcLevels.Count + (_o.QcLots?.Count ?? 0) > 0)
            {
                await SendQcAsync(link, ct);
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

    private int NextSeq() => Interlocked.Increment(ref _seq);

    private async Task RunOrderAsync(IDeviceLink link, DeviceOrder order, CancellationToken ct)
    {
        var readings = order.Codes.Select(Measure).ToList();
        foreach (var r in _reagents.Keys.ToList()) _reagents[r] = Math.Max(0, _reagents[r] - 1);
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

    private async Task SendQcAsync(IDeviceLink link, CancellationToken ct)
    {
        var levels = _o.QcLots is { Count: > 0 } lots
            ? lots.Select(l => _o.Profile.QcLevels.FirstOrDefault(q => q.Lot == l) ?? new QcLevelSpec(l, _o.Profile.Channels.Take(4).ToDictionary(c => c.Code, c => ((c.Low + c.High) / 2, (c.High - c.Low) / 20)))).ToList()
            : _o.Profile.QcLevels.ToList();
        if (levels.Count == 0) return;
        var level = levels[_qcIndex++ % levels.Count];
        var readings = level.Targets.Select(t =>
        {
            var spec = _o.Profile.Channel(t.Key);
            var decimals = spec?.Decimals ?? 2;
            var z = Math.Clamp(Gaussian(), -2.2, 2.2);
            var v = Math.Round(t.Value.Mean + z * t.Value.Sd, Math.Max(decimals, 1));
            return new DeviceReading(t.Key, v.ToString(CultureInfo.InvariantCulture), spec?.Unit ?? "", "N", t.Value.Mean - 2 * t.Value.Sd, t.Value.Mean + 2 * t.Value.Sd);
        }).ToList();
        if (await link.SendAsync(_dialect.BuildQc(level.Lot, readings, NextSeq(), DateTime.Now), ct))
        {
            Interlocked.Increment(ref Stats.QcSent);
            _log.LogInformation("{Model}: контроль якості, лот {Lot} ({Count} показн.)", _o.Profile.Model, level.Lot, readings.Count);
        }
    }

    private async Task SendStatusAsync(IDeviceLink link, CancellationToken ct)
    {
        var reagents = _reagents.Select(r => new DeviceReagent(r.Key, Math.Round(r.Value * 100.0 / ReagentCapacity, 1), r.Value, ReagentCapacity)).ToList();
        var low = reagents.Where(r => r.Percent < 10).ToList();
        var (state, code, text) = low.Count > 0
            ? ("WARNING", "R-LOW", "Reagent low: " + string.Join(", ", low.Select(r => r.Name)))
            : ("OK", "0000", "Ready");
        if (await link.SendAsync(_dialect.BuildStatus(state, code, text, reagents, NextSeq(), DateTime.Now), ct))
        {
            Interlocked.Increment(ref Stats.StatusSent);
            _log.LogInformation("{Model}: стан {State} ({Text})", _o.Profile.Model, state, text);
        }
        // Оператор замінює реагент після попередження
        foreach (var r in low) _reagents[r.Name] = ReagentCapacity;
    }

    private double Gaussian()
    {
        var u1 = 1.0 - _rnd.NextDouble();
        var u2 = _rnd.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }
}
