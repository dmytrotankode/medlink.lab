using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Domain;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Infrastructure;

public sealed class QueuePublicAccessFilter : IAsyncActionFilter
{
    public const string TenantRouteValue = "tenantId";
    public const string AccessCodeRouteValue = "accessCode";

    private readonly LisDbContext _db;
    private readonly IClinicSettings _settings;

    public QueuePublicAccessFilter(LisDbContext db, IClinicSettings settings)
    {
        _db = db;
        _settings = settings;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var ct = context.HttpContext.RequestAborted;
        var tenantId = context.RouteData.Values[TenantRouteValue]?.ToString();
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            var accessCode = context.RouteData.Values[AccessCodeRouteValue]?.ToString()?.Trim();
            tenantId = string.IsNullOrEmpty(accessCode) ? null : await _db.RunAsQueueAccessCodeAsync(accessCode, () => _db.QueueTickets.IgnoreQueryFilters().AsNoTracking()
                .Where(t => t.AccessCode == accessCode)
                .Select(t => t.TenantId)
                .FirstOrDefaultAsync(ct), ct);
            if (tenantId == null) throw NotFoundException.For("Талон", "QR");
        }
        if (!Guid.TryParse(tenantId, out _)) throw LabModules.DisabledError(LabModules.Queue);
        await _db.RunAsTenantAsync(tenantId, async () =>
        {
            if (!await _settings.ModuleEnabledAsync(LabModules.Queue)) throw LabModules.DisabledError(LabModules.Queue);
            await next();
        }, ct);
    }
}
