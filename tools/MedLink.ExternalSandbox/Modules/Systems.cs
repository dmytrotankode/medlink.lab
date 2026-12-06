using System.Net;
using static MedLink.ExternalSandbox.ConsolePage;

namespace MedLink.ExternalSandbox.Modules;

/// <summary>Банк-еквайр і POS-термінали (/pay/api/v1).</summary>
public sealed class PaySystem : SandboxModule
{
    public override string Code => "pay";
    public override string Title => "Банк і POS-термінал";
    public override string Description => "Еквайринг: оплата на терміналі каси або за посиланням, повернення, callback у ЛІС з підписом.";

    public override IReadOnlyList<ScenarioOperation> Operations { get; } = new ScenarioOperation[]
    {
        new("payments.create", "Створення платежу", Hint: "відмова — банк не приймає платіж (422)"),
        new("payments.status", "Статус платежу"),
        new("payments.cancel", "Скасування / повернення", Hint: "відмова — банк відхиляє повернення (422 refund_rejected)"),
        new("terminals", "Перелік терміналів"),
        new("terminal", "Рішення термінала", true, "відмова — код 59 (підозра на шахрайство); помилка — код 96; без відповіді чи рішення оператора — картку «не прикладають», доки оператор не схвалить або не відхилить"),
        new("callback", "Callback у ЛІС", true, "відмова чи помилка — callback не доставляється; частково — callback надходить двічі (дублікат)")
    };

    public override IReadOnlyList<string> MagicValues { get; } = new[]
    {
        "Сума з копійками .13 — відмова банку-емітента (код 59)",
        "Сума з копійками .99 на терміналі — «термінал зайнятий» (409)",
        "Повернення платежу з копійками .77 — банк відхиляє повернення (код 57)",
        "Картку не прикладають довше за Sandbox:Pay:TerminalTimeoutSeconds — відмова з кодом TO"
    };

    public override void Map(WebApplication app) => PayModule.Map(app);

    public override string? OperationOf(HttpRequest r)
    {
        if (!r.Path.StartsWithSegments("/pay/api/v1")) return null;
        var rest = Rest(r, "/pay/api/v1");
        if (rest == "terminals") return "terminals";
        if (rest == "payments") return "payments.create";
        if (rest.StartsWith("payments/") && rest.EndsWith("/cancel")) return "payments.cancel";
        return rest.StartsWith("payments/") ? "payments.status" : "other";
    }

    public override bool HandlesReject(string op) => op is "payments.create" or "payments.cancel";

    public override IResult Error(int status, string code, string message) => PayModule.Error((HttpStatusCode)status, code.ToLowerInvariant(), message);

    public override Task TickAsync(IServiceProvider sp, CancellationToken ct) => PayModule.TickAsync(sp.GetRequiredService<SandboxStore>(), sp.GetRequiredService<SandboxOptions>(),
        sp.GetRequiredService<IHttpClientFactory>(), sp.GetRequiredService<SandboxJournal>(), sp.GetRequiredService<ScenarioEngine>(), ct);

    public override void MapConsole(RouteGroupBuilder g)
    {
        g.MapPost("/payments/{id}/{decision}", (HttpContext ctx, string id, string decision, SandboxStore store) =>
        {
            lock (store.Gate)
                if (store.State.Payments.TryGetValue(id, out var p) && p.Status == "processing")
                {
                    PayModule.Decide(p, decision == "approve", "05", "Відмовлено банком (рішення оператора)");
                    store.Touch();
                }
            return SandboxConsole.Back(ctx, "/sandbox/pay");
        });
        // Повтор callback (1 копія) або дублікат (2 копії) — ЛІС має обробити їх ідемпотентно.
        g.MapPost("/payments/{id}/callback/{copies:int}", (HttpContext ctx, string id, int copies, SandboxStore store) =>
        {
            lock (store.Gate)
                if (store.State.Payments.TryGetValue(id, out var p) && p.WebhookUrl != null && p.Status is not ("created" or "processing"))
                {
                    p.CallbackRequests = Math.Clamp(copies, 1, 2);
                    store.Touch();
                }
            return SandboxConsole.Back(ctx, "/sandbox/pay");
        });
        g.MapPost("/terminals/{terminal}/{state}", (HttpContext ctx, string terminal, string state, SandboxStore store, SandboxOptions o) =>
        {
            if (o.Pay.Terminals.Contains(terminal) && state is "online" or "busy" or "offline")
                lock (store.Gate)
                {
                    if (state == "online") store.State.TerminalStates.Remove(terminal); else store.State.TerminalStates[terminal] = state;
                    store.Touch();
                }
            return SandboxConsole.Back(ctx, "/sandbox/pay");
        });
    }

    public override string Summary(SandboxState s) => $"Платежів: {s.Payments.Count}, очікують: {s.Payments.Values.Count(p => p.Status == "processing")}";

    public override void RenderPanel(ConsolePage p)
    {
        lock (p.Store.Gate)
        {
            var s = p.Store.State;
            p.Section("Термінали", "Стан термінала задає оператор: «зайнятий» — 409, «немає зв'язку» — 503 на створення платежу.");
            p.Table(new[] { "Термінал", "Стан", "" }, p.Options.Pay.Terminals.Select(t =>
            {
                var st = PayModule.TerminalState(s, t);
                return new[]
                {
                    H(t), Badge(st switch { "busy" => "зайнятий", "offline" => "немає зв'язку", _ => "на зв'язку" }, st == "online" ? "ok" : "bad"),
                    (st != "online" ? p.Button($"/sandbox/pay/terminals/{t}/online", "На зв'язку", kind: "primary") : "")
                    + (st != "busy" ? p.Button($"/sandbox/pay/terminals/{t}/busy", "Зайнятий") : "")
                    + (st != "offline" ? p.Button($"/sandbox/pay/terminals/{t}/offline", "Немає зв'язку", kind: "danger") : "")
                };
            }));
            p.Section("Платежі");
            p.Table(new[] { "Платіж", "Термінал", "Сума", "Стан", "Авторизація", "Призначення", "Callback", "Час", "" }, s.Payments.Values.OrderByDescending(x => x.CreatedAt).Take(25).Select(x => new[]
            {
                H(x.Id), H(x.TerminalId ?? "онлайн"), Money(x.AmountKop / 100m),
                Badge(x.Status switch { "success" => "схвалено", "failure" => "відхилено", "processing" => "на терміналі", "reversed" => "повернено", "created" => "очікує оплати", _ => x.Status },
                    x.Status == "success" ? "ok" : x.Status == "failure" ? "bad" : "warn") + (x.FailureReason != null ? $"<br><span class=muted>{H(x.ErrCode)} {H(x.FailureReason)}</span>" : ""),
                H(x.AuthCode), H(x.Reference),
                x.WebhookUrl == null ? "<span class=muted>без callback</span>" : $"{x.CallbackCount} × {H(x.CallbackNote)}" + (x.LastCallbackAt != null ? $"<br><span class=muted>{When(x.LastCallbackAt)}</span>" : ""),
                When(x.CreatedAt),
                x.Status == "processing" ? p.Button($"/sandbox/pay/payments/{x.Id}/approve", "Схвалити", kind: "primary") + p.Button($"/sandbox/pay/payments/{x.Id}/decline", "Відхилити", kind: "danger")
                : x.WebhookUrl != null && x.Status != "created" ? p.Button($"/sandbox/pay/payments/{x.Id}/callback/1", "Повторити callback") + p.Button($"/sandbox/pay/payments/{x.Id}/callback/2", "Дублікат callback") : ""
            }), "Платежів ще не було");
        }
    }
}

/// <summary>ПРРО за протоколом Checkbox (/prro/api/v1).</summary>
public sealed class PrroSystem : SandboxModule
{
    public override string Code => "prro";
    public override string Title => "ПРРО (ДПС)";
    public override string Description => "Програмний РРО за протоколом Checkbox: вхід касира, зміна, чеки продажу й повернення, Z-звіт.";

    public override IReadOnlyList<ScenarioOperation> Operations { get; } = new ScenarioOperation[]
    {
        new("signin", "Вхід касира"), new("shift.open", "Відкриття зміни"), new("shift.status", "Стан зміни"), new("shift.close", "Закриття зміни (Z-звіт)"),
        new("receipts.sell", "Фіскалізація чека", Hint: "відмова — 422 (чек не фіскалізовано); недоступна — 503; частково — офлайн-чек, фіскалізується пізніше"), new("receipts.status", "Статус чека"), new("reports", "Звіти")
    };

    public override IReadOnlyList<string> MagicValues { get; } = new[]
    {
        "Зміна, відкрита довше за Sandbox:Prro:MaxShiftHours (24 год), не приймає чеків — потрібен Z-звіт",
        "Перемикач «ДПС недоступна» — чеки офлайн (status CREATED), Z-звіт 503; після відновлення чеки фіскалізуються з позначкою is_offline"
    };

    public override void Map(WebApplication app) => PrroModule.Map(app);

    public override void MapConsole(RouteGroupBuilder g)
    {
        g.MapPost("/dps/{state}", (HttpContext ctx, string state, SandboxStore store, SandboxJournal journal) =>
        {
            int delivered = 0;
            lock (store.Gate)
            {
                store.State.PrroDpsOffline = state == "offline";
                if (state != "offline") delivered = PrroModule.DeliverOffline(store);
                store.Touch();
            }
            journal.Note("prro", state == "offline" ? "Оператор: ДПС недоступна — чеки видаються офлайн" : $"Оператор: зв'язок з ДПС відновлено, передано офлайн-чеків: {delivered}");
            return SandboxConsole.Back(ctx, "/sandbox/prro");
        });
        g.MapPost("/shifts/{id}/close", (HttpContext ctx, string id, SandboxStore store, SandboxJournal journal) =>
        {
            lock (store.Gate)
                if (store.State.PrroShifts.TryGetValue(id, out var s) && PrroModule.StatusOf(s) == "OPENED")
                {
                    PrroModule.Close(store, s);
                    journal.Note("prro", $"Оператор: зміну №{s.Serial} закрито примусово (Z-звіт)");
                }
            return SandboxConsole.Back(ctx, "/sandbox/prro");
        });
        // Для перевірки сценарію «зміна понад 24 год» без очікування доби.
        g.MapPost("/shifts/{id}/age", (HttpContext ctx, string id, SandboxStore store, SandboxOptions o) =>
        {
            lock (store.Gate)
                if (store.State.PrroShifts.TryGetValue(id, out var s) && s.ClosedAt == null && s.OpenedAt != null)
                {
                    var shift = TimeSpan.FromHours(Math.Max(1, o.Prro.MaxShiftHours) + 1);
                    s.OpenedAt -= shift; s.CreatedAt -= shift;
                    store.Touch();
                }
            return SandboxConsole.Back(ctx, "/sandbox/prro");
        });
    }

    public override string? OperationOf(HttpRequest r)
    {
        if (!r.Path.StartsWithSegments("/prro/api/v1")) return null;
        var rest = Rest(r, "/prro/api/v1");
        return rest switch
        {
            "cashier/signinPinCode" => "signin",
            "cashier/shift" => "shift.status",
            "shifts" => "shift.open",
            "shifts/close" => "shift.close",
            "receipts/sell" => "receipts.sell",
            _ when rest.StartsWith("shifts/") => "shift.status",
            _ when rest.StartsWith("receipts/") => "receipts.status",
            _ when rest.StartsWith("reports") => "reports",
            _ => "other"
        };
    }

    public override IResult Error(int status, string code, string message) => PrroModule.Error((HttpStatusCode)status, message);

    public override string Summary(SandboxState s) => $"Чеків: {s.PrroReceipts.Count}, відкритих змін: {s.PrroShifts.Values.Count(x => x.ClosedAt == null)}";

    public override void RenderPanel(ConsolePage p)
    {
        lock (p.Store.Gate)
        {
            var s = p.Store.State;
            var waiting = s.PrroReceipts.Values.Count(x => x.FiscalDate == null);
            p.Section("Зв'язок з ДПС", s.PrroDpsOffline ? $"ДПС недоступна: чеки видаються офлайн, очікують передачі: {waiting}." : "ДПС на зв'язку: чеки фіскалізуються одразу.");
            p.Raw("<p>" + (s.PrroDpsOffline ? Badge("ДПС недоступна", "bad") + " " + p.Button("/sandbox/prro/dps/online", "Відновити зв'язок", kind: "primary")
                                             : Badge("на зв'язку", "ok") + " " + p.Button("/sandbox/prro/dps/offline", "ДПС недоступна", kind: "danger")) + "</p>");
            p.Section("Зміни", $"Фіскальний номер ПРРО {p.Options.Prro.FiscalNumber}");
            p.Table(new[] { "Зміна", "Відкрито", "Закрито", "Тривалість", "" }, s.PrroShifts.Values.OrderByDescending(x => x.CreatedAt).Take(10).Select(x =>
            {
                var open = PrroModule.StatusOf(x) == "OPENED";
                return new[]
                {
                    H(x.Serial), When(x.OpenedAt), When(x.ClosedAt),
                    PrroModule.Overdue(p.Options, x) ? Badge($"понад {p.Options.Prro.MaxShiftHours} год", "bad") : x.ClosedAt == null ? Badge("відкрита", "ok") : "",
                    open ? p.Button($"/sandbox/prro/shifts/{x.Id}/close", "Закрити примусово", kind: "danger") + (PrroModule.Overdue(p.Options, x) ? "" : p.Button($"/sandbox/prro/shifts/{x.Id}/age", "Зсунути на добу")) : ""
                };
            }), "Змін ще не було");
            p.Section("Чеки");
            p.Table(new[] { "Фіскальний номер", "Вид", "Сума", "Зміна", "ДПС", "Перевірка", "Час" }, s.PrroReceipts.Values.OrderByDescending(x => x.CreatedAt).Take(20).Select(x => new[]
            {
                H(x.FiscalCode), x.Type == "RETURN" ? "повернення" : "продаж", Money(x.TotalSum / 100m), H(s.PrroShifts.GetValueOrDefault(x.ShiftId)?.Serial),
                PrroModule.Fiscalized(x) ? Badge(x.Offline ? "передано (офлайн)" : "фіскалізовано", "ok") : Badge(x.Offline ? "офлайн, очікує ДПС" : "передається", "warn"),
                x.FiscalCode == null ? "" : p.Link("/prro/check?id=" + Uri.EscapeDataString(x.FiscalCode), "перевірити"), When(x.CreatedAt)
            }), "Чеків ще не було");
            p.Section("Z-звіти");
            p.Table(new[] { "Z-звіт", "Продажі", "Повернення", "Чеків", "Час" }, s.PrroReports.Values.Where(x => x.Kind == "Z").OrderByDescending(x => x.CreatedAt).Take(10).Select(x => new[]
            {
                H(x.FiscalCode), Money(x.SellSum / 100m), Money(x.ReturnSum / 100m), (x.SellReceipts + x.ReturnReceipts).ToString(), When(x.CreatedAt)
            }), "Z-звітів ще не було");
        }
    }
}

/// <summary>ЄСОЗ у контракті проксі MedLink (/ehealth) і шлюз черги ehe_outbox.</summary>
public sealed class EhealthSystem : SandboxModule
{
    private DateTime _lastGateway = DateTime.MinValue;

    public override string Code => "ehealth";
    public override string Title => "ЄСОЗ";
    public override string Description => "ЄСОЗ preprod через проксі MedLink: е-направлення, пакет DiagnosticReport, зразки, асинхронні job; шлюз черги ehe_outbox.";

    public override IReadOnlyList<ScenarioOperation> Operations { get; } = new ScenarioOperation[]
    {
        new("auth", "Сесія лікаря"), new("service_requests.search", "Пошук е-направлення"), new("service_requests.read", "Читання е-направлення"),
        new("service_requests.action", "Використання / погашення е-направлення"), new("dr_package", "Пакет DiagnosticReport"), new("dr.read", "Читання звіту"),
        new("specimens.create", "Реєстрація зразка"), new("specimens.process", "Обробка зразка"), new("specimens.read", "Читання зразка"), new("persons", "Персона"),
        new("jobs.poll", "Опитування job"), new("dictionaries", "Довідники"), new("equipments", "Реєстр обладнання"),
        new("job", "Результат job", true, "відмова — job failed 422 (validation_failed, ресурс не створено); помилка — failed 500; без відповіді чи рішення оператора — job pending, доки оператор не натисне «Обробити» або «Провалити»")
    };

    public override void Map(WebApplication app) => EhealthModule.Map(app);

    public override string? OperationOf(HttpRequest r)
    {
        if (!r.Path.StartsWithSegments("/ehealth")) return null;
        var rest = Rest(r, "/ehealth");
        if (rest.StartsWith("auth")) return "auth";
        if (rest.StartsWith("dictionaries")) return "dictionaries";
        if (rest.StartsWith("equipments")) return "equipments";
        if (rest.StartsWith("jobs/", StringComparison.OrdinalIgnoreCase)) return "jobs.poll";
        if (rest.StartsWith("persons")) return "persons";
        if (rest.StartsWith("patients/service_requests"))
            return rest.Contains("/actions/") ? "service_requests.action" : rest is "patients/service_requests" or "patients/service_requests/search_by_person" ? "service_requests.search" : "service_requests.read";
        if (rest.Contains("diagnostic_report_package")) return "dr_package";
        if (rest.Contains("diagnostic_reports")) return "dr.read";
        if (rest.Contains("specimens")) return rest.EndsWith("/actions/process") ? "specimens.process" : HttpMethods.IsPost(r.Method) ? "specimens.create" : "specimens.read";
        return "other";
    }

    public override IResult Error(int status, string code, string message) => EhealthModule.Error(status, code.ToLowerInvariant(), message);

    public override async Task TickAsync(IServiceProvider sp, CancellationToken ct)
    {
        var gw = sp.GetRequiredService<EheOutboxGateway>();
        var o = sp.GetRequiredService<SandboxOptions>();
        if (!gw.Enabled || DateTime.UtcNow - _lastGateway < TimeSpan.FromSeconds(Math.Max(1, o.Gateway.PollSeconds))) return;
        _lastGateway = DateTime.UtcNow;
        await gw.RunOnceAsync(ct);
    }

    public override void MapConsole(RouteGroupBuilder g)
    {
        g.MapPost("/jobs/{id}/{decision}", async (HttpContext ctx, string id, string decision, EhealthRegistry reg) =>
        {
            var f = ctx.Request.HasFormContentType ? await ctx.Request.ReadFormAsync() : null;
            reg.Operator(id, decision == "process", f == null ? null : f["message"].ToString());
            return SandboxConsole.Back(ctx, "/sandbox/ehealth");
        });
        g.MapPost("/gateway-run", async (HttpContext ctx, EheOutboxGateway gw, CancellationToken ct) => { await gw.RunOnceAsync(ct); return SandboxConsole.Back(ctx, "/sandbox/ehealth"); });
    }

    public override string Summary(SandboxState s) => $"Е-направлень: {s.EhServiceRequests.Count}, job: {s.EhJobs.Count}, очікують: {s.EhJobs.Values.Count(j => j.Hold)}";

    private static string JobKind(string k) => k switch
    {
        "submit" => "Реєстрація звіту", "cancel" => "Скасування звіту", "complete" => "Погашення е-направлення", "use" => "Використання е-направлення",
        "release" => "Звільнення е-направлення", "specimen" => "Реєстрація зразка", "specimen_process" => "Обробка зразка", "person" => "Персона", _ => k
    };

    public override void RenderPanel(ConsolePage p)
    {
        var gw = p.Services.GetRequiredService<EheOutboxGateway>();
        lock (p.Store.Gate)
        {
            var s = p.Store.State;
            p.Section("Job", "Асинхронні операції ЄСОЗ. Job, що чекає, обробляється чи провалюється кнопкою.");
            p.Table(new[] { "Операція", "Стан", "Сценарій", "Час", "" }, s.EhJobs.Values.OrderByDescending(x => x.CreatedAt).Take(25).Select(j =>
            {
                var state = j.Hold ? Badge("чекає рішення", "warn") : j.FailStatus != null ? Badge($"failed {j.FailStatus}", "bad") + $"<br><span class=muted>{H(j.FailMessage)}</span>" : j.Applied ? Badge("processed", "ok") : Badge("pending");
                var act = j.Applied ? "" : p.Button($"/sandbox/ehealth/jobs/{j.Id}/process", "Обробити", kind: "primary") + p.Button($"/sandbox/ehealth/jobs/{j.Id}/fail", "Провалити", kind: "danger");
                return new[] { H(JobKind(j.Kind)), state, H(j.Scenario), When(j.CreatedAt), act };
            }), "Job ще не було");
            p.Section("Е-направлення");
            p.Table(new[] { "Номер", "Пацієнт", "Послуга", "Стан", "Діє до" }, s.EhServiceRequests.Values.OrderBy(x => x.Requisition).Select(x => new[]
            {
                H(x.Requisition), $"{H(x.LastName)} <span class=muted>{H(x.PatientIpn)}</span>", H(x.ServiceName), H(x.Status), x.ExpirationDate?.ToString("dd.MM.yyyy") ?? ""
            }));
            p.Section("Діагностичні звіти");
            p.Table(new[] { "Звіт", "Е-направлення", "Спостережень", "Стан" }, s.EhReports.Values.OrderByDescending(x => x.CreatedAt).Take(20).Select(x => new[]
            {
                H(x.Id), H(x.ServiceRequestId), x.ObservationIds.Count.ToString(), x.Registered ? H(x.Status) : "очікує job"
            }), "Звітів ще не було");
            p.Section("Шлюз MedLink (черга ehe_outbox)", gw.Enabled ? "Увімкнено: задачі ЛІС передаються в ЄСОЗ за розкладом." : "Вимкнено (Sandbox:Gateway:ConnectionString не задано).");
            if (gw.Enabled) p.Raw("<p>" + p.Button("/sandbox/ehealth/gateway-run", "Обробити чергу зараз") + "</p>");
            p.Table(new[] { "Задача", "Вид", "Результат", "Повідомлення", "Час" }, s.Gateway.AsEnumerable().Reverse().Take(20).Select(g => new[]
            {
                H(g.OutboxId.Length > 8 ? g.OutboxId[..8] : g.OutboxId), H(g.Kind), Badge(g.Status, g.Status == "DONE" ? "ok" : g.Status is "FAILED" or "DEAD" ? "bad" : ""), H(g.Message), When(g.At)
            }), "Задач ще не було");
        }
    }
}

/// <summary>Страхова компанія (/insurance/v1).</summary>
public sealed class InsuranceSystem : SandboxModule
{
    public override string Code => "insurance";
    public override string Title => "Страхова";
    public override string Description => "Перевірка поліса, гарантійний лист (погодження послуг), реєстр наданих послуг і акт.";

    public override IReadOnlyList<ScenarioOperation> Operations { get; } = new ScenarioOperation[]
    {
        new("policies.check", "Перевірка поліса"), new("guarantees.create", "Запит гарантійного листа"), new("guarantees.read", "Статус гарантійного листа"),
        new("guarantees.list", "Зміни гарантійних листів"), new("registries.create", "Реєстр послуг"), new("registries.read", "Статус реєстру"), new("registries.act", "Акт"),
        new("guarantee.decision", "Рішення за гарантійним листом", true, "відмова — REJECTED з причиною; частково — погоджено лише частину послуг; помилка — REJECTED «запит не оброблено»; рішення оператора — чекає кнопки"),
        new("registry.process", "Обробка реєстру", true, "відмова — реєстр REJECTED; частково — перша послуга оскаржена (PARTIALLY_ACCEPTED)")
    };

    public override IReadOnlyList<string> MagicValues { get; } = new[]
    {
        "Поліс IN-2026-60013 — заблоковано", "Поліс IN-2026-55411 — не діє (минулий рік)", "Послуга дорожча за ліміт програми (Sandbox:Insurance:ServiceLimit) — не погоджується"
    };

    public override void Map(WebApplication app) => InsuranceModule.Map(app);

    public override string? OperationOf(HttpRequest r)
    {
        if (!r.Path.StartsWithSegments("/insurance/v1")) return null;
        var rest = Rest(r, "/insurance/v1");
        if (rest.EndsWith("/decision")) return null; // дія оператора страхової, не запит ЛІС
        if (rest == "policies/check") return "policies.check";
        if (rest == "guarantees") return HttpMethods.IsPost(r.Method) ? "guarantees.create" : "guarantees.list";
        if (rest.StartsWith("guarantees/")) return "guarantees.read";
        if (rest == "registries") return "registries.create";
        if (rest.StartsWith("registries/")) return rest.EndsWith("/act") ? "registries.act" : "registries.read";
        return "other";
    }

    public override Task TickAsync(IServiceProvider sp, CancellationToken ct)
    {
        InsuranceModule.Tick(sp.GetRequiredService<SandboxStore>(), sp.GetRequiredService<SandboxOptions>());
        return Task.CompletedTask;
    }

    public override void MapConsole(RouteGroupBuilder g)
    {
        g.MapPost("/guarantees/{id}/{decision}", async (HttpContext ctx, string id, string decision, SandboxStore store, SandboxOptions o) =>
        {
            var f = ctx.Request.HasFormContentType ? await ctx.Request.ReadFormAsync() : null;
            var reason = f?["reason"].ToString();
            lock (store.Gate)
                if (store.State.Guarantees.TryGetValue(id, out var gr) && gr.Status == "PENDING")
                {
                    if (decision == "reject") InsuranceModule.Reject(gr, "EXPERT_REJECTED", string.IsNullOrWhiteSpace(reason) ? "Відмовлено лікарем-експертом страхової" : reason.Trim());
                    else if (decision == "services")
                    {
                        var picked = f == null ? new HashSet<int>() : f["service"].Select(v => int.TryParse(v, out var i) ? i : -1).Where(i => i >= 0 && i < gr.Services.Count).ToHashSet();
                        InsuranceModule.DecideServices(store.State, gr, picked, reason);
                    }
                    else InsuranceModule.Decide(store.State, o, gr, partial: decision == "partial");
                    store.Touch();
                }
            return SandboxConsole.Back(ctx, "/sandbox/insurance");
        });
        g.MapPost("/registries/{id}/lines/{lineId}/dispute", async (HttpContext ctx, string id, string lineId, SandboxStore store) =>
        {
            var f = ctx.Request.HasFormContentType ? await ctx.Request.ReadFormAsync() : null;
            lock (store.Gate)
                if (store.State.Registries.TryGetValue(id, out var reg) && InsuranceModule.Dispute(reg, lineId, f?["reason"].ToString())) store.Touch();
            return SandboxConsole.Back(ctx, "/sandbox/insurance");
        });
        g.MapPost("/registries/{id}/process", (HttpContext ctx, string id, SandboxStore store, SandboxOptions o) =>
        {
            lock (store.Gate) if (store.State.Registries.TryGetValue(id, out var reg) && reg.Status == "RECEIVED") { reg.ProcessAt = DateTime.UtcNow; store.Touch(); }
            InsuranceModule.Tick(store, o);
            return SandboxConsole.Back(ctx, "/sandbox/insurance");
        });
    }

    public override string Summary(SandboxState s) => $"Гарантійних листів: {s.Guarantees.Count}, очікують: {s.Guarantees.Values.Count(g => g.Status == "PENDING")}";

    public override void RenderPanel(ConsolePage p)
    {
        lock (p.Store.Gate)
        {
            var s = p.Store.State;
            p.Section("Гарантійні листи", "Лист на розгляді: позначте послуги, які страхова погоджує, — решта не погоджується з вказаною причиною.");
            p.Table(new[] { "Запит клініки", "Поліс", "Послуги", "Сума", "Стан", "Лист", "Причина", "" }, s.Guarantees.Values.OrderByDescending(x => x.CreatedAt).Take(25).Select(g =>
            {
                var pending = g.Status == "PENDING";
                var services = string.Join("<br>", g.Services.Select((sv, i) => pending
                    ? $"<label><input type=checkbox form=\"gr-{H(g.Id)}\" name=service value={i} checked> {H(sv.Code)} {H(sv.Name)} — {Money(sv.Amount)}</label>"
                    : $"{(sv.Approved == true ? "✓" : sv.Approved == false ? "✗" : "")} {H(sv.Code)} {H(sv.Name)} — {Money(sv.Amount)}"));
                var act = !pending ? "" :
                    $"<form id=\"gr-{H(g.Id)}\" method=post class=inline action=\"{H(p.Url($"/sandbox/insurance/guarantees/{g.Id}/services"))}\"><input name=reason placeholder=\"Причина для непогоджених\"> <button class=\"btn primary\">Погодити позначені</button></form>"
                    + p.Button($"/sandbox/insurance/guarantees/{g.Id}/approve", "За правилами") + p.Button($"/sandbox/insurance/guarantees/{g.Id}/reject", "Відмовити", kind: "danger");
                return new[]
                {
                    H(g.ExternalRef), H(g.PolicyNumber), services, Money(g.Services.Sum(x => x.Amount)),
                    Badge(g.Status switch { "APPROVED" => g.Services.Any(x => x.Approved == false) ? "погоджено частково" : "погоджено", "REJECTED" => "відмовлено", _ => "на розгляді" }, g.Status == "APPROVED" ? "ok" : g.Status == "REJECTED" ? "bad" : "warn"),
                    H(g.AuthorizationNumber), H(g.ReasonText), act
                };
            }), "Запитів ще не було");
            p.Section("Реєстри й акти");
            p.Table(new[] { "Реєстр", "Рядків", "Сума", "Прийнято", "Стан", "Акт", "" }, s.Registries.Values.OrderByDescending(x => x.CreatedAt).Take(20).Select(r => new[]
            {
                H(r.Number), r.Lines.Count.ToString(), Money(r.TotalAmount), Money(r.AcceptedAmount), H(r.Status), H(r.ActNumber),
                r.Status == "RECEIVED" ? p.Button($"/sandbox/insurance/registries/{r.Id}/process", "Обробити зараз") : ""
            }), "Реєстрів ще не було");
            var open = s.Registries.Values.Where(x => x.Status == "RECEIVED").OrderByDescending(x => x.CreatedAt).Take(3).ToList();
            if (open.Count > 0)
            {
                p.Section("Рядки реєстрів на розгляді", "Оскаржений рядок не входить в акт (реєстр стане PARTIALLY_ACCEPTED); повторне натискання знімає спір.");
                p.Table(new[] { "Реєстр", "Рядок", "Замовлення", "Послуга", "Сума", "Спір", "" }, open.SelectMany(r => r.Lines.Take(40).Select(l => new[]
                {
                    H(r.Number), H(l.LineId), H(l.OrderNumber), $"{H(l.ServiceCode)} {H(l.ServiceName)}", Money(l.Amount),
                    l.DisputeCode == null ? "" : Badge("оскаржено", "bad") + $"<br><span class=muted>{H(l.DisputeText)}</span>",
                    p.Button($"/sandbox/insurance/registries/{r.Id}/lines/{Uri.EscapeDataString(l.LineId)}/dispute", l.DisputeCode == null ? "Оскаржити" : "Зняти спір", kind: l.DisputeCode == null ? "danger" : "")
                })));
            }
            p.Section("Поліси");
            p.Table(new[] { "Поліс", "Страхова", "Програма", "Діє", "Франшиза" }, s.Policies.Values.OrderBy(x => x.Number).Select(x => new[]
            {
                H(x.Number), H(x.Insurer), H(x.ProgramName), $"{x.ValidFrom:dd.MM.yyyy}–{x.ValidTo:dd.MM.yyyy}" + (x.Blocked ? " " + Badge("заблоковано", "bad") : ""), Money(x.FranchiseAmount)
            }));
        }
    }
}

/// <summary>Бухгалтерія BAS / 1С (/accounting/api/v1).</summary>
public sealed class AccountingSystem : SandboxModule
{
    public override string Code => "accounting";
    public override string Title => "Бухгалтерія";
    public override string Description => "Обліковий сервіс (BAS / 1С): приймає пакет XML або CSV, перевіряє й проводить документи.";

    public override IReadOnlyList<ScenarioOperation> Operations { get; } = new ScenarioOperation[]
    {
        new("packages.create", "Прийом пакета"), new("packages.read", "Статус пакета"),
        new("post", "Проведення пакета", true, "відмова — REJECTED «контрагента не знайдено»; частково — «повернуто на доопрацювання»; рішення оператора — чекає кнопки")
    };

    public override void Map(WebApplication app) => AccountingModule.Map(app);

    public override string? OperationOf(HttpRequest r)
    {
        if (!r.Path.StartsWithSegments("/accounting/api/v1")) return null;
        var rest = Rest(r, "/accounting/api/v1");
        return rest == "packages" ? "packages.create" : rest.StartsWith("packages/") ? "packages.read" : "other";
    }

    public override IReadOnlyList<string> MagicValues { get; } = new[]
    {
        "Контрагент з кодом UNKNOWN… або зі списку Sandbox:Accounting:UnknownCounterparties — пакет REJECTED «контрагента не знайдено»"
    };

    public override Task TickAsync(IServiceProvider sp, CancellationToken ct)
    {
        AccountingModule.Tick(sp.GetRequiredService<SandboxStore>(), sp.GetRequiredService<SandboxOptions>());
        return Task.CompletedTask;
    }

    public override void MapConsole(RouteGroupBuilder g)
    {
        g.MapPost("/packages/{id}/{decision}", async (HttpContext ctx, string id, string decision, SandboxStore store, SandboxJournal journal) =>
        {
            var f = ctx.Request.HasFormContentType ? await ctx.Request.ReadFormAsync() : null;
            var reason = f?["reason"].ToString();
            lock (store.Gate)
                if (store.State.Packages.TryGetValue(id, out var pkg))
                {
                    if (pkg.Status == "RECEIVED" && decision == "post") AccountingModule.Post(store.State, pkg);
                    else if (pkg.Status == "RECEIVED" && decision == "return") AccountingModule.Refuse(pkg, string.IsNullOrWhiteSpace(reason) ? "Повернуто бухгалтером на доопрацювання" : reason.Trim());
                    else if (pkg.Status == "RECEIVED" && decision == "counterparty") AccountingModule.Refuse(pkg, $"Контрагента «{pkg.Documents.FirstOrDefault()?.Counterparty}» не знайдено в довіднику бухгалтерії");
                    else if (pkg.Status == "POSTED" && decision == "return")
                    {
                        AccountingModule.ReturnPosted(pkg, string.IsNullOrWhiteSpace(reason) ? "суми оплат не збігаються з банківською випискою" : reason.Trim());
                        journal.Note("accounting", $"Оператор: пакет {pkg.SourceNumber} повернуто після проведення ({pkg.ReversedJournalNumber} сторновано)");
                    }
                    else return SandboxConsole.Back(ctx, "/sandbox/accounting");
                    store.Touch();
                }
            return SandboxConsole.Back(ctx, "/sandbox/accounting");
        });
    }

    public override string Summary(SandboxState s) => $"Пакетів: {s.Packages.Count}, проведено: {s.Packages.Values.Count(x => x.Status == "POSTED")}";

    public override void RenderPanel(ConsolePage p)
    {
        lock (p.Store.Gate)
        {
            p.Section("Пакети");
            p.Table(new[] { "Пакет ЛІС", "Формат", "Документів", "Реалізація", "Стан", "Проведення", "Помилки", "" }, p.Store.State.Packages.Values.OrderByDescending(x => x.CreatedAt).Take(25).Select(x => new[]
            {
                H(x.SourceNumber), H(x.Format), x.Documents.Count.ToString(), Money(x.Amount),
                Badge(x.Status switch { "POSTED" => "проведено", "REJECTED" => "відхилено", _ => "прийнято" }, x.Status == "POSTED" ? "ok" : x.Status == "REJECTED" ? "bad" : "warn"),
                H(x.JournalNumber ?? (x.ReversedJournalNumber != null ? $"{x.ReversedJournalNumber} (сторно)" : null)), H(string.Join("; ", x.Errors)),
                x.Status == "RECEIVED" ? p.Button($"/sandbox/accounting/packages/{x.Id}/post", "Провести", kind: "primary") + p.Button($"/sandbox/accounting/packages/{x.Id}/return", "Повернути", kind: "danger")
                                         + p.Button($"/sandbox/accounting/packages/{x.Id}/counterparty", "Контрагента не знайдено", kind: "danger")
                : x.Status == "POSTED" ? p.Button($"/sandbox/accounting/packages/{x.Id}/return", "Повернути після проведення", "Сторнувати проведення й повернути пакет на доопрацювання?", "danger") : ""
            }), "Пакетів ще не було");
        }
    }
}

/// <summary>АТС: дзвінок черговому лікарю (/pbx/api/v1).</summary>
public sealed class PbxSystem : SandboxModule
{
    public override string Code => "pbx";
    public override string Title => "АТС";
    public override string Description => "Телефонія: дзвінок з робочого місця черговому лікарю (click-to-call).";

    public override IReadOnlyList<ScenarioOperation> Operations { get; } = new ScenarioOperation[]
    {
        new("calls.create", "Початок дзвінка"), new("calls.read", "Стан дзвінка"),
        new("call", "Відповідь абонента", true, "відмова — «зайнято»; без відповіді — абонент не бере слухавку; помилка — дзвінок не встановлено; рішення оператора — дзвонить, доки оператор не відповість за лікаря")
    };

    public override void MapConsole(RouteGroupBuilder g)
    {
        g.MapPost("/calls/{id}/{result}", (HttpContext ctx, string id, string result, SandboxStore store, SandboxOptions o, SandboxJournal journal) =>
        {
            lock (store.Gate)
                if (store.State.PbxCalls.TryGetValue(id, out var c) && PbxModule.Decide(o, c, result))
                {
                    store.Touch();
                    journal.Note("pbx", $"Оператор: дзвінок на {c.To} — {result}");
                }
            return SandboxConsole.Back(ctx, "/sandbox/pbx");
        });
    }

    public override void Map(WebApplication app) => PbxModule.Map(app);

    public override string? OperationOf(HttpRequest r)
    {
        if (!r.Path.StartsWithSegments("/pbx/api/v1")) return null;
        var rest = Rest(r, "/pbx/api/v1");
        return rest == "calls" ? "calls.create" : rest.StartsWith("calls/") ? "calls.read" : "other";
    }

    public override IResult Error(int status, string code, string message) => PbxModule.Error((HttpStatusCode)status, code.ToLowerInvariant(), message);

    public override string Summary(SandboxState s) => $"Дзвінків: {s.PbxCalls.Count}";

    public override void RenderPanel(ConsolePage p)
    {
        lock (p.Store.Gate)
        {
            p.Section("Дзвінки");
            p.Table(new[] { "З номера", "Кому", "Підстава", "Стан", "Сценарій", "Час", "" }, p.Store.State.PbxCalls.Values.OrderByDescending(x => x.StartedAt).Take(25).Select(c =>
            {
                var st = PbxModule.StatusOf(p.Options, c);
                return new[]
                {
                    H(c.From), H(c.To), H(c.Reference),
                    Badge(st switch { "answered" => "відповів", "busy" => "зайнято", "no_answer" => "не відповідає", "failed" => "не встановлено", _ => "дзвонить" }, st == "answered" ? "ok" : st == "ringing" ? "warn" : "bad"),
                    H(c.Scenario), When(c.StartedAt),
                    st == "ringing" ? p.Button($"/sandbox/pbx/calls/{c.Id}/answered", "Відповісти", kind: "primary") + p.Button($"/sandbox/pbx/calls/{c.Id}/busy", "Зайнято")
                                      + p.Button($"/sandbox/pbx/calls/{c.Id}/no_answer", "Не бере слухавку") + p.Button($"/sandbox/pbx/calls/{c.Id}/failed", "Збій лінії", kind: "danger") : ""
                };
            }), "Дзвінків ще не було");
        }
    }
}
