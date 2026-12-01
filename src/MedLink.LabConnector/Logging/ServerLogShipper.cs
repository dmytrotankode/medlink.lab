// =============================================================================
// MedLink LIS Analyzer Connector — журнал коннектора на сервер ЛІС (POST /connector/logs):
// події сесій приладів (Analyzer.*) від рівня Information, решта — від Warning.
// Записи накопичуються в обмеженій черзі в пам'яті та відправляються пакетами.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Collections.Concurrent;
using MedLink.LabConnector.Configuration;
using MedLink.LabConnector.Server;
using MedLink.LIS.Core.Contracts;

namespace MedLink.LabConnector.Logging;

/// <summary>Запис журналу до відправки: код аналізатора визначається з категорії «Analyzer.{Code}».</summary>
public sealed record ServerLogEntry(DateTime At, string Level, string Message, string? AnalyzerCode);

public sealed class ServerLogQueue
{
    public const int Capacity = 5000;
    private readonly ConcurrentQueue<ServerLogEntry> _queue = new();

    public int Count => _queue.Count;

    public void Enqueue(ServerLogEntry entry)
    {
        _queue.Enqueue(entry);
        while (_queue.Count > Capacity && _queue.TryDequeue(out _)) { }
    }

    public List<ServerLogEntry> Take(int max)
    {
        var list = new List<ServerLogEntry>();
        while (list.Count < max && _queue.TryDequeue(out var e)) list.Add(e);
        return list;
    }

    /// <summary>Категорії, що потрапляють у журнал сервера, і поріг рівня для кожної.</summary>
    public static bool Accepts(string category, LogLevel level)
    {
        if (category.StartsWith("Analyzer.", StringComparison.Ordinal)) return level >= LogLevel.Information;
        if (category == typeof(ServerLogShipper).FullName) return false;
        if (category.StartsWith("MedLink.LabConnector", StringComparison.Ordinal)) return level >= LogLevel.Warning
            || (level == LogLevel.Information && category.EndsWith(".ResultPipeline", StringComparison.Ordinal));
        return false;
    }
}

public sealed class ServerLogProvider : ILoggerProvider
{
    private readonly ServerLogQueue _queue;
    public ServerLogProvider(ServerLogQueue queue) => _queue = queue;
    public ILogger CreateLogger(string categoryName) => new ServerLogger(categoryName, _queue);
    public void Dispose() { }

    private sealed class ServerLogger : ILogger
    {
        private readonly string _category;
        private readonly ServerLogQueue _queue;
        private readonly string? _analyzerCode;

        public ServerLogger(string category, ServerLogQueue queue)
        {
            _category = category;
            _queue = queue;
            _analyzerCode = category.StartsWith("Analyzer.", StringComparison.Ordinal) ? category["Analyzer.".Length..] : null;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => ServerLogQueue.Accepts(_category, logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var text = formatter(state, exception);
            if (exception != null) text += " | " + exception.Message;
            if (text.Length > 2000) text = text[..2000];
            _queue.Enqueue(new ServerLogEntry(DateTime.UtcNow, logLevel.ToString(), text, _analyzerCode));
        }
    }
}

/// <summary>Відправка журналу пакетами кожні 15 с; при помилці пакет повертається й повторюється пізніше.</summary>
public sealed class ServerLogShipper : BackgroundService
{
    private const int BatchSize = 200;
    private readonly ServerLogQueue _queue;
    private readonly LisApiClient _api;
    private readonly ConfigStore _config;
    private readonly List<ServerLogEntry> _pending = new();

    public ServerLogShipper(ServerLogQueue queue, LisApiClient api, ConfigStore config)
    {
        _queue = queue;
        _api = api;
        _config = config;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); } catch { break; }
            try { await ShipOnceAsync(stoppingToken); } catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; } catch { }
        }
    }

    /// <summary>Один цикл відправки; повертає кількість переданих записів.</summary>
    public async Task<int> ShipOnceAsync(CancellationToken ct)
    {
        if (!_api.IsConfigured) return 0;
        var sent = 0;
        while (true)
        {
            if (_pending.Count == 0) _pending.AddRange(_queue.Take(BatchSize));
            if (_pending.Count == 0) return sent;
            var byCode = _config.Current.Analyzers.Where(a => !string.IsNullOrEmpty(a.Code)).GroupBy(a => a.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().AnalyzerId, StringComparer.OrdinalIgnoreCase);
            var batch = new ConnectorLogBatchDto
            {
                Entries = _pending.Select(e => new ConnectorLogEntryDto
                {
                    At = e.At, Level = e.Level, Message = e.Message,
                    AnalyzerId = e.AnalyzerCode != null && byCode.TryGetValue(e.AnalyzerCode, out var id) ? id : null
                }).ToList()
            };
            if (!await _api.PostLogsAsync(batch, ct)) return sent;
            sent += _pending.Count;
            _pending.Clear();
        }
    }
}
