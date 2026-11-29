using Core.Security;
using Core.Services;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Filters;
using MedLink.LIS.Api.Localization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Infrastructure;

public sealed class PortalAccessFilter : IAsyncActionFilter
{
    public const string PatientRouteValue = "patientId";

    private readonly LisDbContext _db;
    private readonly IConfiguration _config;

    public PortalAccessFilter(LisDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var ct = http.RequestAborted;
        var token = PortalAccess.FromRequest(http.Request);
        if (http.User?.Identity?.IsAuthenticated == true)
        {
            var userInfo = await http.RequestServices.GetRequiredService<IUserInfoService>().GetCurrentUserInfoAsync();
            LisException? refused = null;
            if (userInfo == null || string.IsNullOrEmpty(userInfo.Id) || userInfo.ProfileId == Guid.Empty)
                refused = new LisException(401, ApiAuthorizationFilter.NotAuthorizedTitle, ApiAuthorizationFilter.NotAuthorizedDetail);
            else
            {
                var operation = (context.ActionDescriptor as ControllerActionDescriptor)?.MethodInfo.GetCustomAttributes(typeof(OperationRightAttribute), true).OfType<OperationRightAttribute>().FirstOrDefault()?.OperationName;
                if (!string.IsNullOrEmpty(operation))
                {
                    try { userInfo.AssertCanExecuteOperation(operation); }
                    catch (NoRightsException) { refused = new OperationDeniedException(ApiAuthorizationFilter.OperationDeniedDetail(operation, null)); }
                }
            }
            if (refused == null)
            {
                await next();
                return;
            }
            if (string.IsNullOrWhiteSpace(token)) throw refused;
        }

        var patientId = context.RouteData.Values[PatientRouteValue]?.ToString() ?? "";
        if (string.IsNullOrWhiteSpace(token)) throw PortalAccess.Required();
        if (!Guid.TryParse(patientId, out _) || !PortalAccess.Validate(_config, token, patientId, DateTime.UtcNow)) throw PortalAccess.Invalid();
        var tenantId = await _db.RunAsPortalPatientAsync(patientId, () => _db.Patients.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.Id == patientId)
            .Select(p => p.TenantId)
            .FirstOrDefaultAsync(ct), ct) ?? throw NotFoundException.For(ApiText.Common.Patient, patientId);
        await _db.RunAsTenantAsync(tenantId, async () => { await next(); }, ct);
    }
}
