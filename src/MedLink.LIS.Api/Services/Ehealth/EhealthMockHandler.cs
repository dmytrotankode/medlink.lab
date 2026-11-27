using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Ehealth;

public sealed class EhealthMockState
{
    public sealed class MockServiceRequest
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Requisition { get; set; } = "";
        public string Status { get; set; } = "active";
        public string Category { get; set; } = "laboratory_procedure";
        public string? PatientId { get; set; }
        public string? ServiceCode { get; set; }
        public string? ServiceName { get; set; }
        public DateTime? ExpirationDate { get; set; } = DateTime.UtcNow.AddDays(30);
        public string? ProgramId { get; set; }
        public string? ProgramProcessingStatus { get; set; }
        public string? UsedByLegalEntity { get; set; }
        public string? UsedByEmployee { get; set; }
        public string? CompletedWithId { get; set; }
        public decimal Quantity { get; set; } = 1;
        public decimal RemainingQuantity { get; set; } = 1;
        public string? IdentityLastName { get; set; }
        public string? IdentityGender { get; set; }
        public string? PatientIpn { get; set; }
    }

    public sealed class MockReport
    {
        public string Id { get; set; } = "";
        public string PatientId { get; set; } = "";
        public string Status { get; set; } = "final";
        public string? ServiceRequestId { get; set; }
        public List<string> ObservationIds { get; set; } = new();
        public bool Registered { get; set; }
        public string PackageJson { get; set; } = "";
    }

    public sealed class MockSpecimen
    {
        public string Id { get; set; } = "";
        public string PatientId { get; set; } = "";
        public string Status { get; set; } = "available";
        public bool Registered { get; set; }
        public DateTime? ReceivedTime { get; set; }
        public string PackageJson { get; set; } = "";
    }

    public sealed class MockPerson
    {
        public string Id { get; set; } = "";
        public string TaxId { get; set; } = "";
        public string Json { get; set; } = "";
    }

    public sealed class MockJob
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N")[..22];
        public int PollsLeft { get; set; }
        public int? FailStatus { get; set; }
        public string? FailMessage { get; set; }
        public List<string> FailInvalid { get; set; } = new();
        public Action? Apply { get; set; }
        public bool Applied { get; set; }
        public string? LinkEntity { get; set; }
        public string? LinkHref { get; set; }
        public string Kind { get; set; } = "";
    }

    public sealed class MockFailure
    {
        public string Method { get; set; } = "";
        public string PathContains { get; set; } = "";
        public int Status { get; set; }
        public string? Message { get; set; }
        public int Times { get; set; } = 1;
    }

    public sealed class QueuedJobFailure
    {
        public string Kind { get; set; } = "";
        public int Status { get; set; } = 422;
        public string Message { get; set; } = "";
        public List<string> Invalid { get; set; } = new();
        public int Times { get; set; } = 1;
    }

    private readonly object _gate = new();
    public ConcurrentDictionary<string, bool> Sessions { get; } = new();
    public ConcurrentQueue<string> Identities { get; } = new();
    public static string SessionKey(string clientId, string userId) => clientId + "|" + userId;
    public void GrantSession(string clientId, string userId) => Sessions[SessionKey(clientId, userId)] = true;
    public sealed class Registry
    {
        public ConcurrentDictionary<string, MockServiceRequest> ServiceRequests { get; } = new();
        public ConcurrentDictionary<string, MockReport> Reports { get; } = new();
        public ConcurrentDictionary<string, MockSpecimen> Specimens { get; } = new();
        public ConcurrentDictionary<string, MockPerson> Persons { get; } = new();

        public MockServiceRequest Register(MockServiceRequest sr) { ServiceRequests[sr.Id] = sr; return sr; }

        public MockServiceRequest Register(string requisition, string? patientId = null, string? serviceCode = null, string? programId = null, string? lastName = null, string? id = null)
            => Register(new MockServiceRequest { Id = id ?? Guid.NewGuid().ToString(), Requisition = requisition, PatientId = patientId, ServiceCode = serviceCode, ProgramId = programId, IdentityLastName = lastName });
    }

    private readonly ConcurrentDictionary<string, Registry> _registries = new();
    public Registry For(string? tenantId) => _registries.GetOrAdd(tenantId ?? "", _ => new Registry());
    public ConcurrentDictionary<string, MockServiceRequest> ServiceRequests => For(null).ServiceRequests;
    public ConcurrentDictionary<string, MockReport> Reports => For(null).Reports;
    public ConcurrentDictionary<string, MockSpecimen> Specimens => For(null).Specimens;
    public ConcurrentDictionary<string, MockJob> Jobs { get; } = new();
    private readonly List<MockFailure> _failures = new();
    private readonly List<QueuedJobFailure> _jobFailures = new();
    public int JobPendingPolls { get; set; } = 1;
    public bool Seeded { get; set; }
    public ConcurrentQueue<string> Calls { get; } = new();

    public MockServiceRequest Register(MockServiceRequest sr) => For(null).Register(sr);

    public MockServiceRequest Register(string requisition, string? patientId = null, string? serviceCode = null, string? programId = null, string? lastName = null, string? id = null)
        => For(null).Register(requisition, patientId, serviceCode, programId, lastName, id);

    public void QueueFailure(string method, string pathContains, int status, string? message = null, int times = 1)
    { lock (_gate) _failures.Add(new MockFailure { Method = method, PathContains = pathContains, Status = status, Message = message, Times = times }); }

    public void QueueJobFailure(string kind, int status, string message, IEnumerable<string>? invalid = null, int times = 1)
    { lock (_gate) _jobFailures.Add(new QueuedJobFailure { Kind = kind, Status = status, Message = message, Invalid = invalid?.ToList() ?? new(), Times = times }); }

    internal MockFailure? TakeFailure(string method, string path)
    {
        lock (_gate)
        {
            var f = _failures.FirstOrDefault(x => (x.Method == "" || x.Method.Equals(method, StringComparison.OrdinalIgnoreCase)) && path.Contains(x.PathContains, StringComparison.OrdinalIgnoreCase));
            if (f == null) return null;
            if (--f.Times <= 0) _failures.Remove(f);
            return f;
        }
    }

    internal QueuedJobFailure? TakeJobFailure(string kind)
    {
        lock (_gate)
        {
            var f = _jobFailures.FirstOrDefault(x => x.Kind == kind);
            if (f == null) return null;
            if (--f.Times <= 0) _jobFailures.Remove(f);
            return f;
        }
    }

    public void Reset()
    {
        _registries.Clear(); Jobs.Clear(); Sessions.Clear();
        lock (_gate) { _failures.Clear(); _jobFailures.Clear(); }
        while (Calls.TryDequeue(out _)) { }
        while (Identities.TryDequeue(out _)) { }
    }
}

public sealed class EhealthMockHandler : HttpMessageHandler
{
    private static readonly Regex ActionRx = new(@"/patients/service_requests/(?<id>[^/]+)/actions/(?<action>use|release|complete|process)$", RegexOptions.Compiled);
    private static readonly Regex SearchRx = new(@"/patients/service_requests$", RegexOptions.Compiled);
    private static readonly Regex DetailsRx = new(@"/patients/service_requests/(?<id>[^/]+)$", RegexOptions.Compiled);
    private static readonly Regex AuthLinkRx = new(@"/auth/EhealthUILink/(?<role>[^/]+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex PackageRx = new(@"/patients/(?<pid>[^/]+)/diagnostic_report_package$", RegexOptions.Compiled);
    private static readonly Regex ReportRx = new(@"/patients/(?<pid>[^/]+)/diagnostic_reports/(?<id>[^/]+)$", RegexOptions.Compiled);
    private static readonly Regex JobRx = new(@"/jobs/(?<id>[^/]+)$", RegexOptions.Compiled);
    private static readonly Regex SpecimensRx = new(@"/patients/(?<pid>[^/]+)/specimens$", RegexOptions.Compiled);
    private static readonly Regex SpecimenRx = new(@"/patients/(?<pid>[^/]+)/specimens/(?<id>[^/]+)$", RegexOptions.Compiled);
    private static readonly Regex SpecimenProcessRx = new(@"/patients/(?<pid>[^/]+)/specimens/(?<id>[^/]+)/actions/process$", RegexOptions.Compiled);

    private readonly EhealthMockState _state;
    private readonly IServiceScopeFactory? _scopes;
    private readonly EhealthOptions _options;
    private readonly ITenantContext? _tenant;
    private static readonly SemaphoreSlim SeedGate = new(1, 1);

    public EhealthMockHandler(EhealthMockState state, EhealthOptions options, IServiceScopeFactory? scopes = null, ITenantContext? tenant = null)
    {
        _state = state; _options = options; _scopes = scopes; _tenant = tenant;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var path = request.RequestUri!.AbsolutePath;
        var method = request.Method.Method;
        _state.Calls.Enqueue($"{method} {path}");
        var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
        JsonNode? body = null;
        if (request.Content != null)
        {
            var text = await request.Content.ReadAsStringAsync(ct);
            if (!string.IsNullOrWhiteSpace(text)) { try { body = JsonNode.Parse(text); } catch (System.Text.Json.JsonException) { return Error(HttpStatusCode.BadRequest, "invalid_json", "Request body is not valid JSON"); } }
        }

        var clientId = request.Headers.TryGetValues("ClientId", out var cv) ? cv.FirstOrDefault() : null;
        var userId = request.Headers.TryGetValues("UserId", out var uv) ? uv.FirstOrDefault() : null;
        _state.Identities.Enqueue($"{method} {path} | {clientId} | {userId}");
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(userId))
            return Error(HttpStatusCode.BadRequest, "request_malformed", "Headers ClientId and UserId are required");
        if (request.Headers.Authorization != null)
            return Error(HttpStatusCode.BadRequest, "request_malformed", "Authorization header is not expected: the proxy holds the user's eHealth token");
        var session = EhealthMockState.SessionKey(clientId, userId);
        var isAuthPath = path.Contains("/auth", StringComparison.OrdinalIgnoreCase);

        if (_state.TakeFailure(method, path) is { } fail)
            return fail.Status == 403 ? Error(HttpStatusCode.Forbidden, "forbidden", fail.Message ?? "Missing allowances: " + path)
                : Error((HttpStatusCode)fail.Status, fail.Status >= 500 ? "internal_error" : "request_failed", fail.Message ?? "Injected failure");

        if (isAuthPath) return Auth(method, path, session, body);
        var isDictionary = path.EndsWith("/dictionaries") || path.Contains("/dictionaries/");
        if (!isDictionary && _options.Mock.RequireSession && !_state.Sessions.ContainsKey(session))
            return Error(HttpStatusCode.Unauthorized, "token_not_found", "Token not found: user is not signed in to eHealth");

        var reg = _state.For(_tenant?.TenantId);
        await SeedOnMissAsync(reg, method, path, query["requisition"]);

        if (method == "GET" && isDictionary) return Json(HttpStatusCode.OK, new JsonObject { ["data"] = new JsonArray(), ["meta"] = Meta(200) });
        if (method == "GET" && path.EndsWith("/equipments")) return Json(HttpStatusCode.OK, new JsonObject { ["data"] = new JsonArray(), ["paging"] = new JsonObject { ["page_number"] = 1, ["total_pages"] = 1 }, ["meta"] = Meta(200) });
        if (method == "GET" && SearchRx.IsMatch(path)) return Search(reg, query["requisition"], query["status"]);
        if (method == "POST" && path.EndsWith("/" + EhealthClient.PatientSearchPath)) return SearchByPerson(reg, body);
        if (method == "POST" && path.EndsWith("/persons")) return CreatePerson(reg, body);
        if (method == "POST" && SpecimensRx.Match(path) is { Success: true } spc) return CreateSpecimen(reg, spc.Groups["pid"].Value, body);
        if (method == "PATCH" && SpecimenProcessRx.Match(path) is { Success: true } spp) return ProcessSpecimen(reg, spp.Groups["pid"].Value, spp.Groups["id"].Value, body);
        if (method == "GET" && SpecimenRx.Match(path) is { Success: true } spg) return GetSpecimen(reg, spg.Groups["pid"].Value, spg.Groups["id"].Value);
        if (method == "GET" && DetailsRx.Match(path) is { Success: true } dm)
            return reg.ServiceRequests.TryGetValue(dm.Groups["id"].Value, out var found)
                ? Json(HttpStatusCode.OK, new JsonObject { ["data"] = ToJson(found), ["meta"] = Meta(200) })
                : Error(HttpStatusCode.NotFound, "not_found", "Service request not found");
        var m = ActionRx.Match(path);
        if (method == "PATCH" && m.Success) return ServiceRequestAction(reg, m.Groups["id"].Value, m.Groups["action"].Value, body);
        var jm = JobRx.Match(path);
        if (method == "GET" && jm.Success) return PollJob(jm.Groups["id"].Value);
        var pm = PackageRx.Match(path);
        if (pm.Success && (method == "POST" || method == "PATCH")) return Package(reg, pm.Groups["pid"].Value, body, cancel: method == "PATCH");
        var rm = ReportRx.Match(path);
        if (method == "GET" && rm.Success) return GetReport(reg, rm.Groups["pid"].Value, rm.Groups["id"].Value);

        return Error(HttpStatusCode.NotFound, "not_found", $"Mock eHealth: endpoint {method} {path} is not emulated");
    }

    private HttpResponseMessage Search(EhealthMockState.Registry reg, string? requisition, string? status)
    {
        if (string.IsNullOrWhiteSpace(requisition)) return Invalid("$.requisition", "required", "requisition is required");
        var data = new JsonArray();
        foreach (var sr in reg.ServiceRequests.Values.Where(s => s.Requisition == requisition && (string.IsNullOrEmpty(status) || s.Status == status)))
            data.Add(ToJson(sr));
        return Json(HttpStatusCode.OK, new JsonObject
        {
            ["data"] = data, ["meta"] = Meta(200),
            ["paging"] = new JsonObject { ["page_number"] = 1, ["page_size"] = _options.PageSize, ["total_entries"] = data.Count, ["total_pages"] = 1 }
        });
    }

    private HttpResponseMessage SearchByPerson(EhealthMockState.Registry reg, JsonNode? body)
    {
        var ipn = body?["tax_id"]?.GetValue<string>();
        if (!EhealthReferralLookup.IsValidIpn(ipn)) return Invalid("$.tax_id", "format", "tax_id must be 10 digits");
        var status = body?["status"]?.GetValue<string>();
        var data = new JsonArray();
        foreach (var sr in reg.ServiceRequests.Values.Where(s => s.PatientIpn == ipn && (string.IsNullOrEmpty(status) || s.Status == status)).OrderBy(s => s.Requisition))
            data.Add(ToJson(sr));
        return Json(HttpStatusCode.OK, new JsonObject { ["data"] = data, ["meta"] = Meta(200), ["paging"] = new JsonObject { ["page_number"] = 1, ["total_entries"] = data.Count, ["total_pages"] = 1 } });
    }

    // persons (двійник контракту пакета 3.6; у проксі немає — вимога до команди проксі)
    private HttpResponseMessage CreatePerson(EhealthMockState.Registry reg, JsonNode? body)
    {
        var p = body?["person"];
        if (p == null) return Invalid("$.person", "required", "person is required");
        foreach (var f in new[] { "first_name", "last_name", "birth_date" })
            if (string.IsNullOrWhiteSpace(p[f]?.ToString())) return Invalid("$.person." + f, "required", f + " is required");
        var tax = p["tax_id"]?.ToString();
        if (!string.IsNullOrWhiteSpace(tax) && !EhealthReferralLookup.IsValidIpn(tax)) return Invalid("$.person.tax_id", "invalid", "tax_id must be 10 digits");
        var existing = string.IsNullOrWhiteSpace(tax) ? null : reg.Persons.Values.FirstOrDefault(x => x.TaxId == tax);
        var person = existing ?? new EhealthMockState.MockPerson { Id = Guid.NewGuid().ToString(), TaxId = tax ?? "", Json = p.ToJsonString() };
        return Accepted(NewJob("person", () => reg.Persons[person.Id] = person, "person", $"/persons/{person.Id}"));
    }

    private HttpResponseMessage CreateSpecimen(EhealthMockState.Registry reg, string patientId, JsonNode? body)
    {
        var signed = body?["signed_data"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(signed)) return Invalid("$.signed_data", "required", "signed_data is required");
        if (!CadesInspector.Inspect(signed).Valid) return Invalid("$.signed_data", "invalid", "Signature is not CAdES-X Long");
        var content = CadesInspector.TryExtractContent(signed);
        if (content == null) return Invalid("$.signed_data", "invalid", "Signed content cannot be extracted");
        JsonNode? sp;
        try { sp = JsonNode.Parse(Encoding.UTF8.GetString(content)); }
        catch (System.Text.Json.JsonException) { return Invalid("$.signed_data", "invalid", "Signed content is not valid JSON"); }
        var errors = EhealthSpecimenContract.Validate(sp);
        if (errors.Count > 0) return InvalidMany(errors);
        var id = sp!["id"]!.GetValue<string>();
        if (reg.Specimens.ContainsKey(id)) return Error(HttpStatusCode.Conflict, "request_conflict", "Specimen with this id already exists");
        if (sp["request"] is JsonArray rq)
            foreach (var r in rq)
                if (Ident(r) is { } srId && !reg.ServiceRequests.ContainsKey(srId)) return Invalid("$.request", "not_found", "Service request not found");
        var spec = new EhealthMockState.MockSpecimen { Id = id, PatientId = patientId, PackageJson = sp.ToJsonString() };
        reg.Specimens[id] = spec;
        return Accepted(NewJob("specimen", () => spec.Registered = true, "specimen", $"/patients/{patientId}/specimens/{id}", onFail: () => reg.Specimens.TryRemove(id, out _)));
    }

    private HttpResponseMessage ProcessSpecimen(EhealthMockState.Registry reg, string patientId, string id, JsonNode? body)
    {
        if (!reg.Specimens.TryGetValue(id, out var sp) || sp.PatientId != patientId || !sp.Registered) return Error(HttpStatusCode.NotFound, "not_found", "Specimen not found");
        var rt = body?["received_time"]?.GetValue<string>();
        if (rt == null || !DateTime.TryParse(rt, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var when))
            return Invalid("$.received_time", "required", "received_time is required (ISO 8601)");
        if (sp.Status != "available") return Error(HttpStatusCode.Conflict, "request_conflict", $"Specimen is {sp.Status}");
        return Accepted(NewJob("specimen_process", () => sp.ReceivedTime = when, "specimen", $"/patients/{patientId}/specimens/{id}"));
    }

    private HttpResponseMessage GetSpecimen(EhealthMockState.Registry reg, string patientId, string id)
    {
        if (!reg.Specimens.TryGetValue(id, out var sp) || sp.PatientId != patientId || !sp.Registered) return Error(HttpStatusCode.NotFound, "not_found", "Specimen not found");
        var d = new JsonObject { ["id"] = sp.Id, ["status"] = sp.Status, ["accession_identifier"] = "SP-" + sp.Id[..8].ToUpperInvariant() };
        if (sp.ReceivedTime != null) d["received_time"] = sp.ReceivedTime.Value.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");
        return Json(HttpStatusCode.OK, new JsonObject { ["data"] = d, ["meta"] = Meta(200) });
    }

    private static JsonObject ToJson(EhealthMockState.MockServiceRequest sr)
    {
        var o = new JsonObject
        {
            ["id"] = sr.Id, ["requisition"] = sr.Requisition, ["status"] = sr.Status,
            ["category"] = EhealthRef.Coding("eHealth/SNOMED/service_request_categories", sr.Category),
            ["subject"] = EhealthRef.Identifier("patient", sr.PatientId ?? ""),
            ["code"] = EhealthRef.Identifier("service", sr.ServiceCode ?? ""),
            ["expiration_date"] = sr.ExpirationDate?.ToString("yyyy-MM-dd"),
            ["quantity"] = new JsonObject { ["value"] = sr.Quantity },
            ["remaining_quantity"] = sr.RemainingQuantity,
            ["identity"] = new JsonObject { ["last_name"] = sr.IdentityLastName, ["gender"] = sr.IdentityGender }
        };
        if (sr.ServiceName != null) o["code"]!["display_value"] = sr.ServiceName;
        if (sr.UsedByLegalEntity != null) o["used_by_legal_entity"] = EhealthRef.Identifier("legal_entity", sr.UsedByLegalEntity);
        if (sr.ProgramId != null) { o["program"] = EhealthRef.Identifier("medical_program", sr.ProgramId); o["program_processing_status"] = sr.ProgramProcessingStatus ?? "new"; }
        return o;
    }

    private HttpResponseMessage ServiceRequestAction(EhealthMockState.Registry reg, string id, string action, JsonNode? body)
    {
        if (!reg.ServiceRequests.TryGetValue(id, out var sr)) return Error(HttpStatusCode.NotFound, "not_found", "Service request not found");
        switch (action)
        {
            case "use":
            {
                var le = Ident(body?["used_by_legal_entity"]);
                if (le == null) return Invalid("$.used_by_legal_entity", "required", "used_by_legal_entity is required");
                if (Ident(body?["used_by_employee"]) == null) return Invalid("$.used_by_employee", "required", "used_by_employee is required");
                if (sr.ProgramId != null && Ident(body?["program"]) == null) return Invalid("$.program", "required", "program is required for service request with program");
                if (sr.Status != "active") return Error(HttpStatusCode.Conflict, "request_conflict", $"Service request is {sr.Status}");
                if (sr.UsedByLegalEntity != null && sr.UsedByLegalEntity != le) return Error(HttpStatusCode.Conflict, "request_conflict", "Service request is already used by another legal entity");
                sr.UsedByLegalEntity = le; sr.UsedByEmployee = Ident(body?["used_by_employee"]);
                if (sr.ProgramId != null) sr.ProgramProcessingStatus = "in_progress";
                return Accepted(NewJob("use", () => { }, null, null));
            }
            case "release":
                if (sr.Status != "active") return Error(HttpStatusCode.Conflict, "request_conflict", $"Service request is {sr.Status}");
                if (sr.UsedByLegalEntity == null) return Error(HttpStatusCode.Conflict, "request_conflict", "Service request is not used");
                sr.UsedByLegalEntity = null; sr.UsedByEmployee = null;
                if (sr.ProgramId != null) sr.ProgramProcessingStatus = "new";
                return Accepted(NewJob("release", () => { }, null, null));
            case "complete":
            {
                var cw = body?["completed_with"]?["identifier"];
                var cwType = cw?["type"]?["coding"]?[0]?["code"]?.GetValue<string>();
                var cwId = cw?["value"]?.GetValue<string>();
                if (cwId == null) return Invalid("$.completed_with", "required", "completed_with is required");
                if (sr.Status != "active") return Error(HttpStatusCode.Conflict, "request_conflict", $"Service request is {sr.Status}");
                if (cwType == "diagnostic_report")
                {
                    if (!reg.Reports.TryGetValue(cwId, out var rep) || !rep.Registered || rep.Status != "final" || rep.ServiceRequestId != sr.Id)
                        return Invalid("$.completed_with", "not_found", "Diagnostic report referencing this service request was not found");
                }
                if (sr.ProgramId != null)
                {
                    if (sr.UsedByLegalEntity == null) return Error(HttpStatusCode.Conflict, "request_conflict", "Service request with program must be used before completion");
                    if (Ident(body?["program_service"]) == null) return Invalid("$.program_service", "required", "program_service is required for service request with program");
                }
                return Accepted(NewJob("complete", () => { sr.Status = "completed"; sr.CompletedWithId = cwId; sr.RemainingQuantity = 0; if (sr.ProgramId != null) sr.ProgramProcessingStatus = "completed"; }, "service_request", $"/patients/service_requests/{sr.Id}"));
            }
            default:
                return Error(HttpStatusCode.Gone, "deprecated", "Endpoint is deprecated and is not emulated");
        }
    }

    private static string? Ident(JsonNode? n) => n?["identifier"]?["value"]?.GetValue<string>();

    private HttpResponseMessage Package(EhealthMockState.Registry reg, string patientId, JsonNode? body, bool cancel)
    {
        var signed = body?["signed_data"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(signed)) return Invalid("$.signed_data", "required", "signed_data is required");
        var insp = CadesInspector.Inspect(signed);
        if (!insp.Valid) return Invalid("$.signed_data", "invalid", string.Join("; ", insp.Errors));
        var content = CadesInspector.TryExtractContent(signed);
        if (content == null) return Invalid("$.signed_data", "invalid", "Signed content cannot be extracted");
        if (content.Length >= 3 && content[0] == 0xEF && content[1] == 0xBB && content[2] == 0xBF) return Invalid("$.signed_data", "invalid", "Signed content must not contain BOM");
        JsonNode? package;
        try { package = JsonNode.Parse(Encoding.UTF8.GetString(content)); }
        catch (System.Text.Json.JsonException) { return Invalid("$.signed_data", "invalid", "Signed content is not valid JSON"); }
        var errors = EhealthPackageContract.Validate(package, cancel);
        if (errors.Count > 0) return InvalidMany(errors);

        var dr = package!["diagnostic_report"]!;
        var drId = dr["id"]!.GetValue<string>();
        var obsIds = (package["observations"] as JsonArray ?? new JsonArray()).Select(o => o!["id"]!.GetValue<string>()).ToList();

        if (!cancel)
        {
            if (reg.Reports.ContainsKey(drId)) return Error(HttpStatusCode.Conflict, "request_conflict", "Diagnostic report with this id already exists");
            string? srId = null;
            if (dr["based_on"] != null)
            {
                srId = Ident(dr["based_on"]);
                if (srId == null || !reg.ServiceRequests.TryGetValue(srId, out var sr)) return Invalid("$.diagnostic_report.based_on", "not_found", "Service request not found");
                if (sr.Status != "active") return Error(HttpStatusCode.Conflict, "request_conflict", $"Service request is {sr.Status}");
            }
            var rep = new EhealthMockState.MockReport { Id = drId, PatientId = patientId, ServiceRequestId = srId, ObservationIds = obsIds, PackageJson = package.ToJsonString() };
            reg.Reports[drId] = rep;
            return Accepted(NewJob(cancel ? "cancel" : "submit", () => rep.Registered = true, "diagnostic_report", $"/patients/{patientId}/diagnostic_reports/{drId}", onFail: () => reg.Reports.TryRemove(drId, out _)));
        }
        else
        {
            if (!reg.Reports.TryGetValue(drId, out var rep) || rep.PatientId != patientId) return Error(HttpStatusCode.NotFound, "not_found", "Diagnostic report not found");
            if (!rep.Registered || rep.Status != "final") return Error(HttpStatusCode.Conflict, "request_conflict", $"Diagnostic report is {rep.Status}");
            if (!rep.ObservationIds.OrderBy(x => x).SequenceEqual(obsIds.OrderBy(x => x))) return Invalid("$.observations", "invalid", "Cancel package must contain all observations of the diagnostic report");
            return Accepted(NewJob("cancel", () => rep.Status = "entered_in_error", "diagnostic_report", $"/patients/{patientId}/diagnostic_reports/{drId}"));
        }
    }

    private HttpResponseMessage GetReport(EhealthMockState.Registry reg, string patientId, string id)
    {
        if (!reg.Reports.TryGetValue(id, out var rep) || rep.PatientId != patientId || !rep.Registered) return Error(HttpStatusCode.NotFound, "not_found", "Diagnostic report not found");
        return Json(HttpStatusCode.OK, new JsonObject { ["data"] = new JsonObject { ["id"] = rep.Id, ["status"] = rep.Status }, ["meta"] = Meta(200) });
    }

    private EhealthMockState.MockJob NewJob(string kind, Action apply, string? linkEntity, string? linkHref, Action? onFail = null)
    {
        var job = new EhealthMockState.MockJob { Kind = kind, PollsLeft = _state.JobPendingPolls, Apply = apply, LinkEntity = linkEntity, LinkHref = linkHref };
        if (_state.TakeJobFailure(kind) is { } f) { job.FailStatus = f.Status; job.FailMessage = f.Message; job.FailInvalid = f.Invalid; job.Apply = onFail; }
        _state.Jobs[job.Id] = job;
        return job;
    }

    private HttpResponseMessage Accepted(EhealthMockState.MockJob job) => Json(HttpStatusCode.OK, new JsonObject
    {
        ["data"] = new JsonObject
        {
            ["status"] = "pending", ["eta"] = DateTime.UtcNow.AddSeconds(2).ToString("O"),
            ["links"] = new JsonArray(new JsonObject { ["entity"] = "job", ["href"] = $"/Jobs/{job.Id}" })
        },
        ["meta"] = Meta(200)
    });

    private HttpResponseMessage Auth(string method, string path, string session, JsonNode? body)
    {
        var link = AuthLinkRx.Match(path);
        if (method == "GET" && link.Success)
        {
            var clientId = session.Split('|')[0];
            return Json(HttpStatusCode.OK, new JsonObject
            {
                ["scopes"] = "service_request:read service_request:use service_request:complete diagnostic_report:write job:read",
                ["client_id"] = clientId,
                ["redirect_uri"] = string.IsNullOrWhiteSpace(_options.Proxy.RedirectUri) ? "http://localhost/ehealth/callback" : _options.Proxy.RedirectUri
            });
        }
        if (method == "POST" && path.EndsWith("/auth"))
        {
            var code = body?["code"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(body?["role_name"]?.GetValue<string>()))
                return Error(HttpStatusCode.BadRequest, "request_malformed", "code and role_name are required");
            if (!code.StartsWith("mock-", StringComparison.Ordinal))
                return Error(HttpStatusCode.Unauthorized, "invalid_grant", "Authorization code is invalid or expired");
            _state.Sessions[session] = true;
            return Json(HttpStatusCode.OK, new JsonObject { ["authorized"] = true });
        }
        if (method == "GET" && path.EndsWith("/auth/hasAccessToken"))
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_state.Sessions.ContainsKey(session) ? "true" : "false", new UTF8Encoding(false), "application/json") };
        if (method == "GET" && path.EndsWith("/auth/update"))
            return _state.Sessions.ContainsKey(session) ? Json(HttpStatusCode.OK, new JsonObject { ["updated"] = true }) : Error(HttpStatusCode.Unauthorized, "token_not_found", "Token not found: user is not signed in to eHealth");
        if (method == "GET" && path.EndsWith("/auth/logout"))
        {
            _state.Sessions.TryRemove(session, out _);
            return Json(HttpStatusCode.OK, new JsonObject { ["loggedOut"] = true });
        }
        return Error(HttpStatusCode.NotFound, "not_found", $"Mock proxy: auth endpoint {method} {path} is not emulated");
    }

    private HttpResponseMessage PollJob(string id)
    {
        if (!_state.Jobs.TryGetValue(id, out var job)) return Error(HttpStatusCode.NotFound, "not_found", "Job not found");
        lock (job)
        {
            if (job.PollsLeft > 0)
            {
                job.PollsLeft--;
                return Json(HttpStatusCode.OK, new JsonObject
                {
                    ["data"] = new JsonObject { ["status"] = "pending", ["eta"] = DateTime.UtcNow.AddSeconds(2).ToString("O"), ["links"] = new JsonArray(new JsonObject { ["entity"] = "job", ["href"] = $"/Jobs/{job.Id}" }) },
                    ["meta"] = Meta(200)
                });
            }
            if (!job.Applied) { job.Applied = true; job.Apply?.Invoke(); }
            if (job.FailStatus != null)
            {
                var err = new JsonObject { ["type"] = job.FailStatus == 409 ? "request_conflict" : "validation_failed", ["message"] = job.FailMessage };
                if (job.FailInvalid.Count > 0) err["invalid"] = new JsonArray(job.FailInvalid.Select(x => (JsonNode)new JsonObject { ["entry"] = x, ["rules"] = new JsonArray(new JsonObject { ["description"] = "invalid" }) }).ToArray());
                return Json((HttpStatusCode)job.FailStatus, new JsonObject
                {
                    ["data"] = new JsonObject { ["status"] = "failed", ["status_code"] = job.FailStatus.ToString(), ["eta"] = DateTime.UtcNow.ToString("O"), ["error"] = err },
                    ["meta"] = Meta(job.FailStatus.Value)
                });
            }
            var links = new JsonArray();
            if (job.LinkEntity != null) links.Add(new JsonObject { ["entity"] = job.LinkEntity, ["href"] = job.LinkHref });
            return Json(HttpStatusCode.OK, new JsonObject
            {
                ["data"] = new JsonObject { ["status"] = "processed", ["eta"] = DateTime.UtcNow.ToString("O"), ["links"] = links },
                ["meta"] = Meta(200)
            });
        }
    }

    private async Task SeedOnMissAsync(EhealthMockState.Registry reg, string method, string path, string? requisition)
    {
        if (!_options.Mock.SeedFromMirror || _scopes == null || string.IsNullOrEmpty(_tenant?.TenantId)) return;
        string? number = null, srId = null;
        if (method == "GET" && SearchRx.IsMatch(path)) number = requisition;
        else if (method == "PATCH" && ActionRx.Match(path) is { Success: true } m) srId = m.Groups["id"].Value;
        else if (method == "GET" && DetailsRx.Match(path) is { Success: true } dm) srId = dm.Groups["id"].Value;
        if (string.IsNullOrWhiteSpace(number) && string.IsNullOrWhiteSpace(srId)) return;
        if (number != null && reg.ServiceRequests.Values.Any(s => s.Requisition == number)) return;
        if (srId != null && reg.ServiceRequests.ContainsKey(srId)) return;

        await SeedGate.WaitAsync();
        try
        {
            if (number != null && reg.ServiceRequests.Values.Any(s => s.Requisition == number)) return;
            if (srId != null && reg.ServiceRequests.ContainsKey(srId)) return;
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var r = await db.RunInTenantAsync(async () =>
            {
                var q = db.Referrals.AsNoTracking().Include(x => x.ServiceCatalogService).Include(x => x.PatientCard).Include(x => x.Status).Where(x => x.RecordState != RecordStates.Deleted && x.RefNumber != null);
                return number != null ? await q.FirstOrDefaultAsync(x => x.RefNumber == number) : await q.FirstOrDefaultAsync(x => x.EhealthId == srId || x.Id == srId);
            });
            if (r == null) return;
            var id = r.EhealthId ?? r.Id;
            if (reg.ServiceRequests.ContainsKey(id)) return;
            reg.Register(new EhealthMockState.MockServiceRequest
            {
                Id = id, Requisition = r.RefNumber!, PatientId = r.PatientCardId, ServiceCode = r.ServiceCatalogService?.Code, ServiceName = r.ServiceCatalogService?.Name,
                ExpirationDate = r.ExpirationDate, IdentityLastName = r.PatientCard?.Caption?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(),
                Status = r.Status?.Code is "completed" or "recalled" ? r.Status.Code : "active"
            });
        }
        finally { SeedGate.Release(); }
    }

    private static JsonObject Meta(int code) => new() { ["code"] = code, ["type"] = "object", ["request_id"] = "req-" + Guid.NewGuid().ToString("N")[..12], ["url"] = "mock" };

    private static HttpResponseMessage Json(HttpStatusCode code, JsonNode node) =>
        new(code) { Content = new StringContent(node.ToJsonString(), new UTF8Encoding(false), "application/json") };

    private static HttpResponseMessage Envelope(HttpStatusCode code, JsonObject error) =>
        Json(code, new JsonObject
        {
            ["HasException"] = true, ["InternalMessage"] = error["message"]?.GetValue<string>(), ["StatusCode"] = (int)code,
            ["EhealthResponse"] = new JsonObject { ["error"] = error, ["meta"] = Meta((int)code) }
        });

    private static HttpResponseMessage Error(HttpStatusCode code, string type, string message) =>
        Envelope(code, new JsonObject { ["type"] = type, ["message"] = message });

    private static HttpResponseMessage Invalid(string entry, string rule, string description) => InvalidMany(new[] { $"{entry}: {description}" });

    private static HttpResponseMessage InvalidMany(IEnumerable<string> errors)
    {
        var invalid = new JsonArray();
        foreach (var e in errors)
        {
            var i = e.IndexOf(": ", StringComparison.Ordinal);
            var entry = i > 0 ? e[..i] : "$"; var descr = i > 0 ? e[(i + 2)..] : e;
            invalid.Add(new JsonObject { ["entry"] = entry, ["entry_type"] = "json_data_property", ["rules"] = new JsonArray(new JsonObject { ["description"] = descr, ["rule"] = "invalid" }) });
        }
        return Envelope((HttpStatusCode)422, new JsonObject { ["type"] = "validation_failed", ["message"] = "Validation failed. You can find validators description at our API Manifest: http://docs.apimanifest.apiary.io.", ["invalid"] = invalid });
    }
}
