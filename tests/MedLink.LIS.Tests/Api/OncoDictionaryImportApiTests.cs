// Імпорт довідників Онкоцентру в БД організації: створення, ідемпотентність, dry-run, чужі записи, помилкові рядки, ендпоїнт і права.
using System.Net;
using System.Net.Http.Headers;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services.Integ.Onco;
using Microsoft.EntityFrameworkCore;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class OncoDictionaryImportApiTests
{
    private readonly LisApiFactory _f;
    public OncoDictionaryImportApiTests(LisApiFactory f) => _f = f;

    private Task<OncoImportReport> Run(OncoPackage? local, OncoPackage? eh, bool dryRun, bool observationTests = true) =>
        _f.InTenantAsync(db => new OncoDictionaryImportService(db).RunAsync(local, eh, new OncoImportOptions { DryRun = dryRun, ObservationTests = observationTests }));

    [Fact]
    public async Task Import_creates_tests_profiles_norms_analyzers_and_parameter_codes_with_loinc()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        var report = await Run(OncoImportFixture.Local(s), OncoImportFixture.Ehealth(s), dryRun: false);

        Assert.Equal("DONE", report.Status);
        Assert.False(report.DryRun);
        Assert.Equal(2, report.Totals["analyzers"].Created);
        Assert.Equal(7, report.Totals["tests"].Created);   // ALT, ALT_102, ONCO_A…, KOLIR, TP + 2 показники зі спостережень
        await _f.InTenantAsync(async db =>
        {
            // показник із нормами й кодом приладу
            var alt = await db.Tests.SingleAsync(t => t.Code == $"ALT{s}");
            Assert.Equal(("U/L", "NUMERIC", "Аланінамінотрансфераза"), (alt.Unit, alt.ResultType, alt.Name));
            Assert.NotNull(alt.UnitId);
            Assert.Equal($"Respons 940 {s}", alt.MethodCode);
            Assert.NotNull(alt.MethodId);
            var layers = await db.ReferenceLayers.Where(l => l.TestCode == $"ALT{s}").ToListAsync();
            Assert.Equal(3, layers.Count);
            Assert.All(layers, l => { Assert.Equal(alt.Id, l.TestId); Assert.Equal("ALT", l.AnalyzerCode); Assert.Equal(OncoImportPlanner.Source, l.Source); });
            var age = layers.Single(l => l.IsAge);
            Assert.Equal(("DEMOGRAPHIC", 40.0, 49.0, 500.0), (age.LayerType, age.AgeFrom, age.AgeTo, age.CritHigh!.Value));
            Assert.Equal("M", layers.Single(l => l.IsGender).Gender);

            var analyzer = await db.Analyzers.SingleAsync(a => a.Name == $"Respons 940 {s}");
            Assert.Equal(("COM", "COM3", 19200), (analyzer.ConnectionMode, analyzer.ComPort, analyzer.BaudRate));
            var map = await db.AnalyzerParameters.SingleAsync(m => m.AnalyzerId == analyzer.Id);
            Assert.Equal(("ALT", $"ALT{s}", $"Respons 940 {s}"), (map.AnalyzerCode, map.TestCode, map.MethodCode));
            var hl7 = await db.Analyzers.Include(a => a.AnalyzerType).SingleAsync(a => a.Name == $"Mindray HL7 {s}");
            Assert.Equal(("TCP", 7118, "HL7", "HL7_ORU"), (hl7.ConnectionMode, hl7.TcpPort!.Value, hl7.AnalyzerType!.ExchType, hl7.AnalyzerType.ParserKind));

            // послуга з порядком складників, біоматеріалом і пробіркою
            var profile = await db.Profiles.Include(p => p.Items).SingleAsync(p => p.Code == $"ONCO_S{b + 1}");
            Assert.Equal(new[] { $"ALT{s}", $"ALT{s}_{b + 102}", $"ONCO_A{b + 103}" }, profile.Items.OrderBy(i => i.DisplayOrder).Select(i => db.Tests.Single(t => t.Id == i.TestId).Code));
            Assert.NotNull(profile.DefaultBiomaterialTypeId);
            Assert.NotNull(profile.DefaultTubeTypeId);
            Assert.Equal("#FF0000", (await db.TubeTypes.SingleAsync(t => t.Id == profile.DefaultTubeTypeId)).ColorCode);

            // eHealth: показник з однозначним LOINC і показники зі спостережень
            Assert.Equal("2885-2", (await db.Tests.SingleAsync(t => t.Code == $"TP{s}")).LoincCode);
            var obs = await db.Tests.SingleAsync(t => t.Code == $"{s}-1");
            Assert.Equal(("DROPDOWN", $"{s}-1"), (obs.ResultType, obs.LoincCode));
            Assert.Equal(new[] { "позитивний", "негативний" }, obs.DropdownOptions);
            Assert.Equal(2, (await db.Profiles.Include(p => p.Items).SingleAsync(p => p.Code == $"B{s}2")).Items.Count);
            Assert.Equal($"A{s}1", (await db.Profiles.SingleAsync(p => p.Code == $"A{s}1")).Code);
            return 0;
        });
    }

    [Fact]
    public async Task Rows_with_errors_are_reported_and_the_rest_is_imported()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        var report = await Run(OncoImportFixture.Local(s), null, dryRun: false);

        Assert.Equal("DONE", report.Status);
        Assert.Contains(report.Rows, r => r.Action == "ERROR" && r.Entity == "norm" && r.Key == "1008");
        Assert.Contains(report.Rows, r => r.Action == "ERROR" && r.Entity == "attribute");
        Assert.Contains(report.Rows, r => r.Action == "SKIP" && r.Entity == "norm" && r.Key == "1005");
        Assert.True(report.Totals["reference_layers"].Rejected >= 3);
        Assert.True(report.Totals["profiles"].Errors >= 1);
        await _f.InTenantAsync(async db => { Assert.Equal(1, await db.Layers($"ONCO_A{b + 103}")); return 0; });
    }

    [Fact]
    public async Task Rerun_is_idempotent_and_updates_only_what_changed_in_the_source()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        await Run(OncoImportFixture.Local(s), OncoImportFixture.Ehealth(s), dryRun: false);
        var before = await _f.InTenantAsync(async db => new[] { await db.Tests.CountAsync(), await db.Profiles.CountAsync(), await db.ProfileItems.CountAsync(), await db.ReferenceLayers.CountAsync(), await db.Analyzers.CountAsync(), await db.AnalyzerParameters.CountAsync(), await db.MethodTypes.CountAsync() });

        var again = await Run(OncoImportFixture.Local(s), OncoImportFixture.Ehealth(s), dryRun: false);
        Assert.Equal("DONE", again.Status);
        foreach (var (entity, t) in again.Totals) Assert.True(t.Created == 0 && t.Updated == 0, $"{entity}: повторний запуск створив {t.Created} / оновив {t.Updated}");
        Assert.Equal(before, await _f.InTenantAsync(async db => new[] { await db.Tests.CountAsync(), await db.Profiles.CountAsync(), await db.ProfileItems.CountAsync(), await db.ReferenceLayers.CountAsync(), await db.Analyzers.CountAsync(), await db.AnalyzerParameters.CountAsync(), await db.MethodTypes.CountAsync() }));

        // змінилась назва показника в джерелі -> оновлено рівно один запис, нічого не продубльовано
        var changed = await Run(OncoImportFixture.Local(s, altName: "АЛТ (змінена назва)"), OncoImportFixture.Ehealth(s), dryRun: false);
        Assert.Equal(2, changed.Totals["tests"].Updated);   // ALT і ALT_102 мають ту саму назву
        Assert.Equal(0, changed.Totals["tests"].Created);
        await _f.InTenantAsync(async db => { Assert.Equal("АЛТ (змінена назва)", (await db.Tests.SingleAsync(t => t.Code == $"ALT{s}")).Name); return 0; });
    }

    [Fact]
    public async Task Dry_run_reports_the_same_numbers_but_persists_nothing()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        var dry = await Run(OncoImportFixture.Local(s), OncoImportFixture.Ehealth(s), dryRun: true);
        Assert.True(dry.DryRun);
        Assert.Equal("DONE", dry.Status);
        Assert.True(dry.Totals["tests"].Created > 0 && dry.Totals["reference_layers"].Created > 0);
        await _f.InTenantAsync(async db =>
        {
            Assert.False(await db.Tests.AnyAsync(t => t.Code == $"ALT{s}"));
            Assert.False(await db.Profiles.AnyAsync(p => p.Code == $"B{s}2"));
            Assert.False(await db.Analyzers.AnyAsync(a => a.Name == $"Respons 940 {s}"));
            Assert.False(await db.MethodTypes.AnyAsync(m => m.Code == $"Respons 940 {s}"));
            Assert.False(await db.BiomaterialTypes.AnyAsync(b => b.Name == $"Сироватка {s}"));
            return 0;
        });

        var real = await Run(OncoImportFixture.Local(s), OncoImportFixture.Ehealth(s), dryRun: false);
        foreach (var (entity, t) in dry.Totals) Assert.Equal((t.Created, t.Unchanged, t.Foreign), (real.Totals[entity].Created, real.Totals[entity].Unchanged, real.Totals[entity].Foreign));
    }

    [Fact]
    public async Task Existing_records_not_created_by_the_import_are_left_untouched()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        var bm = await _f.InTenantAsync(db => db.BiomaterialTypes.Select(b => b.Id).FirstAsync());
        await _f.InTenantAsync(async db =>
        {
            db.Tests.Add(new LabTestDefinition { Code = $"ALT{s}", Name = "Власна АЛТ лабораторії", Unit = "mkat/L", BiomaterialTypeId = bm });
            db.Profiles.Add(new LabTestProfile { Code = $"ONCO_S{b + 1}", Name = "Власна послуга" });
            await db.SaveChangesAsync();
            return 0;
        });

        var report = await Run(OncoImportFixture.Local(s), null, dryRun: false);

        Assert.Equal("DONE", report.Status);
        Assert.Equal(1, report.Totals["tests"].Foreign);
        Assert.Equal(1, report.Totals["profiles"].Foreign);
        Assert.Contains(report.Rows, r => r.Action == "FOREIGN" && r.Key == $"ALT{s}");
        await _f.InTenantAsync(async db =>
        {
            Assert.Equal("Власна АЛТ лабораторії", (await db.Tests.SingleAsync(t => t.Code == $"ALT{s}")).Name);
            Assert.Equal("Власна послуга", (await db.Profiles.SingleAsync(p => p.Code == $"ONCO_S{b + 1}")).Name);
            Assert.False(await db.ReferenceLayers.AnyAsync(l => l.TestCode == $"ALT{s}"));   // норми чужого показника не додаються
            Assert.True(await db.Tests.AnyAsync(t => t.Code == $"ALT{s}_{b + 102}"));
            return 0;
        });
    }

    [Fact]
    public async Task Observation_tests_option_controls_import_of_attribute_less_ehealth_services()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        var report = await Run(null, OncoImportFixture.Ehealth(s), dryRun: false, observationTests: false);
        Assert.Equal(0, report.Totals["profile_items"].Total - report.Totals["profile_items"].Created);
        await _f.InTenantAsync(async db =>
        {
            Assert.Equal(0, await db.Profiles.Where(p => p.Code == $"B{s}2").SelectMany(p => p.Items).CountAsync());
            Assert.False(await db.Tests.AnyAsync(t => t.Code == $"{s}-1"));
            return 0;
        });
    }

    [Fact]
    public async Task Endpoint_runs_a_dry_run_for_the_admin_and_applies_with_dryRun_false_and_is_closed_to_others()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        MultipartFormDataContent Body()
        {
            var form = new MultipartFormDataContent();
            var local = new ByteArrayContent(OncoImportFixture.LocalJson(s)); local.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            var eh = new ByteArrayContent(OncoImportFixture.EhealthJson(s)); eh.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            form.Add(local, "local", "local.json"); form.Add(eh, "ehealth", "ehealth.json");
            return form;
        }
        var admin = _f.As(DemoDataSeeder.Admin);

        var dry = await Json(await admin.PostAsync("/api/v1/lab/dictionaries/import/onco", Body()));   // dryRun за замовчуванням
        Assert.True(dry["dryRun"]!.GetValue<bool>());
        Assert.True(dry["totals"]!["tests"]!["created"]!.GetValue<int>() > 0);
        await _f.InTenantAsync(async db => { Assert.False(await db.Tests.AnyAsync(t => t.Code == $"ALT{s}")); return 0; });

        var applied = await Json(await admin.PostAsync("/api/v1/lab/dictionaries/import/onco?dryRun=false", Body()));
        Assert.False(applied["dryRun"]!.GetValue<bool>());
        await _f.InTenantAsync(async db => { Assert.True(await db.Tests.AnyAsync(t => t.Code == $"ALT{s}")); return 0; });
        var audit = (await Json(await admin.GetAsync("/api/v1/lab/audit?action=ONCO_IMPORT_APPLY&pageSize=10"))).ToJsonString();
        Assert.Contains("ONCO_IMPORT_APPLY", audit);

        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).PostAsync("/api/v1/lab/dictionaries/import/onco", Body())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/v1/lab/dictionaries/import/onco", new MultipartFormDataContent())).StatusCode);
    }
}

internal static class OncoTestDbExtensions
{
    public static Task<int> Layers(this MedLink.LIS.Api.Data.LisDbContext db, string testCode) => db.ReferenceLayers.CountAsync(l => l.TestCode == testCode);
}
