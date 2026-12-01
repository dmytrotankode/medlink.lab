using System.Text.Json;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

public sealed class MisCatalogSeeder
{
    private readonly LisDbContext _db;
    private readonly SeedService _seed;
    public MisCatalogSeeder(LisDbContext db, SeedService seed) { _db = db; _seed = seed; }

    private static string? Str(JsonElement el, string name) => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool Bool(JsonElement el, string name, bool def) => el.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : def;
    private static int Int(JsonElement el, string name, int def) => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : def;
    /// <summary>
    /// Послуги інтервенцій у каталозі послуг MedLink (ehe_service_catalog_service): код і ідентифікатор послуги національного каталогу eHealth.
    /// Звідси словник інтервенцій синхронізується так само, як із каталогу MedLink. Наявні записи доповнюються ідентифікатором eHealth.
    /// </summary>
    private async Task SeedServiceCatalogAsync(JsonElement cat)
    {
        var category = await _db.ReferralCategories.AsNoTracking().Where(c => c.Code == MedLinkDefaults.ReferralCategoryLaboratoryCode).Select(c => c.Id).FirstOrDefaultAsync();
        if (category == null) return;
        var existing = await _db.ServiceCatalog.Where(s => s.Code != null).ToDictionaryAsync(s => s.Code!);
        foreach (var el in cat.GetProperty("interventions").EnumerateArray())
        {
            var code = Str(el, "code")!;
            var ehealthId = Str(el, "ehealthId");
            if (existing.TryGetValue(code, out var row)) { row.EhealthId ??= ehealthId; continue; }
            _db.ServiceCatalog.Add(existing[code] = new EheServiceCatalogService
            {
                Id = DeterministicGuid.For("ehealth-service:" + code), Code = code, Name = Str(el, "name"), Caption = Str(el, "name"), EhealthId = ehealthId,
                MedicalReferralCategoryId = category
            });
        }
        await _db.SaveChangesAsync();
    }

    private static double? Dbl(JsonElement el, string name) => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    /// <summary>Версія каталогу послуг eHealth, з якого взято коди інтервенцій (національний каталог, жовтень 2026).</summary>
    public const string CatalogVersion = "ehealth-2026.10";

    public async Task SeedAsync()
    {
        var cat = SeedService.ReadResource<JsonElement>("mis_catalog.json");
        await SeedServiceCatalogAsync(cat);
        if (await _db.Interventions.AnyAsync()) return;
        var now = DateTime.UtcNow;

        var bm = await _db.BiomaterialTypes.ToDictionaryAsync(b => b.Code, b => b.Id);
        var tubes = await _db.TubeTypes.ToDictionaryAsync(t => t.Code, t => t.Id);
        var sections = await _db.Sections.ToDictionaryAsync(s => s.Code, s => s.Id);
        var tests = await _db.Tests.ToDictionaryAsync(t => t.Code);
        var layerIds = (await _db.ReferenceLayers.AsNoTracking().Select(l => l.Id).ToListAsync()).ToHashSet();
        foreach (var el in cat.GetProperty("tests").EnumerateArray())
        {
            var code = Str(el, "code")!;
            if (tests.ContainsKey(code)) continue;
            var t = new LabTestDefinition
            {
                Id = _seed.SeedId("test:" + code), Code = code, Name = Str(el, "name")!, ShortName = code, Unit = Str(el, "unit") ?? "",
                DecimalPlaces = Int(el, "decimalPlaces", 2), Category = Str(el, "category") ?? "BIOCHEM", BiomaterialTypeId = bm[Str(el, "biomaterialCode")!],
                TubeTypeId = tubes[Str(el, "tubeCode")!], LabSectionId = sections.GetValueOrDefault(Str(el, "labSectionCode") ?? ""), Price = (decimal)(Dbl(el, "price") ?? 0)
            };
            tests[code] = t;
            _db.Tests.Add(t);
            var layerId = _seed.SeedId("layer:REF-" + code + "-BASE");
            if (layerIds.Add(layerId))
                _db.ReferenceLayers.Add(new LabReferenceLayer
                {
                    Id = layerId, TestId = t.Id, TestCode = code, LayerType = "BASELINE", PriorityOrder = 10,
                    NormName = "Базова норма " + code, NormLow = Dbl(el, "low"), NormHigh = Dbl(el, "high"), CritLow = Dbl(el, "critLow"), CritHigh = Dbl(el, "critHigh"), Unit = t.Unit
                });
        }
        await _db.SaveChangesAsync();

        var profiles = await _db.Profiles.Include(p => p.Items).ToDictionaryAsync(p => p.Code);
        foreach (var el in cat.GetProperty("profiles").EnumerateArray())
        {
            var code = Str(el, "code")!;
            if (!profiles.TryGetValue(code, out var p))
            {
                p = new LabTestProfile
                {
                    Id = _seed.SeedId("profile:" + code), Code = code, Name = Str(el, "name")!, Category = Str(el, "category") ?? "",
                    TurnaroundHours = Int(el, "turnaroundHours", 24), Price = (decimal)(Dbl(el, "price") ?? 0),
                    DefaultBiomaterialTypeId = bm[Str(el, "biomaterialCode")!], DefaultTubeTypeId = tubes[Str(el, "tubeCode")!], Items = new()
                };
                profiles[code] = p;
                _db.Profiles.Add(p);
            }
            var order = p.Items.Count == 0 ? 0 : p.Items.Max(i => i.DisplayOrder);
            foreach (var it in el.GetProperty("items").EnumerateArray())
            {
                var test = tests[Str(it, "testCode")!];
                var item = p.Items.FirstOrDefault(i => i.TestId == test.Id);
                if (item == null)
                {
                    item = new LabTestProfileItem { Id = _seed.SeedId($"profile-item:{code}:{test.Code}"), ProfileId = p.Id, TestId = test.Id, DisplayOrder = ++order };
                    p.Items.Add(item);
                }
                item.IsRequired = Bool(it, "isRequired", false);
                item.IsDefaultSelected = Bool(it, "isDefault", true);
            }
        }
        await _db.SaveChangesAsync();

        var types = await _db.AnalyzerTypes.ToDictionaryAsync(t => t.Code, t => t.Id);
        var departmentId = await _db.Divisions.Select(d => d.Id).FirstOrDefaultAsync();
        foreach (var el in cat.GetProperty("analyzers").EnumerateArray())
        {
            var jsonId = Str(el, "id")!;
            var code = Str(el, "code");
            LabAnalyzer? an;
            if (Bool(el, "existing", false))
            {
                if (!_seed.DemoTenant) continue;
                an = await _db.Analyzers.Include(a => a.ParameterMap).FirstOrDefaultAsync(a => a.Id == jsonId);
                if (an == null) continue;
            }
            else
            {
                an = await _db.Analyzers.Include(a => a.ParameterMap).FirstOrDefaultAsync(a => a.Code == code);
                if (an == null)
                {
                    var online = Bool(el, "online", true);
                    an = new LabAnalyzer
                    {
                        Id = _seed.SeedId("analyzer:" + code), Code = code!, Name = Str(el, "name")!, AnalyzerTypeId = types.GetValueOrDefault(Str(el, "analyzerTypeCode") ?? "", types.Values.First()),
                        ConnectorId = null, DepartmentId = departmentId, ConnectionMode = "TCP", TcpHost = "0.0.0.0", IsActive = true, IsOnline = online,
                        LastMessageAt = online ? now.AddMinutes(-2) : now.AddMinutes(-Int(el, "offlineMinutes", 46)), LastError = Str(el, "lastError"),
                        OfflineSince = online ? null : now.AddMinutes(-Int(el, "offlineMinutes", 46))
                    };
                    _db.Analyzers.Add(an);
                }
            }
            an.Kind = Str(el, "kind") ?? AnalyzerKinds.Analyzer;
            an.Location = Str(el, "location");
            an.AvgTatMinutes = Int(el, "avgTatMinutes", 30);
            foreach (var testCode in el.GetProperty("tests").EnumerateArray().Select(x => x.GetString()!))
                if (!an.ParameterMap.Any(m => m.TestCode == testCode))
                    an.ParameterMap.Add(new LabAnalyzerParameterMap { Id = _seed.SeedId($"parameter-map:{an.Code}:{testCode}"), AnalyzerId = an.Id, AnalyzerCode = testCode.Replace("_", ""), TestCode = testCode });
            foreach (var s in el.GetProperty("services").EnumerateArray())
            {
                var profile = profiles[Str(s, "profileCode")!];
                _db.AnalyzerServices.Add(new LabAnalyzerService
                {
                    Id = _seed.SeedId($"analyzer-service:{an.Code}:{profile.Code}"), AnalyzerId = an.Id, ProfileId = profile.Id, Priority = Int(s, "priority", 1), AvgTatMinutes = an.AvgTatMinutes, IsEnabled = true
                });
            }
            if (el.TryGetProperty("lockout", out var locks))
                foreach (var testCode in locks.EnumerateArray().Select(x => x.GetString()!))
                    _db.Lockouts.Add(new LabAnalyzerLockout { Id = _seed.SeedId($"lockout:{an.Code}:{testCode}"), AnalyzerId = an.Id, TestCode = testCode, Reason = $"Lockout ВКЯ: {testCode} (правило 1_3s)", StartedAt = now.AddHours(-1) });
        }
        await _db.SaveChangesAsync();

        foreach (var el in cat.GetProperty("interventions").EnumerateArray())
        {
            var code = Str(el, "code")!;
            var pathology = Bool(el, "pathology", false);
            var iv = new LabEhealthIntervention
            {
                Id = _seed.SeedId("intervention:" + code), Code = code, Name = Str(el, "name")!, ServiceGroup = Str(el, "serviceGroup"),
                Category = pathology ? "laboratory_procedure/pathology" : "laboratory_procedure", SourceVersion = CatalogVersion, SyncedOn = now
            };
            _db.Interventions.Add(iv);
            var profileCode = Str(el, "profileCode");
            var hasTests = el.TryGetProperty("tests", out var testCodes);
            if (profileCode == null && !hasTests && !pathology) continue;
            var map = new LabInterventionMap
            {
                Id = _seed.SeedId("intervention-map:" + code), InterventionId = iv.Id, ProfileId = profileCode == null ? null : profiles[profileCode].Id, IsPathology = pathology,
                IndicatorSelectionMode = Str(el, "mode") ?? SelectionModes.Fixed, MinSelected = 1
            };
            if (hasTests)
            {
                var n = 0;
                foreach (var tc in testCodes.EnumerateArray().Select(x => x.GetString()!))
                    map.Tests.Add(new LabInterventionMapTest { Id = _seed.SeedId($"intervention-map-test:{code}:{tc}"), MapId = map.Id, TestId = tests[tc].Id, IsDefault = true, IsRequired = map.IndicatorSelectionMode == SelectionModes.Fixed, DisplayOrder = ++n });
            }
            _db.InterventionMaps.Add(map);
        }

        var packages = (await _db.ServicePackages.Select(p => p.Code).ToListAsync()).ToHashSet();
        foreach (var el in cat.GetProperty("packages").EnumerateArray())
        {
            var code = Str(el, "code")!;
            if (!packages.Add(code)) continue;
            _db.ServicePackages.Add(new LabServicePackage
            {
                Id = _seed.SeedId("service-package:" + code), Code = code, Name = Str(el, "name")!, Context = Str(el, "context") ?? "ANY", Purpose = Str(el, "purpose"), IsCito = Bool(el, "isCito", false),
                ItemsJson = el.GetProperty("items").GetRawText(), SourceVersion = CatalogVersion, SyncedOn = now
            });
        }
        await _db.SaveChangesAsync();
    }
}
