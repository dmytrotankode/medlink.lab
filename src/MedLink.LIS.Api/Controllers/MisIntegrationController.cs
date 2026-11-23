using System.Text;
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class InterventionsController : LisControllerBase
{
    private readonly MisCatalogService _svc;
    public InterventionsController(MisCatalogService svc) => _svc = svc;

    [HttpGet("interventions")]
    [OperationRight(nameof(ApplicationOperations.MisCatalogRead))]
    public async Task<IActionResult> List([FromQuery] string? search, [FromQuery] string? status) => Ok(await _svc.InterventionsAsync(search, status));

    [HttpPost("interventions/sync")]
    [OperationRight(nameof(ApplicationOperations.InterventionsSync))]
    public async Task<IActionResult> Sync() => Ok(await _svc.SyncAsync());

    [HttpGet("intervention-map")]
    [OperationRight(nameof(ApplicationOperations.MisCatalogRead))]
    public async Task<IActionResult> Maps() => Ok(await _svc.MapsAsync());

    [HttpGet("intervention-map/suggest")]
    [OperationRight(nameof(ApplicationOperations.MisCatalogRead))]
    public async Task<IActionResult> Suggest([FromQuery] string interventionId) => Ok(await _svc.SuggestAsync(interventionId));

    [HttpGet("intervention-map/coverage")]
    [OperationRight(nameof(ApplicationOperations.MisCatalogRead))]
    public async Task<IActionResult> Coverage() => Ok(await _svc.CoverageAsync());

    [HttpGet("intervention-map/{id}")]
    [OperationRight(nameof(ApplicationOperations.MisCatalogRead))]
    public async Task<IActionResult> Map(string id) => Ok(await _svc.MapAsync(id));

    [HttpPost("intervention-map")]
    [OperationRight(nameof(ApplicationOperations.InterventionMapEdit))]
    public async Task<IActionResult> Create([FromBody] InterventionMapRequest req) => Ok(await _svc.SaveMapAsync(null, req));

    [HttpPut("intervention-map/{id}")]
    [OperationRight(nameof(ApplicationOperations.InterventionMapEdit))]
    public async Task<IActionResult> Update(string id, [FromBody] InterventionMapRequest req) => Ok(await _svc.SaveMapAsync(id, req));

    [HttpDelete("intervention-map/{id}")]
    [OperationRight(nameof(ApplicationOperations.InterventionMapDelete))]
    public async Task<IActionResult> Delete(string id) { await _svc.DeleteMapAsync(id); return NoContent(); }

    [HttpGet("analyzers/{id}/services")]
    [OperationRight(nameof(ApplicationOperations.MisCatalogRead))]
    public async Task<IActionResult> AnalyzerServices(string id) => Ok(await _svc.AnalyzerServicesAsync(id));

    [HttpPut("analyzers/{id}/services")]
    [OperationRight(nameof(ApplicationOperations.AnalyzerServicesEdit))]
    public async Task<IActionResult> SaveAnalyzerServices(string id, [FromBody] List<AnalyzerServiceItem> items, [FromQuery] bool dryRun = false) => Ok(await _svc.SaveAnalyzerServicesAsync(id, items, dryRun));

    [HttpPost("analyzers/{id}/services/prefill")]
    [OperationRight(nameof(ApplicationOperations.AnalyzerServicesPrefill))]
    public async Task<IActionResult> Prefill(string id) => Ok(await _svc.PrefillAsync(id));

    [HttpGet("analyzer-services/matrix")]
    [OperationRight(nameof(ApplicationOperations.MisCatalogRead))]
    public async Task<IActionResult> Matrix() => Ok(await _svc.MatrixAsync());

    [HttpGet("analyzer-services/export")]
    [OperationRight(nameof(ApplicationOperations.MisCatalogRead))]
    public async Task<IActionResult> Export() => File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(await _svc.MatrixCsvAsync())).ToArray(), "text/csv; charset=utf-8", "analyzer-services.csv");

    [HttpPost("analyzer-services/import")]
    [OperationRight(nameof(ApplicationOperations.AnalyzerServicesImport))]
    public async Task<IActionResult> Import([FromQuery] bool dryRun = true)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        return Ok(await _svc.ImportMatrixCsvAsync(await reader.ReadToEndAsync(), dryRun));
    }

    [HttpGet("analyzer-services/{key}")]
    [OperationRight(nameof(ApplicationOperations.MisCatalogRead))]
    public async Task<IActionResult> Card(string key) => Ok(await _svc.ServiceCardAsync(key));

    [HttpPut("analyzer-services/{key}")]
    [OperationRight(nameof(ApplicationOperations.AnalyzerServiceCardEdit))]
    public async Task<IActionResult> SaveCard(string key, [FromBody] ServiceCardUpdateRequest req) => Ok(await _svc.SaveServiceCardAsync(key, req));
}

public sealed class MisController : LisControllerBase
{
    private readonly MisCatalogService _catalog;
    private readonly MisReferralService _referrals;
    public MisController(MisCatalogService catalog, MisReferralService referrals) { _catalog = catalog; _referrals = referrals; }

    [HttpGet("mis/catalog")]
    [OperationRight(nameof(ApplicationOperations.MisServiceCatalogRead))]
    public async Task<IActionResult> Catalog()
    {
        var (body, version) = await _catalog.CatalogAsync();
        var etag = $"\"{version}\"";
        if (Request.Headers.IfNoneMatch.ToString() == etag) return StatusCode(304);
        Response.Headers.ETag = etag;
        return Ok(body);
    }

    [HttpGet("mis/catalog/packages")]
    [OperationRight(nameof(ApplicationOperations.MisServiceCatalogRead))]
    public async Task<IActionResult> Packages() => Ok(await _catalog.PackagesAsync());

    [HttpPost("mis/referrals")]
    [OperationRight(nameof(ApplicationOperations.MisReferralCreate))]
    public async Task<IActionResult> Create([FromBody] MisReferralRequest req, [FromServices] PathologyService pathology)
    {
        if (!string.Equals(req.Type, "PATHOLOGY", StringComparison.OrdinalIgnoreCase)) return StatusCode(201, await _referrals.CreateAsync(req));
        var p = req.Pathology ?? throw Infrastructure.ValidationException.Field("pathology", "Для type=PATHOLOGY потрібен блок pathology");
        if (string.IsNullOrWhiteSpace(p.PatientId)) p.PatientId = req.PatientId;
        p.MisReferralId ??= req.MisReferralId; p.ReferralNumber ??= req.ReferralNumber; p.HospitalizationId ??= req.HospitalizationId;
        p.Department ??= req.Department; p.Ward ??= req.Ward; p.DoctorId ??= req.DoctorId; p.DoctorName ??= req.DoctorName; p.ClinicalData ??= req.ClinicalNotes;
        p.ClinicalDiagnosis ??= req.Icd10; p.EhealthReferralNumber ??= req.EhealthReferralNumber; p.PartnerName ??= req.PartnerName; p.CreatedAt ??= req.ReceivedAt;
        if (req.Source != null && p.Source == Data.Entities.ReferralSources.Inpatient) p.Source = req.Source;
        if (req.Priority.Equals("CITO", StringComparison.OrdinalIgnoreCase)) p.Kind = "CITO";
        return StatusCode(201, await pathology.CreateReferralAsync(p));
    }

    [HttpGet("mis/referrals")]
    [OperationRight(nameof(ApplicationOperations.MisReferralsRead))]
    public async Task<IActionResult> List([FromQuery] int take = 100) => Ok(await _referrals.ListAsync(take));

    [HttpGet("mis/referrals/{id}")]
    [OperationRight(nameof(ApplicationOperations.MisReferralsRead))]
    public async Task<IActionResult> Get(string id) => Ok(await _referrals.GetAsync(id));

    [HttpPost("mis/referrals/{id}/cancel")]
    [OperationRight(nameof(ApplicationOperations.MisReferralCancel))]
    public async Task<IActionResult> Cancel(string id, [FromBody] ReasonBody? body) => Ok(await _referrals.CancelAsync(id, body?.Reason));

    [HttpPut("mis/referrals/{id}/items/{itemId}/indicators")]
    [OperationRight(nameof(ApplicationOperations.MisReferralIndicatorsSet))]
    public async Task<IActionResult> Indicators(string id, string itemId, [FromBody] ItemIndicatorsRequest req) => Ok(await _referrals.SetIndicatorsAsync(id, itemId, req));

    [HttpGet("distribution/inbox")]
    [OperationRight(nameof(ApplicationOperations.DistributionRead))]
    public async Task<IActionResult> Inbox([FromQuery] string? state, [FromQuery] string? source) => Ok(await _referrals.InboxAsync(state, source));

    [HttpGet("distribution/{orderId}")]
    [OperationRight(nameof(ApplicationOperations.DistributionRead))]
    public async Task<IActionResult> Proposal(string orderId) => Ok(await _referrals.ProposalAsync(orderId));

    [HttpPut("distribution/{orderId}")]
    [OperationRight(nameof(ApplicationOperations.DistributionChange))]
    public async Task<IActionResult> Change(string orderId, [FromBody] List<DistributionChange> changes) => Ok(await _referrals.ChangeAsync(orderId, changes));

    [HttpPost("distribution/{orderId}/auto")]
    [OperationRight(nameof(ApplicationOperations.DistributionAuto))]
    public async Task<IActionResult> Auto(string orderId) => Ok(await _referrals.AutoAsync(orderId));

    [HttpPost("distribution/{orderId}/confirm")]
    [OperationRight(nameof(ApplicationOperations.DistributionConfirm))]
    public async Task<IActionResult> Confirm(string orderId, [FromBody] DistributionConfirmRequest? req) => Ok(await _referrals.ConfirmAsync(orderId, req ?? new()));
}

public sealed class ReasonBody
{
    public string? Reason { get; set; }
}

public sealed class RoutingPreviewRequest
{
    public string? ProfileId { get; set; }
    public List<string> TestCodes { get; set; } = new();
    public bool Cito { get; set; }
}

public sealed class RerouteOrderRequest
{
    public string AnalyzerId { get; set; } = "";
    public string? Reason { get; set; }
    public List<string>? OrderTestIds { get; set; }
}

public sealed class ReassignRequest
{
    public string AnalyzerId { get; set; } = "";
    public string? Reason { get; set; }
}

public sealed class RoutingController : LisControllerBase
{
    private readonly RoutingService _routing;
    private readonly Data.LisDbContext _db;
    public RoutingController(RoutingService routing, Data.LisDbContext db) { _routing = routing; _db = db; }

    [HttpGet("order-tests/{id}/analyzer-candidates")]
    [OperationRight(nameof(ApplicationOperations.RoutingRead))]
    public async Task<IActionResult> TestCandidates(string id) => Ok(await _routing.CandidatesForTestAsync(id));

    [HttpPost("orders/{id}/reroute")]
    [OperationRight(nameof(ApplicationOperations.OrderReroute))]
    public async Task<IActionResult> RerouteOrder(string id, [FromBody] RerouteOrderRequest req)
    {
        var res = await _routing.RerouteOrderAsync(id, req.AnalyzerId, req.Reason, req.OrderTestIds);
        await _db.SaveChangesAsync();
        return Ok(res);
    }

    [HttpPost("routing/preview")]
    [OperationRight(nameof(ApplicationOperations.RoutingPreview))]
    public async Task<IActionResult> Preview([FromBody] RoutingPreviewRequest req) => Ok(await _routing.PreviewAsync(req.ProfileId, req.TestCodes, req.Cito));

    [HttpGet("routing/log")]
    [OperationRight(nameof(ApplicationOperations.RoutingRead))]
    public async Task<IActionResult> Log([FromQuery] string? orderTestId, [FromQuery] string? orderId, [FromQuery] int take = 200) => Ok(await _routing.LogAsync(orderTestId, orderId, take));

    [HttpGet("analyzers/{id}/queue")]
    [OperationRight(nameof(ApplicationOperations.RoutingRead))]
    public async Task<IActionResult> Queue(string id) => Ok(await _routing.QueueAsync(id));

    [HttpPut("order-tests/{id}/analyzer")]
    [OperationRight(nameof(ApplicationOperations.OrderTestReroute))]
    public async Task<IActionResult> Reassign(string id, [FromBody] ReassignRequest req)
    {
        var t = await _routing.ReassignAsync(id, req.AnalyzerId, req.Reason);
        await _db.SaveChangesAsync();
        return Ok(new { orderTestId = t.Id, t.TestCode, analyzerId = t.AssignedAnalyzerId, t.RoutedBy, t.RoutingStatus });
    }

    [HttpPost("analyzers/{id}/reroute")]
    [OperationRight(nameof(ApplicationOperations.AnalyzerQueueReroute))]
    public async Task<IActionResult> Reroute(string id, [FromBody] ReasonBody? body)
    {
        var res = await _routing.RerouteFromAsync(id, null, body?.Reason ?? "Прилад без зв'язку", onlineOnly: true);
        await _db.SaveChangesAsync();
        return Ok(res);
    }
}
