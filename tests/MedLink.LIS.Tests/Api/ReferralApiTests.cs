using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ReferralApiTests
{
    private const string Patient = "0b000000-0000-0000-0000-000000000006";
    private readonly LisApiFactory _f;
    public ReferralApiTests(LisApiFactory f) => _f = f;

    private EhealthMockState Mock => _f.Services.GetRequiredService<EhealthMockState>();
    private EhealthMockState.Registry Registry => Mock.For(_f.TenantId);

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private async Task<T> Db<T>(Func<LisDbContext, Task<T>> f)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        using var tenantScope = TestTenantScope.Enter(db, _f.TenantId);
        return await f(db);
    }

    // Our facility id as the server sees it: tenant settings, or the simulated one when they are empty (other tests in the collection may set them).
    private async Task<string> OwnLegalEntityAsync()
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        using var tenantScope = TestTenantScope.Enter(db, _f.TenantId);
        return scope.ServiceProvider.GetRequiredService<IEhealthTenantIdentity>().LegalEntityId(_f.TenantId)!;
    }

    private async Task<string> NewReferralAsync(string number, string? patientId = Patient, DateTime? expires = null, string? programId = null, bool mirror = true,
        decimal issued = 1, decimal remaining = 1, string? lastName = null)
    {
        string id;
        if (mirror)
        {
            id = await Db(async db =>
            {
                var r = new EheIncomingMedicalReferral
                {
                    RefNumber = number, Caption = "Біохімічний аналіз крові", TenantId = _f.TenantId, PatientCardId = patientId,
                    ServiceCatalogServiceId = await db.ServiceCatalog.Where(s => s.Code == "LAB-BIOCHEM").Select(s => s.Id).FirstAsync(),
                    MedicalReferralCategoryId = await db.ReferralCategoryIdAsync(MedLinkDefaults.ReferralCategoryLaboratoryCode), StatusId = await db.EnumRecordIdAsync("MedicalReferralStatus", "active"),
                    ProcessingStatusInEhealthId = await db.EnumRecordIdAsync("MedicalReferralProcessingStatusInEhealth", "new"), PriorityId = MedLinkEnums.EmptyGuid, ExpirationDate = expires ?? DateTime.UtcNow.AddDays(30)
                };
                db.Referrals.Add(r);
                await db.SaveChangesAsync();
                return r.Id;
            });
        }
        else id = Guid.NewGuid().ToString();
        var sr = Registry.Register(number, patientId, "LAB-BIOCHEM", programId, lastName, id);
        sr.ExpirationDate = expires ?? DateTime.UtcNow.AddDays(30);
        sr.Quantity = issued; sr.RemainingQuantity = remaining;
        return id;
    }

    private Task<string?> ProcessingAsync(string refId) => Db(async db => (await db.Referrals.AsNoTracking().Include(r => r.ProcessingStatus).FirstAsync(r => r.Id == refId)).ProcessingStatus?.Code);

    [Fact]
    public async Task Lookup_reports_eligibility_counters_and_matching_profiles_and_needs_the_referrals_right()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var number = "T-" + Guid.NewGuid().ToString("N")[..8];
        await NewReferralAsync(number, issued: 2, remaining: 1);
        var ok = await Json(await reg.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={number}&patientId={Patient}"));
        Assert.True(ok["canUse"]!.GetValue<bool>());
        Assert.Equal(("ESOZ", "active", 2m, 1m, false), (S(ok["source"]), S(ok["ehealthStatus"]), ok["quantityIssued"]!.GetValue<decimal>(), ok["quantityRemaining"]!.GetValue<decimal>(), ok["worked"]!.GetValue<bool>()));
        Assert.Contains(ok["matchingProfiles"]!.AsArray(), p => S(p!["code"]) == "PROF_BIOCHEM_BASE");
        var other = await Json(await reg.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={number}&patientId=0b000000-0000-0000-0000-000000000001"));
        Assert.False(other["canUse"]!.GetValue<bool>());
        Assert.Contains(other["problems"]!.AsArray(), p => S(p).Contains("іншому пацієнту"));

        var expired = "T-" + Guid.NewGuid().ToString("N")[..8];
        await NewReferralAsync(expired, expires: DateTime.UtcNow.AddDays(-2));
        var exp = await Json(await reg.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={expired}"));
        Assert.Contains(exp["problems"]!.AsArray(), p => S(p).Contains("Термін дії"));
        Assert.Equal(HttpStatusCode.NotFound, (await reg.GetAsync("/api/v1/lab/referrals/ehealth/lookup?number=NO-SUCH")).StatusCode);

        var courier = _f.As(DemoDataSeeder.Courier);
        Assert.Equal(HttpStatusCode.Forbidden, (await courier.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={number}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await courier.GetAsync("/api/v1/lab/referrals/journal")).StatusCode);
        await Json(await _f.As(DemoDataSeeder.Technician).GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={number}"));
    }

    [Fact]
    public async Task Unknown_locally_referral_is_found_in_ehealth_and_stored_in_the_tenant_that_looked_it_up()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var number = "T-" + Guid.NewGuid().ToString("N")[..8];
        var srId = await NewReferralAsync(number, mirror: false, issued: 3, remaining: 2);
        Assert.False(await Db(db => db.Referrals.AnyAsync(r => r.RefNumber == number)));
        var found = await Json(await reg.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={number}&patientId={Patient}"));
        Assert.Equal("ESOZ", S(found["source"]));
        Assert.True(found["canUse"]!.GetValue<bool>());
        var mirror = await Db(db => db.Referrals.AsNoTracking().Include(r => r.Status).FirstAsync(r => r.RefNumber == number));
        Assert.Equal((srId, "active", "active", 3m, 2m, Patient, Patient, _f.TenantId), (mirror.EhealthId, mirror.EhealthStatus, mirror.Status!.Code, mirror.QuantityIssued, mirror.QuantityRemaining, mirror.EhealthPatientId, mirror.PatientCardId, mirror.TenantId));
        Assert.NotNull(mirror.ServiceCatalogServiceId);
        Assert.NotNull(mirror.LastSyncedAt);
        Assert.Equal(HttpStatusCode.NotFound, (await reg.GetAsync("/api/v1/lab/referrals/ehealth/lookup?number=NOT-IN-ESOZ")).StatusCode);

        Registry.ServiceRequests[srId].RemainingQuantity = 1;
        Registry.ServiceRequests[srId].Status = "recalled";
        var again = await Json(await reg.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={number}"));
        Assert.False(again["canUse"]!.GetValue<bool>());
        Assert.Contains(again["problems"]!.AsArray(), p => S(p).Contains("статус «recalled»"));
        var synced = await Db(db => db.Referrals.AsNoTracking().Include(r => r.Status).FirstAsync(r => r.RefNumber == number));
        Assert.Equal(("recalled", 1m), (synced.Status!.Code, synced.QuantityRemaining));

        var tenantB = await _f.CreateTenantAsync();
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            await db.RunAsTenantAsync(tenantB.TenantId, async () =>
            {
                db.ReferralCategories.Add(new EheMedicalReferralCategory { Code = MedLinkDefaults.ReferralCategoryLaboratoryCode, Name = "Лабораторне дослідження", TenantId = tenantB.TenantId });
                await db.SaveChangesAsync();
            });
        }
        var b = await _f.AsAsync(tenantB);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={number}")).StatusCode);
        Assert.Single(await Db(db => db.Referrals.AsNoTracking().Where(r => r.RefNumber == number).ToListAsync()));
        Assert.Equal(S(found["id"]), S((await Json(await reg.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={number}")))["id"]));
    }

    [Fact]
    public async Task Nothing_left_to_receive_is_marked_already_worked_and_cannot_be_used()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var number = "T-" + Guid.NewGuid().ToString("N")[..8];
        await NewReferralAsync(number, issued: 1, remaining: 0);
        var info = await Json(await reg.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={number}&patientId={Patient}"));
        Assert.True(info["worked"]!.GetValue<bool>());
        Assert.False(info["canUse"]!.GetValue<bool>());
        Assert.Contains(info["problems"]!.AsArray(), p => S(p) == ReferralService.AlreadyWorkedMessage);
        Assert.Equal(1, info["problems"]!.AsArray().Count(p => S(p) == ReferralService.AlreadyWorkedMessage));
        var order = await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, ehealthReferralNumber = number, testIds = new[] { "GLU" } });
        Assert.Equal(HttpStatusCode.Conflict, order.StatusCode);
        Assert.Contains(ReferralService.AlreadyWorkedMessage, S(JsonNode.Parse(await order.Content.ReadAsStringAsync())!["detail"]));
    }

    [Fact]
    public async Task Referral_rules_cover_another_facility_surname_and_category()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var taken = "T-" + Guid.NewGuid().ToString("N")[..8];
        var takenId = await NewReferralAsync(taken);
        Registry.ServiceRequests[takenId].UsedByLegalEntity = "11111111-2222-4333-8444-555555555555";
        var t = await Json(await reg.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={taken}"));
        Assert.Contains(t["problems"]!.AsArray(), p => S(p) == "Направлення вже використовується іншим закладом");
        Registry.ServiceRequests[takenId].UsedByLegalEntity = await OwnLegalEntityAsync();
        Assert.True((await Json(await reg.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={taken}")))["canUse"]!.GetValue<bool>());

        var surname = "T-" + Guid.NewGuid().ToString("N")[..8];
        await NewReferralAsync(surname, lastName: "Інакшенко");
        var s = await Json(await reg.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={surname}&patientId={Patient}"));
        Assert.Contains(s["problems"]!.AsArray(), p => S(p) == "Прізвище в направленні не збігається з пацієнтом замовлення");
        Assert.True((await Json(await reg.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={surname}")))["canUse"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.Conflict, (await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, ehealthReferralNumber = surname, testIds = new[] { "GLU" } })).StatusCode);

        var category = "T-" + Guid.NewGuid().ToString("N")[..8];
        var categoryId = await NewReferralAsync(category);
        Registry.ServiceRequests[categoryId].Category = "409063005";
        var c = await Json(await reg.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={category}"));
        Assert.Contains(c["problems"]!.AsArray(), p => S(p) == "Категорія направлення в ЕСОЗ не «лабораторна процедура»");
    }

    [Fact]
    public async Task Referral_without_program_is_taken_locally_released_and_completed_only_after_the_report_is_registered()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var tech = _f.As(DemoDataSeeder.Technician);
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var number = "T-" + Guid.NewGuid().ToString("N")[..8];
        var refId = await NewReferralAsync(number);

        var o1 = await Json(await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, ehealthReferralNumber = number, profileIds = new[] { "PROF_BIOCHEM_BASE" } }));
        Assert.Equal("EHEALTH", S(o1["referralType"]));
        Assert.Equal(number, S(o1["referralNumber"]));
        Assert.Equal("in_progress", await ProcessingAsync(refId));
        Assert.False(await Db(db => db.Referrals.Where(r => r.Id == refId).Select(r => r.UsedInEhealth).FirstAsync()));
        Assert.DoesNotContain(Mock.Calls, c => c.Contains($"{refId}/actions/use"));
        var dup = await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, ehealthReferralNumber = number, testIds = new[] { "GLU" } });
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);
        await Json(await reg.PostAsJsonAsync($"/api/v1/lab/orders/{S(o1["id"])}/cancel", new { reason = "Помилка реєстрації" }));
        Assert.Equal("new", await ProcessingAsync(refId));
        Assert.DoesNotContain(Mock.Calls, c => c.Contains($"{refId}/actions/release"));

        var o2 = await Json(await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, ehealthReferralId = refId, testIds = new[] { "GLU" } }));
        var orderId = S(o2["id"]);
        var barcode = S(o2["samples"]![0]!["barcode"]);
        await Json(await tech.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        await Json(await tech.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/receive", new { }));
        var testId = S(o2["tests"]![0]!["id"]);
        var row = await Json(await tech.PutAsJsonAsync($"/api/v1/lab/results/{testId}", new { numericValue = 5.0 }));
        if (S(row["status"]) != "AUTO_VERIFIED") await Json(await doctor.PostAsJsonAsync($"/api/v1/lab/results/{testId}/verify", new { }));
        await Json(await doctor.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/release", new { }));
        var released = await Db(db => db.Referrals.AsNoTracking().Include(x => x.Status).FirstAsync(x => x.Id == refId));
        Assert.Equal(("active", (DateTime?)null), (released.Status!.Code, released.CompleteDateInEhealth));
        Assert.DoesNotContain(Mock.Calls, c => c.Contains($"{refId}/actions/complete"));
        var cert = await EhealthKit.LoginAsync(doctor);
        await _f.SignAndSubmitAsync(doctor, orderId, cert);
        await _f.Pump();
        var (r, reportId) = await Db(async db => (await db.Referrals.AsNoTracking().Include(x => x.Status).Include(x => x.ProcessingStatus).FirstAsync(x => x.Id == refId), await db.Orders.Where(o => o.Id == orderId).Select(o => o.DiagnosticReportId).FirstAsync()));
        Assert.Equal(("completed", "completed"), (r.Status!.Code, r.ProcessingStatus!.Code));
        Assert.Equal(reportId, r.CompletedWithItemEntityId);
        Assert.Equal("DiagnosticReport", r.CompletedWithItemEntityName);
        Assert.NotNull(r.CompleteDateInEhealth);
        var report = await Db(db => db.DiagnosticReports.AsNoTracking().FirstAsync(x => x.Id == reportId));
        Assert.Equal(refId, report.EhealthIncomingMedicalReferralId);
        var log = (await Json(await doctor.GetAsync("/api/v1/lab/ehealth/exchange-log?take=500")))["items"]!.AsArray();
        Assert.Contains(log, l => S(l!["method"]) == "GET" && S(l["url"]).StartsWith($"/patients/service_requests?requisition={number}"));
        var complete = log.First(l => S(l!["method"]) == "PATCH" && S(l["url"]) == $"/patients/service_requests/{refId}/actions/complete")!;
        Assert.Contains("\"completed_with\"", S(complete["requestJson"]));
        Assert.Contains("diagnostic_report", S(complete["requestJson"]));
        Assert.Equal(200, complete["statusCode"]!.GetValue<int>());
        var again = await Json(await reg.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={number}"));
        Assert.False(again["canUse"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Referral_with_program_calls_use_with_program_waits_for_the_job_and_releases_on_cancel()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var number = "T-" + Guid.NewGuid().ToString("N")[..8];
        var refId = await NewReferralAsync(number, programId: "9183a36b-4d45-4244-9339-63d81cd08d9c");
        var o = await Json(await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, ehealthReferralNumber = number, testIds = new[] { "GLU" } }));
        Assert.Contains(Mock.Calls, c => c.StartsWith("PATCH") && c.Contains($"/service_requests/{refId}/actions/use"));
        Assert.Contains(Mock.Calls, c => c.StartsWith("GET /jobs/"));
        Assert.Equal("9183a36b-4d45-4244-9339-63d81cd08d9c", await Db(db => db.Referrals.Where(r => r.Id == refId).Select(r => r.EhealthProgramId).FirstAsync()));
        Assert.True(await Db(db => db.Referrals.Where(r => r.Id == refId).Select(r => r.UsedInEhealth).FirstAsync()));
        Assert.Equal(("in_progress", await OwnLegalEntityAsync()), (Registry.ServiceRequests[refId].ProgramProcessingStatus, Registry.ServiceRequests[refId].UsedByLegalEntity));
        await Json(await reg.PostAsJsonAsync($"/api/v1/lab/orders/{S(o["id"])}/cancel", new { reason = "Помилка реєстрації" }));
        Assert.Contains(Mock.Calls, c => c.StartsWith("PATCH") && c.Contains($"/service_requests/{refId}/actions/release"));
        Assert.Null(Registry.ServiceRequests[refId].UsedByLegalEntity);
        Assert.False(await Db(db => db.Referrals.Where(r => r.Id == refId).Select(r => r.UsedInEhealth).FirstAsync()));
        Assert.Equal("new", await ProcessingAsync(refId));

        var failing = "T-" + Guid.NewGuid().ToString("N")[..8];
        var failingId = await NewReferralAsync(failing, programId: "9183a36b-4d45-4244-9339-63d81cd08d9c");
        Mock.QueueJobFailure("use", 409, "Service request already used");
        var refused = await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, ehealthReferralNumber = failing, testIds = new[] { "GLU" } });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("ЕСОЗ не взяла направлення в роботу", S(JsonNode.Parse(await refused.Content.ReadAsStringAsync())!["detail"]));
        Assert.Equal("new", await ProcessingAsync(failingId));
    }

    [Fact]
    public async Task Paper_internal_external_and_self_referrals_and_journal()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var paperNo = "П-" + Guid.NewGuid().ToString("N")[..6];
        var paper = await Json(await reg.PostAsJsonAsync("/api/v1/lab/orders", new
        {
            patientId = Patient, testIds = new[] { "GLU" },
            paperReferral = new { number = paperNo, date = "2026-10-01", requesterEmployeeName = "Петренко І.І.", requesterLegalEntityName = "КНП «ЦПМСД №5»", requesterLegalEntityEdrpou = "01234567" }
        }));
        Assert.Equal("PAPER", S(paper["referralType"]));
        Assert.Equal(paperNo, S(paper["referralNumber"]));
        Assert.Equal("КНП «ЦПМСД №5»", S(paper["referrerOrganizationName"]));
        var pr = await Db(db => db.PaperReferrals.AsNoTracking().FirstAsync(p => p.RefNumber == paperNo));
        Assert.Equal(PaperReferralStatuses.Active, pr.Status);
        Assert.Equal(Patient, pr.PatientCardId);

        var internalOrder = await Json(await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, doctorId = DemoDataSeeder.Doctor, testIds = new[] { "GLU" } }));
        Assert.Equal("INTERNAL", S(internalOrder["referralType"]));
        var byName = await Json(await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, referralType = "INTERNAL", referrerDoctorName = "Бондар Андрій Сергійович", testIds = new[] { "GLU" } }));
        Assert.Equal(("INTERNAL", "Бондар Андрій Сергійович"), (S(byName["referralType"]), S(byName["referrerDoctorName"])));
        var ext = await Json(await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, referralType = "EXTERNAL_CLINIC", referrerOrganizationName = "Клініка «Здоров'я»", referrerDoctorName = "Іваненко О.П.", referrerNumber = "ZD-778", testIds = new[] { "GLU" } }));
        Assert.Equal("EXTERNAL_CLINIC", S(ext["referralType"]));
        Assert.Equal("ZD-778", S(ext["referralNumber"]));
        var self = await Json(await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, testIds = new[] { "GLU" } }));
        Assert.Equal("SELF", S(self["referralType"]));

        Assert.Equal(HttpStatusCode.BadRequest, (await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, referralType = "INTERNAL", testIds = new[] { "GLU" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, referralType = "EXTERNAL_CLINIC", testIds = new[] { "GLU" } })).StatusCode);

        var number = "T-" + Guid.NewGuid().ToString("N")[..8];
        await NewReferralAsync(number, issued: 2, remaining: 2);
        var eOrder = await Json(await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, ehealthReferralNumber = number, testIds = new[] { "GLU" } }));

        var journal = await Json(await reg.GetAsync($"/api/v1/lab/referrals/journal?search={Uri.EscapeDataString(paperNo)}"));
        var item = Assert.Single(journal["items"]!.AsArray());
        Assert.Equal("Паперове направлення", S(item!["referralTypeName"]));
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var all = await Json(await reg.GetAsync($"/api/v1/lab/referrals/journal?from={today}&to={today}"));
        foreach (var t in new[] { "PAPER", "INTERNAL", "EXTERNAL_CLINIC", "SELF", "EHEALTH" })
            Assert.True(all["summary"]!.AsArray().First(s => S(s!["type"]) == t)!["count"]!.GetValue<int>() >= 1, t);
        var items = all["items"]!.AsArray();
        var eRow = items.First(i => S(i!["orderId"]) == S(eOrder["id"]))!;
        Assert.Equal((2m, 2m, false, "Невідомо"), (eRow["quantityIssued"]!.GetValue<decimal>(), eRow["quantityRemaining"]!.GetValue<decimal>(), eRow["worked"]!.GetValue<bool>(), S(eRow["referrer"])));
        Assert.Null(items.First(i => S(i!["orderId"]) == S(self["id"]))!["referrer"]);
        var yesterday = DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-dd");
        Assert.DoesNotContain((await Json(await reg.GetAsync($"/api/v1/lab/referrals/journal?to={yesterday}")))["items"]!.AsArray(), i => S(i!["orderId"]) == S(eOrder["id"]));
    }
}
