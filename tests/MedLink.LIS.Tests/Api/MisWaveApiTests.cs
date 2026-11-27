// Пакет 2.6 (потік mis, ТЗ 21.3–21.8, 23): словник інтервенцій з каталогу MedLink, задачі співставлення, вікно «Показники послуги»,
// розклади призначень і фонові задачі МІС по організаціях, дублікати за набором показників, ціна пакета МІС, критичні відділення,
// прилади без зв'язку, блок інтервенцій у пошуку е-направлення.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class MisWaveApiTests
{
    private const string Lab = "/api/v1/lab";
    private static readonly string[] Five = { "WBC", "RBC", "HGB", "HCT", "PLT" };
    private readonly LisApiFactory _f;
    public MisWaveApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Technician => _f.As(DemoDataSeeder.Technician);
    private HttpClient Registrar => _f.As(DemoDataSeeder.Registrar);

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private async Task<T> InTenant<T>(string tenantId, Func<LisDbContext, Task<T>> action)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, () => action(db));
    }

    private static object Referral(string patientId, string source, object[] items, object? package = null, object? schedule = null, string context = "AMBULATORY", string? number = null) => new
    {
        misReferralId = Guid.NewGuid().ToString(), referralNumber = number ?? "W26-" + Guid.NewGuid().ToString("N")[..6], context, source, patientId, doctorId = DemoDataSeeder.Doctor,
        department = "Терапія W26", ward = "3", bed = "12", package, items, schedule
    };

    private static object Cbc(params string[] indicators) => new { interventionCode = "DEMO-LAB-CBC", indicators = indicators.Length == 0 ? Five : indicators };

    private sealed class FailingCatalogSource : IInterventionCatalogSource
    {
        public Task<InterventionSourceBatch> ReadAsync(LisDbContext db, IReadOnlyCollection<string> categories, CancellationToken ct = default) =>
            throw new InvalidOperationException("каталог недоступний (тест)");
    }

    // ---- FR-MIS-003: розклад синхронізації
    [Fact]
    public void Simple_cron_finds_previous_occurrence()
    {
        var now = new DateTime(2026, 11, 24, 10, 30, 0, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2026, 11, 24, 3, 0, 0, DateTimeKind.Utc), SimpleCron.Previous("0 3 * * *", now));
        Assert.Equal(new DateTime(2026, 11, 24, 10, 30, 0, DateTimeKind.Utc), SimpleCron.Previous("*/15 * * * *", now));
        Assert.Equal(new DateTime(2026, 11, 23, 22, 0, 0, DateTimeKind.Utc), SimpleCron.Previous("0 22 * * 1-5", now));
        Assert.Null(SimpleCron.Previous("не cron", now));
        Assert.Null(SimpleCron.Previous("", now));
    }

    // ---- FR-MIS-002…006: словник з каталогу послуг MedLink (схема ЛІС), журнал обміну, деактивація відсутніх, демо-коди лишаються
    [Fact]
    public async Task Sync_reads_the_catalog_of_its_tenant_logs_the_exchange_and_deactivates_missing_codes_but_keeps_demo_ones()
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        var newCode = "W26-NEW-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        await InTenant(tenant.TenantId, async db =>
        {
            db.Interventions.Add(new LabEhealthIntervention { Code = "W26-GONE", Name = "Немає в каталозі", Category = "laboratory_procedure" });
            db.Interventions.Add(new LabEhealthIntervention { Code = MisCatalogService.DemoPrefix + "W26", Name = "Демо-інтервенція", Category = "laboratory_procedure" });
            // Каталог послуг MedLink спільний, категорії направлень — свої в кожній організації: нова організація бачить лише послуги своєї категорії
            var category = new EheMedicalReferralCategory { Code = MedLinkDefaults.ReferralCategoryLaboratoryCode, Name = MedLinkDefaults.ReferralCategoryLaboratoryCode, EhealthCode = MedLinkDefaults.ReferralCategoryLaboratoryCode, IsUsedInEhealth = true };
            db.ReferralCategories.Add(category);
            db.ServiceCatalog.Add(new EheServiceCatalogService { Code = newCode, Name = "Нова послуга каталогу", Caption = "Нова послуга каталогу", MedicalReferralCategoryId = category.Id });
            await db.SaveChangesAsync();
            return 0;
        });

        var first = await Json(await admin.PostAsync($"{Lab}/interventions/sync", null));
        Assert.Equal("LIS", S(first["source"]));
        Assert.True(first["synced"]!.GetValue<int>() > 0, first.ToJsonString());
        Assert.True(first["added"]!.GetValue<int>() > 0);
        Assert.Equal(1, first["deactivated"]!.GetValue<int>());
        var second = await Json(await admin.PostAsync($"{Lab}/interventions/sync", null));
        Assert.Equal(0, second["added"]!.GetValue<int>());

        var state = await InTenant(tenant.TenantId, async db => new
        {
            gone = await db.Interventions.Where(i => i.Code == "W26-GONE").Select(i => i.IsActive).SingleAsync(),
            demo = await db.Interventions.Where(i => i.Code == MisCatalogService.DemoPrefix + "W26").Select(i => i.IsActive).SingleAsync(),
            log = await db.EhealthExchangeLog.CountAsync(l => l.Method == "SYNC" && l.StatusCode == 200),
            added = await db.Interventions.AnyAsync(i => i.Code == newCode && i.IsActive)
        });
        Assert.False(state.gone);
        Assert.True(state.demo);
        Assert.Equal(2, state.log);
        Assert.True(state.added);

        // Фільтри словника: MAPPED / INACTIVE і лічильник співставлених
        var inactive = await Json(await admin.GetAsync($"{Lab}/interventions?status=INACTIVE"));
        Assert.Equal(new[] { "W26-GONE" }, inactive["items"]!.AsArray().Select(i => S(i!["code"])).ToArray());
        Assert.Equal(0, (await Json(await admin.GetAsync($"{Lab}/interventions?status=MAPPED")))["mapped"]!.GetValue<int>());

        // Реєстратор не оновлює словник
        Assert.Equal(HttpStatusCode.Forbidden, (await Registrar.PostAsync($"{Lab}/interventions/sync", null)).StatusCode);
    }

    // ---- FR-MIS-002: каталог недоступний — синхронізацію не виконано, спроба лишається в журналі обміну
    [Fact]
    public async Task Sync_failure_is_recorded_in_the_exchange_log_and_reported_without_changing_the_dictionary()
    {
        var tenant = await _f.CreateTenantAsync();
        var result = await InTenant(tenant.TenantId, async db =>
        {
            using var scope = _f.Services.CreateScope();
            var catalog = ActivatorUtilities.CreateInstance<MisCatalogService>(scope.ServiceProvider, db, (IInterventionCatalogSource)new FailingCatalogSource());
            return await catalog.SyncCoreAsync("MANUAL");
        });
        var failure = Assert.IsType<MisCatalogService.InterventionSyncFailure>(result);
        Assert.Contains("каталог недоступний", failure.Error);
        var log = await InTenant(tenant.TenantId, db => db.EhealthExchangeLog.AsNoTracking().SingleAsync(l => l.Id == failure.ExchangeLogId));
        Assert.Equal(503, log.StatusCode);
        Assert.Equal(0, await InTenant(tenant.TenantId, db => db.Interventions.CountAsync()));
    }

    // ---- FR-MIS-023: задачі «Співставити інтервенцію» — прийняти (створюється співставлення), відхилити лише з причиною
    [Fact]
    public async Task Proposal_accept_creates_the_map_and_reject_requires_a_reason()
    {
        var code = "W26-PROP-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var ids = await _f.InTenantAsync(async db =>
        {
            var profileId = await db.Profiles.Where(p => p.Code == "PROF_COAG").Select(p => p.Id).SingleAsync();
            db.Interventions.Add(new LabEhealthIntervention { Code = code, Name = "Коагулограма W26", Category = "laboratory_procedure" });
            var a = new LabInterventionMapProposal { InterventionCode = code, InterventionName = "Коагулограма W26", ProfileId = profileId };
            var b = new LabInterventionMapProposal { InterventionCode = code + "-X", InterventionName = "Інша W26" };
            db.InterventionMapProposals.AddRange(a, b);
            await db.SaveChangesAsync();
            return (A: a.Id, B: b.Id, Profile: profileId);
        });
        Assert.Equal(HttpStatusCode.Forbidden, (await Doctor.PostAsJsonAsync($"{Lab}/intervention-map/proposals/{ids.A}/accept", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PostAsJsonAsync($"{Lab}/intervention-map/proposals/{ids.B}/reject", new { })).StatusCode);
        await Json(await Admin.PostAsJsonAsync($"{Lab}/intervention-map/proposals/{ids.B}/reject", new { reason = "Не наша послуга" }));
        // без вибору послуги прийняти не можна; вже розглянуту — теж
        await Problem(await Admin.PostAsJsonAsync($"{Lab}/intervention-map/proposals/{ids.B}/accept", new { }), HttpStatusCode.Conflict);

        var accepted = await Json(await Admin.PostAsJsonAsync($"{Lab}/intervention-map/proposals/{ids.A}/accept", new { }));
        Assert.Equal(code, S(accepted["interventionCode"]));
        Assert.NotNull(accepted["warnings"]);
        Assert.Equal("ACCEPTED", await _f.InTenantAsync(db => db.InterventionMapProposals.Where(p => p.Id == ids.A).Select(p => p.Status).SingleAsync()));
        Assert.True(await _f.InTenantAsync(db => db.InterventionMaps.AnyAsync(m => m.Intervention!.Code == code && m.ProfileId == ids.Profile && m.IsActive)));
        var open = await Json(await Technician.GetAsync($"{Lab}/intervention-map/proposals"));
        Assert.DoesNotContain(open["items"]!.AsArray(), i => S(i!["id"]) == ids.A || S(i!["id"]) == ids.B);
        var all = await Json(await Technician.GetAsync($"{Lab}/intervention-map/proposals?status=ALL"));
        Assert.Contains(all["items"]!.AsArray(), i => S(i!["id"]) == ids.B && S(i!["status"]) == "REJECTED");
        // збереження співставлення публікує нову версію каталогу для МІС
        Assert.True(await _f.InTenantAsync(db => db.MisEvents.AnyAsync(e => e.Event == MisEvents.CatalogChanged)));
    }

    // ---- FR-MIS-023: неспівставлена позиція зовнішнього направлення → задача LAB_ADMIN; вибір реєстратора доповнює її пропозицією
    [Fact]
    public async Task Unmapped_external_item_opens_a_task_and_the_registrar_choice_becomes_its_proposal()
    {
        var patient = await NewPatient(_f, "МІСзадача");
        var code = "W26-UNM-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var created = await Json(await Admin.PostAsJsonAsync($"{Lab}/mis/referrals", Referral(patient, "PARTNER", new object[] { new { interventionCode = code, indicators = Array.Empty<string>() } })));
        var item = created["items"]!.AsArray().Single()!;
        Assert.Equal("UNMAPPED", S(item["status"]));
        var orderId = S(created["orderId"]);
        var proposal = await _f.InTenantAsync(db => db.InterventionMapProposals.AsNoTracking().SingleAsync(p => p.InterventionCode == code));
        Assert.Equal(orderId, proposal.OrderId);
        Assert.Null(proposal.ProfileId);

        await Problem(await Registrar.PutAsJsonAsync($"{Lab}/mis/referrals/{orderId}/items/{S(item["itemId"])}/service", new { profileId = "PROF_COAG", indicators = new[] { "PT" } }), HttpStatusCode.UnprocessableEntity);
        var chosen = await Json(await Registrar.PutAsJsonAsync($"{Lab}/mis/referrals/{orderId}/items/{S(item["itemId"])}/service", new { profileId = "PROF_COAG", indicators = new[] { "PT", "INR", "APTT" }, reason = "Вибір реєстратора" }));
        var after = chosen["items"]!.AsArray().Single()!;
        Assert.Equal("ACTIVE", S(after["status"]));
        Assert.Equal(3, after["tests"]!.AsArray().Count);
        var filled = await _f.InTenantAsync(db => db.InterventionMapProposals.AsNoTracking().Include(p => p.Profile).SingleAsync(p => p.InterventionCode == code));
        Assert.Equal("PROF_COAG", filled.Profile!.Code);
        Assert.Contains("APTT", filled.TestCodesJson);
        // позиція вже має послугу — повторний вибір відхиляється
        await Problem(await Registrar.PutAsJsonAsync($"{Lab}/mis/referrals/{orderId}/items/{S(item["itemId"])}/service", new { profileId = "PROF_COAG" }), HttpStatusCode.Conflict);
    }

    // ---- FR-MIS-030…034: вікно «Показники послуги» — обов'язкові, підсумок, пробірки, вартість
    [Fact]
    public async Task Selection_preview_validates_required_indicators_and_totals()
    {
        var ok = await Json(await Doctor.PostAsJsonAsync($"{Lab}/mis/catalog/selection-preview", new { interventionCode = "DEMO-LAB-CBC", indicators = Five }));
        Assert.True(ok["valid"]!.GetValue<bool>());
        Assert.Equal(5, ok["summary"]!["count"]!.GetValue<int>());
        Assert.True(ok["summary"]!["newTubes"]!.GetValue<int>() >= 1);
        Assert.True(ok["summary"]!.AsObject().ContainsKey("price"));
        Assert.True(ok["showWindow"]!.GetValue<bool>());
        Assert.Contains(ok["indicators"]!.AsArray(), i => S(i!["code"]) == "HGB" && i!["locked"]!.GetValue<bool>());

        var bad = await Json(await Doctor.PostAsJsonAsync($"{Lab}/mis/catalog/selection-preview", new { interventionCode = "DEMO-LAB-CBC", indicators = new[] { "WBC", "RBC" } }));
        Assert.False(bad["valid"]!.GetValue<bool>());
        Assert.Equal("required-indicator-missing", S(bad["errors"]![0]!["code"]));

        // типовий набір: без переданих показників — обов'язкові + типові
        var typical = await Json(await Doctor.PostAsJsonAsync($"{Lab}/mis/catalog/selection-preview", new { interventionCode = "DEMO-LAB-CBC" }));
        Assert.True(typical["valid"]!.GetValue<bool>());
        Assert.True(typical["summary"]!["count"]!.GetValue<int>() > 5);

        await Problem(await Doctor.PostAsJsonAsync($"{Lab}/mis/catalog/selection-preview", new { interventionCode = "W26-NONE" }), HttpStatusCode.NotFound);
    }

    // ---- FR-MIS-014, FR-SVA-012: каталог для МІС — orderable і складові розрахункових показників
    [Fact]
    public async Task Mis_catalog_marks_orderable_services_and_indicator_flags()
    {
        var catalog = await Json(await Registrar.GetAsync($"{Lab}/mis/catalog"));
        var cbc = catalog["services"]!.AsArray().First(s => S(s!["interventionCode"]) == "DEMO-LAB-CBC")!;
        Assert.NotNull(cbc["orderable"]);
        Assert.True(cbc["showSelection"]!.GetValue<bool>());
        var hgb = cbc["indicators"]!.AsArray().First(i => S(i!["code"]) == "HGB")!;
        Assert.NotNull(hgb["sendOut"]);
        Assert.NotNull(hgb["dependsOn"]);
    }

    // ---- FR-MIS-028, FR-PKG-008: розклад — замовлення за горизонтом, фонова задача по організації, скасування
    [Fact]
    public async Task Scheduled_referral_creates_orders_by_lead_time_in_the_tenant_job_and_can_be_cancelled()
    {
        var patient = await NewPatient(_f, "МІСрозклад");
        var id = Guid.NewGuid().ToString();
        var start = DateTime.UtcNow.AddMinutes(-5);
        var body = new
        {
            misReferralId = id, referralNumber = "НП-SCH-W26", context = "AMBULATORY", source = "POLYCLINIC", patientId = patient, doctorId = DemoDataSeeder.Doctor,
            items = new[] { Cbc() }, schedule = new { firstAt = start, intervalHours = 24, count = 3 }
        };
        var created = await Json(await Doctor.PostAsJsonAsync($"{Lab}/mis/referrals", body));
        Assert.Equal(3, created["occurrences"]!.AsArray().Count);
        Assert.Equal(2, created["occurrences"]!.AsArray().Count(o => S(o!["status"]) == "CREATED")); // 24-годинний горизонт: №1 і №2
        Assert.Equal("НП-SCH-W26/1", S(created["occurrences"]![0]!["orderNumber"]) is var _ ? await _f.InTenantAsync(db => db.Orders.Where(o => o.Id == S(created["occurrences"]![0]!["orderId"])).Select(o => o.MisReferralNumber!).SingleAsync()) : null);
        await Problem(await Doctor.PostAsJsonAsync($"{Lab}/mis/referrals", body), HttpStatusCode.Conflict);

        // фонова задача — лише для своєї організації; словник за розкладом тут не запускаємо (cron вимкнено на час тесту)
        var cron = await _f.InTenantAsync(async db => { var s = await db.Settings.FirstAsync(); var old = s.InterventionSyncCron; s.InterventionSyncCron = ""; await db.SaveChangesAsync(); return old; });
        try
        {
            var res = await _f.Services.GetRequiredService<MisJobsEngine>().RunAsync(start.AddHours(30), default, _f.TenantId);
            Assert.False(res.SyncRan);
            Assert.True(res.OrdersCreated >= 1);
        }
        finally
        {
            await _f.InTenantAsync(async db => { (await db.Settings.FirstAsync()).InterventionSyncCron = cron; await db.SaveChangesAsync(); return 0; });
        }
        var done = await Json(await Technician.GetAsync($"{Lab}/mis/schedules/{id}"));
        Assert.Equal("DONE", S(done["status"]));
        Assert.All(done["occurrences"]!.AsArray(), o => Assert.Equal("CREATED", S(o!["status"])));
        Assert.Contains((await Json(await Technician.GetAsync($"{Lab}/mis/schedules?patientId={patient}"))).AsArray(), s => S(s!["misReferralId"]) == id);

        var id2 = Guid.NewGuid().ToString();
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/mis/referrals", new
        {
            misReferralId = id2, referralNumber = "НП-SCH-W26-2", context = "AMBULATORY", source = "POLYCLINIC", patientId = patient, doctorId = DemoDataSeeder.Doctor,
            items = new[] { new { interventionCode = "DEMO-LAB-COAG", indicators = new[] { "PT", "INR", "APTT" } } },
            schedule = new { firstAt = DateTime.UtcNow.AddDays(10), intervalHours = 24, count = 2 }
        }));
        Assert.Equal(HttpStatusCode.Forbidden, (await Technician.PostAsJsonAsync($"{Lab}/mis/schedules/{id2}/cancel", new { reason = "Виписано" })).StatusCode);
        var cancelled = await Json(await Doctor.PostAsJsonAsync($"{Lab}/mis/schedules/{id2}/cancel", new { reason = "Виписано" }));
        Assert.Equal("CANCELLED", S(cancelled["schedule"]!["status"]));
        Assert.All(cancelled["schedule"]!["occurrences"]!.AsArray(), o => Assert.Equal("CANCELLED", S(o!["status"])));
        await Problem(await Doctor.PostAsJsonAsync($"{Lab}/mis/schedules/{id2}/cancel", new { reason = "Ще раз" }), HttpStatusCode.Conflict);

        // розклад для зовнішнього е-направлення не приймається
        await Problem(await Doctor.PostAsJsonAsync($"{Lab}/mis/referrals", Referral(patient, "EHEALTH", new object[] { Cbc() }, schedule: new { firstAt = DateTime.UtcNow, intervalHours = 24, count = 2 })), HttpStatusCode.BadRequest);
    }

    // ---- FR-MIS-029: дублікат — та сама інтервенція з тим самим набором показників за 24 год
    [Fact]
    public async Task Duplicate_warning_links_the_earlier_order_of_the_same_intervention()
    {
        var patient = await NewPatient(_f, "МІСдубль");
        var first = await Json(await Admin.PostAsJsonAsync($"{Lab}/mis/referrals", Referral(patient, "POLYCLINIC", new object[] { Cbc() })));
        Assert.Empty(first["duplicates"]!.AsArray());
        // Правило лінії feedback: та сама інтервенція того ж пацієнта за 24 год — дубль незалежно від набору показників
        var other = await Json(await Admin.PostAsJsonAsync($"{Lab}/mis/referrals", Referral(patient, "POLYCLINIC", new object[] { Cbc("WBC", "RBC", "HGB", "HCT", "PLT", "ESR") })));
        var dup = other["duplicates"]!.AsArray().Single()!;
        Assert.Equal(S(first["orderId"]), S(dup["orderId"]));
        Assert.Contains(other["warnings"]!.AsArray(), w => S(w).Contains(S(first["orderNumber"])));
    }

    // ---- FR-PKG-007: ціна пакета МІС — склад не змінено (і для платника «Пацієнт»); змінено — сума позицій
    [Fact]
    public async Task Package_price_applies_when_composition_is_not_changed_by_the_doctor()
    {
        var code = "W26-PKG-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        await _f.InTenantAsync(async db =>
        {
            foreach (var plId in await db.PriceLists.Select(p => p.Id).ToListAsync())
                db.PricePackages.Add(new LabPricePackage { PriceListId = plId, Code = code, Name = "Пакет W26", Price = 111m });
            await db.SaveChangesAsync();
            return 0;
        });
        var patient = await NewPatient(_f, "МІСпакет");
        var whole = S((await Json(await Admin.PostAsJsonAsync($"{Lab}/mis/referrals", Referral(patient, "POLYCLINIC", new object[] { Cbc() }, new { code, name = "Пакет W26", changedByDoctor = false }))))["orderId"]);
        var changed = S((await Json(await Admin.PostAsJsonAsync($"{Lab}/mis/referrals", Referral(patient, "POLYCLINIC", new object[] { Cbc("WBC", "RBC", "HGB", "HCT", "PLT", "ESR") }, new { code, name = "Пакет W26", changedByDoctor = true }))))["orderId"]);
        var billing = await Json(await Admin.GetAsync($"{Lab}/orders/{whole}/billing"));
        Assert.True(billing["total"]!.GetValue<decimal>() == 111m, billing.ToJsonString());
        var sum = await Json(await Admin.GetAsync($"{Lab}/orders/{changed}/billing"));
        Assert.True(sum["total"]!.GetValue<decimal>() != 111m, sum.ToJsonString());
    }

    // ---- FR-MIS-034: частковий вибір показників тарифікується сумою цін показників
    [Fact]
    public void Selection_price_rule_uses_service_price_only_for_the_full_set()
    {
        var prices = new Dictionary<string, decimal?> { ["P"] = 300m, ["a"] = 50m, ["b"] = 70m, ["c"] = null };
        decimal? Price(string id) => prices.GetValueOrDefault(id);
        Assert.Equal((300m, "SERVICE"), BillingService.SelectionPrice("P", new[] { "a", "b" }, new[] { "a", "b" }, Price));
        Assert.Equal((50m, "INDICATORS"), BillingService.SelectionPrice("P", new[] { "a", "b" }, new[] { "a" }, Price));
        Assert.Equal((300m, "SERVICE_FALLBACK"), BillingService.SelectionPrice("P", new[] { "a", "b", "c" }, new[] { "a", "c" }, Price));
        Assert.Equal((120m, "INDICATORS"), BillingService.SelectionPrice(null, new[] { "a", "b" }, new[] { "a", "b" }, Price));
    }

    // ---- FR-MIS-027: CRITICAL_RESULT — лише стаціонарний пацієнт направлення МІС, одна подія на тест; черга відділення
    [Fact]
    public async Task Critical_result_event_is_emitted_once_for_an_inpatient_referral_and_the_department_queue_reads()
    {
        var patient = await NewPatient(_f, "МІСкрит");
        var inpatient = S((await Json(await Admin.PostAsJsonAsync($"{Lab}/mis/referrals", Referral(patient, "INPATIENT", new object[] { Cbc() }, context: "INPATIENT"))))["orderId"]);
        var ambulatory = S((await Json(await Admin.PostAsJsonAsync($"{Lab}/mis/referrals", Referral(patient, "POLYCLINIC", new object[] { Cbc() }))))["orderId"]);
        foreach (var orderId in new[] { inpatient, ambulatory })
            for (var i = 0; i < 2; i++)
                await _f.InTenantAsync(async db =>
                {
                    var order = await db.Orders.Include(o => o.Tests).SingleAsync(o => o.Id == orderId);
                    var test = order.Tests.Single(t => t.TestCode == "HGB");
                    MisReferralService.EmitCritical(db, order, test, ResultFlags.CritHigh);
                    MisReferralService.EmitCritical(db, order, test, ResultFlags.High);
                    await db.SaveChangesAsync();
                    return 0;
                });
        Assert.Equal(1, await _f.InTenantAsync(db => db.MisEvents.CountAsync(e => e.OrderId == inpatient && e.Event == MisEvents.CriticalResult)));
        Assert.Equal(0, await _f.InTenantAsync(db => db.MisEvents.CountAsync(e => e.OrderId == ambulatory && e.Event == MisEvents.CriticalResult)));

        var queue = await Json(await Technician.GetAsync($"{Lab}/mis/department-criticals?department=Терапія W26"));
        Assert.NotNull(queue["unacknowledged"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Courier).GetAsync($"{Lab}/mis/department-criticals")).StatusCode);
    }

    // ---- FR-RTE-010: прилади без зв'язку понад поріг і переназначення їхніх черг
    [Fact]
    public async Task Offline_analyzers_are_listed_and_rerouting_needs_the_right()
    {
        var (connectorId, _, _) = await NewConnector(_f);
        var analyzerId = await NewAnalyzer(_f, connectorId, ("W26X", "GLU", 1, 0));
        await _f.InTenantAsync(async db =>
        {
            var a = await db.Analyzers.SingleAsync(x => x.Id == analyzerId);
            a.IsOnline = false; a.OfflineSince = DateTime.UtcNow.AddHours(-3);
            await db.SaveChangesAsync();
            return 0;
        });
        var offline = await Json(await Technician.GetAsync($"{Lab}/routing/offline"));
        Assert.Contains(offline["analyzers"]!.AsArray(), a => S(a!["analyzerId"]) == analyzerId && a!["offlineMinutes"]!.GetValue<int>() >= 170);
        Assert.Equal(HttpStatusCode.Forbidden, (await Registrar.GetAsync($"{Lab}/routing/offline")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Registrar.PostAsync($"{Lab}/routing/offline/run", null)).StatusCode);
        var run = await Json(await Admin.PostAsync($"{Lab}/routing/offline/run", null));
        Assert.NotNull(run["moved"]);
    }

    // ---- FR-MIS-020: пошук е-направлення повертає блок інтервенцій
    [Fact]
    public async Task Ehealth_lookup_returns_the_interventions_block()
    {
        var res = await Json(await Registrar.GetAsync($"{Lab}/referrals/ehealth/lookup?number=0002-2026-B8M4"));
        var interventions = res["interventions"]!.AsArray();
        Assert.Single(interventions);
        Assert.Equal(S(res["serviceCode"]), S(interventions[0]!["interventionCode"]));
        Assert.NotNull(interventions[0]!["readiness"]);
        Assert.NotNull(res["matchingProfiles"] ?? res["profiles"]);
    }
}
