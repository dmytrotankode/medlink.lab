// =============================================================================
// MedLink LIS Analyzer Connector — драйвер «База даних» (ODBC / нативний, FR-TND-032).
// Прилад обмінюється з ЛІС не потоком байтів, а через БД своєї програми:
//   1) результати: опитування SELECT (ResultsQuery) → мапінг колонок → конвеєр результатів → «позначити прочитаним»
//      (UPDATE MarkReadSql за @id або водяний знак + журнал оброблених id у локальному стані) — повтор не дублює;
//   2) завдання: замовлення з ЛІС (pending) → INSERT у таблицю завдань програми приладу (TasksInsertSql) по одному на тест;
//      момент запису = передача завдання приладу (початок аналітичного процесу, FR-TND-034).
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using MedLink.LabConnector.Sessions;
using MedLink.LabConnector.Transport;
using MedLink.LIS.Core.Contracts;
using MedLink.LIS.Core.Protocols;

namespace MedLink.LabConnector.DbPolling;

/// <summary>Локальний стан драйвера БД (data/dbpoll_&lt;analyzerId&gt;.json): водяний знак, оброблені id, записані завдання.</summary>
public sealed class DbPollState
{
    public string? LastId { get; set; }
    public List<string> SeenIds { get; set; } = new();
    public List<string> TaskKeys { get; set; } = new();

    public const int MaxKeep = 5000;

    public static DbPollState Load(string? path)
    {
        if (path == null || !File.Exists(path)) return new DbPollState();
        try { return JsonSerializer.Deserialize<DbPollState>(File.ReadAllText(path)) ?? new DbPollState(); }
        catch { return new DbPollState(); }
    }

    public void Save(string? path)
    {
        if (path == null) return;
        if (SeenIds.Count > MaxKeep) SeenIds.RemoveRange(0, SeenIds.Count - MaxKeep);
        if (TaskKeys.Count > MaxKeep) TaskKeys.RemoveRange(0, TaskKeys.Count - MaxKeep);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this));
        File.Move(tmp, path, true);
    }
}

public sealed class DbPollingSession : IAnalyzerSession
{
    private readonly IOrderSource _orders;
    private readonly IInboundSink _sink;
    private readonly ILogger _logger;
    private readonly string? _statePath;
    private readonly DbPollTransport _transport = new();
    private readonly SemaphoreSlim _pollGate = new(1, 1);
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private DbPollState _state;

    public DbPollingSession(AnalyzerConfigDto cfg, IOrderSource orders, IInboundSink sink, string? stateDir, ILogger logger)
    {
        Config = cfg;
        _orders = orders;
        _sink = sink;
        _logger = logger;
        _statePath = stateDir == null ? null : Path.Combine(stateDir, $"dbpoll_{Sanitize(cfg.AnalyzerId)}.json");
        _state = DbPollState.Load(_statePath);
        _transport.Description = $"DB ({cfg.DbPoll?.Provider}) кожні {cfg.DbPoll?.PollSec} с";
        _transport.ConnectionChanged += c => _sink.OnConnection(Config, c);
    }

    public AnalyzerConfigDto Config { get; }
    public ITransport Transport => _transport;
    public bool IsConnected => _transport.IsConnected;
    public string ParserKind => "DB_POLL";
    public string OrderTemplate => "DB_TASKS";

    private AnalyzerDbPollDto Db => Config.DbPoll ?? throw new InvalidOperationException("Для режиму DB не задано dbPoll");

    public Task StartAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(Db.ConnectionString) || string.IsNullOrWhiteSpace(Db.ResultsQuery))
            throw new InvalidOperationException("Драйвер БД: потрібні connectionString та resultsQuery");
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _loop = Task.Run(() => RunAsync(_cts.Token));
        _logger.LogInformation("[{Code}] драйвер БД запущено: {Transport}", Config.Code, _transport.Description);
        return Task.CompletedTask;
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await PollOnceAsync(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { _logger.LogError(ex, "[{Code}] помилка циклу драйвера БД", Config.Code); }
            try { await Task.Delay(TimeSpan.FromSeconds(Math.Max(2, Db.PollSec)), ct); } catch { break; }
        }
    }

    /// <summary>Один цикл: прочитати нові результати та записати нові завдання. Публічний для тестів.</summary>
    public async Task<DbPollCycleResult> PollOnceAsync(CancellationToken ct)
    {
        await _pollGate.WaitAsync(ct);
        try
        {
            int results = 0, tasks = 0;
            string? error = null;
            try
            {
                results = await PollResultsAsync(ct);
                tasks = await WriteTasksAsync(ct);
                _transport.SetConnected(true);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                error = ex.Message;
                _transport.SetConnected(false);
                _sink.OnError(Config, "БД приладу: " + ex.Message);
                _logger.LogWarning("[{Code}] БД приладу недоступна або запит не виконано: {Error}", Config.Code, ex.Message);
            }
            return new DbPollCycleResult(results, tasks, error);
        }
        finally { _pollGate.Release(); }
    }

    // ------------------------------------------------------------------ результати

    private string Col(string key) => Db.Columns.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : key;

    private async Task<int> PollResultsAsync(CancellationToken ct)
    {
        var db = Db;
        var rows = new List<(string Id, string Barcode, string Code, string Value, string? Unit, string? Flags, DateTime? MeasuredAt, DateTime? StartedAt)>();
        await using (var conn = DbProviders.Open(db.Provider, db.ConnectionString))
        {
            var values = new Dictionary<string, object?> { ["lastId"] = LastIdParameter() };
            await using var cmd = DbProviders.CreateCommand(conn, db.Provider, db.ResultsQuery, values);
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            var ord = Ordinals(rd);
            if (!ord.ContainsKey("id") || !ord.ContainsKey("barcode") || !ord.ContainsKey("code") || !ord.ContainsKey("value"))
                throw new InvalidOperationException($"Запит результатів має повертати колонки {Col("id")}, {Col("barcode")}, {Col("code")}, {Col("value")}");
            int limit = Math.Max(1, db.BatchSize);
            while (rows.Count < limit && await rd.ReadAsync(ct))
            {
                var id = Str(rd, ord, "id");
                if (id == null || _state.SeenIds.Contains(id)) continue;
                rows.Add((id, Str(rd, ord, "barcode") ?? "", Str(rd, ord, "code") ?? "", Str(rd, ord, "value") ?? "", Str(rd, ord, "unit"), Str(rd, ord, "flags"), Date(rd, ord, "measured_at"), Date(rd, ord, "started_at")));
            }
        }
        if (rows.Count == 0) return 0;

        var parsed = new AnalyzerInboundMessage { Kind = InboundMessageKind.Results, Raw = $"DB: {rows.Count} рядків результатів (id {rows[0].Id}…{rows[^1].Id})" };
        foreach (var r in rows)
        {
            var before = parsed.Results.Count;
            parsed.AddResult(r.Barcode, r.Code, r.Value, r.Unit, r.Flags, null, r.MeasuredAt);
            if (parsed.Results.Count > before) parsed.Results[^1].StartedAt = r.StartedAt;
            if (!parsed.Barcodes.Contains(r.Barcode) && r.Barcode.Length > 0) parsed.Barcodes.Add(r.Barcode);
        }
        // Конвеєр записує пакет в офлайн-буфер (write-ahead) до відправки, тому після повернення дані не втрачаються
        await _sink.OnInboundAsync(Config, parsed.Raw, parsed, ct);

        // Позначаємо прочитане: спершу локально (захист від дублів навіть якщо БД лише для читання), потім UPDATE у БД приладу
        foreach (var r in rows) _state.SeenIds.Add(r.Id);
        _state.LastId = MaxId(_state.LastId, rows.Select(r => r.Id));
        _state.Save(_statePath);
        if (!string.IsNullOrWhiteSpace(db.MarkReadSql)) await MarkReadAsync(rows.Select(r => r.Id).ToList(), ct);
        return rows.Count;
    }

    private async Task MarkReadAsync(List<string> ids, CancellationToken ct)
    {
        var db = Db;
        try
        {
            await using var conn = DbProviders.Open(db.Provider, db.ConnectionString);
            foreach (var id in ids)
            {
                await using var cmd = DbProviders.CreateCommand(conn, db.Provider, db.MarkReadSql!, new Dictionary<string, object?> { ["id"] = NumberOrText(id) });
                await cmd.ExecuteNonQueryAsync(ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Дублів не буде: id уже в журналі оброблених
            _sink.OnError(Config, "Не вдалося позначити прочитаним у БД приладу: " + ex.Message);
            _logger.LogWarning("[{Code}] MarkReadSql не виконано: {Error}", Config.Code, ex.Message);
        }
    }

    // ------------------------------------------------------------------ завдання

    private async Task<int> WriteTasksAsync(CancellationToken ct)
    {
        var db = Db;
        if (string.IsNullOrWhiteSpace(db.TasksInsertSql)) return 0;
        var orders = await _orders.GetPendingAsync(Config, ct);
        var written = new List<string>();
        int count = 0;
        await using var conn = DbProviders.Open(db.Provider, db.ConnectionString);
        foreach (var o in orders)
        {
            bool any = false;
            foreach (var t in o.Tests)
            {
                var key = $"{o.Barcode}|{t.AnalyzerCode}";
                if (_state.TaskKeys.Contains(key)) continue;
                var values = new Dictionary<string, object?>
                {
                    ["barcode"] = o.Barcode, ["order_number"] = o.OrderNumber, ["test_code"] = t.TestCode, ["analyzer_code"] = t.AnalyzerCode,
                    ["priority"] = o.Priority, ["sample_type"] = o.SampleType, ["dilution"] = t.Dilution,
                    ["patient_name"] = $"{o.Patient.LastNameLatin ?? o.Patient.LastName} {o.Patient.FirstNameLatin ?? o.Patient.FirstName}".Trim(),
                };
                try
                {
                    await using var cmd = DbProviders.CreateCommand(conn, db.Provider, db.TasksInsertSql!, values);
                    await cmd.ExecuteNonQueryAsync(ct);
                    _state.TaskKeys.Add(key);
                    count++; any = true;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _sink.OnError(Config, $"Завдання {o.Barcode}/{t.AnalyzerCode} не записано в БД приладу: {ex.Message}");
                    _logger.LogWarning("[{Code}] INSERT завдання {Barcode}/{Test}: {Error}", Config.Code, o.Barcode, t.AnalyzerCode, ex.Message);
                }
            }
            if (any) written.Add(o.Barcode);
        }
        if (count > 0)
        {
            _state.Save(_statePath);
            _sink.OnOutbound(Config, $"DB: записано завдань {count} (проби {string.Join(",", written)})", "завдання записано в БД приладу");
            await _orders.OnDispatchedAsync(Config, written, DateTime.UtcNow, ct);
        }
        return count;
    }

    // ------------------------------------------------------------------ допоміжне

    private object? LastIdParameter() => _state.LastId == null ? NumberOrText("0") : NumberOrText(_state.LastId);

    private static object NumberOrText(string s) => long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : s;

    private static string? MaxId(string? current, IEnumerable<string> ids)
    {
        string? best = current;
        foreach (var id in ids)
        {
            if (best == null) { best = id; continue; }
            if (long.TryParse(best, out var a) && long.TryParse(id, out var b)) { if (b > a) best = id; }
            else if (string.CompareOrdinal(id, best) > 0) best = id;
        }
        return best;
    }

    private Dictionary<string, int> Ordinals(DbDataReader rd)
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in new[] { "id", "barcode", "code", "value", "unit", "flags", "measured_at", "started_at" })
        {
            var name = Col(key);
            for (int i = 0; i < rd.FieldCount; i++)
                if (string.Equals(rd.GetName(i), name, StringComparison.OrdinalIgnoreCase)) { d[key] = i; break; }
        }
        return d;
    }

    private static string? Str(DbDataReader rd, Dictionary<string, int> ord, string key)
    {
        if (!ord.TryGetValue(key, out var i) || rd.IsDBNull(i)) return null;
        var v = rd.GetValue(i);
        return v switch { double d => d.ToString("0.######", CultureInfo.InvariantCulture), decimal m => m.ToString("0.######", CultureInfo.InvariantCulture), float f => f.ToString("0.######", CultureInfo.InvariantCulture), _ => Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() };
    }

    private static DateTime? Date(DbDataReader rd, Dictionary<string, int> ord, string key)
    {
        if (!ord.TryGetValue(key, out var i) || rd.IsDBNull(i)) return null;
        var v = rd.GetValue(i);
        if (v is DateTime dt) return dt.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(dt, DateTimeKind.Local).ToUniversalTime() : dt.ToUniversalTime();
        return DateTime.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal | DateTimeStyles.AdjustToUniversal, out var p) ? p : null;
    }

    private static string Sanitize(string s) => new(s.Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_').ToArray());

    // ------------------------------------------------------------------ IAnalyzerSession

    public Task SendOrdersAsync(IReadOnlyList<AnalyzerOrderDto> orders, CancellationToken ct) => Task.CompletedTask;

    public async Task<string> LinkTestAsync(CancellationToken ct)
    {
        try
        {
            await using var conn = DbProviders.Open(Db.Provider, Db.ConnectionString);
            _transport.SetConnected(true);
            return $"підключення до БД приладу ({Db.Provider}) успішне";
        }
        catch (Exception ex) { _transport.SetConnected(false); return "БД приладу недоступна: " + ex.Message; }
    }

    public void Inject(byte[] data) { }

    public async Task StopAsync()
    {
        _cts?.Cancel();
        if (_loop != null) { try { await _loop; } catch { } }
        _transport.SetConnected(false);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _cts?.Dispose();
    }
}

public sealed record DbPollCycleResult(int Results, int Tasks, string? Error);

/// <summary>Службовий «транспорт» драйвера БД: лише стан підключення для статусу (байтів не передає).</summary>
internal sealed class DbPollTransport : ITransport
{
    public string Description { get; set; } = "DB";
    public bool IsConnected { get; private set; }
    public event Action<byte[]>? DataReceived { add { } remove { } }
    public event Action<bool>? ConnectionChanged;

    public void SetConnected(bool v)
    {
        if (IsConnected == v) return;
        IsConnected = v;
        ConnectionChanged?.Invoke(v);
    }

    public Task StartAsync(CancellationToken ct) => Task.CompletedTask;
    public Task StopAsync() => Task.CompletedTask;
    public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct) => throw new InvalidOperationException("Драйвер БД не передає байти приладу");
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
