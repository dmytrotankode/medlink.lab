using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Npgsql;

namespace MedLink.ExternalSandbox;

/// <summary>Запис журналу обміну: вхідний запит до «зовнішньої системи» (IN), її виклик назовні — у ЛІС (OUT) або подія без HTTP (NOTE).</summary>
public sealed class JournalEntry
{
    public long Id { get; set; }
    public DateTime At { get; set; }
    public string Direction { get; set; } = "NOTE";
    public string Module { get; set; } = "";
    public string? Operation { get; set; }
    public string? Method { get; set; }
    public string? Path { get; set; }
    public string? TenantId { get; set; }
    public string? CorrelationId { get; set; }
    public int? Status { get; set; }
    public int Ms { get; set; }
    public string? Request { get; set; }
    public string? Response { get; set; }
    public string? Note { get; set; }
    /// <summary>Сценарій, що визначив відповідь (порожньо — звичайна обробка).</summary>
    public string? Scenario { get; set; }
    /// <summary>Хто ініціював: lis (запит ЛІС), operator (кнопка пульту), auto (автовідправка), stand-console (пульт показу ЛІС), worker.</summary>
    public string? Source { get; set; }
}

public sealed class JournalQuery
{
    public string? Module { get; set; }
    public string? Direction { get; set; }
    public string? Correlation { get; set; }
    public string? Text { get; set; }
    public bool OnlyErrors { get; set; }
    public int Take { get; set; } = 200;
    public long? BeforeId { get; set; }
}

/// <summary>
/// Журнал обміну. Без бази — кільце в пам'яті (Sandbox:JournalSize); з базою (Sandbox:Database) — таблиця sbx_exchange
/// (запис асинхронний пакетами, утримання Sandbox:Database:RetentionDays). Секрети маскуються до запису.
/// </summary>
public sealed class SandboxJournal
{
    private readonly ConcurrentQueue<JournalEntry> _items = new();
    private readonly int _size;
    private readonly SandboxDatabase? _db;
    private readonly ILogger<SandboxJournal>? _log;
    private readonly Channel<JournalEntry> _pending = Channel.CreateBounded<JournalEntry>(new BoundedChannelOptions(20_000) { FullMode = BoundedChannelFullMode.DropOldest });
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private long _seq;
    private int _queued;
    private int _bodyLimit;

    public SandboxJournal(SandboxOptions o) : this(o, null, null) { }

    public SandboxJournal(SandboxOptions o, SandboxDatabase? db, ILogger<SandboxJournal>? log)
    {
        _size = Math.Max(50, o.JournalSize);
        _bodyLimit = Math.Clamp(o.JournalBodyLimit, 1000, 200_000);
        _db = db; _log = log;
        if (_db != null) _ = Task.Run(WriterLoopAsync);
    }

    public bool Persistent => _db?.Enabled == true;

    /// <summary>Останні записи з пам'яті (новіші спершу).</summary>
    public IReadOnlyList<JournalEntry> Items => _items.Reverse().ToList();

    public JournalEntry Add(JournalEntry e)
    {
        e.Id = Interlocked.Increment(ref _seq);
        if (e.At == default) e.At = DateTime.UtcNow;
        e.Request = Mask(e.Request, _bodyLimit); e.Response = Mask(e.Response, _bodyLimit);
        e.Path = Cut(e.Path, 1000); e.Note = Cut(e.Note, 1000); e.Scenario = Cut(string.IsNullOrEmpty(e.Scenario) ? null : e.Scenario, 200);
        e.CorrelationId = Cut(e.CorrelationId, 128); e.Operation = Cut(e.Operation, 64); e.TenantId = Cut(e.TenantId, 64);
        _items.Enqueue(e);
        while (_items.Count > _size && _items.TryDequeue(out _)) { }
        if (Persistent && _pending.Writer.TryWrite(e)) Interlocked.Increment(ref _queued);
        return e;
    }

    public void Add(string direction, string module, string method, string path, int? status, int ms, string? request, string? response, string? note = null) =>
        Add(new JournalEntry { Direction = direction, Module = module, Method = method, Path = path, Status = status, Ms = ms, Request = request, Response = response, Note = note });

    public void Note(string module, string text, string? correlation = null, string? source = null) =>
        Add(new JournalEntry { Direction = "NOTE", Module = module, Note = text, CorrelationId = correlation, Source = source });

    private async Task WriterLoopAsync()
    {
        var reader = _pending.Reader;
        while (await reader.WaitToReadAsync())
        {
            await _writeGate.WaitAsync();
            try { await DrainAsync(CancellationToken.None); }
            finally { _writeGate.Release(); }
        }
    }

    private async Task DrainAsync(CancellationToken ct)
    {
        var batch = new List<JournalEntry>();
        while (batch.Count < 200 && _pending.Reader.TryRead(out var e)) batch.Add(e);
        while (batch.Count > 0)
        {
            try
            {
                await using var c = await _db!.OpenAsync(ct);
                await using var tx = await c.BeginTransactionAsync(ct);
                foreach (var e in batch)
                {
                    await using var cmd = new NpgsqlCommand(
                        "INSERT INTO sbx_exchange (at, direction, module, operation, method, path, tenant_id, correlation_id, http_status, duration_ms, request_body, response_body, note, scenario, source) " +
                        "VALUES (@at, @dir, @mod, @op, @m, @p, @t, @c, @s, @ms, @rq, @rs, @n, @sc, @src) RETURNING id", c, tx);
                    cmd.Parameters.AddWithValue("at", DateTime.SpecifyKind(e.At, DateTimeKind.Utc));
                    cmd.Parameters.AddWithValue("dir", e.Direction);
                    cmd.Parameters.AddWithValue("mod", e.Module);
                    cmd.Parameters.AddWithValue("op", (object?)e.Operation ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("m", (object?)e.Method ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("p", (object?)e.Path ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("t", (object?)e.TenantId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("c", (object?)e.CorrelationId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("s", (object?)e.Status ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("ms", e.Ms);
                    cmd.Parameters.AddWithValue("rq", (object?)e.Request ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("rs", (object?)e.Response ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("n", (object?)e.Note ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("sc", (object?)e.Scenario ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("src", (object?)e.Source ?? DBNull.Value);
                    e.Id = (long)(await cmd.ExecuteScalarAsync(ct))!;
                }
                await tx.CommitAsync(ct);
            }
            catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or TimeoutException)
            {
                _log?.LogWarning("Журнал обміну не записано в базу ({Error}); {Count} записів лишились лише в пам'яті", ex.Message, batch.Count);
            }
            Interlocked.Add(ref _queued, -batch.Count);
            batch.Clear();
            while (batch.Count < 200 && _pending.Reader.TryRead(out var e)) batch.Add(e);
        }
    }

    /// <summary>Дочекатися запису черги в базу (перед читанням).</summary>
    public async Task FlushAsync(CancellationToken ct = default)
    {
        if (!Persistent) return;
        var until = DateTime.UtcNow.AddSeconds(5);
        while (Volatile.Read(ref _queued) > 0 && DateTime.UtcNow < until)
        {
            await _writeGate.WaitAsync(ct);
            try { await DrainAsync(ct); }
            finally { _writeGate.Release(); }
            if (Volatile.Read(ref _queued) > 0) await Task.Delay(20, ct);
        }
    }

    public async Task<IReadOnlyList<JournalEntry>> QueryAsync(JournalQuery q, CancellationToken ct = default)
    {
        var take = Math.Clamp(q.Take, 1, 1000);
        if (!Persistent)
            return Items.Where(e => Matches(e, q)).Take(take).ToList();
        await FlushAsync(ct);
        var sql = new StringBuilder("SELECT id, at, direction, module, operation, method, path, tenant_id, correlation_id, http_status, duration_ms, request_body, response_body, note, scenario, source FROM sbx_exchange WHERE 1=1");
        await using var c = await _db!.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand { Connection = c };
        if (!string.IsNullOrWhiteSpace(q.Module)) { sql.Append(" AND module = @mod"); cmd.Parameters.AddWithValue("mod", q.Module); }
        if (!string.IsNullOrWhiteSpace(q.Direction)) { sql.Append(" AND direction = @dir"); cmd.Parameters.AddWithValue("dir", q.Direction); }
        if (!string.IsNullOrWhiteSpace(q.Correlation)) { sql.Append(" AND correlation_id = @c"); cmd.Parameters.AddWithValue("c", q.Correlation.Trim()); }
        if (q.OnlyErrors) sql.Append(" AND (http_status >= 400 OR (direction <> 'NOTE' AND http_status IS NULL) OR scenario IS NOT NULL)");
        if (!string.IsNullOrWhiteSpace(q.Text)) { sql.Append(" AND (path ILIKE @t OR request_body ILIKE @t OR response_body ILIKE @t OR note ILIKE @t)"); cmd.Parameters.AddWithValue("t", "%" + q.Text.Trim() + "%"); }
        if (q.BeforeId is { } before) { sql.Append(" AND id < @b"); cmd.Parameters.AddWithValue("b", before); }
        sql.Append(" ORDER BY id DESC LIMIT @take");
        cmd.Parameters.AddWithValue("take", take);
        cmd.CommandText = sql.ToString();
        var list = new List<JournalEntry>();
        await using var rd = await cmd.ExecuteReaderAsync(ct);
        while (await rd.ReadAsync(ct)) list.Add(Read(rd));
        return list;
    }

    public async Task<JournalEntry?> GetAsync(long id, CancellationToken ct = default)
    {
        if (!Persistent) return _items.FirstOrDefault(e => e.Id == id);
        await FlushAsync(ct);
        await using var c = await _db!.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT id, at, direction, module, operation, method, path, tenant_id, correlation_id, http_status, duration_ms, request_body, response_body, note, scenario, source FROM sbx_exchange WHERE id = @id", c);
        cmd.Parameters.AddWithValue("id", id);
        await using var rd = await cmd.ExecuteReaderAsync(ct);
        return await rd.ReadAsync(ct) ? Read(rd) : null;
    }

    private static JournalEntry Read(NpgsqlDataReader rd)
    {
        string? S(int i) => rd.IsDBNull(i) ? null : rd.GetString(i);
        return new JournalEntry
        {
            Id = rd.GetInt64(0), At = DateTime.SpecifyKind(rd.GetDateTime(1), DateTimeKind.Utc), Direction = rd.GetString(2), Module = rd.GetString(3), Operation = S(4), Method = S(5), Path = S(6),
            TenantId = S(7), CorrelationId = S(8), Status = rd.IsDBNull(9) ? null : rd.GetInt32(9), Ms = rd.GetInt32(10), Request = S(11), Response = S(12), Note = S(13), Scenario = S(14), Source = S(15)
        };
    }

    private static bool Matches(JournalEntry e, JournalQuery q) =>
        (string.IsNullOrWhiteSpace(q.Module) || e.Module == q.Module)
        && (string.IsNullOrWhiteSpace(q.Direction) || e.Direction == q.Direction)
        && (string.IsNullOrWhiteSpace(q.Correlation) || e.CorrelationId == q.Correlation.Trim())
        && (!q.OnlyErrors || e.Status >= 400 || (e.Direction != "NOTE" && e.Status == null) || !string.IsNullOrEmpty(e.Scenario))
        && (string.IsNullOrWhiteSpace(q.Text) || new[] { e.Path, e.Request, e.Response, e.Note }.Any(x => x?.Contains(q.Text.Trim(), StringComparison.OrdinalIgnoreCase) == true))
        && (q.BeforeId == null || e.Id < q.BeforeId);

    public async Task ClearAsync(CancellationToken ct = default)
    {
        while (_items.TryDequeue(out _)) { }
        if (!Persistent) return;
        await FlushAsync(ct);
        await using var c = await _db!.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("TRUNCATE sbx_exchange", c);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public void Clear() => ClearAsync().GetAwaiter().GetResult();

    /// <summary>Видаляє записи, старші за строк утримання.</summary>
    public async Task<int> PurgeAsync(int retentionDays, CancellationToken ct = default)
    {
        if (!Persistent || retentionDays <= 0) return 0;
        await using var c = await _db!.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("DELETE FROM sbx_exchange WHERE at < @t", c);
        cmd.Parameters.AddWithValue("t", DateTime.UtcNow.AddDays(-retentionDays));
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    private static readonly Regex Secrets = new("\"(pin_code|access_token|refresh_token|password|client_secret|token)\"\\s*:\\s*\"[^\"]*\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex FormSecrets = new("(client_secret|password|access_token)=[^&\\s]*", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Signed = new("\"(signed_data|signedData)\"\\s*:\\s*\"([^\"]{0,40})[^\"]*\"", RegexOptions.Compiled);

    public static string? Mask(string? s, int limit = 4000)
    {
        if (string.IsNullOrEmpty(s)) return s;
        s = Secrets.Replace(s, m => $"\"{m.Groups[1].Value}\":\"***\"");
        s = FormSecrets.Replace(s, m => $"{m.Groups[1].Value}=***");
        s = Signed.Replace(s, m => $"\"{m.Groups[1].Value}\":\"{m.Groups[2].Value}…\"");
        return s.Length > limit ? s[..limit] + "…" : s;
    }

    private static string? Cut(string? s, int n) => s == null ? null : s.Length > n ? s[..n] : s;

    public static string ModuleOf(string path)
    {
        var p = path.TrimStart('/');
        var i = p.IndexOf('/');
        return (i < 0 ? p : p[..i]).ToLowerInvariant();
    }

    /// <summary>Ідентифікатор кореляції з заголовків запиту (той, що передає клієнт ЛІС), якщо є.</summary>
    public static string? CorrelationOf(IHeaderDictionary h)
    {
        foreach (var name in new[] { "X-MedLink-Exchange-Id", "X-Request-Id", "X-Correlation-Id", "X-MedLink-Event-Id", "Idempotency-Key", "X-Idempotency-Key" })
            if (h[name].FirstOrDefault() is { Length: > 0 } v) return v;
        return null;
    }
}

/// <summary>
/// Вхідні запити до API модулів: визначає модуль і операцію, застосовує сценарій (затримка, недоступність, помилка, таймаут, відмова)
/// і записує обмін у журнал разом із кореляцією та сценарієм.
/// </summary>
public sealed class ExchangeMiddleware
{
    private readonly RequestDelegate _next;

    public ExchangeMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext ctx, ModuleRegistry registry, SandboxJournal journal, ScenarioEngine engine, SandboxOptions o)
    {
        var module = registry.ForPath(ctx.Request.Path);
        var op = module?.OperationOf(ctx.Request);
        if (module == null || op == null) { await _next(ctx); return; }

        ctx.Request.EnableBuffering();
        string? reqBody = null;
        if (ctx.Request.ContentLength is > 0 || ctx.Request.Headers.TransferEncoding.Count > 0)
        {
            using var reader = new StreamReader(ctx.Request.Body, Encoding.UTF8, leaveOpen: true);
            reqBody = await reader.ReadToEndAsync();
            ctx.Request.Body.Position = 0;
        }
        var decision = ScenarioEngine.FromHeader(ctx.Request.Headers[ScenarioEngine.HeaderName].FirstOrDefault()) ?? engine.Resolve(module.Code, op);
        ctx.Items[ScenarioEngine.ItemKey] = decision;

        var original = ctx.Response.Body;
        using var buffer = new MemoryStream();
        ctx.Response.Body = buffer;
        var sw = Stopwatch.StartNew();
        string? note = null;
        try
        {
            if (decision.DelayMs > 0) await Task.Delay(Math.Min(decision.DelayMs, Math.Max(0, o.MaxDelaySeconds) * 1000), ctx.RequestAborted);
            switch (decision.Outcome)
            {
                case ScenarioOutcomes.Down:
                    await module.Error(503, "SERVICE_UNAVAILABLE", decision.Message ?? $"{module.Title}: сервіс тимчасово недоступний").ExecuteAsync(ctx);
                    break;
                case ScenarioOutcomes.Timeout:
                    await Task.Delay(Math.Max(0, o.TimeoutHoldSeconds) * 1000, ctx.RequestAborted);
                    await module.Error(504, "GATEWAY_TIMEOUT", decision.Message ?? $"{module.Title}: відповідь не надійшла вчасно").ExecuteAsync(ctx);
                    break;
                case ScenarioOutcomes.Error:
                    await module.Error(decision.Http ?? 500, "INTERNAL_ERROR", decision.Message ?? $"{module.Title}: внутрішня помилка сервісу").ExecuteAsync(ctx);
                    break;
                case ScenarioOutcomes.Reject when !module.HandlesReject(op):
                    await module.Error(decision.Http ?? 422, "REJECTED", decision.Message ?? $"{module.Title}: запит відхилено").ExecuteAsync(ctx);
                    break;
                default:
                    await _next(ctx);
                    break;
            }
        }
        catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
        {
            note = "Клієнт розірвав з'єднання, не дочекавшись відповіді";
        }
        finally
        {
            buffer.Position = 0;
            var respBody = await new StreamReader(buffer, Encoding.UTF8).ReadToEndAsync();
            buffer.Position = 0;
            ctx.Response.Body = original;
            if (note == null && !ctx.RequestAborted.IsCancellationRequested) await buffer.CopyToAsync(original);
            journal.Add(new JournalEntry
            {
                Direction = "IN", Module = module.Code, Operation = op, Method = ctx.Request.Method, Path = ctx.Request.Path + ctx.Request.QueryString,
                TenantId = ctx.Request.Headers["X-MedLink-Tenant-Id"].FirstOrDefault(), CorrelationId = JournalCorrelation(ctx),
                Status = note == null ? ctx.Response.StatusCode : null, Ms = (int)sw.ElapsedMilliseconds, Request = reqBody, Response = respBody, Note = note,
                Scenario = decision.Label, Source = ctx.Request.Headers["X-Sandbox-Source"].FirstOrDefault() ?? "lis"
            });
        }
    }

    private static string? JournalCorrelation(HttpContext ctx) => SandboxJournal.CorrelationOf(ctx.Request.Headers) ?? ctx.Items["sandbox.correlation"] as string;
}

/// <summary>Записує в журнал вихідні виклики пісочниці (у ЛІС): callback, події, направлення, вхід сервісного акаунта.</summary>
public sealed class JournalOutboundHandler : DelegatingHandler
{
    private readonly SandboxJournal _journal;
    public JournalOutboundHandler(SandboxJournal journal) => _journal = journal;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
        var module = request.Options.TryGetValue(Outbound.ModuleKey, out var m) ? m : "out";
        request.Options.TryGetValue(Outbound.OperationKey, out var op);
        request.Options.TryGetValue(Outbound.SourceKey, out var source);
        if (!request.Headers.Contains("X-Request-Id")) request.Headers.TryAddWithoutValidation("X-Request-Id", Guid.NewGuid().ToString("N"));
        var correlation = request.Headers.TryGetValues("X-Request-Id", out var ids) ? ids.FirstOrDefault() : null;
        var sw = Stopwatch.StartNew();
        try
        {
            var resp = await base.SendAsync(request, ct);
            var text = resp.Content == null ? null : await resp.Content.ReadAsStringAsync(ct);
            _journal.Add(new JournalEntry
            {
                Direction = "OUT", Module = module, Operation = op, Method = request.Method.Method, Path = request.RequestUri?.ToString() ?? "", Status = (int)resp.StatusCode,
                Ms = (int)sw.ElapsedMilliseconds, Request = body, Response = text, CorrelationId = correlation, Source = source
            });
            return resp;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _journal.Add(new JournalEntry
            {
                Direction = "OUT", Module = module, Operation = op, Method = request.Method.Method, Path = request.RequestUri?.ToString() ?? "", Ms = (int)sw.ElapsedMilliseconds,
                Request = body, Note = "Недоступно: " + ex.Message, CorrelationId = correlation, Source = source
            });
            throw;
        }
    }
}

public static class Outbound
{
    public const string ClientName = "sandbox-outbound";
    public static readonly HttpRequestOptionsKey<string> ModuleKey = new("module");
    public static readonly HttpRequestOptionsKey<string> OperationKey = new("operation");
    public static readonly HttpRequestOptionsKey<string> SourceKey = new("source");

    public static HttpRequestMessage Tag(this HttpRequestMessage m, string module, string? operation = null, string? source = null)
    {
        m.Options.Set(ModuleKey, module);
        if (operation != null) m.Options.Set(OperationKey, operation);
        if (source != null) m.Options.Set(SourceKey, source);
        return m;
    }
}
