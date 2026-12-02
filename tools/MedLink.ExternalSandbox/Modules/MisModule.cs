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

        app.MapPost("/mis/referrals/send", async (MisReferralSender sender, int? template, CancellationToken ct) =>
        {
            var rec = await sender.SendAsync(template, ct);
            return Results.Json(rec, statusCode: rec.Error == null ? 200 : 502);
        });
    }
}

/// <summary>Відправник направлень МІС у ЛІС: обирає пацієнта (з конфігурації або з ЛІС), шаблон послуг і створює направлення.</summary>
public sealed class MisReferralSender
{
    private readonly SandboxOptions _o;
    private readonly SandboxStore _store;
    private readonly IHttpClientFactory _http;
    private int _next;

    public MisReferralSender(SandboxOptions o, SandboxStore store, IHttpClientFactory http) { _o = o; _store = store; _http = http; }

    public bool Configured => !string.IsNullOrWhiteSpace(_o.Mis.LisBaseUrl);

    private HttpRequestMessage Request(HttpMethod method, string path, object? body = null)
    {
        var m = new HttpRequestMessage(method, _o.Mis.LisBaseUrl!.TrimEnd('/') + "/" + path.TrimStart('/')).Tag("mis");
        if (!string.IsNullOrWhiteSpace(_o.Mis.LisAccessToken)) m.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _o.Mis.LisAccessToken);
        foreach (var (k, v) in _o.Mis.LisHeaders) m.Headers.TryAddWithoutValidation(k, v);
        if (body != null) m.Content = new StringContent(JsonSerializer.Serialize(body, new JsonSerializerOptions(JsonSerializerDefaults.Web)), Encoding.UTF8, "application/json");
        return m;
    }

    private async Task<string?> PatientAsync(HttpClient c, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(_o.Mis.PatientId)) return _o.Mis.PatientId;
        using var resp = await c.SendAsync(Request(HttpMethod.Get, "api/v1/lab/patients?pageSize=20"), ct);
        if (!resp.IsSuccessStatusCode) return null;
        var node = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct));
        var list = (node as JsonArray) ?? (node?["items"] as JsonArray);
        var ids = list?.Select(p => p?["id"]?.ToString()).Where(x => !string.IsNullOrEmpty(x)).ToList() ?? new List<string?>();
        return ids.Count == 0 ? null : ids[Random.Shared.Next(ids.Count)];
    }

    public async Task<MisSentRec> SendAsync(int? templateIndex, CancellationToken ct)
    {
        var templates = _o.Mis.Templates;
        var t = templates.Count == 0 ? new MisReferralTemplate { Name = "—" } : templates[(templateIndex ?? Interlocked.Increment(ref _next)) % templates.Count];
        var now = DateTime.UtcNow;
        var rec = new MisSentRec { MisReferralId = Guid.NewGuid().ToString(), Number = $"МІС-{now:yyMMdd}-{Random.Shared.Next(1000, 9999)}", Template = t.Name, At = now };
        if (!Configured) rec.Error = "Адресу ЛІС не налаштовано";
        else
        {
            try
            {
                var c = _http.CreateClient(Outbound.ClientName);
                var patient = await PatientAsync(c, ct);
                if (patient == null) rec.Error = "У ЛІС не знайдено пацієнта для направлення";
                else
                {
                    var body = new
                    {
                        misReferralId = rec.MisReferralId, referralNumber = rec.Number, context = "AMBULATORY", source = "POLYCLINIC", patientId = patient,
                        department = "Амбулаторне відділення", doctorName = "Лікар МІС (емулятор)", priority = "ROUTINE", clinicalNotes = t.Name, receivedAt = now,
                        items = t.Items.Select(i => new { interventionCode = i.InterventionCode, indicators = i.Indicators })
                    };
                    using var resp = await c.SendAsync(Request(HttpMethod.Post, "api/v1/lab/mis/referrals", body), ct);
                    rec.Status = (int)resp.StatusCode;
                    var text = await resp.Content.ReadAsStringAsync(ct);
                    if (resp.IsSuccessStatusCode)
                    {
                        var node = JsonNode.Parse(text);
                        rec.OrderNumber = node?["orderNumber"]?.ToString() ?? node?["number"]?.ToString() ?? node?["order"]?["orderNumber"]?.ToString();
                    }
                    else
                    {
                        string? detail = null;
                        try { detail = JsonNode.Parse(text)?["detail"]?.ToString(); } catch (JsonException) { }
                        rec.Error = $"ЛІС відповіла {(int)resp.StatusCode}" + (detail != null ? ": " + detail : "");
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { rec.Error = "ЛІС недоступна: " + ex.Message; }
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
