// Імпорт лабораторних довідників Харківського Онкоцентру (lik_kha_oco) у поточну організацію (tenant).
// Ідемпотентність: власні записи мають детерміновані GUID (за організацією й природним ключем), тому повторний запуск
// оновлює/пропускає їх і не дублює; записи з тим самим кодом, створені не імпортом, не змінюються («Foreign»).
// Усе виконується в одній (вкладеній) транзакції; режим dry-run відкочує її і повертає той самий звіт.
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Tenancy;
using MedLink.LIS.Core.Protocols;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Integ.Onco;

public sealed class OncoImportOptions
{
    public bool DryRun { get; set; } = true;
    /// <summary>Для послуг eHealth без показників створювати показники зі спостережень LOINC (інакше такі послуги імпортуються порожніми).</summary>
    public bool ObservationTests { get; set; } = true;
}

public sealed class OncoTotals
{
    public int Total { get; set; }
    public int Created { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    /// <summary>Запис із тим самим кодом уже є і створений не імпортом — не змінено.</summary>
    public int Foreign { get; set; }
    public int Rejected { get; set; }
    public int Errors { get; set; }
}

public sealed record OncoReportRow(string Entity, string Key, string Action, string? Reason);

public sealed class OncoImportReport
{
    public bool DryRun { get; set; }
    public string Status { get; set; } = "DONE";
    public DateTime At { get; set; } = DateTime.UtcNow;
    public Dictionary<string, string> Files { get; set; } = new();
    public Dictionary<string, int> SourceRows { get; set; } = new();
    public Dictionary<string, OncoTotals> Totals { get; set; } = new();
    public Dictionary<string, int> Details { get; set; } = new();
    public Dictionary<string, int> RejectReasons { get; set; } = new();
    public List<OncoReportRow> Rows { get; set; } = new();
    public bool RowsTruncated { get; set; }
    public List<string> Warnings { get; set; } = new();
}

public sealed class OncoDictionaryImportService
{
    public const int MaxReportRows = 3000;
    private readonly LisDbContext _db;
    private string _tenant = "";
    private OncoImportReport _r = new();

    private readonly IConfiguration? _cfg;

    public OncoDictionaryImportService(LisDbContext db, IConfiguration? cfg = null) { _db = db; _cfg = cfg; }

    private string Id(string key) => DeterministicGuid.For($"{_tenant}:onco:{key}");

    private OncoTotals T(string entity) { if (!_r.Totals.TryGetValue(entity, out var t)) _r.Totals[entity] = t = new OncoTotals(); return t; }

    private void Row(string entity, string key, string action, string? reason = null)
    {
        if (_r.Rows.Count < MaxReportRows || action == "ERROR") _r.Rows.Add(new OncoReportRow(entity, key, action, reason)); else _r.RowsTruncated = true;
    }

    /// <summary>Звіт за планом без звернення до БД (сухий аналіз файлів).</summary>
    public static OncoImportReport Analyze(OncoPackage? local, OncoPackage? ehealth, bool observationTests = true)
    {
        var plan = OncoImportPlanner.Build(local, ehealth, observationTests);
        var r = StartReport(plan, local, ehealth, true);
        r.Status = "ANALYZED";
        void Planned(string entity, int n) { var t = new OncoTotals { Total = n, Created = n }; r.Totals[entity] = t; }
        Planned("methods", plan.Methods.Count); Planned("biomaterials", plan.Biomaterials.Count); Planned("tubes", plan.Tubes.Count); Planned("analyzers", plan.Analyzers.Count);
        Planned("tests", plan.Tests.Count); Planned("profiles", plan.Profiles.Count); Planned("profile_items", plan.Profiles.Values.Sum(p => p.Items.Count));
        Planned("reference_layers", plan.Layers.Count); Planned("analyzer_parameters", plan.Params.Count);
        FillRejects(plan, r);
        return r;
    }

    private static OncoImportReport StartReport(OncoPlan plan, OncoPackage? local, OncoPackage? ehealth, bool dryRun)
    {
        var r = new OncoImportReport { DryRun = dryRun, SourceRows = new(plan.SourceRows), Details = new(plan.Counters), Warnings = plan.Warnings.Take(200).ToList() };
        r.Details["warnings.total"] = plan.Warnings.Count;
        if (local != null) r.Files["local"] = local.Sha256;
        if (ehealth != null) r.Files["ehealth"] = ehealth.Sha256;
        return r;
    }

    private static void FillRejects(OncoPlan plan, OncoImportReport r)
    {
        foreach (var g in plan.Rejects.GroupBy(x => x.Entity))
        {
            var t = r.Totals.TryGetValue(g.Key == "norm" ? "reference_layers" : g.Key switch { "attribute" => "tests", "service" => "profiles", "param" => "analyzer_parameters", "method" => "methods", "observation" => "tests", _ => g.Key + "s" }, out var tt) ? tt : null;
            foreach (var x in g.GroupBy(x => x.Reason)) r.RejectReasons[$"{g.Key}: {x.Key} [{x.First().Severity}]"] = x.Count();
            if (t != null) { t.Rejected += g.Count(); t.Errors += g.Count(x => x.Severity == "ERROR"); }
        }
        foreach (var x in plan.Rejects.Take(MaxReportRows)) r.Rows.Add(new OncoReportRow(x.Entity, x.Key, x.Severity == "ERROR" ? "ERROR" : "SKIP", x.Reason));
        r.RowsTruncated = plan.Rejects.Count > MaxReportRows;
    }

    public async Task<OncoImportReport> RunAsync(OncoPackage? local, OncoPackage? ehealth, OncoImportOptions opt, CancellationToken ct = default)
    {
        if (local == null && ehealth == null) throw new ValidationException("Не передано жодного файлу вивантаження (потрібен local і/або ehealth)");
        _tenant = TenantIds.Require(_db.Tenant.TenantId);
        // довідники Онкоцентру — лише в організацію Онкоцентру (Lab:Onco:TenantId), не в базову організацію стенда
        if (Data.Seed.OncoImportCleanup.OncoTenantId(_cfg) != null && !Data.Seed.OncoImportCleanup.IsOncoTenant(_cfg, _tenant))
            throw new ValidationException("Довідники Онкоцентру імпортуються лише в організацію Онкоцентру");
        var plan = OncoImportPlanner.Build(local, ehealth, opt.ObservationTests);
        _r = StartReport(plan, local, ehealth, opt.DryRun);

        await using var tx = await _db.BeginNestedAsync(ct);
        try
        {
            await ApplyAsync(plan, ct);
            FillRejects(plan, _r);
            if (opt.DryRun) await tx.RollbackAsync(ct); else await tx.CommitAsync(ct);
        }
        catch (Exception ex) when (ex is LisException or DbUpdateException)
        {
            await tx.RollbackAsync(ct);
            _r.Status = "FAILED";
            _r.Rows.Add(new OncoReportRow("run", "", "ERROR", ex is LisException ? ex.Message : "Помилка запису в базу: " + (ex.InnerException?.Message ?? ex.Message)));
        }
        _db.ChangeTracker.Clear();
        return _r;
    }

    private static string Clip(string s, int max) => s.Length <= max ? s : s[..max];

    private async Task ApplyAsync(OncoPlan plan, CancellationToken ct)
    {
        // ---- методики (глобальний довідник)
        var methods = await _db.MethodTypes.ToListAsync(ct);
        var nextMethod = (methods.Count == 0 ? 0 : methods.Max(m => m.Id)) + 1;
        var methodByCode = new Dictionary<string, LabMethodType>(StringComparer.OrdinalIgnoreCase);
        foreach (var pm in plan.Methods.Values)
        {
            var t = T("methods"); t.Total++;
            var hit = methods.FirstOrDefault(x => x.Code.Equals(pm.Code, StringComparison.OrdinalIgnoreCase) || OncoImportPlanner.Fold(x.Name) == OncoImportPlanner.Fold(pm.Name));
            if (hit != null) { methodByCode[pm.Code] = hit; t.Unchanged++; continue; }
            var e = new LabMethodType { Id = nextMethod++, Code = pm.Code, Name = pm.Name };
            _db.MethodTypes.Add(e); methods.Add(e); methodByCode[pm.Code] = e; t.Created++;
        }
        await _db.SaveChangesAsync(ct);

        // ---- біоматеріали й пробірки (глобальні довідники; зіставлення за назвою)
        var bms = await _db.BiomaterialTypes.ToListAsync(ct);
        var nextBm = (bms.Count == 0 ? 0 : bms.Max(b => b.Id)) + 1;
        var bmByFold = new Dictionary<string, LabBiomaterialType>();
        foreach (var pb in plan.Biomaterials)
        {
            var t = T("biomaterials"); t.Total++;
            var hit = bms.FirstOrDefault(x => OncoImportPlanner.Fold(x.Name) == OncoImportPlanner.Fold(pb.Name));
            if (hit == null)
            {
                hit = new LabBiomaterialType { Id = nextBm++, Code = $"ONCO_BM_{pb.SourceId}", Name = pb.Name, StabilityHours = 24 };
                _db.BiomaterialTypes.Add(hit); bms.Add(hit); t.Created++;
            }
            else t.Unchanged++;
            bmByFold[OncoImportPlanner.Fold(pb.Name)] = hit;
        }
        var tubes = await _db.TubeTypes.ToListAsync(ct);
        var nextTube = (tubes.Count == 0 ? 0 : tubes.Max(b => b.Id)) + 1;
        var tubeByFold = new Dictionary<string, LabTubeType>();
        foreach (var pt in plan.Tubes)
        {
            var t = T("tubes"); t.Total++;
            var hit = tubes.FirstOrDefault(x => x.Code.Equals(pt.Code, StringComparison.OrdinalIgnoreCase) || OncoImportPlanner.Fold(x.Name) == OncoImportPlanner.Fold(pt.Name));
            if (hit == null)
            {
                hit = new LabTubeType { Id = nextTube++, Code = pt.Code, Name = pt.Name, ColorCode = pt.ColorCode, VolumeMl = pt.VolumeMl };
                _db.TubeTypes.Add(hit); tubes.Add(hit); t.Created++;
            }
            else t.Unchanged++;
            tubeByFold[OncoImportPlanner.Fold(pt.Name)] = hit;
        }
        await _db.SaveChangesAsync(ct);

        LabBiomaterialType? placeholder = null;
        LabBiomaterialType Placeholder()
        {
            if (placeholder != null) return placeholder;
            placeholder = bms.FirstOrDefault(b => b.Code == "ONCO_UNSPECIFIED");
            if (placeholder == null)
            {
                placeholder = new LabBiomaterialType { Id = nextBm++, Code = "ONCO_UNSPECIFIED", Name = "Не визначено (імпорт Онкоцентру)", StabilityHours = 24 };
                _db.BiomaterialTypes.Add(placeholder); bms.Add(placeholder);
                _r.Details["biomaterials.placeholder_created"] = 1;
            }
            return placeholder;
        }

        // ---- типи аналізаторів і аналізатори
        var types = await _db.AnalyzerTypes.ToListAsync(ct);
        var nextType = (types.Count == 0 ? 0 : types.Max(x => x.Id)) + 1;
        var typeByName = new Dictionary<string, LabAnalyzerType>();
        foreach (var name in plan.Analyzers.Select(a => a.TypeName).Distinct())
        {
            var t = T("analyzer_types"); t.Total++;
            var hit = types.FirstOrDefault(x => AnalyzerProfileCatalog.NormalizeCode(x.Code) == AnalyzerProfileCatalog.NormalizeCode(name) || OncoImportPlanner.Fold(x.Name) == OncoImportPlanner.Fold(name));
            if (hit == null)
            {
                var proto = plan.Analyzers.First(a => a.TypeName == name).Protocol;
                var profile = AnalyzerProfileCatalog.Default.GetByCode(name);
                hit = new LabAnalyzerType
                {
                    Id = nextType++, Code = name, Name = Clip(name, 256), Manufacturer = profile?.Manufacturer, Category = profile?.Category ?? "OTHER",
                    ExchType = Clip(profile?.ExchType ?? (proto == "HL7" ? "HL7" : "ASTM"), 16),
                    OrderTemplate = profile?.OrderTemplate ?? (proto == "HL7" ? "HL7_ORM" : "ASTM_GENERIC"), ParserKind = profile?.ParserKind ?? (proto == "HL7" ? "HL7_ORU" : "ASTM_GENERIC")
                };
                _db.AnalyzerTypes.Add(hit); types.Add(hit); t.Created++;
            }
            else t.Unchanged++;
            typeByName[name] = hit;
        }
        await _db.SaveChangesAsync(ct);

        var analyzers = await _db.Analyzers.ToDictionaryAsync(a => a.Code, StringComparer.OrdinalIgnoreCase, ct);
        var analyzerId = new Dictionary<string, string>();
        foreach (var pa in plan.Analyzers)
        {
            var t = T("analyzers"); t.Total++;
            var id = Id("analyzer:" + pa.Code);
            if (analyzers.TryGetValue(pa.Code, out var ex))
            {
                if (ex.Id == id) { analyzerId[pa.Code] = ex.Id; t.Unchanged++; }
                else { t.Foreign++; Row("analyzers", pa.Code, "FOREIGN", "Аналізатор із таким кодом уже є й створений не імпортом — не змінено, коди приладів для нього не створюються"); }
                continue;
            }
            var a = new LabAnalyzer
            {
                Id = id, Code = pa.Code, Name = pa.Name, AnalyzerTypeId = typeByName[pa.TypeName].Id, ConnectionMode = pa.Mode, ComPort = pa.Mode == "COM" ? pa.ComPort : null,
                TcpHost = pa.Mode == "TCP" ? pa.Host : null, TcpPort = pa.Mode == "TCP" ? pa.TcpPort : null, BaudRate = pa.BaudRate, DataBits = pa.DataBits, Parity = pa.Parity, StopBits = pa.StopBits, IsActive = pa.IsActive
            };
            _db.Analyzers.Add(a); analyzers[pa.Code] = a; analyzerId[pa.Code] = id; t.Created++;
        }
        await _db.SaveChangesAsync(ct);

        // ---- показники -> lab_test_definition
        var tests = await _db.Tests.ToDictionaryAsync(x => x.Code, StringComparer.OrdinalIgnoreCase, ct);
        var testId = new Dictionary<string, string>();
        var ownTests = new HashSet<string>();
        foreach (var pt in plan.Tests.Values)
        {
            var t = T("tests"); t.Total++;
            var id = Id("test:" + pt.Code);
            var methodId = pt.MethodCode != null && methodByCode.TryGetValue(pt.MethodCode, out var mt) ? mt.Id : (int?)null;
            var bm = pt.BiomaterialName != null && bmByFold.TryGetValue(OncoImportPlanner.Fold(pt.BiomaterialName), out var b) ? b : null;
            if (tests.TryGetValue(pt.Code, out var ex))
            {
                testId[pt.Code] = ex.Id;
                if (ex.Id != id) { t.Foreign++; Row("tests", pt.Code, "FOREIGN", "Показник із таким кодом уже є й створений не імпортом — не змінено (до послуг прив'язується, норми й коди приладів не додаються)"); continue; }
                if (ex.RecordState == RecordStates.Deleted) { t.Foreign++; Row("tests", pt.Code, "FOREIGN", "Показник у кошику — відновіть його або видаліть остаточно"); continue; }
                ownTests.Add(pt.Code);
                var optionsJson = pt.Options.Count == 0 ? null : JsonSerializer.Serialize(pt.Options);
                var changed = ex.Name != pt.Name || ex.Unit != pt.Unit || ex.ResultType != pt.ResultType || ex.DropdownOptionsJson != optionsJson || ex.Category != pt.Category
                              || (pt.MethodCode != null && ex.MethodCode != pt.MethodCode) || (pt.LoincCode != null && ex.LoincCode != pt.LoincCode);
                if (!changed) { t.Unchanged++; continue; }
                if (ex.Unit != pt.Unit) ex.UnitId = null;
                ex.Name = pt.Name; ex.Unit = pt.Unit; ex.ResultType = pt.ResultType; ex.DropdownOptionsJson = optionsJson; ex.Category = pt.Category;
                if (pt.MethodCode != null) { ex.MethodCode = pt.MethodCode; ex.MethodId = methodId; }
                if (pt.LoincCode != null) ex.LoincCode = pt.LoincCode;
                ex.ModifiedOn = DateTime.UtcNow; t.Updated++;
                continue;
            }
            var e = new LabTestDefinition
            {
                Id = id, Code = pt.Code, Name = pt.Name, Unit = pt.Unit, DecimalPlaces = pt.DecimalPlaces, ResultType = pt.ResultType, DropdownOptions = pt.Options, Category = pt.Category,
                LoincCode = pt.LoincCode, MethodCode = pt.MethodCode, MethodId = methodId, BiomaterialTypeId = (bm ?? Placeholder()).Id, IsActive = true
            };
            _db.Tests.Add(e); tests[pt.Code] = e; testId[pt.Code] = id; ownTests.Add(pt.Code); t.Created++;
        }
        await _db.SaveChangesAsync(ct);

        // ---- одиниці виміру показників і норм (довідник одиниць; нові одиниці створюються так само, як при ручному введенні)
        foreach (var pt in plan.Tests.Values.Where(p => ownTests.Contains(p.Code)))
        {
            var e = tests[pt.Code];
            if (e.UnitId == null && !string.IsNullOrWhiteSpace(e.Unit)) { var u = await UnitCatalog.ResolveOrCreateAsync(_db, e.Unit); await _db.SaveChangesAsync(ct); e.UnitId = u.Id; }
        }
        await _db.SaveChangesAsync(ct);

        // ---- послуги -> lab_test_profile
        var profiles = await _db.Profiles.ToDictionaryAsync(x => x.Code, StringComparer.OrdinalIgnoreCase, ct);
        var catalog = await _db.ServiceCatalog.AsNoTracking().Select(c => new { c.Id, c.Code, c.EhealthId }).ToListAsync(ct);
        var profileId = new Dictionary<string, string>();
        foreach (var pp in plan.Profiles.Values)
        {
            var t = T("profiles"); t.Total++;
            var id = Id("profile:" + pp.Code);
            var bm = pp.BiomaterialName != null && bmByFold.TryGetValue(OncoImportPlanner.Fold(pp.BiomaterialName), out var b) ? b : null;
            var tube = pp.TubeName != null && tubeByFold.TryGetValue(OncoImportPlanner.Fold(pp.TubeName), out var tb) ? tb : null;
            var cat = pp.EhealthCode == null ? null : catalog.FirstOrDefault(c => string.Equals(c.Code, pp.EhealthCode, StringComparison.OrdinalIgnoreCase)) ?? catalog.FirstOrDefault(c => c.EhealthId != null && pp.EhealthIds.Contains(c.EhealthId));
            if (profiles.TryGetValue(pp.Code, out var ex))
            {
                if (ex.Id != id || ex.RecordState == RecordStates.Deleted) { t.Foreign++; Row("profiles", pp.Code, "FOREIGN", "Послуга з таким кодом уже є й створена не імпортом (або в кошику) — не змінено, склад не додається"); continue; }
                profileId[pp.Code] = ex.Id;
                var changed = ex.Name != pp.Name || ex.Category != pp.Category || ex.IsActive != pp.IsActive || (cat != null && ex.EhealthServiceCatalogServiceId == null) || (pp.TurnaroundHours.HasValue && ex.TurnaroundHours != pp.TurnaroundHours);
                if (changed)
                {
                    ex.Name = pp.Name; ex.Category = pp.Category; ex.IsActive = pp.IsActive; ex.ModifiedOn = DateTime.UtcNow;
                    if (cat != null && ex.EhealthServiceCatalogServiceId == null) ex.EhealthServiceCatalogServiceId = cat.Id;
                    if (pp.TurnaroundHours.HasValue) ex.TurnaroundHours = pp.TurnaroundHours.Value;
                    t.Updated++;
                }
                else t.Unchanged++;
                continue;
            }
            var e = new LabTestProfile
            {
                Id = id, Code = pp.Code, Name = pp.Name, Category = pp.Category, IsActive = pp.IsActive, TurnaroundHours = pp.TurnaroundHours ?? 24, FastingRequired = false,
                DefaultBiomaterialTypeId = bm?.Id, DefaultTubeTypeId = tube?.Id, EhealthServiceCatalogServiceId = cat?.Id
            };
            _db.Profiles.Add(e); profiles[pp.Code] = e; profileId[pp.Code] = id; t.Created++;
            if (pp.EhealthCode != null && cat == null) Row("profiles", pp.Code, "NOTE", "Послугу не знайдено в каталозі ehe_service_catalog_service — зв'язок з еЗОЗ не встановлено");
        }
        await _db.SaveChangesAsync(ct);

        var pids = profileId.Values.ToList();
        var haveItems = (await _db.ProfileItems.AsNoTracking().Where(i => pids.Contains(i.ProfileId)).Select(i => new { i.ProfileId, i.TestId }).ToListAsync(ct)).Select(i => (i.ProfileId, i.TestId)).ToHashSet();
        foreach (var pp in plan.Profiles.Values.Where(p => profileId.ContainsKey(p.Code)))
            foreach (var it in pp.Items)
            {
                var t = T("profile_items"); t.Total++;
                var pid = profileId[pp.Code]; var tid = testId[it.TestCode];
                if (!haveItems.Add((pid, tid))) { t.Unchanged++; continue; }
                _db.ProfileItems.Add(new LabTestProfileItem { Id = Id($"pitem:{pp.Code}:{it.TestCode}"), ProfileId = pid, TestId = tid, DisplayOrder = it.Order, IsRequired = true, IsDefaultSelected = true });
                t.Created++;
            }
        await _db.SaveChangesAsync(ct);

        // ---- норми -> lab_reference_layer
        var haveLayers = (await _db.ReferenceLayers.AsNoTracking().Select(l => l.Id).ToListAsync(ct)).ToHashSet();
        foreach (var pl in plan.Layers.Values)
        {
            var t = T("reference_layers"); t.Total++;
            if (!ownTests.Contains(pl.TestCode)) { t.Foreign++; continue; }
            var id = Id("layer:" + pl.Key);
            if (!haveLayers.Add(id)) { t.Unchanged++; continue; }
            var test = tests[pl.TestCode];
            var layer = new LabReferenceLayer
            {
                Id = id, TestId = test.Id, TestCode = pl.TestCode, MethodCode = pl.MethodCode, MethodName = pl.MethodName, LayerType = pl.LayerType, PriorityOrder = pl.Priority, NormName = pl.NormName,
                Gender = pl.Gender, IsGender = pl.IsGender, AgeUnit = pl.AgeUnit, AgeFrom = pl.AgeFrom, AgeTo = pl.AgeTo, IsAge = pl.IsAge, NormLow = pl.Low, NormHigh = pl.High, CritLow = pl.CritLow, CritHigh = pl.CritHigh,
                NormText = pl.NormText, Unit = pl.Unit, AnalyzerCode = pl.AnalyzerCode, Dilution = pl.Dilution, Source = OncoImportPlanner.Source
            };
            if (pl.Unit != null && string.Equals(pl.Unit, test.Unit, StringComparison.OrdinalIgnoreCase)) layer.UnitId = test.UnitId;
            else if (!string.IsNullOrWhiteSpace(pl.Unit)) { var u = await UnitCatalog.ResolveOrCreateAsync(_db, pl.Unit); await _db.SaveChangesAsync(ct); layer.UnitId = u.Id; layer.Unit = u.Name; }
            _db.ReferenceLayers.Add(layer); t.Created++;
        }
        await _db.SaveChangesAsync(ct);

        // ---- коди параметрів приладів -> lab_analyzer_parameter_map
        var haveMaps = (await _db.AnalyzerParameters.AsNoTracking().Select(m => new { m.AnalyzerId, m.AnalyzerCode }).ToListAsync(ct)).Select(m => (m.AnalyzerId, m.AnalyzerCode)).ToHashSet();
        foreach (var pm in plan.Params)
        {
            var t = T("analyzer_parameters"); t.Total++;
            if (!analyzerId.TryGetValue(pm.AnalyzerCode, out var aid)) { t.Foreign++; continue; }
            if (!haveMaps.Add((aid, pm.ParamCode))) { t.Unchanged++; continue; }
            _db.AnalyzerParameters.Add(new LabAnalyzerParameterMap { Id = Id($"pmap:{pm.AnalyzerCode}:{pm.ParamCode}"), AnalyzerId = aid, AnalyzerCode = pm.ParamCode, TestCode = pm.TestCode, MethodCode = pm.MethodCode == "" ? null : pm.MethodCode });
            t.Created++;
        }
        await _db.SaveChangesAsync(ct);
    }
}
