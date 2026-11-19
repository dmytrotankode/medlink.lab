// [ЛІС] Журнал обміну з ЕСОЗ (eHealth): кожен HTTP-запит/відповідь EhealthClient — у режимах MOCK і LIVE.
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_ehealth_exchange_log")]
public class LabEhealthExchangeLog : TenantEntity
{
    /// <summary>MOCK | LIVE</summary>
    [MaxLength(8)] public string Mode { get; set; } = "MOCK";
    [MaxLength(8)] public string Method { get; set; } = "GET";
    [MaxLength(512)] public string Url { get; set; } = "";
    public string? RequestJson { get; set; }
    public int? StatusCode { get; set; }
    public string? ResponseJson { get; set; }
    public int DurationMs { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}

[Table("lab_ehealth_submission")]
public class LabEhealthSubmission : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(64)] public string? DiagnosticReportId { get; set; }
    [MaxLength(32)] public string Status { get; set; } = "READY_TO_SIGN";
    [MaxLength(16)] public string Kind { get; set; } = "SUBMIT";
    public string? PackageJson { get; set; }
    [MaxLength(128)] public string? PackageHash { get; set; }
    public string? SignedData { get; set; }
    [MaxLength(64)] public string? SignedBy { get; set; }
    [MaxLength(256)] public string? SignedByName { get; set; }
    public DateTime? SignedOn { get; set; }
    [MaxLength(64)] public string? CertSerial { get; set; }
    [MaxLength(64)] public string? JobId { get; set; }
    [MaxLength(64)] public string? EhealthReportId { get; set; }
    public int Attempts { get; set; }
    [MaxLength(1024)] public string? LastError { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    [ForeignKey(nameof(OrderId))] public LabOrder? Order { get; set; }
}

[Table("ehe_outbox")]
public class EheOutbox : TenantEntity
{
    [MaxLength(16)] public string Kind { get; set; } = "SUBMIT_DR";
    [MaxLength(64)] public string EntityId { get; set; } = "";
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(200)] public string IdempotencyKey { get; set; } = "";
    public string Payload { get; set; } = "{}";
    [MaxLength(16)] public string Status { get; set; } = "NEW";
    public int Attempts { get; set; }
    public int PollAttempts { get; set; }
    public DateTime? NextAttemptAt { get; set; } = DateTime.UtcNow;
    [MaxLength(1024)] public string? LastError { get; set; }
    [MaxLength(32)] public string? ErrorCode { get; set; }
    [MaxLength(128)] public string? JobId { get; set; }
    [MaxLength(64)] public string? LockedBy { get; set; }
    public DateTime? LockedUntil { get; set; }
    public DateTime? DoneAt { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

[Table("lab_ehealth_specimen")]
public class LabEhealthSpecimen : TenantEntity
{
    [MaxLength(64)] public string SampleId { get; set; } = "";
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(64)] public string PatientId { get; set; } = "";
    [MaxLength(64)] public string EhealthId { get; set; } = "";
    [MaxLength(32)] public string Status { get; set; } = "READY_TO_SIGN";
    public string? PackageJson { get; set; }
    [MaxLength(128)] public string? PackageHash { get; set; }
    public string? SignedData { get; set; }
    [MaxLength(64)] public string? SignedBy { get; set; }
    public DateTime? SignedOn { get; set; }
    [MaxLength(64)] public string? JobId { get; set; }
    [MaxLength(1024)] public string? LastError { get; set; }
    public DateTime? RegisteredAt { get; set; }

    [ForeignKey(nameof(SampleId))] public LabOrderSample? Sample { get; set; }
}

[Table("lab_ehealth_sign_session")]
public class LabEhealthSignSession : TenantEntity
{
    [MaxLength(16)] public string KeySource { get; set; } = "";
    [MaxLength(16)] public string Signer { get; set; } = "";
    [MaxLength(64)] public string EmployeeId { get; set; } = "";
    public string OrderIdsJson { get; set; } = "[]";
    [MaxLength(128)] public string? ProviderSessionId { get; set; }
    [MaxLength(16)] public string State { get; set; } = "AWAITING_USER";
    public string? UserActionJson { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public string? ResultJson { get; set; }
    [MaxLength(1024)] public string? Error { get; set; }
    public DateTime? CompletedAt { get; set; }
}
