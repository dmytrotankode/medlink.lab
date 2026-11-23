// FR-GAP-060: платники, прайс-листи й пакети, поліси пацієнтів, розрахунок, оплата, рахунки, друк документів
using Core.Security;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class BillingController : LisControllerBase
{
    private readonly BillingService _svc;
    private readonly TubePlanService _tubes;
    private readonly FinanceCashService _cash;
    public BillingController(BillingService svc, TubePlanService tubes, FinanceCashService cash) { _svc = svc; _tubes = tubes; _cash = cash; }

    [HttpGet("payers")] public async Task<IActionResult> Payers() => Ok(await _svc.PayersAsync());
    [HttpPost("payers")] [OperationRight(nameof(ApplicationOperations.PayersEdit))] public async Task<IActionResult> CreatePayer([FromBody] LabPayer req) => StatusCode(201, await _svc.SavePayerAsync(null, req));
    [HttpPut("payers/{id}")] [OperationRight(nameof(ApplicationOperations.PayersEdit))] public async Task<IActionResult> UpdatePayer(string id, [FromBody] LabPayer req) => Ok(await _svc.SavePayerAsync(id, req));
    [HttpDelete("payers/{id}")] [OperationRight(nameof(ApplicationOperations.PayerDelete))] public async Task<IActionResult> DeletePayer(string id) => Ok(await _svc.DeletePayerAsync(id));

    [HttpGet("price-lists")] public async Task<IActionResult> PriceLists() => Ok(await _svc.PriceListsAsync());
    [HttpPost("price-lists")] [OperationRight(nameof(ApplicationOperations.PriceListsEdit))] public async Task<IActionResult> CreatePriceList([FromBody] PriceListRequest req) => StatusCode(201, await _svc.SavePriceListAsync(null, req));
    [HttpPut("price-lists/{id}")] [OperationRight(nameof(ApplicationOperations.PriceListsEdit))] public async Task<IActionResult> UpdatePriceList(string id, [FromBody] PriceListRequest req) => Ok(await _svc.SavePriceListAsync(id, req));
    [HttpDelete("price-lists/{id}")] [OperationRight(nameof(ApplicationOperations.PriceListDelete))] public async Task<IActionResult> DeletePriceList(string id) => Ok(await _svc.DeletePriceListAsync(id));
    [HttpPost("price-lists/{id}/packages")] [OperationRight(nameof(ApplicationOperations.PricePackageEdit))] public async Task<IActionResult> CreatePackage(string id, [FromBody] PackageSaveRequest req) => StatusCode(201, await _svc.SavePackageAsync(id, null, req));
    [HttpPut("price-lists/{id}/packages/{packageId}")] [OperationRight(nameof(ApplicationOperations.PricePackageEdit))] public async Task<IActionResult> UpdatePackage(string id, string packageId, [FromBody] PackageSaveRequest req) => Ok(await _svc.SavePackageAsync(id, packageId, req));
    [HttpDelete("price-lists/{id}/packages/{packageId}")] [OperationRight(nameof(ApplicationOperations.PricePackageDelete))] public async Task<IActionResult> DeletePackage(string id, string packageId) => Ok(await _svc.DeletePackageAsync(id, packageId));

    [HttpPost("price-lists/{id}/import-prices")]
    [OperationRight(nameof(ApplicationOperations.PriceListPricesImport))]
    [Consumes("text/plain", "text/csv", "application/json", "multipart/form-data")]
    [RequestSizeLimit(20_000_000)]
    public async Task<IActionResult> ImportPrices(string id, [FromQuery] bool dryRun = true)
    {
        string content;
        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync();
            var file = form.Files.FirstOrDefault() ?? throw new ValidationException("Файл не передано (поле form-data «file»)");
            using var fr = new StreamReader(file.OpenReadStream());
            content = await fr.ReadToEndAsync();
        }
        else { using var reader = new StreamReader(Request.Body); content = await reader.ReadToEndAsync(); }
        if (string.IsNullOrWhiteSpace(content)) throw new ValidationException("Порожнє тіло запиту");
        return Ok(await _svc.ImportPricesAsync(id, content, dryRun));
    }

    /// <summary>Страхові поліси пацієнта ([MedLink-new] mis_patient_insurance).</summary>
    [HttpGet("patients/{patientId}/insurances")] public async Task<IActionResult> Insurances(string patientId) => Ok(await _svc.PatientInsurancesAsync(patientId));
    [HttpPost("patients/{patientId}/insurances")] [OperationRight(nameof(ApplicationOperations.PatientInsurancesEdit))] public async Task<IActionResult> AddInsurance(string patientId, [FromBody] PatientInsuranceRequest req) => StatusCode(201, await _svc.SavePatientInsuranceAsync(patientId, null, req));
    [HttpPut("patients/{patientId}/insurances/{id}")] [OperationRight(nameof(ApplicationOperations.PatientInsurancesEdit))] public async Task<IActionResult> UpdateInsurance(string patientId, string id, [FromBody] PatientInsuranceRequest req) => Ok(await _svc.SavePatientInsuranceAsync(patientId, id, req));

    /// <summary>Попередній розрахунок вартості для діалогу замовлення (платник, покриття, пакети, франшиза).</summary>
    [HttpPost("billing/quote")] [OperationRight(nameof(ApplicationOperations.BillingQuote))] public async Task<IActionResult> Quote([FromBody] QuoteRequest req) => Ok(await _svc.QuoteAsync(req, _tubes));

    [HttpGet("orders/{id}/billing")] public async Task<IActionResult> Billing(string id) => Ok(await _svc.BillingAsync(id));
    [HttpPut("orders/{id}/payer")] [OperationRight(nameof(ApplicationOperations.OrderPayerChange))] public async Task<IActionResult> SetPayer(string id, [FromBody] SetPayerRequest req) => Ok(await _svc.SetPayerAsync(id, req));
    [HttpPut("orders/{id}/charges/{chargeId}/patient-choice")] [OperationRight(nameof(ApplicationOperations.ChargePatientChoiceChange))] public async Task<IActionResult> PatientChoice(string id, string chargeId, [FromQuery] bool patientPays = true) => Ok(await _svc.SetPatientChoiceAsync(id, chargeId, patientPays));
    [HttpPost("orders/{id}/payments")] [OperationRight(nameof(ApplicationOperations.PaymentAdd))] public async Task<IActionResult> Pay(string id, [FromBody] PaymentRequest req) => Ok(string.IsNullOrWhiteSpace(req.RegisterId) ? await _svc.AddPaymentAsync(id, req) : await _cash.PayAsync(id, req));
    [HttpPost("orders/{id}/invoice")] [OperationRight(nameof(ApplicationOperations.InvoiceIssue))] public async Task<IActionResult> Invoice(string id) => StatusCode(201, await _svc.IssueInvoiceAsync(id));

    /// <summary>Друк: замовлення-квитанція пацієнту (HTML).</summary>
    [HttpGet("orders/{id}/receipt")] public async Task<IActionResult> Receipt(string id) => Content(await _svc.OrderReceiptHtmlAsync(id), "text/html; charset=utf-8");
    /// <summary>Друк: рахунок платнику (HTML).</summary>
    [HttpPost("invoices/{id}/cancel")] [OperationRight(nameof(ApplicationOperations.InvoiceCancel))] public async Task<IActionResult> CancelInvoice(string id, [FromBody] SendOutItemRejectRequest req) => Ok(await _svc.CancelInvoiceAsync(id, req.Reason));
    [HttpPost("invoices/{id}/paid")] [OperationRight(nameof(ApplicationOperations.InvoiceMarkPaid))] public async Task<IActionResult> InvoicePaid(string id) => Ok(await _svc.MarkInvoicePaidAsync(id));
    [HttpGet("invoices/{id}/print")] public async Task<IActionResult> InvoicePrint(string id) => Content(await _svc.InvoiceHtmlAsync(id), "text/html; charset=utf-8");
}
