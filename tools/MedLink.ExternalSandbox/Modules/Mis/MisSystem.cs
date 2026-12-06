using System.Text;
using static MedLink.ExternalSandbox.ConsolePage;

namespace MedLink.ExternalSandbox.Modules;

/// <summary>
/// МІС лікарні: «лікар призначив» — направлення з каталогу організації, лист призначень стаціонару, скасування;
/// приймач подій і результатів ЛІС з підтвердженням; автоматичний потік направлень (Sandbox:Mis:AutoSendMinutes).
/// </summary>
public sealed class MisSystem : SandboxModule
{
    private DateTime _nextAuto = DateTime.MinValue;
    private string? _message;
    private bool _messageBad;

    public override string Code => "mis";
    public override string Title => "МІС лікарні";
    public override string Description => "Призначення лікаря з каталогу організації, лист призначень стаціонару, скасування; прийом подій і результатів ЛІС з підтвердженням.";

    public override IReadOnlyList<ScenarioOperation> Operations { get; } = new ScenarioOperation[]
    {
        new("events", "Прийом подій і результатів ЛІС", Hint: "недоступна — 503 і помилка — 500 (ЛІС повторює доставку з паузою); відмова — 422 (ЛІС позначає доставку невдалою); "
                                                           + "частково — 202 без номера підтвердження; без відповіді — 504 після утримання (таймаут клієнта ЛІС)"),
        new("hooks", "Демо-підписки вебхуків і FHIR (/mis/hooks)")
    };

    public override IReadOnlyList<string> MagicValues { get; } = new[]
    {
        "Невірний підпис X-MedLink-Signature або позначка часу поза вікном — 401 (подію не прийнято)",
        "Повторна подія з тим самим X-MedLink-Event-Id — 200 з ознакою duplicate і тим самим номером підтвердження"
    };

    public override void Map(WebApplication app)
    {
        MisModule.Map(app);
        HooksModule.Map(app);
    }

    public override string? OperationOf(HttpRequest r)
    {
        if (HttpMethods.IsPost(r.Method) && r.Path.Equals("/mis/events", StringComparison.OrdinalIgnoreCase)) return "events";
        if (r.Path.StartsWithSegments("/mis/hooks")) return "hooks";
        return null; // керування відправником і читання стану — не обмін із ЛІС; вихідні запити журналюються клієнтом
    }

    public override bool HandlesReject(string op) => op == "events";

    public override IResult Error(int status, string code, string message) => Results.Json(new { error = code, message }, statusCode: status);

    public override async Task TickAsync(IServiceProvider sp, CancellationToken ct)
    {
        var o = sp.GetRequiredService<SandboxOptions>();
        if (o.Mis.AutoSendMinutes <= 0) return;
        var now = DateTime.UtcNow;
        if (_nextAuto == DateTime.MinValue) { _nextAuto = now.AddMinutes(o.Mis.AutoSendMinutes); return; }
        if (now < _nextAuto) return;
        _nextAuto = now.AddMinutes(o.Mis.AutoSendMinutes);
        if (!SandboxClock.InHours(o.Mis.AutoSendHours, now)) return;
        var sender = sp.GetRequiredService<MisReferralSender>();
        if (sender.Configured) await sender.ProduceAsync(1, "auto", ct);
    }

    private void Say(string text, bool bad = false) { _message = $"{SandboxClock.ToKyiv(DateTime.UtcNow):HH:mm:ss} {text}"; _messageBad = bad; }

    private static List<string> Codes(IFormCollection f) => f["svc"].Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).ToList();

    private static string? Text(IFormCollection f, string key) => string.IsNullOrWhiteSpace(f[key].ToString()) ? null : f[key].ToString().Trim();

    public override void MapConsole(RouteGroupBuilder g)
    {
        g.MapPost("/send", async (HttpContext ctx, MisReferralSender sender, CancellationToken ct) =>
        {
            var f = await ctx.Request.ReadFormAsync(ct);
            var codes = Codes(f);
            var rec = await sender.SendAsync(null, ct, new MisSendRequest
            {
                Org = Text(f, "org"), Context = Text(f, "context"), Department = Text(f, "department"), DoctorName = Text(f, "doctor"), PatientId = Text(f, "patient"),
                Priority = f["cito"].Count > 0 ? "CITO" : "ROUTINE", ServiceCodes = codes.Count > 0 ? codes : null, Initiator = "operator"
            });
            Say(rec.Error == null ? $"Направлення {rec.Number} прийнято ЛІС, замовлення {rec.OrderNumber}" : $"Направлення {rec.Number} не прийнято: {rec.Error}", rec.Error != null);
            return SandboxConsole.Back(ctx, "/sandbox/mis");
        });
        g.MapPost("/send-random", async (HttpContext ctx, MisReferralSender sender, CancellationToken ct) =>
        {
            var f = await ctx.Request.ReadFormAsync(ct);
            var list = await sender.ProduceAsync(SandboxConsole.IntOf(f["count"]) ?? 1, "operator", ct, Text(f, "org"));
            var ok = list.Count(x => x.Error == null);
            Say($"Надіслано {list.Count}, прийнято ЛІС {ok}" + (ok < list.Count ? ": " + list.First(x => x.Error != null).Error : ""), ok < list.Count);
            return SandboxConsole.Back(ctx, "/sandbox/mis");
        });
        g.MapPost("/referrals/{id}/cancel", async (HttpContext ctx, string id, MisReferralSender sender, CancellationToken ct) =>
        {
            var f = ctx.Request.HasFormContentType ? await ctx.Request.ReadFormAsync(ct) : null;
            var rec = await sender.CancelAsync(id, f == null ? null : Text(f, "reason"), ct);
            if (rec == null) Say("Направлення не знайдено", true);
            else Say(rec.CancelledAt != null ? $"Направлення {rec.Number} скасовано в ЛІС" : $"ЛІС не скасувала {rec.Number}: {rec.CancelError}", rec.CancelledAt == null);
            return SandboxConsole.Back(ctx, "/sandbox/mis");
        });
        g.MapPost("/sheet", async (HttpContext ctx, MisReferralSender sender, CancellationToken ct) =>
        {
            var f = await ctx.Request.ReadFormAsync(ct);
            var codes = Codes(f);
            var sheet = await sender.SendSheetAsync(new MisSheetRequest
            {
                Org = Text(f, "org"), Department = Text(f, "department"), Date = DateTime.TryParse(f["date"], out var d) ? d.Date : null,
                Hour = SandboxConsole.IntOf(f["hour"]), Days = SandboxConsole.IntOf(f["days"]), Patients = SandboxConsole.IntOf(f["patients"]),
                ServiceCodes = codes.Count > 0 ? codes : null, Initiator = "operator"
            }, ct);
            Say($"Лист призначень {sheet.Number} ({sheet.Department}): прийнято {sheet.Accepted}, не прийнято {sheet.Failed}", sheet.Failed > 0);
            return SandboxConsole.Back(ctx, "/sandbox/mis");
        });
        g.MapPost("/auth-check", async (HttpContext ctx, MisLisClient client, CancellationToken ct) =>
        {
            var f = await ctx.Request.ReadFormAsync(ct);
            var org = client.Org(Text(f, "org"));
            client.Invalidate(org);
            try
            {
                var (_, error, _) = await client.AuthorizationAsync(org, true, ct);
                if (error != null) { Say($"{org.Name}: {error}", true); return SandboxConsole.Back(ctx, "/sandbox/mis"); }
                var (items, catalogError) = await client.CatalogAsync(org, null, ct, refresh: true);
                Say(catalogError == null ? $"{org.Name}: доступ є, у каталозі {items.Count} послуг для призначення" : $"{org.Name}: {catalogError}", catalogError != null);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { Say($"{org.Name}: ЛІС недоступна — {ex.Message}", true); }
            return SandboxConsole.Back(ctx, "/sandbox/mis");
        });
    }

    public override string Summary(SandboxState s) =>
        $"Направлень: {s.MisSent.Count}, прийнято: {s.MisSent.Count(m => m.Error == null)}, подій ЛІС: {s.MisEvents.Count}";

    private static string Initiator(string? s) => s switch
    {
        "operator" => "оператор", "auto" => "автопотік", "stand-console" => "пульт показу", "api" => "API", _ => s ?? ""
    };

    private static string Options(IEnumerable<(string Value, string Text)> items, string? selected) =>
        string.Concat(items.Select(i => $"<option value=\"{H(i.Value)}\"{(i.Value == selected ? " selected" : "")}>{H(i.Text)}</option>"));

    public override void RenderPanel(ConsolePage p)
    {
        var client = p.Services.GetRequiredService<MisLisClient>();
        var o = p.Options.Mis;
        var orgs = client.Organizations;
        var org = client.Org(p.Http.Request.Query["org"].FirstOrDefault());
        var catalog = client.CachedCatalog(org);
        var orgOptions = Options(orgs.Select(x => (x.Code, x.Name)), org.Code);

        if (_message != null) p.Raw($"<p class=\"{(_messageBad ? "bad" : "ok")}\">{H(_message)}</p>");

        p.Section("Доступ до ЛІС", "МІС працює з ЛІС як окрема система: сервісним акаунтом організації, без токена користувача.");
        p.Table(new[] { "Організація", "Адреса ЛІС", "Доступ", "Стан", "Каталог", "" }, orgs.Select(x =>
        {
            var st = client.Status(x);
            var state = st.LastError != null ? Badge("немає доступу", "bad") + $"<br><span class=muted>{H(st.LastError)}</span>"
                : st.ExpiresAt != null ? Badge("є доступ", "ok") + $"<br><span class=muted>до {When(st.ExpiresAt)}</span>" : x.Auth.Mode == MisAuthModes.Token ? Badge("статичний токен", "p") : Badge("не перевірено");
            var cat = client.CachedCatalog(x);
            return new[]
            {
                H(x.Name) + (x.TenantId != null ? $"<br><span class=muted>{H(x.TenantId)}</span>" : ""), H(x.BaseUrl ?? "не налаштовано"), H(MisLisClient.ModeLabel(x.Auth.Mode)), state,
                cat == null ? "<span class=muted>не завантажено</span>" : $"{cat.Count} послуг",
                p.Button("/sandbox/mis/auth-check", "Перевірити доступ", fields: new Dictionary<string, string?> { ["org"] = x.Code })
            };
        }));
        if (o.AutoSendMinutes > 0)
            p.Raw($"<p class=hint>Автопотік: одне направлення кожні {o.AutoSendMinutes} хв{(string.IsNullOrWhiteSpace(o.AutoSendHours) ? "" : $" у години {H(o.AutoSendHours)} за Києвом")}, організації по черзі.</p>");

        var services = new StringBuilder();
        if (catalog is { Count: > 0 })
        {
            services.Append("<label>Послуги каталогу організації (не обрано — випадкові)</label><div class=svc>");
            foreach (var s in catalog.Take(120))
                services.Append($"<label><input type=checkbox name=svc value=\"{H(s.Code)}\"> {H(s.Name)} <span class=muted>{H(s.Code)}</span></label>");
            services.Append("</div>");
        }
        else services.Append("<p class=hint>Каталог організації ще не завантажено — натисніть «Перевірити доступ»; без вибору послуги беруться з каталогу автоматично.</p>");

        var departments = Options(o.Departments.Select(d => (d, d)), null);
        p.Section("Лікар призначив", "Направлення надходить у ЛІС через вхідний API (POST api/v1/lab/mis/referrals), як від справжньої МІС.");
        p.Raw($"<div class=panel><form method=post action=\"{H(p.Url("/sandbox/mis/send"))}\"><div class=row>"
              + $"<div><label>Організація</label><select name=org onchange=\"location.search='?org='+encodeURIComponent(this.value)\">{orgOptions}</select></div>"
              + "<div><label>Контур</label><select name=context><option value=AMBULATORY>Поліклініка</option><option value=INPATIENT>Стаціонар</option></select></div>"
              + $"<div><label>Відділення</label><select name=department><option value=\"\">типове</option>{departments}</select></div>"
              + $"<div><label>Лікар</label><select name=doctor>{Options(o.Doctors.Select(d => (d, d)), null)}</select></div>"
              + "<div><label>Пацієнт ЛІС (id)</label><input name=patient placeholder=\"випадковий\"></div>"
              + "<div><label><input type=checkbox name=cito value=1> CITO</label></div></div>"
              + services + "<p><button class=\"btn primary\">Надіслати направлення</button></p></form>"
              + $"<form method=post class=row action=\"{H(p.Url("/sandbox/mis/send-random"))}\"><input type=hidden name=org value=\"{H(org.Code)}\">"
              + "<div><label>Кількість</label><input name=count type=number min=1 max=50 value=3 style=\"width:80px\"></div><div><button class=btn>Випадкові направлення</button></div></form></div>");

        var tomorrow = SandboxClock.ToKyiv(DateTime.UtcNow).Date.AddDays(1);
        p.Section("Лист призначень", "Стаціонар: лист призначень відділення — у кожного пацієнта розклад у ЛІС (щодня о вказаній годині, вказану кількість днів).");
        p.Raw($"<div class=panel><form method=post action=\"{H(p.Url("/sandbox/mis/sheet"))}\"><div class=row>"
              + $"<div><label>Організація</label><select name=org>{orgOptions}</select></div>"
              + $"<div><label>Відділення</label><select name=department>{departments}</select></div>"
              + $"<div><label>Дата</label><input type=date name=date value=\"{tomorrow:yyyy-MM-dd}\"></div>"
              + $"<div><label>Година забору</label><input type=number name=hour min=0 max=23 value=\"{o.Prescriptions.Hour}\" style=\"width:80px\"></div>"
              + $"<div><label>Днів</label><input type=number name=days min=1 max=90 value=\"{o.Prescriptions.Days}\" style=\"width:80px\"></div>"
              + $"<div><label>Пацієнтів</label><input type=number name=patients min=1 max=30 value=\"{o.Prescriptions.Patients}\" style=\"width:80px\"></div></div>"
              + services + "<p><button class=\"btn primary\">Лист призначень</button></p></form></div>");

        lock (p.Store.Gate)
        {
            var s = p.Store.State;
            var names = catalog?.GroupBy(c => c.Code).ToDictionary(g => g.Key, g => g.First().Name) ?? new Dictionary<string, string>();
            p.Section("Надіслані направлення");
            p.Table(new[] { "Номер", "Вид", "Пацієнт", "Послуги", "Відділення", "Відповідь ЛІС", "Подія ЛІС", "Ініціатор", "Час", "" }, s.MisSent.AsEnumerable().Reverse().Take(40).Select(m =>
            {
                var answer = m.Error == null
                    ? ConsolePage.Code(m.Status) + (m.OrderNumber != null ? $" {H(m.OrderNumber)}" : "") + (m.ScheduleId != null ? "<br><span class=muted>розклад</span>" : "")
                    : ConsolePage.Code(m.Status) + " " + Badge(m.Failure == MisSendFailures.LisUnavailable ? "ЛІС недоступна" : "не прийнято", "bad") + $"<br><span class=muted>{H(m.Error)}</span>";
                var ev = (m.LastEvent != null ? $"{H(m.LastEvent)}<br><span class=muted>{When(m.LastEventAt)}</span>" : "")
                         + (m.ResultsAt != null ? " " + Badge("результати", "ok") : "")
                         + (m.CancelledAt != null ? " " + Badge("скасовано", "warn") : "")
                         + (m.CancelError != null ? $"<br><span class=bad>{H(m.CancelError)}</span>" : "");
                var act = m.Error == null && m.CancelledAt == null
                    ? p.Button($"/sandbox/mis/referrals/{m.MisReferralId}/cancel", "Скасувати", "Скасувати призначення в МІС? ЛІС відмовить, якщо дослідження вже в роботі.", "danger") : "";
                return new[]
                {
                    H(m.Number), m.Kind == "SHEET" ? "лист призначень" : "направлення", H(m.PatientId),
                    H(string.Join(", ", m.Services.Select(c => names.GetValueOrDefault(c, c)))),
                    H(m.Department) + (m.Priority == "CITO" ? " " + Badge("CITO", "bad") : "") + (m.Context == "INPATIENT" ? "<br><span class=muted>стаціонар</span>" : ""),
                    answer, ev, H(Initiator(m.Source)), When(m.At), act
                };
            }), "Направлень ще не було");

            if (s.MisSheets.Count > 0)
            {
                p.Section("Листи призначень");
                p.Table(new[] { "Лист", "Відділення", "Перше виконання", "Днів", "Прийнято", "Не прийнято", "Створено" }, s.MisSheets.AsEnumerable().Reverse().Take(20).Select(x => new[]
                {
                    H(x.Number), H(x.Department), When(x.FirstAt), x.Days.ToString(), x.Accepted.ToString(), x.Failed > 0 ? $"<span class=bad>{x.Failed}</span>" : "0", When(x.CreatedAt)
                }));
            }

            p.Section("Події ЛІС", "Вебхук MisDelivery: підпис перевіряється, у відповідь — номер підтвердження МІС. Збої приймача — сценарій операції «Прийом подій».");
            p.Table(new[] { "Подія", "Направлення", "Замовлення", "Підпис", "Відповідь МІС", "Час", "Тіло" }, s.MisEvents.AsEnumerable().Reverse().Take(40).Select(e => new[]
            {
                H(e.Event) + (e.Duplicate ? " " + Badge("дубль", "warn") : ""), H(e.MisReferralId), H(e.OrderId),
                e.SignatureValid ? Badge("вірний", "ok") : Badge("невірний", "bad") + $"<br><span class=muted>{H(e.Error)}</span>",
                ConsolePage.Code(e.HttpStatus) + (e.AckId != null ? $" <span class=muted>{H(e.AckId)}</span>" : "") + (e.SignatureValid && e.Error != null ? $"<br><span class=muted>{H(e.Error)}</span>" : ""),
                When(e.At), string.IsNullOrEmpty(e.Body) ? "" : $"<details><summary>показати</summary><pre>{H(Pretty(e.Body))}</pre></details>"
            }), "Подій від ЛІС ще не було");
        }
    }
}
