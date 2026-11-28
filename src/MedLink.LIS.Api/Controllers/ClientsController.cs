// FR-REF-002: лабораторія як виконавець для клінік — клієнти, реєстр замовлень клініки, замовлення клієнта, рахунки/акти за період
using Core.Security;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class ClientsController : LisControllerBase
{
    private readonly ClientService _svc;
    private readonly BillingService _billing;
    public ClientsController(ClientService svc, BillingService billing) { _svc = svc; _billing = billing; }

    [HttpPost("clients")] [OperationRight(nameof(ApplicationOperations.PayersEdit))] public async Task<IActionResult> CreateClient([FromBody] LabPayer req) { req.Kind = PayerKinds.Clinic; return StatusCode(201, await _billing.SavePayerAsync(null, req)); }
    [HttpPut("clients/{id}")] [OperationRight(nameof(ApplicationOperations.PayersEdit))] public async Task<IActionResult> UpdateClient(string id, [FromBody] LabPayer req) { req.Kind = PayerKinds.Clinic; return Ok(await _billing.SavePayerAsync(id, req)); }
    [HttpDelete("clients/{id}")] [OperationRight(nameof(ApplicationOperations.PayerDelete))] public async Task<IActionResult> DeleteClient(string id) => Ok(await _billing.DeletePayerAsync(id, PayerKinds.Clinic));

    /// <summary>Клініки-клієнти (платники kind=CLINIC) зі статистикою замовлень і невиставлених сум.</summary>
    [HttpGet("clients")] [OperationRight(nameof(ApplicationOperations.OrdersRead))] public async Task<IActionResult> Clients() => Ok(await _svc.ClientsAsync());

    /// <summary>Замовлення клієнта зі статусами результатів і посиланнями на бланки (основа порталу клієнта).</summary>
    [HttpGet("clients/{id}/orders")] [OperationRight(nameof(ApplicationOperations.OrdersRead))] public async Task<IActionResult> Orders(string id, [FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.OrdersAsync(id, from, to));

    /// <summary>Імпорт реєстру замовлень клініки (CSV/XLSX). dryRun=true — перевірка без створення.</summary>
    [HttpPost("clients/{id}/registry")]
    [OperationRight(nameof(ApplicationOperations.ClientRegistryImport))]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(20_000_000)]
    public async Task<IActionResult> Registry(string id, IFormFile file, [FromQuery] bool dryRun = true)
    {
        if (file == null || file.Length == 0) throw new ValidationException("Файл не передано (поле form-data «file»)");
        await using var s = file.OpenReadStream();
        return Ok(await _svc.ImportAsync(id, s, file.FileName, dryRun));
    }

    /// <summary>Зведений рахунок/акт платнику (клініка, страхова, підприємство, НСЗУ) за період по невиставлених нарахуваннях.</summary>
    [HttpPost("payers/{id}/invoices/period")] [OperationRight(nameof(ApplicationOperations.PayerPeriodInvoice))] public async Task<IActionResult> PeriodInvoice(string id, [FromBody] PeriodInvoiceRequest req) => StatusCode(201, await _svc.PeriodInvoiceAsync(id, req));
    [HttpGet("payers/{id}/invoices")] public async Task<IActionResult> Invoices(string id) => Ok(await _svc.InvoicesAsync(id));
}
