// Планшетні дослідження — загальні модулі обробки результатів (FR-TL-031 ПЛР, FR-TL-032 ІФА):
// протокол (правила інтерпретації), серія (імпортований файл ампліфікатора/рідера), лунки (роль, зразок, виміряне значення, інтерпретація).
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>[ЛІС] Протокол планшетного дослідження: ПЛР (мішені, Ct-поріг, внутрішній контроль, калібрувальна крива) або ІФА (cut-off, сіра зона, валідність).</summary>
[Table("lab_assay_protocol")]
public class LabAssayProtocol : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>PCR | ELISA</summary>
    [MaxLength(8)] public string Kind { get; set; } = "PCR";
    // --- ПЛР ---
    /// <summary>Мішені ПЛР: JSON [{target, testCode, ctCutoff, slope?, intercept?, loq?, unit?}] — кількісні, якщо задано slope/intercept.</summary>
    public string? TargetsJson { get; set; }
    /// <summary>Назва каналу/мішені внутрішнього контролю (IC).</summary>
    [MaxLength(64)] public string? IcTarget { get; set; }
    public double? IcCtMin { get; set; }
    public double? IcCtMax { get; set; }
    // --- ІФА ---
    /// <summary>Показник ЛІС, у який переноситься результат ІФА.</summary>
    [MaxLength(64)] public string? TestCode { get; set; }
    /// <summary>NC_MEAN_PLUS | NC_MEAN_TIMES | CAL_MEAN_TIMES | FIXED — формула cut-off з інструкції набору.</summary>
    [MaxLength(16)] public string? CutoffFormula { get; set; }
    public double? CutoffK { get; set; }
    /// <summary>Сіра зона S/CO: [GreyLow; GreyHigh) → «повторити».</summary>
    public double? GreyLow { get; set; }
    public double? GreyHigh { get; set; }
    /// <summary>Валідність серії: середня ОГ негативного контролю ≤ NcMaxOd, позитивного ≥ PcMinOd.</summary>
    public double? NcMaxOd { get; set; }
    public double? PcMinOd { get; set; }
    /// <summary>Віднімати середню ОГ бланка від усіх лунок.</summary>
    public bool BlankSubtract { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>[ЛІС] Серія (планшет): імпортований файл, валідність, cut-off, стан перенесення результатів.</summary>
[Table("lab_plate_run")]
public class LabPlateRun : TenantEntity
{
    [MaxLength(32)] public string Number { get; set; } = "";
    [MaxLength(64)] public string ProtocolId { get; set; } = "";
    [MaxLength(8)] public string Kind { get; set; } = "PCR";
    /// <summary>CALCULATED | APPLIED | INVALID</summary>
    [MaxLength(16)] public string Status { get; set; } = "CALCULATED";
    [MaxLength(256)] public string? FileName { get; set; }
    public bool IsValid { get; set; } = true;
    [MaxLength(1024)] public string? InvalidReason { get; set; }
    public double? Cutoff { get; set; }
    public DateTime ImportedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? ImportedById { get; set; }
    public DateTime? AppliedAt { get; set; }
    public List<LabPlateWell> Wells { get; set; } = new();
}

/// <summary>[ЛІС] Лунка серії: роль (зразок, контролі, калібратор, бланк), штрихкод, мішень (ПЛР), значення (Ct / ОГ), розрахунок і інтерпретація.</summary>
[Table("lab_plate_well")]
public class LabPlateWell : TenantEntity
{
    [MaxLength(64)] public string RunId { get; set; } = "";
    /// <summary>A1…H12</summary>
    [MaxLength(4)] public string Well { get; set; } = "";
    /// <summary>SAMPLE | NC | PC | CAL | BLANK</summary>
    [MaxLength(8)] public string Role { get; set; } = "SAMPLE";
    [MaxLength(64)] public string? Barcode { get; set; }
    [MaxLength(64)] public string? Target { get; set; }
    /// <summary>Ct (ПЛР; null — немає ампліфікації) або оптична густина (ІФА).</summary>
    public double? Value { get; set; }
    /// <summary>Ct внутрішнього контролю цієї лунки (ПЛР).</summary>
    public double? IcValue { get; set; }
    /// <summary>S/CO (ІФА).</summary>
    public double? IndexValue { get; set; }
    /// <summary>Кількість, копій/мл (кількісна ПЛР).</summary>
    public double? Quantity { get; set; }
    /// <summary>DETECTED | NOT_DETECTED | INVALID | POSITIVE | NEGATIVE | GREY_ZONE | CONTROL_OK | CONTROL_FAIL</summary>
    [MaxLength(16)] public string? Interpretation { get; set; }
    [MaxLength(256)] public string? Note { get; set; }
    public bool RetestRequired { get; set; }
    [MaxLength(64)] public string? OrderTestId { get; set; }
    public DateTime? AppliedAt { get; set; }
    [ForeignKey(nameof(RunId))] public LabPlateRun? Run { get; set; }
}
