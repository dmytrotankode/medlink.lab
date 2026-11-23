using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Infrastructure;

public sealed class PartnerKeyFilter : IAsyncActionFilter
{
    public const string ItemKey = "MedLink.PartnerAccess";

    private readonly LisDbContext _db;
    private readonly PartnerPortalService _partners;

    public PartnerKeyFilter(LisDbContext db, PartnerPortalService partners)
    {
        _db = db;
        _partners = partners;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var ct = context.HttpContext.RequestAborted;
        var key = context.HttpContext.Request.Headers[PartnerPortalService.Header].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(key)) throw PartnerPortalService.KeyRequired();
        var hash = PartnerPortalService.Hash(key);
        var tenantId = await _db.RunAsPartnerKeyHashAsync(hash, () => _db.PartnerAccesses.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.KeyHash == hash && a.RecordState != RecordStates.Deleted)
            .Select(a => a.TenantId)
            .FirstOrDefaultAsync(ct), ct) ?? throw PartnerPortalService.KeyInvalid();
        await _db.RunAsTenantAsync(tenantId, async () =>
        {
            context.HttpContext.Items[ItemKey] = await _partners.AuthenticateAsync(key);
            await next();
        }, ct);
    }
}

public static class PartnerContextExtensions
{
    public static LabPartnerAccess CurrentPartner(this HttpContext ctx) =>
        ctx.Items[PartnerKeyFilter.ItemKey] as LabPartnerAccess ?? throw PartnerPortalService.KeyRequired();
}
