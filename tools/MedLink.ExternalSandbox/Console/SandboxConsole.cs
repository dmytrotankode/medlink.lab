using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static MedLink.ExternalSandbox.ConsolePage;

namespace MedLink.ExternalSandbox;

/// <summary>
/// Пульт оператора «зовнішніх систем» (/sandbox): огляд, сторінка кожної системи (стан, дії, сценарії), журнал обміну.
/// Усі посилання будуються від PathBase, тож пульт працює і напряму (127.0.0.1:5195/sandbox), і за nginx (/lab-v2/sandbox/).
/// </summary>
public static class SandboxConsole
{
    private const string Css = """
        :root{--p:#1976d2;--p2:#e3f0fc;--bg:#f5f7fa;--line:#e3e8ee;--txt:#1f2a37;--muted:#6b7785;--ok:#2e7d32;--bad:#c62828;--warn:#ef6c00}
        *{box-sizing:border-box}body{margin:0;font:14px/1.45 Roboto,"Segoe UI",Arial,sans-serif;color:var(--txt);background:var(--bg)}
        header{height:52px;background:#fff;border-bottom:1px solid var(--line);display:flex;align-items:center;padding:0 20px;gap:12px;position:sticky;top:0;z-index:2}
        header .logo{font-weight:600;color:var(--p);font-size:16px}header .sub{color:var(--muted)}
        .wrap{display:flex;min-height:calc(100vh - 52px)}nav{width:230px;background:#fff;border-right:1px solid var(--line);padding:12px 0;flex-shrink:0}
        nav a{display:flex;justify-content:space-between;padding:8px 20px;color:var(--txt);text-decoration:none}nav a:hover{background:var(--bg)}nav a.on{background:var(--p2);color:var(--p);font-weight:500;border-right:3px solid var(--p)}
        nav .sep{height:1px;background:var(--line);margin:8px 0}main{flex:1;padding:20px 24px;max-width:1500px;min-width:0}
        h1{font-size:20px;font-weight:500;margin:0 0 4px}h2{font-size:15px;font-weight:500;margin:22px 0 8px}p.hint,.muted{color:var(--muted);margin:0 0 8px}p.empty{color:var(--muted)}
        .cards{display:grid;grid-template-columns:repeat(auto-fill,minmax(280px,1fr));gap:12px}.card{background:#fff;border:1px solid var(--line);border-radius:6px;padding:14px 16px}
        .card h3{margin:0 0 6px;font-size:15px;font-weight:500}.card a{color:var(--p);text-decoration:none}
        .cols{display:grid;grid-template-columns:minmax(0,1.6fr) minmax(320px,1fr);gap:16px;align-items:start}@media(max-width:1100px){.cols{grid-template-columns:1fr}}
        .panel{background:#fff;border:1px solid var(--line);border-radius:6px;padding:4px 16px 14px}
        .tbl{overflow:auto;background:#fff;border:1px solid var(--line);border-radius:6px}table{border-collapse:collapse;width:100%;font-size:13px}
        th{background:#fafbfc;color:var(--muted);font-weight:500;text-align:left;padding:7px 10px;border-bottom:1px solid var(--line);white-space:nowrap}
        td{padding:6px 10px;border-bottom:1px solid var(--line);vertical-align:top}tr:last-child td{border-bottom:0}td a{color:var(--p);text-decoration:none}
        .st{font-weight:500}.ok{color:var(--ok)}.bad{color:var(--bad)}.warn{color:var(--warn)}
        .badge{display:inline-block;padding:1px 8px;border-radius:10px;background:#eef2f6;font-size:12px;white-space:nowrap}.badge.ok{background:#e8f5e9;color:var(--ok)}.badge.bad{background:#fdecea;color:var(--bad)}.badge.warn{background:#fff3e0;color:var(--warn)}.badge.p{background:var(--p2);color:var(--p)}
        form.inline{display:inline}.btn{font:inherit;padding:5px 12px;margin:2px 4px 2px 0;border:1px solid var(--p);background:#fff;color:var(--p);border-radius:4px;cursor:pointer}
        .btn.primary{background:var(--p);color:#fff}.btn.danger{border-color:var(--bad);color:var(--bad)}.btn:hover{filter:brightness(.96)}
        label{display:block;margin:6px 0 2px;color:var(--muted);font-size:12px}input,select,textarea{font:inherit;padding:5px 8px;border:1px solid #cfd6de;border-radius:4px;background:#fff;max-width:100%}
        .row{display:flex;flex-wrap:wrap;gap:8px;align-items:flex-end}.row>div{min-width:120px}pre{white-space:pre-wrap;word-break:break-word;margin:0;font:12px/1.4 Consolas,monospace;background:#fafbfc;border:1px solid var(--line);border-radius:4px;padding:8px;max-height:480px;overflow:auto}
        .filters{background:#fff;border:1px solid var(--line);border-radius:6px;padding:10px 14px;margin-bottom:12px}ul.plain{margin:4px 0;padding-left:18px}.svc{columns:2;font-size:13px}.svc label{color:var(--txt);font-size:13px;margin:2px 0}
        """;

    public static void Map(WebApplication app, ModuleRegistry registry)
    {
        app.MapGet("/", (HttpContext ctx) => Results.Redirect((ctx.Request.PathBase.Value ?? "") + "/sandbox/"));
        app.MapGet("/health", (SandboxDatabase db, ModuleRegistry reg, IServiceProvider sp) => Results.Json(new
        {
            status = "ok", database = db.Enabled ? db.DatabaseName : null, databaseError = db.Configured && !db.Enabled ? db.LastError : null,
            modules = reg.All.Select(m => m.Code), gateway = sp.GetService<Modules.EheOutboxGateway>()?.Enabled ?? false,
            misSender = sp.GetService<Modules.MisReferralSender>()?.Configured ?? false
        }));

        var g = app.MapGroup("/sandbox");
        g.MapGet("/", (HttpContext ctx, string? module) => module != null && registry.Find(module) != null
            ? Results.Redirect((ctx.Request.PathBase.Value ?? "") + "/sandbox/" + module) : Overview(ctx, registry));
        g.MapGet("/login", (HttpContext ctx) => LoginPage(ctx, null));
        g.MapPost("/login", async (HttpContext ctx, SandboxOptions o) =>
        {
            var f = await ctx.Request.ReadFormAsync();
            if (string.IsNullOrEmpty(o.OperatorKey) || !FixedEquals(f["key"].ToString(), o.OperatorKey)) return LoginPage(ctx, "Невірний ключ оператора");
            ctx.Response.Cookies.Append(OperatorCookie, OperatorToken(o.OperatorKey), new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Path = (ctx.Request.PathBase.Value ?? "") + "/sandbox", MaxAge = TimeSpan.FromDays(7) });
            return Results.Redirect((ctx.Request.PathBase.Value ?? "") + "/sandbox/");
        });

        g.MapGet("/journal", (HttpContext ctx, string? module, string? direction, string? q, string? corr, bool? errors, long? before) => JournalPage(ctx, registry, new JournalQuery
        {
            Module = Empty(module), Direction = Empty(direction), Text = Empty(q), Correlation = Empty(corr), OnlyErrors = errors == true, BeforeId = before, Take = 100
        }));
        g.MapGet("/journal/{id:long}", (HttpContext ctx, long id) => EntryPage(ctx, registry, id));
        g.MapPost("/actions/journal-clear", async (HttpContext ctx, SandboxJournal j) => { await j.ClearAsync(); return Back(ctx, "/sandbox/journal"); });
        g.MapPost("/actions/reset", async (HttpContext ctx, SandboxStore s, SandboxJournal j) => { s.Reset(); await j.ClearAsync(); return Back(ctx, "/sandbox/"); });

        // JSON для автоматики (диригент дня, тести, curl)
        g.MapGet("/api/journal", async (SandboxJournal j, string? module, string? direction, string? q, string? corr, bool? errors, int? take, long? before) =>
            Results.Json(await j.QueryAsync(new JournalQuery { Module = Empty(module), Direction = Empty(direction), Text = Empty(q), Correlation = Empty(corr), OnlyErrors = errors == true, Take = take ?? 200, BeforeId = before })));
        g.MapGet("/api/journal/{id:long}", async (SandboxJournal j, long id) => await j.GetAsync(id) is { } e ? Results.Json(e) : Results.NotFound());
        g.MapGet("/api/scenarios", (ScenarioEngine e) => Results.Json(registry.All.Select(m => new { module = m.Code, title = m.Title, mode = e.ModeOf(m.Code), rules = e.Rules(m.Code), operations = m.Operations })));
        g.MapPost("/api/{module}/mode", async (string module, HttpRequest r, ScenarioEngine e) =>
        {
            if (registry.Find(module) is null) return Results.NotFound();
            var b = await Modules.PayModule.ReadJsonAsync(r);
            try { e.SetMode(module, b?["mode"]?.ToString() ?? ScenarioModes.Auto, Int(b?["delayMs"]), Int(b?["flakyPercent"])); }
            catch (ArgumentException ex) { return Results.Json(new { error = ex.Message }, statusCode: 400); }
            return Results.Json(e.ModeOf(module));
        });
        g.MapPost("/api/{module}/next", async (string module, HttpRequest r, ScenarioEngine e) =>
        {
            if (registry.Find(module) is null) return Results.NotFound();
            var b = await Modules.PayModule.ReadJsonAsync(r);
            try { return Results.Json(e.AddRule(module, b?["op"]?.ToString(), b?["outcome"]?.ToString() ?? "", Int(b?["count"]) ?? 1, Int(b?["delayMs"]) ?? 0, Int(b?["http"]), b?["message"]?.ToString())); }
            catch (ArgumentException ex) { return Results.Json(new { error = ex.Message }, statusCode: 400); }
        });
        g.MapPost("/api/{module}/reset", (string module, ScenarioEngine e) => { e.Reset(module); return Results.Json(new { reset = module }); });
        g.MapDelete("/api/rules/{id}", (string id, ScenarioEngine e) => e.RemoveRule(id) ? Results.NoContent() : Results.NotFound());

        // Форми пульту
        g.MapPost("/{module}/mode", async (HttpContext ctx, string module, ScenarioEngine e) =>
        {
            var f = await ctx.Request.ReadFormAsync();
            if (registry.Find(module) is null) return Results.NotFound();
            e.SetMode(module, ScenarioModes.All.Contains(f["mode"].ToString()) ? f["mode"].ToString() : ScenarioModes.Auto, IntOf(f["delayMs"]), IntOf(f["flakyPercent"]));
            return Back(ctx, "/sandbox/" + module);
        });
        g.MapPost("/{module}/next", async (HttpContext ctx, string module, ScenarioEngine e) =>
        {
            var f = await ctx.Request.ReadFormAsync();
            if (registry.Find(module) is null) return Results.NotFound();
            var count = f["sticky"] == "on" ? 0 : IntOf(f["count"]) ?? 1;
            try { e.AddRule(module, f["op"], f["outcome"], count, IntOf(f["delayMs"]) ?? 0, IntOf(f["http"]), f["message"]); }
            catch (ArgumentException) { }
            return Back(ctx, "/sandbox/" + module);
        });
        g.MapPost("/{module}/rules/{id}/delete", (HttpContext ctx, string module, string id, ScenarioEngine e) => { e.RemoveRule(id); return Back(ctx, "/sandbox/" + module); });
        g.MapPost("/{module}/reset-scenarios", (HttpContext ctx, string module, ScenarioEngine e) => { e.Reset(module); return Back(ctx, "/sandbox/" + module); });

        foreach (var m in registry.All) m.MapConsole(app.MapGroup("/sandbox/" + m.Code));
        g.MapGet("/{module}", (HttpContext ctx, string module) => registry.Find(module) is { } m ? ModulePage(ctx, registry, m) : Results.NotFound());
    }

    private static string? Empty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
    private static int? Int(JsonNode? n) => n == null ? null : int.TryParse(n.ToString(), out var v) ? v : null;
    public static int? IntOf(string? s) => int.TryParse(s, out var v) ? v : null;

    /// <summary>Повернення на сторінку пульту після дії (з урахуванням префікса).</summary>
    public static IResult Back(HttpContext ctx, string path) => Results.Redirect((ctx.Request.PathBase.Value ?? "") + path);

    // ------------------------------------------------------------------ вхід оператора
    public const string OperatorCookie = "sbx_operator";
    public const string OperatorHeader = "X-Sandbox-Operator-Key";

    private static string OperatorToken(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("sandbox-operator:" + key))).ToLowerInvariant();
    private static bool FixedEquals(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    /// <summary>Пульт /sandbox закривається ключем оператора (Sandbox:OperatorKey), якщо його задано.</summary>
    public static async Task OperatorGuard(HttpContext ctx, Func<Task> next)
    {
        var o = ctx.RequestServices.GetRequiredService<SandboxOptions>();
        var p = ctx.Request.Path;
        if (string.IsNullOrEmpty(o.OperatorKey) || !p.StartsWithSegments("/sandbox") || p.StartsWithSegments("/sandbox/login")) { await next(); return; }
        var header = ctx.Request.Headers[OperatorHeader].FirstOrDefault();
        var cookie = ctx.Request.Cookies[OperatorCookie];
        if ((header != null && FixedEquals(header, o.OperatorKey)) || (cookie != null && FixedEquals(cookie, OperatorToken(o.OperatorKey)))) { await next(); return; }
        if (p.StartsWithSegments("/sandbox/api")) { ctx.Response.StatusCode = 401; await ctx.Response.WriteAsJsonAsync(new { error = "Потрібен ключ оператора пісочниці" }); return; }
        ctx.Response.Redirect((ctx.Request.PathBase.Value ?? "") + "/sandbox/login");
    }

    private static IResult LoginPage(HttpContext ctx, string? error)
    {
        var p = new ConsolePage(ctx);
        p.Raw($"<!doctype html><html lang=uk><head><meta charset=utf-8><title>Вхід — стенди зовнішніх систем</title><style>{Css}</style></head><body>")
         .Raw("<header><span class=logo>MedLink</span><span class=sub>Стенди зовнішніх систем</span></header><main style=\"max-width:380px;margin:40px auto\"><div class=panel><h2>Вхід оператора</h2>")
         .Raw(error != null ? $"<p class=bad>{H(error)}</p>" : "")
         .Raw($"<form method=post action=\"{H(p.Url("/sandbox/login"))}\"><label>Ключ оператора</label><input type=password name=key autofocus style=\"width:100%\"><p><button class=\"btn primary\">Увійти</button></p></form></div></main></body></html>");
        return p.Html();
    }

    // ------------------------------------------------------------------ розмітка
    public static void Open(ConsolePage p, ModuleRegistry registry, string title, string? active, bool refresh = false)
    {
        var e = p.Services.GetRequiredService<ScenarioEngine>();
        p.Raw($"<!doctype html><html lang=uk><head><meta charset=utf-8><meta name=viewport content=\"width=device-width,initial-scale=1\"><title>{H(title)} — стенди зовнішніх систем</title>");
        if (refresh) p.Raw("<meta http-equiv=refresh content=15>");
        p.Raw($"<style>{Css}</style></head><body><header><span class=logo>MedLink</span><span class=sub>Стенди зовнішніх систем</span></header><div class=wrap><nav>");
        p.Raw($"<a href=\"{H(p.Url("/sandbox/"))}\" class=\"{(active == "" ? "on" : "")}\">Огляд</a>");
        foreach (var m in registry.All)
        {
            var mode = e.ModeOf(m.Code).Mode;
            var mark = mode == ScenarioModes.Auto ? (e.Rules(m.Code).Count > 0 ? Badge("правила", "warn") : "") : Badge(ScenarioModes.Label(mode), mode is ScenarioModes.Down or ScenarioModes.Timeout ? "bad" : "warn");
            p.Raw($"<a href=\"{H(p.Url("/sandbox/" + m.Code))}\" class=\"{(active == m.Code ? "on" : "")}\"><span>{H(m.Title)}</span>{mark}</a>");
        }
        p.Raw($"<div class=sep></div><a href=\"{H(p.Url("/sandbox/journal"))}\" class=\"{(active == "journal" ? "on" : "")}\">Журнал обміну</a></nav><main>");
    }

    public static IResult Close(ConsolePage p) { p.Raw("</main></div></body></html>"); return p.Html(); }

    // ------------------------------------------------------------------ огляд
    private static IResult Overview(HttpContext ctx, ModuleRegistry registry)
    {
        var p = new ConsolePage(ctx);
        var e = p.Services.GetRequiredService<ScenarioEngine>();
        var db = p.Services.GetRequiredService<SandboxDatabase>();
        Open(p, registry, "Огляд", "", refresh: true);
        p.Raw("<h1>Стенди зовнішніх систем</h1><p class=hint>ЛІС працює з цими системами своїми справжніми клієнтами. Для кожної системи можна задати поведінку: щасливий шлях, відмову, помилку, таймаут чи недоступність.</p>");
        p.Raw("<div class=cards>");
        lock (p.Store.Gate)
            foreach (var m in registry.All)
            {
                var mode = e.ModeOf(m.Code);
                var rules = e.Rules(m.Code).Count;
                p.Raw($"<div class=card><h3><a href=\"{H(p.Url("/sandbox/" + m.Code))}\">{H(m.Title)}</a></h3><p class=muted>{H(m.Description)}</p>")
                 .Raw($"<p>{Badge(ScenarioModes.Label(mode.Mode), mode.Mode == ScenarioModes.Auto ? "ok" : "warn")} {(rules > 0 ? Badge($"правил: {rules}", "warn") : "")}</p>")
                 .Raw($"<p class=muted>{H(m.Summary(p.Store.State))}</p></div>");
            }
        p.Raw("</div>");
        p.Section("Журнал обміну", db.Enabled ? $"Зберігається в базі {db.DatabaseName} ({p.Options.Database.RetentionDays} днів)." : db.Configured ? $"База недоступна ({db.LastError}); журнал у пам'яті." : "Журнал у пам'яті (останні записи).");
        RenderJournal(p, registry, p.Services.GetRequiredService<SandboxJournal>().QueryAsync(new JournalQuery { Take = 20 }).GetAwaiter().GetResult());
        p.Raw("<p>" + p.Link("/sandbox/journal", "Увесь журнал") + "</p><h2>Обслуговування</h2>")
         .Raw(p.Button("/sandbox/actions/reset", "Скинути стан усіх систем", "Скинути стан усіх систем і журнал? Дані ЛІС не змінюються.", "danger"));
        return Close(p);
    }

    // ------------------------------------------------------------------ сторінка системи
    private static IResult ModulePage(HttpContext ctx, ModuleRegistry registry, ISandboxModule m)
    {
        var p = new ConsolePage(ctx);
        Open(p, registry, m.Title, m.Code);
        p.Raw($"<h1>{H(m.Title)}</h1><p class=hint>{H(m.Description)}</p><div class=cols><div>");
        m.RenderPanel(p);
        p.Raw("</div><div class=panel>");
        ScenarioPanel(p, m);
        p.Raw("</div></div>");
        p.Section("Обмін");
        RenderJournal(p, registry, p.Services.GetRequiredService<SandboxJournal>().QueryAsync(new JournalQuery { Module = m.Code, Take = 40 }).GetAwaiter().GetResult());
        p.Raw("<p>" + p.Link("/sandbox/journal?module=" + m.Code, "Увесь обмін системи") + "</p>");
        return Close(p);
    }

    private static void ScenarioPanel(ConsolePage p, ISandboxModule m)
    {
        var e = p.Services.GetRequiredService<ScenarioEngine>();
        var mode = e.ModeOf(m.Code);
        p.Section("Поведінка системи", "Режим діє на всі запити, доки його не змінять. Правила «наступні N запитів» мають перевагу над режимом.");
        p.Raw($"<form method=post action=\"{H(p.Url($"/sandbox/{m.Code}/mode"))}\"><div class=row><div><label>Режим</label><select name=mode>");
        foreach (var md in ScenarioModes.All) p.Raw($"<option value={md}{(md == mode.Mode ? " selected" : "")}>{H(ScenarioModes.Label(md))}</option>");
        p.Raw($"</select></div><div><label>Затримка, мс</label><input name=delayMs type=number min=0 value={mode.DelayMs} style=\"width:100px\"></div>")
         .Raw($"<div><label>Збоїв, %</label><input name=flakyPercent type=number min=0 max=100 value={mode.FlakyPercent} style=\"width:80px\"></div><div><button class=\"btn primary\">Застосувати</button></div></div></form>");

        p.Raw("<h2>Наступні запити</h2>")
         .Raw($"<form method=post action=\"{H(p.Url($"/sandbox/{m.Code}/next"))}\"><div class=row><div><label>Операція</label><select name=op><option value=\"*\">будь-яка</option>");
        foreach (var op in m.Operations) p.Raw($"<option value=\"{H(op.Code)}\">{H(op.Title)}</option>");
        p.Raw("</select></div><div><label>Результат</label><select name=outcome>");
        foreach (var o in ScenarioOutcomes.All.Where(x => x != ScenarioOutcomes.Ok)) p.Raw($"<option value={o}>{H(ScenarioOutcomes.Label(o))}</option>");
        p.Raw("<option value=ok>Щасливий шлях</option></select></div><div><label>Скільки разів</label><input name=count type=number min=1 value=1 style=\"width:70px\"></div>")
         .Raw("<div><label><input type=checkbox name=sticky> постійно</label></div></div><div class=row><div><label>Код HTTP</label><input name=http type=number min=100 max=599 style=\"width:80px\" placeholder=\"типовий\"></div>")
         .Raw("<div><label>Затримка, мс</label><input name=delayMs type=number min=0 value=0 style=\"width:90px\"></div><div style=\"flex:1\"><label>Повідомлення</label><input name=message style=\"width:100%\" placeholder=\"текст відмови чи помилки\"></div>")
         .Raw("<div><button class=\"btn primary\">Додати</button></div></div></form>");

        var rules = e.Rules(m.Code);
        if (rules.Count > 0)
            p.Table(new[] { "Операція", "Результат", "Залишилось", "" }, rules.Select(r => new[]
            {
                H(r.Op == "*" ? "будь-яка" : m.Operations.FirstOrDefault(o => o.Code == r.Op)?.Title ?? r.Op),
                H(ScenarioOutcomes.Label(r.Outcome)) + (r.Http is { } h ? $" · {h}" : "") + (r.DelayMs > 0 ? $" · {r.DelayMs} мс" : "") + (r.Message != null ? $"<br><span class=muted>{H(r.Message)}</span>" : ""),
                r.Remaining?.ToString() ?? "постійно",
                p.Button($"/sandbox/{m.Code}/rules/{r.Id}/delete", "Прибрати")
            }));
        if (mode.Mode != ScenarioModes.Auto || rules.Count > 0) p.Raw("<p>" + p.Button($"/sandbox/{m.Code}/reset-scenarios", "Повернути щасливий шлях") + "</p>");

        var async = m.Operations.Where(o => o.Async || o.Hint != null).ToList();
        if (async.Count > 0)
        {
            p.Raw("<h2>Що означають результати</h2><ul class=plain>");
            foreach (var o in async) p.Raw($"<li><b>{H(o.Title)}</b>{(o.Hint != null ? ": " + H(o.Hint) : "")}</li>");
            p.Raw("</ul>");
        }
        if (m.MagicValues.Count > 0)
        {
            p.Raw("<h2>Особливі значення в даних</h2><ul class=plain>");
            foreach (var v in m.MagicValues) p.Raw($"<li>{H(v)}</li>");
            p.Raw("</ul>");
        }
    }

    // ------------------------------------------------------------------ журнал
    public static void RenderJournal(ConsolePage p, ModuleRegistry registry, IReadOnlyList<JournalEntry> entries) =>
        p.Table(new[] { "Час", "Напрям", "Система", "Операція", "Запит", "Код", "мс", "Сценарій" }, entries.Select(e => new[]
        {
            $"<a href=\"{H(p.Url("/sandbox/journal/" + e.Id))}\">{When(e.At)}</a>",
            e.Direction switch { "IN" => "ЛІС → система", "OUT" => "система → ЛІС", _ => "подія" },
            H(registry.Find(e.Module)?.Title ?? e.Module),
            H(e.Operation),
            (e.Method != null ? H(e.Method) + " " : "") + H(Short(e.Path, 90)) + (e.Note != null ? $"<br><span class=muted>{H(Short(e.Note, 160))}</span>" : ""),
            e.Direction == "NOTE" ? "" : Code(e.Status),
            e.Direction == "NOTE" ? "" : e.Ms.ToString(),
            string.IsNullOrEmpty(e.Scenario) ? "" : Badge(e.Scenario!, "warn")
        }), "Обміну ще не було");

    private static string Short(string? s, int n) => s == null ? "" : s.Length > n ? s[..n] + "…" : s;

    private static IResult JournalPage(HttpContext ctx, ModuleRegistry registry, JournalQuery q)
    {
        var p = new ConsolePage(ctx);
        var j = p.Services.GetRequiredService<SandboxJournal>();
        Open(p, registry, "Журнал обміну", "journal", refresh: q.BeforeId == null);
        p.Raw("<h1>Журнал обміну</h1><p class=hint>Запити ЛІС до систем і виклики систем у ЛІС: тіла запитів і відповідей (секрети приховано), код, тривалість, кореляція, сценарій.</p>");
        p.Raw($"<form class=filters method=get action=\"{H(p.Url("/sandbox/journal"))}\"><div class=row><div><label>Система</label><select name=module><option value=\"\">усі</option>");
        foreach (var m in registry.All) p.Raw($"<option value={m.Code}{(q.Module == m.Code ? " selected" : "")}>{H(m.Title)}</option>");
        p.Raw("</select></div><div><label>Напрям</label><select name=direction><option value=\"\">усі</option>")
         .Raw($"<option value=IN{(q.Direction == "IN" ? " selected" : "")}>ЛІС → система</option><option value=OUT{(q.Direction == "OUT" ? " selected" : "")}>система → ЛІС</option><option value=NOTE{(q.Direction == "NOTE" ? " selected" : "")}>події</option></select></div>")
         .Raw($"<div><label>Пошук у тілах</label><input name=q value=\"{H(q.Text)}\"></div><div><label>Кореляція</label><input name=corr value=\"{H(q.Correlation)}\"></div>")
         .Raw($"<div><label><input type=checkbox name=errors value=true{(q.OnlyErrors ? " checked" : "")}> лише збої й сценарії</label></div><div><button class=\"btn primary\">Показати</button></div></div></form>");
        var rows = j.QueryAsync(q).GetAwaiter().GetResult();
        RenderJournal(p, registry, rows);
        if (rows.Count == q.Take)
        {
            var qs = $"?module={q.Module}&direction={q.Direction}&q={Uri.EscapeDataString(q.Text ?? "")}&corr={Uri.EscapeDataString(q.Correlation ?? "")}{(q.OnlyErrors ? "&errors=true" : "")}&before={rows[^1].Id}";
            p.Raw("<p>" + p.Link("/sandbox/journal" + qs, "Старіші записи") + "</p>");
        }
        p.Raw("<p>" + p.Button("/sandbox/actions/journal-clear", "Очистити журнал", "Очистити журнал обміну?", "danger") + "</p>");
        return Close(p);
    }

    private static IResult EntryPage(HttpContext ctx, ModuleRegistry registry, long id)
    {
        var p = new ConsolePage(ctx);
        var e = p.Services.GetRequiredService<SandboxJournal>().GetAsync(id).GetAwaiter().GetResult();
        Open(p, registry, "Запис журналу", "journal");
        if (e == null) { p.Raw("<h1>Запис не знайдено</h1>"); return Close(p); }
        p.Raw($"<h1>{H(registry.Find(e.Module)?.Title ?? e.Module)}: {H(e.Operation ?? e.Note ?? "")}</h1><div class=panel>");
        p.Table(new[] { "Поле", "Значення" }, new[]
        {
            new[] { "Час", When(e.At) },
            new[] { "Напрям", e.Direction switch { "IN" => "ЛІС → система", "OUT" => "система → ЛІС", _ => "подія" } },
            new[] { "Запит", H(e.Method) + " " + H(e.Path) },
            new[] { "Код відповіді", e.Direction == "NOTE" ? "" : Code(e.Status) + $" за {e.Ms} мс" },
            new[] { "Кореляція", e.CorrelationId == null ? "" : p.Link("/sandbox/journal?corr=" + Uri.EscapeDataString(e.CorrelationId), e.CorrelationId) },
            new[] { "Організація", H(e.TenantId) },
            new[] { "Сценарій", H(e.Scenario) },
            new[] { "Ініціатор", H(e.Source) },
            new[] { "Примітка", H(e.Note) }
        }.Where(r => r[1] != ""));
        p.Raw("</div>");
        if (!string.IsNullOrEmpty(e.Request)) p.Section("Тіло запиту").Raw($"<pre>{H(Pretty(e.Request))}</pre>");
        if (!string.IsNullOrEmpty(e.Response)) p.Section("Тіло відповіді").Raw($"<pre>{H(Pretty(e.Response))}</pre>");
        return Close(p);
    }
}
