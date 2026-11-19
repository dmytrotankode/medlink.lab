using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_unit")]
public class LabUnit : TenantIntEntity
{
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(64)] public string Name { get; set; } = "";
    [MaxLength(256)] public string? FullName { get; set; }
    [MaxLength(32)] public string Dimension { get; set; } = "OTHER";
    [MaxLength(16)] public string SystemKind { get; set; } = "OTHER";
    public int SortOrder { get; set; } = 100;
    public bool IsActive { get; set; } = true;
}

[Table("lab_unit_conversion")]
public class LabUnitConversion : TenantEntity
{
    [MaxLength(64)] public string TestCode { get; set; } = "";
    public int FromUnitId { get; set; }
    public int ToUnitId { get; set; }
    public double Factor { get; set; } = 1;
    public double Offset { get; set; }
    [MaxLength(256)] public string? Note { get; set; }
    public bool IsActive { get; set; } = true;

    [ForeignKey(nameof(FromUnitId))] public LabUnit? FromUnit { get; set; }
    [ForeignKey(nameof(ToUnitId))] public LabUnit? ToUnit { get; set; }
}

[Table("lab_age_group")]
public class LabAgeGroup : TenantIntEntity
{
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    public double AgeFrom { get; set; }
    public double AgeTo { get; set; } = 120;
    [MaxLength(8)] public string AgeUnit { get; set; } = "YEARS";
    public int SortOrder { get; set; } = 100;
    public bool IsActive { get; set; } = true;
}

[Table("lab_rejection_reason")]
public class LabRejectionReason : TenantIntEntity
{
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    [MaxLength(32)] public string Category { get; set; } = "OTHER";
    public bool RequiresRecollection { get; set; } = true;
    public int SortOrder { get; set; } = 100;
    public bool IsActive { get; set; } = true;
}

[Table("lab_cancel_reason")]
public class LabCancelReason : TenantIntEntity
{
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    [MaxLength(32)] public string Category { get; set; } = "OTHER";
    public int SortOrder { get; set; } = 100;
    public bool IsActive { get; set; } = true;
}

[Table("lab_test_synonym")]
public class LabTestSynonym : TenantEntity
{
    [MaxLength(64)] public string TestCode { get; set; } = "";
    [MaxLength(256)] public string Synonym { get; set; } = "";
    [MaxLength(8)] public string Language { get; set; } = "uk";
    public bool IsActive { get; set; } = true;
}

[Table("lab_work_calendar")]
public class LabWorkCalendarDay : TenantEntity
{
    public DateTime Day { get; set; }
    [MaxLength(16)] public string Kind { get; set; } = "HOLIDAY";
    [MaxLength(256)] public string? Name { get; set; }
    public bool IsActive { get; set; } = true;
}

[Table("lab_reagent_item")]
public class LabReagentItem : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    [MaxLength(128)] public string? Manufacturer { get; set; }
    [MaxLength(64)] public string? CatalogNumber { get; set; }
    [MaxLength(32)] public string? Unit { get; set; }
    [MaxLength(64)] public string? TestCode { get; set; }
    [MaxLength(64)] public string? Storage { get; set; }
    public int MinimumTests { get; set; } = 50;
    public bool IsActive { get; set; } = true;
}
