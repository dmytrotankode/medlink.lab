// =============================================================================
// MedLink LIS Analyzer Connector — конвеєр результатів: розібране повідомлення →
// мапінг parameterMap (factor/offset/unit) → POST /connector/results; при помилці —
// офлайн-буфер. Журнал обміну → /connector/messages (+ буфер) та data/logs/raw-*.
// Також реалізує IOrderSource (замовлення із сервера).
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Globalization;
using System.Text.Json;
using MedLink.LabConnector.Logging;
using MedLink.LabConnector.Server;
using MedLink.LabConnector.Services;
using MedLink.LabConnector.Sessions;
using MedLink.LabConnector.Status;
using MedLink.LabConnector.Storage;
using MedLink.LIS.Core.Contracts;
using MedLink.LIS.Core.Protocols;

namespace MedLink.LabConnector.Pipeline;

public sealed class ResultPipeline : IInboundSink, IOrderSource
{
    private readonly LisApiClient _api;
    private readonly OfflineBuffer _buffer;
    private readonly StatusState _status;
    private readonly RawTrafficLog _rawLog;
    private readonly ILogger<ResultPipeline> _logger;

    /// <summary>FR-TND-033: зіставлення результатів, що прийшли за позицією стійки, зі штрихкодом відсканованої пробірки.</summary>
    public Scanner.IBarcodeResolver? BarcodeResolver { get; set; }

    public ResultPipeline(LisApiClient api, OfflineBuffer buffer, StatusState status, RawTrafficLog rawLog, ILogger<ResultPipeline> logger)
    {
        _api = api;
        _buffer = buffer;
        _status = status;
        _rawLog = rawLog;
        _logger = logger;
    }

    // ------------------------------------------------------------ IOrderSource

    public async Task<AnalyzerOrderDto?> GetByBarcodeAsync(string barcode, AnalyzerConfigDto cfg, CancellationToken ct)
    {
        if (!_api.IsConfigured) { _logger.LogWarning("[{Code}] сервер не налаштовано — замовлення за {Barcode} недоступне", cfg.Code, barcode); return null; }
        return await _api.GetOrderByBarcodeAsync(barcode, cfg.AnalyzerId, ct);
    }

    public async Task<IReadOnlyList<AnalyzerOrderDto>> GetPendingAsync(AnalyzerConfigDto cfg, CancellationToken ct)
    {
        if (!_api.IsConfigured) return Array.Empty<AnalyzerOrderDto>();
        return await _api.GetPendingOrdersAsync(cfg.AnalyzerId, ct);
    }

    /// <summary>FR-TND-034: повідомляє сервер про передачу завдань приладу; при недоступному сервері — через офлайн-буфер.</summary>
    public async Task OnDispatchedAsync(AnalyzerConfigDto cfg, IReadOnlyList<string> barcodes, DateTime at, CancellationToken ct)
    {
        if (barcodes.Count == 0 || !_api.IsConfigured) return;
        var dto = new AnalyzerOrderDispatchedDto { AnalyzerId = cfg.AnalyzerId, DispatchedAt = at, Barcodes = barcodes.ToList() };
        try { await _api.PostDispatchedAsync(dto, ct); }
        catch (Exception ex)
        {
            await _buffer.EnqueueAsync("dispatch", "connector/orders/dispatched", cfg.AnalyzerId, JsonSerializer.Serialize(dto, LisApiClient.Json), ex.Message, CancellationToken.None);
            _status.BufferedCount = _buffer.Count;
        }
    }

    // ------------------------------------------------------------ IInboundSink

    public async Task OnInboundAsync(AnalyzerConfigDto cfg, string raw, AnalyzerInboundMessage parsed, CancellationToken ct)
    {
        var error = parsed.Warnings.Count > 0 ? string.Join("; ", parsed.Warnings) : null;
        bool parsedOk = parsed.Kind != InboundMessageKind.Other || parsed.Warnings.Count == 0;
        var kind = parsed.Kind.ToString();
        _status.LogRaw(cfg, "IN", raw, parsedOk, kind, parsed.Results.Count, error);
        _logger.LogInformation("[{Code}] ← {Kind}: штрихкоди [{Barcodes}], результатів {Count}{Warn}", cfg.Code, kind, string.Join(",", parsed.Barcodes), parsed.Results.Count, error != null ? ", попередження: " + error : "");

        // Журнал обміну на сервер (не блокує обробку результатів)
        var log = new AnalyzerMessageLogDto
        {
            AnalyzerId = cfg.AnalyzerId,
            Direction = "IN",
            Protocol = cfg.Protocol,
            RawText = raw,
            ReceivedAt = DateTime.UtcNow,
            ParsedOk = parsedOk,
            ResultsCount = parsed.Results.Count,
            Error = error,
            MessageKey = MessageKeys.Compute(cfg.AnalyzerId, raw),
        };
        _ = PostMessageOrBufferAsync(cfg, log, ct);

        if (parsed.Kind == InboundMessageKind.Results && parsed.Results.Count > 0)
        {
            ResolveByPosition(cfg, parsed);
            await PostResultsAsync(cfg, parsed, ct, log.MessageKey);
        }
        if (parsed.DeviceStatus != null) await PostDeviceStatusAsync(cfg, parsed.DeviceStatus, ct);
    }

    /// <summary>Технічний стан приладу з протоколу → POST /connector/device-status; при недоступному сервері — через офлайн-буфер.</summary>
    public async Task PostDeviceStatusAsync(AnalyzerConfigDto cfg, ConnectorDeviceStatusDto status, CancellationToken ct)
    {
        status.AnalyzerId = cfg.AnalyzerId;
        status.At ??= DateTime.UtcNow;
        _logger.LogInformation("[{Code}] стан приладу: {State}{Code2}{Message}", cfg.Code, status.State, status.Code is { } c ? " " + c : "", status.Message is { } m ? " — " + m : "");
        if (!_api.IsConfigured) return;
        try { await _api.PostDeviceStatusAsync(status, ct); }
        catch (HttpRequestException ex) when (ex.StatusCode is { } code && BufferRetryService.IsPermanentRejection(code))
        {
            _logger.LogWarning("[{Code}] сервер відхилив стан приладу: {Error}", cfg.Code, ex.Message);
        }
        catch (Exception ex)
        {
            await _buffer.EnqueueAsync("device-status", "connector/device-status", cfg.AnalyzerId, JsonSerializer.Serialize(status, LisApiClient.Json), ex.Message, CancellationToken.None);
            _status.BufferedCount = _buffer.Count;
        }
    }

    /// <summary>FR-TND-033: прилад без зчитувача повертає ідентифікатор позиції замість штрихкоду — підставляємо штрихкод пробірки зі стійки.</summary>
    private void ResolveByPosition(AnalyzerConfigDto cfg, AnalyzerInboundMessage parsed)
    {
        if (cfg.Scanner == null || BarcodeResolver == null) return;
        foreach (var r in parsed.Results)
        {
            var token = string.IsNullOrWhiteSpace(r.Barcode) ? parsed.SamplePosition : r.Barcode;
            if (token != null && BarcodeResolver.TryResolve(cfg.AnalyzerId, token, out var barcode))
            {
                _logger.LogInformation("[{Code}] результат за позицією {Token} → штрихкод {Barcode}", cfg.Code, token, barcode);
                r.Barcode = barcode;
            }
        }
    }

    public void OnOutbound(AnalyzerConfigDto cfg, string raw, string? note = null)
    {
        _status.LogRaw(cfg, "OUT", raw, true, note);
        _status.Update(cfg.AnalyzerId, s => s.OrdersSent++);
        _logger.LogInformation("[{Code}] → {Note}: {Preview}", cfg.Code, note ?? "відправлено", StatusState.Preview(raw, 200));
        var log = new AnalyzerMessageLogDto { AnalyzerId = cfg.AnalyzerId, Direction = "OUT", Protocol = cfg.Protocol, RawText = raw, ReceivedAt = DateTime.UtcNow, ParsedOk = true, Error = note != null && note.StartsWith("НЕ ВІДПРАВЛЕНО") ? note : null };
        _ = PostMessageOrBufferAsync(cfg, log, CancellationToken.None);
    }

    public void OnError(AnalyzerConfigDto cfg, string error)
    {
        _status.SetError(cfg.AnalyzerId, error);
        _logger.LogWarning("[{Code}] помилка: {Error}", cfg.Code, error);
    }

    public void OnConnection(AnalyzerConfigDto cfg, bool connected)
    {
        _status.SetConnected(cfg.AnalyzerId, connected);
        _status.AddMessage(new MessageLogEntry { At = DateTime.UtcNow, AnalyzerId = cfg.AnalyzerId, AnalyzerCode = cfg.Code, Direction = "SYS", Protocol = cfg.Protocol, Preview = connected ? "Прилад підключено" : "Прилад відключено", ParsedOk = true });
    }

    public void OnRawTraffic(AnalyzerConfigDto cfg, string direction, string raw) => _rawLog.Write(cfg.Code, direction, raw);

    // ------------------------------------------------------------ журнал прийому (FR-CON-001)

    public async Task<long?> JournalInboundAsync(AnalyzerConfigDto cfg, string raw, CancellationToken ct)
    {
        var id = await _buffer.JournalInboundAsync(cfg.AnalyzerId, raw, ct);
        _status.InboundPendingCount = _buffer.InboundCount;
        return id;
    }

    public async Task CompleteInboundAsync(long journalId, CancellationToken ct)
    {
        await _buffer.CompleteInboundAsync(journalId, ct);
        _status.InboundPendingCount = _buffer.InboundCount;
    }

    /// <summary>
    /// Після перезапуску: повідомлення, які прилад уже отримав ACK, але конвеєр не встиг обробити (збій між ACK і записом
    /// результатів), розбираються і передаються в конвеєр повторно. Запити (QRY) не відтворюються — вони застаріли.
    /// Повертає кількість відтворених повідомлень.
    /// </summary>
    public async Task<int> ReplayJournalAsync(Func<string, AnalyzerConfigDto?> configFor, CancellationToken ct)
    {
        var done = 0;
        foreach (var item in await _buffer.PendingInboundAsync(500, ct))
        {
            var cfg = configFor(item.AnalyzerId);
            if (cfg == null)
            {
                _logger.LogWarning("Журнал прийому: аналізатор {AnalyzerId} відсутній у конфігурації — запис {Id} лишається", item.AnalyzerId, item.Id);
                continue;
            }
            AnalyzerInboundMessage parsed;
            try { parsed = MedLink.LIS.Core.Protocols.Parsers.ParserFactory.ForConfig(cfg).Parse(cfg, item.RawText); }
            catch (Exception ex) { parsed = AnalyzerInboundMessage.Other(item.RawText, "Парсер кинув виключення: " + ex.Message); }
            if (parsed.Kind == InboundMessageKind.Results)
            {
                await OnInboundAsync(cfg, item.RawText, parsed, ct);
                done++;
            }
            await CompleteInboundAsync(item.Id, ct);
        }
        if (done > 0) _logger.LogWarning("Журнал прийому: відтворено {Count} повідомлень, прийнятих до збою", done);
        return done;
    }

    // ------------------------------------------------------------ результати

    /// <summary>Будує пакет результатів із мапінгом параметрів.</summary>
    /// <summary>messageKey — сталий ключ сирого повідомлення (<see cref="MessageKeys.Compute"/>): повтор того самого повідомлення (відтворення журналу) дає той самий RawMessageId, і сервер його не застосовує вдруге.</summary>
    public static AnalyzerResultsBatchDto BuildBatch(AnalyzerConfigDto cfg, AnalyzerInboundMessage parsed, DateTime receivedAt, string? messageKey = null)
    {
        var batch = new AnalyzerResultsBatchDto { AnalyzerId = cfg.AnalyzerId, ReceivedAt = receivedAt, IsQc = parsed.IsQc, RawMessageId = messageKey ?? Guid.NewGuid().ToString("N"), ValuesConverted = true };
        var map = (cfg.ParameterMap ?? new()).Where(m => !string.IsNullOrWhiteSpace(m.AnalyzerCode)).ToList();
        foreach (var r in parsed.Results)
        {
            var item = new AnalyzerResultItemDto
            {
                Barcode = r.Barcode,
                AnalyzerCode = r.AnalyzerCode,
                AlternateCode = r.AlternateCode,
                Value = r.Value,
                Unit = r.Unit,
                Flags = r.Flags,
                MeasuredAt = r.MeasuredAt,
                StartedAt = r.StartedAt,
                ReferenceText = r.ReferenceText,
                QcLotNumber = r.QcLotNumber,
            };
            var m = map.FirstOrDefault(x => string.Equals(x.AnalyzerCode, r.AnalyzerCode, StringComparison.OrdinalIgnoreCase))
                    ?? map.FirstOrDefault(x => string.Equals(x.AnalyzerCode, r.AnalyzerCode.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
                    ?? (string.IsNullOrWhiteSpace(r.AlternateCode) ? null : map.FirstOrDefault(x => string.Equals(x.AnalyzerCode, r.AlternateCode, StringComparison.OrdinalIgnoreCase)));
            if (m != null)
            {
                if ((Math.Abs(m.Factor - 1.0) > 1e-12 || Math.Abs(m.Offset) > 1e-12) && TryParseNumber(r.Value, out var v))
                {
                    var converted = v * m.Factor + m.Offset;
                    item.Value = converted.ToString("0.######", CultureInfo.InvariantCulture);
                }
                if (!string.IsNullOrWhiteSpace(m.UnitOverride)) item.Unit = m.UnitOverride;
            }
            else if (TryParseNumber(r.Value, out var v2) && r.Value.Contains(','))
            {
                item.Value = v2.ToString("0.######", CultureInfo.InvariantCulture);
            }
            batch.Results.Add(item);
        }
        return batch;
    }

    public static bool TryParseNumber(string? s, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(s)) return false;
        var t = s.Trim().Replace(',', '.').TrimStart('<', '>', '=', ' ');
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static readonly TimeSpan ImmediateAttemptHold = TimeSpan.FromSeconds(90);

    public async Task PostResultsAsync(AnalyzerConfigDto cfg, AnalyzerInboundMessage parsed, CancellationToken ct, string? messageKey = null)
    {
        var batch = BuildBatch(cfg, parsed, DateTime.UtcNow, messageKey);
        var json = JsonSerializer.Serialize(batch, LisApiClient.Json);
        if (!_api.IsConfigured)
        {
            await _buffer.EnqueueAsync("results", "connector/results", cfg.AnalyzerId, json, "Сервер не налаштовано", ct);
            _status.BufferedCount = _buffer.Count;
            _logger.LogWarning("[{Code}] сервер не налаштовано — {Count} результат(ів) збережено у буфер", cfg.Code, batch.Results.Count);
            return;
        }
        var bufferId = await _buffer.EnqueueAsync("results", "connector/results", cfg.AnalyzerId, json, null, ct, ImmediateAttemptHold);
        _status.BufferedCount = _buffer.Count;
        try
        {
            var accepted = await _api.PostResultsAsync(batch, ct);
            await _buffer.RemoveAsync(bufferId, CancellationToken.None);
            _status.BufferedCount = _buffer.Count;
            _status.Update(cfg.AnalyzerId, s => s.ResultsSent += batch.Results.Count);
            // доставлено без попереджень розбору — попередня помилка (буфер, попередження) неактуальна
            if (parsed.Warnings.Count == 0) _status.ClearError(cfg.AnalyzerId);
            if (accepted != null && accepted.Unmatched.Count > 0)
                _logger.LogWarning("[{Code}] сервер прийняв {Accepted}, не зіставлено {Unmatched}: {List}", cfg.Code, accepted.Accepted, accepted.Unmatched.Count, string.Join("; ", accepted.Unmatched.Select(u => $"{u.Barcode}/{u.AnalyzerCode}: {u.Reason}")));
            else
                _logger.LogInformation("[{Code}] результати відправлено: {Count} (штрихкоди {Barcodes})", cfg.Code, batch.Results.Count, string.Join(",", parsed.Barcodes));
        }
        catch (HttpRequestException ex) when (ex.StatusCode is { } code && BufferRetryService.IsPermanentRejection(code))
        {
            await _buffer.MarkRejectedAsync(bufferId, ex.Message, CancellationToken.None);
            _status.BufferedCount = _buffer.Count;
            _status.BufferFailedCount = _buffer.FailedCount;
            _status.SetError(cfg.AnalyzerId, "Сервер відхилив результати: " + ex.Message);
            _logger.LogError("[{Code}] сервер відхилив пакет результатів ({Error}) — позначено failed у буфері", cfg.Code, ex.Message);
        }
        catch (Exception ex)
        {
            await _buffer.ReleaseHoldAsync(bufferId, ex.Message, CancellationToken.None);
            _status.BufferedCount = _buffer.Count;
            _status.SetError(cfg.AnalyzerId, "Результати збережено у буфер: " + ex.Message);
            _logger.LogWarning("[{Code}] сервер недоступний ({Error}) — {Count} результат(ів) лишаються в офлайн-буфері (у черзі: {Buffered})", cfg.Code, ex.Message, batch.Results.Count, _buffer.Count);
        }
    }

    private async Task PostMessageOrBufferAsync(AnalyzerConfigDto cfg, AnalyzerMessageLogDto log, CancellationToken ct)
    {
        try
        {
            if (!_api.IsConfigured) return;
            if (await _api.PostMessageAsync(log, ct)) return;
            await _buffer.EnqueueAsync("message", "connector/messages", cfg.AnalyzerId, JsonSerializer.Serialize(log, LisApiClient.Json), _api.LastError, ct);
            _status.BufferedCount = _buffer.Count;
        }
        catch (Exception ex)
        {
            _logger.LogDebug("[{Code}] журнал обміну не відправлено: {Error}", cfg.Code, ex.Message);
        }
    }
}
