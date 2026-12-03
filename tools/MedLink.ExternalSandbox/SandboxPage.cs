using System.Net;
using System.Text;
using MedLink.ExternalSandbox.Modules;

namespace MedLink.ExternalSandbox;

/// <summary>Службова сторінка /sandbox: журнал обміну, стан модулів і ручні дії.</summary>
public static class SandboxPage
{
    private static string H(object? s) => WebUtility.HtmlEncode(s?.ToString() ?? "");

    public static void Map(WebApplication app)
    {
        app.MapGet("/", () => Results.Redirect("/sandbox"));
        app.MapGet("/health", (EheOutboxGateway gw, MisReferralSender mis) => Results.Json(new { status = "ok", gateway = gw.Enabled, misSender = mis.Configured }));
        app.MapGet("/sandbox/journal", (SandboxJournal j, string? module, int? take) => Results.Json(j.Items.Where(e => module == null || e.Module == module).Take(take ?? 200)));
        app.MapGet("/sandbox", Render);

        app.MapPost("/sandbox/actions/mis-send", async (MisReferralSender s, int? template, CancellationToken ct) => { await s.SendAsync(template, ct); return Results.Redirect("/sandbox?module=mis"); });
        app.MapPost("/sandbox/actions/gateway-run", async (EheOutboxGateway g, CancellationToken ct) => { await g.RunOnceAsync(ct); return Results.Redirect("/sandbox?module=ehealth"); });
        app.MapPost("/sandbox/actions/guarantee/{id}/{decision}", (string id, string decision, SandboxStore store, SandboxOptions o) =>
        {
            lock (store.Gate)
                if (store.State.Guarantees.TryGetValue(id, out var g) && g.Status == "PENDING")
                {
                    if (decision == "reject") { g.Status = "REJECTED"; g.ReasonCode = "OTHER"; g.ReasonText = "Відмовлено лікарем-експертом страхової"; g.UpdatedAt = DateTime.UtcNow; foreach (var s in g.Services) s.Approved = false; }
                    else g.DecideAt = DateTime.UtcNow;
                }
            InsuranceModule.Tick(store, o);
            return Results.Redirect("/sandbox?module=insurance");
        });
        app.MapPost("/sandbox/actions/journal-clear", (SandboxJournal j) => { j.Clear(); return Results.Redirect("/sandbox"); });
        app.MapPost("/sandbox/actions/reset", (SandboxStore s, SandboxJournal j) => { s.Reset(); j.Clear(); return Results.Redirect("/sandbox"); });
    }

    private static IResult Render(SandboxJournal journal, SandboxStore store, SandboxOptions o, EheOutboxGateway gw, MisReferralSender mis, string? module)
    {
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=uk><head><meta charset=utf-8><meta name=viewport content=\"width=device-width,initial-scale=1\"><title>Емулятор зовнішніх сервісів</title>");
        sb.Append("<meta http-equiv=refresh content=10><style>body{font-family:Segoe UI,Roboto,sans-serif;margin:16px;color:#1d2733;background:#f7f9fb}h1{font-size:20px}h2{font-size:16px;margin:20px 0 6px}" +
                  "table{border-collapse:collapse;width:100%;background:#fff;font-size:12px}td,th{border:1px solid #e2e8f0;padding:4px 6px;text-align:left;vertical-align:top}th{background:#eef2f6}" +
                  "nav a{margin-right:10px}form{display:inline}button{padding:4px 10px;margin:2px;border:1px solid #9fb3c8;background:#fff;border-radius:4px;cursor:pointer}" +
                  ".ok{color:#1b7f3a}.bad{color:#b3261e}pre{white-space:pre-wrap;word-break:break-all;margin:0;max-height:120px;overflow:auto;font-size:11px}</style></head><body>");
        sb.Append("<h1>Емулятор зовнішніх сервісів</h1><nav><a href=/sandbox>Усі</a>");
        foreach (var m in new[] { "pay", "prro", "ehealth", "mis", "insurance", "accounting", "pbx" }) sb.Append($"<a href=\"/sandbox?module={m}\">{m}</a>");
        sb.Append("</nav>");

        lock (store.Gate)
        {
            var s = store.State;
            if (module is null or "pay")
            {
                sb.Append("<h2>Платежі й термінали</h2><table><tr><th>Платіж</th><th>Термінал</th><th>Сума</th><th>Стан</th><th>Код авторизації</th><th>Призначення</th><th>Час</th></tr>");
                foreach (var p in s.Payments.Values.OrderByDescending(x => x.CreatedAt).Take(20))
                    sb.Append($"<tr><td>{H(p.Id)}</td><td>{H(p.TerminalId ?? "онлайн")}</td><td>{p.AmountKop / 100m:0.00}</td><td class=\"{(p.Status == "success" ? "ok" : p.Status == "failure" ? "bad" : "")}\">{H(p.Status)} {H(p.FailureReason)}</td><td>{H(p.AuthCode)}</td><td>{H(p.Reference)}</td><td>{p.CreatedAt:dd.MM HH:mm:ss}</td></tr>");
                sb.Append("</table>");
            }
            if (module is null or "prro")
            {
                sb.Append($"<h2>ПРРО {H(o.Prro.FiscalNumber)}: чеки</h2><table><tr><th>Фіскальний номер</th><th>Вид</th><th>Сума</th><th>Зміна</th><th>Перевірка</th><th>Час</th></tr>");
                foreach (var r in s.PrroReceipts.Values.OrderByDescending(x => x.CreatedAt).Take(20))
                    sb.Append($"<tr><td>{H(r.FiscalCode)}</td><td>{(r.Type == "RETURN" ? "повернення" : "продаж")}</td><td>{r.TotalSum / 100m:0.00}</td><td>{H(s.PrroShifts.GetValueOrDefault(r.ShiftId)?.Serial)}</td><td><a href=\"/prro/check?id={H(r.FiscalCode)}\">QR</a></td><td>{r.CreatedAt:dd.MM HH:mm:ss}</td></tr>");
                sb.Append("</table><table><tr><th>Z-звіт</th><th>Продажі</th><th>Повернення</th><th>Чеків</th><th>Час</th></tr>");
                foreach (var z in s.PrroReports.Values.Where(x => x.Kind == "Z").OrderByDescending(x => x.CreatedAt).Take(10))
                    sb.Append($"<tr><td>{H(z.FiscalCode)}</td><td>{z.SellSum / 100m:0.00}</td><td>{z.ReturnSum / 100m:0.00}</td><td>{z.SellReceipts + z.ReturnReceipts}</td><td>{z.CreatedAt:dd.MM HH:mm}</td></tr>");
                sb.Append("</table>");
            }
            if (module is null or "ehealth")
            {
                sb.Append($"<h2>ЄСОЗ: е-направлення</h2><table><tr><th>Номер</th><th>Пацієнт</th><th>Послуга</th><th>Стан</th><th>Діє до</th></tr>");
                foreach (var sr in s.EhServiceRequests.Values.OrderBy(x => x.Requisition))
                    sb.Append($"<tr><td>{H(sr.Requisition)}</td><td>{H(sr.LastName)} ({H(sr.PatientIpn)})</td><td>{H(sr.ServiceName)}</td><td>{H(sr.Status)}</td><td>{sr.ExpirationDate:dd.MM.yyyy}</td></tr>");
                sb.Append("</table><table><tr><th>Звіт</th><th>Пацієнт</th><th>Е-направлення</th><th>Спостережень</th><th>Стан</th></tr>");
                foreach (var r in s.EhReports.Values.OrderByDescending(x => x.CreatedAt).Take(20))
                    sb.Append($"<tr><td>{H(r.Id)}</td><td>{H(r.PatientId)}</td><td>{H(r.ServiceRequestId)}</td><td>{r.ObservationIds.Count}</td><td>{(r.Registered ? H(r.Status) : "очікує job")}</td></tr>");
                sb.Append($"</table><h2>Шлюз MedLink (черга ehe_outbox): {(gw.Enabled ? "увімкнено" : "вимкнено")}</h2>");
                if (gw.Enabled) sb.Append("<form method=post action=/sandbox/actions/gateway-run><button>Обробити чергу зараз</button></form>");
                sb.Append("<table><tr><th>Задача</th><th>Вид</th><th>Результат</th><th>Повідомлення</th><th>Час</th></tr>");
                foreach (var g in s.Gateway.AsEnumerable().Reverse().Take(20))
                    sb.Append($"<tr><td>{H(g.OutboxId)}</td><td>{H(g.Kind)}</td><td>{H(g.Status)}</td><td>{H(g.Message)}</td><td>{g.At:dd.MM HH:mm:ss}</td></tr>");
                sb.Append("</table>");
            }
            if (module is null or "mis")
            {
                sb.Append("<h2>МІС: події з ЛІС</h2><table><tr><th>Подія</th><th>Замовлення</th><th>Підпис</th><th>Час</th></tr>");
                foreach (var e in s.MisEvents.AsEnumerable().Reverse().Take(20))
                    sb.Append($"<tr><td>{H(e.Event)}{(e.Duplicate ? " (повтор)" : "")}</td><td>{H(e.OrderId)}</td><td class=\"{(e.SignatureValid ? "ok" : "bad")}\">{(e.SignatureValid ? "вірний" : H(e.Error))}</td><td>{e.At:dd.MM HH:mm:ss}</td></tr>");
                sb.Append("</table><h2>МІС: направлення в ЛІС</h2>");
                if (mis.Configured)
                    for (var i = 0; i < o.Mis.Templates.Count; i++) sb.Append($"<form method=post action=\"/sandbox/actions/mis-send?template={i}\"><button>{H(o.Mis.Templates[i].Name)}</button></form>");
                else sb.Append("<p>Адресу ЛІС не налаштовано.</p>");
                sb.Append("<table><tr><th>Номер</th><th>Послуги</th><th>Відповідь ЛІС</th><th>Замовлення</th><th>Час</th></tr>");
                foreach (var m in s.MisSent.AsEnumerable().Reverse().Take(20))
                    sb.Append($"<tr><td>{H(m.Number)}</td><td>{H(m.Template)}</td><td class=\"{(m.Error == null ? "ok" : "bad")}\">{H(m.Status)} {H(m.Error)}</td><td>{H(m.OrderNumber)}</td><td>{m.At:dd.MM HH:mm:ss}</td></tr>");
                sb.Append("</table>");
            }
            if (module is null or "insurance")
            {
                sb.Append("<h2>Страхова: гарантійні листи</h2><table><tr><th>Запит клініки</th><th>Поліс</th><th>Сума</th><th>Стан</th><th>Лист</th><th>Причина</th><th></th></tr>");
                foreach (var g in s.Guarantees.Values.OrderByDescending(x => x.CreatedAt).Take(20))
                    sb.Append($"<tr><td>{H(g.ExternalRef)}</td><td>{H(g.PolicyNumber)}</td><td>{g.Services.Sum(x => x.Amount):0.00}</td><td>{H(g.Status)}</td><td>{H(g.AuthorizationNumber)}</td><td>{H(g.ReasonText)}</td><td>" +
                              (g.Status == "PENDING" ? $"<form method=post action=\"/sandbox/actions/guarantee/{H(g.Id)}/approve\"><button>Погодити</button></form><form method=post action=\"/sandbox/actions/guarantee/{H(g.Id)}/reject\"><button>Відмовити</button></form>" : "") + "</td></tr>");
                sb.Append("</table><table><tr><th>Реєстр</th><th>Рядків</th><th>Сума</th><th>Прийнято</th><th>Стан</th><th>Акт</th></tr>");
                foreach (var r in s.Registries.Values.OrderByDescending(x => x.CreatedAt).Take(20))
                    sb.Append($"<tr><td>{H(r.Number)}</td><td>{r.Lines.Count}</td><td>{r.TotalAmount:0.00}</td><td>{r.AcceptedAmount:0.00}</td><td>{H(r.Status)}</td><td>{H(r.ActNumber)}</td></tr>");
                sb.Append("</table><table><tr><th>Поліс</th><th>Страхова</th><th>Програма</th><th>Діє</th><th>Франшиза</th></tr>");
                foreach (var p in s.Policies.Values.OrderBy(x => x.Number))
                    sb.Append($"<tr><td>{H(p.Number)}</td><td>{H(p.Insurer)}</td><td>{H(p.ProgramName)}</td><td>{p.ValidFrom:dd.MM.yyyy}–{p.ValidTo:dd.MM.yyyy}{(p.Blocked ? " (заблоковано)" : "")}</td><td>{p.FranchiseAmount:0.00}</td></tr>");
                sb.Append("</table>");
            }
            if (module is null or "accounting")
            {
                sb.Append("<h2>Бухгалтерія: пакети</h2><table><tr><th>Пакет ЛІС</th><th>Формат</th><th>Документів</th><th>Реалізація</th><th>Стан</th><th>Проведення</th><th>Помилки</th></tr>");
                foreach (var p in s.Packages.Values.OrderByDescending(x => x.CreatedAt).Take(20))
                    sb.Append($"<tr><td>{H(p.SourceNumber)}</td><td>{H(p.Format)}</td><td>{p.Documents.Count}</td><td>{p.Amount:0.00}</td><td>{H(p.Status)}</td><td>{H(p.JournalNumber)}</td><td>{H(string.Join("; ", p.Errors))}</td></tr>");
                sb.Append("</table>");
            }
        }

        sb.Append("<h2>Журнал обміну</h2><form method=post action=/sandbox/actions/journal-clear><button>Очистити журнал</button></form><table><tr><th>Час</th><th>Напрям</th><th>Модуль</th><th>Запит</th><th>Код</th><th>мс</th><th>Тіло запиту</th><th>Відповідь</th></tr>");
        foreach (var e in journal.Items.Where(e => module == null || e.Module == module).Take(150))
            sb.Append($"<tr><td>{e.At:HH:mm:ss}</td><td>{H(e.Direction)}</td><td>{H(e.Module)}</td><td>{H(e.Method)} {H(e.Path)}{(e.Note != null ? "<br>" + H(e.Note) : "")}</td><td class=\"{(e.Status is >= 200 and < 300 ? "ok" : e.Status == null ? "" : "bad")}\">{e.Status}</td><td>{e.Ms}</td><td><pre>{H(e.Request)}</pre></td><td><pre>{H(e.Response)}</pre></td></tr>");
        sb.Append("</table><p><form method=post action=/sandbox/actions/reset onsubmit=\"return confirm('Скинути стан емулятора?')\"><button>Скинути стан</button></form></p></body></html>");
        return Results.Content(sb.ToString(), "text/html; charset=utf-8");
    }
}
