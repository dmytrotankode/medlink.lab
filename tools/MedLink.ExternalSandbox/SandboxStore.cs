using System.Text.Json;
using System.Text.Json.Serialization;

namespace MedLink.ExternalSandbox;

/// <summary>Стан емулятора: тримається в пам'яті, зберігається у файл (Sandbox:StateFile) фоновим обробником.</summary>
public sealed class SandboxState
{
    public Dictionary<string, PaymentRec> Payments { get; set; } = new();
    public Dictionary<string, string> PrroTokens { get; set; } = new();
    public Dictionary<string, PrroShift> PrroShifts { get; set; } = new();
    public Dictionary<string, PrroReceipt> PrroReceipts { get; set; } = new();
    public Dictionary<string, PrroReport> PrroReports { get; set; } = new();
    public long PrroSerial { get; set; }
    public Dictionary<string, EhServiceRequest> EhServiceRequests { get; set; } = new();
    public Dictionary<string, EhReport> EhReports { get; set; } = new();
    public Dictionary<string, EhSpecimen> EhSpecimens { get; set; } = new();
    public Dictionary<string, EhJob> EhJobs { get; set; } = new();
    public HashSet<string> EhSessions { get; set; } = new();
    public List<MisEventRec> MisEvents { get; set; } = new();
    public List<MisSentRec> MisSent { get; set; } = new();
    public Dictionary<string, PolicyRec> Policies { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, GuaranteeRec> Guarantees { get; set; } = new();
    public Dictionary<string, RegistryRec> Registries { get; set; } = new();
    public Dictionary<string, AccountingPackage> Packages { get; set; } = new();
    public List<GatewayRec> Gateway { get; set; } = new();
    public Dictionary<string, PbxCall> PbxCalls { get; set; } = new();
    public long Counter { get; set; }
}

public sealed class PaymentRec
{
    public string Id { get; set; } = "";
    public string? Reference { get; set; }
    public string? Destination { get; set; }
    public long AmountKop { get; set; }
    public int Ccy { get; set; } = 980;
    public string? TerminalId { get; set; }
    public string Status { get; set; } = "created";
    public string? FailureReason { get; set; }
    public string? ErrCode { get; set; }
    public string? AuthCode { get; set; }
    public string? Rrn { get; set; }
    public string? MaskedPan { get; set; }
    public long RefundedKop { get; set; }
    public string? WebhookUrl { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ModifiedAt { get; set; }
    public DateTime? ApproveAt { get; set; }
    /// <summary>Статус, про який уже надіслано callback.</summary>
    public string? NotifiedStatus { get; set; }
}

public sealed class PrroShift
{
    public string Id { get; set; } = "";
    public string LicenseKey { get; set; } = "";
    public string Status { get; set; } = "CREATED";
    public long Serial { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? OpenedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string? ZReportId { get; set; }
}

public sealed class PrroReceipt
{
    public string Id { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public string Type { get; set; } = "SELL";
    public string Status { get; set; } = "CREATED";
    public long Serial { get; set; }
    public string? FiscalCode { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? FiscalDate { get; set; }
    public long TotalSum { get; set; }
    public string? Goods { get; set; }
    public string? PaymentsJson { get; set; }
    public string? Error { get; set; }
}

public sealed class PrroReport
{
    public string Id { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public string Kind { get; set; } = "Z";
    public long Serial { get; set; }
    public string? FiscalCode { get; set; }
    public DateTime CreatedAt { get; set; }
    public long SellSum { get; set; }
    public long ReturnSum { get; set; }
    public long CashSum { get; set; }
    public long CashlessSum { get; set; }
    public int SellReceipts { get; set; }
    public int ReturnReceipts { get; set; }
}

public sealed class EhServiceRequest
{
    public string Id { get; set; } = "";
    public string Requisition { get; set; } = "";
    public string Status { get; set; } = "active";
    public string Category { get; set; } = "108252007";
    public string PatientId { get; set; } = "";
    public string? PatientIpn { get; set; }
    public string? LastName { get; set; }
    public string? Gender { get; set; }
    public string ServiceCode { get; set; } = "";
    public string? ServiceName { get; set; }
    public DateTime? ExpirationDate { get; set; }
    public decimal Quantity { get; set; } = 1;
    public decimal RemainingQuantity { get; set; } = 1;
    public string? UsedByLegalEntity { get; set; }
    public string? UsedByEmployee { get; set; }
    public string? ProgramId { get; set; }
    public string? ProgramProcessingStatus { get; set; }
    public string? CompletedWithId { get; set; }
}

public sealed class EhReport
{
    public string Id { get; set; } = "";
    public string PatientId { get; set; } = "";
    public string? ServiceRequestId { get; set; }
    public List<string> ObservationIds { get; set; } = new();
    public string Status { get; set; } = "final";
    public bool Registered { get; set; }
    public string? Code { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class EhSpecimen
{
    public string Id { get; set; } = "";
    public string PatientId { get; set; } = "";
    public string Status { get; set; } = "available";
    public bool Registered { get; set; }
    public DateTime? ReceivedTime { get; set; }
}

public sealed class EhJob
{
    public string Id { get; set; } = "";
    /// <summary>submit | cancel | complete | use | release | specimen | specimen_process | person</summary>
    public string Kind { get; set; } = "";
    public string? TargetId { get; set; }
    public string? Extra { get; set; }
    public int PollsLeft { get; set; }
    public bool Applied { get; set; }
    public int? FailStatus { get; set; }
    public string? FailMessage { get; set; }
    public string? LinkEntity { get; set; }
    public string? LinkHref { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class MisEventRec
{
    public string EventId { get; set; } = "";
    public string Event { get; set; } = "";
    public string? OrderId { get; set; }
    public string? MisReferralId { get; set; }
    public bool SignatureValid { get; set; }
    public string? Error { get; set; }
    public DateTime At { get; set; }
    public bool Duplicate { get; set; }
}

public sealed class MisSentRec
{
    public string MisReferralId { get; set; } = "";
    public string Number { get; set; } = "";
    public string Template { get; set; } = "";
    public DateTime At { get; set; }
    public int? Status { get; set; }
    public string? OrderId { get; set; }
    public string? OrderNumber { get; set; }
    public string? PatientId { get; set; }
    public string? Error { get; set; }
    /// <summary>Причина невдачі: CONFIG (пісочницю не налаштовано), LIS_REJECTED (ЛІС відповіла помилкою), LIS_UNAVAILABLE (ЛІС не відповідає).</summary>
    public string? Failure { get; set; }
}

public sealed class PolicyRec
{
    public string Number { get; set; } = "";
    public string Insurer { get; set; } = "INGO";
    public string ProgramCode { get; set; } = "";
    public string ProgramName { get; set; } = "";
    public string? LastName { get; set; }
    public string? BirthDate { get; set; }
    public DateTime ValidFrom { get; set; }
    public DateTime ValidTo { get; set; }
    public decimal FranchiseAmount { get; set; }
    public bool Blocked { get; set; }
}

public sealed class GuaranteeService
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Amount { get; set; }
    public bool? Approved { get; set; }
}

public sealed class GuaranteeRec
{
    public string Id { get; set; } = "";
    public string ExternalRef { get; set; } = "";
    public string PolicyNumber { get; set; } = "";
    public string? PatientName { get; set; }
    public string? BirthDate { get; set; }
    public List<GuaranteeService> Services { get; set; } = new();
    public string Status { get; set; } = "PENDING";
    public string? AuthorizationNumber { get; set; }
    public decimal FranchiseAmount { get; set; }
    public decimal ApprovedAmount { get; set; }
    public DateTime? ValidTo { get; set; }
    public string? ReasonCode { get; set; }
    public string? ReasonText { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? DecideAt { get; set; }
}

public sealed class RegistryLine
{
    public string LineId { get; set; } = "";
    public string? OrderNumber { get; set; }
    public string? PolicyNumber { get; set; }
    public string? AuthorizationNumber { get; set; }
    public string ServiceCode { get; set; } = "";
    public string? ServiceName { get; set; }
    public DateTime? PerformedAt { get; set; }
    public decimal Amount { get; set; }
    public string? DisputeCode { get; set; }
    public string? DisputeText { get; set; }
}

public sealed class RegistryRec
{
    public string Id { get; set; } = "";
    public string Number { get; set; } = "";
    public string? PayerCode { get; set; }
    public DateTime? PeriodFrom { get; set; }
    public DateTime? PeriodTo { get; set; }
    public List<RegistryLine> Lines { get; set; } = new();
    public string Status { get; set; } = "RECEIVED";
    public string? ActNumber { get; set; }
    public DateTime? ActDate { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal AcceptedAmount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ProcessAt { get; set; }
}

public sealed class AccountingDoc
{
    public string Kind { get; set; } = "";
    public string Number { get; set; } = "";
    public DateTime? Date { get; set; }
    public decimal Amount { get; set; }
    public string? Counterparty { get; set; }
    public string? Debit { get; set; }
    public string? Credit { get; set; }
}

public sealed class AccountingPackage
{
    public string Id { get; set; } = "";
    public string Format { get; set; } = "XML";
    public string? SourceNumber { get; set; }
    public string Status { get; set; } = "RECEIVED";
    public List<AccountingDoc> Documents { get; set; } = new();
    public decimal Amount { get; set; }
    public List<string> Errors { get; set; } = new();
    public string? JournalNumber { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PostAt { get; set; }
    public DateTime? PostedAt { get; set; }
}

public sealed class GatewayRec
{
    public string OutboxId { get; set; } = "";
    public string? TenantId { get; set; }
    public string Kind { get; set; } = "";
    public string Status { get; set; } = "";
    public string? Message { get; set; }
    public DateTime At { get; set; }
}

public sealed class SandboxStore
{
    public object Gate { get; } = new();
    public SandboxState State { get; private set; } = new();
    private readonly string? _file;
    private volatile bool _dirty;
    private readonly ILogger<SandboxStore> _log;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public SandboxStore(SandboxOptions o, IHostEnvironment env, ILogger<SandboxStore> log)
    {
        _log = log;
        if (!string.IsNullOrWhiteSpace(o.StateFile)) _file = Path.IsPathRooted(o.StateFile) ? o.StateFile : Path.Combine(env.ContentRootPath, o.StateFile);
        Load();
        lock (Gate) SandboxSeed.Apply(State);
    }

    public string NextId(string prefix) { lock (Gate) { State.Counter++; return $"{prefix}{State.Counter:000000}"; } }

    public void Touch() => _dirty = true;

    public void Reset()
    {
        lock (Gate) { State = new SandboxState(); SandboxSeed.Apply(State); }
        _dirty = true;
        Flush();
    }

    private void Load()
    {
        if (_file == null || !File.Exists(_file)) return;
        try { State = JsonSerializer.Deserialize<SandboxState>(File.ReadAllText(_file), Json) ?? new SandboxState(); }
        catch (Exception ex) { _log.LogWarning("Файл стану {File} не прочитано ({Error}); стан почато заново", _file, ex.Message); State = new SandboxState(); }
    }

    public void Flush()
    {
        if (!_dirty || _file == null) return;
        string text;
        lock (Gate) { text = JsonSerializer.Serialize(State, Json); _dirty = false; }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var tmp = _file + ".tmp";
            File.WriteAllText(tmp, text);
            File.Move(tmp, _file, true);
        }
        catch (Exception ex) { _log.LogWarning("Стан не збережено у {File}: {Error}", _file, ex.Message); }
    }
}

public sealed class PbxCall
{
    public string Id { get; set; } = "";
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string? Reference { get; set; }
    public DateTime StartedAt { get; set; }
}
