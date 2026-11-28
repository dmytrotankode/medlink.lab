// Пакет 3.10 «Платформа»: прохід фонового обробника по всіх організаціях. У фоновому потоці немає HTTP-запиту, тож організацію (RLS tenant_id)
// встановлюємо явно для кожної (TenantPass.EachAsync: збій однієї організації журналюється й не зупиняє решту).
// Якщо організацію вже визначено (виклик з API або тесту) — виконуємо лише для неї.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Platform;

public static class PlatformTenantLoop
{
    public static async Task<int> ForEachTenantAsync(IServiceScopeFactory scopes, ILogger log, string operation,
        Func<CancellationToken, Task<int>> body, CancellationToken ct)
    {
        List<string> tenantIds;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            if (db.Tenant.TenantId != null) return await body(ct);
            tenantIds = await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Select(x => x.Id).ToListAsync(ct), ct);
        }
        return await TenantPass.SumAsync(tenantIds, log, operation, async tenantId =>
        {
            using var tenant = new TenantContext().RunAs(tenantId);
            using var division = new DivisionContext().RunAs(null);
            return await body(ct);
        }, true, ct);
    }
}
