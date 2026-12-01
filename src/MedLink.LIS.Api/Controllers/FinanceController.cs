using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

[LabModule(LabModules.Finance)]
public sealed class PreauthController : LisControllerBase
{
    private readonly FinancePreauthService _svc;
    public PreauthController(FinancePreauthService svc) => _svc = svc;

    [HttpGet("preauths")]
    [OperationRight(nameof(ApplicationOperations.PreauthRead))]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] string? payerId, [FromQuery] string? orderId, [FromQuery] string? patientId) => Ok(await _svc.ListAsync(status, payerId, orderId, patientId));

    [HttpGet("preauths/{id}")]
    [OperationRight(nameof(ApplicationOperations.PreauthRead))]
    public async Task<IActionResult> Get(string id) => Ok(await _svc.GetAsync(id));

    [HttpPost("preauths")]
    [OperationRight(nameof(ApplicationOperations.PreauthCreate))]
    public async Task<IActionResult> Create([FromBody] PreauthCreateRequest req) => StatusCode(201, await _svc.CreateAsync(req));

    [HttpPost("preauths/{id}/approve")]
    [OperationRight(nameof(ApplicationOperations.PreauthApprove))]
    public async Task<IActionResult> Approve(string id, [FromBody] PreauthApproveRequest req) => Ok(await _svc.ApproveAsync(id, req));

    [HttpPost("preauths/{id}/reject")]
    [OperationRight(nameof(ApplicationOperations.PreauthReject))]
    public async Task<IActionResult> Reject(string id, [FromBody] ReasonBody? req) => Ok(await _svc.RejectAsync(id, req?.Reason));

    [HttpPost("preauths/{id}/cancel")]
    [OperationRight(nameof(ApplicationOperations.PreauthCancel))]
    public async Task<IActionResult> Cancel(string id, [FromBody] ReasonBody? req) => Ok(await _svc.CancelAsync(id, req?.Reason));

    [HttpPost("preauths/{id}/apply")]
    [OperationRight(nameof(ApplicationOperations.PreauthApply))]
    public async Task<IActionResult> Apply(string id, [FromBody] PreauthApplyRequest req) => Ok(await _svc.ApplyAsync(id, req));
}

[LabModule(LabModules.Finance)]
public sealed class CashController : LisControllerBase
{
    private readonly FinanceCashService _svc;
    public CashController(FinanceCashService svc) => _svc = svc;

    [HttpGet("cash/adapters")]
    [OperationRight(nameof(ApplicationOperations.CashRead))]
    public IActionResult Adapters() => Ok(_svc.Adapters());

    [HttpGet("cash/payment-terminal")]
    [OperationRight(nameof(ApplicationOperations.PaymentAdd))]
    public IActionResult PaymentTerminal() => Ok(_svc.PaymentTerminal());

    [HttpGet("cash/registers")]
    [OperationRight(nameof(ApplicationOperations.CashRead))]
    public async Task<IActionResult> Registers([FromQuery] bool includeInactive = false) => Ok(await _svc.RegistersAsync(includeInactive));

    [HttpPost("cash/registers")]
    [OperationRight(nameof(ApplicationOperations.CashRegisterEdit))]
    public async Task<IActionResult> CreateRegister([FromBody] CashRegisterRequest req) => StatusCode(201, await _svc.SaveRegisterAsync(null, req));

    [HttpPut("cash/registers/{id}")]
    [OperationRight(nameof(ApplicationOperations.CashRegisterEdit))]
    public async Task<IActionResult> UpdateRegister(string id, [FromBody] CashRegisterRequest req) => Ok(await _svc.SaveRegisterAsync(id, req));

    [HttpPost("cash/registers/{id}/shifts")]
    [OperationRight(nameof(ApplicationOperations.CashShiftOpen))]
    public async Task<IActionResult> OpenShift(string id, [FromBody] OpenShiftRequest req) => StatusCode(201, await _svc.OpenShiftAsync(id, req));

    [HttpGet("cash/shifts")]
    [OperationRight(nameof(ApplicationOperations.CashRead))]
    public async Task<IActionResult> Shifts([FromQuery] string? registerId, [FromQuery] string? status) => Ok(await _svc.ShiftsAsync(registerId, status));

    [HttpGet("cash/shifts/{id}")]
    [OperationRight(nameof(ApplicationOperations.CashRead))]
    public async Task<IActionResult> Shift(string id) => Ok(await _svc.ShiftAsync(id));

    [HttpPost("cash/shifts/{id}/close")]
    [OperationRight(nameof(ApplicationOperations.CashShiftClose))]
    public async Task<IActionResult> CloseShift(string id, [FromBody] CloseShiftRequest req) => Ok(await _svc.CloseShiftAsync(id, req));

    [HttpGet("cash/shifts/{id}/z-report")]
    [OperationRight(nameof(ApplicationOperations.CashRead))]
    public async Task<IActionResult> ZReport(string id) => Ok(await _svc.ZReportAsync(id));

    /// <summary>Звіт зміни: X-звіт (відкрита) або Z (закрита) з переліком операцій.</summary>
    [HttpGet("cash/shifts/{id}/report")]
    [OperationRight(nameof(ApplicationOperations.CashRead))]
    public async Task<IActionResult> ShiftReport(string id) => Ok(await _svc.ShiftReportAsync(id));

    [HttpGet("cash/fiscal-receipts")]
    [OperationRight(nameof(ApplicationOperations.CashRead))]
    public async Task<IActionResult> Receipts([FromQuery] string? status, [FromQuery] string? shiftId) => Ok(await _svc.ReceiptsAsync(status, shiftId));

    [HttpPost("cash/fiscal-receipts/{id}/confirm")]
    [OperationRight(nameof(ApplicationOperations.FiscalReceiptConfirm))]
    public async Task<IActionResult> Confirm(string id, [FromBody] FiscalConfirmRequest req) => Ok(await _svc.ConfirmReceiptAsync(id, req));

    [HttpPost("cash/fiscal-receipts/{id}/fail")]
    [OperationRight(nameof(ApplicationOperations.FiscalReceiptFail))]
    public async Task<IActionResult> Fail(string id, [FromBody] FiscalFailRequest req) => Ok(await _svc.FailReceiptAsync(id, req));

    [HttpPost("cash/fiscal-receipts/{id}/retry")]
    [OperationRight(nameof(ApplicationOperations.FiscalReceiptRetry))]
    public async Task<IActionResult> Retry(string id) => Ok(await _svc.RetryReceiptAsync(id));

    [HttpGet("finance/exports")]
    [OperationRight(nameof(ApplicationOperations.CashRead))]
    public async Task<IActionResult> Exports([FromQuery] string? status) => Ok(await _svc.ExportsAsync(status));

    [HttpPost("finance/exports")]
    [OperationRight(nameof(ApplicationOperations.FinanceExportCreate))]
    public async Task<IActionResult> CreateExport([FromBody] ExportCreateRequest req) => StatusCode(201, await _svc.CreateExportAsync(req));

    [HttpGet("finance/exports/{id}/payload")]
    [OperationRight(nameof(ApplicationOperations.CashRead))]
    public async Task<IActionResult> ExportPayload(string id) => Content((await _svc.ExportPayloadAsync(id)).GetRawText(), "application/json");

    [HttpPost("finance/exports/{id}/sent")]
    [OperationRight(nameof(ApplicationOperations.FinanceExportMarkSent))]
    public async Task<IActionResult> ExportSent(string id, [FromBody] ExportSentRequest? req) => Ok(await _svc.ExportMarkSentAsync(id, req ?? new()));

    [HttpPost("finance/exports/{id}/confirm")]
    [OperationRight(nameof(ApplicationOperations.FinanceExportConfirm))]
    public async Task<IActionResult> ExportConfirm(string id) => Ok(await _svc.ExportConfirmAsync(id));

    [HttpPost("finance/exports/{id}/cancel")]
    [OperationRight(nameof(ApplicationOperations.FinanceExportCancel))]
    public async Task<IActionResult> ExportCancel(string id) => Ok(await _svc.ExportCancelAsync(id));
}

[LabModule(LabModules.Finance)]
public sealed class FinanceReportsController : LisControllerBase
{
    private readonly FinanceReportService _svc;
    public FinanceReportsController(FinanceReportService svc) => _svc = svc;

    [HttpGet("finance/reports/revenue")]
    [OperationRight(nameof(ApplicationOperations.FinanceReportsRead))]
    public async Task<IActionResult> Revenue([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? groupBy) => Ok(await _svc.RevenueAsync(from, to, groupBy));

    [HttpGet("finance/reports/receivables")]
    [OperationRight(nameof(ApplicationOperations.FinanceReportsRead))]
    public async Task<IActionResult> Receivables([FromQuery] DateTime? asOf) => Ok(await _svc.ReceivablesAsync(asOf));

    [HttpGet("finance/reports/margin")]
    [OperationRight(nameof(ApplicationOperations.FinanceReportsRead))]
    public async Task<IActionResult> Margin([FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.MarginAsync(from, to));
}

[LabModule(LabModules.Finance)]
public sealed class PerformerSettlementsController : LisControllerBase
{
    private readonly PerformerSettlementService _svc;
    public PerformerSettlementsController(PerformerSettlementService svc) => _svc = svc;

    [HttpGet("performer-invoices")]
    [OperationRight(nameof(ApplicationOperations.PerformerSettlementsRead))]
    public async Task<IActionResult> Invoices([FromQuery] string? performerId, [FromQuery] string? status) => Ok(await _svc.InvoicesAsync(performerId, status));

    [HttpGet("performer-invoices/{id}")]
    [OperationRight(nameof(ApplicationOperations.PerformerSettlementsRead))]
    public async Task<IActionResult> Invoice(string id) => Ok(await _svc.GetInvoiceAsync(id));

    [HttpPost("performer-invoices")]
    [OperationRight(nameof(ApplicationOperations.PerformerInvoiceCreate))]
    public async Task<IActionResult> Create([FromBody] PerformerInvoiceRequest req) => StatusCode(201, await _svc.CreateInvoiceAsync(req));

    [HttpPost("performer-invoices/{id}/reconcile")]
    [OperationRight(nameof(ApplicationOperations.PerformerInvoiceReconcile))]
    public async Task<IActionResult> Reconcile(string id) => Ok(await _svc.ReconcileAsync(id));

    [HttpPost("performer-invoices/{id}/resolve")]
    [OperationRight(nameof(ApplicationOperations.PerformerInvoiceResolve))]
    public async Task<IActionResult> Resolve(string id, [FromBody] PerformerInvoiceResolveRequest req) => Ok(await _svc.ResolveAsync(id, req));

    [HttpPost("performer-invoices/{id}/pay")]
    [OperationRight(nameof(ApplicationOperations.PerformerInvoicePay))]
    public async Task<IActionResult> Pay(string id, [FromBody] PerformerInvoicePayRequest? req) => Ok(await _svc.PayAsync(id, req ?? new()));

    [HttpPost("performer-invoices/{id}/cancel")]
    [OperationRight(nameof(ApplicationOperations.PerformerInvoiceCancel))]
    public async Task<IActionResult> Cancel(string id, [FromBody] ReasonBody? req) => Ok(await _svc.CancelAsync(id, req?.Reason));

    [HttpGet("performer-settlements")]
    [OperationRight(nameof(ApplicationOperations.PerformerSettlementsRead))]
    public async Task<IActionResult> Settlements([FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.SettlementsAsync(from, to));

    [HttpGet("performer-quality")]
    [OperationRight(nameof(ApplicationOperations.PerformerSettlementsRead))]
    public async Task<IActionResult> Quality([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? performerId) => Ok(await _svc.QualityAsync(from, to, performerId));

    [HttpGet("performer-evaluations")]
    [OperationRight(nameof(ApplicationOperations.PerformerSettlementsRead))]
    public async Task<IActionResult> Evaluations([FromQuery] string? performerId, [FromQuery] int? year) => Ok(await _svc.EvaluationsAsync(performerId, year));

    [HttpPost("performer-evaluations")]
    [OperationRight(nameof(ApplicationOperations.PerformerEvaluationSave))]
    public async Task<IActionResult> Evaluate([FromBody] PerformerEvaluationRequest req) => Ok(await _svc.EvaluateAsync(req));
}
