using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_report_template")]
public class LabReportTemplate : TenantEntity
{
    [MaxLength(16)] public string Variant { get; set; } = "final";
    public int Version { get; set; } = 1;
    [MaxLength(128)] public string Name { get; set; } = "";
    [MaxLength(256)] public string? Title { get; set; }
    [MaxLength(512)] public string? HeaderNote { get; set; }
    public string? FooterText { get; set; }
    [MaxLength(32)] public string Languages { get; set; } = "uk";
    [MaxLength(512)] public string? Note { get; set; }
    public bool IsActive { get; set; }
}

[Table("lab_report_archive")]
public class LabReportArchive : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    public int VersionNo { get; set; } = 1;
    [MaxLength(16)] public string Kind { get; set; } = "ISSUED";
    [MaxLength(8)] public string Language { get; set; } = "uk";
    [MaxLength(16)] public string Variant { get; set; } = "final";
    public int? AmendsVersionNo { get; set; }
    [MaxLength(512)] public string? AmendReason { get; set; }
    [MaxLength(64)] public string ContentHash { get; set; } = "";
    public string Html { get; set; } = "";
    public byte[]? Pdf { get; set; }
    [MaxLength(64)] public string? IssuedById { get; set; }
    public int DuplicatesPrinted { get; set; }
    /// <summary>FR-TL-020: версія шаблону бланка (lab_report_template), за якою сформовано копію; використана версія незмінна.</summary>
    [MaxLength(64)] public string? TemplateId { get; set; }
    public int? TemplateVersion { get; set; }

    [ForeignKey(nameof(OrderId))] public LabOrder? Order { get; set; }
}

[Table("lab_report_run")]
public class LabReportRun : TenantEntity
{
    [MaxLength(32)] public string ReportType { get; set; } = "";
    public string? ParamsJson { get; set; }
    [MaxLength(64)] public string? PatientId { get; set; }
    [MaxLength(64)] public string? RunBy { get; set; }
    public DateTime RunAt { get; set; } = DateTime.UtcNow;
    [MaxLength(8)] public string Format { get; set; } = "json";
    public int Rows { get; set; }
}

[Table("lab_stat_daily")]
public class LabStatDaily : TenantEntity
{
    public DateTime Day { get; set; }
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    [MaxLength(64)] public string? ProfileId { get; set; }
    [MaxLength(64)] public string? TestCode { get; set; }
    [MaxLength(16)] public string Source { get; set; } = "OTHER";
    [MaxLength(64)] public string? PackageCode { get; set; }
    public string? DepartmentId { get; set; }
    public bool IsCito { get; set; }
    public int Tests { get; set; }
    public int Reruns { get; set; }
    public int Rejected { get; set; }
    public double? TatP50 { get; set; }
    public double? TatP90 { get; set; }

    [ForeignKey(nameof(DepartmentId))] public TnDivision? Department { get; set; }
}

[Table("lab_notify_channel")]
public class LabNotifyChannel : TenantEntity
{
    [MaxLength(16)] public string Channel { get; set; } = "";
    public bool IsEnabled { get; set; } = true;
}
