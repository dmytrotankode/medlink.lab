using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class MisReferralApiTests
{
    private const string Lab = "/api/v1/lab";
    private const string Dict = "/api/v1/lab/dictionaries";
    private readonly LisApiFactory _f;
    public MisReferralApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Technician => _f.As(DemoDataSeeder.Technician);
    private HttpClient Registrar => _f.As(DemoDataSeeder.Registrar);
    private HttpClient Courier => _f.As(DemoDataSeeder.Courier);

    private sealed record Setup(string TestA, string TestB, string TestC, string Analyzer1, string Analyzer2, string Iv1, string Iv2, string Iv3, string PatientId);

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

    private static async Task<string> Code(HttpResponseMessage r, HttpStatusCode expected) => (await Problem(r, expected))!["code"]!.GetValue<string>();

    private static async Task Denied(HttpResponseMessage r, string operationName)
    {
        var body = await Problem(r, HttpStatusCode.Forbidden);
        Assert.Contains("«" + ApplicationOperations.GetDeclaredOperations().Single(o => o.OperationName == operationName).OperationCaption + "»", body!["detail"]!.GetValue<string>());
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static IEnumerable<JsonNode> Tests(JsonNode referral) => referral["items"]!.AsArray().SelectMany(i => i!["tests"]!.AsArray()).Select(t => t!);

    private static object Item(string code, params string[] indicators) => new { interventionCode = code, indicators };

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

    private async Task<Setup> SetupAsync(string prefix, int port, string ivIdPrefix)
    {
        var admin = Admin;
        string a = prefix + "HGB", b = prefix + "WBC", c = prefix + "CA125";
        await CreateTestAsync(admin, a, "Гемоглобін " + prefix);
        await CreateTestAsync(admin, b, "Лейкоцити " + prefix);
        await CreateTestAsync(admin, c, "Онкомаркер " + prefix);
        await Json(await admin.PostAsJsonAsync($"{Dict}/profiles", new
        {
            code = prefix + "PROF", name = "Загальний аналіз крові " + prefix, category = "Гематологія",
            items = new object[] { new { testCode = a, isRequired = true }, new { testCode = b, isRequired = false } }
        }));
        var an1 = await CreateAnalyzerAsync(admin, prefix + "AN1", port, (prefix + "-H", a), (prefix + "-W", b));
        var an2 = await CreateAnalyzerAsync(admin, prefix + "AN2", port + 1, (prefix + "-H2", a));
        await InTenantAsync(_f.TenantId, db =>
        {
            db.Interventions.Add(new LabEhealthIntervention { Id = ivIdPrefix + "1", Code = prefix + "-CBC", Name = "Загальний аналіз крові " + prefix, Category = "laboratory_procedure" });
            db.Interventions.Add(new LabEhealthIntervention { Id = ivIdPrefix + "2", Code = prefix + "-TM", Name = "Онкомаркер " + prefix, Category = "laboratory_procedure" });
            db.Interventions.Add(new LabEhealthIntervention { Id = ivIdPrefix + "3", Code = prefix + "-UNMAPPED", Name = "Неспівставлена послуга " + prefix, Category = "laboratory_procedure" });
            return Task.CompletedTask;
        });
        await Json(await admin.PostAsJsonAsync($"{Lab}/intervention-map", new { interventionId = prefix + "-CBC", profileId = prefix + "PROF", indicatorSelectionMode = SelectionModes.Selectable }));
        await Json(await admin.PostAsJsonAsync($"{Lab}/intervention-map", new { interventionId = prefix + "-TM", testIds = new[] { c }, indicatorSelectionMode = SelectionModes.Fixed }));
        await Json(await Doctor.PutAsJsonAsync($"{Lab}/analyzers/{an1}/services", new[] { new { profileId = prefix + "PROF", isEnabled = true, priority = 1 } }));
        await Json(await Doctor.PutAsJsonAsync($"{Lab}/analyzers/{an2}/services", new[] { new { profileId = prefix + "PROF", isEnabled = true, priority = 2 } }));
        var patient = await Json(await admin.PostAsJsonAsync($"{Lab}/patients", new { lastName = "Направленська " + prefix, firstName = "Марія", birthDate = "1975-02-11", gender = "F" }));
        return new Setup(a, b, c, an1, an2, prefix + "-CBC", prefix + "-TM", prefix + "-UNMAPPED", S(patient["id"]));
    }

    private Task<HttpResponseMessage> Refer(HttpClient client, object body) => client.PostAsJsonAsync($"{Lab}/mis/referrals", body);

    [Fact]
    public async Task Mis_referral_checks_chosen_indicators_is_proposed_to_analyzers_viewed_listed_and_cancelled_in_its_tenant()
    {
        var s = await SetupAsync("G25R", 6201, "0c250000-0000-4000-8000-00000000020");
        var other = await _f.AsAsync(await _f.CreateTenantAsync());
        var id = "0c250000-0000-4000-8000-000000000211";

        Assert.Equal("required-indicator-missing", await Code(await Refer(Doctor, new { misReferralId = id, context = "AMBULATORY", source = "POLYCLINIC", patientId = s.PatientId, doctorId = DemoDataSeeder.Doctor, items = new[] { Item(s.Iv1, s.TestB) } }), (HttpStatusCode)422));
        Assert.Equal("unknown-indicator", await Code(await Refer(Doctor, new { misReferralId = id, context = "AMBULATORY", source = "POLYCLINIC", patientId = s.PatientId, doctorId = DemoDataSeeder.Doctor, items = new[] { Item(s.Iv1, s.TestA, s.TestC) } }), (HttpStatusCode)422));
        Assert.Equal("intervention-unmapped", await Code(await Refer(Doctor, new { misReferralId = id, context = "AMBULATORY", source = "POLYCLINIC", patientId = s.PatientId, doctorId = DemoDataSeeder.Doctor, items = new[] { Item(s.Iv3) } }), (HttpStatusCode)422));
        Assert.Equal("no-indicators-selected", await Code(await Refer(Doctor, new { misReferralId = id, context = "AMBULATORY", source = "POLYCLINIC", patientId = s.PatientId, doctorId = DemoDataSeeder.Doctor, items = new[] { Item(s.Iv1) } }), (HttpStatusCode)422));
        await Problem(await Refer(Doctor, new { misReferralId = "НЕ-GUID", context = "AMBULATORY", patientId = s.PatientId, doctorId = DemoDataSeeder.Doctor, items = new[] { Item(s.Iv1, s.TestA) } }), HttpStatusCode.BadRequest);
        await Problem(await Refer(Doctor, new { misReferralId = id, context = "AMBULATORY", patientId = s.PatientId, items = Array.Empty<object>() }), HttpStatusCode.BadRequest);

        var created = await Json(await Refer(Registrar, new { misReferralId = id, referralNumber = "НП-G25R-1", context = "AMBULATORY", source = "POLYCLINIC", patientId = s.PatientId, doctorId = DemoDataSeeder.Doctor, department = "Терапія", items = new[] { Item(s.Iv1, s.TestA) } }));
        var orderId = S(created["orderId"]);
        Assert.Equal("PROPOSED", S(created["distributionStatus"]));
        Assert.Equal("POLYCLINIC", S(created["source"]));
        var cbc = created["items"]!.AsArray().Single()!;
        Assert.Equal(SelectionSources.ReferringDoctor, S(cbc["selectionSource"]));
        Assert.Equal(new[] { s.TestB }, cbc["notOrdered"]!.AsArray().Select(x => S(x)).ToArray());
        var hgb = Assert.Single(Tests(created));
        Assert.Equal(s.TestA, S(hgb["code"]));
        Assert.Equal(RoutingStatuses.Proposed, S(hgb["routingStatus"]));
        Assert.Equal(s.Analyzer1, S(hgb["analyzerId"]));
        Assert.Empty(created["events"]!.AsArray());
        var log = await ReadInTenantAsync(_f.TenantId, db => db.RoutingLog.AsNoTracking().Where(l => l.OrderId == orderId).ToListAsync());
        Assert.Equal(RoutingEvents.Propose, Assert.Single(log).Event);

        Assert.Equal("duplicate-referral", await Code(await Refer(Doctor, new { misReferralId = id, context = "AMBULATORY", source = "POLYCLINIC", patientId = s.PatientId, doctorId = DemoDataSeeder.Doctor, items = new[] { Item(s.Iv1, s.TestA) } }), HttpStatusCode.Conflict));
        var second = await Json(await Refer(Doctor, new { misReferralId = "0c250000-0000-4000-8000-000000000212", context = "AMBULATORY", source = "POLYCLINIC", patientId = s.PatientId, doctorId = DemoDataSeeder.Doctor, items = new[] { Item(s.Iv1, s.TestA, s.TestB) } }));
        Assert.Contains(second["warnings"]!.AsArray(), w => S(w).Contains(s.Iv1) && S(w).Contains("24 год"));

        var byNumber = await Json(await Registrar.GetAsync($"{Lab}/mis/referrals/НП-G25R-1"));
        Assert.Equal(orderId, S(byNumber["orderId"]));
        Assert.Equal("В роботі", S(byNumber["misStatus"]));
        Assert.Equal(orderId, S((await Json(await Technician.GetAsync($"{Lab}/mis/referrals/{id}")))["orderId"]));
        var list = await Json(await Registrar.GetAsync($"{Lab}/mis/referrals?take=500"));
        Assert.Contains(list.AsArray(), r => S(r!["orderId"]) == orderId && S(r["services"]![0]) == "Загальний аналіз крові G25R");
        await Denied(await Courier.GetAsync($"{Lab}/mis/referrals"), nameof(ApplicationOperations.MisReferralsRead));
        await Problem(await other.GetAsync($"{Lab}/mis/referrals/{id}"), HttpStatusCode.NotFound);
        Assert.DoesNotContain((await Json(await other.GetAsync($"{Lab}/mis/referrals?take=500"))).AsArray(), r => S(r!["orderId"]) == orderId);

        var card = await Json(await Technician.GetAsync($"{Lab}/orders/{orderId}"));
        Assert.Equal("PROPOSED", S(card["distributionStatus"]));
        Assert.Equal("НП-G25R-1", S(card["misReferralNumber"]));
        Assert.Equal(new[] { s.TestA }, card["items"]![0]!["selected"]!.AsArray().Select(x => S(x)).ToArray());
        Assert.Equal(new[] { s.TestB }, card["items"]![0]!["notOrdered"]!.AsArray().Select(x => S(x)).ToArray());
        Assert.Equal(RoutingStatuses.Proposed, S(card["tests"]![0]!["routingStatus"]));

        var busyId = S((await Json(await Refer(Doctor, new { misReferralId = "0c250000-0000-4000-8000-000000000213", context = "AMBULATORY", source = "POLYCLINIC", patientId = s.PatientId, doctorId = DemoDataSeeder.Doctor, items = new[] { Item(s.Iv1, s.TestA) } })))["orderId"]);
        await InTenantAsync(_f.TenantId, async db => (await db.OrderTests.FirstAsync(t => t.OrderId == busyId)).Status = OrderTestStatuses.InAnalysis);
        Assert.Equal("referral-in-progress", await Code(await Doctor.PostAsJsonAsync($"{Lab}/mis/referrals/{busyId}/cancel", new { reason = "Помилка" }), HttpStatusCode.Conflict));

        await Denied(await Technician.PostAsJsonAsync($"{Lab}/mis/referrals/{id}/cancel", new { reason = "Помилкове призначення" }), nameof(ApplicationOperations.MisReferralCancel));
        await Problem(await other.PostAsJsonAsync($"{Lab}/mis/referrals/{id}/cancel", new { reason = "Чужий тенант" }), HttpStatusCode.NotFound);
        var cancelled = await Json(await Doctor.PostAsJsonAsync($"{Lab}/mis/referrals/{id}/cancel", new { reason = "Помилкове призначення" }));
        Assert.Equal(OrderStatuses.Cancelled, S(cancelled["status"]));
        Assert.Equal("Скасовано", S(cancelled["misStatus"]));
        Assert.All(cancelled["items"]!.AsArray(), i => Assert.Equal("CANCELLED", S(i!["status"])));
        Assert.Contains(cancelled["events"]!.AsArray(), e => S(e!["event"]) == MisEvents.Cancelled && S(e["status"]) == "QUEUED");
    }

    /// <summary>FR-DST-006: показники однієї послуги на різних приладах — окрема пробірка, доки тару не забрано; повернення на один прилад прибирає її.</summary>
    [Fact]
    public async Task Distribution_split_between_analyzers_adds_a_tube_and_returning_merges_it()
    {
        var s = await SetupAsync("G25X", 6261, "0c250000-0000-4000-8000-00000000029");
        var created = await Json(await Refer(Doctor, new
        {
            misReferralId = "0c250000-0000-4000-8000-000000000301", context = "INPATIENT", patientId = s.PatientId, doctorId = DemoDataSeeder.Doctor,
            department = "Хірургія", ward = "3", bed = "2", items = new[] { Item(s.Iv1, s.TestA, s.TestB) }
        }));
        var orderId = S(created["orderId"]);
        Task<int> Tubes() => ReadInTenantAsync(_f.TenantId, db => db.Samples.CountAsync(x => x.OrderId == orderId));
        Task<bool> HasSplitTube() => ReadInTenantAsync(_f.TenantId, db => db.Samples.AnyAsync(x => x.OrderId == orderId && x.PlanReasons != null && x.PlanReasons.Contains("ANALYZER_SPLIT")));
        var before = await Tubes();
        var hgb = S(Tests(created).First(t => S(t["code"]) == s.TestA)["orderTestId"]);

        var changed = await Json(await Technician.PutAsJsonAsync($"{Lab}/distribution/{orderId}", new[] { new { orderTestId = hgb, analyzerId = s.Analyzer2, reason = "Експрес" } }));
        var item = changed["items"]![0]!;
        Assert.True(item["split"]!.GetValue<bool>());
        Assert.False(item["aliquotRequired"]!.GetValue<bool>());
        Assert.Equal(before + 1, await Tubes());
        Assert.True(await HasSplitTube());
        Assert.Equal(1, changed["tubePlan"]!["splitTubes"]!.GetValue<int>());

        var auto = await Json(await Technician.PostAsync($"{Lab}/distribution/{orderId}/auto", null));
        Assert.False(auto["items"]![0]!["split"]!.GetValue<bool>());
        Assert.Equal(before, await Tubes());
        Assert.False(await HasSplitTube());
        Assert.Equal(0, auto["tubePlan"]!["splitTubes"]!.GetValue<int>());
        Assert.NotEmpty((await Json(await Admin.GetAsync($"{Lab}/audit?action=TUBE_PLAN_MERGE&pageSize=5")))["items"]!.AsArray());
    }

    [Fact]
    public async Task Distribution_change_auto_and_confirm_queue_the_tests_on_the_confirmed_analyzers()
    {
        var s = await SetupAsync("G25D", 6211, "0c250000-0000-4000-8000-00000000022");
        var other = await _f.AsAsync(await _f.CreateTenantAsync());
        var created = await Json(await Refer(Doctor, new
        {
            misReferralId = "0c250000-0000-4000-8000-000000000231", referralNumber = "НП-G25D-1", context = "INPATIENT", patientId = s.PatientId, doctorId = DemoDataSeeder.Doctor,
            department = "Хірургія", ward = "3", bed = "2", items = new[] { Item(s.Iv1, s.TestA, s.TestB), Item(s.Iv2) }
        }));
        var orderId = S(created["orderId"]);
        Assert.Equal("INPATIENT", S(created["source"]));
        var hgb = Tests(created).First(t => S(t["code"]) == s.TestA);
        var ca125 = Tests(created).First(t => S(t["code"]) == s.TestC);
        Assert.Equal(RoutingStatuses.NoEquipment, S(ca125["routingStatus"]));
        Assert.Contains(created["warnings"]!.AsArray(), w => S(w).Contains("Без обладнання"));

        var inbox = await Json(await Registrar.GetAsync($"{Lab}/distribution/inbox"));
        var row = inbox["items"]!.AsArray().First(r => S(r!["orderId"]) == orderId)!;
        Assert.True(row["pending"]!.GetValue<bool>());
        Assert.Equal("Є показники без обладнання", S(row["state"]));
        Assert.Equal("палата 3, ліжко 2", S(row["bed"]));
        Assert.DoesNotContain((await Json(await Registrar.GetAsync($"{Lab}/distribution/inbox?state=all&source=POLYCLINIC")))["items"]!.AsArray(), r => S(r!["orderId"]) == orderId);
        Assert.DoesNotContain((await Json(await other.GetAsync($"{Lab}/distribution/inbox?state=all")))["items"]!.AsArray(), r => S(r!["orderId"]) == orderId);
        await Problem(await other.GetAsync($"{Lab}/distribution/{orderId}"), HttpStatusCode.NotFound);
        await Denied(await Courier.GetAsync($"{Lab}/distribution/inbox"), nameof(ApplicationOperations.DistributionRead));
        Assert.True((await Json(await Technician.GetAsync($"{Lab}/worklist/summary")))["distributionPending"]!.GetValue<int>() >= 1);

        var tech = Technician;
        await Denied(await Registrar.PutAsJsonAsync($"{Lab}/distribution/{orderId}", new[] { new { orderTestId = S(hgb["orderTestId"]), analyzerId = s.Analyzer2 } }), nameof(ApplicationOperations.DistributionChange));
        await Problem(await tech.PutAsJsonAsync($"{Lab}/distribution/{orderId}", new[] { new { orderTestId = S(ca125["orderTestId"]), analyzerId = s.Analyzer1 } }), HttpStatusCode.BadRequest);
        var changed = await Json(await tech.PutAsJsonAsync($"{Lab}/distribution/{orderId}", new[] { new { orderTestId = S(hgb["orderTestId"]), analyzerId = s.Analyzer2, reason = "Експрес" } }));
        var cbcItem = changed["items"]!.AsArray().First(i => S(i!["interventionCode"]) == s.Iv1)!;
        Assert.True(cbcItem["split"]!.GetValue<bool>());
        Assert.NotNull(cbcItem["splitWarning"]);
        var hgbRow = cbcItem["tests"]!.AsArray().First(t => S(t!["code"]) == s.TestA)!;
        Assert.Equal(s.Analyzer2, S(hgbRow["analyzerId"]));
        Assert.Equal("MANUAL", S(hgbRow["routedBy"]));
        Assert.Equal(RoutingStatuses.Proposed, S(hgbRow["routingStatus"]));

        await Denied(await Registrar.PostAsync($"{Lab}/distribution/{orderId}/auto", null), nameof(ApplicationOperations.DistributionAuto));
        var auto = await Json(await tech.PostAsync($"{Lab}/distribution/{orderId}/auto", null));
        var autoItem = auto["items"]!.AsArray().First(i => S(i!["interventionCode"]) == s.Iv1)!;
        Assert.False(autoItem["split"]!.GetValue<bool>());
        Assert.All(autoItem["tests"]!.AsArray(), t => Assert.Equal(s.Analyzer1, S(t!["analyzerId"])));

        await Denied(await Registrar.PostAsJsonAsync($"{Lab}/distribution/{orderId}/confirm", new { }), nameof(ApplicationOperations.DistributionConfirm));
        await Problem(await tech.PostAsJsonAsync($"{Lab}/distribution/{orderId}/confirm", new { noEquipment = new[] { new { orderTestId = S(ca125["orderTestId"]), action = "REJECT" } } }), HttpStatusCode.BadRequest);
        await Problem(await other.PostAsJsonAsync($"{Lab}/distribution/{orderId}/confirm", new { }), HttpStatusCode.NotFound);
        var confirmed = await Json(await tech.PostAsJsonAsync($"{Lab}/distribution/{orderId}/confirm", new { noEquipment = new[] { new { orderTestId = S(ca125["orderTestId"]), action = "REJECT", reason = "Немає обладнання" } } }));
        Assert.Equal("CONFIRMED", S(confirmed["proposal"]!["distributionStatus"]));
        Assert.Empty(confirmed["warnings"]!.AsArray());
        var after = await Json(await tech.GetAsync($"{Lab}/mis/referrals/{orderId}"));
        Assert.All(Tests(after).Where(t => S(t["code"]) != s.TestC), t =>
        {
            Assert.Equal(RoutingStatuses.Routed, S(t["routingStatus"]));
            Assert.Equal(s.Analyzer1, S(t["analyzerId"]));
            Assert.NotNull(t["queuePosition"]);
        });
        Assert.Equal(OrderTestStatuses.Rejected, S(Tests(after).First(t => S(t["code"]) == s.TestC)["status"]));
        Assert.Contains(after["events"]!.AsArray(), e => S(e!["event"]) == MisEvents.Received);
        var confirmLog = await ReadInTenantAsync(_f.TenantId, db => db.RoutingLog.AsNoTracking().Where(l => l.OrderId == orderId && l.Event == RoutingEvents.Confirm).CountAsync());
        Assert.Equal(3, confirmLog);
        var enqueued = await ReadInTenantAsync(_f.TenantId, db => db.OrderTests.AsNoTracking().Where(t => t.OrderId == orderId && t.RoutingStatus == RoutingStatuses.Routed).Select(t => new { t.EnqueuedOn, t.DistributedById }).ToListAsync());
        Assert.All(enqueued, t => { Assert.NotNull(t.EnqueuedOn); Assert.Equal(DemoDataSeeder.Technician, t.DistributedById); });
        Assert.DoesNotContain((await Json(await Registrar.GetAsync($"{Lab}/distribution/inbox")))["items"]!.AsArray(), r => S(r!["orderId"]) == orderId && r["pending"]!.GetValue<bool>());

        var cito = await Json(await Refer(Doctor, new { misReferralId = "0c250000-0000-4000-8000-000000000232", context = "INPATIENT", priority = "CITO", patientId = s.PatientId, doctorId = DemoDataSeeder.Doctor, items = new[] { Item(s.Iv1, s.TestA) } }));
        Assert.Equal("CONFIRMED", S(cito["distributionStatus"]));
        Assert.All(Tests(cito), t => Assert.Equal(RoutingStatuses.Routed, S(t["routingStatus"])));
        Assert.Contains(cito["events"]!.AsArray(), e => S(e!["event"]) == MisEvents.Received);
    }

    [Fact]
    public async Task Needs_selection_referral_gets_indicators_chosen_before_confirm_and_composition_changes_are_checked()
    {
        var s = await SetupAsync("G25N", 6221, "0c250000-0000-4000-8000-00000000024");
        var other = await _f.AsAsync(await _f.CreateTenantAsync());
        var created = await Json(await Refer(Registrar, new { misReferralId = "0c250000-0000-4000-8000-000000000251", context = "AMBULATORY", source = "PARTNER", partnerName = "АЗПСМ № 3", patientId = s.PatientId, items = new[] { Item(s.Iv1), Item(s.Iv3) } }));
        var orderId = S(created["orderId"]);
        Assert.Equal("NEEDS_SELECTION", S(created["distributionStatus"]));
        Assert.Equal("PARTNER", S(created["source"]));
        Assert.Contains(created["warnings"]!.AsArray(), w => S(w).Contains("потрібен вибір показників"));
        Assert.Contains(created["warnings"]!.AsArray(), w => S(w).Contains("не співставлено"));
        var items = created["items"]!.AsArray();
        Assert.Equal("NEEDS_SELECTION", S(items.First(i => S(i!["interventionCode"]) == s.Iv1)!["status"]));
        Assert.Equal("UNMAPPED", S(items.First(i => S(i!["interventionCode"]) == s.Iv3)!["status"]));
        Assert.Empty(Tests(created));
        Assert.Equal("Потрібен вибір показників", S((await Json(await Technician.GetAsync($"{Lab}/distribution/{orderId}")))["state"]));
        await Problem(await Technician.PostAsJsonAsync($"{Lab}/distribution/{orderId}/confirm", new { }), HttpStatusCode.Conflict);

        var itemId = S(items.First(i => S(i!["interventionCode"]) == s.Iv1)!["itemId"]);
        await Denied(await Courier.PutAsJsonAsync($"{Lab}/mis/referrals/{orderId}/items/{itemId}/indicators", new { indicators = new[] { s.TestA } }), nameof(ApplicationOperations.MisReferralIndicatorsSet));
        await Problem(await other.PutAsJsonAsync($"{Lab}/mis/referrals/{orderId}/items/{itemId}/indicators", new { indicators = new[] { s.TestA } }), HttpStatusCode.NotFound);
        Assert.Equal("required-indicator-missing", await Code(await Doctor.PutAsJsonAsync($"{Lab}/mis/referrals/{orderId}/items/{itemId}/indicators", new { indicators = new[] { s.TestB } }), (HttpStatusCode)422));
        var selected = await Json(await Doctor.PutAsJsonAsync($"{Lab}/mis/referrals/{orderId}/items/{itemId}/indicators", new { indicators = new[] { s.TestA }, selectedBy = "REGISTRAR" }));
        Assert.Equal("PROPOSED", S(selected["distributionStatus"]));
        var item = selected["items"]!.AsArray().First(i => S(i!["itemId"]) == itemId)!;
        Assert.Equal("ACTIVE", S(item["status"]));
        Assert.Equal(SelectionSources.Registrar, S(item["selectionSource"]));
        Assert.Equal(RoutingStatuses.Proposed, S(Assert.Single(item["tests"]!.AsArray())!["routingStatus"]));
        Assert.Contains(selected["events"]!.AsArray(), e => S(e!["event"]) == MisEvents.ItemIndicatorsChanged);

        await Problem(await Doctor.PutAsJsonAsync($"{Lab}/mis/referrals/{orderId}/items/{itemId}/indicators", new { indicators = new[] { s.TestA, s.TestB } }), HttpStatusCode.BadRequest);
        var added = await Json(await Doctor.PutAsJsonAsync($"{Lab}/mis/referrals/{orderId}/items/{itemId}/indicators", new { indicators = new[] { s.TestA, s.TestB }, reason = "Дозамовлення лікарем-лаборантом" }));
        var addedItem = added["items"]!.AsArray().First(i => S(i!["itemId"]) == itemId)!;
        Assert.Equal(2, addedItem["tests"]!.AsArray().Count);
        Assert.Empty(addedItem["notOrdered"]!.AsArray());
        var removed = await Json(await Doctor.PutAsJsonAsync($"{Lab}/mis/referrals/{orderId}/items/{itemId}/indicators", new { indicators = new[] { s.TestA } }));
        Assert.Equal(new[] { s.TestA }, removed["items"]!.AsArray().First(i => S(i!["itemId"]) == itemId)!["tests"]!.AsArray().Where(t => S(t!["status"]) != OrderTestStatuses.Rejected).Select(t => S(t!["code"])).ToArray());
        var rejected = await ReadInTenantAsync(_f.TenantId, db => db.OrderTests.AsNoTracking().Where(t => t.OrderId == orderId && t.TestCode == s.TestB).Select(t => new { t.Status, t.RejectReason }).SingleAsync());
        Assert.Equal(OrderTestStatuses.Rejected, rejected.Status);
        Assert.Equal("Знято лікарем", rejected.RejectReason);

        await Json(await Technician.PostAsJsonAsync($"{Lab}/distribution/{orderId}/confirm", new { }));
        var card = await Json(await Technician.GetAsync($"{Lab}/orders/{orderId}"));
        Assert.Equal("CONFIRMED", S(card["distributionStatus"]));
        Assert.Equal(2, card["items"]!.AsArray().Count);
    }

    [Fact]
    public async Task Internal_mis_referral_with_a_doctor_name_only_is_accepted_and_the_inbox_shows_the_e_referral_counters()
    {
        var s = await SetupAsync("G26E", 6261, "0c260000-0000-4000-8000-00000000030");
        var created = await Json(await Refer(Doctor, new { misReferralId = "0c260000-0000-4000-8000-000000000311", referralNumber = "НП-G26E-1", context = "AMBULATORY", source = "POLYCLINIC", patientId = s.PatientId, doctorId = "0c260000-0000-4000-8000-0000000003ff", doctorName = "Бондар Андрій Сергійович", items = new[] { Item(s.Iv1, s.TestA) } }));
        var orderId = S(created["orderId"]);
        var card = await Json(await Technician.GetAsync($"{Lab}/orders/{orderId}"));
        Assert.Equal(("INTERNAL", "Бондар Андрій Сергійович"), (S(card["referralType"]), S(card["referrerDoctorName"])));
        Assert.Null(card["doctorId"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await Refer(Doctor, new { misReferralId = "0c260000-0000-4000-8000-000000000312", context = "AMBULATORY", source = "POLYCLINIC", patientId = s.PatientId, doctorId = "0c260000-0000-4000-8000-0000000003ff", items = new[] { Item(s.Iv1, s.TestA) } })).StatusCode);

        var second = S((await Json(await Refer(Doctor, new { misReferralId = "0c260000-0000-4000-8000-000000000313", referralNumber = "НП-G26E-2", context = "AMBULATORY", source = "POLYCLINIC", patientId = s.PatientId, doctorId = DemoDataSeeder.Doctor, items = new[] { Item(s.Iv1, s.TestA) } })))["orderId"]);
        await InTenantAsync(_f.TenantId, async db =>
        {
            var category = await db.ReferralCategoryIdAsync(MedLink.LIS.Api.Services.MedLinkDefaults.ReferralCategoryLaboratoryCode);
            var active = await db.EnumRecordIdAsync("MedicalReferralStatus", "active");
            var inWork = await db.EnumRecordIdAsync("MedicalReferralProcessingStatusInEhealth", "in_progress");
            db.Referrals.Add(new EheIncomingMedicalReferral { Id = "0c260000-0000-4000-8000-000000000321", RefNumber = "G26E-ER-1", TenantId = _f.TenantId, MedicalReferralCategoryId = category, StatusId = active, ProcessingStatusInEhealthId = inWork, PriorityId = MedLinkEnums.EmptyGuid, QuantityIssued = 1, QuantityRemaining = 0 });
            db.Referrals.Add(new EheIncomingMedicalReferral { Id = "0c260000-0000-4000-8000-000000000322", RefNumber = "G26E-ER-2", TenantId = _f.TenantId, MedicalReferralCategoryId = category, StatusId = active, ProcessingStatusInEhealthId = inWork, PriorityId = MedLinkEnums.EmptyGuid, QuantityIssued = 2, QuantityRemaining = 1 });
            await db.SaveChangesAsync();
            (await db.Orders.FirstAsync(o => o.Id == orderId)).EhealthReferralId = "0c260000-0000-4000-8000-000000000321";
            (await db.Orders.FirstAsync(o => o.Id == second)).EhealthReferralId = "0c260000-0000-4000-8000-000000000322";
        });
        var inbox = (await Json(await Registrar.GetAsync($"{Lab}/distribution/inbox?state=all")))["items"]!.AsArray();
        var worked = inbox.First(r => S(r!["orderId"]) == orderId)!;
        Assert.Equal((1m, 0m, true, "Направлення вже відпрацьоване"), (worked["quantityIssued"]!.GetValue<decimal>(), worked["quantityRemaining"]!.GetValue<decimal>(), worked["worked"]!.GetValue<bool>(), S(worked["workedMessage"])));
        var open = inbox.First(r => S(r!["orderId"]) == second)!;
        Assert.Equal((2m, 1m, false), (open["quantityIssued"]!.GetValue<decimal>(), open["quantityRemaining"]!.GetValue<decimal>(), open["worked"]!.GetValue<bool>()));
        Assert.Null(open["workedMessage"]);
        var other = await _f.AsAsync(await _f.CreateTenantAsync());
        Assert.DoesNotContain((await Json(await other.GetAsync($"{Lab}/distribution/inbox?state=all")))["items"]!.AsArray(), r => S(r!["orderId"]) == orderId);
        Assert.Equal(HttpStatusCode.Forbidden, (await Courier.GetAsync($"{Lab}/distribution/inbox?state=all")).StatusCode);
    }
}
