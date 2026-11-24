using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace MedLink.Guide;

public sealed class GuideOptions
{
    public Action<IServiceProvider, DbContextOptionsBuilder>? ConfigureDb { get; set; }

    public Action<IServiceProvider, GuideDbContext>? PrepareDb { get; set; }

    public string RoutePrefix { get; set; } = "/api/v1/guide";

    public string Schema { get; set; } = "guide";

    public List<string> SuperRoles { get; set; } = new();

    public string PresentationsPath { get; set; } = "App_Data/presentations";

    public int MaxMediaBytes { get; set; } = 10 * 1024 * 1024;
}

public sealed class GuideUser
{
    public string EmployeeId { get; init; } = GuideConst.EmptyGuid;
    public HashSet<string> Roles { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string? TenantId { get; init; }
    public HashSet<string> DisabledModules { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public interface IGuideUserResolver
{
    Task<GuideUser> ResolveAsync(HttpContext context);
}
