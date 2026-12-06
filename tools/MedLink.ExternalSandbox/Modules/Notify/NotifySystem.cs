using System.Text;
using static MedLink.ExternalSandbox.ConsolePage;

namespace MedLink.ExternalSandbox.Modules.Notify;

/// <summary>Повідомлення пацієнтам: SMS (TurboSMS), Viber, Telegram і скринька IMAP лабораторії (/notify).</summary>
public sealed class NotifySystem : SandboxModule
{
    public override string Code => "notify";
    public override string Title => "Повідомлення";
    public override string Description => "SMS і Viber за номером (API TurboSMS), боти Viber і Telegram, «телефон пацієнта» зі статусами доставки й відповідями боту; скринька IMAP лабораторії.";

    public override IReadOnlyList<ScenarioOperation> Operations { get; } = new ScenarioOperation[]
    {
        new("turbosms.send", "SMS / Viber через TurboSMS", Hint: "відмова — номер не прийнято (406); недоступна — шлюз 503"),
        new("turbosms.status", "Статус SMS"),
        new("viber.send", "Повідомлення Viber-бота", Hint: "відмова — receiverNotSubscribed (status 6)"),
        new("telegram.send", "Повідомлення Telegram-бота", Hint: "відмова — 403 «bot was blocked by the user»"),
        new("bot.admin", "Службові методи ботів (getMe, setWebhook…)"),
        new("delivery", "Доставка абоненту", true, "відмова чи помилка — UNDELIVERED; без відповіді чи рішення оператора — «відправлено», доки оператор не позначить доставку")
    };

    public override IReadOnlyList<string> MagicValues { get; } = new[]
    {
        "Номер, що закінчується на 0000 — SMS прийнято, але не доставлено (абонент не існує)",
        "Номер, що закінчується на 1111 — TurboSMS не приймає (номер у стоп-листі, код 406)",
        "Номер не українського формату 380XXXXXXXXX — не приймається (код 406)",
        "Telegram чи Viber: чат, якого немає в пульті, — «chat not found» / receiverNotRegistered; пацієнт натиснув /stop — «bot was blocked» / receiverNotSubscribed"
    };

    public override void Map(WebApplication app) => NotifyModule.Map(app);

    public override string? OperationOf(HttpRequest r)
    {
        if (!r.Path.StartsWithSegments("/notify")) return null;
        var rest = Rest(r, "/notify");
        if (rest.StartsWith("turbosms/")) return rest.EndsWith("message/send.json") ? "turbosms.send" : rest.EndsWith("message/status.json") ? "turbosms.status" : "bot.admin";
        if (rest.StartsWith("viber/")) return rest.EndsWith("/send_message") ? "viber.send" : "bot.admin";
        if (rest.StartsWith("telegram/")) return rest.EndsWith("/sendMessage") ? "telegram.send" : "bot.admin";
        return "other";
    }

    /// <summary>Токен бота Telegram у шляху (/bot{токен}/…) у журнал не потрапляє.</summary>
    public override string JournalPath(HttpRequest r)
    {
        var p = r.Path.Value ?? "";
        var i = p.IndexOf("/telegram/bot", StringComparison.Ordinal);
        if (i >= 0)
        {
            var start = i + "/telegram/bot".Length;
            var end = p.IndexOf('/', start);
            p = p[..start] + "***" + (end >= 0 ? p[end..] : "");
        }
        return p + r.QueryString;
    }

    public override bool HandlesReject(string op) => op is "turbosms.send" or "viber.send" or "telegram.send";

    public override IResult Error(int status, string code, string message) => NotifyModule.Error(status, code, message);

    public override Task TickAsync(IServiceProvider sp, CancellationToken ct)
    {
        NotifyModule.Tick(sp.GetRequiredService<SandboxStore>());
        return Task.CompletedTask;
    }

    public override string Summary(SandboxState s) =>
        $"Повідомлень: {s.PhoneMessages.Count(m => m.Direction == "OUT")}, чатів ботів: {s.BotChats.Values.Count(c => c.Subscribed)}, листів у скриньці: {s.Mailbox.Count(m => !m.Seen)} непрочитаних";

    private string? _message;

    public override void MapConsole(RouteGroupBuilder g)
    {
        // Пацієнт відкрив посилання з кабінету й натиснув «Start» (Telegram) або відкрив чат (Viber).
        g.MapPost("/connect", async (HttpContext ctx, SandboxStore store, CancellationToken ct) =>
        {
            var f = await ctx.Request.ReadFormAsync(ct);
            var channel = f["channel"].ToString() == NotifyModule.Viber ? NotifyModule.Viber : NotifyModule.Telegram;
            var code = NotifyModule.LinkCode(f["code"]);
            if (code.Length == 0) { _message = "Вкажіть код або посилання з кабінету пацієнта"; return SandboxConsole.Back(ctx, "/sandbox/notify"); }
            var chat = new BotChat
            {
                Id = NotifyModule.NewChatId(channel), Channel = channel, Name = string.IsNullOrWhiteSpace(f["name"]) ? "Пацієнт" : f["name"].ToString().Trim(),
                Phone = string.IsNullOrWhiteSpace(f["phone"]) ? null : f["phone"].ToString().Trim(), CreatedAt = DateTime.UtcNow
            };
            lock (store.Gate) { store.State.BotChats[BotChat.Key(channel, chat.Id)] = chat; store.Touch(); }
            var result = channel == NotifyModule.Telegram
                ? await NotifyModule.TelegramUpdateAsync(ctx.RequestServices, chat, "/start " + code, ct)
                : await NotifyModule.ViberEventAsync(ctx.RequestServices, chat, "conversation_started", code, ct);
            NotifyModule.Incoming(store, chat, channel == NotifyModule.Telegram ? "/start " + code : "Відкрито чат з ботом (код прив'язки)", result);
            _message = $"{(channel == NotifyModule.Telegram ? "Telegram" : "Viber")}: чат {chat.Id} — {result}";
            return SandboxConsole.Back(ctx, "/sandbox/notify");
        });
        g.MapPost("/chats/{channel}/{id}/{action}", async (HttpContext ctx, string channel, string id, string action, SandboxStore store, CancellationToken ct) =>
        {
            var f = ctx.Request.HasFormContentType ? await ctx.Request.ReadFormAsync(ct) : null;
            BotChat? chat;
            lock (store.Gate) store.State.BotChats.TryGetValue(BotChat.Key(channel, id), out chat);
            if (chat == null) return SandboxConsole.Back(ctx, "/sandbox/notify");
            string text, result;
            if (action == "stop")
            {
                lock (store.Gate) { chat.Subscribed = false; store.Touch(); }
                text = chat.Channel == NotifyModule.Telegram ? "/stop" : "Відписався від бота";
                result = chat.Channel == NotifyModule.Telegram ? await NotifyModule.TelegramUpdateAsync(ctx.RequestServices, chat, "/stop", ct)
                                                               : await NotifyModule.ViberEventAsync(ctx.RequestServices, chat, "unsubscribed", null, ct);
            }
            else
            {
                text = f?["text"].ToString().Trim() ?? "";
                if (text.Length == 0) return SandboxConsole.Back(ctx, "/sandbox/notify");
                lock (store.Gate) { chat.Subscribed = true; store.Touch(); }
                result = chat.Channel == NotifyModule.Telegram ? await NotifyModule.TelegramUpdateAsync(ctx.RequestServices, chat, text, ct)
                                                               : await NotifyModule.ViberEventAsync(ctx.RequestServices, chat, "message", text, ct);
            }
            NotifyModule.Incoming(store, chat, text, result);
            _message = $"Чат {chat.Name}: {result}";
            return SandboxConsole.Back(ctx, "/sandbox/notify");
        });
        g.MapPost("/messages/{id}/{decision}", (HttpContext ctx, string id, string decision, SandboxStore store) =>
        {
            lock (store.Gate)
                if (store.State.PhoneMessages.FirstOrDefault(m => m.Id == id && m.Status == "ACCEPTED") is { } m)
                {
                    NotifyModule.Deliver(m, decision == "delivered");
                    store.Touch();
                }
            return SandboxConsole.Back(ctx, "/sandbox/notify");
        });
        // Лист у скриньку лабораторії (IMAP): напр. направлення від партнера чи бланк, який ЛІС перетворює на РМК.
        g.MapPost("/mail", async (HttpContext ctx, SandboxStore store, SandboxOptions o, CancellationToken ct) =>
        {
            var f = await ctx.Request.ReadFormAsync(ct);
            var file = f.Files.FirstOrDefault();
            byte[]? content = null;
            if (file is { Length: > 0 and <= 5 * 1024 * 1024 })
            {
                using var ms = new MemoryStream();
                await file.CopyToAsync(ms, ct);
                content = ms.ToArray();
            }
            var m = AddMail(store, f["from"], f["fromName"], f["subject"], f["text"], file?.FileName, file?.ContentType, content);
            _message = $"Лист «{m.Subject}» покладено в скриньку {o.Notify.Imap.Address} (UID {m.Uid})";
            return SandboxConsole.Back(ctx, "/sandbox/notify");
        });
    }

    /// <summary>Новий непрочитаний лист у скриньці лабораторії.</summary>
    public static MailRec AddMail(SandboxStore store, string? from, string? fromName, string? subject, string? text, string? attachmentName = null, string? attachmentType = null, byte[]? attachment = null)
    {
        lock (store.Gate)
        {
            var m = new MailRec
            {
                Uid = store.State.MailUidNext++, MessageId = $"{Guid.NewGuid():N}@sandbox.medlink.test",
                From = string.IsNullOrWhiteSpace(from) ? "partner-lab@example.com" : from.Trim(), FromName = string.IsNullOrWhiteSpace(fromName) ? null : fromName.Trim(),
                Subject = string.IsNullOrWhiteSpace(subject) ? "Направлення на дослідження" : subject.Trim(), Text = text ?? "", Date = DateTime.UtcNow,
                AttachmentName = attachment == null ? null : attachmentName, AttachmentType = attachment == null ? null : attachmentType, AttachmentBase64 = attachment == null ? null : Convert.ToBase64String(attachment)
            };
            store.State.Mailbox.Add(m);
            if (store.State.Mailbox.Count > 200) store.State.Mailbox.RemoveRange(0, store.State.Mailbox.Count - 200);
            store.Touch();
            return m;
        }
    }

    private static string ChannelBadge(string c) => Badge(c switch { NotifyModule.Telegram => "Telegram", NotifyModule.Viber => "Viber", _ => "SMS" });

    private static string StatusBadge(PhoneMessage m) => m.Status switch
    {
        "DELIVERED" => Badge("доставлено", "ok"), "UNDELIVERED" => Badge("не доставлено", "bad"), "RECEIVED" => Badge("від пацієнта"),
        _ => Badge(m.Hold ? "відправлено, чекає оператора" : "відправлено", "warn")
    };

    public override void RenderPanel(ConsolePage p)
    {
        var imap = p.Services.GetService<ImapServer>();
        if (_message != null) { p.Raw($"<p class=hint>{H(_message)}</p>"); _message = null; }
        lock (p.Store.Gate)
        {
            var s = p.Store.State;
            var o = p.Options.Notify;
            p.Section("Пацієнт підключає бота", "Вставте посилання «Підключити Telegram / Viber» з кабінету пацієнта (або сам код) — пісочниця надішле в ЛІС вебхук, як це зробив би месенджер.");
            p.Raw($"<div class=panel><form method=post class=row action=\"{H(p.Url("/sandbox/notify/connect"))}\">"
                  + "<select name=channel><option value=TELEGRAM>Telegram</option><option value=VIBER>Viber</option></select>"
                  + "<input name=code size=48 placeholder=\"https://t.me/…?start=КОД або КОД\" required>"
                  + "<input name=name placeholder=\"Ім'я в месенджері\"><input name=phone placeholder=\"Телефон (необов'язково)\">"
                  + "<button class=\"btn primary\">Підключити бота</button></form></div>");

            p.Section("Чати ботів");
            p.Table(new[] { "Месенджер", "Чат", "Пацієнт", "Стан", "Останній вебхук", "" }, s.BotChats.Values.OrderByDescending(c => c.CreatedAt).Take(30).Select(c => new[]
            {
                ChannelBadge(c.Channel), H(c.Id), H(c.Name) + (c.Phone != null ? $"<br><span class=muted>{H(c.Phone)}</span>" : ""),
                c.Subscribed ? Badge("підписаний", "ok") : Badge("відписався", "bad"), H(c.LastWebhook),
                $"<form method=post class=inline action=\"{H(p.Url($"/sandbox/notify/chats/{c.Channel}/{Uri.EscapeDataString(c.Id)}/reply"))}\"><input name=text placeholder=\"Відповідь пацієнта\"> <button class=btn>Надіслати боту</button></form>"
                + (c.Subscribed ? p.Button($"/sandbox/notify/chats/{c.Channel}/{Uri.EscapeDataString(c.Id)}/stop", c.Channel == NotifyModule.Telegram ? "/stop" : "Відписатися", kind: "danger") : "")
            }), "Ніхто ще не підключав бота");

            p.Section("Телефон пацієнта", "Усі SMS і повідомлення ботів від ЛІС та відповіді пацієнтів. Статус доставки змінюється через Sandbox:Notify:DeliverySeconds або кнопкою.");
            p.Table(new[] { "Канал", "Кому / від кого", "Текст", "Стан", "Час", "" }, s.PhoneMessages.AsEnumerable().Reverse().Take(60).Select(m =>
            {
                var who = m.Direction == "IN" ? "← " + (s.BotChats.GetValueOrDefault(BotChat.Key(m.Channel, m.To))?.Name ?? m.To) : "→ " + Who(s, m);
                return new[]
                {
                    ChannelBadge(m.Channel), H(who), H(m.Text.Length > 300 ? m.Text[..300] + "…" : m.Text),
                    StatusBadge(m) + (m.Error != null ? $"<br><span class=muted>{H(m.Error)}</span>" : ""), When(m.CreatedAt),
                    m.Status == "ACCEPTED" ? p.Button($"/sandbox/notify/messages/{m.Id}/delivered", "Доставлено", kind: "primary") + p.Button($"/sandbox/notify/messages/{m.Id}/undelivered", "Не доставлено", kind: "danger") : ""
                };
            }), "Повідомлень ще не було");

            p.Section("Скринька лабораторії (IMAP)", imap is { BoundPort: > 0 }
                ? $"IMAP {o.Imap.Host}:{imap.BoundPort}, користувач {o.Imap.User}, без TLS. У ЛІС: Lab__Mail__Imap__Host/Port/User/Password, Lab__Mail__Imap__UseSsl=false."
                : "IMAP вимкнено (Sandbox:Notify:Imap:Enabled=false) — листи лише в пульті.");
            p.Raw($"<div class=panel><form method=post enctype=multipart/form-data class=row action=\"{H(p.Url("/sandbox/notify/mail"))}\">"
                  + "<input name=from placeholder=\"Від (e-mail)\" value=\"partner-lab@example.com\"><input name=fromName placeholder=\"Ім'я відправника\">"
                  + "<input name=subject size=36 placeholder=\"Тема\" value=\"Направлення на дослідження\"><input name=text size=48 placeholder=\"Текст листа\">"
                  + "<input type=file name=file><button class=\"btn primary\">Надіслати лист у скриньку</button></form></div>");
            p.Table(new[] { "UID", "Від", "Тема", "Вкладення", "Стан", "Час" }, s.Mailbox.AsEnumerable().Reverse().Take(30).Select(m => new[]
            {
                m.Uid.ToString(), H(m.FromName ?? m.From) + (m.FromName != null ? $"<br><span class=muted>{H(m.From)}</span>" : ""), H(m.Subject), H(m.AttachmentName),
                m.Seen ? Badge("прочитано ЛІС", "ok") : Badge("новий", "warn"), When(m.Date)
            }), "Листів ще не було");
        }
    }

    private static string Who(SandboxState s, PhoneMessage m) =>
        m.Provider == "turbosms" ? "+" + m.To : s.BotChats.GetValueOrDefault(BotChat.Key(m.Channel, m.To)) is { } c ? $"{c.Name} ({c.Id})" : m.To;
}
