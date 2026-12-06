using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MedLink.ExternalSandbox.Modules.Notify;

/// <summary>
/// Повідомлення пацієнтам (/notify): API, сумісні з тими, якими користується ЛІС:
///   /notify/turbosms   — TurboSMS HTTP API v2: message/send.json (SMS і Viber за номером), message/status.json, user/balance.json;
///   /notify/viber/pa   — Viber REST Bot API: send_message, set_webhook, get_account_info;
///   /notify/telegram   — Telegram Bot API: bot{токен}/sendMessage, getMe, setWebhook, getWebhookInfo.
/// «Телефон пацієнта» у пульті показує стрічку повідомлень і статуси доставки; дії пацієнта (підключив бота, відповів, /stop)
/// надсилаються вебхуками в ЛІС — так само, як це робили б Telegram і Viber.
/// </summary>
public static class NotifyModule
{
    public const string Sms = "SMS", Viber = "VIBER", Telegram = "TELEGRAM";
    private const int Keep = 500;

    public static void Map(WebApplication app)
    {
        // ---- TurboSMS ----
        var t = app.MapGroup("/notify/turbosms");
        t.MapPost("/message/send.json", async (HttpRequest r, SandboxOptions o, SandboxStore store, ScenarioEngine engine) =>
        {
            if (!Bearer(r, o.Notify.TurboSmsToken)) return Turbo(103, "REQUIRED_TOKEN", http: 401);
            var body = await PayModule.ReadJsonAsync(r);
            var channel = body?["viber"] is JsonObject ? Viber : Sms;
            var part = body?[channel == Viber ? "viber" : "sms"];
            var text = part?["text"]?.ToString();
            var sender = part?["sender"]?.ToString();
            if (string.IsNullOrWhiteSpace(sender)) return Turbo(204, "REQUIRED_SENDER");
            if (string.IsNullOrWhiteSpace(text)) return Turbo(205, "REQUIRED_CONTENT");
            if (body?["recipients"] is not JsonArray recipients || recipients.Count == 0) return Turbo(201, "REQUIRED_RECIPIENTS");
            var rejected = r.HttpContext.Items[ScenarioEngine.ItemKey] is ScenarioDecision { Outcome: ScenarioOutcomes.Reject } rej ? rej.Message ?? "NOT_ALLOWED_RECIPIENT" : null;
            var results = new JsonArray();
            var accepted = 0;
            lock (store.Gate)
            {
                foreach (var phone in recipients.Select(x => new string((x?.ToString() ?? "").Where(char.IsDigit).ToArray())))
                {
                    if (phone.Length != 12 || !phone.StartsWith("380"))
                    {
                        results.Add(new JsonObject { ["phone"] = phone, ["response_code"] = 406, ["message_id"] = null, ["response_status"] = "NOT_ALLOWED_RECIPIENT_COUNTRY" });
                        continue;
                    }
                    if (rejected != null || phone.EndsWith("1111"))
                    {
                        results.Add(new JsonObject { ["phone"] = phone, ["response_code"] = 406, ["message_id"] = null, ["response_status"] = rejected ?? "RECIPIENT_IN_STOPLIST" });
                        continue;
                    }
                    var m = Out(store, engine, o, channel, "turbosms", phone, sender, text, phone.EndsWith("0000") ? "Абонент не існує" : null);
                    accepted++;
                    results.Add(new JsonObject { ["phone"] = phone, ["response_code"] = 0, ["message_id"] = m.Id, ["response_status"] = "OK" });
                }
                store.Touch();
            }
            var (code, status) = accepted == recipients.Count ? (800, "SUCCESS_MESSAGE_ACCEPTED") : accepted > 0 ? (801, "SUCCESS_MESSAGE_PARTIAL_ACCEPTED")
                : (406, results.Count == 1 ? results[0]?["response_status"]?.ToString() ?? "NOT_ALLOWED_RECIPIENT" : "NOT_ALLOWED_RECIPIENT");
            return Results.Json(new JsonObject { ["response_code"] = code, ["response_status"] = status, ["response_result"] = results });
        });
        t.MapPost("/message/status.json", async (HttpRequest r, SandboxOptions o, SandboxStore store) =>
        {
            if (!Bearer(r, o.Notify.TurboSmsToken)) return Turbo(103, "REQUIRED_TOKEN", http: 401);
            var body = await PayModule.ReadJsonAsync(r);
            var ids = (body?["messages"] as JsonArray ?? new JsonArray()).Select(x => x?.ToString() ?? "").ToList();
            var results = new JsonArray();
            lock (store.Gate)
                foreach (var id in ids)
                {
                    var m = store.State.PhoneMessages.FirstOrDefault(x => x.Id == id && x.Provider == "turbosms");
                    results.Add(m == null
                        ? new JsonObject { ["message_id"] = id, ["response_code"] = 404, ["response_status"] = "MESSAGE_NOT_FOUND" }
                        : new JsonObject
                        {
                            ["message_id"] = m.Id, ["response_code"] = 0, ["response_status"] = "OK", ["recipient"] = m.To, ["sent"] = m.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss"),
                            ["updated"] = (m.DeliveredAt ?? m.CreatedAt).ToString("yyyy-MM-dd HH:mm:ss"), ["type"] = m.Channel == Viber ? "viber" : "sms",
                            ["status"] = m.Status switch { "DELIVERED" => "Delivered", "UNDELIVERED" => "Undelivered", _ => "Sent" }
                        });
                }
            return Results.Json(new JsonObject { ["response_code"] = 0, ["response_status"] = "OK", ["response_result"] = results });
        });
        t.MapMethods("/user/balance.json", new[] { "GET", "POST" }, (HttpRequest r, SandboxOptions o) =>
            !Bearer(r, o.Notify.TurboSmsToken) ? Turbo(103, "REQUIRED_TOKEN", http: 401)
                : Results.Json(new { response_code = 0, response_status = "OK", response_result = new { balance = 1000.00m } }));

        // ---- Viber REST Bot API ----
        var v = app.MapGroup("/notify/viber/pa");
        v.MapPost("/send_message", async (HttpRequest r, SandboxOptions o, SandboxStore store, ScenarioEngine engine) =>
        {
            if (!Same(r.Headers["X-Viber-Auth-Token"].FirstOrDefault(), o.Notify.ViberToken)) return Results.Json(new { status = 2, status_message = "invalidAuthToken" });
            var body = await PayModule.ReadJsonAsync(r);
            var receiver = body?["receiver"]?.ToString();
            var text = body?["text"]?.ToString();
            if (string.IsNullOrWhiteSpace(receiver) || string.IsNullOrWhiteSpace(text) || body?["type"]?.ToString() != "text") return Results.Json(new { status = 3, status_message = "badData" });
            if (r.HttpContext.Items[ScenarioEngine.ItemKey] is ScenarioDecision { Outcome: ScenarioOutcomes.Reject } rej)
                return Results.Json(new { status = 6, status_message = rej.Message ?? "receiverNotSubscribed" });
            lock (store.Gate)
            {
                if (!store.State.BotChats.TryGetValue(BotChat.Key(Viber, receiver), out var chat)) return Results.Json(new { status = 5, status_message = "receiverNotRegistered" });
                if (!chat.Subscribed) return Results.Json(new { status = 6, status_message = "receiverNotSubscribed" });
                var m = Out(store, engine, o, Viber, "viber-bot", receiver, body?["sender"]?["name"]?.ToString(), text, null);
                store.Touch();
                return Results.Json(new { status = 0, status_message = "ok", message_token = long.Parse(m.Id), chat_hostname = "SN-CHAT-SANDBOX" });
            }
        });
        v.MapPost("/set_webhook", async (HttpRequest r, SandboxOptions o, SandboxStore store) =>
        {
            if (!Same(r.Headers["X-Viber-Auth-Token"].FirstOrDefault(), o.Notify.ViberToken)) return Results.Json(new { status = 2, status_message = "invalidAuthToken" });
            var body = await PayModule.ReadJsonAsync(r);
            lock (store.Gate) { store.State.ViberWebhookUrl = string.IsNullOrWhiteSpace(body?["url"]?.ToString()) ? null : body!["url"]!.ToString(); store.Touch(); }
            return Results.Json(new { status = 0, status_message = "ok", event_types = new[] { "delivered", "seen", "failed", "subscribed", "unsubscribed", "conversation_started" } });
        });
        v.MapPost("/get_account_info", (HttpRequest r, SandboxOptions o, SandboxStore store) =>
        {
            if (!Same(r.Headers["X-Viber-Auth-Token"].FirstOrDefault(), o.Notify.ViberToken)) return Results.Json(new { status = 2, status_message = "invalidAuthToken" });
            lock (store.Gate)
                return Results.Json(new
                {
                    status = 0, status_message = "ok", id = "pa:sandbox", name = o.Notify.ViberBotName, uri = "medlinklab", webhook = store.State.ViberWebhookUrl,
                    subscribers_count = store.State.BotChats.Values.Count(c => c.Channel == Viber && c.Subscribed)
                });
        });

        // ---- Telegram Bot API ----
        app.MapMethods("/notify/telegram/bot{token}/{method}", new[] { "GET", "POST" }, async (string token, string method, HttpRequest r, SandboxOptions o, SandboxStore store, ScenarioEngine engine) =>
        {
            if (!Same(token, o.Notify.TelegramToken)) return Tg(401, "Unauthorized");
            var body = await TelegramArgsAsync(r);
            switch (method)
            {
                case "getMe":
                    return Results.Json(new { ok = true, result = new { id = BotId(token), is_bot = true, first_name = "MedLink Лабораторія", username = o.Notify.TelegramBotName } });
                case "setWebhook":
                    lock (store.Gate)
                    {
                        store.State.TelegramWebhookUrl = string.IsNullOrWhiteSpace(body["url"]?.ToString()) ? null : body["url"]!.ToString();
                        TelegramSecret = string.IsNullOrWhiteSpace(body["secret_token"]?.ToString()) ? null : body["secret_token"]!.ToString();
                        store.Touch();
                    }
                    return Results.Json(new { ok = true, result = true, description = "Webhook was set" });
                case "deleteWebhook":
                    lock (store.Gate) { store.State.TelegramWebhookUrl = null; TelegramSecret = null; store.Touch(); }
                    return Results.Json(new { ok = true, result = true, description = "Webhook was deleted" });
                case "getWebhookInfo":
                    lock (store.Gate) return Results.Json(new { ok = true, result = new { url = store.State.TelegramWebhookUrl ?? "", has_custom_certificate = false, pending_update_count = 0 } });
                case "sendMessage":
                {
                    var chatId = body["chat_id"]?.ToString();
                    var text = body["text"]?.ToString();
                    if (string.IsNullOrWhiteSpace(chatId)) return Tg(400, "Bad Request: chat_id is empty");
                    if (string.IsNullOrWhiteSpace(text)) return Tg(400, "Bad Request: message text is empty");
                    if (r.HttpContext.Items[ScenarioEngine.ItemKey] is ScenarioDecision { Outcome: ScenarioOutcomes.Reject } rej) return Tg(403, rej.Message ?? "Forbidden: bot was blocked by the user");
                    lock (store.Gate)
                    {
                        if (!store.State.BotChats.TryGetValue(BotChat.Key(Telegram, chatId), out var chat)) return Tg(400, "Bad Request: chat not found");
                        if (!chat.Subscribed) return Tg(403, "Forbidden: bot was blocked by the user");
                        var m = Out(store, engine, o, Telegram, "telegram-bot", chatId, o.Notify.TelegramBotName, text, null);
                        store.Touch();
                        return Results.Json(new
                        {
                            ok = true,
                            result = new
                            {
                                message_id = long.Parse(m.Id), date = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), text,
                                from = new { id = BotId(token), is_bot = true, first_name = "MedLink Лабораторія", username = o.Notify.TelegramBotName },
                                chat = new { id = long.TryParse(chatId, out var cid) ? cid : 0, type = "private", first_name = chat.Name }
                            }
                        });
                    }
                }
                default:
                    return Tg(404, "Not Found: method not found");
            }
        });
    }

    /// <summary>Секрет вебхука, переданий ЛІС у setWebhook (лише в пам'яті процесу, не у файлі стану).</summary>
    public static string? TelegramSecret { get; set; }

    /// <summary>Вихідне повідомлення: приймається одразу, доставляється за DeliverySeconds (або за сценарієм операції «delivery»).</summary>
    private static PhoneMessage Out(SandboxStore store, ScenarioEngine engine, SandboxOptions o, string channel, string provider, string to, string? sender, string text, string? undelivered)
    {
        var d = engine.Resolve("notify", "delivery");
        var now = DateTime.UtcNow;
        var failed = undelivered ?? (d.Outcome is ScenarioOutcomes.Reject or ScenarioOutcomes.Error or ScenarioOutcomes.Down ? d.Message ?? "Не доставлено: абонент недоступний" : null);
        store.State.Counter++;
        var m = new PhoneMessage
        {
            Id = provider == "turbosms" ? Guid.NewGuid().ToString() : (5_000_000_000L + store.State.Counter).ToString(),
            Channel = channel, Provider = provider, Direction = "OUT", To = to, Sender = sender, Text = text, CreatedAt = now,
            Hold = d.Manual || d.Outcome == ScenarioOutcomes.Timeout, Scenario = d.Label,
            Outcome = failed == null ? "DELIVERED" : "UNDELIVERED", Error = failed
        };
        m.DeliverAt = m.Hold ? null : now.AddSeconds(Math.Max(0, o.Notify.DeliverySeconds)).AddMilliseconds(d.DelayMs);
        Add(store.State, m);
        return m;
    }

    public static void Add(SandboxState s, PhoneMessage m)
    {
        s.PhoneMessages.Add(m);
        if (s.PhoneMessages.Count > Keep) s.PhoneMessages.RemoveRange(0, s.PhoneMessages.Count - Keep);
    }

    /// <summary>Доставка: ACCEPTED → DELIVERED | UNDELIVERED у визначений час.</summary>
    public static void Tick(SandboxStore store)
    {
        var now = DateTime.UtcNow;
        lock (store.Gate)
            foreach (var m in store.State.PhoneMessages.Where(x => x.Status == "ACCEPTED" && x.DeliverAt <= now))
            {
                Deliver(m, m.Outcome == "DELIVERED");
                store.Touch();
            }
    }

    public static void Deliver(PhoneMessage m, bool ok)
    {
        m.Status = ok ? "DELIVERED" : "UNDELIVERED"; m.DeliveredAt = DateTime.UtcNow; m.DeliverAt = null; m.Hold = false;
        if (ok) m.Error = null; else m.Error ??= "Не доставлено оператором зв'язку";
    }

    // ---- дії пацієнта → вебхуки ЛІС ----

    /// <summary>Код прив'язки з посилання кабінету (t.me/…?start=КОД, viber://pa?…&amp;context=КОД) або сам код.</summary>
    public static string LinkCode(string? input)
    {
        var s = (input ?? "").Trim();
        foreach (var key in new[] { "start=", "context=" })
        {
            var i = s.IndexOf(key, StringComparison.OrdinalIgnoreCase);
            if (i >= 0) { s = s[(i + key.Length)..]; var amp = s.IndexOf('&'); if (amp >= 0) s = s[..amp]; return Uri.UnescapeDataString(s).Trim(); }
        }
        if (s.StartsWith("/start", StringComparison.OrdinalIgnoreCase)) s = s[6..].Trim();
        return s;
    }

    public static string NewChatId(string channel) => channel == Telegram
        ? RandomNumberGenerator.GetInt32(100_000_000, 999_999_999).ToString()
        : Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+', '-').Replace('/', '_') + "==";

    private static string? LisBase(SandboxOptions o) =>
        !string.IsNullOrWhiteSpace(o.Notify.LisBaseUrl) ? o.Notify.LisBaseUrl.TrimEnd('/') : !string.IsNullOrWhiteSpace(o.Mis.LisBaseUrl) ? o.Mis.LisBaseUrl.TrimEnd('/') : null;

    /// <summary>Пацієнт написав боту Telegram (у т.ч. /start КОД чи /stop): оновлення надсилається у вебхук ЛІС.</summary>
    public static async Task<string> TelegramUpdateAsync(IServiceProvider sp, BotChat chat, string text, CancellationToken ct)
    {
        var o = sp.GetRequiredService<SandboxOptions>();
        var store = sp.GetRequiredService<SandboxStore>();
        string? url;
        lock (store.Gate) url = store.State.TelegramWebhookUrl;
        url ??= LisBase(o) is { } b ? b + "/api/v1/lab/notify/telegram/webhook" : null;
        if (url == null) return "Адресу ЛІС не налаштовано (Sandbox:Notify:LisBaseUrl)";
        var secret = TelegramSecret ?? o.Notify.TelegramWebhookSecret;
        long updateId;
        lock (store.Gate) { store.State.Counter++; updateId = 700_000_000 + store.State.Counter; }
        var update = new
        {
            update_id = updateId,
            message = new
            {
                message_id = updateId % 1_000_000, date = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), text,
                from = new { id = long.Parse(chat.Id), is_bot = false, first_name = chat.Name, language_code = "uk" },
                chat = new { id = long.Parse(chat.Id), type = "private", first_name = chat.Name }
            }
        };
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(JsonSerializer.Serialize(update), Encoding.UTF8, "application/json") }.Tag("notify", "telegram.webhook", "operator");
        if (!string.IsNullOrEmpty(secret)) req.Headers.TryAddWithoutValidation("X-Telegram-Bot-Api-Secret-Token", secret);
        return await PostAsync(sp, req, ct);
    }

    /// <summary>Подія Viber (conversation_started, message, unsubscribed) у вебхук ЛІС з підписом X-Viber-Content-Signature.</summary>
    public static async Task<string> ViberEventAsync(IServiceProvider sp, BotChat chat, string ev, string? text, CancellationToken ct)
    {
        var o = sp.GetRequiredService<SandboxOptions>();
        var store = sp.GetRequiredService<SandboxStore>();
        if (string.IsNullOrWhiteSpace(o.Notify.ViberToken)) return "Токен Viber-бота не задано (Sandbox:Notify:ViberToken) — вебхук не можна підписати";
        string? url;
        lock (store.Gate) url = store.State.ViberWebhookUrl;
        url ??= LisBase(o) is { } b ? b + "/api/v1/lab/notify/viber/webhook" : null;
        if (url == null) return "Адресу ЛІС не налаштовано (Sandbox:Notify:LisBaseUrl)";
        var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var user = new JsonObject { ["id"] = chat.Id, ["name"] = chat.Name, ["language"] = "uk", ["country"] = "UA", ["api_version"] = 10 };
        var e = ev switch
        {
            "conversation_started" => new JsonObject { ["event"] = ev, ["timestamp"] = ts, ["message_token"] = ts, ["type"] = "open", ["context"] = text, ["user"] = user, ["subscribed"] = false },
            "message" => new JsonObject { ["event"] = ev, ["timestamp"] = ts, ["message_token"] = ts, ["sender"] = user, ["message"] = new JsonObject { ["type"] = "text", ["text"] = text } },
            _ => new JsonObject { ["event"] = ev, ["timestamp"] = ts, ["user_id"] = chat.Id }
        };
        var body = e.ToJsonString();
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") }.Tag("notify", "viber.webhook", "operator");
        req.Headers.TryAddWithoutValidation("X-Viber-Content-Signature", ViberSignature(o.Notify.ViberToken, body));
        return await PostAsync(sp, req, ct, reply =>
        {
            // відповідь на conversation_started — привітання бота, яке Viber показує пацієнту
            if (reply?["text"]?.ToString() is { Length: > 0 } welcome)
                lock (store.Gate)
                {
                    store.State.Counter++;
                    Add(store.State, new PhoneMessage
                    {
                        Id = (5_000_000_000L + store.State.Counter).ToString(), Channel = Viber, Provider = "viber-bot", Direction = "OUT", To = chat.Id, Sender = reply["sender"]?["name"]?.ToString(),
                        Text = welcome, Status = "DELIVERED", CreatedAt = DateTime.UtcNow, DeliveredAt = DateTime.UtcNow
                    });
                    store.Touch();
                }
        });
    }

    private static async Task<string> PostAsync(IServiceProvider sp, HttpRequestMessage req, CancellationToken ct, Action<JsonNode?>? onReply = null)
    {
        try
        {
            using var resp = await sp.GetRequiredService<IHttpClientFactory>().CreateClient(Outbound.ClientName).SendAsync(req, ct);
            var text = await resp.Content.ReadAsStringAsync(ct);
            if (resp.IsSuccessStatusCode && onReply != null && !string.IsNullOrWhiteSpace(text))
                try { onReply(JsonNode.Parse(text)); } catch (JsonException) { }
            return resp.IsSuccessStatusCode ? $"ЛІС прийняла ({(int)resp.StatusCode})" : $"ЛІС відповіла {(int)resp.StatusCode}";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return "ЛІС недоступна: " + ex.Message; }
    }

    /// <summary>Вхідне повідомлення пацієнта в стрічці «телефону».</summary>
    public static void Incoming(SandboxStore store, BotChat chat, string text, string? webhook)
    {
        lock (store.Gate)
        {
            store.State.Counter++;
            Add(store.State, new PhoneMessage
            {
                Id = (5_000_000_000L + store.State.Counter).ToString(), Channel = chat.Channel, Provider = chat.Channel == Telegram ? "telegram-bot" : "viber-bot", Direction = "IN",
                To = chat.Id, Sender = chat.Name, Text = text, Status = "RECEIVED", CreatedAt = DateTime.UtcNow, Error = webhook
            });
            chat.LastWebhook = webhook;
            store.Touch();
        }
    }

    public static string ViberSignature(string token, string body)
    {
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
    }

    private static long BotId(string token) => long.TryParse(token.Split(':')[0], out var id) ? id : 7_000_000_001;

    /// <summary>Параметри методу Telegram: JSON, форма або рядок запиту (як приймає Bot API).</summary>
    private static async Task<JsonObject> TelegramArgsAsync(HttpRequest r)
    {
        var o = new JsonObject();
        foreach (var (k, v) in r.Query) o[k] = v.ToString();
        if (r.HasFormContentType) foreach (var (k, v) in await r.ReadFormAsync()) o[k] = v.ToString();
        else if (r.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true && await PayModule.ReadJsonAsync(r) is JsonObject j)
            foreach (var (k, v) in j.ToList()) { j.Remove(k); o[k] = v; }
        return o;
    }

    private static bool Bearer(HttpRequest r, string? expected)
    {
        var auth = r.Headers.Authorization.FirstOrDefault();
        return auth != null && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && Same(auth[7..].Trim(), expected);
    }

    /// <summary>Ключ збігається з налаштованим (порожнє налаштування — будь-який непорожній ключ).</summary>
    private static bool Same(string? got, string? expected) =>
        !string.IsNullOrWhiteSpace(got) && (string.IsNullOrEmpty(expected) || PayModule.FixedEquals(got, expected));

    /// <summary>Відповідь TurboSMS без результатів (помилка запиту). TurboSMS повертає такі коди з HTTP 200; 401 — лише для токена.</summary>
    private static IResult Turbo(int code, string responseStatus, int http = 200) =>
        Results.Json(new { response_code = code, response_status = responseStatus, response_result = (object?)null }, statusCode: http);

    private static IResult Tg(int code, string description) => Results.Json(new { ok = false, error_code = code, description }, statusCode: code);

    /// <summary>Помилка у форматі, який розбирають усі три клієнти ЛІС (HTTP-статус визначає тимчасовість).</summary>
    public static IResult Error(int status, string code, string message) =>
        Results.Json(new { ok = false, error_code = status, description = message, response_code = status, response_status = code, status, status_message = message }, statusCode: status);
}
