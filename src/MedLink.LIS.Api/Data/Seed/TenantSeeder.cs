using System.Security.Cryptography;
using MedLink.Guide;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

public static class TenantSeeder
{
    public static async Task SeedAllAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
    {
        List<string> tenantIds;
        using (var scope = services.CreateScope())
        {
            // під роллю без BYPASSRLS (lab_app) перелік організацій читається лише в режимі перерахунку, інакше RLS-функція кидає "app.tenant_id is not set"
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            tenantIds = await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync());
        }
        if (tenantIds.Count == 0) tenantIds.Add(UuidV7.New());
        foreach (var tenantId in tenantIds) await SeedTenantAsync(services, tenantId, configuration, logger);
    }

    public static async Task SeedTenantAsync(IServiceProvider services, string tenantId, IConfiguration configuration, ILogger logger)
    {
        bool demoTenant;
        using (var scope = services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<LisDbContext>();
            var seed = sp.GetRequiredService<SeedService>();
            await db.RunAsTenantAsync(tenantId, async () =>
            {
                await seed.SeedAsync();
                await sp.GetRequiredService<MisCatalogSeeder>().SeedAsync();
                await sp.GetRequiredService<MisCatalogSeeder>().RepairAsync();
                await OncoImportCleanup.RunOnceAsync(db, configuration);
                await StandDisplayRepair.RunOnceAsync(db);
                await sp.GetRequiredService<BiochemCatalogSeeder>().SeedAsync();
                await seed.SeedQcTeaAsync();
                await sp.GetRequiredService<MisCatalogService>().RecomputeReadinessAsync();
                await sp.GetRequiredService<MisCatalogService>().AutoMapOnceAsync();
                await UnitCatalog.LinkAllAsync(db);
            });
            demoTenant = seed.DemoTenant;
        }
        if (demoTenant && (configuration.GetValue<bool?>("Lab:SeedDemoData") ?? true))
        {
            using (var scope = services.CreateScope())
            {
                try { await scope.ServiceProvider.GetRequiredService<LisDbContext>().RunAsTenantAsync(tenantId, () => scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedEReferralMirrorAsync()); }
                catch (Exception ex) { logger.LogError(ex, "Помилка створення демо-даних"); }
            }
            using (var scope = services.CreateScope())
            {
                try { await scope.ServiceProvider.GetRequiredService<LisDbContext>().RunAsTenantAsync(tenantId, () => scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync()); }
                catch (Exception ex) { logger.LogError(ex, "Помилка створення демо-даних"); }
            }
            using (var scope = services.CreateScope())
            {
                // каса (зміни, оплати, повернення), довідник знижок, електронна черга на сьогодні
                try { await scope.ServiceProvider.GetRequiredService<LisDbContext>().RunAsTenantAsync(tenantId, () => scope.ServiceProvider.GetRequiredService<DemoCashQueueSeeder>().SeedAsync()); }
                catch (Exception ex) { logger.LogError(ex, "Помилка створення демо-даних каси й черги"); }
            }
            using (var scope = services.CreateScope())
            {
                try { await scope.ServiceProvider.GetRequiredService<LisDbContext>().RunAsTenantAsync(tenantId, () => scope.ServiceProvider.GetRequiredService<PathologyDemoSeeder>().SeedAsync()); }
                catch (Exception ex) { logger.LogError(ex, "Помилка створення демо-даних патоморфології"); }
            }
            using (var scope = services.CreateScope())
            {
                try { await scope.ServiceProvider.GetRequiredService<LisDbContext>().RunAsTenantAsync(tenantId, () => scope.ServiceProvider.GetRequiredService<DemoReferenceSeeder>().SeedAsync()); }
                catch (Exception ex) { logger.LogError(ex, "Помилка створення демо-даних довідників"); }
            }
            using (var scope = services.CreateScope())
            {
                try { await scope.ServiceProvider.GetRequiredService<LisDbContext>().RunAsTenantAsync(tenantId, () => scope.ServiceProvider.GetRequiredService<MedLink.LIS.Api.Services.Fhir.DemoIntegrationsSeeder>().SeedAsync()); }
                catch (Exception ex) { logger.LogError(ex, "Помилка створення демо-даних інтеграцій"); }
            }
            using (var scope = services.CreateScope())
            {
                try { await scope.ServiceProvider.GetRequiredService<LisDbContext>().RunAsTenantAsync(tenantId, () => scope.ServiceProvider.GetRequiredService<SlideViewerDemoSeeder>().SeedAsync()); }
                catch (Exception ex) { logger.LogError(ex, "Помилка створення демо-даних переглядача скелець"); }
            }
            // довідники постаналітики (критичні значення, етикетки, звіти, розклад) і архівні версії бланків; автотести працюють на базовому наборі
            if (!services.GetRequiredService<IHostEnvironment>().IsEnvironment("Testing"))
            {
                using var scope = services.CreateScope();
                try { await scope.ServiceProvider.GetRequiredService<LisDbContext>().RunAsTenantAsync(tenantId, () => scope.ServiceProvider.GetRequiredService<PostAnalyticsDemoSeeder>().SeedAsync()); }
                catch (Exception ex) { logger.LogError(ex, "Помилка створення демо-довідників постаналітики"); }
            }
            if (!services.GetRequiredService<IHostEnvironment>().IsEnvironment("Testing"))
            using (var scope = services.CreateScope())
            {
                try { await scope.ServiceProvider.GetRequiredService<LisDbContext>().RunAsTenantAsync(tenantId, () => scope.ServiceProvider.GetRequiredService<RegJournalsDemoSeeder>().SeedAsync()); }
                catch (Exception ex) { logger.LogError(ex, "Помилка створення демо-журналів реєстрації"); }
            }
            // пакет 3.8: ресурси послуг і технологічні карти, аналіз зайнятості (власні маркери, ідемпотентно); розширений демо-набір
            // додає десятки направлень і талонів, тому вимкнений за замовчуванням: Lab:DemoExtended=true
            if (configuration.GetValue<bool?>("Lab:DemoExtended") ?? false)
            {
            using (var scope = services.CreateScope())
            {
                try { await scope.ServiceProvider.GetRequiredService<LisDbContext>().RunAsTenantAsync(tenantId, () => scope.ServiceProvider.GetRequiredService<DemoRouteSeeder>().SeedAsync()); }
                catch (Exception ex) { logger.LogError(ex, "Помилка створення демо-даних маршрутів і ресурсів"); }
            }
            using (var scope = services.CreateScope())
            {
                try { await scope.ServiceProvider.GetRequiredService<LisDbContext>().RunAsTenantAsync(tenantId, () => scope.ServiceProvider.GetRequiredService<DemoUtilizationSeeder>().SeedAsync()); }
                catch (Exception ex) { logger.LogError(ex, "Помилка створення демо-даних зайнятості ресурсів"); }
            }
            using (var scope = services.CreateScope())
            {
                try { await scope.ServiceProvider.GetRequiredService<LisDbContext>().RunAsTenantAsync(tenantId, () => scope.ServiceProvider.GetRequiredService<DemoAnalyticsSeeder>().SeedAsync()); }
                catch (Exception ex) { logger.LogError(ex, "Помилка створення демо-історії BI-аналітики"); }
            }
            }
        }
        await SeedGuideAsync(services, tenantId);
    }

    private static async Task SeedGuideAsync(IServiceProvider services, string tenantId)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            var guide = sp.GetRequiredService<GuideService>();
            var applied = (await db.SeedMarkers.AsNoTracking().Select(m => m.Code).ToListAsync()).ToHashSet();
            foreach (var (name, content) in GuideExtensions.SeedBundles())
            {
                var code = SeedService.MarkerCode("guide-bundle:" + name + ":" + Convert.ToHexString(SHA256.HashData(content)));
                if (applied.Contains(code)) continue;
                if (!await guide.SeedBundleAsync(content, new GuideUser { TenantId = tenantId })) continue;
                db.SeedMarkers.Add(new LabSeedMarker { Code = code, Note = "Інструкції: " + name, AppliedOn = DateTime.UtcNow });
                await db.SaveChangesAsync();
            }
        });
    }
}
