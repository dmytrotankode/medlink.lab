using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_patient_consent")]
public class LabPatientConsent : TenantEntity
{
    [MaxLength(64)] public string PatientId { get; set; } = "";
    [MaxLength(32)] public string Kind { get; set; } = "";
    public bool IsGranted { get; set; }
    public DateTime? GrantedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    [MaxLength(16)] public string Source { get; set; } = "PAPER";
    [MaxLength(512)] public string? Note { get; set; }
    [MaxLength(64)] public string? RecordedById { get; set; }
}

[Table("lab_sop")]
public class LabSop : TenantEntity
{
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Title { get; set; } = "";
    [MaxLength(32)] public string Version { get; set; } = "1.0";
    [MaxLength(16)] public string Status { get; set; } = "DRAFT";
    public DateTime? EffectiveFrom { get; set; }
    public DateTime? ReviewDueAt { get; set; }
    [MaxLength(512)] public string? DocumentUrl { get; set; }
    [MaxLength(2000)] public string? Description { get; set; }
    [MaxLength(16)] public string? TargetKind { get; set; }
    [MaxLength(64)] public string? TargetCode { get; set; }
    [MaxLength(64)] public string? ApprovedById { get; set; }
}

[Table("lab_staff_competency")]
public class LabStaffCompetency : TenantEntity
{
    [MaxLength(64)] public string EmployeeId { get; set; } = "";
    [MaxLength(16)] public string Kind { get; set; } = "TEST";
    [MaxLength(64)] public string TargetCode { get; set; } = "";
    public DateTime AssessedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ValidUntil { get; set; }
    [MaxLength(64)] public string? AssessorId { get; set; }
    [MaxLength(512)] public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
}
