using System.Text.Json;
using System.Text.Json.Nodes;

namespace MedLink.ExternalSandbox.Modules;

/// <summary>
/// Відправник МІС → ЛІС. Як справжня МІС: лікар обирає послуги з каталогу організації (GET api/v1/lab/mis/catalog),
/// МІС надсилає направлення (POST api/v1/lab/mis/referrals), скасовує його (POST …/cancel) і формує лист призначень стаціонару
/// (кожен пацієнт — розклад призначень у ЛІС). Доступ — сервісний акаунт організації (MisLisClient) або токен користувача з пульта показу.
/// </summary>
public sealed class MisReferralSender
{
    private readonly SandboxOptions _o;
    private readonly SandboxStore _store;
    private readonly MisLisClient _client;
    private int _next;
    private int _orgTurn;

    public MisReferralSender(SandboxOptions o, SandboxStore store, IHttpClientFactory http) : this(o, store, http, null) { }

    public MisReferralSender(SandboxOptions o, SandboxStore store, IHttpClientFactory http, MisLisClient? client)
    {
        _o = o; _store = store; _client = client ?? new MisLisClient(o, http);
    }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public MisLisClient Client => _client;

    public bool Configured => _client.Configured;

    /// <summary>Організація для автоматичної відправки: по черзі.</summary>
    public MisOrg NextOrg()
    {
        var orgs = _client.Organizations;
        return orgs[Math.Abs(Interlocked.Increment(ref _orgTurn)) % orgs.Count];
    }

    /// <summary>Відмова ЛІС зрозумілими словами: доступ (401/403) окремо від помилок даних.</summary>
    public static string Rejected(int status, string text, string what)
    {
        string? detail = null;
        try { var n = JsonNode.Parse(text) as JsonObject; detail = n?["detail"]?.ToString() ?? n?["title"]?.ToString(); } catch (JsonException) { }
        if (status is 401 or 403)
            return $"ЛІС не прийняла доступ МІС ({status}) під час «{what}»: потрібен дійсний доступ — сервісний акаунт МІС (Sandbox:Mis:LisAuth) "
                   + "або токен користувача, який подія з пульта показу передає автоматично";
        return $"ЛІС відхилила «{what}» ({status})" + (string.IsNullOrWhiteSpace(detail) ? "" : ": " + detail);
    }

    private async Task<(List<string> Ids, string? Error, string? Failure, int? Status)> PatientsAsync(MisOrg org, string? authorization, int count, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(org.PatientId) && count <= 1) return (new List<string> { org.PatientId! }, null, null, null);
        var reply = await _client.SendAsync(org, HttpMethod.Get, "api/v1/lab/patients?pageSize=50", null, authorization, "patients", "mis", ct);
        if (reply.AuthError != null) return (new(), reply.AuthError, MisSendFailures.LisRejected, reply.Status);
        if (!reply.Ok) return (new(), Rejected(reply.Status, reply.Text, "пошук пацієнта"), MisSendFailures.LisRejected, reply.Status);
        var node = JsonNode.Parse(reply.Text);
        var list = (node as JsonArray) ?? (node?["items"] as JsonArray);
        var ids = list?.Select(p => p?["id"]?.ToString()).Where(x => !string.IsNullOrEmpty(x)).Select(x => x!).Distinct().ToList() ?? new List<string>();
        if (!string.IsNullOrWhiteSpace(org.PatientId) && !ids.Contains(org.PatientId!)) ids.Insert(0, org.PatientId!);
        if (ids.Count == 0) return (new(), "У ЛІС немає жодного пацієнта для направлення", MisSendFailures.Config, null);
        return (ids.OrderBy(_ => Random.Shared.Next()).Take(Math.Max(1, count)).ToList(), null, null, null);
    }

    /// <summary>Послуги направлення: власні позиції, шаблон пісочниці за номером, коди з каталогу або випадкові послуги каталогу.</summary>
    private async Task<(List<MisReferralTemplateItem> Items, string Label, bool Realistic, string? Error)> ItemsAsync(MisOrg org, int? templateIndex, MisSendRequest? req, string? authorization, CancellationToken ct)
    {
        if (req?.Items is { Count: > 0 } own) return (own, req.ClinicalNotes ?? "Направлення з пульта показу", false, null);
        var templates = _o.Mis.Templates;
        MisReferralTemplate Template(int? i) => templates.Count == 0 ? new MisReferralTemplate { Name = "—" } : templates[Math.Abs(i ?? Interlocked.Increment(ref _next)) % templates.Count];
        if (templateIndex != null) { var t = Template(templateIndex); return (t.Items, t.Name, false, null); }

        if (req?.ServiceCodes is { Count: > 0 } codes)
        {
            var (catalog, error) = await _client.CatalogAsync(org, authorization, ct);
            var items = codes.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().Select(code =>
            {
                var s = catalog.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
                return new MisReferralTemplateItem { InterventionCode = s?.Code ?? code.Trim(), Indicators = s?.DefaultIndicators() ?? new List<string>() };
            }).ToList();
            var names = codes.Select(c => catalog.FirstOrDefault(x => string.Equals(x.Code, c, StringComparison.OrdinalIgnoreCase))?.Name ?? c);
            return (items, string.Join(", ", names), true, items.Count == 0 ? error : null);
        }

        if (_o.Mis.CatalogTemplates && !string.IsNullOrWhiteSpace(org.BaseUrl))
        {
            var (catalog, _) = await _client.CatalogAsync(org, authorization, ct);
            if (catalog.Count > 0)
            {
                var n = Math.Clamp(req?.ServiceCount ?? Random.Shared.Next(1, Math.Max(1, _o.Mis.ServicesPerReferral) + 1), 1, catalog.Count);
                var chosen = catalog.OrderBy(_ => Random.Shared.Next()).Take(n).ToList();
                return (chosen.Select(s => new MisReferralTemplateItem { InterventionCode = s.Code, Indicators = s.DefaultIndicators() }).ToList(), string.Join(", ", chosen.Select(s => s.Name)), true, null);
            }
        }
        var fallback = Template(null);
        return (fallback.Items, fallback.Name, true, null);
    }

    private static T Pick<T>(IReadOnlyList<T> list, T fallback) => list.Count == 0 ? fallback : list[Random.Shared.Next(list.Count)];

    /// <summary>
    /// Направлення в ЛІС. templateIndex або власні позиції — детерміновані типові значення (амбулаторне, ROUTINE);
    /// інакше — як у житті: послуги з каталогу організації, стаціонар/поліклініка, відділення, лікар, CITO за налаштованими частками.
    /// </summary>
    public async Task<MisSentRec> SendAsync(int? templateIndex, CancellationToken ct, MisSendRequest? req = null, string? authorization = null)
    {
        var org = _client.Org(req?.Org);
        var now = DateTime.UtcNow;
        var rec = new MisSentRec
        {
            MisReferralId = Guid.NewGuid().ToString(), Org = org.Code, At = now, Source = req?.Initiator ?? (string.IsNullOrWhiteSpace(authorization) ? "operator" : "stand-console"),
            Kind = string.IsNullOrWhiteSpace(req?.Kind) ? "REFERRAL" : req!.Kind!, SheetId = req?.SheetId,
            Number = string.IsNullOrWhiteSpace(req?.ReferralNumber) ? $"МІС-{now:yyMMdd}-{Random.Shared.Next(1000, 9999)}" : req!.ReferralNumber!.Trim()
        };
        if (!_client.Configured || string.IsNullOrWhiteSpace(org.BaseUrl)) { rec.Error = "Адресу ЛІС не налаштовано (Sandbox:Mis:LisBaseUrl)"; rec.Failure = MisSendFailures.Config; return Save(rec); }
        try
        {
            var (items, label, realistic, itemsError) = await ItemsAsync(org, templateIndex, req, authorization, ct);
            rec.Template = label;
            rec.Services = items.Select(i => i.InterventionCode).ToList();
            if (items.Count == 0) { rec.Error = itemsError ?? "Направлення без послуг: шаблон порожній"; rec.Failure = MisSendFailures.Config; return Save(rec); }

            string? patient = req?.PatientId;
            if (string.IsNullOrWhiteSpace(patient))
            {
                var (ids, error, failure, status) = await PatientsAsync(org, authorization, 1, ct);
                if (ids.Count == 0) { rec.Error = error; rec.Failure = failure; rec.Status = status; return Save(rec); }
                patient = ids[0];
            }
            rec.PatientId = patient;

            var inpatient = req?.Context != null ? string.Equals(req.Context, "INPATIENT", StringComparison.OrdinalIgnoreCase)
                : realistic && Random.Shared.Next(100) < _o.Mis.InpatientPercent;
            rec.Context = inpatient ? "INPATIENT" : (req?.Context?.ToUpperInvariant() ?? "AMBULATORY");
            rec.Department = req?.Department ?? (realistic ? (inpatient ? Pick(_o.Mis.Departments, "Терапевтичне відділення") : "Консультативна поліклініка") : "Амбулаторне відділення");
            rec.Priority = req?.Priority?.ToUpperInvariant() ?? (realistic && Random.Shared.Next(100) < _o.Mis.CitoPercent ? "CITO" : "ROUTINE");
            var doctor = req?.DoctorName ?? (realistic ? Pick(_o.Mis.Doctors, "Лікар МІС") : "Лікар МІС (емулятор)");
            var body = new JsonObject
            {
                ["misReferralId"] = rec.MisReferralId, ["referralNumber"] = rec.Number, ["context"] = rec.Context,
                ["source"] = req?.Source ?? (inpatient ? "INPATIENT" : "POLYCLINIC"), ["patientId"] = patient,
                ["department"] = rec.Department, ["ward"] = req?.Ward ?? (realistic && inpatient ? $"Палата {Random.Shared.Next(1, 20)}" : null),
                ["bed"] = req?.Bed ?? (realistic && inpatient ? Random.Shared.Next(1, 6).ToString() : null),
                ["doctorName"] = doctor, ["priority"] = rec.Priority, ["clinicalNotes"] = req?.ClinicalNotes ?? label, ["receivedAt"] = now,
                ["items"] = new JsonArray(items.Select(i => (JsonNode)new JsonObject
                {
                    ["interventionCode"] = i.InterventionCode, ["indicators"] = new JsonArray(i.Indicators.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray())
                }).ToArray())
            };
            if (req?.Schedule is { } s)
                body["schedule"] = new JsonObject { ["firstAt"] = DateTime.SpecifyKind(s.FirstAt, DateTimeKind.Utc), ["intervalHours"] = s.IntervalHours, ["count"] = s.Count };

            var reply = await _client.SendAsync(org, HttpMethod.Post, "api/v1/lab/mis/referrals", body, authorization, req?.Schedule != null ? "referrals.schedule" : "referrals.create", rec.Source ?? "mis", ct);
            rec.Status = reply.Status;
            if (reply.AuthError != null) { rec.Error = reply.AuthError; rec.Failure = MisSendFailures.LisRejected; }
            else if (reply.Ok)
            {
                var node = JsonNode.Parse(reply.Text) as JsonObject;
                rec.ScheduleId = node?["scheduleId"]?.ToString();
                if (req?.Schedule is { } sch && rec.ScheduleId != null)
                    rec.OccurrenceIds = Enumerable.Range(1, Math.Max(1, sch.Count)).Select(n => OccurrenceId(rec.MisReferralId, n)).ToList();
                var first = (node?["occurrences"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(o => o["orderId"] != null);
                rec.OrderId = node?["orderId"]?.ToString() ?? first?["orderId"]?.ToString();
                rec.OrderNumber = node?["orderNumber"]?.ToString() ?? node?["number"]?.ToString() ?? (node?["order"] as JsonObject)?["orderNumber"]?.ToString() ?? first?["orderNumber"]?.ToString();
            }
            else { rec.Error = Rejected(reply.Status, reply.Text, req?.Schedule != null ? "прийом призначення з розкладом" : "прийом направлення"); rec.Failure = MisSendFailures.LisRejected; }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            rec.Error = "ЛІС недоступна або відповіла не за контрактом: " + ex.Message; rec.Failure = MisSendFailures.LisUnavailable;
        }
        return Save(rec);
    }

    /// <summary>
    /// misReferralId замовлення n-го виконання розкладу, яке ЛІС створює сама (детермінований GUID «mis-schedule:{id}:{n}»):
    /// за ним МІС зв'язує події ЛІС про замовлення з рядком листа призначень.
    /// </summary>
    public static string OccurrenceId(string scheduleMisId, int n) =>
        new Guid(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes($"medlink-lis:mis-schedule:{scheduleMisId}:{n}"))).ToString();

    private MisSentRec Save(MisSentRec rec)
    {
        lock (_store.Gate)
        {
            _store.State.MisSent.Add(rec);
            if (_store.State.MisSent.Count > 500) _store.State.MisSent.RemoveRange(0, _store.State.MisSent.Count - 500);
        }
        _store.Touch();
        return rec;
    }

    public MisSentRec? Find(string misReferralIdOrNumber)
    {
        lock (_store.Gate)
            return _store.State.MisSent.LastOrDefault(m => m.MisReferralId == misReferralIdOrNumber || m.Number == misReferralIdOrNumber || m.OrderId == misReferralIdOrNumber
                                                           || m.OccurrenceIds.Contains(misReferralIdOrNumber));
    }

    /// <summary>
    /// Скасування в МІС (лікар відмінив призначення): направлення — POST mis/referrals/{id}/cancel, рядок листа призначень —
    /// POST mis/schedules/{id}/cancel. ЛІС відмовляє (409), якщо дослідження вже в роботі — це показується оператору.
    /// </summary>
    public async Task<MisSentRec?> CancelAsync(string misReferralId, string? reason, CancellationToken ct, string? authorization = null)
    {
        var rec = Find(misReferralId);
        if (rec == null) return null;
        var org = _client.Org(rec.Org);
        var schedule = rec.ScheduleId != null || rec.Kind == "SHEET";
        var why = string.IsNullOrWhiteSpace(reason) ? "Лікар скасував призначення в МІС" : reason.Trim();
        try
        {
            var reply = schedule
                ? await _client.SendAsync(org, HttpMethod.Post, $"api/v1/lab/mis/schedules/{Uri.EscapeDataString(rec.MisReferralId)}/cancel", new { reason = why, cancelOrders = true }, authorization, "referrals.cancel", "operator", ct)
                : await _client.SendAsync(org, HttpMethod.Post, $"api/v1/lab/mis/referrals/{Uri.EscapeDataString(rec.MisReferralId)}/cancel", new { reason = why }, authorization, "referrals.cancel", "operator", ct);
            lock (_store.Gate)
            {
                rec.CancelStatus = reply.Status;
                if (reply.Ok) { rec.CancelledAt = DateTime.UtcNow; rec.CancelError = null; }
                else rec.CancelError = reply.AuthError ?? Rejected(reply.Status, reply.Text, "скасування");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            lock (_store.Gate) { rec.CancelStatus = null; rec.CancelError = "ЛІС недоступна: " + ex.Message; }
        }
        _store.Touch();
        return rec;
    }

    /// <summary>
    /// Лист призначень відділення стаціонару: кілька пацієнтів, у кожного — розклад (перше виконання дата+Hour за Києвом, кожні 24 год, Days днів).
    /// </summary>
    public async Task<MisSheetRec> SendSheetAsync(MisSheetRequest r, CancellationToken ct, string? authorization = null)
    {
        var org = _client.Org(r.Org);
        var p = _o.Mis.Prescriptions;
        var date = r.Date ?? SandboxClock.ToKyiv(DateTime.UtcNow).Date.AddDays(1);
        var first = SandboxClock.KyivToUtc(date, r.Hour ?? p.Hour);
        var days = Math.Clamp(r.Days ?? p.Days, 1, 90);
        var sheet = new MisSheetRec
        {
            Id = Guid.NewGuid().ToString("N")[..12], Number = $"ЛП-{date:yyMMdd}-{Random.Shared.Next(100, 999)}", Org = org.Code,
            Department = string.IsNullOrWhiteSpace(r.Department) ? Pick(_o.Mis.Departments, "Терапевтичне відділення") : r.Department!, FirstAt = first, Days = days, CreatedAt = DateTime.UtcNow
        };
        List<string> patients;
        if (r.PatientIds is { Count: > 0 }) patients = r.PatientIds;
        else
        {
            try
            {
                var (ids, error, _, _) = await PatientsAsync(org, authorization, Math.Clamp(r.Patients ?? p.Patients, 1, 30), ct);
                patients = ids;
                if (ids.Count == 0) { sheet.Failed = 1; SaveSheet(sheet); Save(new MisSentRec { MisReferralId = Guid.NewGuid().ToString(), Number = sheet.Number, Org = org.Code, Kind = "SHEET", SheetId = sheet.Id, At = DateTime.UtcNow, Department = sheet.Department, Template = "Лист призначень", Error = error, Failure = MisSendFailures.LisRejected, Source = r.Initiator ?? "operator" }); return sheet; }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                sheet.Failed = 1; SaveSheet(sheet);
                Save(new MisSentRec { MisReferralId = Guid.NewGuid().ToString(), Number = sheet.Number, Org = org.Code, Kind = "SHEET", SheetId = sheet.Id, At = DateTime.UtcNow, Template = "Лист призначень", Error = "ЛІС недоступна: " + ex.Message, Failure = MisSendFailures.LisUnavailable, Source = r.Initiator ?? "operator" });
                return sheet;
            }
        }
        var n = 0;
        foreach (var patient in patients)
        {
            n++;
            var rec = await SendAsync(null, ct, new MisSendRequest
            {
                Org = org.Code, PatientId = patient, Context = "INPATIENT", Source = "INPATIENT", Department = sheet.Department, Priority = "ROUTINE",
                ReferralNumber = $"{sheet.Number}/{n}", ServiceCodes = r.ServiceCodes, Kind = "SHEET", SheetId = sheet.Id, Initiator = r.Initiator ?? "operator",
                ClinicalNotes = $"Лист призначень {sheet.Department} на {date:dd.MM.yyyy}",
                Schedule = new MisScheduleRequest { FirstAt = first, IntervalHours = 24, Count = days }
            }, authorization);
            sheet.MisReferralIds.Add(rec.MisReferralId);
            if (rec.Error == null) sheet.Accepted++; else sheet.Failed++;
        }
        SaveSheet(sheet);
        return sheet;
    }

    private void SaveSheet(MisSheetRec sheet)
    {
        lock (_store.Gate)
        {
            _store.State.MisSheets.Add(sheet);
            if (_store.State.MisSheets.Count > 200) _store.State.MisSheets.RemoveRange(0, _store.State.MisSheets.Count - 200);
        }
        _store.Touch();
    }

    /// <summary>Потік направлень (автовідправка, «денний режисер»): count випадкових направлень з каталогу, організації по черзі.</summary>
    public async Task<List<MisSentRec>> ProduceAsync(int count, string initiator, CancellationToken ct, string? org = null)
    {
        var list = new List<MisSentRec>();
        for (var i = 0; i < Math.Clamp(count, 1, 50); i++)
            list.Add(await SendAsync(null, ct, new MisSendRequest { Org = org ?? NextOrg().Code, Initiator = initiator }));
        return list;
    }
}

public sealed class MisScheduleRequest
{
    public DateTime FirstAt { get; set; }
    public int IntervalHours { get; set; } = 24;
    public int Count { get; set; } = 3;
}

public sealed class MisSheetRequest
{
    public string? Org { get; set; }
    public string? Department { get; set; }
    /// <summary>Дата листа (за Києвом); типово — завтра.</summary>
    public DateTime? Date { get; set; }
    public int? Hour { get; set; }
    public int? Days { get; set; }
    public int? Patients { get; set; }
    public List<string>? PatientIds { get; set; }
    public List<string>? ServiceCodes { get; set; }
    public string? Initiator { get; set; }
}
