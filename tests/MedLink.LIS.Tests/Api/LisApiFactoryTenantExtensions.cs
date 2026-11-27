// Допоміжні методи фабрики для тестів робочого місця лаборанта: прямий доступ до БД у межах організації тестової бази
// (RLS вимагає app.tenant_id) — окремим файлом, щоб не змінювати спільний LisApiFactory.
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

public static class LisApiFactoryTenantExtensions
{
    /// <summary>Дія з контекстом БД у межах організації тестової бази.</summary>
    public static async Task<T> InTenantAsync<T>(this LisApiFactory f, Func<LisDbContext, Task<T>> action)
    {
        var tenantId = f.TenantId;
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, () => action(db));
    }

    /// <summary>Ідентифікатор аналізатора за кодом.</summary>
    public static string AnalyzerId(this LisApiFactory f, string code) =>
        f.InTenantAsync(db => db.Analyzers.AsNoTracking().Where(a => a.Code == code).Select(a => a.Id).SingleAsync()).GetAwaiter().GetResult();
}
