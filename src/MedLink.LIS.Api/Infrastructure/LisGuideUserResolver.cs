using MedLink.Guide;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Tenancy;

namespace MedLink.LIS.Api.Infrastructure;

public sealed class LisGuideUserResolver : IGuideUserResolver
{
    private readonly ICurrentEmployee _current;
    private readonly ITenantContext _tenant;
    private readonly IClinicSettings _clinic;

    public LisGuideUserResolver(ICurrentEmployee current, ITenantContext tenant, IClinicSettings clinic)
    {
        _current = current;
        _tenant = tenant;
        _clinic = clinic;
    }

    public async Task<GuideUser> ResolveAsync(HttpContext context)
    {
        var roles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_current.IsResolved && !string.IsNullOrWhiteSpace(_current.LabRole)) roles.Add(_current.LabRole!);
        var settings = await _clinic.CurrentAsync();
        return new GuideUser
        {
            EmployeeId = _current.IsResolved && Guid.TryParse(_current.EmployeeId, out var g) ? g.ToString() : GuideConst.EmptyGuid,
            Roles = roles,
            TenantId = Guid.TryParse(_tenant.TenantId, out var t) ? t.ToString() : null,
            DisabledModules = new HashSet<string>(LabModules.Known.Where(m => !LabModules.IsEnabled(settings, m)), StringComparer.OrdinalIgnoreCase)
        };
    }
}
