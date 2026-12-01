// =============================================================================
// MedLink LIS Analyzer Connector — канальний рівень емулятора приладу:
// ASTM E1381 (ENQ/ACK/NAK/EOT, кадри STX…ETX/ETB + контрольна сума, повтори) та HL7 MLLP.
// Прилад тут — сторона «instrument»: при контенції ENQ↔ENQ ЛІС поступається приладу.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Text;
using MedLink.LIS.Core.Protocols;

namespace MedLink.LabConnector.Emulator;

/// <summary>Канал обміну з ЛІС (коннектором) поверх відкритого потоку.</summary>
public interface IDeviceLink
{
    /// <summary>Повне вхідне повідомлення від ЛІС (ASTM — записи, розділені CR; HL7 — сегменти).</summary>
    event Func<string, Task>? MessageReceived;
    /// <summary>Відправити повідомлення; true — ЛІС підтвердила прийом.</summary>
    Task<bool> SendAsync(IReadOnlyList<string> recordsOrSegments, CancellationToken ct);
    /// <summary>Цикл читання потоку (завершується при розриві з'єднання).</summary>
    Task RunReaderAsync(CancellationToken ct);
    bool IsBusy { get; }
}

/// <summary>ASTM E1381 з боку приладу.</summary>
public sealed class AstmDeviceLink : IDeviceLink
{
    private readonly Stream _stream;
    private readonly ILogger _log;
    private readonly TimeSpan _timeout;
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly List<byte> _frame = new();
    private readonly List<AstmFrame> _frames = new();
    private bool _inFrame, _terminator, _receiving;
    private TaskCompletionSource<byte>? _waiter;
    private static readonly Encoding Latin1 = Encoding.Latin1;

    public AstmDeviceLink(Stream stream, ILogger log, TimeSpan? timeout = null)
    {
        _stream = stream;
        _log = log;
        _timeout = timeout ?? TimeSpan.FromSeconds(15);
    }

    public event Func<string, Task>? MessageReceived;
    public bool IsBusy => _receiving || _sendGate.CurrentCount == 0;
    /// <summary>Кількість отриманих кадрів із помилкою контрольної суми (відповідь NAK).</summary>
    public int NakSent { get; private set; }

    public async Task RunReaderAsync(CancellationToken ct)
    {
        var buf = new byte[4096];
        while (!ct.IsCancellationRequested)
        {
            int n = await _stream.ReadAsync(buf, ct);
            if (n <= 0) break;
            for (int i = 0; i < n; i++) await OnByteAsync(buf[i], ct);
        }
        Interlocked.Exchange(ref _waiter, null)?.TrySetResult(0);
    }

    private async Task OnByteAsync(byte b, CancellationToken ct)
    {
        if (_inFrame)
        {
            _frame.Add(b);
            if (b is AstmControl.ETX or AstmControl.ETB) _terminator = true;
            else if (_terminator && b == AstmControl.LF)
            {
                var parsed = AstmFrameCodec.ParseFrame(_frame.ToArray(), true, Latin1);
                _frame.Clear(); _inFrame = false; _terminator = false;
                if (parsed.ChecksumOk) { _frames.Add(parsed); await WriteAsync(AstmControl.ACK, ct); }
                else { NakSent++; _log.LogWarning("Кадр від ЛІС з помилкою: {Error} — NAK", parsed.Error); await WriteAsync(AstmControl.NAK, ct); }
            }
            return;
        }
        switch (b)
        {
            case AstmControl.ENQ:
                if (_waiter != null && _sendGate.CurrentCount == 0 && !_receiving)
                {
                    // Контенція: прилад має пріоритет, ЛІС поступиться й відповість ACK на наш ENQ
                    _log.LogDebug("Контенція ENQ↔ENQ: чекаємо, поки ЛІС поступиться");
                    return;
                }
                _receiving = true;
                _frames.Clear();
                await WriteAsync(AstmControl.ACK, ct);
                break;
            case AstmControl.STX:
                if (!_receiving) return;
                _inFrame = true; _terminator = false;
                _frame.Clear(); _frame.Add(b);
                break;
            case AstmControl.EOT:
                if (_receiving)
                {
                    _receiving = false;
                    var text = AstmFrameCodec.AssembleMessage(_frames);
                    _frames.Clear();
                    if (text.Length > 0 && MessageReceived != null) await MessageReceived(text);
                }
                else Interlocked.Exchange(ref _waiter, null)?.TrySetResult(b);
                break;
            case AstmControl.ACK:
            case AstmControl.NAK:
                Interlocked.Exchange(ref _waiter, null)?.TrySetResult(b);
                break;
        }
    }

    private async Task WriteAsync(byte b, CancellationToken ct) => await WriteAsync(new[] { b }, ct);

    private async Task WriteAsync(byte[] bytes, CancellationToken ct)
    {
        await _writeGate.WaitAsync(ct);
        try { await _stream.WriteAsync(bytes, ct); await _stream.FlushAsync(ct); }
        finally { _writeGate.Release(); }
    }

    private async Task<byte> SendAndWaitAsync(byte[] bytes, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<byte>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _waiter, tcs);
        await WriteAsync(bytes, ct);
        var done = await Task.WhenAny(tcs.Task, Task.Delay(_timeout, ct));
        Interlocked.CompareExchange(ref _waiter, null, tcs);
        return done == tcs.Task ? tcs.Task.Result : (byte)0;
    }

    public async Task<bool> SendAsync(IReadOnlyList<string> records, CancellationToken ct)
    {
        await _sendGate.WaitAsync(ct);
        try
        {
            // Лінію зайнято прийманням від ЛІС — чекаємо завершення
            for (int i = 0; i < 300 && _receiving; i++) await Task.Delay(100, ct);
            byte reply = 0;
            for (int attempt = 1; attempt <= 6 && reply != AstmControl.ACK; attempt++)
            {
                reply = await SendAndWaitAsync(new[] { AstmControl.ENQ }, ct);
                if (reply != AstmControl.ACK) await Task.Delay(TimeSpan.FromSeconds(Math.Min(10, attempt * 2)), ct);
            }
            if (reply != AstmControl.ACK) { _log.LogWarning("ЛІС не підтвердила ENQ — повідомлення не відправлено"); return false; }
            foreach (var frame in AstmFrameCodec.BuildFrames(records))
            {
                var bytes = Latin1.GetBytes(frame);
                byte r = 0;
                for (int attempt = 1; attempt <= 6 && r != AstmControl.ACK; attempt++)
                {
                    r = await SendAndWaitAsync(bytes, ct);
                    if (r == AstmControl.EOT) break;
                }
                if (r != AstmControl.ACK)
                {
                    await WriteAsync(AstmControl.EOT, ct);
                    _log.LogWarning("Кадр не підтверджено ЛІС — передачу перервано");
                    return false;
                }
            }
            await WriteAsync(AstmControl.EOT, ct);
            return true;
        }
        finally { _sendGate.Release(); }
    }
}

/// <summary>HL7 v2 поверх MLLP (VT … FS CR) з боку приладу: підтвердження ACK очікуються на власні повідомлення.</summary>
public sealed class MllpDeviceLink : IDeviceLink
{
    private readonly Stream _stream;
    private readonly ILogger _log;
    private readonly TimeSpan _timeout;
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private TaskCompletionSource<bool>? _ackWaiter;
    private string? _awaitedControlId;

    public MllpDeviceLink(Stream stream, ILogger log, TimeSpan? timeout = null)
    {
        _stream = stream;
        _log = log;
        _timeout = timeout ?? TimeSpan.FromSeconds(15);
    }

    public event Func<string, Task>? MessageReceived;
    public bool IsBusy => _sendGate.CurrentCount == 0;

    public async Task RunReaderAsync(CancellationToken ct)
    {
        var buf = new byte[8192];
        var pending = new List<byte>();
        while (!ct.IsCancellationRequested)
        {
            int n = await _stream.ReadAsync(buf, ct);
            if (n <= 0) break;
            pending.AddRange(buf.AsSpan(0, n).ToArray());
            var (messages, remainder) = MllpCodec.ExtractBlocks(pending.ToArray());
            pending.Clear();
            pending.AddRange(remainder);
            foreach (var m in messages)
            {
                var text = Encoding.UTF8.GetString(m).Trim('\r', '\n');
                var msg = Hl7Parser.Parse(text);
                // ACK — підтвердження; QCK^Q02 — підтвердження запиту QRY^Q02 (замовлення далі приходять DSR^Q03)
                if (msg.MessageCode is "ACK" or "QCK")
                {
                    var ackFor = msg.First("MSA")?.Field(2) ?? "";
                    var ok = (msg.First("MSA")?.Field(1) ?? "") is "AA" or "CA";
                    if (_awaitedControlId == null || ackFor == _awaitedControlId || ackFor.Length == 0)
                        Interlocked.Exchange(ref _ackWaiter, null)?.TrySetResult(ok);
                    continue;
                }
                if (MessageReceived != null) await MessageReceived(text);
            }
        }
        Interlocked.Exchange(ref _ackWaiter, null)?.TrySetResult(false);
    }

    /// <summary>Відправка без очікування ACK (відповіді приладу на повідомлення ЛІС, напр. ACK^Q03).</summary>
    public async Task WriteAsync(string message, CancellationToken ct)
    {
        await _writeGate.WaitAsync(ct);
        try { await _stream.WriteAsync(MllpCodec.Wrap(message), ct); await _stream.FlushAsync(ct); }
        finally { _writeGate.Release(); }
    }

    public async Task<bool> SendAsync(IReadOnlyList<string> segments, CancellationToken ct)
    {
        await _sendGate.WaitAsync(ct);
        try
        {
            var message = string.Join("\r", segments.Select(s => s.TrimEnd('\r'))) + "\r";
            _awaitedControlId = Hl7Parser.Parse(message).MessageControlId;
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Interlocked.Exchange(ref _ackWaiter, tcs);
            await WriteAsync(message, ct);
            var done = await Task.WhenAny(tcs.Task, Task.Delay(_timeout, ct));
            Interlocked.CompareExchange(ref _ackWaiter, null, tcs);
            if (done != tcs.Task) { _log.LogWarning("ЛІС не надіслала ACK на {Id}", _awaitedControlId); return false; }
            return tcs.Task.Result;
        }
        finally { _sendGate.Release(); }
    }
}
