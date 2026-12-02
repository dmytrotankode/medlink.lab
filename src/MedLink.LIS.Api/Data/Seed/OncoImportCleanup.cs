// Прибирання довідників Онкоцентру, імпортованих у базову організацію стенда (а не в окрему організацію Онкоцентру),
// і відновлення маршрутизації ЗАК/коагулограми. Нічого не видаляється фізично: записи імпорту деактивуються й переносяться в кошик
// (record_state = 4), тож замовлення з історією зберігають посилання, а запис можна відновити з «Кошика».
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Integ.Onco;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

public sealed record OncoCleanupResult(int Profiles, int Tests, int Analyzers, int Layers, int ParameterMaps, int AnalyzerServices, int RoutingFixed)
{
    public int Total => Profiles + Tests + Analyzers + Layers + ParameterMaps + AnalyzerServices + RoutingFixed;
}

public static class OncoImportCleanup
{
    public const string MarkerKey = "onco-import:base-tenant-cleanup:v1";

    /// <summary>Організація Онкоцентру (Lab:Onco:TenantId): лише в неї дозволено імпорт і в ній дані імпорту не прибираються.</summary>
    public static string? OncoTenantId(IConfiguration? cfg) => cfg?["Lab:Onco:TenantId"] is { Length: > 0 } id ? id : null;

    public static bool IsOncoTenant(IConfiguration? cfg, string tenantId) => string.Equals(OncoTenantId(cfg), tenantId, StringComparison.OrdinalIgnoreCase);

    /// <summary>Одноразово (маркер) для кожної організації, крім організації Онкоцентру.</summary>
    public static async Task<OncoCleanupResult?> RunOnceAsync(LisDbContext db, IConfiguration? cfg)
    {
        var tenant = db.CurrentTenantId;
        if (IsOncoTenant(cfg, tenant)) return null;
        var marker = SeedService.MarkerCode(MarkerKey);
        if (await db.SeedMarkers.AnyAsync(m => m.Code == marker)) return null;
        var res = await DeactivateAsync(db);
        db.SeedMarkers.Add(new LabSeedMarker { Code = marker, Note = "Довідники Онкоцентру прибрано з базової організації, маршрутизація ЗАК і коагулограми", AppliedOn = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return res;
    }

    /// <summary>Деактивує записи імпорту Онкоцентру поточної організації (ідемпотентно) і ставить на перше місце прилади на зв'язку.</summary>
    public static async Task<OncoCleanupResult> DeactivateAsync(LisDbContext db)
    {
        var tenant = db.CurrentTenantId;
        string Id(string key) => DeterministicGuid.For($"{tenant}:onco:{key}");
        var now = DateTime.UtcNow;

        bool Retire(AuditableEntity e, Func<bool> active, Action off)
        {
            if (!active() && e.RecordState == RecordStates.Deleted) return false;
            off(); e.RecordState = RecordStates.Deleted; e.ModifiedOn = now;
            return true;
        }

        var profiles = (await db.Profiles.ToListAsync()).Where(p => p.Id == Id("profile:" + p.Code)).ToList();
        var nProfiles = profiles.Count(p => Retire(p, () => p.IsActive, () => p.IsActive = false));
        var tests = (await db.Tests.ToListAsync()).Where(t => t.Id == Id("test:" + t.Code)).ToList();
        var nTests = tests.Count(t => Retire(t, () => t.IsActive, () => t.IsActive = false));
        var analyzers = (await db.Analyzers.ToListAsync()).Where(a => a.Id == Id("analyzer:" + a.Code)).ToList();
        var nAnalyzers = analyzers.Count(a => Retire(a, () => a.IsActive, () => a.IsActive = false));
        var layers = await db.ReferenceLayers.Where(l => l.Source == OncoImportPlanner.Source).ToListAsync();
        var nLayers = layers.Count(l => Retire(l, () => l.IsActive, () => l.IsActive = false));

        var analyzerIds = analyzers.Select(a => a.Id).ToHashSet();
        var profileIds = profiles.Select(p => p.Id).ToHashSet();
        var maps = (await db.AnalyzerParameters.Where(m => m.IsEnabled).ToListAsync()).Where(m => analyzerIds.Contains(m.AnalyzerId)).ToList();
        foreach (var m in maps) { m.IsEnabled = false; m.ModifiedOn = now; }
        var services = (await db.AnalyzerServices.Where(s => s.IsEnabled).ToListAsync()).Where(s => analyzerIds.Contains(s.AnalyzerId) || profileIds.Contains(s.ProfileId)).ToList();
        foreach (var s in services) { s.IsEnabled = false; s.ModifiedOn = now; }
        await db.SaveChangesAsync();

        var routing = await FixRoutingAsync(db, now);
        return new OncoCleanupResult(nProfiles, nTests, nAnalyzers, nLayers, maps.Count, services.Count, routing);
    }

    /// <summary>ЗАК — спершу Sysmex XN-1000 (підключений до коннектора), потім Mindray BC-780 і BC-20S; коагулограма — спершу Zonci XL1000e.</summary>
    private static async Task<int> FixRoutingAsync(LisDbContext db, DateTime now)
    {
        var order = new (string Profile, string[] Analyzers)[]
        {
            ("PROF_CBC", new[] { DemoDataSeeder.SysmexCode, "MINDRAY_BC780", "MINDRAY_BC20S" }),
            ("PROF_COAG", new[] { "ZONCI_XL1000E", "MINDRAY_CX6010" })
        };
        var changed = 0;
        foreach (var (profileCode, codes) in order)
        {
            var profile = await db.Profiles.AsNoTracking().Where(p => p.Code == profileCode && p.RecordState != RecordStates.Deleted).Select(p => p.Id).FirstOrDefaultAsync();
            if (profile == null) continue;
            var ids = await db.Analyzers.AsNoTracking().Where(a => codes.Contains(a.Code)).ToDictionaryAsync(a => a.Code, a => a.Id);
            var rows = await db.AnalyzerServices.Where(s => s.ProfileId == profile && ids.Values.Contains(s.AnalyzerId)).ToListAsync();
            for (var i = 0; i < codes.Length; i++)
            {
                if (!ids.TryGetValue(codes[i], out var aid)) continue;
                var row = rows.FirstOrDefault(r => r.AnalyzerId == aid);
                if (row == null || (row.Priority == i + 1 && row.IsEnabled)) continue;
                row.Priority = i + 1; row.IsEnabled = true; row.ModifiedOn = now; changed++;
            }
        }
        await db.SaveChangesAsync();
        return changed;
    }
}
