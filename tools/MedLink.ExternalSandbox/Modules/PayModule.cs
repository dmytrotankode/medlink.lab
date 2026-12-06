using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MedLink.ExternalSandbox.Modules;

/// <summary>
/// Еквайринг і POS-термінал (/pay). API у стилі інтернет-еквайрингу банку: створити платіж (на терміналі або за посиланням),
/// статус, повернення, callback у систему-мерчанта з підписом HMAC-SHA256. Сума з копійками .13 відхиляється (код 59).
/// </summary>
public static class PayModule
{
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/pay/api/v1");

        g.MapGet("/terminals", (SandboxOptions o, SandboxStore store, HttpRequest r) =>
        {
            if (Authorized(o, r) is { } denied) return denied;
            lock (store.Gate)
                return Results.Json(new { terminals = o.Pay.Terminals.Select(t => new { terminalId = t, status = TerminalState(store.State, t), model = "Ingenico Move/5000" }).ToList() });
        });

        g.MapPost("/payments", async (SandboxOptions o, SandboxStore store, ScenarioEngine engine, HttpRequest r) =>
        {
            if (Authorized(o, r) is { } denied) return denied;
            var body = await ReadJsonAsync(r);
            var amount = body?["amount"]?.GetValue<long>() ?? 0;
            if (amount <= 0) return Error(HttpStatusCode.BadRequest, "invalid_amount", "Сума платежу (amount, у копійках) має бути більшою за 0");
            var terminal = body?["terminalId"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(terminal) && !o.Pay.Terminals.Contains(terminal)) return Error(HttpStatusCode.NotFound, "terminal_not_found", $"Термінал {terminal} не підключено до мерчанта");
            if (!string.IsNullOrEmpty(terminal) && amount % 100 == 99) return Error(HttpStatusCode.Conflict, "terminal_busy", $"Термінал {terminal} зайнятий іншою операцією");
            if (!string.IsNullOrEmpty(terminal))
            {
                string state;
                lock (store.Gate) state = TerminalState(store.State, terminal);
                if (state == "offline") return Error(HttpStatusCode.ServiceUnavailable, "terminal_offline", $"Термінал {terminal} не на зв'язку з банком");
                if (state == "busy") return Error(HttpStatusCode.Conflict, "terminal_busy", $"Термінал {terminal} зайнятий іншою операцією");
            }
            if (r.HttpContext.Items[ScenarioEngine.ItemKey] is ScenarioDecision { Outcome: ScenarioOutcomes.Reject } rej)
                return Error((HttpStatusCode)(rej.Http ?? 422), "payment_rejected", rej.Message ?? "Банк відхилив створення платежу");
            var now = DateTime.UtcNow;
            var p = new PaymentRec
            {
                Id = "pay_" + Guid.NewGuid().ToString("N")[..20], AmountKop = amount, Ccy = body?["ccy"]?.GetValue<int>() ?? 980,
                Reference = body?["reference"]?.GetValue<string>(), Destination = body?["destination"]?.GetValue<string>(), TerminalId = string.IsNullOrEmpty(terminal) ? null : terminal,
                WebhookUrl = body?["webHookUrl"]?.GetValue<string>(), CreatedAt = now, ModifiedAt = now
            };
            if (p.TerminalId != null)
            {
                var d = engine.Resolve("pay", "terminal");
                p.Scenario = PendingScenario.Of(d);
                p.Status = "processing";
                p.ApproveAt = p.Scenario?.Hold == true ? null : now.AddSeconds(Math.Max(0, o.Pay.TerminalApproveSeconds)).AddMilliseconds(d.DelayMs);
            }
            lock (store.Gate)
            {
                if (p.Reference != null && store.State.Payments.Values.FirstOrDefault(x => x.Reference == p.Reference && x.Status is "processing" or "created") is { } busy && busy.TerminalId == p.TerminalId)
                    return Error(HttpStatusCode.Conflict, "duplicate_reference", $"Платіж із reference {p.Reference} уже очікує оплати ({busy.Id})");
                if (p.TerminalId != null && store.State.Payments.Values.Any(x => x.TerminalId == p.TerminalId && x.Status == "processing"))
                    return Error(HttpStatusCode.Conflict, "terminal_busy", $"Термінал {p.TerminalId} зайнятий іншою операцією");
                store.State.Payments[p.Id] = p;
            }
            store.Touch();
            var page = $"{r.Scheme}://{r.Host}{r.PathBase}/pay/checkout/{p.Id}";
            return Results.Json(new { paymentId = p.Id, status = p.Status, pageUrl = p.TerminalId == null ? page : null, terminalId = p.TerminalId });
        });

        g.MapGet("/payments/{id}", (string id, SandboxOptions o, SandboxStore store, HttpRequest r) =>
        {
            if (Authorized(o, r) is { } denied) return denied;
            lock (store.Gate)
                return store.State.Payments.TryGetValue(id, out var p) ? Results.Json(Dto(p)) : Error(HttpStatusCode.NotFound, "not_found", "Платіж не знайдено");
        });

        g.MapPost("/payments/{id}/cancel", async (string id, SandboxOptions o, SandboxStore store, HttpRequest r) =>
        {
            if (Authorized(o, r) is { } denied) return denied;
            var body = await ReadJsonAsync(r);
            lock (store.Gate)
            {
                if (!store.State.Payments.TryGetValue(id, out var p)) return Error(HttpStatusCode.NotFound, "not_found", "Платіж не знайдено");
                if (p.Status == "processing" || p.Status == "created")
                {
                    p.Status = "failure"; p.FailureReason = "Операцію скасовано касиром"; p.ErrCode = "CANCELLED"; p.ModifiedAt = DateTime.UtcNow;
                }
                else
                {
                    if (p.Status != "success") return Error(HttpStatusCode.Conflict, "invalid_state", $"Повернення неможливе: платіж у стані {p.Status}");
                    var amount = body?["amount"]?.GetValue<long>() ?? p.AmountKop - p.RefundedKop;
                    if (amount <= 0 || amount > p.AmountKop - p.RefundedKop) return Error(HttpStatusCode.BadRequest, "invalid_amount", "Сума повернення перевищує залишок платежу");
                    if (r.HttpContext.Items[ScenarioEngine.ItemKey] is ScenarioDecision { Outcome: ScenarioOutcomes.Reject } rej)
                        return Error((HttpStatusCode)(rej.Http ?? 422), "refund_rejected", rej.Message ?? "Банк відхилив повернення коштів");
                    if (p.AmountKop % 100 == 77) return Error((HttpStatusCode)422, "refund_rejected", "Банк-емітент відхилив повернення: картку закрито (код 57)");
                    p.RefundedKop += amount; p.ModifiedAt = DateTime.UtcNow;
                    if (p.RefundedKop == p.AmountKop) p.Status = "reversed";
                }
                store.Touch();
                return Results.Json(Dto(p));
            }
        });

        // Сторінка оплати за посиланням (платіж без термінала).
        app.MapGet("/pay/checkout/{id}", (string id, SandboxStore store) =>
        {
            PaymentRec? p;
            lock (store.Gate) store.State.Payments.TryGetValue(id, out p);
            if (p == null) return Results.NotFound();
            var html = $"<!doctype html><html lang=uk><meta charset=utf-8><title>Оплата</title><body style=\"font-family:sans-serif;max-width:420px;margin:40px auto\">" +
                       $"<h2>Оплата {p.AmountKop / 100m:0.00} грн</h2><p>{WebUtility.HtmlEncode(p.Destination ?? p.Reference ?? "")}</p><p>Стан: {p.Status}</p>" +
                       (p.Status == "created" ? $"<form method=post><button style=\"padding:10px 24px\">Сплатити карткою 4441 11** **** 1111</button></form>" : "") + "</body></html>";
            return Results.Content(html, "text/html; charset=utf-8");
        });
        app.MapPost("/pay/checkout/{id}", (string id, SandboxStore store, HttpRequest r) =>
        {
            lock (store.Gate)
            {
                if (!store.State.Payments.TryGetValue(id, out var p)) return Results.NotFound();
                if (p.Status == "created") { p.Status = "processing"; p.ApproveAt = DateTime.UtcNow.AddSeconds(1); p.ModifiedAt = DateTime.UtcNow; store.Touch(); }
            }
            return Results.Redirect($"{r.PathBase}/pay/checkout/{id}");
        });
    }

    public static object Dto(PaymentRec p) => new
    {
        paymentId = p.Id, status = p.Status, amount = p.AmountKop, ccy = p.Ccy, reference = p.Reference, destination = p.Destination, terminalId = p.TerminalId,
        approvalCode = p.AuthCode, rrn = p.Rrn, maskedPan = p.MaskedPan, failureReason = p.FailureReason, errCode = p.ErrCode,
        refundedAmount = p.RefundedKop, createdDate = p.CreatedAt.ToString("o"), modifiedDate = p.ModifiedAt.ToString("o")
    };

    /// <summary>Рішення термінала: схвалення (з авторизацією) або відмова з кодом.</summary>
    public static void Decide(PaymentRec p, bool approve, string? errCode = null, string? reason = null)
    {
        var now = DateTime.UtcNow;
        p.ModifiedAt = now; p.ApproveAt = null;
        if (!approve) { p.Status = "failure"; p.ErrCode = errCode ?? "05"; p.FailureReason = reason ?? "Відмова банку-емітента"; return; }
        p.Status = "success";
        p.AuthCode = RandomNumberGenerator.GetInt32(100000, 999999).ToString();
        p.Rrn = now.ToString("yyMMdd") + RandomNumberGenerator.GetInt32(100000, 999999);
        p.MaskedPan = "444111******" + RandomNumberGenerator.GetInt32(1000, 9999);
    }

    /// <summary>Термінал: картку приклали — схвалення або відмова (за сценарієм чи сумою); потім callback мерчанту (за сценарієм callback).</summary>
    public static async Task TickAsync(SandboxStore store, SandboxOptions o, IHttpClientFactory http, SandboxJournal journal, ScenarioEngine engine, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        List<PaymentRec> notify;
        lock (store.Gate)
        {
            if (o.Pay.TerminalTimeoutSeconds > 0)
                foreach (var p in store.State.Payments.Values.Where(p => p.Status == "processing" && p.TerminalId != null && p.ApproveAt == null && p.CreatedAt.AddSeconds(o.Pay.TerminalTimeoutSeconds) <= now))
                {
                    Decide(p, false, "TO", "Час очікування картки на терміналі вичерпано");
                    store.Touch();
                }
            foreach (var p in store.State.Payments.Values.Where(p => p.Status == "processing" && p.ApproveAt <= now))
            {
                switch (p.Scenario?.Outcome)
                {
                    case ScenarioOutcomes.Reject: Decide(p, false, "59", p.Scenario.Message ?? "Відмова банку-емітента: підозра на шахрайство"); break;
                    case ScenarioOutcomes.Error or ScenarioOutcomes.Down: Decide(p, false, "96", p.Scenario.Message ?? "Системна помилка процесингу банку"); break;
                    default:
                        if (p.AmountKop % 100 == 13) Decide(p, false, "59", "Відмова банку-емітента: підозра на шахрайство");
                        else Decide(p, true);
                        break;
                }
                store.Touch();
            }
            notify = store.State.Payments.Values.Where(p => p.WebhookUrl != null && p.Status != "created" && p.Status != "processing" && (p.NotifiedStatus != p.Status || p.CallbackRequests > 0)).ToList();
        }
        foreach (var p in notify)
        {
            int copies;
            lock (store.Gate) { copies = p.CallbackRequests; p.CallbackRequests = 0; }
            var byOperator = copies > 0;
            var d = byOperator ? ScenarioDecision.Default : engine.Resolve("pay", "callback");
            if (!byOperator && d.Outcome is ScenarioOutcomes.Reject or ScenarioOutcomes.Error or ScenarioOutcomes.Down or ScenarioOutcomes.Timeout)
            {
                lock (store.Gate) { p.NotifiedStatus = p.Status; p.CallbackNote = "не доставлено за сценарієм"; store.Touch(); }
                journal.Add(new JournalEntry { Direction = "NOTE", Module = "pay", Operation = "callback", Note = $"Callback {p.Id} ({p.Status}) не доставлено за сценарієм", Scenario = d.Label, CorrelationId = p.Reference, Source = "worker" });
                continue;
            }
            if (d.DelayMs > 0) await Task.Delay(Math.Min(d.DelayMs, 30_000), ct);
            if (!byOperator) copies = d.Outcome == ScenarioOutcomes.Partial ? 2 : 1;
            for (var copy = 0; copy < copies; copy++)
            {
                var body = JsonSerializer.Serialize(Dto(p));
                var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
                using var req = new HttpRequestMessage(HttpMethod.Post, p.WebhookUrl) { Content = new StringContent(body, Encoding.UTF8, "application/json") }
                    .Tag("pay", copy == 0 ? "callback" : "callback.duplicate", byOperator ? "operator" : "worker");
                req.Headers.TryAddWithoutValidation("X-Timestamp", ts);
                if (!string.IsNullOrEmpty(o.Pay.CallbackSecret)) req.Headers.TryAddWithoutValidation("X-Signature", Sign(o.Pay.CallbackSecret, ts, body));
                try
                {
                    using var resp = await http.CreateClient(Outbound.ClientName).SendAsync(req, ct);
                    lock (store.Gate)
                    {
                        p.CallbackCount++; p.LastCallbackAt = DateTime.UtcNow; p.CallbackNote = $"HTTP {(int)resp.StatusCode}";
                        if (resp.IsSuccessStatusCode) p.NotifiedStatus = p.Status;
                        store.Touch();
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    lock (store.Gate) { p.NotifiedStatus = p.Status; p.CallbackNote = "не доставлено: " + ex.Message; }
                    journal.Note("pay", $"Callback {p.Id} не доставлено: {ex.Message}");
                }
            }
        }
    }

    /// <summary>Стан термінала, який задає оператор пульту: online | busy | offline.</summary>
    public static string TerminalState(SandboxState s, string terminal) => s.TerminalStates.TryGetValue(terminal, out var st) ? st : "online";

    public static string Sign(string secret, string timestamp, string body)
    {
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return "sha256=" + Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{body}"))).ToLowerInvariant();
    }

    private static IResult? Authorized(SandboxOptions o, HttpRequest r)
    {
        var token = r.Headers["X-Token"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(token) || (!string.IsNullOrEmpty(o.Pay.MerchantToken) && !FixedEquals(token, o.Pay.MerchantToken)))
            return Error(HttpStatusCode.Forbidden, "forbidden", "Невірний токен мерчанта (X-Token)");
        return null;
    }

    public static bool FixedEquals(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    public static IResult Error(HttpStatusCode code, string errCode, string text) => Results.Json(new { errCode, errText = text }, statusCode: (int)code);

    public static async Task<JsonNode?> ReadJsonAsync(HttpRequest r)
    {
        try { return await JsonNode.ParseAsync(r.Body); }
        catch (JsonException) { return null; }
    }
}
