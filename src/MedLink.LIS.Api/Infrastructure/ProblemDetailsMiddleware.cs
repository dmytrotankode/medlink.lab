using System.Text.Json;
using MedLink.LIS.Api.Localization;
using MedLink.LIS.Api.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MedLink.LIS.Api.Infrastructure;

public sealed class ProblemDetailsMiddleware
{
    public const string IncludeStackTraceKey = "ErrorHandling:IncludeStackTraceInResponse";

    private readonly RequestDelegate _next;
    private readonly ILogger<ProblemDetailsMiddleware> _logger;
    private readonly bool _includeStackTrace;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    public ProblemDetailsMiddleware(RequestDelegate next, ILogger<ProblemDetailsMiddleware> logger, IConfiguration configuration)
    {
        _next = next;
        _logger = logger;
        _includeStackTrace = configuration.GetValue(IncludeStackTraceKey, defaultValue: true);
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (LisException ex)
        {
            await WriteAsync(context, ex.StatusCode, ex.Title, ex.Message, ex.Errors, ex.Code);
        }
        catch (Exception ex) when (Find<TenantNotSetException>(ex) != null || Find<PostgresException>(ex)?.SqlState == PostgresErrorCodes.UndefinedObject)
        {
            await WriteAsync(context, 400, TenantRequiredTitle, ApiText.Errors.TenantRequiredDetail, null, TenantRequiredCode);
        }
        catch (Exception ex) when (Find<TenantMismatchException>(ex) != null || Find<DepartmentNotAllowedException>(ex) != null || IsRowLevelSecurityViolation(ex))
        {
            await WriteAsync(context, 404, NotFoundTitle, NotFoundDetail, null);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Database save failed");
            await WriteAsync(context, 409, ApiText.Errors.SaveFailedTitle, SaveFailedDetail, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error on {Path}", context.Request.Path);
            await WriteAsync(context, 500, ApiText.Errors.InternalTitle, ApiText.Errors.InternalDetail, null, null, ex);
        }
    }

    public static string TenantRequiredTitle => ApiText.Errors.TenantRequiredTitle;
    public const string TenantRequiredCode = "tenant_required";
    public static string NotFoundTitle => ApiText.Errors.NotFoundTitle;
    public static string NotFoundDetail => ApiText.Errors.NotFoundDetail;
    public static string SaveFailedDetail => ApiText.Errors.SaveFailedDetail;

    private static T? Find<T>(Exception? ex) where T : Exception
    {
        for (; ex != null; ex = ex.InnerException)
            if (ex is T match) return match;
        return null;
    }

    private static bool IsRowLevelSecurityViolation(Exception ex) => Find<PostgresException>(ex)?.SqlState == PostgresErrorCodes.InsufficientPrivilege;

    private async Task WriteAsync(HttpContext ctx, int status, string title, string detail, IDictionary<string, string[]>? errors, string? code = null, Exception? exception = null)
    {
        if (ctx.Response.HasStarted) return;
        ctx.Response.Clear();
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/problem+json; charset=utf-8";
        var lang = ApiMessages.Of(ctx);
        string? titleEn = null, detailEn = null;
        if (lang == ApiMessages.En)
        {
            titleEn = ApiMessages.TranslateEn(title);
            detailEn = ApiMessages.TranslateEn(detail);
        }
        var pd = new ProblemDetails
        {
            Type = $"https://httpstatuses.com/{status}",
            Title = titleEn ?? title,
            Status = status,
            Detail = detailEn ?? detail,
            Instance = ctx.Request.Path
        };
        if (code != null) pd.Extensions["code"] = code;
        pd.Extensions["lang"] = lang;
        if (titleEn != null || detailEn != null)
        {
            // англійський текст — основний, оригінал (українською) лишається для техперсоналу
            pd.Extensions["titleUk"] = title;
            pd.Extensions["detailUk"] = detail;
            if (errors != null) errors = errors.ToDictionary(kv => kv.Key, kv => kv.Value.Select(v => ApiMessages.TranslateEn(v) ?? v).ToArray());
        }
        if (errors != null) pd.Extensions["errors"] = errors;
        pd.Extensions["traceId"] = ctx.TraceIdentifier;
        if (exception != null && _includeStackTrace)
        {
            pd.Extensions["exception"] = exception.GetType().FullName;
            pd.Extensions["stackTrace"] = exception.ToString();
        }
        await ctx.Response.WriteAsync(JsonSerializer.Serialize(pd, JsonOptions));
    }
}
