using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Infrastructure;

/// <summary>Службовий ключ застосунку пацієнта (X-MedLink-Patient-App-Key): визначає організацію за хешем ключа, автентифікує й пише аудит виклику з id ключа.</summary>
public sealed class PatientAppKeyFilter : IAsyncActionFilter
{
    public const string ItemKey = "MedLink.PatientAppAccess";

    private readonly LisDbContext _db;
    private readonly PatientAppService _svc;

    public PatientAppKeyFilter(LisDbContext db, PatientAppService svc) { _db = db; _svc = svc; }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var ct = http.RequestAborted;
        var key = http.Request.Headers[PatientAppService.Header].FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(key)) throw PatientAppService.KeyRequired();
        var tenantId = await PatientAppAccess.TenantOfKeyAsync(_db, key, ct) ?? throw PatientAppService.KeyInvalid();
        await _db.RunAsTenantAsync(tenantId, async () =>
        {
            var access = await _svc.AuthenticateAsync(key);
            http.Items[ItemKey] = access;
            await _svc.AuditCallAsync(access, PatientAppService.ActionCall, http.Request.Method, http.Request.Path.Value ?? "");
            await next();
        }, ct);
    }
}

public static class PatientAppAccess
{
    public static Task<string?> TenantOfKeyAsync(LisDbContext db, string key, CancellationToken ct)
    {
        var hash = PartnerPortalService.Hash(key);
        return db.RunAsPartnerKeyHashAsync(hash, () => db.PartnerAccesses.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.KeyHash == hash && a.RecordState != RecordStates.Deleted && a.Kind == PartnerKinds.PatientApp)
            .Select(a => a.TenantId)
            .FirstOrDefaultAsync(ct), ct);
    }

    public static LabPartnerAccess CurrentKey(this HttpContext ctx) =>
        ctx.Items[PatientAppKeyFilter.ItemKey] as LabPartnerAccess ?? throw PatientAppService.KeyRequired();

    /// <summary>Відмова без винятку (щоб транзакція з аудитом відмови була збережена): RFC 7807 у форматі ProblemDetailsMiddleware.</summary>
    public static ObjectResult Problem(HttpContext ctx, int status, string title, string detail, string? code, object? extra = null)
    {
        var pd = new ProblemDetails { Type = $"https://httpstatuses.com/{status}", Title = title, Status = status, Detail = detail, Instance = ctx.Request.Path };
        if (code != null) pd.Extensions["code"] = code;
        if (extra != null) foreach (var p in extra.GetType().GetProperties()) pd.Extensions[char.ToLowerInvariant(p.Name[0]) + p.Name[1..]] = p.GetValue(extra);
        pd.Extensions["traceId"] = ctx.TraceIdentifier;
        return new ObjectResult(pd) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
