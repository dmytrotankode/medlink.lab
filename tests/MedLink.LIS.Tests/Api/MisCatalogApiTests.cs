using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class MisCatalogApiTests
{
    private const string Lab = "/api/v1/lab";
    private const string Dict = "/api/v1/lab/dictionaries";
    private readonly LisApiFactory _f;
    public MisCatalogApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Technician => _f.As(DemoDataSeeder.Technician);
    private HttpClient Registrar => _f.As(DemoDataSeeder.Registrar);
    private HttpClient Courier => _f.As(DemoDataSeeder.Courier);

    private sealed record Setup(string Prefix, string TestA, string TestB, string TestC, string Profile, string ProfileId, string Analyzer1, string Analyzer1Code, string Analyzer2, string Analyzer2Code, string Iv1, string Iv2);

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode?> Problem(HttpResponseMessage r, HttpStatusCode expected)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == expected, $"Очікувано {(int)expected}, отримано {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
    }

    private static async Task Denied(HttpResponseMessage r, string operationName)
    {
        var body = await Problem(r, HttpStatusCode.Forbidden);
        Assert.Contains("«" + ApplicationOperations.GetDeclaredOperations().Single(o => o.OperationName == operationName).OperationCaption + "»", body!["detail"]!.GetValue<string>());
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private async Task InTenantAsync(string tenantId, Func<LisDbContext, Task> write)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () => { await write(db); await db.SaveChangesAsync(); });
    }

    private async Task<T> ReadInTenantAsync<T>(string tenantId, Func<LisDbContext, Task<T>> read)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, () => read(db));
    }

    private static async Task CreateTestAsync(HttpClient admin, string code, string name)
    {
        var biomaterial = (await Json(await admin.GetAsync($"{Dict}/biomaterials?pageSize=1")))["items"]![0]!["id"]!.GetValue<int>();
        var tube = (await Json(await admin.GetAsync($"{Dict}/tube-types?pageSize=1")))["items"]![0]!["id"]!.GetValue<int>();
        await Json(await admin.PostAsJsonAsync($"{Dict}/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code, name, unit = "г/л", biomaterialTypeId = biomaterial, tubeTypeId = tube, category = "HEMATOLOGY", price = 90.0 }));
    }

    private static async Task<string> CreateAnalyzerAsync(HttpClient admin, string code, int tcpPort, params (string AnalyzerCode, string TestCode)[] map)
    {
        var analyzerType = (await Json(await admin.GetAsync($"{Dict}/analyzer-types?pageSize=1")))["items"]![0]!["id"]!.GetValue<int>();
        var analyzer = await Json(await admin.PostAsJsonAsync($"{Lab}/analyzers", new
        {
            code, name = "Аналізатор " + code, analyzerTypeId = analyzerType, tcpHost = "127.0.0.1", tcpPort,
            parameterMap = map.Select(m => new { analyzerCode = m.AnalyzerCode, testCode = m.TestCode }).ToArray()
        }));
        return S(analyzer["id"]);
    }

    private async Task<Setup> SetupAsync(string prefix, int port, string iv1Id, string iv2Id)
    {
        var admin = Admin;
        string a = prefix + "HGB", b = prefix + "WBC", c = prefix + "ESR";
        await CreateTestAsync(admin, a, "Гемоглобін " + prefix);
        await CreateTestAsync(admin, b, "Лейкоцити " + prefix);
        await CreateTestAsync(admin, c, "Швидкість осідання еритроцитів " + prefix);
        var profile = await Json(await admin.PostAsJsonAsync($"{Dict}/profiles", new
        {
            code = prefix + "PROF", name = "Загальний аналіз крові " + prefix, category = "Гематологія",
            items = new object[] { new { testCode = a, isRequired = true }, new { testCode = b, isRequired = false } }
        }));
        var an1Code = prefix + "AN1";
        var an2Code = prefix + "AN2";
        var an1 = await CreateAnalyzerAsync(admin, an1Code, port, (prefix + "-H", a), (prefix + "-W", b));
        var an2 = await CreateAnalyzerAsync(admin, an2Code, port + 1, (prefix + "-H2", a));
        await InTenantAsync(_f.TenantId, db =>
        {
            db.Interventions.Add(new LabEhealthIntervention { Id = iv1Id, Code = prefix + "-IV1", Name = "Загальний аналіз крові розгорнутий " + prefix, Category = "laboratory_procedure", SourceVersion = "2026.11" });
            db.Interventions.Add(new LabEhealthIntervention { Id = iv2Id, Code = prefix + "-IV2", Name = "Швидкість осідання еритроцитів " + prefix, Category = "laboratory_procedure", SourceVersion = "2026.11" });
            return Task.CompletedTask;
        });
        return new Setup(prefix, a, b, c, prefix + "PROF", S(profile["id"]), an1, an1Code, an2, an2Code, prefix + "-IV1", prefix + "-IV2");
    }

    private async Task<string> PendingTestOnAnalyzerAsync(string testCode, string analyzerId, string lastName)
    {
        var patient = await Json(await Admin.PostAsJsonAsync($"{Lab}/patients", new { lastName, firstName = "Маршрут", birthDate = "1979-03-14", gender = "M" }));
        var order = await Json(await Admin.PostAsJsonAsync($"{Lab}/orders", new { patientId = S(patient["id"]), testIds = new[] { testCode } }));
        var orderTestId = S(order["tests"]!.AsArray().First(t => S(t!["testCode"]) == testCode)!["id"]);
        await InTenantAsync(_f.TenantId, async db =>
        {
            var t = await db.OrderTests.FirstAsync(x => x.Id == orderTestId);
            t.AssignedAnalyzerId = analyzerId;
        });
        return orderTestId;
    }

    [Fact]
    public async Task Interventions_are_mapped_by_the_admin_with_readiness_suggestions_coverage_and_sync_and_stay_in_their_tenant()
    {
        var s = await SetupAsync("G25I", 6101, "0c250000-0000-4000-8000-000000000101", "0c250000-0000-4000-8000-000000000102");
        var other = await _f.CreateTenantAsync();
        var otherAdmin = await _f.AsAsync(other);
        await InTenantAsync(other.TenantId, db =>
        {
            db.Interventions.Add(new LabEhealthIntervention { Id = "0c250000-0000-4000-8000-000000000103", Code = "G25I-OTHER", Name = "Інтервенція іншого тенанта", Category = "laboratory_procedure" });
            return Task.CompletedTask;
        });

        var list = await Json(await Technician.GetAsync($"{Lab}/interventions?search=G25I"));
        Assert.Equal(Readiness.Unmapped, S(list["items"]!.AsArray().First(i => S(i!["code"]) == s.Iv1)!["readiness"]));
        Assert.DoesNotContain(list["items"]!.AsArray(), i => S(i!["code"]) == "G25I-OTHER");
        await Denied(await Registrar.GetAsync($"{Lab}/interventions"), nameof(ApplicationOperations.MisCatalogRead));

        var suggest = await Json(await Doctor.GetAsync($"{Lab}/intervention-map/suggest?interventionId={s.Iv1}"));
        Assert.Contains(suggest.AsArray(), p => S(p!["code"]) == s.Profile);

        await Denied(await Doctor.PostAsJsonAsync($"{Lab}/intervention-map", new { interventionId = s.Iv1, profileId = s.Profile }), nameof(ApplicationOperations.InterventionMapEdit));
        var map = await Json(await Admin.PostAsJsonAsync($"{Lab}/intervention-map", new { interventionId = s.Iv1, profileId = s.Profile, indicatorSelectionMode = SelectionModes.Selectable }));
        var mapId = S(map["id"]);
        Assert.Equal(Readiness.Ready, S(map["readiness"]));
        var read = await Json(await Technician.GetAsync($"{Lab}/intervention-map/{mapId}"));
        Assert.Equal(s.Profile, S(read["profileCode"]));
        Assert.Equal(s.Iv1, S(read["interventionCode"]));
        await Problem(await Admin.PostAsJsonAsync($"{Lab}/intervention-map", new { interventionId = s.Iv1, profileId = s.Profile }), HttpStatusCode.Conflict);
        await Problem(await Admin.PostAsJsonAsync($"{Lab}/intervention-map", new { interventionId = s.Iv2, indicatorSelectionMode = "WRONG", testIds = new[] { s.TestC } }), HttpStatusCode.BadRequest);

        var setMap = await Json(await Admin.PostAsJsonAsync($"{Lab}/intervention-map", new { interventionId = s.Iv2, testIds = new[] { s.TestC }, indicatorSelectionMode = SelectionModes.Fixed }));
        Assert.Equal(Readiness.NoEquipment, S(setMap["readiness"]));
        var partial = await Json(await Admin.PutAsJsonAsync($"{Lab}/intervention-map/{S(setMap["id"])}", new { interventionId = s.Iv2, testIds = new[] { s.TestC, s.TestA }, indicatorSelectionMode = SelectionModes.Fixed }));
        Assert.Equal(Readiness.Partial, S(partial["readiness"]));
        Assert.Equal(2, partial["tests"]!.AsArray().Count);

        var ready = await Json(await Technician.GetAsync($"{Lab}/interventions?search=G25I&status=READY"));
        Assert.Equal(new[] { s.Iv1 }, ready["items"]!.AsArray().Select(i => S(i!["code"])).ToArray());
        var coverage = await Json(await Doctor.GetAsync($"{Lab}/intervention-map/coverage"));
        Assert.Contains(coverage["problems"]!.AsArray(), p => S(p!["code"]) == s.Iv2 && S(p["readiness"]) == Readiness.Partial);
        Assert.DoesNotContain(coverage["problems"]!.AsArray(), p => S(p!["code"]) == s.Iv1);
        var maps = await Json(await Technician.GetAsync($"{Lab}/intervention-map"));
        Assert.Contains(maps.AsArray(), m => S(m!["interventionCode"]) == s.Iv2);

        await Denied(await Doctor.PostAsync($"{Lab}/interventions/sync", null), nameof(ApplicationOperations.InterventionsSync));
        var sync = await Json(await Admin.PostAsync($"{Lab}/interventions/sync", null));
        Assert.True(sync["synced"]!.GetValue<int>() >= 2);
        var synced = await ReadInTenantAsync(_f.TenantId, db => db.Interventions.AsNoTracking().Where(i => i.Code == s.Iv1).Select(i => i.SyncedOn).SingleAsync());
        Assert.NotNull(synced);
        Assert.Null(await ReadInTenantAsync(other.TenantId, db => db.Interventions.AsNoTracking().Where(i => i.Code == "G25I-OTHER").Select(i => i.SyncedOn).SingleAsync()));

        var otherList = await Json(await otherAdmin.GetAsync($"{Lab}/interventions?search=G25I"));
        Assert.Equal(new[] { "G25I-OTHER" }, otherList["items"]!.AsArray().Select(i => S(i!["code"])).ToArray());
        await Problem(await otherAdmin.GetAsync($"{Lab}/intervention-map/{mapId}"), HttpStatusCode.NotFound);
        await Problem(await otherAdmin.DeleteAsync($"{Lab}/intervention-map/{mapId}"), HttpStatusCode.NotFound);

        await Denied(await Doctor.DeleteAsync($"{Lab}/intervention-map/{mapId}"), nameof(ApplicationOperations.InterventionMapDelete));
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Lab}/intervention-map/{mapId}")).StatusCode);
        var after = await Json(await Technician.GetAsync($"{Lab}/interventions?search=G25I"));
        Assert.Equal(Readiness.Unmapped, S(after["items"]!.AsArray().First(i => S(i!["code"]) == s.Iv1)!["readiness"]));
    }

    [Fact]
    public async Task Analyzer_services_are_prefilled_saved_by_a_doctor_and_switching_one_off_moves_its_queued_tests()
    {
        var s = await SetupAsync("G25S", 6111, "0c250000-0000-4000-8000-000000000111", "0c250000-0000-4000-8000-000000000112");
        var other = await _f.AsAsync(await _f.CreateTenantAsync());

        var prefill = await Json(await Doctor.PostAsync($"{Lab}/analyzers/{s.Analyzer1}/services/prefill", null));
        var suggestion = prefill.AsArray().First(p => S(p!["code"]) == s.Profile)!;
        Assert.Equal(2, suggestion["covered"]!.GetValue<int>());
        await Denied(await Technician.PostAsync($"{Lab}/analyzers/{s.Analyzer1}/services/prefill", null), nameof(ApplicationOperations.AnalyzerServicesPrefill));

        await Denied(await Technician.PutAsJsonAsync($"{Lab}/analyzers/{s.Analyzer1}/services", new[] { new { profileId = s.Profile, isEnabled = true, priority = 1 } }), nameof(ApplicationOperations.AnalyzerServicesEdit));
        await Json(await Doctor.PutAsJsonAsync($"{Lab}/analyzers/{s.Analyzer1}/services", new[] { new { profileId = s.Profile, isEnabled = true, priority = 1, avgTatMinutes = 25 } }));
        await Json(await Doctor.PutAsJsonAsync($"{Lab}/analyzers/{s.Analyzer2}/services", new[] { new { profileId = s.Profile, isEnabled = true, priority = 2 } }));
        var services = await Json(await Technician.GetAsync($"{Lab}/analyzers/{s.Analyzer1}/services"));
        var svc = services["services"]!.AsArray().Single()!;
        Assert.Equal(s.Profile, S(svc["profileCode"]));
        Assert.Equal(25, svc["avgTatMinutes"]!.GetValue<int>());
        Assert.Equal(2, svc["indicators"]!.AsArray().Count(i => i!["performs"]!.GetValue<bool>()));
        Assert.All(svc["indicators"]!.AsArray(), i => Assert.False(i!["requiresDilution"]!.GetValue<bool>()));
        await InTenantAsync(_f.TenantId, async db => (await db.AnalyzerParameters.FirstAsync(p => p.AnalyzerId == s.Analyzer1 && p.TestCode == s.TestA)).RequiresDilution = true);
        var dilution = await Json(await Technician.GetAsync($"{Lab}/analyzers/{s.Analyzer1}/services"));
        Assert.True(dilution["services"]![0]!["indicators"]!.AsArray().First(i => S(i!["code"]) == s.TestA)!["requiresDilution"]!.GetValue<bool>());
        Assert.False(dilution["services"]![0]!["indicators"]!.AsArray().First(i => S(i!["code"]) == s.TestB)!["requiresDilution"]!.GetValue<bool>());
        await Problem(await other.GetAsync($"{Lab}/analyzers/{s.Analyzer1}/services"), HttpStatusCode.NotFound);

        var moving = await PendingTestOnAnalyzerAsync(s.TestA, s.Analyzer1, "Перенаправлений");
        await InTenantAsync(_f.TenantId, async db => (await db.OrderTests.FirstAsync(t => t.Id == moving)).ProfileId = s.ProfileId);
        var queued = await Json(await Technician.GetAsync($"{Lab}/analyzers/{s.Analyzer1}/services"));
        Assert.Equal(1, queued["services"]![0]!["queue"]!.GetValue<int>());

        var dry = await Json(await Doctor.PutAsJsonAsync($"{Lab}/analyzers/{s.Analyzer1}/services?dryRun=true", new[] { new { profileId = s.Profile, isEnabled = false, priority = 1 } }));
        Assert.True(dry["dryRun"]!.GetValue<bool>());
        Assert.Equal(1, dry["affected"]!.GetValue<int>());
        Assert.Equal(s.Analyzer1, await ReadInTenantAsync(_f.TenantId, db => db.OrderTests.AsNoTracking().Where(t => t.Id == moving).Select(t => t.AssignedAnalyzerId).SingleAsync()));

        var off = await Json(await Doctor.PutAsJsonAsync($"{Lab}/analyzers/{s.Analyzer1}/services", new[] { new { profileId = s.Profile, isEnabled = false, priority = 1 } }));
        Assert.Equal(1, off["affected"]!.GetValue<int>());
        Assert.Equal(1, off["rerouted"]![0]!["moved"]!.GetValue<int>());
        var movedTest = await ReadInTenantAsync(_f.TenantId, db => db.OrderTests.AsNoTracking().Where(t => t.Id == moving).Select(t => new { t.AssignedAnalyzerId, t.RoutingStatus, t.RoutedBy }).SingleAsync());
        Assert.Equal(s.Analyzer2, movedTest.AssignedAnalyzerId);
        Assert.Equal(RoutingStatuses.Routed, movedTest.RoutingStatus);
        Assert.Equal("AUTO", movedTest.RoutedBy);
        var log = await ReadInTenantAsync(_f.TenantId, db => db.RoutingLog.AsNoTracking().Where(l => l.OrderTestId == moving && l.Event == RoutingEvents.Reroute).ToListAsync());
        var entry = Assert.Single(log);
        Assert.Equal(s.Analyzer1, entry.FromAnalyzerId);
        Assert.Equal(s.Analyzer2, entry.AnalyzerId);
        Assert.Equal("Послугу вимкнено на приладі", entry.Reason);
        Assert.False((await Json(await Technician.GetAsync($"{Lab}/analyzers/{s.Analyzer1}/services")))["services"]![0]!["isEnabled"]!.GetValue<bool>());

        var stuck = await Json(await Doctor.PutAsJsonAsync($"{Lab}/analyzers/{s.Analyzer2}/services", new[] { new { profileId = s.Profile, isEnabled = false, priority = 2 } }));
        Assert.Equal(1, stuck["rerouted"]![0]!["stuck"]!.GetValue<int>());
        var noEquipment = await ReadInTenantAsync(_f.TenantId, db => db.OrderTests.AsNoTracking().Where(t => t.Id == moving).Select(t => new { t.AssignedAnalyzerId, t.RoutingStatus }).SingleAsync());
        Assert.Null(noEquipment.AssignedAnalyzerId);
        Assert.Equal(RoutingStatuses.NoEquipment, noEquipment.RoutingStatus);
        Assert.Equal(0, await ReadInTenantAsync(_f.TenantId, db => db.AnalyzerServices.CountAsync(x => x.AnalyzerId == s.Analyzer1 && x.IsEnabled)));
    }

    [Fact]
    public async Task Service_matrix_card_csv_import_preview_and_versioned_catalog_for_the_mis_stay_in_their_tenant()
    {
        var s = await SetupAsync("G25M", 6121, "0c250000-0000-4000-8000-000000000121", "0c250000-0000-4000-8000-000000000122");
        var other = await _f.CreateTenantAsync();
        var otherAdmin = await _f.AsAsync(other);
        await Json(await Admin.PostAsJsonAsync($"{Lab}/intervention-map", new { interventionId = s.Iv1, profileId = s.Profile }));
        await Json(await Doctor.PutAsJsonAsync($"{Lab}/analyzers/{s.Analyzer1}/services", new[] { new { profileId = s.Profile, isEnabled = true, priority = 1 } }));
        await InTenantAsync(_f.TenantId, db =>
        {
            db.ServicePackages.Add(new LabServicePackage { Id = "0c250000-0000-4000-8000-000000000123", Code = "G25M-PKG", Name = "Пакет при госпіталізації G25M", Context = "INPATIENT", Purpose = "Обстеження при надходженні", ItemsJson = "[{\"serviceCode\":\"G25M-IV1\",\"indicators\":[\"G25MHGB\"]}]" });
            return Task.CompletedTask;
        });

        var matrix = await Json(await Technician.GetAsync($"{Lab}/analyzer-services/matrix"));
        var row = matrix["rows"]!.AsArray().First(r => S(r!["serviceCode"]) == s.Iv1)!;
        Assert.Equal(1, row["cells"]![s.Analyzer1]!["priority"]!.GetValue<int>());
        Assert.False(row["cells"]![s.Analyzer1]!["partial"]!.GetValue<bool>());
        Assert.True(row["cells"]![s.Analyzer2]!["separate"]!.GetValue<bool>());
        Assert.True(row["cells"]![s.Analyzer2]!["partial"]!.GetValue<bool>());
        Assert.Equal(Readiness.Ready, S(row["readiness"]));
        Assert.DoesNotContain((await Json(await otherAdmin.GetAsync($"{Lab}/analyzer-services/matrix")))["rows"]!.AsArray(), r => S(r!["serviceCode"]) == s.Iv1);
        await Denied(await Courier.GetAsync($"{Lab}/analyzer-services/matrix"), nameof(ApplicationOperations.MisCatalogRead));

        var card = await Json(await Technician.GetAsync($"{Lab}/analyzer-services/{s.Iv1}"));
        Assert.Contains(card["indicators"]!.AsArray(), i => S(i!["code"]) == s.TestA && i["isRequired"]!.GetValue<bool>());
        Assert.Contains(card["indicators"]!.AsArray(), i => S(i!["code"]) == s.TestB && !i["isRequired"]!.GetValue<bool>() && i["isDefault"]!.GetValue<bool>());
        Assert.True(card["indicators"]!.AsArray().First(i => S(i!["code"]) == s.TestA)!["analyzers"]![s.Analyzer2]!["performs"]!.GetValue<bool>());
        await Problem(await otherAdmin.GetAsync($"{Lab}/analyzer-services/{s.Iv1}"), HttpStatusCode.NotFound);

        var dry = await Json(await Doctor.PutAsJsonAsync($"{Lab}/analyzer-services/{s.Iv1}", new { dryRun = true, analyzers = new[] { new { analyzerId = s.Analyzer1, isEnabled = false, priority = 1 } } }));
        Assert.True(dry["dryRun"]!.GetValue<bool>());
        Assert.True(await ReadInTenantAsync(_f.TenantId, db => db.AnalyzerServices.AnyAsync(x => x.AnalyzerId == s.Analyzer1 && x.ProfileId == s.ProfileId && x.IsEnabled)));
        var missingCode = await Problem(await Doctor.PutAsJsonAsync($"{Lab}/analyzer-services/{s.Iv1}", new { @params = new[] { new { analyzerId = s.Analyzer2, testCode = s.TestB, isEnabled = true } } }), (HttpStatusCode)422);
        Assert.Equal("analyzer-code-missing", S(missingCode!["code"]));
        await Denied(await Registrar.PutAsJsonAsync($"{Lab}/analyzer-services/{s.Iv1}", new { dryRun = true }), nameof(ApplicationOperations.AnalyzerServiceCardEdit));
        await Denied(await Technician.PutAsJsonAsync($"{Lab}/analyzer-services/{s.Iv1}", new { dryRun = true }), nameof(ApplicationOperations.AnalyzerServiceCardEdit));

        var saved = await Json(await Doctor.PutAsJsonAsync($"{Lab}/analyzer-services/{s.Iv1}", new
        {
            analyzers = new[] { new { analyzerId = s.Analyzer2, isEnabled = true, priority = 2 } },
            indicators = new[] { new { testCode = s.TestA, isRequired = true, isDefault = true }, new { testCode = s.TestB, isRequired = false, isDefault = false } },
            @params = new[] { new { analyzerId = s.Analyzer2, testCode = s.TestB, isEnabled = true, analyzerCode = "G25M-W2" } },
            mode = SelectionModes.SelectableAny
        }));
        var savedCard = saved["card"]!;
        Assert.Equal(SelectionModes.SelectableAny, S(savedCard["mode"]));
        Assert.False(savedCard["indicators"]!.AsArray().First(i => S(i!["code"]) == s.TestB)!["isDefault"]!.GetValue<bool>());
        Assert.True(savedCard["indicators"]!.AsArray().First(i => S(i!["code"]) == s.TestB)!["analyzers"]![s.Analyzer2]!["performs"]!.GetValue<bool>());
        Assert.False(await ReadInTenantAsync(_f.TenantId, db => db.ProfileItems.AsNoTracking().Where(i => i.ProfileId == s.ProfileId && i.Test!.Code == s.TestB).Select(i => i.IsDefaultSelected).SingleAsync()));

        var csvResponse = await Technician.GetAsync($"{Lab}/analyzer-services/export");
        Assert.Equal("text/csv", csvResponse.Content.Headers.ContentType!.MediaType);
        var bytes = await csvResponse.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
        var csv = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.StartsWith("profileCode;profileName;analyzerCode;analyzerName;priority;isEnabled\n", csv);
        Assert.Contains($"{s.Profile};Загальний аналіз крові G25M;{s.Analyzer1Code};Аналізатор {s.Analyzer1Code};1;1", csv);
        Assert.DoesNotContain(s.Profile, Encoding.UTF8.GetString(await (await otherAdmin.GetAsync($"{Lab}/analyzer-services/export")).Content.ReadAsByteArrayAsync()));

        var importCsv = $"profileCode;profileName;analyzerCode;analyzerName;priority;isEnabled\n{s.Profile};x;{s.Analyzer1Code};x;3;1\n{s.Profile};x;{s.Analyzer2Code};x;2;1\n";
        HttpContent Body(string text) { var c = new StringContent(text, Encoding.UTF8); c.Headers.ContentType = new MediaTypeHeaderValue("text/csv"); return c; }
        var preview = await Json(await Doctor.PostAsync($"{Lab}/analyzer-services/import?dryRun=true", Body(importCsv)));
        Assert.True(preview["dryRun"]!.GetValue<bool>());
        Assert.False(preview["applied"]!.GetValue<bool>());
        var change = Assert.Single(preview["changes"]!.AsArray());
        Assert.Equal(s.Analyzer1Code, S(change!["analyzer"]));
        Assert.Equal(3, change["to"]!["priority"]!.GetValue<int>());
        Assert.Equal(1, await ReadInTenantAsync(_f.TenantId, db => db.AnalyzerServices.AsNoTracking().Where(x => x.AnalyzerId == s.Analyzer1 && x.ProfileId == s.ProfileId).Select(x => x.Priority).SingleAsync()));
        await Denied(await Technician.PostAsync($"{Lab}/analyzer-services/import?dryRun=true", Body(importCsv)), nameof(ApplicationOperations.AnalyzerServicesImport));
        var bad = await Json(await Doctor.PostAsync($"{Lab}/analyzer-services/import?dryRun=false", Body($"h\n{s.Profile};x;NO-SUCH;x;1;1\n{s.Profile};x\n")));
        Assert.False(bad["applied"]!.GetValue<bool>());
        Assert.Equal(2, bad["errors"]!.AsArray().Count);
        var applied = await Json(await Doctor.PostAsync($"{Lab}/analyzer-services/import?dryRun=false", Body(importCsv)));
        Assert.True(applied["applied"]!.GetValue<bool>());
        Assert.Equal(3, await ReadInTenantAsync(_f.TenantId, db => db.AnalyzerServices.AsNoTracking().Where(x => x.AnalyzerId == s.Analyzer1 && x.ProfileId == s.ProfileId).Select(x => x.Priority).SingleAsync()));

        var first = await Registrar.GetAsync($"{Lab}/mis/catalog");
        var catalog = await Json(first);
        var service = catalog["services"]!.AsArray().First(x => S(x!["interventionCode"]) == s.Iv1)!;
        Assert.Equal(SelectionModes.SelectableAny, S(service["mode"]));
        Assert.Contains(service["indicators"]!.AsArray(), i => S(i!["code"]) == s.TestA && i["performedInHouse"]!.GetValue<bool>());
        Assert.Equal($"\"{S(catalog["catalogVersion"])}\"", first.Headers.ETag!.ToString());
        using (var again = new HttpRequestMessage(HttpMethod.Get, $"{Lab}/mis/catalog"))
        {
            again.Headers.TryAddWithoutValidation("If-None-Match", first.Headers.ETag!.ToString());
            Assert.Equal(HttpStatusCode.NotModified, (await Registrar.SendAsync(again)).StatusCode);
        }
        await Json(await Doctor.PutAsJsonAsync($"{Lab}/analyzer-services/{s.Iv1}", new { mode = SelectionModes.Selectable }));
        using (var changed = new HttpRequestMessage(HttpMethod.Get, $"{Lab}/mis/catalog"))
        {
            changed.Headers.TryAddWithoutValidation("If-None-Match", first.Headers.ETag!.ToString());
            Assert.Equal(HttpStatusCode.OK, (await Registrar.SendAsync(changed)).StatusCode);
        }
        await Denied(await Courier.GetAsync($"{Lab}/mis/catalog"), nameof(ApplicationOperations.MisServiceCatalogRead));
        Assert.DoesNotContain((await Json(await otherAdmin.GetAsync($"{Lab}/mis/catalog")))["services"]!.AsArray(), x => S(x!["interventionCode"]) == s.Iv1);

        var packages = await Json(await Technician.GetAsync($"{Lab}/mis/catalog/packages"));
        var package = packages.AsArray().First(p => S(p!["code"]) == "G25M-PKG")!;
        Assert.Equal("G25MHGB", S(package["items"]![0]!["indicators"]![0]));
        // правило B1: склад пакета для екрана — назвами (код інтервенції і коди показників лишаються для інтеграції)
        Assert.Equal("Загальний аналіз крові розгорнутий G25M", S(package["items"]![0]!["serviceName"]));
        Assert.Equal("Гемоглобін G25M", S(package["items"]![0]!["indicatorNames"]![0]));
        Assert.DoesNotContain((await Json(await otherAdmin.GetAsync($"{Lab}/mis/catalog/packages"))).AsArray(), p => S(p!["code"]) == "G25M-PKG");
        await Denied(await Courier.GetAsync($"{Lab}/mis/catalog/packages"), nameof(ApplicationOperations.MisServiceCatalogRead));
    }
}
