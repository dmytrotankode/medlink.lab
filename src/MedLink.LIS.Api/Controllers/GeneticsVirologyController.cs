// Генетика та вірусологія (FR-TL-033): каталог, розгортання типових довідників, інтерпретація вірусного навантаження, згода.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class GeneticsVirologyController : LisControllerBase
{
    private readonly GeneticsVirologyService _svc;
    public GeneticsVirologyController(GeneticsVirologyService svc) => _svc = svc;

    [HttpGet("genetics-virology/catalog")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Catalog() => Ok(await _svc.CatalogAsync());

    /// <summary>Створює відсутні підрозділи, показники, панелі та ПЛР-протоколи (права — як у налаштувань ПЛР/ІФА).</summary>
    [HttpPost("genetics-virology/provision")]
    [OperationRight(nameof(ApplicationOperations.PlateAssaySettings))]
    public async Task<IActionResult> Provision() => Ok(await _svc.ProvisionAsync());

    [HttpPost("genetics-virology/interpret")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public IActionResult Interpret([FromBody] ViralInterpretRequest req) => Ok(_svc.Interpret(req));

    [HttpPost("genetics-virology/consent-check")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> ConsentCheck([FromBody] GeneticConsentCheckRequest req) => Ok(await _svc.ConsentCheckAsync(req.PatientId ?? "", req.TestCodes));
}

public sealed class GeneticConsentCheckRequest
{
    public string? PatientId { get; set; }
    public List<string>? TestCodes { get; set; }
}
