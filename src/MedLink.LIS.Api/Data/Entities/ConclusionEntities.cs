using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_conclusion_template")]
public class LabConclusionTemplate : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    [MaxLength(4000)] public string Text { get; set; } = "";
    [MaxLength(64)] public string? ProfileId { get; set; }
    [MaxLength(64)] public string? ServiceCatalogServiceId { get; set; }
    public bool IsActive { get; set; } = true;

    [ForeignKey(nameof(ServiceCatalogServiceId))] public EheServiceCatalogService? ServiceCatalogService { get; set; }
}

[Table("lab_report_conclusion")]
public class LabReportConclusion : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(16)] public string Source { get; set; } = "AUTO";
    [MaxLength(4000)] public string? Text { get; set; }
    [MaxLength(64)] public string? TemplateId { get; set; }
    [MaxLength(1024)] public string? IndicatorCodes { get; set; }
    [MaxLength(64)] public string? PerformerEmployeeId { get; set; }
    [MaxLength(64)] public string? InterpreterEmployeeId { get; set; }
}
