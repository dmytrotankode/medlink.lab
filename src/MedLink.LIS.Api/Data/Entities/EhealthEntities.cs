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

public static class EhealthSubmitStatuses
{
    public const string NotSent = "NOT_SENT", AuthRequired = "AUTH_REQUIRED", ReadyToSign = "READY_TO_SIGN", Signed = "SIGNED", Processing = "PROCESSING",
        Registered = "REGISTERED", Completed = "COMPLETED", Rejected = "REJECTED", Error = "ERROR", Annulled = "ANNULLED";
    public static readonly string[] CanSubmit = { NotSent, AuthRequired, Error, ReadyToSign, Signed, Rejected };
    public static string Label(string s) => s switch
    {
        NotSent => "ЕСОЗ: не надіслано", AuthRequired => "Потрібен вхід в ЕСОЗ", ReadyToSign => "Очікує підпис", Signed => "Підписано",
        Processing => "Обробляється в ЕСОЗ", Registered => "Звіт зареєстровано", Completed => "ЕСОЗ: надіслано, направлення погашено",
        Rejected => "Відхилено", Error => "Помилка відправки", Annulled => "Анульовано", _ => s
    };
}

public static class EhealthOutboxKinds
{
    public const string SubmitDr = "SUBMIT_DR", CompleteSr = "COMPLETE_SR", CancelDr = "CANCEL_DR", CreateSpecimen = "CREATE_SPEC";
    public static string Label(string k) => k switch { SubmitDr => "Відправка звіту", CompleteSr => "Погашення направлення", CancelDr => "Скасування звіту", CreateSpecimen => "Реєстрація зразка", _ => k };
}

public static class EhealthOutboxStatuses
{
    public const string New = "NEW", Sending = "SENDING", WaitingJob = "WAITING_JOB", Done = "DONE", Failed = "FAILED", Dead = "DEAD";
    public static readonly string[] Active = { New, Sending, WaitingJob };
    public static string Label(string s) => s switch
    {
        New => "У черзі", Sending => "Відправляється", WaitingJob => "Очікує завершення в ЕСОЗ", Done => "Виконано", Failed => "Потрібна дія", Dead => "Спроби вичерпано", _ => s
    };
}

public static class EhealthOutboxErrors
{
    public const string CancelledByUser = "CANCELLED_BY_USER", JobFailed = "JOB_FAILED", JobTimeout = "JOB_TIMEOUT", Recovered = "RECOVERED", MissingData = "MISSING_DATA";
}

public static class EhealthSpecimenStatuses
{
    public const string ReadyToSign = "READY_TO_SIGN", Processing = "PROCESSING", Registered = "REGISTERED", Rejected = "REJECTED", Error = "ERROR";
    public static string Label(string s) => s switch
    {
        ReadyToSign => "Готовий до підпису", Processing => "Відправляється", Registered => "Зареєстровано в ЄСОЗ", Rejected => "Відхилено ЄСОЗ", Error => "Помилка відправки", _ => s
    };
}

public static class EhealthSignSessionStates
{
    public const string AwaitingUser = "AWAITING_USER", Completed = "COMPLETED", Failed = "FAILED", Expired = "EXPIRED";
    public static string Label(string s) => s switch
    {
        AwaitingUser => "Очікує підтвердження підпису", Completed => "Підписано й поставлено в чергу", Failed => "Підпис не виконано", Expired => "Час на підпис минув", _ => s
    };
}
