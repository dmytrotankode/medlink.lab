using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_calibration")]
public class LabCalibration : TenantEntity
{
    [MaxLength(64)] public string AnalyzerId { get; set; } = "";
    [MaxLength(64)] public string? TestCode { get; set; }
    [MaxLength(64)] public string? ReagentLotId { get; set; }
    [MaxLength(256)] public string? CalibratorName { get; set; }
    [MaxLength(64)] public string CalibratorLot { get; set; } = "";
    public DateTime PerformedAt { get; set; } = DateTime.UtcNow;
    public double? CalibrationValue { get; set; }
    [MaxLength(64)] public string? Unit { get; set; }
    public bool Accepted { get; set; } = true;
    [MaxLength(512)] public string? RejectReason { get; set; }
    public DateTime ValidUntil { get; set; }
    public DateTime NextDueAt { get; set; }
    [MaxLength(64)] public string? PerformedById { get; set; }
    [MaxLength(1024)] public string? Comment { get; set; }

    [ForeignKey(nameof(AnalyzerId))] public LabAnalyzer? Analyzer { get; set; }
    [ForeignKey(nameof(ReagentLotId))] public LabReagentLot? ReagentLot { get; set; }
}
