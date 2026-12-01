using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

public static class PreauthStatuses
{
    public const string Requested = "REQUESTED";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
    public const string Cancelled = "CANCELLED";
}

[Table("lab_preauth")]
public class LabPreauth : TenantEntity
{
    [MaxLength(32)] public string Number { get; set; } = "";
    [MaxLength(64)] public string PayerId { get; set; } = "";
    [MaxLength(64)] public string PatientId { get; set; } = "";
    [MaxLength(64)] public string? PatientInsuranceId { get; set; }
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(16)] public string Status { get; set; } = "REQUESTED";
    [MaxLength(64)] public string? AuthorizationNumber { get; set; }
    public decimal RequestedAmount { get; set; }
    public decimal ApprovedAmount { get; set; }
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? RequestedById { get; set; }
    public DateTime? DecidedAt { get; set; }
    [MaxLength(64)] public string? DecidedById { get; set; }
    public DateTime? ValidTo { get; set; }
    [MaxLength(512)] public string? RejectReason { get; set; }
    [MaxLength(512)] public string? Note { get; set; }

    [ForeignKey(nameof(PayerId))] public LabPayer? Payer { get; set; }
    [ForeignKey(nameof(PatientId))] public OrdPatient? Patient { get; set; }
    [ForeignKey(nameof(PatientInsuranceId))] public OrdPatientInsurance? PatientInsurance { get; set; }
}

[Table("lab_preauth_item")]
public class LabPreauthItem : TenantEntity
{
    [MaxLength(64)] public string PreauthId { get; set; } = "";
    [MaxLength(64)] public string TestId { get; set; } = "";
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    public decimal Amount { get; set; }
    public bool IsApproved { get; set; }

    [ForeignKey(nameof(PreauthId))] public LabPreauth? Preauth { get; set; }
}

public static class FiscalModes
{
    public const string None = "NONE";
    public const string Rro = "RRO";
    public const string Prro = "PRRO";
    public static readonly string[] All = { None, Rro, Prro };
}

public static class CashShiftStatuses
{
    public const string Open = "OPEN", Closed = "CLOSED";
}

public static class FiscalReceiptStatuses
{
    public const string NotRequired = "NOT_REQUIRED", Pending = "PENDING", Fiscalized = "FISCALIZED", Failed = "FAILED";
}

public static class FinanceExportStatuses
{
    public const string Ready = "READY", Sent = "SENT", Confirmed = "CONFIRMED", Cancelled = "CANCELLED";
}

public static class PerformerInvoiceStatuses
{
    public const string Received = "RECEIVED", Reconciled = "RECONCILED", Disputed = "DISPUTED", Paid = "PAID", Cancelled = "CANCELLED";
}

public static class PerformerLineMatch
{
    public const string Pending = "PENDING", Matched = "MATCHED", AmountDiff = "AMOUNT_DIFF", NotInRegistry = "NOT_IN_REGISTRY", NotPayable = "NOT_PAYABLE", Duplicate = "DUPLICATE";
}

public static class PerformerDecisions
{
    public const string Approved = "APPROVED", Conditional = "CONDITIONAL", NotApproved = "NOT_APPROVED";
    public static readonly string[] All = { Approved, Conditional, NotApproved };
}

[Table("lab_cash_register")]
public class LabCashRegister : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(128)] public string Name { get; set; } = "";
    [MaxLength(8)] public string FiscalMode { get; set; } = "NONE";
    [MaxLength(32)] public string? FiscalNumber { get; set; }
    [MaxLength(32)] public string AdapterCode { get; set; } = "MANUAL";
    public string? DepartmentId { get; set; }
    public bool IsActive { get; set; } = true;

    [ForeignKey(nameof(DepartmentId))] public TnDivision? Department { get; set; }
}

[Table("lab_cash_shift")]
public class LabCashShift : TenantEntity
{
    [MaxLength(64)] public string RegisterId { get; set; } = "";
    [MaxLength(32)] public string Number { get; set; } = "";
    [MaxLength(8)] public string Status { get; set; } = "OPEN";
    public DateTime OpenedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? OpenedById { get; set; }
    public decimal OpeningCash { get; set; }
    public DateTime? ClosedAt { get; set; }
    [MaxLength(64)] public string? ClosedById { get; set; }
    public decimal? ClosingCashActual { get; set; }
    public int? ZReportNumber { get; set; }
    public string? ZReportJson { get; set; }
    /// <summary>Ідентифікатор зміни у зовнішньому ПРРО (з відкриття зміни), передається під час закриття.</summary>
    [MaxLength(64)] public string? FiscalShiftRef { get; set; }
    [MaxLength(512)] public string? Note { get; set; }

    [ForeignKey(nameof(RegisterId))] public LabCashRegister? Register { get; set; }
}

[Table("lab_fiscal_receipt")]
public class LabFiscalReceipt : TenantEntity
{
    [MaxLength(64)] public string PaymentId { get; set; } = "";
    [MaxLength(64)] public string RegisterId { get; set; } = "";
    [MaxLength(64)] public string ShiftId { get; set; } = "";
    [MaxLength(8)] public string Kind { get; set; } = "SALE";
    public decimal Amount { get; set; }
    [MaxLength(16)] public string Method { get; set; } = "CASH";
    [MaxLength(16)] public string Status { get; set; } = "PENDING";
    [MaxLength(64)] public string? FiscalNumber { get; set; }
    public DateTime? FiscalAt { get; set; }
    [MaxLength(32)] public string AdapterCode { get; set; } = "MANUAL";
    [MaxLength(512)] public string? ErrorText { get; set; }
    public string? RequestJson { get; set; }
    /// <summary>Ідентифікатор чека у зовнішньому ПРРО: повторна спроба лише дочитує стан, а не надсилає чек удруге.</summary>
    [MaxLength(64)] public string? ExternalRef { get; set; }

    [ForeignKey(nameof(PaymentId))] public LabPayment? Payment { get; set; }
}

[Table("lab_finance_export")]
public class LabFinanceExport : TenantEntity
{
    [MaxLength(32)] public string Number { get; set; } = "";
    public DateTime PeriodFrom { get; set; }
    public DateTime PeriodTo { get; set; }
    [MaxLength(16)] public string Status { get; set; } = "READY";
    public int ChargesCount { get; set; }
    public int PaymentsCount { get; set; }
    public decimal ChargesAmount { get; set; }
    public decimal PaymentsAmount { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public DateTime? SentAt { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    [MaxLength(128)] public string? ExternalRef { get; set; }
    [MaxLength(512)] public string? Note { get; set; }
}

[Table("lab_performer_invoice")]
public class LabPerformerInvoice : TenantEntity
{
    [MaxLength(64)] public string PerformerId { get; set; } = "";
    [MaxLength(64)] public string Number { get; set; } = "";
    public DateTime InvoiceDate { get; set; } = DateTime.UtcNow;
    public DateTime? PeriodFrom { get; set; }
    public DateTime? PeriodTo { get; set; }
    public decimal Amount { get; set; }
    [MaxLength(16)] public string Status { get; set; } = "RECEIVED";
    public decimal ExpectedAmount { get; set; }
    public decimal Difference { get; set; }
    public DateTime? ReconciledAt { get; set; }
    [MaxLength(64)] public string? ReconciledById { get; set; }
    [MaxLength(512)] public string? ResolveReason { get; set; }
    public decimal PaidAmount { get; set; }
    public DateTime? PaidAt { get; set; }
    [MaxLength(128)] public string? PaymentRef { get; set; }
    [MaxLength(512)] public string? Note { get; set; }

    [ForeignKey(nameof(PerformerId))] public LabPerformer? Performer { get; set; }
}

[Table("lab_performer_invoice_line")]
public class LabPerformerInvoiceLine : TenantEntity
{
    [MaxLength(64)] public string InvoiceId { get; set; } = "";
    [MaxLength(64)] public string? SendOutItemId { get; set; }
    [MaxLength(64)] public string? ExternalOrderNumber { get; set; }
    [MaxLength(64)] public string? ExternalCode { get; set; }
    [MaxLength(256)] public string? Description { get; set; }
    public decimal Amount { get; set; }
    public decimal ExpectedAmount { get; set; }
    [MaxLength(16)] public string MatchStatus { get; set; } = "PENDING";

    [ForeignKey(nameof(InvoiceId))] public LabPerformerInvoice? Invoice { get; set; }
    [ForeignKey(nameof(SendOutItemId))] public LabSendOutItem? SendOutItem { get; set; }
}

[Table("lab_performer_evaluation")]
public class LabPerformerEvaluation : TenantEntity
{
    [MaxLength(64)] public string PerformerId { get; set; } = "";
    public int Year { get; set; }
    public int TatScore { get; set; }
    public int QualityScore { get; set; }
    public int ServiceScore { get; set; }
    public int PriceScore { get; set; }
    public decimal TotalScore { get; set; }
    [MaxLength(16)] public string Decision { get; set; } = "APPROVED";
    public string MetricsJson { get; set; } = "{}";
    [MaxLength(64)] public string? EvaluatedById { get; set; }
    public DateTime EvaluatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? NextReviewAt { get; set; }
    [MaxLength(1024)] public string? Note { get; set; }

    [ForeignKey(nameof(PerformerId))] public LabPerformer? Performer { get; set; }
}
