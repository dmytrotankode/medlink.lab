// HL7 FHIR R4: /fhir/r4/... для МІС. Ключ інтеграції (Authorization: Bearer або X-MedLink-Fhir-Key), область даних клієнта,
// відповіді application/fhir+json, помилки — OperationOutcome, кожне звернення — у журнал аудиту.
using System.Diagnostics;
using Hl7.Fhir.Model;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Fhir;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Task = System.Threading.Tasks.Task;

namespace MedLink.LIS.Api.Controllers.Fhir;

[ApiController]
[AllowAnonymous]
[Route("fhir/r4")]
[ApiExplorerSettings(GroupName = null)]
public sealed class FhirController : ControllerBase
{
    private readonly LisDbContext _db;
    private readonly IServiceProvider _sp;
    private readonly FhirOptions _options;
    private readonly FhirBaseUrl _baseUrl;
    private readonly ILogger<FhirController> _log;

    public FhirController(LisDbContext db, IServiceProvider sp, FhirOptions options, FhirBaseUrl baseUrl, ILogger<FhirController> log)
    { _db = db; _sp = sp; _options = options; _baseUrl = baseUrl; _log = log; }

    private string BaseUrl => _baseUrl.Resolve(Request);
    private T Svc<T>() where T : notnull => _sp.GetRequiredService<T>();

    // ------------------------------------------------------------------ відповіді

    private ContentResult Fhir(Resource r, int status = 200) => new() { Content = FhirJson.Serialize(r), ContentType = FhirJson.ContentType + "; charset=utf-8", StatusCode = status };

    private ContentResult Outcome(int status, OperationOutcome o) => Fhir(o, status);

    private static OperationOutcome ToOutcome(Exception ex) => ex switch
    {
        FhirException f => FhirJson.Outcome(OperationOutcome.IssueSeverity.Error, f.IssueType, f.Message, f.Expression),
        FhirParseException p => p.Outcome,
        ValidationException v => FhirJson.Outcome(OperationOutcome.IssueSeverity.Error, OperationOutcome.IssueType.Invalid, v.Message),
        NotFoundException n => FhirJson.Outcome(OperationOutcome.IssueSeverity.Error, OperationOutcome.IssueType.NotFound, n.Message),
        LisException l => FhirJson.Outcome(OperationOutcome.IssueSeverity.Error, OperationOutcome.IssueType.Processing, l.Message),
        _ => FhirJson.Outcome(OperationOutcome.IssueSeverity.Fatal, OperationOutcome.IssueType.Exception, "Внутрішня помилка сервера ЛІС")
    };

    private static int StatusOf(Exception ex) => ex switch
    {
        FhirException f => f.Status,
        FhirParseException => 400,
        LisException l => l.StatusCode,
        _ => 500
    };

    /// <summary>Автентифікація ключа → дія в межах організації (одна транзакція) → OperationOutcome при помилці → запис журналу окремо.</summary>
    private async Task<IActionResult> Call(Func<FhirCaller, Task<IActionResult>> action)
    {
        var ct = HttpContext.RequestAborted;
        var method = Request.Method;
        var path = (Request.PathBase + Request.Path).Value ?? "";
        var key = FhirAccessService.ExtractKey(Request);
        if (key == null) return Outcome(401, ToOutcome(FhirAccessService.KeyRequired()));
        var owner = await FhirAccessService.TenantOfKeyAsync(_db, key, ct);
        if (owner == null) return Outcome(401, ToOutcome(FhirAccessService.KeyInvalid()));
        var (tenantId, keyId) = owner.Value;

        string? clientId = null, clientName = null;
        IActionResult result;
        int status;
        string? note = null;
        try
        {
            result = await _db.RunAsTenantAsync(tenantId, async () =>
            {
                var caller = await Svc<FhirAccessService>().AuthenticateAsync(key);
                clientId = caller.Client.Id; clientName = caller.Client.Name;
                return await action(caller);
            }, ct);
            status = result is ContentResult c ? c.StatusCode ?? 200 : result is ObjectResult o ? o.StatusCode ?? 200 : result is StatusCodeResult s ? s.StatusCode : 200;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _db.ChangeTracker.Clear();
            status = StatusOf(ex);
            if (status >= 500) _log.LogError(ex, "FHIR {Method} {Path}: помилка обробки", method, path);
            note = status >= 500 ? "Внутрішня помилка" : ex.Message;
            result = Outcome(status, ToOutcome(ex));
        }
        try
        {
            await _db.RunAsTenantAsync(tenantId, () => Svc<FhirAccessService>().AuditCallAsync(keyId, clientId ?? "", clientName,
                status == 401 ? FhirAccessService.ActionDenied : FhirAccessService.ActionCall, method, path, status, note), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogWarning(ex, "FHIR: не вдалося записати журнал звернення"); _db.ChangeTracker.Clear(); }
        return result;
    }

    private FhirPage Page()
    {
        var count = int.TryParse(Request.Query["_count"].FirstOrDefault(), out var c) ? c : _options.DefaultPageSize;
        var page = int.TryParse(Request.Query["_page"].FirstOrDefault(), out var p) ? p : 1;
        if (count < 1) count = _options.DefaultPageSize;
        return new FhirPage(Math.Min(count, Math.Max(1, _options.MaxPageSize)), Math.Max(1, page));
    }

    /// <summary>Bundle searchset з посиланнями self/first/prev/next/last.</summary>
    private Bundle SearchSet(string type, List<Resource> items, int total, FhirPage page, List<Resource>? included = null)
    {
        var b = new Bundle { Type = Bundle.BundleType.Searchset, Id = Guid.NewGuid().ToString(), Total = total, Meta = new Meta { LastUpdated = DateTimeOffset.UtcNow } };
        var root = BaseUrl;
        var query = Request.Query.Where(q => q.Key is not ("_page" or "_count")).SelectMany(q => q.Value.Select(v => Uri.EscapeDataString(q.Key) + "=" + Uri.EscapeDataString(v ?? ""))).ToList();
        string Link(int n) => $"{root}/{type}?" + string.Join("&", query.Append($"_count={page.Count}").Append($"_page={n}"));
        var last = Math.Max(1, (int)Math.Ceiling(total / (double)page.Count));
        b.Link.Add(new Bundle.LinkComponent { Relation = "self", Url = Link(page.Page) });
        b.Link.Add(new Bundle.LinkComponent { Relation = "first", Url = Link(1) });
        if (page.Page > 1) b.Link.Add(new Bundle.LinkComponent { Relation = "previous", Url = Link(Math.Min(page.Page - 1, last)) });
        if (page.Page < last) b.Link.Add(new Bundle.LinkComponent { Relation = "next", Url = Link(page.Page + 1) });
        b.Link.Add(new Bundle.LinkComponent { Relation = "last", Url = Link(last) });
        foreach (var r in items)
            b.Entry.Add(new Bundle.EntryComponent { FullUrl = $"{root}/{r.TypeName}/{r.Id}", Resource = r, Search = new Bundle.SearchComponent { Mode = Bundle.SearchEntryMode.Match } });
        foreach (var r in included ?? new())
            b.Entry.Add(new Bundle.EntryComponent { FullUrl = $"{root}/{r.TypeName}/{r.Id}", Resource = r, Search = new Bundle.SearchComponent { Mode = Bundle.SearchEntryMode.Include } });
        return b;
    }

    private IActionResult ReadResult(Resource? r, string type, string id) => r == null ? throw FhirException.NotFound(type, id) : Fhir(r);

    private async Task<T> BodyAsync<T>(string type) where T : Resource
    {
        var resource = FhirJson.Parse(await FhirJson.ReadBodyAsync(Request));
        return resource as T ?? throw FhirException.Invalid($"Очікується ресурс {type}, отримано {resource.TypeName}");
    }

    // ------------------------------------------------------------------ CapabilityStatement

    [HttpGet("metadata")]
    public IActionResult Metadata() => Fhir(FhirCapability.Build(BaseUrl));

    // ------------------------------------------------------------------ Patient / Practitioner / Organization

    [HttpGet("Patient/{id}")]
    public Task<IActionResult> Patient(string id) => Call(async c => ReadResult(await Svc<FhirReadService>().PatientAsync(c, id), "Patient", id));

    [HttpGet("Patient")]
    public Task<IActionResult> Patients() => Call(async c => { var p = Page(); var (items, total) = await Svc<FhirReadService>().SearchPatientsAsync(c, Request.Query, p); return Fhir(SearchSet("Patient", items, total, p)); });

    [HttpGet("Practitioner/{id}")]
    public Task<IActionResult> Practitioner(string id) => Call(async _ => ReadResult(await Svc<FhirReadService>().PractitionerAsync(id), "Practitioner", id));

    [HttpGet("Organization/{id}")]
    public Task<IActionResult> Organization(string id) => Call(async _ => ReadResult(await Svc<FhirReadService>().OrganizationAsync(id), "Organization", id));

    // ------------------------------------------------------------------ ServiceRequest / transaction

    [HttpGet("ServiceRequest/{id}")]
    public Task<IActionResult> ServiceRequest(string id) => Call(async c => ReadResult(await Svc<FhirReadService>().ServiceRequestAsync(c, id), "ServiceRequest", id));

    [HttpGet("ServiceRequest")]
    public Task<IActionResult> ServiceRequests() => Call(async c => { var p = Page(); var (items, total) = await Svc<FhirReadService>().SearchServiceRequestsAsync(c, Request.Query, p); return Fhir(SearchSet("ServiceRequest", items, total, p)); });

    [HttpPost("ServiceRequest")]
    public Task<IActionResult> CreateServiceRequest() => Call(async c =>
    {
        var sr = await BodyAsync<ServiceRequest>("ServiceRequest");
        var o = await Svc<FhirOrderService>().CreateAsync(c, sr);
        var code = int.Parse(o.Status.Split(' ')[0]);
        if (o.Location != null) Response.Headers.Location = $"{BaseUrl}/{o.Location}";
        return Fhir(o.Resource!, code);
    });

    [HttpPut("ServiceRequest/{id}")]
    public Task<IActionResult> UpdateServiceRequest(string id) => Call(async c =>
    {
        var sr = await BodyAsync<ServiceRequest>("ServiceRequest");
        var o = await Svc<FhirOrderService>().UpdateAsync(c, id, sr);
        return Fhir(o.Resource!, int.Parse(o.Status.Split(' ')[0]));
    });

    /// <summary>Transaction Bundle: Patient + ServiceRequest[] → замовлення ЛІС. Усе або нічого.</summary>
    [HttpPost("")]
    public Task<IActionResult> Transaction() => Call(async c =>
    {
        var bundle = await BodyAsync<Bundle>("Bundle");
        return Fhir(await Svc<FhirOrderService>().TransactionAsync(c, bundle));
    });

    // ------------------------------------------------------------------ результати

    [HttpGet("Specimen")]
    public Task<IActionResult> Specimens() => Call(async c => { var p = Page(); var (items, total) = await Svc<FhirReadService>().SearchSpecimensAsync(c, Request.Query, p); return Fhir(SearchSet("Specimen", items, total, p)); });

    [HttpGet("Observation/{id}")]
    public Task<IActionResult> Observation(string id) => Call(async c => ReadResult(await Svc<FhirReadService>().ObservationAsync(c, id), "Observation", id));

    [HttpGet("Observation")]
    public Task<IActionResult> Observations() => Call(async c => { var p = Page(); var (items, total) = await Svc<FhirReadService>().SearchObservationsAsync(c, Request.Query, p); return Fhir(SearchSet("Observation", items, total, p)); });

    [HttpGet("DiagnosticReport/{id}")]
    public Task<IActionResult> DiagnosticReport(string id) => Call(async c => ReadResult(await Svc<FhirReadService>().DiagnosticReportAsync(c, id, BaseUrl), "DiagnosticReport", id));

    [HttpGet("DiagnosticReport")]
    public Task<IActionResult> DiagnosticReports() => Call(async c =>
    {
        var p = Page();
        var (items, total, included) = await Svc<FhirReadService>().SearchReportsAsync(c, Request.Query, p, BaseUrl);
        return Fhir(SearchSet("DiagnosticReport", items, total, p, included));
    });

    /// <summary>PDF бланка (presentedForm.url). Accept: application/fhir+json → ресурс Binary з base64.</summary>
    [HttpGet("Binary/{id}")]
    public Task<IActionResult> Binary(string id) => Call(async c =>
    {
        var file = await Svc<FhirReadService>().ReportFileAsync(c, id, Request.Host.Value) ?? throw FhirException.NotFound("Binary", id);
        Response.Headers.CacheControl = "private, no-store";
        var accept = Request.Headers.Accept.ToString();
        var bytes = file.Pdf ?? System.Text.Encoding.UTF8.GetBytes(file.Html ?? "");
        var type = file.Pdf != null ? "application/pdf" : "text/html";
        if (accept.Contains("fhir+json", StringComparison.OrdinalIgnoreCase) || accept.Contains("application/json", StringComparison.OrdinalIgnoreCase))
            return Fhir(new Binary { Id = id, ContentType = type, Data = bytes });
        return File(bytes, type, file.Pdf != null ? file.FileName : null);
    });

    // ------------------------------------------------------------------ каталог

    [HttpGet("ObservationDefinition")]
    public Task<IActionResult> ObservationDefinitions() => Call(async _ => { var p = Page(); var (items, total) = await Svc<FhirReadService>().SearchObservationDefinitionsAsync(Request.Query, p); return Fhir(SearchSet("ObservationDefinition", items, total, p)); });

    [HttpGet("ActivityDefinition")]
    public Task<IActionResult> ActivityDefinitions() => Call(async _ => { var p = Page(); var (items, total) = await Svc<FhirReadService>().SearchActivityDefinitionsAsync(Request.Query, p); return Fhir(SearchSet("ActivityDefinition", items, total, p)); });

    // ------------------------------------------------------------------ Subscription

    [HttpPost("Subscription")]
    public Task<IActionResult> CreateSubscription() => Call(async c =>
    {
        var s = await BodyAsync<Subscription>("Subscription");
        var created = await Svc<FhirSubscriptionService>().CreateAsync(c, s, HttpContext.RequestAborted);
        Response.Headers.Location = $"{BaseUrl}/Subscription/{created.Id}/_history/1";
        return Fhir(created, 201);
    });

    [HttpGet("Subscription/{id}")]
    public Task<IActionResult> Subscription(string id) => Call(async c => ReadResult(await Svc<FhirSubscriptionService>().ReadAsync(c, id), "Subscription", id));

    [HttpGet("Subscription")]
    public Task<IActionResult> Subscriptions() => Call(async c => { var p = Page(); var (items, total) = await Svc<FhirSubscriptionService>().SearchAsync(c, Request.Query, p); return Fhir(SearchSet("Subscription", items, total, p)); });

    [HttpDelete("Subscription/{id}")]
    public Task<IActionResult> DeleteSubscription(string id) => Call(async c =>
    {
        if (!await Svc<FhirSubscriptionService>().DeleteAsync(c, id)) throw FhirException.NotFound("Subscription", id);
        return Outcome(200, FhirJson.Outcome(OperationOutcome.IssueSeverity.Information, OperationOutcome.IssueType.Informational, "Підписку вимкнено"));
    });

    // ------------------------------------------------------------------ інше

    [HttpGet("{type}")]
    [HttpGet("{type}/{id}")]
    [HttpPost("{type}")]
    [HttpPut("{type}/{id}")]
    [HttpDelete("{type}/{id}")]
    public IActionResult Unsupported(string type) =>
        Outcome(404, FhirJson.Outcome(OperationOutcome.IssueSeverity.Error, OperationOutcome.IssueType.NotSupported, $"Ресурс або операція «{Request.Method} {type}» не підтримується. Перелік — у /fhir/r4/metadata"));
}

/// <summary>CapabilityStatement сервера (/fhir/r4/metadata).</summary>
public static class FhirCapability
{
    public static CapabilityStatement Build(string baseUrl)
    {
        var cs = new CapabilityStatement
        {
            Id = "medlink-lis", Url = baseUrl + "/metadata", Name = "MedLinkLIS", Title = "ЛІС MedLink — FHIR R4",
            Status = PublicationStatus.Active, Date = "2026-12-01", Publisher = "MedLink", Kind = CapabilityStatementKind.Instance,
            Software = new CapabilityStatement.SoftwareComponent { Name = "MedLink LIS", Version = "4.0" },
            Implementation = new CapabilityStatement.ImplementationComponent { Description = "Лабораторна інформаційна система MedLink", Url = baseUrl },
            FhirVersion = FHIRVersion.N4_0_1, Format = new[] { "application/fhir+json", "json" }
        };
        var rest = new CapabilityStatement.RestComponent
        {
            Mode = CapabilityStatement.RestfulCapabilityMode.Server,
            Security = new CapabilityStatement.SecurityComponent { Description = "Ключ інтеграції лабораторії: Authorization: Bearer <ключ> або X-MedLink-Fhir-Key" }
        };
        rest.Interaction.Add(new CapabilityStatement.SystemInteractionComponent { Code = CapabilityStatement.SystemRestfulInteraction.Transaction });

        void Add(string type, CapabilityStatement.TypeRestfulInteraction[] ops, params (string Name, SearchParamType Type)[] search)
        {
            var r = new CapabilityStatement.ResourceComponent { Type = type };
            foreach (var op in ops) r.Interaction.Add(new CapabilityStatement.ResourceInteractionComponent { Code = op });
            foreach (var (name, t) in search) r.SearchParam.Add(new CapabilityStatement.SearchParamComponent { Name = name, Type = t });
            if (search.Length > 0)
            {
                r.SearchParam.Add(new CapabilityStatement.SearchParamComponent { Name = "_count", Type = SearchParamType.Number });
                r.SearchParam.Add(new CapabilityStatement.SearchParamComponent { Name = "_page", Type = SearchParamType.Number });
            }
            rest.Resource.Add(r);
        }
        var read = CapabilityStatement.TypeRestfulInteraction.Read;
        var search = CapabilityStatement.TypeRestfulInteraction.SearchType;
        var create = CapabilityStatement.TypeRestfulInteraction.Create;
        var update = CapabilityStatement.TypeRestfulInteraction.Update;
        var delete = CapabilityStatement.TypeRestfulInteraction.Delete;
        Add("Patient", new[] { read, search }, ("_id", SearchParamType.Token), ("identifier", SearchParamType.Token), ("family", SearchParamType.String), ("birthdate", SearchParamType.Date));
        Add("Practitioner", new[] { read });
        Add("Organization", new[] { read });
        Add("ServiceRequest", new[] { read, search, create, update }, ("_id", SearchParamType.Token), ("identifier", SearchParamType.Token), ("subject", SearchParamType.Reference),
            ("status", SearchParamType.Token), ("_lastUpdated", SearchParamType.Date));
        Add("Specimen", new[] { search }, ("subject", SearchParamType.Reference), ("identifier", SearchParamType.Token), ("based-on", SearchParamType.Reference));
        Add("Observation", new[] { read, search }, ("subject", SearchParamType.Reference), ("based-on", SearchParamType.Reference), ("code", SearchParamType.Token),
            ("category", SearchParamType.Token), ("_lastUpdated", SearchParamType.Date));
        Add("DiagnosticReport", new[] { read, search }, ("_id", SearchParamType.Token), ("subject", SearchParamType.Reference), ("based-on", SearchParamType.Reference),
            ("status", SearchParamType.Token), ("_lastUpdated", SearchParamType.Date), ("_include", SearchParamType.Special));
        Add("Binary", new[] { read });
        Add("ObservationDefinition", new[] { search }, ("code", SearchParamType.Token));
        Add("ActivityDefinition", new[] { search }, ("code", SearchParamType.Token), ("name", SearchParamType.String));
        Add("Subscription", new[] { read, search, create, delete }, ("status", SearchParamType.Token));
        cs.Rest.Add(rest);
        return cs;
    }
}
