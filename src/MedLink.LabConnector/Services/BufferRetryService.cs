// =============================================================================
// MedLink LIS Analyzer Connector — повторна відправка з офлайн-буфера:
// кожні 15 с, при послідовних невдачах — експоненційно до 5 хв.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Net;
using MedLink.LabConnector.Configuration;
using MedLink.LabConnector.Server;
using MedLink.LabConnector.Status;
using MedLink.LabConnector.Storage;
using Microsoft.Extensions.Options;

namespace MedLink.LabConnector.Services;

public sealed class BufferRetryService : BackgroundService
{
    public const int BatchSize = 200;

    private readonly OfflineBuffer _buffer;
    private readonly LisApiClient _api;
    private readonly StatusState _status;
    private readonly IOptionsMonitor<ConnectorOptions> _options;
    private readonly ILogger<BufferRetryService> _logger;

    public BufferRetryService(OfflineBuffer buffer, LisApiClient api, StatusState status, IOptionsMonitor<ConnectorOptions> options, ILogger<BufferRetryService> logger)
    {
        _buffer = buffer;
        _api = api;
        _status = status;
        _options = options;
        _logger = logger;
    }

    public static TimeSpan NextDelay(int consecutiveFailures, int idleSec, int maxSec)
    {
        if (consecutiveFailures <= 0) return TimeSpan.FromSeconds(Math.Max(1, idleSec));
        var sec = 1L << Math.Min(consecutiveFailures - 1, 20);
        return TimeSpan.FromSeconds(Math.Min(Math.Max(1, maxSec), sec));
    }

    public static bool IsPermanentRejection(HttpStatusCode code)
        => (int)code is >= 400 and < 500 && code is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests);

    public sealed record DrainResult(int Sent, int Rejected, bool Failed, string? Error);

    public async Task<DrainResult> DrainOnceAsync(CancellationToken ct)
    {
        if (_buffer.Count == 0 || !_api.IsConfigured) return new DrainResult(0, 0, false, null);
        var items = await _buffer.PeekAsync(BatchSize, ct);
        int sent = 0, rejected = 0;
        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();
            HttpStatusCode code;
            try { code = await _api.PostRawAsync(item.Path, item.Json, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                await _buffer.MarkFailedAsync(item.Id, ex.Message, ct);
                _status.BufferedCount = _buffer.Count;
                return new DrainResult(sent, rejected, true, ex.Message);
            }
            if ((int)code is >= 200 and < 300)
            {
                await _buffer.RemoveAsync(item.Id, ct);
                sent++;
            }
            else if (IsPermanentRejection(code))
            {
                _logger.LogError("Офлайн-буфер: елемент #{Id} ({Kind}) відхилено сервером HTTP {Code} — позначено failed", item.Id, item.Kind, (int)code);
                await _buffer.MarkRejectedAsync(item.Id, $"HTTP {(int)code}: сервер відхилив дані", ct);
                rejected++;
            }
            else
            {
                await _buffer.MarkFailedAsync(item.Id, $"HTTP {(int)code}", ct);
                _status.BufferedCount = _buffer.Count;
                return new DrainResult(sent, rejected, true, $"HTTP {(int)code}");
            }
        }
        _status.BufferedCount = _buffer.Count;
        _status.BufferFailedCount = _buffer.FailedCount;
        return new DrainResult(sent, rejected, false, null);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _buffer.InitializeAsync(stoppingToken);
        _status.BufferedCount = _buffer.Count;
        _status.BufferFailedCount = _buffer.FailedCount;
        int failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            var local = _options.CurrentValue.Local;
            try
            {
                var r = await DrainOnceAsync(stoppingToken);
                if (r.Failed)
                {
                    failures++;
                    _logger.LogWarning("Офлайн-буфер: сервер недоступний ({Error}); відправлено {Sent}, у черзі {Left}; повтор через {Delay}", r.Error, r.Sent, _buffer.Count, NextDelay(failures, local.ResultRetrySec, local.ResultRetryMaxSec));
                }
                else
                {
                    failures = 0;
                    if (r.Sent + r.Rejected > 0) _logger.LogInformation("Офлайн-буфер: відправлено {Sent}, відхилено {Rejected}, залишилось {Left}", r.Sent, r.Rejected, _buffer.Count);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Помилка циклу офлайн-буфера");
                failures++;
            }
            try { await Task.Delay(NextDelay(failures, local.ResultRetrySec, local.ResultRetryMaxSec), stoppingToken); } catch { break; }
        }
    }
}
