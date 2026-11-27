// Реєстрація й преаналітика (пакет 2.3): два ідентифікатори при заборі (FR-GAP-002), дозамовлення на взяту пробірку (FR-GAP-054),
// дублікати призначень (FR-GAP-055), згоди на передачу даних (FR-REF-005), планова дата готовності й CITO 45 хв (FR-TND-022, FR-REG-004),
// пошук пацієнта (FR-REG-010), контекст пацієнта у вбудованій матриці (FR-REG-033), підрозділ лабораторії показника (FR-SEC-002).
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class PreanalyticsRegistrationApiTests
{
    private const string Api = "/api/v1/lab/";
    private const string Biochem = "05ec0000-0000-0000-0000-000000000001";
    private readonly LisApiFactory _f;
    public PreanalyticsRegistrationApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    private async Task<JsonNode> NewOrder(string[] tests, string? patientId = null, bool cito = false)
    {
        patientId ??= await NewPatient(_f);
        return await Json(await Admin.PostAsJsonAsync(Api + "orders", new
        {
            patientId, doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.DeptCode), isUrgentCito = cito, testIds = tests
        }));
    }

    private async Task InDemoTenantAsync(Func<LisDbContext, Task> write)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(_f.TenantId, async () => { await write(db); await db.SaveChangesAsync(); });
    }

    // ---------- FR-REG-004 / FR-TND-022: CITO — планова дата не пізніше +45 хв і не пізніше звичайного строку ----------
    [Fact]
    public async Task Cito_order_gets_planned_ready_date_within_45_minutes_and_never_later_than_routine()
    {
        var patient = await NewPatient(_f);
        var cito = await NewOrder(new[] { "GLU" }, patient, cito: true);
        var routine = await NewOrder(new[] { "GLU" }, patient, cito: false);
        var ordered = cito["orderDatetime"]!.GetValue<DateTime>();
        var planned = cito["tests"]![0]!["plannedReadyAt"]!.GetValue<DateTime>();
        Assert.InRange((planned - ordered).TotalMinutes, 0, 46);
        Assert.True(routine["tests"]![0]!["plannedReadyAt"]!.GetValue<DateTime>() >= planned);
    }

    [Fact]
    public void Ready_date_planner_follows_execution_weekdays_turnaround_and_cito()
    {
        var wednesday = new DateTime(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc); // середа, 10:00 за Києвом
        DateTime Kyiv(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), MedLink.LIS.Api.Infrastructure.LabClock.Zone(null));
        // методика «щовівторка», реєстрація в середу → наступний вівторок (01.12.2026)
        Assert.Equal(new DateTime(2026, 12, 1), Kyiv(ReadyDatePlanner.Compute(wednesday, false, 24, "2", null)).Date);
        // щоденна методика зі строком 24 год — того ж дня; 48 год — наступного робочого дня
        Assert.Equal(new DateTime(2026, 11, 25), Kyiv(ReadyDatePlanner.Compute(wednesday, false, 24, null, null)).Date);
        Assert.Equal(new DateTime(2026, 11, 26), Kyiv(ReadyDatePlanner.Compute(wednesday, false, 48, null, null)).Date);
        // CITO — реєстрація + 45 хв навіть для методики «щовівторка»
        Assert.Equal(wednesday.AddMinutes(AnalyticsService.CitoSlaMinutes), ReadyDatePlanner.Compute(wednesday, true, 24, "2", null));
        // після 17:00 за Києвом — не раніше наступного дня; п'ятниця ввечері → понеділок
        var fridayLate = new DateTime(2026, 11, 27, 16, 30, 0, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2026, 11, 30), Kyiv(ReadyDatePlanner.Compute(fridayLate, false, 24, null, null)).Date);
        // send-out: TAT виконавця в робочих днях
        Assert.Equal(new DateTime(2026, 11, 30), Kyiv(ReadyDatePlanner.Compute(wednesday, false, 24, null, 72)).Date);
        Assert.Equal("1,3,5", ReadyDatePlanner.Normalize("5, 1,3"));
        Assert.Null(ReadyDatePlanner.Normalize(""));
        Assert.ThrowsAny<Exception>(() => ReadyDatePlanner.Normalize("9"));
    }

    // ---------- FR-TND-022: дні постановки й строк у довіднику показників ----------
    [Fact]
    public async Task Test_dictionary_validates_execution_weekdays_and_drives_the_planned_ready_date()
    {
        var admin = Admin;
        var id = (await Json(await admin.GetAsync(Api + "dictionaries/tests/GLU")))["id"]!.GetValue<string>();
        await Problem(await admin.PutAsJsonAsync(Api + $"dictionaries/tests/{id}", new { executionWeekdays = "9" }), HttpStatusCode.BadRequest);
        await Problem(await admin.PutAsJsonAsync(Api + $"dictionaries/tests/{id}", new { turnaroundHours = 0 }), HttpStatusCode.BadRequest);
        try
        {
            var saved = await Json(await admin.PutAsJsonAsync(Api + $"dictionaries/tests/{id}", new { executionWeekdays = "2", turnaroundHours = 24 }));
            Assert.Equal("2", saved["executionWeekdays"]!.GetValue<string>());
            var o = await NewOrder(new[] { "GLU" });
            var planned = o["tests"]![0]!["plannedReadyAt"]!.GetValue<DateTime>();
            var kyiv = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(planned, DateTimeKind.Utc), MedLink.LIS.Api.Infrastructure.LabClock.Zone(null));
            Assert.Equal(DayOfWeek.Tuesday, kyiv.DayOfWeek);
        }
        finally
        {
            await Json(await admin.PutAsJsonAsync(Api + $"dictionaries/tests/{id}", new { executionWeekdays = "", turnaroundHours = (int?)null }));
        }
    }

    // ---------- FR-REG-010: пошук пацієнта без урахування регістру й за цифрами телефону ----------
    [Fact]
    public async Task Patient_search_is_case_insensitive_and_finds_phone_by_digits()
    {
        var admin = Admin;
        var tag = Guid.NewGuid().ToString("N")[..6];
        var digits = "067" + Random.Shared.Next(1000000, 9999999);
        var p = await Json(await admin.PostAsJsonAsync(Api + "patients", new { lastName = "Пошуковенко" + tag, firstName = "Олена", birthDate = "1990-01-02", gender = "F", phone = $"{digits[..3]} {digits[3..6]}-{digits[6..8]}-{digits[8..]}" }));
        var id = p["id"]!.GetValue<string>();
        foreach (var q in new[] { "пошуковенко" + tag, "ПОШУКОВЕНКО" + tag, "Пошуковенко" + tag[..4], digits })
        {
            var found = await Json(await admin.GetAsync(Api + "patients?search=" + Uri.EscapeDataString(q)));
            Assert.Contains(id, found["items"]!.AsArray().Select(x => x!["id"]!.GetValue<string>()));
        }
    }

    // ---------- FR-GAP-055: дублікати призначень; FR-REG-033: контекст пацієнта у вбудованій матриці ----------
    [Fact]
    public async Task Duplicate_check_warns_about_the_same_test_within_the_window_and_matrix_marks_it()
    {
        var patient = await NewPatient(_f);
        var first = await NewOrder(new[] { "GLU" }, patient);
        Assert.Empty(first["duplicateWarnings"]!.AsArray());
        var dups = (await Json(await Admin.PostAsJsonAsync(Api + "orders/duplicate-check", new { patientId = patient, testIds = new[] { "GLU", "TSH" } }))).AsArray();
        Assert.Contains(dups, d => d!["testCode"]!.GetValue<string>() == "GLU" && d["orderNumber"]!.GetValue<string>() == first["orderNumber"]!.GetValue<string>());
        Assert.DoesNotContain(dups, d => d!["testCode"]!.GetValue<string>() == "TSH");
        await Problem(await Admin.PostAsJsonAsync(Api + "orders/duplicate-check", new { patientId = patient, testIds = new[] { "GLU" }, windowHours = 0 }), HttpStatusCode.BadRequest);
        await Problem(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync(Api + "orders/duplicate-check", new { patientId = patient, testIds = new[] { "GLU" } }), HttpStatusCode.Forbidden);

        // нове замовлення з тим самим дослідженням — попередження, але не блокування; факт показу в аудиті
        var second = await NewOrder(new[] { "GLU" }, patient);
        Assert.Contains(second["duplicateWarnings"]!.AsArray(), d => d!["orderId"]!.GetValue<string>() == first["id"]!.GetValue<string>());
        var audit = await Json(await Admin.GetAsync(Api + $"audit?action=DUPLICATE_WARNING&entityId={second["id"]!.GetValue<string>()}"));
        Assert.NotEmpty(audit["items"]!.AsArray());

        var matrix = await Json(await Admin.GetAsync(Api + $"dictionaries/order-matrix?patientId={patient}"));
        Assert.Contains("GLU", matrix["patientContext"]!["recentTestCodes"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal(patient, matrix["patientContext"]!["patient"]!["id"]!.GetValue<string>());
    }

    // ---------- FR-REF-005: згоди на передачу даних ----------
    [Fact]
    public async Task Patient_consent_is_recorded_listed_replaced_and_revoked_by_right()
    {
        var admin = Admin;
        var order = await NewOrder(new[] { "GLU" });
        var oid = order["id"]!.GetValue<string>();
        await Problem(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync(Api + $"orders/{oid}/consents", new { recipientKind = "CLINIC", granted = true }), HttpStatusCode.Forbidden);
        await Problem(await admin.PostAsJsonAsync(Api + $"orders/{oid}/consents", new { recipientKind = "MARS", granted = true }), HttpStatusCode.BadRequest);
        await Problem(await admin.PostAsJsonAsync(Api + $"orders/{oid}/consents", new { recipientKind = "CLINIC", method = "TELEPATHY" }), HttpStatusCode.BadRequest);

        var c = await Json(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync(Api + $"orders/{oid}/consents", new { recipientKind = "CLINIC", recipientName = "Клініка", granted = true, method = "WRITTEN", documentRef = "З-1" }));
        Assert.True(c["isActive"]!.GetValue<bool>());
        Assert.Equal("Клініка-направник", c["recipientLabel"]!.GetValue<string>());
        // нова згода того ж виду замінює попередню (попередня — відкликана, історія зберігається)
        var c2 = await Json(await admin.PostAsJsonAsync(Api + $"orders/{oid}/consents", new { recipientKind = "clinic", granted = true, method = "ELECTRONIC" }));
        var list = (await Json(await admin.GetAsync(Api + $"orders/{oid}/consents"))).AsArray();
        Assert.Equal(2, list.Count);
        Assert.False(list.Single(x => x!["id"]!.GetValue<string>() == c["id"]!.GetValue<string>())!["isActive"]!.GetValue<bool>());

        var revoked = await Json(await admin.PostAsync(Api + $"orders/{oid}/consents/{c2["id"]!.GetValue<string>()}/revoke", null));
        Assert.False(revoked["isActive"]!.GetValue<bool>());
        await Problem(await admin.PostAsync(Api + $"orders/{oid}/consents/{c2["id"]!.GetValue<string>()}/revoke", null), HttpStatusCode.Conflict);

        // налаштування «лише за згодою»: без чинної згоди передача заборонена, із згодою — дозволена
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(_f.TenantId, async () =>
        {
            var settings = await db.Settings.FirstAsync();
            var before = settings.RequireTransferConsent;
            try
            {
                Assert.True(await OrderConsentService.AllowsAsync(db, oid, "INSURER"));
                settings.RequireTransferConsent = true;
                await db.SaveChangesAsync();
                Assert.False(await OrderConsentService.AllowsAsync(db, oid, "CLINIC"));
                var ex = await Assert.ThrowsAsync<MedLink.LIS.Api.Infrastructure.ConflictException>(() => OrderConsentService.EnsureAsync(db, oid, "N", "CLINIC"));
                Assert.Equal("CONSENT_REQUIRED", ex.Code);
            }
            finally
            {
                settings.RequireTransferConsent = before;
                await db.SaveChangesAsync();
            }
        });
        await Json(await admin.PostAsJsonAsync(Api + $"orders/{oid}/consents", new { recipientKind = "EXTERNAL_LAB", granted = true }));
        Assert.True(await db.RunAsTenantAsync(_f.TenantId, () => OrderConsentService.AllowsAsync(db, oid, "EXTERNAL_LAB")));
    }

    // ---------- FR-GAP-002: два ідентифікатори при заборі ----------
    [Fact]
    public async Task Collection_requires_matching_second_identifier_and_records_the_method()
    {
        var admin = Admin;
        var order = await NewOrder(new[] { "GLU" }); // дата народження 1985-05-05
        var barcode = order["samples"]![0]!["barcode"]!.GetValue<string>();
        await Problem(await admin.PostAsJsonAsync(Api + $"samples/{barcode}/collect", new { volumeMl = 4.0, checklist = new { idVerified = true, idMethod = "NAME_DOB", birthDate = "1990-01-01" } }), HttpStatusCode.Conflict);
        await Problem(await admin.PostAsJsonAsync(Api + $"samples/{barcode}/collect", new { volumeMl = 4.0, checklist = new { idVerified = true, idMethod = "NAME_DOCUMENT", documentType = "PASSPORT" } }), HttpStatusCode.BadRequest);
        await Problem(await admin.PostAsJsonAsync(Api + $"samples/{barcode}/collect", new { volumeMl = 4.0, checklist = new { idVerified = true, idMethod = "FINGERPRINT" } }), HttpStatusCode.BadRequest);
        var ok = await Json(await admin.PostAsJsonAsync(Api + $"samples/{barcode}/collect", new { volumeMl = 4.0, checklist = new { idVerified = true, idMethod = "NAME_DOB", birthDate = "1985-05-05" } }));
        Assert.Equal("NAME_DOB", ok["patientIdMethod"]!.GetValue<string>());

        // налаштування клініки: без способу ідентифікації забір не виконується
        var settings = Api + "settings/lab";
        await Problem(await admin.PutAsJsonAsync(settings, new { duplicateOrderWindowHours = 99999 }), HttpStatusCode.BadRequest);
        await Json(await admin.PutAsJsonAsync(settings, new { requireTwoPatientIdentifiers = true }));
        try
        {
            Assert.True((await Json(await admin.GetAsync(settings)))["requireTwoPatientIdentifiers"]!.GetValue<bool>());
            var other = await NewOrder(new[] { "GLU" });
            var bc = other["samples"]![0]!["barcode"]!.GetValue<string>();
            await Problem(await admin.PostAsJsonAsync(Api + $"samples/{bc}/collect", new { volumeMl = 4.0, checklist = new { idVerified = true } }), HttpStatusCode.BadRequest);
            var doc = await Json(await admin.PostAsJsonAsync(Api + $"samples/{bc}/collect", new { volumeMl = 4.0, checklist = new { idVerified = true, idMethod = "name_document", documentType = "PASSPORT", documentNumber = "АА123456" } }));
            Assert.Equal("NAME_DOCUMENT", doc["patientIdMethod"]!.GetValue<string>());
        }
        finally { await Json(await admin.PutAsJsonAsync(settings, new { requireTwoPatientIdentifiers = false })); }
    }

    // ---------- FR-GAP-054: дозамовлення на взяту пробірку зі стабільністю ----------
    [Fact]
    public async Task Add_on_after_biomaterial_stability_goes_to_a_new_tube_with_a_warning_and_is_audited()
    {
        var admin = Admin;
        var fresh = await ReceivedOrder(_f, new[] { "GLU" });
        var ok = await Json(await admin.PostAsJsonAsync(Api + $"orders/{fresh.OrderId}/tests", new { testIds = new[] { "K" } }));
        Assert.Empty(ok["warnings"]!.AsArray());
        Assert.Equal(fresh.Barcode, ok["tests"]!.AsArray().First(t => t!["testCode"]!.GetValue<string>() == "K")!["barcode"]!.GetValue<string>());

        var old = await ReceivedOrder(_f, new[] { "GLU" });
        await InDemoTenantAsync(async db => (await db.Samples.FirstAsync(s => s.Barcode == old.Barcode)).CollectedAt = DateTime.UtcNow.AddHours(-100));
        var late = await Json(await admin.PostAsJsonAsync(Api + $"orders/{old.OrderId}/tests", new { testIds = new[] { "K" } }));
        Assert.Contains(late["warnings"]!.AsArray(), w => w!.GetValue<string>().Contains(old.Barcode) && w.GetValue<string>().Contains("нового забору"));
        Assert.NotEqual(old.Barcode, late["tests"]!.AsArray().First(t => t!["testCode"]!.GetValue<string>() == "K")!["barcode"]!.GetValue<string>());
        var audit = await Json(await admin.GetAsync(Api + $"audit?action=ADD_ON&entityId={old.OrderId}"));
        Assert.NotEmpty(audit["items"]!.AsArray());
    }

    // ---------- FR-SEC-002: підрозділ лабораторії обов'язковий для показника ----------
    private static string Code() => "SEC" + Guid.NewGuid().ToString("N")[..6].ToUpper();

    [Fact]
    public async Task Test_without_lab_section_is_rejected_with_field_error()
    {
        var r = await Admin.PostAsJsonAsync(Api + "dictionaries/tests", new { code = Code(), name = "Без підрозділу", unit = "од", biomaterialTypeId = 4, category = "BIOCHEM" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains("labSectionId", await r.Content.ReadAsStringAsync());
        await Problem(await Admin.PostAsJsonAsync(Api + "dictionaries/tests", new { code = Code(), name = "Невідомий підрозділ", labSectionId = "no-such-section", biomaterialTypeId = 4, category = "BIOCHEM" }), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Test_lab_section_cannot_be_cleared_on_update()
    {
        var admin = Admin;
        var created = await Json(await admin.PostAsJsonAsync(Api + "dictionaries/tests", new { code = Code(), name = "З підрозділом", unit = "од", labSectionId = Biochem, biomaterialTypeId = 4, category = "BIOCHEM" }));
        var id = created["id"]!.GetValue<string>();
        await Json(await admin.PutAsJsonAsync(Api + $"dictionaries/tests/{id}", new { name = "Нова назва" }));
        await Problem(await admin.PutAsJsonAsync(Api + $"dictionaries/tests/{id}", new { labSectionId = (string?)null }), HttpStatusCode.BadRequest);
        await Problem(await admin.PutAsJsonAsync(Api + $"dictionaries/tests/{id}", new { labSectionId = "no-such-section" }), HttpStatusCode.BadRequest);
        Assert.Equal(Biochem, (await Json(await admin.GetAsync(Api + $"dictionaries/tests/{id}")))["labSectionId"]!.GetValue<string>());
    }
}
