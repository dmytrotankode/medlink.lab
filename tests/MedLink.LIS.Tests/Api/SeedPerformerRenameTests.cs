using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MedLink.LIS.Tests.Api;

/// <summary>
/// Повторний сід після перейменування виконавця демо-даними (ХОКЛ: SYNEVO → DIALAB, той самий ідентифікатор):
/// сідер не має вставляти SYNEVO вдруге з тим самим ідентифікатором — інакше служба падає на старті з pk_lab_performer.
/// </summary>
[Collection("api")]
public class SeedPerformerRenameTests
{
    private readonly LisApiFactory _f;
    public SeedPerformerRenameTests(LisApiFactory f) => _f = f;

    private async Task SeedTenantAsync(string tenantId) =>
        await TenantSeeder.SeedTenantAsync(_f.Services, tenantId, _f.Services.GetRequiredService<IConfiguration>(), NullLogger.Instance);

    private async Task<T> InTenantAsync<T>(string tenantId, Func<LisDbContext, Task<T>> action)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, () => action(db));
    }

    [Fact]
    public async Task Reseeding_after_demo_renamed_a_seeded_performer_keeps_one_row_with_the_new_code()
    {
        var tenant = await _f.CreateTenantAsync();
        await SeedTenantAsync(tenant.TenantId);

        // як HoklScreensSeeder: код виконавця змінюється, ідентифікатор лишається
        var performerId = await InTenantAsync(tenant.TenantId, async db =>
        {
            var p = await db.Performers.SingleAsync(x => x.Code == "SYNEVO");
            p.Code = "DIALAB";
            await db.SaveChangesAsync();
            return p.Id;
        });

        // повторний старт застосунку
        var ex = await Record.ExceptionAsync(() => SeedTenantAsync(tenant.TenantId));
        Assert.Null(ex);

        var rows = await InTenantAsync(tenant.TenantId, db => db.Performers.AsNoTracking()
            .Where(x => x.Id == performerId || x.Code == "SYNEVO" || x.Code == "DIALAB")
            .Select(x => new { x.Id, x.Code }).ToListAsync());
        var row = Assert.Single(rows);
        Assert.Equal(performerId, row.Id);
        Assert.Equal("DIALAB", row.Code);
    }
}
