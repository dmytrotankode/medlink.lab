using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MedLink.ExternalSandbox.Modules;

/// <summary>
/// МІС (/mis): приймач подій ЛІС→МІС (вебхук MisDelivery: X-MedLink-Signature = sha256=HMAC(secret, "timestamp.body"))
/// і відправник направлень МІС→ЛІС через вхідний API ЛІС POST api/v1/lab/mis/referrals.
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
            JsonNode? json = null;
            if (error == null) { try { json = JsonNode.Parse(body); } catch (JsonException) { error = "Тіло не є JSON"; } }
            var rec = new MisEventRec
            {
                EventId = eventId, Event = json?["event"]?.ToString() ?? r.Headers["X-MedLink-Event"].FirstOrDefault() ?? "", OrderId = json?["orderId"]?.ToString(),
                MisReferralId = json?["misReferralId"]?.ToString(), SignatureValid = error == null, Error = error, At = DateTime.UtcNow
            };
            lock (store.Gate)
            {
                rec.Duplicate = error == null && store.State.MisEvents.Any(e => e.EventId == eventId && e.SignatureValid);
                store.State.MisEvents.Add(rec);
                if (store.State.MisEvents.Count > 2000) store.State.MisEvents.RemoveRange(0, store.State.MisEvents.Count - 2000);
            }
            store.Touch();
            return error == null ? Results.Json(new { received = true, duplicate = rec.Duplicate }) : Results.Json(new { error }, statusCode: (int)HttpStatusCode.Unauthorized);
        });

        app.MapGet("/mis/events", (SandboxStore store, int? take) =>
        {
            lock (store.Gate) return Results.Json(store.State.MisEvents.AsEnumerable().Reverse().Take(take ?? 100).ToList());
        });

        // Тіло (необов'язкове) — що саме «призначив лікар у МІС»: пацієнт, пріоритет, відділення, послуги; без тіла береться шаблон.
        // Authorization запиту (якщо є) передається в ЛІС замість токена з конфігурації: пульт показу ЛІС надсилає направлення
        // від імені користувача, що натиснув подію, і пісочниці не потрібен власний токен (на стенді він живе 12 год і один на користувача).
        // Заголовок нікуди не записується: журнал обміну зберігає лише тіла запитів і відповідей, запис відправки (MisSentRec) — без токена.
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

/// <summary>Направлення, яке «призначив лікар у МІС» (поля як у POST api/v1/lab/mis/referrals); незадані поля беруться з шаблону й типових значень.</summary>
public sealed class MisSendRequest
{
    public int? Template { get; set; }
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
}

/// <summary>Відправник направлень МІС у ЛІС: обирає пацієнта (з конфігурації або з ЛІС), шаблон послуг і створює направлення.</summary>
public sealed class MisReferralSender
{
    private readonly SandboxOptions _o;
    private readonly SandboxStore _store;
    private readonly IHttpClientFactory _http;
    private int _next;

    public MisReferralSender(SandboxOptions o, SandboxStore store, IHttpClientFactory http) { _o = o; _store = store; _http = http; }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public bool Configured => !string.IsNullOrWhiteSpace(_o.Mis.LisBaseUrl);

    /// <summary>Запит до ЛІС. Переданий Authorization (від користувача, що ініціював відправку) має перевагу над токеном з конфігурації.</summary>
    private HttpRequestMessage Request(HttpMethod method, string path, string? authorization, object? body = null)
    {
        var m = new HttpRequestMessage(method, _o.Mis.LisBaseUrl!.TrimEnd('/') + "/" + path.TrimStart('/')).Tag("mis");
        if (!string.IsNullOrWhiteSpace(authorization)) m.Headers.TryAddWithoutValidation("Authorization", authorization);
        else if (!string.IsNullOrWhiteSpace(_o.Mis.LisAccessToken)) m.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _o.Mis.LisAccessToken);
        foreach (var (k, v) in _o.Mis.LisHeaders) m.Headers.TryAddWithoutValidation(k, v);
        if (body != null) m.Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");
        return m;
    }

    /// <summary>Відмова ЛІС зрозумілими словами: доступ (401/403) окремо від помилок даних.</summary>
    private static string Rejected(int status, string text, string what)
    {
        string? detail = null;
        try { var n = JsonNode.Parse(text); detail = n?["detail"]?.ToString() ?? n?["title"]?.ToString(); } catch (JsonException) { }
        if (status is 401 or 403)
            return $"ЛІС не прийняла доступ МІС ({status}) під час «{what}»: потрібен дійсний токен користувача ЛІС "
                   + "(подія з пульта показу передає токен автоматично; для кнопок пісочниці задайте Sandbox:Mis:LisAccessToken)";
        return $"ЛІС відхилила «{what}» ({status})" + (string.IsNullOrWhiteSpace(detail) ? "" : ": " + detail);
    }

    private async Task<(string? Id, string? Error, string? Failure)> PatientAsync(HttpClient c, string? authorization, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(_o.Mis.PatientId)) return (_o.Mis.PatientId, null, null);
        using var resp = await c.SendAsync(Request(HttpMethod.Get, "api/v1/lab/patients?pageSize=20", authorization), ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) return (null, Rejected((int)resp.StatusCode, text, "пошук пацієнта"), MisSendFailures.LisRejected);
        var node = JsonNode.Parse(text);
        var list = (node as JsonArray) ?? (node?["items"] as JsonArray);
        var ids = list?.Select(p => p?["id"]?.ToString()).Where(x => !string.IsNullOrEmpty(x)).ToList() ?? new List<string?>();
        return ids.Count == 0 ? (null, "У ЛІС немає жодного пацієнта для направлення", MisSendFailures.Config) : (ids[Random.Shared.Next(ids.Count)], null, null);
    }

    public async Task<MisSentRec> SendAsync(int? templateIndex, CancellationToken ct, MisSendRequest? req = null, string? authorization = null)
    {
        var templates = _o.Mis.Templates;
        var t = templates.Count == 0 ? new MisReferralTemplate { Name = "—" } : templates[Math.Abs(templateIndex ?? Interlocked.Increment(ref _next)) % templates.Count];
        var items = req?.Items is { Count: > 0 } own ? own : t.Items;
        var now = DateTime.UtcNow;
        var rec = new MisSentRec
        {
            MisReferralId = Guid.NewGuid().ToString(), Number = string.IsNullOrWhiteSpace(req?.ReferralNumber) ? $"МІС-{now:yyMMdd}-{Random.Shared.Next(1000, 9999)}" : req!.ReferralNumber!.Trim(),
            Template = req?.Items is { Count: > 0 } ? (req.ClinicalNotes ?? "Направлення з пульта показу") : t.Name, At = now
        };
        if (!Configured) { rec.Error = "Адресу ЛІС не налаштовано (Sandbox:Mis:LisBaseUrl)"; rec.Failure = MisSendFailures.Config; }
        else if (items.Count == 0) { rec.Error = "Направлення без послуг: шаблон порожній"; rec.Failure = MisSendFailures.Config; }
        else
        {
            try
            {
                var c = _http.CreateClient(Outbound.ClientName);
                var (patient, patientError, patientFailure) = string.IsNullOrWhiteSpace(req?.PatientId) ? await PatientAsync(c, authorization, ct) : (req!.PatientId, null, null);
                rec.PatientId = patient;
                if (patient == null) { rec.Error = patientError; rec.Failure = patientFailure; }
                else
                {
                    var inpatient = string.Equals(req?.Context, "INPATIENT", StringComparison.OrdinalIgnoreCase);
                    var body = new
                    {
                        misReferralId = rec.MisReferralId, referralNumber = rec.Number, context = inpatient ? "INPATIENT" : req?.Context ?? "AMBULATORY",
                        source = req?.Source ?? (inpatient ? "INPATIENT" : "POLYCLINIC"), patientId = patient,
                        department = req?.Department ?? "Амбулаторне відділення", ward = req?.Ward, bed = req?.Bed, doctorName = req?.DoctorName ?? "Лікар МІС (емулятор)",
                        priority = req?.Priority ?? "ROUTINE", clinicalNotes = req?.ClinicalNotes ?? t.Name, receivedAt = now,
                        items = items.Select(i => new { interventionCode = i.InterventionCode, indicators = i.Indicators })
                    };
                    using var resp = await c.SendAsync(Request(HttpMethod.Post, "api/v1/lab/mis/referrals", authorization, body), ct);
                    rec.Status = (int)resp.StatusCode;
                    var text = await resp.Content.ReadAsStringAsync(ct);
                    if (resp.IsSuccessStatusCode)
                    {
                        var node = JsonNode.Parse(text);
                        rec.OrderId = node?["orderId"]?.ToString();
                        rec.OrderNumber = node?["orderNumber"]?.ToString() ?? node?["number"]?.ToString() ?? node?["order"]?["orderNumber"]?.ToString();
                    }
                    else { rec.Error = Rejected(rec.Status.Value, text, "прийом направлення"); rec.Failure = MisSendFailures.LisRejected; }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                rec.Error = "ЛІС недоступна або відповіла не за контрактом: " + ex.Message; rec.Failure = MisSendFailures.LisUnavailable;
            }
        }
        lock (_store.Gate)
        {
            _store.State.MisSent.Add(rec);
            if (_store.State.MisSent.Count > 500) _store.State.MisSent.RemoveRange(0, _store.State.MisSent.Count - 500);
        }
        _store.Touch();
        return rec;
    }
}
