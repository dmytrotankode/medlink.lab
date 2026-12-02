using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

public static class ExchangeSystems
{
    public const string Payment = "PAYMENT", Prro = "PRRO", Insurance = "INSURANCE", Accounting = "ACCOUNTING";
}

public static class ExchangeOperations
{
    public const string PosPurchase = "POS_PURCHASE", PosRefund = "POS_REFUND", PaymentCallback = "PAYMENT_CALLBACK";
    public const string FiscalSale = "FISCAL_SALE", FiscalReturn = "FISCAL_RETURN", ZReport = "Z_REPORT";
    public const string PolicyCheck = "POLICY_CHECK", Guarantee = "GUARANTEE", Registry = "REGISTRY";
    public const string AccountingPackage = "ACCOUNTING_PACKAGE";
}

public static class ExchangeStatuses
{
    public const string Pending = "PENDING", Done = "DONE", Failed = "FAILED";
}

/// <summary>[ЛІС] lab_integration_exchange — журнал обміну із зовнішніми сервісами (еквайринг і POS, ПРРО, страхові, бухгалтерія): що надіслано, ідентифікатор у зовнішній системі, результат.</summary>
[Table("lab_integration_exchange")]
public class LabIntegrationExchange : TenantEntity
{
    /// <summary>PAYMENT | PRRO | INSURANCE | ACCOUNTING</summary>
    [MaxLength(16)] public string System { get; set; } = "";
    [MaxLength(32)] public string Operation { get; set; } = "";
    /// <summary>Об'єкт ЛІС: lab_preauth, lab_invoice, lab_finance_export, ord_patient_insurance, lab_order, lab_cash_register.</summary>
    [MaxLength(32)] public string? EntityType { get; set; }
    [MaxLength(64)] public string? EntityId { get; set; }
    /// <summary>Ідентифікатор операції в зовнішній системі (платіж, гарантійний запит, реєстр, пакет).</summary>
    [MaxLength(128)] public string? ExternalId { get; set; }
    /// <summary>Номер документа зовнішньої системи (RRN, номер гарантійного листа, акта, проведення, фіскальний номер).</summary>
    [MaxLength(128)] public string? ExternalRef { get; set; }
    /// <summary>PENDING | DONE | FAILED</summary>
    [MaxLength(16)] public string Status { get; set; } = ExchangeStatuses.Pending;
    [MaxLength(32)] public string? ResultCode { get; set; }
    [MaxLength(1024)] public string? ResultText { get; set; }
    public decimal? Amount { get; set; }
    public string? RequestJson { get; set; }
    public string? ResponseJson { get; set; }
    public int Attempts { get; set; }
    public DateTime? NextCheckAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}
