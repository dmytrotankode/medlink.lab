using MedLink.LIS.Api.Localization;

namespace MedLink.LIS.Api.Infrastructure;

public class LisException : Exception
{
    public int StatusCode { get; }
    public string Title { get; }
    public IDictionary<string, string[]>? Errors { get; }
    public string? Code { get; init; }

    public LisException(int statusCode, string title, string detail, IDictionary<string, string[]>? errors = null) : base(detail)
    {
        StatusCode = statusCode;
        Title = title;
        Errors = errors;
    }
}

public sealed class NotFoundException : LisException
{
    public NotFoundException(string detail) : base(404, ApiText.Errors.NotFoundTitle, detail) { }
    public static NotFoundException For(string entity, string? id) => new(ApiText.Format("Errors.NotFoundWithId", entity, id));
}

public sealed class ConflictException : LisException
{
    public ConflictException(string detail) : base(409, ApiText.Errors.ConflictTitle, detail) { }
}

public sealed class ValidationException : LisException
{
    public ValidationException(string detail, IDictionary<string, string[]>? errors = null) : base(400, ApiText.Errors.ValidationTitle, detail, errors) { }
    public static ValidationException Field(string field, string message) =>
        new(message, new Dictionary<string, string[]> { [field] = new[] { message } });
}

public sealed class ForbiddenException : LisException
{
    public ForbiddenException(string detail) : base(403, ApiText.Errors.ForbiddenTitle, detail) { }
}

public sealed class OperationDeniedException : LisException
{
    public OperationDeniedException(string detail) : base(403, Filters.ApiAuthorizationFilter.OperationDeniedTitle, detail) { }
}

public sealed class ForbiddenConnectorException : LisException
{
    public ForbiddenConnectorException(string detail) : base(401, ApiText.Errors.ConnectorUnauthorizedTitle, detail) { }
}
