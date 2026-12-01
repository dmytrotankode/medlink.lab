using System.Text.Json.Nodes;

namespace MedLink.LIS.Api.Services.Ehealth;

public static class EhealthModes
{
    public const string Mock = "Mock", MedLinkProxy = "MedLinkProxy", Replay = "Replay", Live = "Live";
    public const string MedLinkSdk = "MedLink";
    /// <summary>ЛІС не викликає ЄСОЗ: підписаний пакет кладеться в чергу обміну ehe_outbox, її обробляє шлюз MedLink (API_CONTRACT розд. 19).</summary>
    public const string MedLinkQueue = "MedLinkQueue";
}

public enum EhealthOperation { SearchRead, Use, Complete, SubmitDr, CancelDr, Specimen, Equipment, Person }

public enum EhealthErrorKind
{
    Transient,
    Auth,
    Permission,
    NotFound,
    Conflict,
    Validation,
    Disabled,
    Config
}

public sealed class EhealthException : Exception
{
    public int StatusCode { get; }
    public EhealthErrorKind Kind { get; }
    public IReadOnlyList<string> Invalid { get; }
    public string? RawBody { get; }

    public EhealthException(int statusCode, string message) : this(statusCode, message, KindOf(statusCode), null, null) { }

    public EhealthException(int statusCode, string message, EhealthErrorKind kind, string? rawBody = null, IReadOnlyList<string>? invalid = null) : base(message)
    {
        StatusCode = statusCode; Kind = kind; RawBody = rawBody; Invalid = invalid ?? Array.Empty<string>();
    }

    public bool IsTransient => Kind == EhealthErrorKind.Transient;

    public static EhealthErrorKind KindOf(int status) => status switch
    {
        401 => EhealthErrorKind.Auth,
        403 => EhealthErrorKind.Permission,
        404 => EhealthErrorKind.NotFound,
        409 => EhealthErrorKind.Conflict,
        400 or 422 => EhealthErrorKind.Validation,
        501 => EhealthErrorKind.Config,
        0 or 408 or 429 => EhealthErrorKind.Transient,
        >= 500 => EhealthErrorKind.Transient,
        _ => EhealthErrorKind.Validation
    };

    public string Code => Kind switch
    {
        EhealthErrorKind.Transient => "TRANSIENT", EhealthErrorKind.Auth => "AUTH", EhealthErrorKind.Permission => "PERMISSION", EhealthErrorKind.NotFound => "NOT_FOUND",
        EhealthErrorKind.Conflict => "CONFLICT", EhealthErrorKind.Validation => "VALIDATION", EhealthErrorKind.Disabled => "OPERATION_DISABLED", _ => "CONFIG"
    };
}

public sealed record EhealthLink(string Entity, string Href);

public static class EhealthJobStatus
{
    public const string Pending = "pending", Processed = "processed", Failed = "failed";
}

public sealed record EhealthJob(string Id, string Status, string? EntityId = null, string RawStatus = "", int? StatusCode = null, string? Error = null,
    IReadOnlyList<EhealthLink>? Links = null, IReadOnlyList<string>? Invalid = null)
{
    public bool IsPending => Status == EhealthJobStatus.Pending;
    public bool IsProcessed => Status == EhealthJobStatus.Processed;
    public bool IsFailed => Status == EhealthJobStatus.Failed;
}

public sealed record EhealthServiceRequest(string Id, string Requisition, string Status, string? PatientId, string? ServiceCode, DateTime? ExpiresAt, string? UsedByLegalEntity,
    string? Category = null, string? ProgramId = null, string? ProgramProcessingStatus = null, decimal? RemainingQuantity = null,
    string? IdentityLastName = null, string? IdentityGender = null, string? ServiceName = null,
    decimal? Quantity = null);

public sealed record EhealthSpecimen(string Id, string Status, string? PatientId, string? AccessionIdentifier = null, DateTime? ReceivedTime = null);

public sealed record EhealthDiagnosticReport(string Id, string Status, string? PatientId);

public static class EhealthRef
{
    public static JsonObject Identifier(string code, string value) => new()
    {
        ["identifier"] = new JsonObject
        {
            ["type"] = new JsonObject { ["coding"] = new JsonArray(new JsonObject { ["system"] = "eHealth/resources", ["code"] = code }) },
            ["value"] = value
        }
    };

    public static JsonObject Coding(string system, string code, string? text = null)
    {
        var o = new JsonObject { ["coding"] = new JsonArray(new JsonObject { ["system"] = system, ["code"] = code }) };
        if (text != null) o["text"] = text;
        return o;
    }
}
