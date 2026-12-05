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
        new("payments.cancel", "Скасування / повернення"),
        new("terminals", "Перелік терміналів"),
        new("terminal", "Рішення термінала", true, "відмова — код 59 (підозра на шахрайство); помилка — код 96; без відповіді чи рішення оператора — картку «не прикладають», доки оператор не схвалить або не відхилить"),
        new("callback", "Callback у ЛІС", true, "відмова чи помилка — callback не доставляється; частково — callback надходить двічі (дублікат)")
    };

    public override IReadOnlyList<string> MagicValues { get; } = new[]
    {
        "Сума з копійками .13 — відмова банку-емітента (код 59)",
        "Сума з копійками .99 на терміналі — «термінал зайнятий» (409)"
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

    public override bool HandlesReject(string op) => op == "payments.create";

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
    }

    public override string Summary(SandboxState s) => $"Платежів: {s.Payments.Count}, очікують: {s.Payments.Values.Count(p => p.Status == "processing")}";

    public override void RenderPanel(ConsolePage p)
    {
        lock (p.Store.Gate)
        {
            var s = p.Store.State;
            p.Section("Платежі", $"Термінали: {string.Join(", ", p.Options.Pay.Terminals)}");
            p.Table(new[] { "Платіж", "Термінал", "Сума", "Стан", "Авторизація", "Призначення", "Час", "" }, s.Payments.Values.OrderByDescending(x => x.CreatedAt).Take(25).Select(x => new[]
            {
                H(x.Id), H(x.TerminalId ?? "онлайн"), Money(x.AmountKop / 100m),
                Badge(x.Status switch { "success" => "схвалено", "failure" => "відхилено", "processing" => "на терміналі", "reversed" => "повернено", "created" => "очікує оплати", _ => x.Status },
                    x.Status == "success" ? "ok" : x.Status == "failure" ? "bad" : "warn") + (x.FailureReason != null ? $"<br><span class=muted>{H(x.ErrCode)} {H(x.FailureReason)}</span>" : ""),
                H(x.AuthCode), H(x.Reference), When(x.CreatedAt),
                x.Status == "processing" ? p.Button($"/sandbox/pay/payments/{x.Id}/approve", "Схвалити", kind: "primary") + p.Button($"/sandbox/pay/payments/{x.Id}/decline", "Відхилити", kind: "danger") : ""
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
        new("receipts.sell", "Фіскалізація чека", Hint: "відмова — 422 (чек не фіскалізовано); недоступна — «ДПС недоступна»"), new("receipts.status", "Статус чека"), new("reports", "Звіти")
    };

    public override void Map(WebApplication app) => PrroModule.Map(app);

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
            p.Section("Зміни", $"Фіскальний номер ПРРО {p.Options.Prro.FiscalNumber}");
            p.Table(new[] { "Зміна", "Відкрито", "Закрито", "Тривалість" }, s.PrroShifts.Values.OrderByDescending(x => x.CreatedAt).Take(10).Select(x => new[]
            {
                H(x.Serial), When(x.OpenedAt), When(x.ClosedAt),
                x.ClosedAt == null && x.OpenedAt is { } o && DateTime.UtcNow - o > TimeSpan.FromHours(24) ? Badge("понад 24 год", "bad") : x.ClosedAt == null ? Badge("відкрита", "ok") : ""
            }), "Змін ще не було");
            p.Section("Чеки");
            p.Table(new[] { "Фіскальний номер", "Вид", "Сума", "Зміна", "Перевірка", "Час" }, s.PrroReceipts.Values.OrderByDescending(x => x.CreatedAt).Take(20).Select(x => new[]
            {
                H(x.FiscalCode), x.Type == "RETURN" ? "повернення" : "продаж", Money(x.TotalSum / 100m), H(s.PrroShifts.GetValueOrDefault(x.ShiftId)?.Serial),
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
        g.MapPost("/guarantees/{id}/{decision}", (HttpContext ctx, string id, string decision, SandboxStore store, SandboxOptions o) =>
        {
            lock (store.Gate)
                if (store.State.Guarantees.TryGetValue(id, out var gr) && gr.Status == "PENDING")
                {
                    if (decision == "reject") InsuranceModule.Reject(gr, "EXPERT_REJECTED", "Відмовлено лікарем-експертом страхової");
                    else InsuranceModule.Decide(store.State, o, gr, partial: decision == "partial");
                    store.Touch();
                }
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
            p.Section("Гарантійні листи");
            p.Table(new[] { "Запит клініки", "Поліс", "Сума", "Стан", "Лист", "Причина", "" }, s.Guarantees.Values.OrderByDescending(x => x.CreatedAt).Take(25).Select(g => new[]
            {
                H(g.ExternalRef), H(g.PolicyNumber), Money(g.Services.Sum(x => x.Amount)),
                Badge(g.Status switch { "APPROVED" => g.Services.Any(x => x.Approved == false) ? "погоджено частково" : "погоджено", "REJECTED" => "відмовлено", _ => "на розгляді" }, g.Status == "APPROVED" ? "ok" : g.Status == "REJECTED" ? "bad" : "warn"),
                H(g.AuthorizationNumber), H(g.ReasonText),
                g.Status == "PENDING" ? p.Button($"/sandbox/insurance/guarantees/{g.Id}/approve", "Погодити", kind: "primary") + p.Button($"/sandbox/insurance/guarantees/{g.Id}/partial", "Частково")
                                        + p.Button($"/sandbox/insurance/guarantees/{g.Id}/reject", "Відмовити", kind: "danger") : ""
            }), "Запитів ще не було");
            p.Section("Реєстри й акти");
            p.Table(new[] { "Реєстр", "Рядків", "Сума", "Прийнято", "Стан", "Акт", "" }, s.Registries.Values.OrderByDescending(x => x.CreatedAt).Take(20).Select(r => new[]
            {
                H(r.Number), r.Lines.Count.ToString(), Money(r.TotalAmount), Money(r.AcceptedAmount), H(r.Status), H(r.ActNumber),
                r.Status == "RECEIVED" ? p.Button($"/sandbox/insurance/registries/{r.Id}/process", "Обробити зараз") : ""
            }), "Реєстрів ще не було");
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

    public override Task TickAsync(IServiceProvider sp, CancellationToken ct) { AccountingModule.Tick(sp.GetRequiredService<SandboxStore>()); return Task.CompletedTask; }

    public override void MapConsole(RouteGroupBuilder g)
    {
        g.MapPost("/packages/{id}/{decision}", (HttpContext ctx, string id, string decision, SandboxStore store) =>
        {
            lock (store.Gate)
                if (store.State.Packages.TryGetValue(id, out var pkg) && pkg.Status == "RECEIVED")
                {
                    if (decision == "post") AccountingModule.Post(store.State, pkg);
                    else AccountingModule.Refuse(pkg, "Повернуто бухгалтером на доопрацювання");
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
                H(x.JournalNumber), H(string.Join("; ", x.Errors)),
                x.Status == "RECEIVED" ? p.Button($"/sandbox/accounting/packages/{x.Id}/post", "Провести", kind: "primary") + p.Button($"/sandbox/accounting/packages/{x.Id}/return", "Повернути", kind: "danger") : ""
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
        new("call", "Відповідь абонента", true, "відмова — «зайнято»; без відповіді — абонент не бере слухавку; помилка — дзвінок не встановлено")
    };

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
            p.Table(new[] { "З номера", "Кому", "Підстава", "Стан", "Час" }, p.Store.State.PbxCalls.Values.OrderByDescending(x => x.StartedAt).Take(25).Select(c =>
            {
                var st = PbxModule.StatusOf(p.Options, c);
                return new[]
                {
                    H(c.From), H(c.To), H(c.Reference),
                    Badge(st switch { "answered" => "відповів", "busy" => "зайнято", "no_answer" => "не відповідає", "failed" => "не встановлено", _ => "дзвонить" }, st == "answered" ? "ok" : st == "ringing" ? "warn" : "bad"),
                    When(c.StartedAt)
                };
            }), "Дзвінків ще не було");
        }
    }
}
