using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MedLink.ExternalSandbox.Modules;

/// <summary>
/// МІС (/mis): приймач подій ЛІС→МІС (вебхук MisDelivery: X-MedLink-Signature = sha256=HMAC(secret, "timestamp.body"), відповідь з номером підтвердження)
/// і керування відправником МІС→ЛІС (направлення, скасування, лист призначень, потік направлень, каталог організації).
/// Збої приймача (недоступний, помилка, без відповіді, відмова) — сценарії операції «events» пульту.
/// </summary>
public static class MisModule
{
    public static void Map(WebApplication app)
    {
        app.MapPost("/mis/events", async (HttpRequest r, SandboxOptions o, SandboxStore store) =>
        {
            using var reader = new StreamReader(r.Body, Encoding.UTF8);
            var body = await reader.ReadToEndAsync();
            var ts = r.Headers["X-MedLink-Timestamp"].FirstOrDefault();
            var sig = r.Headers["X-MedLink-Signature"].FirstOrDefault();
            var eventId = r.Headers["X-MedLink-Event-Id"].FirstOrDefault() ?? "";
            string? error = null;
            if (string.IsNullOrEmpty(o.Mis.WebhookSecret)) error = "Секрет вебхука не налаштовано";
            else if (string.IsNullOrEmpty(ts) || string.IsNullOrEmpty(sig)) error = "Немає підпису";
            else if (!long.TryParse(ts, out var unix) || Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - unix) > o.Mis.TimestampToleranceSeconds) error = "Позначка часу поза допустимим вікном";
            else if (!PayModule.FixedEquals(PayModule.Sign(o.Mis.WebhookSecret, ts, body), sig)) error = "Підпис не збігається";
            JsonObject? json = null;
            if (error == null) { try { json = JsonNode.Parse(body) as JsonObject; if (json == null) error = "Тіло не є JSON-об'єктом"; } catch (JsonException) { error = "Тіло не є JSON"; } }
            var decision = r.HttpContext.Items[ScenarioEngine.ItemKey] as ScenarioDecision;
            var rejected = error == null && decision?.Outcome == ScenarioOutcomes.Reject;
            var partial = error == null && decision?.Outcome == ScenarioOutcomes.Partial;
            var rec = new MisEventRec
            {
                EventId = eventId, Event = json?["event"]?.ToString() ?? r.Headers["X-MedLink-Event"].FirstOrDefault() ?? "", OrderId = json?["orderId"]?.ToString(),
                MisReferralId = json?["misReferralId"]?.ToString(), SignatureValid = error == null, Error = error ?? (rejected ? decision!.Message ?? "МІС відхилила подію (сценарій)" : null),
                At = DateTime.UtcNow, Body = body.Length > 8000 ? body[..8000] : body,
                HttpStatus = error != null ? 401 : rejected ? decision!.Http ?? 422 : partial ? 202 : 200
            };
            lock (store.Gate)
            {
                rec.Duplicate = error == null && store.State.MisEvents.Any(e => e.EventId == eventId && e.SignatureValid && e.HttpStatus is null or (>= 200 and < 300));
                if (error == null && !rejected && !partial)
                    rec.AckId = store.State.MisEvents.LastOrDefault(e => rec.Duplicate && e.EventId == eventId && e.AckId != null)?.AckId ?? "ACK-" + (++store.State.Counter).ToString("D6");
                store.State.MisEvents.Add(rec);
                if (store.State.MisEvents.Count > 2000) store.State.MisEvents.RemoveRange(0, store.State.MisEvents.Count - 2000);
                if (error == null && !rejected) Link(store.State, rec);
            }
            store.Touch();
            if (error != null) return Results.Json(new { error }, statusCode: (int)HttpStatusCode.Unauthorized);
            if (rejected) return Results.Json(new { received = false, error = rec.Error }, statusCode: rec.HttpStatus!.Value);
            if (partial) return Results.Json(new { received = true, queued = true }, statusCode: 202);
            return Results.Json(new { received = true, duplicate = rec.Duplicate, ackId = rec.AckId });
        });

        app.MapGet("/mis/events", (SandboxStore store, int? take) =>
        {
            lock (store.Gate) return Results.Json(store.State.MisEvents.AsEnumerable().Reverse().Take(take ?? 100).ToList());
        });

        // Тіло (необов'язкове) — що саме «призначив лікар у МІС»: пацієнт, пріоритет, відділення, послуги; без тіла — послуги з каталогу організації.
        // Authorization запиту (якщо є) передається в ЛІС замість сервісного акаунта: пульт показу ЛІС надсилає направлення від імені користувача.
        // Заголовок нікуди не записується: журнал зберігає лише тіла, запис відправки (MisSentRec) — без токена.
        app.MapPost("/mis/referrals/send", async (HttpRequest r, MisReferralSender sender, int? template, CancellationToken ct) =>
        {
            MisSendRequest? body = null;
            if (r.ContentLength is > 0 || r.Headers.TransferEncoding.Count > 0)
            {
                try { body = await JsonSerializer.DeserializeAsync<MisSendRequest>(r.Body, MisReferralSender.Json, ct); }
                catch (JsonException) { return Results.Json(new { error = "Тіло запиту не є JSON направлення" }, statusCode: 400); }
            }
            var rec = await sender.SendAsync(template ?? body?.Template, ct, body, r.Headers.Authorization.FirstOrDefault());
            return Results.Json(rec, statusCode: StatusFor(rec));
        });

        app.MapPost("/mis/referrals/{id}/cancel", async (string id, HttpRequest r, MisReferralSender sender, CancellationToken ct) =>
        {
            string? reason = null;
            if (r.ContentLength is > 0) { try { reason = (await JsonNode.ParseAsync(r.Body, cancellationToken: ct) as JsonObject)?["reason"]?.ToString(); } catch (JsonException) { } }
            var rec = await sender.CancelAsync(id, reason, ct, r.Headers.Authorization.FirstOrDefault());
            if (rec == null) return Results.Json(new { error = "Направлення МІС не знайдено" }, statusCode: 404);
            return Results.Json(rec, statusCode: rec.CancelledAt != null ? 200 : rec.CancelStatus == null ? 502 : 409);
        });

        app.MapPost("/mis/prescriptions/send", async (HttpRequest r, MisReferralSender sender, CancellationToken ct) =>
        {
            MisSheetRequest? body = null;
            if (r.ContentLength is > 0 || r.Headers.TransferEncoding.Count > 0)
            {
                try { body = await JsonSerializer.DeserializeAsync<MisSheetRequest>(r.Body, MisReferralSender.Json, ct); }
                catch (JsonException) { return Results.Json(new { error = "Тіло запиту не є JSON листа призначень" }, statusCode: 400); }
            }
            var sheet = await sender.SendSheetAsync(body ?? new MisSheetRequest(), ct, r.Headers.Authorization.FirstOrDefault());
            return Results.Json(sheet, statusCode: sheet.Accepted > 0 ? 200 : 409);
        });

        app.MapPost("/mis/referrals/produce", async (MisReferralSender sender, int? count, string? org, CancellationToken ct) =>
        {
            var list = await sender.ProduceAsync(count ?? 1, "api", ct, org);
            return Results.Json(new { sent = list.Count, accepted = list.Count(x => x.Error == null), referrals = list });
        });

        app.MapGet("/mis/sent", (SandboxStore store, int? take) =>
        {
            lock (store.Gate) return Results.Json(store.State.MisSent.AsEnumerable().Reverse().Take(take ?? 100).ToList());
        });

        app.MapGet("/mis/sheets", (SandboxStore store) =>
        {
            lock (store.Gate) return Results.Json(store.State.MisSheets.AsEnumerable().Reverse().Take(100).ToList());
        });

        app.MapGet("/mis/catalog", async (MisLisClient client, string? org, bool? refresh, CancellationToken ct) =>
        {
            var o = client.Org(org);
            var (items, error) = await client.CatalogAsync(o, null, ct, refresh == true);
            return Results.Json(new { org = o.Code, error, services = items });
        });
    }

    /// <summary>Подія ЛІС → стан направлення МІС: остання подія, коли надійшли результати.</summary>
    private static void Link(SandboxState s, MisEventRec e)
    {
        var sent = s.MisSent.LastOrDefault(m => (e.MisReferralId != null && (m.MisReferralId == e.MisReferralId || m.OccurrenceIds.Contains(e.MisReferralId)))
                                                || (e.OrderId != null && m.OrderId == e.OrderId));
        if (sent == null) return;
        sent.LastEvent = e.Event;
        sent.LastEventAt = e.At;
        if (e.Event.ToUpperInvariant() is "RESULT_READY" or "RESULT_FINAL" or "COMPLETED") sent.ResultsAt ??= e.At;
        if (e.Event.ToUpperInvariant() == "CANCELLED") sent.CancelledAt ??= e.At;
    }

    /// <summary>
    /// Код відповіді на відправку: 200 — ЛІС прийняла; 409 — направлення не прийнято (пісочницю не налаштовано, у ЛІС немає пацієнта,
    /// ЛІС відхилила доступ або дані — причина в полі error, код ЛІС у status); 502 — ЛІС не відповідає.
    /// </summary>
    public static int StatusFor(MisSentRec rec) => rec.Error == null ? 200 : rec.Failure == MisSendFailures.LisUnavailable ? 502 : 409;
}

public static class MisSendFailures
{
    public const string Config = "CONFIG";
    public const string LisRejected = "LIS_REJECTED";
    public const string LisUnavailable = "LIS_UNAVAILABLE";
}

/// <summary>Направлення, яке «призначив лікар у МІС» (поля як у POST api/v1/lab/mis/referrals); незадані поля беруться з каталогу, шаблону й типових значень.</summary>
public sealed class MisSendRequest
{
    public int? Template { get; set; }
    /// <summary>Код організації (Sandbox:Mis:Organizations); типово — перша.</summary>
    public string? Org { get; set; }
    public string? PatientId { get; set; }
    public string? ReferralNumber { get; set; }
    public string? Context { get; set; }
    public string? Source { get; set; }
    public string? Department { get; set; }
    public string? Ward { get; set; }
    public string? Bed { get; set; }
    public string? DoctorName { get; set; }
    public string? Priority { get; set; }
    public string? ClinicalNotes { get; set; }
    public List<MisReferralTemplateItem>? Items { get; set; }
    /// <summary>Коди послуг каталогу організації: показники — типовий набір каталогу.</summary>
    public List<string>? ServiceCodes { get; set; }
    /// <summary>Скільки випадкових послуг каталогу взяти (без Items/ServiceCodes).</summary>
    public int? ServiceCount { get; set; }
    /// <summary>Розклад (планові/повторювані призначення, FR-MIS-028).</summary>
    public MisScheduleRequest? Schedule { get; set; }
    /// <summary>Хто ініціював: operator, auto, stand-console, api.</summary>
    public string? Initiator { get; set; }
    public string? Kind { get; set; }
    public string? SheetId { get; set; }
}
