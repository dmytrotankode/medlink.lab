using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Core.Services;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Tenancy;

namespace MedLink.LIS.Api.Services.Ehealth;

public interface IEhealthTokenProvider
{
    Task<string?> GetAccessTokenAsync(CancellationToken ct = default);
}

public sealed class StaticEhealthTokenProvider : IEhealthTokenProvider
{
    private readonly EhealthOptions _options;
    public StaticEhealthTokenProvider(EhealthOptions options) => _options = options;
    public Task<string?> GetAccessTokenAsync(CancellationToken ct = default) =>
        Task.FromResult<string?>(!string.IsNullOrWhiteSpace(_options.AccessToken) ? _options.AccessToken : null);
}

public static class EhealthCallContext
{
    private static readonly AsyncLocal<string?> User = new();
    public static string? UserId => User.Value;

    private sealed class Scope : IDisposable
    {
        private readonly string? _prev;
        public Scope(string? prev) => _prev = prev;
        public void Dispose() => User.Value = _prev;
    }

    public static IDisposable Use(string? userId) { var prev = User.Value; User.Value = userId; return new Scope(prev); }
}

public sealed record EhealthExchangeEntry(string Method, string Url, string? Request, int? Status, string Response, DateTime Started, int DurationMs);

public interface IEhealthExchangeLog
{
    Task WriteAsync(EhealthExchangeEntry entry);
}

public sealed class DbEhealthExchangeLog : IEhealthExchangeLog
{
    private readonly IServiceScopeFactory _scopes;
    private readonly EhealthOptions _options;
    public DbEhealthExchangeLog(IServiceScopeFactory scopes, EhealthOptions options) { _scopes = scopes; _options = options; }

    public async Task WriteAsync(EhealthExchangeEntry e)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunInTenantAsync(async () =>
        {
            db.EhealthExchangeLog.Add(new LabEhealthExchangeLog
            {
                Mode = _options.ModeName, Method = e.Method, Url = e.Url.Length > 512 ? e.Url[..512] : e.Url, RequestJson = e.Request, StatusCode = e.Status,
                ResponseJson = e.Response.Length > 8000 ? e.Response[..8000] : e.Response, DurationMs = e.DurationMs, At = e.Started
            });
            await db.SaveChangesAsync();
        });
    }
}

public sealed record EhealthAuthLink(string Scopes, string ClientId, string? RedirectUri);

public interface IEhealthClient
{
    Task<List<EhealthServiceRequest>> SearchServiceRequestsAsync(string requisition, string status = "active", CancellationToken ct = default);
    Task<EhealthJob> UseServiceRequestAsync(string serviceRequestId, string employeeEhealthId, string legalEntityEhealthId, string? programEhealthId = null, string? divisionEhealthId = null, CancellationToken ct = default);
    Task<EhealthJob> ReleaseServiceRequestAsync(string serviceRequestId, CancellationToken ct = default);
    Task<EhealthJob> CompleteServiceRequestAsync(string serviceRequestId, string completedWithType, string completedWithEhealthId, string? programServiceEhealthId = null, string? statusReason = "default", CancellationToken ct = default);
    Task<EhealthJob> SubmitDiagnosticReportPackageAsync(string patientId, string signedData, CancellationToken ct = default);
    Task<EhealthJob> CancelDiagnosticReportPackageAsync(string patientId, string signedData, CancellationToken ct = default);
    Task<EhealthDiagnosticReport?> GetDiagnosticReportAsync(string patientId, string reportId, CancellationToken ct = default);
    Task<EhealthJob> GetJobAsync(string jobId, CancellationToken ct = default);
    Task<EhealthJob> WaitForJobAsync(EhealthJob job, CancellationToken ct = default);

    Task<EhealthAuthLink> GetAuthLinkAsync(string? role = null, string? ownerType = null, bool isReorganized = false, CancellationToken ct = default);
    Task AuthByCodeAsync(string code, string? role = null, CancellationToken ct = default);
    Task<bool> HasAccessTokenAsync(CancellationToken ct = default);
    Task RefreshAccessTokenAsync(CancellationToken ct = default);
    Task LogoutAsync(CancellationToken ct = default);

    Task<JsonNode?> GetDictionaryAsync(string? name = null, CancellationToken ct = default);
    Task<JsonNode?> GetEquipmentsAsync(IReadOnlyDictionary<string, string>? query = null, CancellationToken ct = default);

    /// <summary>Створити персону (пацієнта) в ЄСОЗ, якщо її там немає (самозвернення, FR-TND-037): POST persons → job.</summary>
    Task<EhealthJob> CreatePersonAsync(JsonNode person, CancellationToken ct = default);
}

public sealed class EhealthClient : IEhealthGateway
{
    public const string HttpClientName = "ehealth";
    private readonly IHttpClientFactory _factory;
    private readonly EhealthOptions _options;
    private readonly IEhealthExchangeLog _log;
    private readonly IEhealthTokenProvider _tokens;
    private readonly ITenantContext? _tenant;
    private readonly IEhealthTenantIdentity? _identity;
    private readonly IUserInfoService? _users;

    public const string MissingRoleMessage = "Для профілю не визначено роль ЄСОЗ";

    public EhealthClient(IHttpClientFactory factory, EhealthOptions options, IEhealthExchangeLog log, IEhealthTokenProvider tokens, ICurrentEmployee? current = null, ITenantContext? tenant = null, IEhealthTenantIdentity? identity = null, IUserInfoService? users = null)
    {
        _ = current;
        _factory = factory; _options = options; _log = log; _tokens = tokens; _tenant = tenant; _identity = identity; _users = users;
    }

    public const string ClientIdSettingHint = "налаштування тенанта ehealthClientId або ehealthLegalEntityId";

    private string? TenantClientId()
    {
        var tenantId = _tenant?.TenantId;
        if (_identity != null) return _identity.ClientId(tenantId);
        return _options.Simulated && !string.IsNullOrEmpty(tenantId) ? SimulatedLegalEntityId(tenantId) : null;
    }

    public static JsonObject Identifier(string code, string value) => EhealthRef.Identifier(code, value);

    public static string SimulatedLegalEntityId(string tenantId) => DeterministicGuid.For("ehealth-legal-entity:" + tenantId);

    private string Prefix => _options.UsesProxyContract ? "patients/" : "";
    private string ActionPath(string id, string action) => $"{Prefix}service_requests/{Uri.EscapeDataString(id)}/actions/{action}";

    public string ProviderName => _options.ModeName;

    public EhealthGatewayInfo Describe()
    {
        var missing = new List<string>();
        if (_options.IsSdk && string.IsNullOrWhiteSpace(_options.MedLink.BaseUrl)) missing.Add("Ehealth:MedLink:BaseUrl");
        if (_options.IsProxy && string.IsNullOrWhiteSpace(_options.Proxy.BaseUrl)) missing.Add("Ehealth:Proxy:BaseUrl");
        if (_options.IsReal && string.IsNullOrWhiteSpace(TenantClientId())) missing.Add(ClientIdSettingHint);
        if (_options.IsReal && string.IsNullOrWhiteSpace(_options.DivisionId)) missing.Add("Ehealth:DivisionId");
        return new EhealthGatewayInfo(ProviderName, missing.Count == 0, missing, _options.Simulated);
    }

    public async Task<EhealthServiceRequest?> GetServiceRequestAsync(string serviceRequestId, CancellationToken ct = default)
    {
        try
        {
            var r = await SendAsync(HttpMethod.Get, $"{Prefix}service_requests/{Uri.EscapeDataString(serviceRequestId)}", null, EhealthOperation.SearchRead, idempotent: true, ct: ct);
            return ObjectOf(r.Json) is { } d ? ReadServiceRequest(d, "") : null;
        }
        catch (EhealthException ex) when (ex.Kind == EhealthErrorKind.NotFound) { return null; }
    }

    public async Task<List<EhealthServiceRequest>> SearchServiceRequestsAsync(string requisition, string status = "active", CancellationToken ct = default)
    {
        var url = $"{Prefix}service_requests?requisition={Uri.EscapeDataString(requisition)}" + (string.IsNullOrEmpty(status) ? "" : $"&status={Uri.EscapeDataString(status)}") + $"&page=1&page_size={_options.PageSize}";
        var r = await SendAsync(HttpMethod.Get, url, null, EhealthOperation.SearchRead, idempotent: true, ct: ct);
        var list = new List<EhealthServiceRequest>();
        foreach (var d in ListOf(r.Json).OfType<JsonObject>()) list.Add(ReadServiceRequest(d, requisition));
        return list;
    }

    public async Task<EhealthJob> UseServiceRequestAsync(string serviceRequestId, string employeeEhealthId, string legalEntityEhealthId, string? programEhealthId = null, string? divisionEhealthId = null, CancellationToken ct = default)
    {
        var body = new JsonObject { ["used_by_legal_entity"] = Identifier("legal_entity", legalEntityEhealthId), ["used_by_employee"] = Identifier("employee", employeeEhealthId) };
        if (divisionEhealthId != null && !_options.UsesProxyContract) body["used_by_division"] = Identifier("division", divisionEhealthId);
        if (programEhealthId != null) body["program"] = Identifier("medical_program", programEhealthId);
        var r = await SendAsync(HttpMethod.Patch, ActionPath(serviceRequestId, "use"), body, EhealthOperation.Use, false, ct: ct);
        return EhealthJobReader.ParseAccepted(r.Json, r.Status);
    }

    public async Task<EhealthJob> ReleaseServiceRequestAsync(string serviceRequestId, CancellationToken ct = default)
    {
        var r = await SendAsync(HttpMethod.Patch, ActionPath(serviceRequestId, "release"), null, EhealthOperation.Use, false, ct: ct);
        return EhealthJobReader.ParseAccepted(r.Json, r.Status);
    }

    public async Task<EhealthJob> CompleteServiceRequestAsync(string serviceRequestId, string completedWithType, string completedWithEhealthId, string? programServiceEhealthId = null, string? statusReason = "default", CancellationToken ct = default)
    {
        var body = new JsonObject { ["completed_with"] = Identifier(completedWithType, completedWithEhealthId) };
        if (programServiceEhealthId != null) body["program_service"] = Identifier("program_service", programServiceEhealthId);
        if (!string.IsNullOrEmpty(statusReason) && !_options.UsesProxyContract) body["status_reason"] = EhealthRef.Coding("eHealth/service_request_complete_reasons", statusReason);
        var r = await SendAsync(HttpMethod.Patch, ActionPath(serviceRequestId, "complete"), body, EhealthOperation.Complete, false, ct: ct);
        return EhealthJobReader.ParseAccepted(r.Json, r.Status);
    }

    public async Task<EhealthJob> SubmitDiagnosticReportPackageAsync(string patientId, string signedData, CancellationToken ct = default)
    {
        var body = new JsonObject { ["signed_data"] = signedData };
        var r = await SendAsync(HttpMethod.Post, $"patients/{Uri.EscapeDataString(patientId)}/diagnostic_report_package", body, EhealthOperation.SubmitDr, false, ct: ct);
        return EhealthJobReader.ParseAccepted(r.Json, r.Status);
    }

    public async Task<EhealthJob> CancelDiagnosticReportPackageAsync(string patientId, string signedData, CancellationToken ct = default)
    {
        var body = new JsonObject { ["signed_data"] = signedData };
        var r = await SendAsync(HttpMethod.Patch, $"patients/{Uri.EscapeDataString(patientId)}/diagnostic_report_package", body, EhealthOperation.CancelDr, false, ct: ct);
        return EhealthJobReader.ParseAccepted(r.Json, r.Status);
    }

    public async Task<EhealthDiagnosticReport?> GetDiagnosticReportAsync(string patientId, string reportId, CancellationToken ct = default)
    {
        try
        {
            var r = await SendAsync(HttpMethod.Get, $"patients/{Uri.EscapeDataString(patientId)}/diagnostic_reports/{Uri.EscapeDataString(reportId)}", null, EhealthOperation.SubmitDr, true, ct: ct);
            var d = ObjectOf(r.Json);
            return d == null ? null : new EhealthDiagnosticReport(Str(d["id"]) ?? reportId, Str(d["status"]) ?? "", patientId);
        }
        catch (EhealthException ex) when (ex.Kind == EhealthErrorKind.NotFound) { return null; }
    }

    public const string PatientSearchPath = "patients/service_requests/search_by_person";

    public async Task<List<EhealthServiceRequest>> SearchServiceRequestsByPatientAsync(string patientIpn, string status = "active", CancellationToken ct = default)
    {
        EnsureAllowed(EhealthOperation.SearchRead);
        if (_options.IsReal)
            throw new EhealthException(501, "Пошук е-направлень за ІПН пацієнта не підтверджено контрактом сервісу eHealth MedLink (потребує звірки)", EhealthErrorKind.Config);
        var body = new JsonObject { ["tax_id"] = patientIpn };
        if (!string.IsNullOrEmpty(status)) body["status"] = status;
        var r = await SendAsync(HttpMethod.Post, PatientSearchPath, body, EhealthOperation.SearchRead, idempotent: true, ct: ct);
        var list = new List<EhealthServiceRequest>();
        foreach (var d in ListOf(r.Json).OfType<JsonObject>()) list.Add(ReadServiceRequest(d, ""));
        return list;
    }

    public async Task<EhealthJob> CreatePersonAsync(JsonNode person, CancellationToken ct = default)
    {
        var r = await SendAsync(HttpMethod.Post, "persons", new JsonObject { ["person"] = person.DeepClone() }, EhealthOperation.Person, false, ct: ct);
        return EhealthJobReader.ParseAccepted(r.Json, r.Status);
    }

    public async Task<EhealthJob> CreateSpecimenAsync(string patientId, string signedData, CancellationToken ct = default)
    {
        var body = new JsonObject { ["signed_data"] = signedData };
        var r = await SendAsync(HttpMethod.Post, $"patients/{Uri.EscapeDataString(patientId)}/specimens", body, EhealthOperation.Specimen, false, ct: ct);
        return EhealthJobReader.ParseAccepted(r.Json, r.Status);
    }

    public async Task<EhealthJob> ProcessSpecimenAsync(string patientId, string specimenId, DateTime receivedTime, CancellationToken ct = default)
    {
        var body = new JsonObject { ["received_time"] = DateTime.SpecifyKind(receivedTime, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'") };
        var r = await SendAsync(HttpMethod.Patch, $"patients/{Uri.EscapeDataString(patientId)}/specimens/{Uri.EscapeDataString(specimenId)}/actions/process", body, EhealthOperation.Specimen, false, ct: ct);
        return EhealthJobReader.ParseAccepted(r.Json, r.Status);
    }

    public async Task<EhealthSpecimen?> GetSpecimenAsync(string patientId, string specimenId, CancellationToken ct = default)
    {
        try
        {
            var r = await SendAsync(HttpMethod.Get, $"patients/{Uri.EscapeDataString(patientId)}/specimens/{Uri.EscapeDataString(specimenId)}", null, EhealthOperation.Specimen, true, ct: ct);
            if (ObjectOf(r.Json) is not JsonObject d) return null;
            DateTime? received = Str(d["received_time"]) is { } rt && DateTime.TryParse(rt, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var x) ? x : null;
            return new EhealthSpecimen(Str(d["id"]) ?? specimenId, Str(d["status"]) ?? "", patientId, Str(d["accession_identifier"]), received);
        }
        catch (EhealthException ex) when (ex.Kind == EhealthErrorKind.NotFound) { return null; }
    }

    public async Task<EhealthJob> GetJobAsync(string jobId, CancellationToken ct = default)
    {
        try
        {
            var r = await SendAsync(HttpMethod.Get, $"jobs/{Uri.EscapeDataString(jobId)}", null, null, true, ct: ct);
            var job = EhealthJobReader.Parse(r.Json, r.Status);
            return string.IsNullOrEmpty(job.Id) ? job with { Id = jobId } : job;
        }
        catch (EhealthException ex) when (ex.RawBody != null && ex.Kind is EhealthErrorKind.Validation or EhealthErrorKind.Conflict)
        {
            JsonNode? body = null; try { body = JsonNode.Parse(ex.RawBody!); } catch (System.Text.Json.JsonException) { }
            var job = EhealthJobReader.Parse(body, ex.StatusCode);
            if (job.IsFailed || job.StatusCode != null)
                return job with { Id = string.IsNullOrEmpty(job.Id) ? jobId : job.Id, Status = EhealthJobStatus.Failed, StatusCode = job.StatusCode ?? ex.StatusCode, Error = job.Error ?? ex.Message, Invalid = job.Invalid?.Count > 0 ? job.Invalid : ex.Invalid };
            throw;
        }
    }

    public async Task<EhealthJob> WaitForJobAsync(EhealthJob job, CancellationToken ct = default)
    {
        if (!job.IsPending || string.IsNullOrEmpty(job.Id)) return job;
        var deadline = DateTime.UtcNow.AddSeconds(Math.Max(0, _options.Http.SyncJobWaitSeconds));
        var delays = _options.Http.SyncJobPollDelaysMs.Length == 0 ? new[] { 300, 700, 1500, 3000, 5000 } : _options.Http.SyncJobPollDelaysMs;
        for (var i = 0; DateTime.UtcNow < deadline; i++)
        {
            await Task.Delay(delays[Math.Min(i, delays.Length - 1)], ct);
            job = await GetJobAsync(job.Id, ct);
            if (!job.IsPending) break;
        }
        return job;
    }

    public async Task<EhealthAuthLink> GetAuthLinkAsync(string? role = null, string? ownerType = null, bool isReorganized = false, CancellationToken ct = default)
    {
        EnsureProxyContract();
        var resolved = ResolveRole(role);
        var url = $"auth/EhealthUILink/{Uri.EscapeDataString(resolved)}?isReorganized={(isReorganized ? "true" : "false")}";
        if (!string.IsNullOrWhiteSpace(ownerType)) url += $"&ownerType={Uri.EscapeDataString(ownerType)}";
        var r = await SendAsync(HttpMethod.Get, url, null, null, true, ct: ct);
        var d = r.Json as JsonObject ?? throw new EhealthException(502, "Проксі не повернув параметрів посилання на вхід в ЕСОЗ", EhealthErrorKind.Transient, r.Text);
        var clientId = Str(d["client_id"]) ?? Str(d["ClientId"]) ?? "";
        if (string.IsNullOrEmpty(clientId) || (Guid.TryParse(clientId, out var g) && g == Guid.Empty))
            throw new EhealthException(409, "Проксі не знає клієнта ЕСОЗ для цієї організації (client_id порожній): організацію не підключено до проксі", EhealthErrorKind.Config, r.Text);
        return new EhealthAuthLink(Str(d["scopes"]) ?? Str(d["Scopes"]) ?? "", clientId, Str(d["redirect_uri"]) ?? Str(d["RedirectUri"]));
    }

    public async Task AuthByCodeAsync(string code, string? role = null, CancellationToken ct = default)
    {
        EnsureProxyContract();
        var body = new JsonObject { ["code"] = code, ["role_name"] = ResolveRole(role) };
        await SendAsync(HttpMethod.Post, "auth", body, null, false, ct: ct);
    }

    public async Task<bool> HasAccessTokenAsync(CancellationToken ct = default)
    {
        if (_options.IsQueue) return true; // сесію ЄСОЗ веде MedLink
        EnsureProxyContract();
        var r = await SendAsync(HttpMethod.Get, "auth/hasAccessToken", null, null, true, ct: ct);
        var t = (r.Json is JsonValue v && v.TryGetValue<bool>(out var b) ? b.ToString() : r.Text).Trim().Trim('"');
        return bool.TryParse(t, out var res) && res;
    }

    public async Task RefreshAccessTokenAsync(CancellationToken ct = default)
    {
        if (_options.IsQueue) return;
        EnsureProxyContract();
        await SendAsync(HttpMethod.Get, "auth/update", null, null, false, ct: ct);
    }

    public async Task LogoutAsync(CancellationToken ct = default)
    {
        if (_options.IsQueue) return;
        EnsureProxyContract();
        await SendAsync(HttpMethod.Get, "auth/logout", null, null, false, ct: ct);
    }

    public async Task<JsonNode?> GetDictionaryAsync(string? name = null, CancellationToken ct = default)
    {
        var r = await SendAsync(HttpMethod.Get, string.IsNullOrWhiteSpace(name) ? "dictionaries" : $"dictionaries/{Uri.EscapeDataString(name)}", null, null, true, ct: ct);
        return r.Json;
    }

    public async Task<JsonNode?> GetEquipmentsAsync(IReadOnlyDictionary<string, string>? query = null, CancellationToken ct = default)
    {
        var qs = query == null || query.Count == 0 ? "" : "?" + string.Join("&", query.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
        var r = await SendAsync(HttpMethod.Get, "equipments" + qs, null, EhealthOperation.Equipment, true, ct: ct);
        return r.Json;
    }

    private void EnsureProxyContract()
    {
        if (!_options.UsesProxyContract) throw new EhealthException(0, "Сесія ЕСОЗ керується проксі MedLink: у застарілому режимі Live (прямий ЕСОЗ) недоступна", EhealthErrorKind.Config);
    }

    private static EhealthServiceRequest ReadServiceRequest(JsonObject d, string fallbackRequisition)
    {
        string? category = d["category"] switch { JsonObject c => Str(c["coding"]?[0]?["code"]), JsonNode n => Str(n), _ => null };
        DateTime? exp = Str(d["expiration_date"]) is { } e && DateTime.TryParse(e, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var dt) ? dt : null;
        var identity = d["identity"] as JsonObject;
        return new EhealthServiceRequest(
            Str(d["id"]) ?? "", Str(d["requisition"]) ?? fallbackRequisition, Str(d["status"]) ?? "",
            Str(d["subject"]?["identifier"]?["value"]), Str(d["code"]?["identifier"]?["value"]), exp,
            Str(d["used_by_legal_entity"]?["identifier"]?["value"]), category, Str(d["program"]?["identifier"]?["value"]),
            Str(d["program_processing_status"]), Qty(d["remaining_quantity"]),
            Str(identity?["last_name"]), Str(identity?["gender"]), Str(d["code"]?["display_value"]) ?? Str(d["code"]?["identifier"]?["type"]?["text"]),
            Qty(d["quantity"]));
    }

    private static decimal? Qty(JsonNode? n)
    {
        var raw = n is JsonObject o ? Str(o["value"]) : Str(n);
        return decimal.TryParse(raw, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var q) ? q : null;
    }

    private string ResolveRole(string? role)
    {
        if (!string.IsNullOrWhiteSpace(role)) return role;
        if (_options.Simulated && !string.IsNullOrWhiteSpace(_options.Proxy.Role)) return _options.Proxy.Role;
        throw new EhealthException(0, MissingRoleMessage, EhealthErrorKind.Config);
    }

    private static JsonObject? ObjectOf(JsonNode? json) => EhealthEnvelope.Data(json) as JsonObject;

    private static JsonArray ListOf(JsonNode? json) => EhealthEnvelope.Data(json) as JsonArray ?? new JsonArray();

    private static string? Str(JsonNode? n) => n is JsonValue v ? (v.TryGetValue<string>(out var s) ? s : v.ToString()) : null;

    private sealed record Response(int Status, JsonNode? Json, string Text);

    private void EnsureAllowed(EhealthOperation? op)
    {
        if (op != null && !_options.IsAllowed(op.Value))
            throw new EhealthException(0, $"Операцію ЕСОЗ {op} вимкнено ({(_options.IsSdk ? "Ehealth:MedLink:Operations" : _options.IsProxy ? "Ehealth:Proxy:Operations" : "Ehealth:Live:Operations")}:{op})", EhealthErrorKind.Disabled);
    }

    public const string ViaMedLinkCode = "EHEALTH_VIA_MEDLINK";
    public const string ViaMedLinkMessage = "Обмін з ЄСОЗ виконує MedLink: у лабораторії ця дія недоступна";

    private async Task<Response> SendAsync(HttpMethod method, string relativeUrl, JsonObject? body, EhealthOperation? op, bool idempotent, CancellationToken ct)
    {
        if (_options.IsQueue) throw new EhealthException(409, ViaMedLinkMessage, EhealthErrorKind.Disabled);
        EnsureAllowed(op);
        var attempts = idempotent ? 1 + Math.Max(0, _options.Http.MaxRetries) : 1;
        for (var attempt = 1; ; attempt++)
        {
            try { return await SendOnceAsync(method, relativeUrl, body, ct); }
            catch (EhealthException ex) when (ex.IsTransient && attempt < attempts && !ct.IsCancellationRequested)
            {
                var pause = _options.Http.RetryBaseDelayMs * (1 << (attempt - 1));
                if (pause > 0) await Task.Delay(pause, ct);
            }
        }
    }

    private (string ClientId, string UserId) ProxyIdentity()
    {
        var client = TenantClientId();
        if (string.IsNullOrWhiteSpace(client))
            throw new EhealthException(0, $"Не налаштовано ClientId: id закладу в ЕСОЗ ({ClientIdSettingHint})", EhealthErrorKind.Config);
        string? identityUser = null;
        if (string.IsNullOrWhiteSpace(EhealthCallContext.UserId))
        {
            identityUser = _users?.GetCurrentUserInfo()?.Id;
            if (string.IsNullOrWhiteSpace(identityUser)) identityUser = null;
        }
        var user = EhealthCallContext.UserId ?? identityUser ?? (string.IsNullOrWhiteSpace(_options.ServiceUserIdValue) ? null : _options.ServiceUserIdValue) ?? (_options.Simulated ? "system" : null);
        if (string.IsNullOrWhiteSpace(user))
            throw new EhealthException(0, "Не визначено користувача для проксі (заголовок UserId): виклик без співробітника і не задано Ehealth:Proxy:ServiceUserId", EhealthErrorKind.Config);
        return (client, user);
    }

    private async Task<Response> SendOnceAsync(HttpMethod method, string relativeUrl, JsonObject? body, CancellationToken ct)
    {
        string? bearer = null;
        (string ClientId, string UserId)? identity = null;
        if (_options.UsesProxyContract) identity = ProxyIdentity();
        else
        {
            bearer = await _tokens.GetAccessTokenAsync(ct);
            if (string.IsNullOrEmpty(bearer)) throw new EhealthException(0, "Токен доступу ЕСОЗ не налаштовано (Ehealth:AccessToken; режим Live застарів)", EhealthErrorKind.Config);
        }

        var client = _factory.CreateClient(HttpClientName);
        var logUrl = (client.BaseAddress?.AbsolutePath ?? "/") + relativeUrl;
        using var req = new HttpRequestMessage(method, relativeUrl);
        if (identity != null) { req.Headers.TryAddWithoutValidation("ClientId", identity.Value.ClientId); req.Headers.TryAddWithoutValidation("UserId", identity.Value.UserId); }
        else
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            if (!string.IsNullOrEmpty(_options.ApiKey)) req.Headers.TryAddWithoutValidation("api-key", _options.ApiKey);
            if (!string.IsNullOrEmpty(_options.CustomPsk)) req.Headers.TryAddWithoutValidation("X-Custom-PSK", _options.CustomPsk);
        }
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        var bodyText = body?.ToJsonString();
        if (bodyText != null) req.Content = new StringContent(bodyText, new UTF8Encoding(false), "application/json");

        var started = DateTime.UtcNow;
        HttpResponseMessage? resp = null;
        var text = "";
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.Http.TimeoutSeconds)));
        string? transportError = null;
        try
        {
            resp = await client.SendAsync(req, cts.Token);
            text = await resp.Content.ReadAsStringAsync(cts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { transportError = _options.UsesProxyContract ? "таймаут запиту до проксі MedLink" : "таймаут запиту до ЕСОЗ"; }
        catch (HttpRequestException ex) { transportError = ex.Message; }
        var status = resp == null ? (int?)null : (int)resp.StatusCode;
        await SafeLogAsync(method.Method, logUrl, MaskBody(bodyText), status, transportError ?? text, started);
        if (resp == null) throw new EhealthException(503, $"{(_options.UsesProxyContract ? "Проксі MedLink" : "ЕСОЗ")} недоступний: {transportError}", EhealthErrorKind.Transient);

        var code = (int)resp.StatusCode;
        JsonNode? json = null;
        if (!string.IsNullOrWhiteSpace(text)) { try { json = JsonNode.Parse(text); } catch (System.Text.Json.JsonException) { } }
        if (code is >= 200 and < 300 && EhealthEnvelope.TryRead(json, out var envStatus, out _) && envStatus >= 400) code = envStatus;
        if (code is 200 or 201 or 202 or 204 or 303) return new Response(code, json, text);
        throw ToException(code, json, text);
    }

    public static EhealthException ToException(int code, JsonNode? json, string text)
    {
        EhealthEnvelope.TryRead(json, out var envStatus, out var envMessage);
        var err = json?["error"] ?? json?["data"]?["error"] ?? EhealthEnvelope.Child(EhealthEnvelope.Child(json, "EhealthResponse"), "error");
        if (code < 400 && envStatus >= 400) code = envStatus;
        var type = err is JsonObject eo0 ? Str(eo0["type"]) : null;
        string? message = err is JsonObject eo ? (Str(eo["message"]) ?? Str(eo["type"])) : err != null ? Str(err) : null;
        var invalid = EhealthJobReader.ReadInvalid(err);
        message ??= envMessage;
        message ??= text.Length > 300 ? text[..300] : text;
        if (string.IsNullOrWhiteSpace(message)) message = "без пояснення";
        var kind = type is "token_not_found" or "token_expired" or "invalid_grant" or "invalid_client" ? EhealthErrorKind.Auth : EhealthException.KindOf(code);
        var ua = kind switch
        {
            EhealthErrorKind.Auth => "немає чинного токена ЕСОЗ: потрібен вхід в ЕСОЗ",
            EhealthErrorKind.Permission => "немає права (скоупу) на операцію",
            EhealthErrorKind.NotFound => "об'єкт не знайдено",
            EhealthErrorKind.Conflict => "конфлікт стану",
            EhealthErrorKind.Validation => "помилка валідації",
            EhealthErrorKind.Transient => "тимчасова помилка ЕСОЗ",
            _ => "помилка"
        };
        return new EhealthException(code, $"ЕСОЗ ({code}, {ua}): {message}", kind, text, invalid);
    }

    private static string? MaskBody(string? body)
    {
        if (body == null) return null;
        try
        {
            var n = JsonNode.Parse(body) as JsonObject;
            if (n?["signed_data"] is JsonValue v && v.TryGetValue<string>(out var s)) { n["signed_data"] = $"[base64:{s.Length}]"; return n.ToJsonString(); }
            if (n?["code"] is JsonValue c && n["role_name"] != null && c.TryGetValue<string>(out var cs)) { n["code"] = $"[code:{cs.Length}]"; return n.ToJsonString(); }
            if (n?["tax_id"] is JsonValue) { n["tax_id"] = "[ІПН приховано]"; return n.ToJsonString(); }
        }
        catch (System.Text.Json.JsonException) { }
        return body;
    }

    private async Task SafeLogAsync(string method, string url, string? request, int? status, string response, DateTime started)
    {
        try { await _log.WriteAsync(new EhealthExchangeEntry(method, url, request, status, response, started, (int)(DateTime.UtcNow - started).TotalMilliseconds)); }
        catch (Exception) { }
    }
}

public static class EhealthEnvelope
{
    public static JsonNode? Child(JsonNode? node, string name) =>
        node is JsonObject o ? o.FirstOrDefault(kv => string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase)).Value : null;

    public static JsonNode? Data(JsonNode? node)
    {
        if (node is not JsonObject o) return null;
        return o["data"] ?? o["Data"];
    }

    public static bool TryRead(JsonNode? node, out int status, out string? internalMessage)
    {
        status = 0; internalMessage = null;
        if (node is not JsonObject) return false;
        var hasErr = Child(Child(node, "EhealthResponse"), "error") != null;
        var hasEx = Child(node, "HasException") is JsonValue h && h.TryGetValue<bool>(out var hv) && hv;
        if (!hasErr && !hasEx) return false;
        if (Child(node, "StatusCode") is JsonValue sc && int.TryParse(sc.ToString(), out var n)) status = n;
        if (hasErr && status < 400) status = 400;
        var im = Child(node, "InternalMessage") as JsonValue;
        internalMessage = im != null && im.TryGetValue<string>(out var s) && !string.Equals(s, "Success", StringComparison.OrdinalIgnoreCase) ? s : null;
        return true;
    }
}
