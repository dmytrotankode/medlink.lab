using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace MedLink.ExternalSandbox;

public sealed record JournalEntry(long Id, DateTime At, string Direction, string Module, string Method, string Path, int? Status, int Ms, string? Request, string? Response, string? Note);

/// <summary>Журнал обміну: вхідні запити до емулятора і вихідні виклики емулятора (callback, події, направлення).</summary>
public sealed class SandboxJournal
{
    private readonly ConcurrentQueue<JournalEntry> _items = new();
    private readonly int _size;
    private long _seq;

    public SandboxJournal(SandboxOptions o) => _size = Math.Max(50, o.JournalSize);

    public IReadOnlyList<JournalEntry> Items => _items.Reverse().ToList();

    public void Add(string direction, string module, string method, string path, int? status, int ms, string? request, string? response, string? note = null)
    {
        _items.Enqueue(new JournalEntry(Interlocked.Increment(ref _seq), DateTime.UtcNow, direction, module, method, path, status, ms, Mask(request), Mask(response), note));
        while (_items.Count > _size && _items.TryDequeue(out _)) { }
    }

    public void Note(string module, string text) => Add("NOTE", module, "", "", null, 0, null, null, text);

    public void Clear() { while (_items.TryDequeue(out _)) { } }

    private static readonly Regex Secrets = new("\"(pin_code|access_token|password|client_secret)\"\\s*:\\s*\"[^\"]*\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Signed = new("\"(signed_data|signedData)\"\\s*:\\s*\"([^\"]{0,40})[^\"]*\"", RegexOptions.Compiled);

    public static string? Mask(string? s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        s = Secrets.Replace(s, m => $"\"{m.Groups[1].Value}\":\"***\"");
        s = Signed.Replace(s, m => $"\"{m.Groups[1].Value}\":\"{m.Groups[2].Value}…\"");
        return s.Length > 4000 ? s[..4000] + "…" : s;
    }

    public static string ModuleOf(string path)
    {
        var p = path.TrimStart('/');
        var i = p.IndexOf('/');
        return (i < 0 ? p : p[..i]).ToLowerInvariant();
    }
}

/// <summary>Записує в журнал усі вхідні запити модулів (крім службової сторінки).</summary>
public sealed class JournalMiddleware
{
    private readonly RequestDelegate _next;
    private static readonly string[] Modules = { "pay", "prro", "ehealth", "mis", "insurance", "accounting", "pbx" };

    public JournalMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext ctx, SandboxJournal journal)
    {
        var module = SandboxJournal.ModuleOf(ctx.Request.Path);
        if (!Modules.Contains(module) || ctx.Request.Path.StartsWithSegments("/pay/checkout")) { await _next(ctx); return; }
        ctx.Request.EnableBuffering();
        string? reqBody = null;
        if (ctx.Request.ContentLength is > 0 || ctx.Request.Headers.TransferEncoding.Count > 0)
        {
            using var reader = new StreamReader(ctx.Request.Body, Encoding.UTF8, leaveOpen: true);
            reqBody = await reader.ReadToEndAsync();
            ctx.Request.Body.Position = 0;
        }
        var original = ctx.Response.Body;
        using var buffer = new MemoryStream();
        ctx.Response.Body = buffer;
        var sw = Stopwatch.StartNew();
        try { await _next(ctx); }
        finally
        {
            buffer.Position = 0;
            var respBody = await new StreamReader(buffer, Encoding.UTF8).ReadToEndAsync();
            buffer.Position = 0;
            await buffer.CopyToAsync(original);
            ctx.Response.Body = original;
            journal.Add("IN", module, ctx.Request.Method, ctx.Request.Path + ctx.Request.QueryString, ctx.Response.StatusCode, (int)sw.ElapsedMilliseconds, reqBody, respBody);
        }
    }
}

/// <summary>Записує в журнал вихідні виклики емулятора (у ЛІС).</summary>
public sealed class JournalOutboundHandler : DelegatingHandler
{
    private readonly SandboxJournal _journal;
    public JournalOutboundHandler(SandboxJournal journal) => _journal = journal;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
        var module = request.Options.TryGetValue(new HttpRequestOptionsKey<string>("module"), out var m) ? m : "out";
        var sw = Stopwatch.StartNew();
        try
        {
            var resp = await base.SendAsync(request, ct);
            var text = resp.Content == null ? null : await resp.Content.ReadAsStringAsync(ct);
            _journal.Add("OUT", module, request.Method.Method, request.RequestUri?.ToString() ?? "", (int)resp.StatusCode, (int)sw.ElapsedMilliseconds, body, text);
            return resp;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _journal.Add("OUT", module, request.Method.Method, request.RequestUri?.ToString() ?? "", null, (int)sw.ElapsedMilliseconds, body, null, "Недоступно: " + ex.Message);
            throw;
        }
    }
}

public static class Outbound
{
    public const string ClientName = "sandbox-outbound";
    public static HttpRequestMessage Tag(this HttpRequestMessage m, string module) { m.Options.Set(new HttpRequestOptionsKey<string>("module"), module); return m; }
}
