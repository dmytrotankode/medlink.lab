// Довідники Онкоцентру не мають лишатися в базовій організації: прибирання (деактивація, кошик), заборона імпорту в чужу організацію,
// маршрутизація ЗАК на прилад на зв'язку.
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Integ.Onco;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class OncoImportCleanupTests
{
    private readonly LisApiFactory _f;
    public OncoImportCleanupTests(LisApiFactory f) => _f = f;

    [Fact]
    public async Task Cleanup_retires_onco_import_records_idempotently_and_puts_online_sysmex_first_for_cbc()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        var report = await _f.InTenantAsync(db => new OncoDictionaryImportService(db).RunAsync(OncoImportFixture.Local(s), OncoImportFixture.Ehealth(s), new OncoImportOptions { DryRun = false }));
        Assert.Equal("DONE", report.Status);

        var first = await _f.InTenantAsync(db => OncoImportCleanup.DeactivateAsync(db));
        Assert.True(first.Profiles > 0 && first.Tests > 0 && first.Analyzers >= 2 && first.Layers > 0 && first.ParameterMaps > 0, first.ToString());
        var again = await _f.InTenantAsync(db => OncoImportCleanup.DeactivateAsync(db));
        Assert.Equal(0, again.Total);

        await _f.InTenantAsync(async db =>
        {
            var profile = await db.Profiles.SingleAsync(p => p.Code == $"ONCO_S{b + 1}");
            Assert.Equal((false, RecordStates.Deleted), (profile.IsActive, profile.RecordState));
            var alt = await db.Tests.SingleAsync(t => t.Code == $"ALT{s}");
            Assert.Equal((false, RecordStates.Deleted), (alt.IsActive, alt.RecordState));
            Assert.All(await db.ReferenceLayers.Where(l => l.TestCode == $"ALT{s}").ToListAsync(), l => Assert.False(l.IsActive));
            var analyzer = await db.Analyzers.SingleAsync(a => a.Name == $"Respons 940 {s}");
            Assert.Equal((false, RecordStates.Deleted), (analyzer.IsActive, analyzer.RecordState));
            Assert.False((await db.AnalyzerParameters.SingleAsync(m => m.AnalyzerId == analyzer.Id)).IsEnabled);

            // власні довідники організації не зачеплено
            Assert.True((await db.Tests.SingleAsync(t => t.Code == "WBC")).IsActive);
            var cbc = await db.Profiles.SingleAsync(p => p.Code == "PROF_CBC");
            Assert.True(cbc.IsActive);
            var first = await db.AnalyzerServices.Include(x => x.Analyzer).Where(x => x.ProfileId == cbc.Id && x.IsEnabled).OrderBy(x => x.Priority).FirstAsync();
            Assert.Equal(DemoDataSeeder.SysmexCode, first.Analyzer!.Code);
            return 0;
        });
    }

    [Fact]
    public async Task Import_into_organization_other_than_oncocenter_is_refused_when_oncocenter_is_configured()
    {
        var s = OncoImportFixture.Sfx();
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Lab:Onco:TenantId"] = Guid.NewGuid().ToString() }).Build();
        await Assert.ThrowsAsync<ValidationException>(() => _f.InTenantAsync(db => new OncoDictionaryImportService(db, cfg).RunAsync(OncoImportFixture.Local(s), null, new OncoImportOptions { DryRun = true })));
    }

    [Fact]
    public void Routing_prefers_online_analyzer_over_offline_one_covering_the_whole_sample()
    {
        LabAnalyzer A(string id, bool online, string kind = AnalyzerKinds.Analyzer) => new() { Id = id, Code = id, Name = id, IsOnline = online, Kind = kind, IsActive = true };
        var xn = A("XN", true); var bc = A("BC780", false); var manual = A("MANUAL", true, AnalyzerKinds.Manual);
        LabAnalyzerParameterMap M(LabAnalyzer a, string test) => new() { AnalyzerId = a.Id, AnalyzerCode = test, TestCode = test };
        var maps = new[] { M(xn, "WBC"), M(xn, "HGB"), M(bc, "WBC"), M(bc, "HGB"), M(bc, "ESR"), M(manual, "ESR") };
        var snap = new RoutingService.Snapshot
        {
            Analyzers = new[] { xn, bc, manual }.ToDictionary(a => a.Id),
            ParamsByTest = maps.ToLookup(m => m.TestCode),
            Services = new() { [("XN", "P")] = new LabAnalyzerService { AnalyzerId = "XN", ProfileId = "P", Priority = 1 }, [("BC780", "P")] = new LabAnalyzerService { AnalyzerId = "BC780", ProfileId = "P", Priority = 2 } }
        };
        var res = RoutingService.Assign(snap, new[] { "WBC", "HGB", "ESR" }, "P", cito: false);
        Assert.Equal(("XN", "XN", "MANUAL"), (res["WBC"]!.AnalyzerId, res["HGB"]!.AnalyzerId, res["ESR"]!.AnalyzerId));

        // жодного приладу на зв'язку — як раніше: увесь зразок на прилад, що виконує всі показники
        xn.IsOnline = false;
        var offline = RoutingService.Assign(snap, new[] { "WBC", "HGB", "ESR" }, "P", cito: false);
        Assert.All(offline.Values, c => Assert.Equal("BC780", c!.AnalyzerId));
    }
}
