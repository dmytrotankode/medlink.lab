using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace MedLink.ExternalSandbox.Modules;

/// <summary>Результат операції ЄСОЗ: прийнято з job або помилка (тип, повідомлення, перелік невалідних полів).</summary>
public sealed record EhOutcome(int Http, string? JobId = null, string? ErrorType = null, string? Message = null, List<string>? Invalid = null, JsonNode? Data = null)
{
    public bool Ok => Http is >= 200 and < 300;
    public static EhOutcome Accepted(string jobId) => new(200, jobId);
    public static EhOutcome Fail(int http, string type, string message) => new(http, ErrorType: type, Message: message);
    public static EhOutcome Invalid422(params string[] errors) => new(422, ErrorType: "validation_failed", Message: "Validation failed", Invalid: errors.ToList());
}

/// <summary>
/// Підмножина API ЄСОЗ (preprod) у контракті проксі MedLink: е-направлення (пошук за номером, використання, погашення),
/// пакет DiagnosticReport + Observation (реєстрація і скасування), зразки (Specimen), асинхронні job. Підписаний пакет —
/// CMS SignedData (CAdES-X Long) у base64, вміст — JSON пакета.
/// </summary>
public sealed class EhealthRegistry
{
    private readonly SandboxStore _store;
    private readonly SandboxOptions _o;
    private readonly ScenarioEngine? _engine;

    public EhealthRegistry(SandboxStore store, SandboxOptions o) : this(store, o, null) { }

    public EhealthRegistry(SandboxStore store, SandboxOptions o, ScenarioEngine? engine) { _store = store; _o = o; _engine = engine; }

    private static readonly byte[] OidSignedData = { 0x06, 0x09, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x07, 0x02 };
    private static readonly byte[] OidData = { 0x06, 0x09, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x07, 0x01 };
    private static readonly byte[] OidCertificateValues = { 0x06, 0x0B, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x09, 0x10, 0x02, 0x17 };
    private static readonly byte[] OidRevocationValues = { 0x06, 0x0B, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x09, 0x10, 0x02, 0x18 };

    /// <summary>Розбір підписаного пакета: перевірка контейнера CMS SignedData, профілю X-Long і витяг вмісту.</summary>
    public static (JsonNode? Content, string? Error) Unpack(string? signedData)
    {
        if (string.IsNullOrWhiteSpace(signedData)) return (null, "$.signed_data: signed_data is required");
        byte[] raw;
        try { raw = Convert.FromBase64String(signedData.Trim()); }
        catch (FormatException) { return (null, "$.signed_data: signed_data is not valid base64"); }
        if (raw.Length < 16 || raw[0] != 0x30 || raw.AsSpan().IndexOf(OidSignedData) < 0) return (null, "$.signed_data: not a CMS SignedData container");
        if (raw.AsSpan().IndexOf(OidCertificateValues) < 0 || raw.AsSpan().IndexOf(OidRevocationValues) < 0) return (null, "$.signed_data: signature is not CAdES-X Long");
        var i = raw.AsSpan().IndexOf(OidData);
        if (i < 0) return (null, "$.signed_data: signed content is missing");
        var pos = i + OidData.Length;
        try
        {
            if (raw[pos] != 0xA0) return (null, "$.signed_data: detached signature is not accepted");
            pos++; ReadLength(raw, ref pos);
            if (raw[pos] != 0x04) return (null, "$.signed_data: signed content is not an octet string");
            pos++; var len = ReadLength(raw, ref pos);
            if (len < 0 || pos + len > raw.Length) return (null, "$.signed_data: signed content is truncated");
            var content = raw.AsSpan(pos, len);
            if (content.Length >= 3 && content[0] == 0xEF && content[1] == 0xBB && content[2] == 0xBF) return (null, "$.signed_data: signed content must not contain BOM");
            return (JsonNode.Parse(Encoding.UTF8.GetString(content)), null);
        }
        catch (Exception) { return (null, "$.signed_data: signed content is not valid JSON"); }
    }

    private static int ReadLength(byte[] b, ref int pos)
    {
        var first = b[pos++];
        if (first < 0x80) return first;
        var n = first & 0x7F;
        if (n == 0 || n > 4) return -1;
        var len = 0;
        for (var k = 0; k < n; k++) len = (len << 8) | b[pos++];
        return len;
    }

    private static string? Str(JsonNode? n) => n is JsonValue v ? v.ToString() : null;
    private static string? Ident(JsonNode? n) => Str(n?["identifier"]?["value"]);
    private static bool IsGuid(string? s) => Guid.TryParse(s, out _);

    private static List<string> ValidatePackage(JsonNode? package, bool cancel)
    {
        var errors = new List<string>();
        var dr = package?["diagnostic_report"] as JsonObject;
        if (dr == null) { errors.Add("$.diagnostic_report: diagnostic_report is required"); return errors; }
        if (!IsGuid(Str(dr["id"]))) errors.Add("$.diagnostic_report.id: must be UUID");
        var status = Str(dr["status"]);
        if (cancel ? status != "entered_in_error" : status != "final") errors.Add($"$.diagnostic_report.status: must be {(cancel ? "entered_in_error" : "final")}");
        if (!cancel)
        {
            if (Ident(dr["code"]) == null) errors.Add("$.diagnostic_report.code: service identifier is required");
            if (dr["category"] == null) errors.Add("$.diagnostic_report.category: category is required");
            if (Str(dr["issued"]) == null) errors.Add("$.diagnostic_report.issued: issued is required");
            if (dr["performer"] == null && dr["results_interpreter"] == null && dr["recorded_by"] == null) errors.Add("$.diagnostic_report.recorded_by: performer is required");
        }
        if (package?["observations"] is not JsonArray obs || obs.Count == 0) { if (!cancel) errors.Add("$.observations: at least one observation is required"); return errors; }
        for (var k = 0; k < obs.Count; k++)
        {
            var o = obs[k] as JsonObject;
            if (!IsGuid(Str(o?["id"]))) errors.Add($"$.observations[{k}].id: must be UUID");
            if (o?["code"] == null) errors.Add($"$.observations[{k}].code: code is required");
            if (!cancel && !(o?.Any(p => p.Key.StartsWith("value_", StringComparison.Ordinal)) ?? false)) errors.Add($"$.observations[{k}]: value is required");
        }
        return errors;
    }

    /// <summary>
    /// Асинхронна job ЄСОЗ. Результат визначає сценарій операції «job»: відмова — failed 422 (validation_failed), помилка — failed 500,
    /// «без відповіді» чи «рішення оператора» — job лишається pending, доки оператор не натисне «Обробити» або «Провалити».
    /// </summary>
    private EhJob NewJob(string kind, string? target, string? linkEntity, string? linkHref, string? extra = null)
    {
        var job = new EhJob { Id = Guid.NewGuid().ToString(), Kind = kind, TargetId = target, Extra = extra, PollsLeft = Math.Max(0, _o.Ehealth.JobPendingPolls), LinkEntity = linkEntity, LinkHref = linkHref, CreatedAt = DateTime.UtcNow };
        var d = _engine?.Resolve("ehealth", "job") ?? ScenarioDecision.Default;
        job.Scenario = d.Label == "" ? null : d.Label;
        switch (d.Outcome)
        {
            case ScenarioOutcomes.Reject: Fail(job, d.Http ?? 422, d.Message ?? DefaultFailure(kind)); break;
            case ScenarioOutcomes.Error or ScenarioOutcomes.Down: Fail(job, d.Http ?? 500, d.Message ?? "Internal server error while processing the job"); break;
            case ScenarioOutcomes.Timeout: job.Hold = true; job.PollsLeft = int.MaxValue; break;
            default:
                if (d.Manual) { job.Hold = true; job.PollsLeft = int.MaxValue; }
                else if (d.DelayMs > 0) job.PollsLeft += Math.Max(1, d.DelayMs / 1000);
                break;
        }
        _store.State.EhJobs[job.Id] = job;
        _store.Touch();
        return job;
    }

    private static string DefaultFailure(string kind) => kind switch
    {
        "submit" => "Diagnostic report: equipment reference is required for this service (НСЗУ)",
        "cancel" => "Diagnostic report cannot be cancelled: it is used in a completed service request",
        "complete" => "Service request cannot be completed: diagnostic report is not found",
        "specimen" or "specimen_process" => "Specimen type does not match the service request",
        _ => "Validation failed"
    };

    private static void Fail(EhJob job, int status, string message) { job.FailStatus = status; job.FailMessage = message; job.PollsLeft = Math.Min(job.PollsLeft, 0); }

    /// <summary>Рішення оператора щодо job, що чекає (кнопки пульту).</summary>
    public bool Operator(string jobId, bool process, string? message = null)
    {
        lock (_store.Gate)
        {
            if (!_store.State.EhJobs.TryGetValue(jobId, out var job) || job.Applied) return false;
            job.Hold = false; job.PollsLeft = 0;
            if (process) { job.FailStatus = null; job.FailMessage = null; }
            else Fail(job, 422, string.IsNullOrWhiteSpace(message) ? DefaultFailure(job.Kind) : message!);
            job.Scenario = process ? "оператор: обробити" : "оператор: провалити";
            _store.Touch();
            return true;
        }
    }

    public EhOutcome SubmitPackage(string patientId, string? signedData, bool cancel)
    {
        var (package, err) = Unpack(signedData);
        if (err != null) return EhOutcome.Invalid422(err);
        var errors = ValidatePackage(package, cancel);
        if (errors.Count > 0) return EhOutcome.Invalid422(errors.ToArray());
        var dr = package!["diagnostic_report"]!;
        var drId = Str(dr["id"])!;
        var obsIds = (package["observations"] as JsonArray ?? new JsonArray()).Select(o => Str(o?["id"]) ?? "").ToList();
        lock (_store.Gate)
        {
            var s = _store.State;
            if (!cancel)
            {
                if (s.EhReports.ContainsKey(drId)) return EhOutcome.Fail(409, "request_conflict", "Diagnostic report with this id already exists");
                string? srId = null;
                if (dr["based_on"] != null)
                {
                    srId = Ident(dr["based_on"]);
                    if (srId == null || !s.EhServiceRequests.TryGetValue(srId, out var sr)) return EhOutcome.Invalid422("$.diagnostic_report.based_on: Service request not found");
                    if (sr.Status != "active") return EhOutcome.Fail(409, "request_conflict", $"Service request is {sr.Status}");
                }
                s.EhReports[drId] = new EhReport { Id = drId, PatientId = patientId, ServiceRequestId = srId, ObservationIds = obsIds, Code = Ident(dr["code"]), CreatedAt = DateTime.UtcNow };
                return EhOutcome.Accepted(NewJob("submit", drId, "diagnostic_report", $"/patients/{patientId}/diagnostic_reports/{drId}").Id);
            }
            if (!s.EhReports.TryGetValue(drId, out var rep) || rep.PatientId != patientId) return EhOutcome.Fail(404, "not_found", "Diagnostic report not found");
            if (!rep.Registered || rep.Status != "final") return EhOutcome.Fail(409, "request_conflict", $"Diagnostic report is {rep.Status}");
            if (!rep.ObservationIds.OrderBy(x => x).SequenceEqual(obsIds.OrderBy(x => x))) return EhOutcome.Invalid422("$.observations: Cancel package must contain all observations of the diagnostic report");
            return EhOutcome.Accepted(NewJob("cancel", drId, "diagnostic_report", $"/patients/{patientId}/diagnostic_reports/{drId}").Id);
        }
    }

    public EhOutcome CreateSpecimen(string patientId, string? signedData)
    {
        var (sp, err) = Unpack(signedData);
        if (err != null) return EhOutcome.Invalid422(err);
        var id = Str(sp?["id"]);
        if (!IsGuid(id)) return EhOutcome.Invalid422("$.id: must be UUID");
        if (sp?["type"] == null) return EhOutcome.Invalid422("$.type: specimen type is required");
        lock (_store.Gate)
        {
            if (_store.State.EhSpecimens.ContainsKey(id!)) return EhOutcome.Fail(409, "request_conflict", "Specimen with this id already exists");
            if (sp!["request"] is JsonArray rq)
                foreach (var r in rq)
                    if (Ident(r) is { } srId && !_store.State.EhServiceRequests.ContainsKey(srId)) return EhOutcome.Invalid422("$.request: Service request not found");
            _store.State.EhSpecimens[id!] = new EhSpecimen { Id = id!, PatientId = patientId };
            return EhOutcome.Accepted(NewJob("specimen", id, "specimen", $"/patients/{patientId}/specimens/{id}").Id);
        }
    }

    public EhOutcome ProcessSpecimen(string patientId, string id, JsonNode? body)
    {
        lock (_store.Gate)
        {
            if (!_store.State.EhSpecimens.TryGetValue(id, out var sp) || sp.PatientId != patientId || !sp.Registered) return EhOutcome.Fail(404, "not_found", "Specimen not found");
            var rt = Str(body?["received_time"]);
            if (rt == null || !DateTime.TryParse(rt, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out _))
                return EhOutcome.Invalid422("$.received_time: received_time is required (ISO 8601)");
            if (sp.Status != "available") return EhOutcome.Fail(409, "request_conflict", $"Specimen is {sp.Status}");
            return EhOutcome.Accepted(NewJob("specimen_process", id, "specimen", $"/patients/{patientId}/specimens/{id}", rt).Id);
        }
    }

    public EhOutcome ServiceRequestAction(string id, string action, JsonNode? body)
    {
        lock (_store.Gate)
        {
            if (!_store.State.EhServiceRequests.TryGetValue(id, out var sr)) return EhOutcome.Fail(404, "not_found", "Service request not found");
            switch (action)
            {
                case "use":
                {
                    var le = Ident(body?["used_by_legal_entity"]);
                    if (le == null) return EhOutcome.Invalid422("$.used_by_legal_entity: used_by_legal_entity is required");
                    if (Ident(body?["used_by_employee"]) == null) return EhOutcome.Invalid422("$.used_by_employee: used_by_employee is required");
                    if (sr.ProgramId != null && Ident(body?["program"]) == null) return EhOutcome.Invalid422("$.program: program is required for service request with program");
                    if (sr.Status != "active") return EhOutcome.Fail(409, "request_conflict", $"Service request is {sr.Status}");
                    if (sr.UsedByLegalEntity != null && sr.UsedByLegalEntity != le) return EhOutcome.Fail(409, "request_conflict", "Service request is already used by another legal entity");
                    sr.UsedByLegalEntity = le; sr.UsedByEmployee = Ident(body?["used_by_employee"]);
                    if (sr.ProgramId != null) sr.ProgramProcessingStatus = "in_progress";
                    return EhOutcome.Accepted(NewJob("use", id, null, null).Id);
                }
                case "release":
                    if (sr.Status != "active") return EhOutcome.Fail(409, "request_conflict", $"Service request is {sr.Status}");
                    if (sr.UsedByLegalEntity == null) return EhOutcome.Fail(409, "request_conflict", "Service request is not used");
                    sr.UsedByLegalEntity = null; sr.UsedByEmployee = null;
                    if (sr.ProgramId != null) sr.ProgramProcessingStatus = "new";
                    return EhOutcome.Accepted(NewJob("release", id, null, null).Id);
                case "complete":
                    return Complete(sr, Str(body?["completed_with"]?["identifier"]?["type"]?["coding"]?[0]?["code"]), Ident(body?["completed_with"]), Ident(body?["program_service"]));
                default:
                    return EhOutcome.Fail(410, "deprecated", "Endpoint is deprecated");
            }
        }
    }

    /// <summary>Погашення е-направлення діагностичним звітом (викликається під _store.Gate).</summary>
    private EhOutcome Complete(EhServiceRequest sr, string? cwType, string? cwId, string? programService)
    {
        if (cwId == null) return EhOutcome.Invalid422("$.completed_with: completed_with is required");
        if (sr.Status != "active") return EhOutcome.Fail(409, "request_conflict", $"Service request is {sr.Status}");
        if (cwType is null or "diagnostic_report")
        {
            if (!_store.State.EhReports.TryGetValue(cwId, out var rep) || !rep.Registered || rep.Status != "final" || (rep.ServiceRequestId != null && rep.ServiceRequestId != sr.Id))
                return EhOutcome.Invalid422("$.completed_with: Diagnostic report referencing this service request was not found");
        }
        if (sr.ProgramId != null)
        {
            if (sr.UsedByLegalEntity == null) return EhOutcome.Fail(409, "request_conflict", "Service request with program must be used before completion");
            if (programService == null) return EhOutcome.Invalid422("$.program_service: program_service is required for service request with program");
        }
        return EhOutcome.Accepted(NewJob("complete", sr.Id, "service_request", $"/patients/service_requests/{sr.Id}", cwId).Id);
    }

    public EhOutcome CompleteByGateway(string srId, string reportId, string? legalEntityId)
    {
        lock (_store.Gate)
        {
            if (!_store.State.EhServiceRequests.TryGetValue(srId, out var sr)) return EhOutcome.Fail(404, "not_found", "Service request not found");
            if (sr.ProgramId != null && sr.UsedByLegalEntity == null && legalEntityId != null) sr.UsedByLegalEntity = legalEntityId;
            return Complete(sr, "diagnostic_report", reportId, sr.ProgramId != null ? "program-service" : null);
        }
    }

    /// <summary>Опитування job: pending, поки не вичерпано лічильник; далі застосування результату і processed.</summary>
    public (string Status, EhJob? Job) PollJob(string id)
    {
        lock (_store.Gate)
        {
            if (!_store.State.EhJobs.TryGetValue(id, out var job)) return ("not_found", null);
            if (job.Hold || job.PollsLeft > 0) { if (!job.Hold) job.PollsLeft--; _store.Touch(); return ("pending", job); }
            if (!job.Applied && job.FailStatus != null)
            {
                // job не пройшла: ресурс не створено — повторна подача з тим самим id можлива
                job.Applied = true;
                var s = _store.State;
                switch (job.Kind)
                {
                    case "submit": if (job.TargetId != null && s.EhReports.TryGetValue(job.TargetId, out var r) && !r.Registered) s.EhReports.Remove(job.TargetId); break;
                    case "specimen": if (job.TargetId != null && s.EhSpecimens.TryGetValue(job.TargetId, out var sp) && !sp.Registered) s.EhSpecimens.Remove(job.TargetId); break;
                    case "use": if (job.TargetId != null && s.EhServiceRequests.TryGetValue(job.TargetId, out var u)) { u.UsedByLegalEntity = null; u.UsedByEmployee = null; } break;
                }
                _store.Touch();
            }
            if (!job.Applied)
            {
                job.Applied = true;
                var s = _store.State;
                switch (job.Kind)
                {
                    case "submit": if (job.TargetId != null && s.EhReports.TryGetValue(job.TargetId, out var r)) r.Registered = true; break;
                    case "cancel": if (job.TargetId != null && s.EhReports.TryGetValue(job.TargetId, out var c)) c.Status = "entered_in_error"; break;
                    case "complete":
                        if (job.TargetId != null && s.EhServiceRequests.TryGetValue(job.TargetId, out var sr))
                        { sr.Status = "completed"; sr.CompletedWithId = job.Extra; sr.RemainingQuantity = 0; if (sr.ProgramId != null) sr.ProgramProcessingStatus = "completed"; }
                        break;
                    case "specimen": if (job.TargetId != null && s.EhSpecimens.TryGetValue(job.TargetId, out var sp)) sp.Registered = true; break;
                    case "specimen_process":
                        if (job.TargetId != null && s.EhSpecimens.TryGetValue(job.TargetId, out var spp) && DateTime.TryParse(job.Extra, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var when))
                            spp.ReceivedTime = when;
                        break;
                }
                _store.Touch();
            }
            return (job.FailStatus != null ? "failed" : "processed", job);
        }
    }

    public JsonObject ServiceRequestJson(EhServiceRequest sr)
    {
        var o = new JsonObject
        {
            ["id"] = sr.Id, ["requisition"] = sr.Requisition, ["status"] = sr.Status,
            ["category"] = Coding("eHealth/SNOMED/service_request_categories", sr.Category),
            ["subject"] = Identifier("patient", sr.PatientId),
            ["code"] = Identifier("service", sr.ServiceCode),
            ["expiration_date"] = sr.ExpirationDate?.ToString("yyyy-MM-dd"),
            ["quantity"] = new JsonObject { ["value"] = sr.Quantity },
            ["remaining_quantity"] = sr.RemainingQuantity,
            ["identity"] = new JsonObject { ["last_name"] = sr.LastName, ["gender"] = sr.Gender }
        };
        if (sr.ServiceName != null) o["code"]!["display_value"] = sr.ServiceName;
        if (sr.UsedByLegalEntity != null) o["used_by_legal_entity"] = Identifier("legal_entity", sr.UsedByLegalEntity);
        if (sr.ProgramId != null) { o["program"] = Identifier("medical_program", sr.ProgramId); o["program_processing_status"] = sr.ProgramProcessingStatus ?? "new"; }
        return o;
    }

    public static JsonObject Identifier(string type, string value) => new()
    {
        ["identifier"] = new JsonObject { ["type"] = new JsonObject { ["coding"] = new JsonArray(new JsonObject { ["system"] = "eHealth/resources", ["code"] = type }) }, ["value"] = value }
    };

    public static JsonObject Coding(string system, string code) => new() { ["coding"] = new JsonArray(new JsonObject { ["system"] = system, ["code"] = code }) };
}

public static class EhealthModule
{
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/ehealth");

        g.MapGet("/auth/EhealthUILink/{role}", (string role, HttpRequest r, SandboxOptions o) => Identity(r) is not { } id ? Malformed() :
            Json(200, new JsonObject
            {
                ["scopes"] = "service_request:read service_request:use service_request:complete diagnostic_report:write specimen:write job:read",
                ["client_id"] = id.ClientId, ["redirect_uri"] = o.Ehealth.RedirectUri ?? "http://localhost/ehealth/callback"
            }));
        g.MapPost("/auth", async (HttpRequest r, SandboxStore store) =>
        {
            if (Identity(r) is not { } id) return Malformed();
            var body = await PayModule.ReadJsonAsync(r);
            var code = body?["code"]?.ToString();
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(body?["role_name"]?.ToString())) return Error(400, "request_malformed", "code and role_name are required");
            lock (store.Gate) store.State.EhSessions.Add(id.Session);
            store.Touch();
            return Json(200, new JsonObject { ["authorized"] = true });
        });
        g.MapGet("/auth/hasAccessToken", (HttpRequest r, SandboxStore store, SandboxOptions o) =>
        {
            if (Identity(r) is not { } id) return Malformed();
            lock (store.Gate) return Results.Content(!o.Ehealth.RequireSession || store.State.EhSessions.Contains(id.Session) ? "true" : "false", "application/json");
        });
        g.MapGet("/auth/update", (HttpRequest r) => Identity(r) is null ? Malformed() : Json(200, new JsonObject { ["updated"] = true }));
        g.MapGet("/auth/logout", (HttpRequest r, SandboxStore store) =>
        {
            if (Identity(r) is not { } id) return Malformed();
            lock (store.Gate) store.State.EhSessions.Remove(id.Session);
            return Json(200, new JsonObject { ["loggedOut"] = true });
        });

        g.MapGet("/dictionaries", () => Json(200, new JsonObject { ["data"] = new JsonArray(), ["meta"] = Meta(200) }));
        g.MapGet("/dictionaries/{name}", (string name) => Json(200, new JsonObject { ["data"] = new JsonArray(), ["meta"] = Meta(200) }));
        g.MapGet("/equipments", (HttpRequest r) => Guard(r) ?? Json(200, new JsonObject { ["data"] = new JsonArray(), ["paging"] = new JsonObject { ["page_number"] = 1, ["total_pages"] = 1 }, ["meta"] = Meta(200) }));

        g.MapGet("/patients/service_requests", (string? requisition, string? status, HttpRequest r, SandboxStore store, EhealthRegistry reg) =>
        {
            if (Guard(r, store) is { } denied) return denied;
            if (string.IsNullOrWhiteSpace(requisition)) return Render(EhOutcome.Invalid422("$.requisition: requisition is required"));
            var data = new JsonArray();
            lock (store.Gate)
                foreach (var sr in store.State.EhServiceRequests.Values.Where(s => string.Equals(s.Requisition, requisition.Trim(), StringComparison.OrdinalIgnoreCase) && (string.IsNullOrEmpty(status) || s.Status == status)))
                    data.Add(reg.ServiceRequestJson(sr));
            return Json(200, new JsonObject { ["data"] = data, ["meta"] = Meta(200), ["paging"] = new JsonObject { ["page_number"] = 1, ["page_size"] = 50, ["total_entries"] = data.Count, ["total_pages"] = 1 } });
        });
        g.MapPost("/patients/service_requests/search_by_person", async (HttpRequest r, SandboxStore store, EhealthRegistry reg) =>
        {
            if (Guard(r, store) is { } denied) return denied;
            var body = await PayModule.ReadJsonAsync(r);
            var ipn = body?["tax_id"]?.ToString();
            if (ipn is not { Length: 10 } || !ipn.All(char.IsDigit)) return Render(EhOutcome.Invalid422("$.tax_id: tax_id must be 10 digits"));
            var status = body?["status"]?.ToString();
            var data = new JsonArray();
            lock (store.Gate)
                foreach (var sr in store.State.EhServiceRequests.Values.Where(s => s.PatientIpn == ipn && (string.IsNullOrEmpty(status) || s.Status == status)).OrderBy(s => s.Requisition))
                    data.Add(reg.ServiceRequestJson(sr));
            return Json(200, new JsonObject { ["data"] = data, ["meta"] = Meta(200), ["paging"] = new JsonObject { ["page_number"] = 1, ["total_entries"] = data.Count, ["total_pages"] = 1 } });
        });
        g.MapGet("/patients/service_requests/{id}", (string id, HttpRequest r, SandboxStore store, EhealthRegistry reg) =>
        {
            if (Guard(r, store) is { } denied) return denied;
            lock (store.Gate)
                return store.State.EhServiceRequests.TryGetValue(id, out var sr) ? Json(200, new JsonObject { ["data"] = reg.ServiceRequestJson(sr), ["meta"] = Meta(200) }) : Error(404, "not_found", "Service request not found");
        });
        g.MapMethods("/patients/service_requests/{id}/actions/{action}", new[] { "PATCH" }, async (string id, string action, HttpRequest r, SandboxStore store, EhealthRegistry reg) =>
            Guard(r, store) ?? Render(reg.ServiceRequestAction(id, action, await PayModule.ReadJsonAsync(r))));

        g.MapMethods("/patients/{pid}/diagnostic_report_package", new[] { "POST", "PATCH" }, async (string pid, HttpRequest r, SandboxStore store, EhealthRegistry reg) =>
            Guard(r, store) ?? Render(reg.SubmitPackage(pid, (await PayModule.ReadJsonAsync(r))?["signed_data"]?.ToString(), cancel: HttpMethods.IsPatch(r.Method))));
        g.MapGet("/patients/{pid}/diagnostic_reports/{id}", (string pid, string id, HttpRequest r, SandboxStore store) =>
        {
            if (Guard(r, store) is { } denied) return denied;
            lock (store.Gate)
                return store.State.EhReports.TryGetValue(id, out var rep) && rep.PatientId == pid && rep.Registered
                    ? Json(200, new JsonObject { ["data"] = new JsonObject { ["id"] = rep.Id, ["status"] = rep.Status }, ["meta"] = Meta(200) })
                    : Error(404, "not_found", "Diagnostic report not found");
        });
        g.MapPost("/patients/{pid}/specimens", async (string pid, HttpRequest r, SandboxStore store, EhealthRegistry reg) =>
            Guard(r, store) ?? Render(reg.CreateSpecimen(pid, (await PayModule.ReadJsonAsync(r))?["signed_data"]?.ToString())));
        g.MapMethods("/patients/{pid}/specimens/{id}/actions/process", new[] { "PATCH" }, async (string pid, string id, HttpRequest r, SandboxStore store, EhealthRegistry reg) =>
            Guard(r, store) ?? Render(reg.ProcessSpecimen(pid, id, await PayModule.ReadJsonAsync(r))));
        g.MapGet("/patients/{pid}/specimens/{id}", (string pid, string id, HttpRequest r, SandboxStore store) =>
        {
            if (Guard(r, store) is { } denied) return denied;
            lock (store.Gate)
            {
                if (!store.State.EhSpecimens.TryGetValue(id, out var sp) || sp.PatientId != pid || !sp.Registered) return Error(404, "not_found", "Specimen not found");
                var d = new JsonObject { ["id"] = sp.Id, ["status"] = sp.Status, ["accession_identifier"] = "SP-" + sp.Id[..8].ToUpperInvariant() };
                if (sp.ReceivedTime != null) d["received_time"] = sp.ReceivedTime.Value.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");
                return Json(200, new JsonObject { ["data"] = d, ["meta"] = Meta(200) });
            }
        });
        g.MapPost("/persons", async (HttpRequest r, SandboxStore store) =>
        {
            if (Guard(r, store) is { } denied) return denied;
            var p = (await PayModule.ReadJsonAsync(r))?["person"];
            foreach (var f in new[] { "first_name", "last_name", "birth_date" })
                if (string.IsNullOrWhiteSpace(p?[f]?.ToString())) return Render(EhOutcome.Invalid422($"$.person.{f}: {f} is required"));
            EhJob job;
            lock (store.Gate)
            {
                var id = Guid.NewGuid().ToString();
                job = new EhJob { Id = Guid.NewGuid().ToString(), Kind = "person", TargetId = id, LinkEntity = "person", LinkHref = $"/persons/{id}", CreatedAt = DateTime.UtcNow };
                store.State.EhJobs[job.Id] = job;
            }
            return Render(EhOutcome.Accepted(job.Id));
        });

        g.MapGet("/jobs/{id}", (string id, HttpRequest r, SandboxStore store, EhealthRegistry reg) =>
        {
            if (Guard(r, store) is { } denied) return denied;
            var (status, job) = reg.PollJob(id);
            if (job == null) return Error(404, "not_found", "Job not found");
            if (status == "pending") return Json(200, new JsonObject { ["data"] = JobData("pending", job), ["meta"] = Meta(200) });
            if (status == "failed")
                return Json(job.FailStatus!.Value, new JsonObject
                {
                    ["data"] = new JsonObject { ["status"] = "failed", ["status_code"] = job.FailStatus.ToString(), ["error"] = new JsonObject { ["type"] = "validation_failed", ["message"] = job.FailMessage } },
                    ["meta"] = Meta(job.FailStatus.Value)
                });
            var links = new JsonArray();
            if (job.LinkEntity != null) links.Add(new JsonObject { ["entity"] = job.LinkEntity, ["href"] = job.LinkHref });
            return Json(200, new JsonObject { ["data"] = new JsonObject { ["status"] = "processed", ["eta"] = DateTime.UtcNow.ToString("O"), ["links"] = links }, ["meta"] = Meta(200) });
        });
    }

    private static JsonObject JobData(string status, EhJob job) => new()
    {
        ["status"] = status, ["eta"] = DateTime.UtcNow.AddSeconds(2).ToString("O"),
        ["links"] = new JsonArray(new JsonObject { ["entity"] = "job", ["href"] = $"/Jobs/{job.Id}" })
    };

    private sealed record ProxyIdentity(string ClientId, string UserId) { public string Session => ClientId + "|" + UserId; }

    private static ProxyIdentity? Identity(HttpRequest r)
    {
        var c = r.Headers["ClientId"].FirstOrDefault(); var u = r.Headers["UserId"].FirstOrDefault();
        return string.IsNullOrWhiteSpace(c) || string.IsNullOrWhiteSpace(u) ? null : new ProxyIdentity(c, u);
    }

    private static IResult? Guard(HttpRequest r, SandboxStore? store = null)
    {
        var id = Identity(r);
        if (id == null) return Malformed();
        if (r.Headers.Authorization.Count > 0) return Error(400, "request_malformed", "Authorization header is not expected: the proxy holds the user's eHealth token");
        if (store != null && r.HttpContext.RequestServices.GetRequiredService<SandboxOptions>().Ehealth.RequireSession)
            lock (store.Gate) if (!store.State.EhSessions.Contains(id.Session)) return Error(401, "token_not_found", "Token not found: user is not signed in to eHealth");
        return null;
    }

    private static IResult Malformed() => Error(400, "request_malformed", "Headers ClientId and UserId are required");

    public static IResult Render(EhOutcome o)
    {
        if (o.Ok)
            return o.JobId != null
                ? Json(200, new JsonObject { ["data"] = JobData("pending", new EhJob { Id = o.JobId }), ["meta"] = Meta(200) })
                : Json(200, new JsonObject { ["data"] = o.Data?.DeepClone(), ["meta"] = Meta(200) });
        var error = new JsonObject { ["type"] = o.ErrorType, ["message"] = o.Message };
        if (o.Invalid is { Count: > 0 })
            error["invalid"] = new JsonArray(o.Invalid.Select(e =>
            {
                var i = e.IndexOf(": ", StringComparison.Ordinal);
                return (JsonNode)new JsonObject { ["entry"] = i > 0 ? e[..i] : "$", ["entry_type"] = "json_data_property", ["rules"] = new JsonArray(new JsonObject { ["description"] = i > 0 ? e[(i + 2)..] : e, ["rule"] = "invalid" }) };
            }).ToArray());
        return Envelope(o.Http, error);
    }

    private static JsonObject Meta(int code) => new() { ["code"] = code, ["type"] = "object", ["request_id"] = "req-" + Guid.NewGuid().ToString("N")[..12], ["url"] = "sandbox" };

    private static IResult Json(int code, JsonNode node) => Results.Content(node.ToJsonString(), "application/json", Encoding.UTF8, code);

    private static IResult Envelope(int code, JsonObject error) => Json(code, new JsonObject
    {
        ["HasException"] = true, ["InternalMessage"] = error["message"]?.ToString(), ["StatusCode"] = code,
        ["EhealthResponse"] = new JsonObject { ["error"] = error, ["meta"] = Meta(code) }
    });

    public static IResult Error(int code, string type, string message) => Envelope(code, new JsonObject { ["type"] = type, ["message"] = message });
}
