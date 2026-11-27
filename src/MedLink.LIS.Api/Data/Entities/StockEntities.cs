// Склад витратних матеріалів і собівартість (FR-REA-005…008): номенклатура, мінімальні/максимальні залишки за підрозділом,
// рух (надходження, переміщення, списання, автосписання на тест, інвентаризація), заявки на закупівлю, норми витрат на тест.
// Залишок = сума рухів (журнал рухів — єдине джерело істини, записи не редагуються).
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>[ЛІС] Позиція номенклатури складу: реагент, пробірка, наконечник, кювета, контроль, калібратор, ЗІЗ…</summary>
[Table("lab_stock_item")]
public class LabStockItem : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>REAGENT | TUBE | TIP | CUVETTE | CONTROL | CALIBRATOR | PPE | OTHER (StockCategories).</summary>
    [MaxLength(16)] public string Category { get; set; } = StockCategories.Other;
    /// <summary>Одиниця обліку: шт, мл, тест…</summary>
    [MaxLength(32)] public string Unit { get; set; } = "шт";
    /// <summary>Кратність упаковки (одиниць обліку в упаковці).</summary>
    public int PackSize { get; set; } = 1;
    [MaxLength(256)] public string? Supplier { get; set; }
    [MaxLength(64)] public string? CatalogNumber { get; set; }
    /// <summary>Ціна закупівлі за упаковку (грн).</summary>
    public decimal PackPrice { get; set; }
    /// <summary>Позиція номенклатури реагентів (lab_reagent_item), якщо це реагент.</summary>
    [MaxLength(64)] public string? ReagentItemId { get; set; }
    /// <summary>Тип пробірки (lab_tube_type): тара плану пробірок списується по одній на взяту пробірку цього типу.</summary>
    public int? TubeTypeId { get; set; }
    public bool IsActive { get; set; } = true;
}

public static class StockCategories
{
    public const string Reagent = "REAGENT", Tube = "TUBE", Tip = "TIP", Cuvette = "CUVETTE", Control = "CONTROL", Calibrator = "CALIBRATOR", Ppe = "PPE", Other = "OTHER";
    public static readonly string[] All = { Reagent, Tube, Tip, Cuvette, Control, Calibrator, Ppe, Other };
    public static string Label(string s) => s switch
    {
        Reagent => "Реагент", Tube => "Пробірка", Tip => "Наконечник", Cuvette => "Кювета", Control => "Контрольний матеріал", Calibrator => "Калібратор",
        Ppe => "Засоби захисту", _ => "Інше"
    };
}

/// <summary>[ЛІС] Мінімальний і максимальний залишок позиції в підрозділі (порожній підрозділ — склад лабораторії).</summary>
[Table("lab_stock_level")]
public class LabStockLevel : TenantEntity
{
    [MaxLength(64)] public string ItemId { get; set; } = "";
    [MaxLength(64)] public string? DivisionId { get; set; }
    public decimal MinQty { get; set; }
    /// <summary>Максимальний рівень: заявка доповнює залишок до нього.</summary>
    public decimal MaxQty { get; set; }
}

/// <summary>[ЛІС] Рух складу. Qty зі знаком: + надходження/переміщення до/надлишок; − списання/переміщення з/нестача.</summary>
[Table("lab_stock_movement")]
public class LabStockMovement : TenantEntity
{
    [MaxLength(64)] public string ItemId { get; set; } = "";
    [MaxLength(64)] public string? DivisionId { get; set; }
    /// <summary>RECEIPT | TRANSFER_OUT | TRANSFER_IN | WRITE_OFF | AUTO_CONSUME | INVENTORY_ADJUST (StockMovementKinds).</summary>
    [MaxLength(24)] public string Kind { get; set; } = StockMovementKinds.Receipt;
    public decimal Qty { get; set; }
    [MaxLength(64)] public string? LotNumber { get; set; }
    public DateTime? ExpiryDate { get; set; }
    /// <summary>Ціна за одиницю обліку на момент руху (з накладної або остання відома).</summary>
    public decimal UnitValue { get; set; }
    /// <summary>Номер прибуткової накладної / акта.</summary>
    [MaxLength(64)] public string? DocumentNumber { get; set; }
    /// <summary>Причина списання: DEFECT | EXPIRED | TEST | CONTAINER | OTHER; для інших — коментар.</summary>
    [MaxLength(512)] public string? Reason { get; set; }
    /// <summary>Пов'язаний запис: пара переміщення, акт інвентаризації, тест замовлення (автосписання).</summary>
    [MaxLength(64)] public string? RelatedId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? ActorId { get; set; }
}

public static class StockMovementKinds
{
    public const string Receipt = "RECEIPT", TransferOut = "TRANSFER_OUT", TransferIn = "TRANSFER_IN", WriteOff = "WRITE_OFF", AutoConsume = "AUTO_CONSUME", InventoryAdjust = "INVENTORY_ADJUST";
    public static string Label(string s) => s switch
    {
        Receipt => "Надходження", TransferOut => "Переміщення (видано)", TransferIn => "Переміщення (отримано)", WriteOff => "Списання",
        AutoConsume => "Автосписання на тест", InventoryAdjust => "Коригування інвентаризації", _ => s
    };
}

/// <summary>[ЛІС] Акт інвентаризації: фактичні залишки проти облікових; проведення створює коригування й акт розбіжностей.</summary>
[Table("lab_stock_inventory")]
public class LabStockInventory : TenantEntity
{
    [MaxLength(32)] public string Number { get; set; } = "";
    [MaxLength(64)] public string? DivisionId { get; set; }
    /// <summary>DRAFT | POSTED</summary>
    [MaxLength(16)] public string Status { get; set; } = "DRAFT";
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PostedAt { get; set; }
    [MaxLength(64)] public string? PostedById { get; set; }
    [MaxLength(1024)] public string? Note { get; set; }
    public List<LabStockInventoryLine> Lines { get; set; } = new();
}

[Table("lab_stock_inventory_line")]
public class LabStockInventoryLine : TenantEntity
{
    [MaxLength(64)] public string InventoryId { get; set; } = "";
    [MaxLength(64)] public string ItemId { get; set; } = "";
    public decimal ExpectedQty { get; set; }
    public decimal? CountedQty { get; set; }
    [MaxLength(512)] public string? Note { get; set; }
    [ForeignKey(nameof(InventoryId))] public LabStockInventory? Inventory { get; set; }
}

/// <summary>[ЛІС] Заявка на закупівлю (чернетка формується автоматично при залишку нижче мінімуму).</summary>
[Table("lab_purchase_request")]
public class LabPurchaseRequest : TenantEntity
{
    [MaxLength(32)] public string Number { get; set; } = "";
    [MaxLength(64)] public string? DivisionId { get; set; }
    /// <summary>DRAFT | SENT | CANCELLED</summary>
    [MaxLength(16)] public string Status { get; set; } = "DRAFT";
    public DateTime? SentAt { get; set; }
    [MaxLength(1024)] public string? Note { get; set; }
    public List<LabPurchaseRequestLine> Lines { get; set; } = new();
}

[Table("lab_purchase_request_line")]
public class LabPurchaseRequestLine : TenantEntity
{
    [MaxLength(64)] public string RequestId { get; set; } = "";
    [MaxLength(64)] public string ItemId { get; set; } = "";
    /// <summary>Кількість в одиницях обліку (кратна упаковці).</summary>
    public decimal Qty { get; set; }
    public int Packages { get; set; }
    /// <summary>BELOW_MIN | MANUAL</summary>
    [MaxLength(16)] public string Reason { get; set; } = "BELOW_MIN";
    [ForeignKey(nameof(RequestId))] public LabPurchaseRequest? Request { get; set; }
}

/// <summary>[ЛІС] Норма витрат на одне вимірювання показника (реагент, тара, витратні матеріали) — для автосписання й собівартості.</summary>
[Table("lab_cost_norm")]
public class LabCostNorm : TenantEntity
{
    [MaxLength(64)] public string TestCode { get; set; } = "";
    [MaxLength(64)] public string ItemId { get; set; } = "";
    /// <summary>Кількість одиниць обліку позиції на один тест.</summary>
    public decimal QtyPerTest { get; set; }
    [MaxLength(512)] public string? Note { get; set; }
}
