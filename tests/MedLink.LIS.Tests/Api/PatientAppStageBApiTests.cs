using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.LabFlow;

// Етап B інтеграції застосунку пацієнта (PIS): службовий ключ PATIENT_APP, прив'язка профілів (ІПН+дата / підтвердження реєстратора), ізоляція прив'язаних пацієнтів,
// підписане посилання на PDF, відкликання при reopen, сповіщення й подія RESULT_CORRECTED.

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class PatientAppStageBApiTests
{
    private const string Lab = "/api/v1/lab";
    private const string KeyHeader = "X-MedLink-Patient-App-Key";
    private readonly LisApiFactory _f;
    public PatientAppStageBApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Registrar => _f.As(DemoDataSeeder.Registrar);
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private async Task<(string Id, string Key)> IssueKeyAsync(string name = "Шлюз PIS (тест)")
    {
        var issued = await Json(await Admin.PostAsJsonAsync($"{Lab}/patient-app-keys", new { name }));
        return (S(issued["id"]), S(issued["key"]));
    }

    private HttpClient App(string key)
    {
        var c = _f.CreateClient();
        c.DefaultRequestHeaders.Add(KeyHeader, key);
        return c;
    }

    private async Task<(string Id, string Inn)> PatientWithInnAsync(string prefix, string? inn = null)
    {
        var id = await NewPatient(_f, prefix);
        inn ??= Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString();
        await _f.InTenantAsync(async db => { var p = await db.Patients.FirstAsync(x => x.Id == id); p.Ipn = inn; await db.SaveChangesAsync(); return 0; });
        return (id, inn);
    }

    private static object LinkBody(string profile, string inn, string birth = "1985-05-05", bool consent = true) => new { externalProfileId = profile, inn, birthDate = birth, consentConfirmed = consent };

    private async Task<JsonNode> Release(FlowOrder o, string code, double value)
    {
        var r = await Enter(_f, DemoDataSeeder.Technician, o, code, value);
        if (r["releasedAt"] == null) await Doctor.PostAsJsonAsync($"{Lab}/results/{o.Test(code)}/verify", new { comment = "Перевірено" });
        var order = await Json(await Admin.GetAsync($"{Lab}/orders/{o.OrderId}"));
        if (S(order["status"]) != "RELEASED") await Doctor.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/release", new { });
        return r;
    }

    private async Task<(string Patient, string Inn, FlowOrder Order)> ReleasedPatientAsync(string prefix)
    {
        var code = await NewCustomTest(_f);
        var (patient, inn) = await PatientWithInnAsync(prefix);
        var o = await ReceivedOrder(_f, new[] { code }, patient);
        await Release(o, code, 5.0);
        return (patient, inn, o);
    }

    private static string Problem409Code(JsonNode body) => S(body["code"]);

    // ------------------------------------------------------------------ ключі

    [Fact]
    public async Task Key_is_issued_once_stored_as_hash_and_needs_the_right()
    {
        await Problem(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Lab}/patient-app-keys", new { name = "Не мій" }), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Technician).GetAsync($"{Lab}/patient-app-keys"), HttpStatusCode.Forbidden);
        await Problem(await Admin.PostAsJsonAsync($"{Lab}/patient-app-keys", new { name = "" }), HttpStatusCode.BadRequest);

        var (id, key) = await IssueKeyAsync();
        Assert.StartsWith("mla_", key);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();
        var row = await _f.InTenantAsync(db => db.PartnerAccesses.AsNoTracking().FirstAsync(a => a.Id == id));
        Assert.Equal(hash, row.KeyHash);
        Assert.Equal(PartnerKinds.PatientApp, row.Kind);
        Assert.DoesNotContain(key, row.KeyHint);
        var list = await Json(await Admin.GetAsync($"{Lab}/patient-app-keys"));
        Assert.DoesNotContain(key, list.ToJsonString());
        Assert.Contains(list.AsArray(), k => S(k!["id"]) == id && S(k["state"]) == "ACTIVE");
        // ключі застосунку не потрапляють у список ключів порталів лікаря/клініки й не відкривають /partner
        Assert.DoesNotContain((await Json(await Admin.GetAsync($"{Lab}/partner-keys"))).AsArray(), k => S(k!["id"]) == id);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.CreateClient().SendAsync(new HttpRequestMessage(HttpMethod.Get, $"{Lab}/partner/me") { Headers = { { "X-MedLink-Partner-Key", key } } })).StatusCode);
        // без ключа — 401, невідомий — 403
        Assert.Equal(HttpStatusCode.Unauthorized, (await _f.CreateClient().GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=x")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await App("mla_unknown").GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=x")).StatusCode);
    }

    [Fact]
    public async Task Rotation_keeps_links_old_key_works_during_grace_and_revoked_keys_stop_at_once()
    {
        var (patient, inn, _) = await ReleasedPatientAsync("Ротація");
        var (id, key) = await IssueKeyAsync();
        await Json(await App(key).PostAsJsonAsync($"{Lab}/integration/patient-app/link", LinkBody("rot-1", inn)));

        var rotated = await Json(await Admin.PostAsJsonAsync($"{Lab}/patient-app-keys/{id}/rotate", new { graceHours = 2 }));
        var fresh = S(rotated["current"]!["key"]);
        Assert.NotEqual(key, fresh);
        Assert.Equal(patient, S((await Json(await App(fresh).GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=rot-1")))["patientId"]));   // прив'язки спільні для інтеграції
        Assert.Equal(HttpStatusCode.OK, (await App(key).GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=rot-1")).StatusCode);   // старий ще діє
        var oldRow = await _f.InTenantAsync(db => db.PartnerAccesses.AsNoTracking().FirstAsync(a => a.Id == id));
        Assert.True(oldRow.ExpiresAt <= DateTime.UtcNow.AddHours(2).AddMinutes(1));

        await Json(await Admin.PostAsJsonAsync($"{Lab}/patient-app-keys/{S(rotated["current"]!["id"])}/rotate", new { graceHours = 0 }));   // миттєва заміна: попередній відкликано
        Assert.Equal(HttpStatusCode.Forbidden, (await App(fresh).GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=rot-1")).StatusCode);

        var (revokeId, revokeKey) = await IssueKeyAsync();
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsJsonAsync($"{Lab}/patient-app-keys/{revokeId}/revoke", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await App(revokeKey).GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=rot-1")).StatusCode);
        await Problem(await Admin.PostAsJsonAsync($"{Lab}/patient-app-keys/{revokeId}/rotate", new { }), HttpStatusCode.Conflict);
    }

    // ------------------------------------------------------------------ прив'язка

    [Fact]
    public async Task Link_by_inn_and_birthdate_requires_consent_and_never_matches_by_name()
    {
        var (_, key) = await IssueKeyAsync();
        var app = App(key);
        var (patient, inn) = await PatientWithInnAsync("Збіг");

        await Problem(await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", LinkBody("p-no-consent", inn, consent: false)), HttpStatusCode.BadRequest);
        await Problem(await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", new { externalProfileId = "p-no-consent", inn, birthDate = "1985-05-05" }), HttpStatusCode.BadRequest);
        await Problem(await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", new { externalProfileId = "p-x", consentConfirmed = true }), HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.NotFound, (await app.GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=p-no-consent")).StatusCode);

        // збіг лише за парою: чужа дата або чужий ІПН — не знайдено (ПІБ не використовується взагалі)
        await Problem(await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", LinkBody("p-wrong", inn, "1990-01-01")), HttpStatusCode.NotFound);
        await Problem(await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", LinkBody("p-wrong", "0000000001")), HttpStatusCode.NotFound);

        var created = await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", LinkBody("p-1", inn));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await Json(created);
        Assert.Equal(patient, S(body["patientId"]));
        Assert.Equal("INN_BIRTHDATE", S(body["matchedBy"]));
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", LinkBody("p-1", inn))).StatusCode);   // повтор — ідемпотентно
        Assert.Equal(patient, S((await Json(await app.GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=p-1")))["patientId"]));
        // профіль уже прив'язано до цього пацієнта; інший пацієнт того ж профілю — конфлікт
        var (_, inn2) = await PatientWithInnAsync("Інший");
        await Problem(await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", LinkBody("p-1", inn2)), HttpStatusCode.Conflict);
        var link = await _f.InTenantAsync(db => db.PatientAppLinks.AsNoTracking().SingleAsync(l => l.ExternalProfile == "p-1"));
        Assert.True(link.ConsentConfirmed);
        Assert.NotNull(link.ConsentAt);
    }

    [Fact]
    public async Task Ambiguous_match_goes_to_the_manual_queue_and_explicit_patient_id_needs_the_registrar()
    {
        var (_, key) = await IssueKeyAsync();
        var app = App(key);
        var (first, inn) = await PatientWithInnAsync("Дубль");
        var (second, _) = await PatientWithInnAsync("Дубль", inn);

        var ambiguous = await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", LinkBody("amb-1", inn));
        Assert.Equal(HttpStatusCode.Conflict, ambiguous.StatusCode);
        var problem = JsonNode.Parse(await ambiguous.Content.ReadAsStringAsync())!;
        Assert.Equal("PATIENT_LINK_AMBIGUOUS", Problem409Code(problem));
        Assert.NotNull(problem["requestId"]);
        Assert.Equal(HttpStatusCode.NotFound, (await app.GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=amb-1")).StatusCode);   // автоматичної прив'язки немає
        await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", LinkBody("amb-1", inn));   // повтор не плодить запити
        var queue = (await Json(await Registrar.GetAsync($"{Lab}/patient-app-links/requests?status=PENDING"))).AsArray().Where(r => S(r!["externalProfileId"]) == "amb-1").ToList();
        var request = Assert.Single(queue)!;
        Assert.Equal("AMBIGUOUS", S(request["reason"]));
        Assert.Equal(new[] { first, second }.OrderBy(x => x), request["candidatePatientIds"]!.AsArray().Select(x => S(x)).OrderBy(x => x));
        Assert.DoesNotContain(inn, request.ToJsonString());   // ІПН лише в маскованому вигляді
        Assert.EndsWith(inn[^4..], S(request["innMasked"]));

        // право реєстратора потрібне; техніку відмовлено
        await Problem(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Lab}/patient-app-links/requests/{S(request["id"])}/resolve", new { patientId = first }), HttpStatusCode.Forbidden);
        await Problem(await Registrar.PostAsJsonAsync($"{Lab}/patient-app-links/requests/{S(request["id"])}/resolve", new { }), HttpStatusCode.BadRequest);
        var resolved = await Json(await Registrar.PostAsJsonAsync($"{Lab}/patient-app-links/requests/{S(request["id"])}/resolve", new { patientId = second, note = "Звірено за паспортом" }));
        Assert.Equal(second, S(resolved["patientId"]));
        var after = await Json(await app.GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=amb-1"));
        Assert.Equal(second, S(after["patientId"]));
        Assert.Equal("REGISTRAR", S(after["matchedBy"]));
        await Problem(await Registrar.PostAsJsonAsync($"{Lab}/patient-app-links/requests/{S(request["id"])}/resolve", new { patientId = first }), HttpStatusCode.Conflict);   // запит закрито

        // явний patientId без доказу: 409 + запит; після підтвердження — прив'язка
        var explicitTry = await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", new { externalProfileId = "exp-1", patientId = first, consentConfirmed = true });
        Assert.Equal(HttpStatusCode.Conflict, explicitTry.StatusCode);
        Assert.Equal("PATIENT_LINK_CONFIRMATION_REQUIRED", Problem409Code(JsonNode.Parse(await explicitTry.Content.ReadAsStringAsync())!));
        Assert.Equal(HttpStatusCode.NotFound, (await app.GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=exp-1")).StatusCode);
        var explicitRequest = Assert.Single((await Json(await Registrar.GetAsync($"{Lab}/patient-app-links/requests?status=PENDING"))).AsArray().Where(r => S(r!["externalProfileId"]) == "exp-1"))!;
        Assert.Equal("EXPLICIT_PATIENT", S(explicitRequest["reason"]));
        await Json(await Registrar.PostAsJsonAsync($"{Lab}/patient-app-links/requests/{S(explicitRequest["id"])}/reject", new { note = "Не підтверджено" }));
        Assert.Equal(HttpStatusCode.NotFound, (await app.GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=exp-1")).StatusCode);
        await Problem(await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", new { externalProfileId = "exp-2", patientId = Guid.NewGuid().ToString(), consentConfirmed = true }), HttpStatusCode.NotFound);
    }

    // ------------------------------------------------------------------ ізоляція

    [Fact]
    public async Task Key_reads_only_linked_patients_and_audit_records_each_call_without_personal_data()
    {
        var (a, innA, orderA) = await ReleasedPatientAsync("ЗвA");
        var (b, _, orderB) = await ReleasedPatientAsync("ЗвB");
        var (keyId, key) = await IssueKeyAsync();
        var app = App(key);
        await Json(await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", LinkBody("iso-a", innA)));

        var list = (await Json(await app.GetAsync($"{Lab}/portal/{a}/orders"))).AsArray();
        Assert.Equal(orderA.OrderId, S(Assert.Single(list)!["id"]));
        Assert.Equal(HttpStatusCode.OK, (await app.GetAsync($"{Lab}/portal/{a}/orders/{orderA.OrderId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.GetAsync($"{Lab}/portal/{a}/orders?envelope=1&updatedSince=2000-01-01T00:00:00Z")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.GetAsync($"{Lab}/portal/{a}/history")).StatusCode);
        // чужий замовлення під своїм пацієнтом — 404; чужий пацієнт — 403 для будь-якого ресурсу
        Assert.Equal(HttpStatusCode.NotFound, (await app.GetAsync($"{Lab}/portal/{a}/orders/{orderB.OrderId}")).StatusCode);
        foreach (var path in new[] { $"portal/{b}/orders", $"portal/{b}/orders/{orderB.OrderId}", $"portal/{b}/orders/{orderB.OrderId}/report.pdf", $"portal/{b}/history", $"portal/{b}/notifications" })
        {
            var denied = await app.GetAsync($"{Lab}/{path}");
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            Assert.Equal("PATIENT_APP_NOT_LINKED", S(JsonNode.Parse(await denied.Content.ReadAsStringAsync())!["code"]));
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await app.GetAsync($"{Lab}/portal/not-a-guid/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.GetAsync($"{Lab}/integration/patient-app/orders/{orderB.OrderId}/report-link")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.GetAsync($"{Lab}/integration/patient-app/orders/{Guid.NewGuid()}/report-link")).StatusCode);
        // інший ключ тієї ж організації без прив'язок не бачить нікого
        var (_, otherKey) = await IssueKeyAsync("Інший шлюз");
        Assert.Equal(HttpStatusCode.Forbidden, (await App(otherKey).GetAsync($"{Lab}/portal/{a}/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await App(otherKey).GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=iso-a")).StatusCode);

        var rows = await _f.InTenantAsync(db => db.AuditLog.AsNoTracking().Where(l => l.EntityId == keyId && l.Action.StartsWith("PATIENT_APP_")).ToListAsync());
        Assert.Contains(rows, r => r.Action == "PATIENT_APP_CALL" && r.UserId == "patient-app:" + keyId && r.AfterJson!.Contains($"portal/{a}/orders"));
        Assert.Contains(rows, r => r.Action == "PATIENT_APP_DENIED" && r.AfterJson!.Contains(b));
        var names = await _f.InTenantAsync(db => db.Patients.AsNoTracking().Where(p => p.Id == a || p.Id == b).Select(p => p.LastName!).ToListAsync());
        Assert.All(rows, r => Assert.All(names.Append(innA), n => Assert.DoesNotContain(n, (r.AfterJson ?? "") + (r.Comment ?? ""))));
    }

    [Fact]
    public async Task Revoked_link_closes_portal_access_and_already_issued_pdf_links()
    {
        var (a, innA, orderA) = await ReleasedPatientAsync("Відкл");
        var (_, key) = await IssueKeyAsync();
        var app = App(key);
        await Json(await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", LinkBody("rev-1", innA)));
        var link = S((await Json(await app.GetAsync($"{Lab}/integration/patient-app/orders/{orderA.OrderId}/report-link")))["url"]);
        Assert.Equal(HttpStatusCode.OK, (await _f.CreateClient().GetAsync(link)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await app.DeleteAsync($"{Lab}/integration/patient-app/link?externalProfileId=rev-1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=rev-1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.DeleteAsync($"{Lab}/integration/patient-app/link?externalProfileId=rev-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.GetAsync($"{Lab}/portal/{a}/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.GetAsync($"{Lab}/integration/patient-app/orders/{orderA.OrderId}/report-link")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.CreateClient().GetAsync(link)).StatusCode);   // посилання діє лише поки є прив'язка

        // повторна прив'язка (після нової згоди) відновлює доступ; відкликання співробітником теж працює
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", LinkBody("rev-1", innA))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.GetAsync($"{Lab}/portal/{a}/orders")).StatusCode);
        var id = (await _f.InTenantAsync(db => db.PatientAppLinks.AsNoTracking().SingleAsync(l => l.ExternalProfile == "rev-1"))).Id;
        Assert.Equal(HttpStatusCode.OK, (await Registrar.PostAsJsonAsync($"{Lab}/patient-app-links/{id}/revoke", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.GetAsync($"{Lab}/portal/{a}/orders")).StatusCode);
    }

    [Fact]
    public async Task Merged_duplicate_returns_the_main_card_for_resolve_and_portal()
    {
        var (dup, innDup, orderDup) = await ReleasedPatientAsync("Злиття");
        var (_, key) = await IssueKeyAsync();
        var app = App(key);
        await Json(await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", LinkBody("mrg-1", innDup)));
        var (main, _) = await PatientWithInnAsync("Основна", innDup);   // картка того ж пацієнта, створена вже після прив'язки
        await Json(await Admin.PostAsJsonAsync($"{Lab}/patients/{dup}/merge", new { targetId = main, reason = "Дублікат картки", confirm = true }));

        Assert.Equal(main, S((await Json(await app.GetAsync($"{Lab}/integration/patient-app/resolve?externalProfileId=mrg-1")))["patientId"]));
        var viaMain = (await Json(await app.GetAsync($"{Lab}/portal/{main}/orders"))).AsArray();
        Assert.Contains(viaMain, o => S(o!["id"]) == orderDup.OrderId);
        Assert.Equal(HttpStatusCode.OK, (await app.GetAsync($"{Lab}/portal/{dup}/orders/{orderDup.OrderId}")).StatusCode);   // старий id перенаправляється на основну картку
    }

    // ------------------------------------------------------------------ підписане посилання на PDF

    [Fact]
    public async Task Report_link_is_short_lived_signed_and_returns_the_same_pdf_as_the_portal()
    {
        var (a, innA, orderA) = await ReleasedPatientAsync("Лінк");
        var (b, innB, orderB) = await ReleasedPatientAsync("ЛінкБ");
        var (keyId, key) = await IssueKeyAsync();
        var app = App(key);
        var anon = _f.CreateClient();
        await Json(await app.PostAsJsonAsync($"{Lab}/integration/patient-app/link", LinkBody("pdf-a", innA)));

        var issued = await Json(await app.GetAsync($"{Lab}/integration/patient-app/orders/{orderA.OrderId}/report-link?version=1"));
        var url = S(issued["url"]);
        var ttl = (issued["expiresAt"]!.GetValue<DateTime>().ToUniversalTime() - DateTime.UtcNow).TotalSeconds;
        Assert.InRange(ttl, 200, 305);   // типово 5 хвилин
        Assert.DoesNotContain(key, url);   // ключ у посилання не потрапляє

        var pdf = await anon.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        Assert.Equal("1", pdf.Headers.GetValues("X-Report-Version").Single());
        var portal = await Admin.GetAsync($"{Lab}/portal/{a}/orders/{orderA.OrderId}/report.pdf?version=1");
        Assert.Equal(portal.Headers.GetValues("X-MedLink-Content-Hash").Single(), pdf.Headers.GetValues("X-MedLink-Content-Hash").Single());
        Assert.Equal(await portal.Content.ReadAsByteArrayAsync(), await pdf.Content.ReadAsByteArrayAsync());
        // без version — поточний бланк
        var current = await anon.GetAsync(S((await Json(await app.GetAsync($"{Lab}/integration/patient-app/orders/{orderA.OrderId}/report-link")))["url"]));
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.GetAsync($"{Lab}/integration/patient-app/orders/{orderA.OrderId}/report-link?version=9")).StatusCode);

        // підробка: змінений підпис, строк, замовлення, пацієнт, версія
        var uri = new Uri(url);
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        string With(string k, string v) { var q = System.Web.HttpUtility.ParseQueryString(uri.Query); q[k] = v; return uri.GetLeftPart(UriPartial.Path) + "?" + q; }
        Assert.Equal(HttpStatusCode.Forbidden, (await anon.GetAsync(With("sig", query["sig"]![..^2] + "AA"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anon.GetAsync(With("exp", (long.Parse(query["exp"]!) + 3600).ToString()))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anon.GetAsync(With("v", "0"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anon.GetAsync(With("p", b))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anon.GetAsync(With("k", Guid.NewGuid().ToString()))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anon.GetAsync(url.Replace(orderA.OrderId, orderB.OrderId))).StatusCode);   // підпис прив'язаний до замовлення
        Assert.Equal(HttpStatusCode.Forbidden, (await anon.GetAsync(uri.GetLeftPart(UriPartial.Path))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anon.GetAsync(uri.GetLeftPart(UriPartial.Path) + "?sig=bad&" + uri.Query[1..])).StatusCode);   // підроблений підпис попереду справжнього

        // прострочене посилання з правильним підписом
        var expired = await _f.InTenantAsync(async db =>
        {
            var svc = new PatientAppService(db, null!, null!, _f.Services.GetRequiredService<IConfiguration>());
            var access = await db.PartnerAccesses.AsNoTracking().FirstAsync(x => x.Id == keyId);
            var exp = DateTimeOffset.UtcNow.AddSeconds(-5).ToUnixTimeSeconds();
            return $"{uri.GetLeftPart(UriPartial.Path)}?p={a}&k={keyId}&v=1&exp={exp}&sig={svc.Sign(access, a, orderA.OrderId, 1, exp)}";
        });
        Assert.Equal(HttpStatusCode.Forbidden, (await anon.GetAsync(expired)).StatusCode);

        // ротація ключа без перехідного періоду знецінює видані посилання; відкликаний ключ — теж
        var rotated = await Json(await Admin.PostAsJsonAsync($"{Lab}/patient-app-keys/{keyId}/rotate", new { graceHours = 0 }));
        Assert.Equal(HttpStatusCode.Forbidden, (await anon.GetAsync(url)).StatusCode);
        var freshUrl = S((await Json(await App(S(rotated["current"]!["key"])).GetAsync($"{Lab}/integration/patient-app/orders/{orderA.OrderId}/report-link?version=1")))["url"]);
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync(freshUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.GetAsync($"{Lab}/integration/patient-app/orders/{orderA.OrderId}/report-link")).StatusCode);
        _ = innB;
    }

    // ------------------------------------------------------------------ reopen відкликає результати (рішення власника)

    [Fact]
    public async Task Reopen_withdraws_released_results_from_the_patient_until_the_order_is_released_again()
    {
        var code = await NewCustomTest(_f);
        var patient = await NewPatient(_f, "Reopen");
        var o = await ReceivedOrder(_f, new[] { code }, patient);
        await Release(o, code, 5.0);
        var before = await Json(await Admin.GetAsync($"{Lab}/portal/{patient}/orders/{o.OrderId}"));
        Assert.Equal("RELEASED", S(before["status"]));
        Assert.Single(before["tests"]!.AsArray());
        Assert.Single((await Json(await Admin.GetAsync($"{Lab}/portal/{patient}/trend/{code}"))).AsArray());

        await Json(await Doctor.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/reopen", new { reason = "Виявлено помилку, повторна перевірка" }));
        var during = await Json(await Admin.GetAsync($"{Lab}/portal/{patient}/orders/{o.OrderId}"));
        Assert.NotEqual("RELEASED", S(during["status"]));
        Assert.NotEqual("READY", S(during["stage"]));
        Assert.Empty(during["tests"]!.AsArray());
        Assert.Equal(0, during["progress"]!["releasedTests"]!.GetValue<int>());
        Assert.Null(during["publishedAt"]);
        Assert.Empty((await Json(await Admin.GetAsync($"{Lab}/portal/{patient}/trend/{code}"))).AsArray());
        Assert.Empty((await Json(await Admin.GetAsync($"{Lab}/portal/{patient}/history")))["tests"]!.AsArray());
        await Problem(await Admin.GetAsync($"{Lab}/portal/{patient}/orders/{o.OrderId}/report.pdf"), HttpStatusCode.Conflict);   // відкритих показників немає

        await Json(await Doctor.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/release", new { }));
        var again = await Json(await Admin.GetAsync($"{Lab}/portal/{patient}/orders/{o.OrderId}"));
        Assert.Equal("RELEASED", S(again["status"]));
        Assert.Single(again["tests"]!.AsArray());
    }

    // ------------------------------------------------------------------ RESULT_CORRECTED: подія вебхука

    [Fact]
    public async Task Corrected_event_is_emitted_for_mis_orders_only_when_the_bridge_is_enabled_and_carries_no_values()
    {
        var (patient, _, order) = await ReleasedPatientAsync("Подія");
        await _f.InTenantAsync(async db => { var o = await db.Orders.FirstAsync(x => x.Id == order.OrderId); o.MisReferralId = Guid.NewGuid().ToString(); await db.SaveChangesAsync(); return 0; });
        var mis = await _f.InTenantAsync(db => db.Orders.AsNoTracking().FirstAsync(x => x.Id == order.OrderId));
        Task Run(bool enabled, int version) => _f.InTenantAsync(async db =>
        {
            var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Lab:MedLink:Enabled"] = enabled ? "true" : "false" }).Build();
            await ResultCorrectionNotifier.OnAmendedAsync(db, cfg, mis, version, "Виправлено помилку введення", DateTime.UtcNow);
            await db.SaveChangesAsync();
            return 0;
        });
        Task<List<LabMisEventLog>> Events() => _f.InTenantAsync(db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == order.OrderId && e.Event == MisEvents.ResultCorrected).ToListAsync());

        await Run(false, 2);
        Assert.Empty(await Events());
        await Run(true, 1);   // версія 1 — не виправлення
        Assert.Empty(await Events());
        await Run(true, 2);
        var e = Assert.Single(await Events());
        Assert.Contains("\"reportVersion\":2", e.Payload);
        Assert.DoesNotContain("value", e.Payload!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(mis.MisReferralId, e.MisReferralId);
        _ = patient;
    }
}

/// <summary>Сповіщення RESULT_CORRECTED: один раз на версію, без значень, з тими ж умовами згоди; не для анонімних і конфіденційних.</summary>
public class PatientAppCorrectionNotificationApiTests : IClassFixture<NotifyApiFactory>
{
    private const string Lab = "/api/v1/lab";
    private readonly NotifyApiFactory _f;
    public PatientAppCorrectionNotificationApiTests(NotifyApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private static string S(JsonNode? n) => n!.GetValue<string>();
    private Task<int> Dispatch() => _f.Services.GetRequiredService<NotificationDispatcher>().RunDueAsync(null, default, _f.TenantId);

    private async Task<FlowOrder> ReleasedWithTwoTestsAsync(string patient, string annulCode, double value)
    {
        var keep = await NewCustomTest(_f);
        var o = await ReceivedOrder(_f, new[] { annulCode, keep }, patient);
        var k = await Enter(_f, DemoDataSeeder.Technician, o, keep, 7);
        var r = await Enter(_f, DemoDataSeeder.Technician, o, annulCode, value);
        // політика верифікації N1 (типово PRECHECK) не автоверифікує без попередньої перевірки — обидва показники верифікує лікар
        if (k["releasedAt"] == null) await Doctor.PostAsJsonAsync($"{Lab}/results/{o.Test(keep)}/verify", new { comment = "Перевірено" });
        if (r["releasedAt"] == null) await Doctor.PostAsJsonAsync($"{Lab}/results/{o.Test(annulCode)}/verify", new { comment = "Перевірено" });
        if (S((await Json(await Admin.GetAsync($"{Lab}/orders/{o.OrderId}")))["status"]) != "RELEASED") await Doctor.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/release", new { });
        return o;
    }

    private async Task<string> PatientAsync(string prefix, bool consent, string email)
    {
        var id = await NewPatient(_f, prefix);
        await _f.InTenantAsync(async db => { var p = await db.Patients.FirstAsync(x => x.Id == id); p.SubscribedToNotifications = consent; p.Email = email; await db.SaveChangesAsync(); return 0; });
        return id;
    }

    private Task<List<LabPatientNotification>> Corrected(string orderId) =>
        _f.InTenantAsync(db => db.Notifications.AsNoTracking().Where(n => n.OrderId == orderId && n.TemplateCode == NotifyTemplates.ResultCorrected).ToListAsync());

    [Fact]
    public async Task Amended_version_queues_one_notification_per_fact_and_the_text_has_no_values()
    {
        var email = $"corr-{Guid.NewGuid():N}@example.org";
        var code = await NewCustomTest(_f);
        var patient = await PatientAsync("Корекція", true, email);
        var o = await ReleasedWithTwoTestsAsync(patient, code, 31415.9);
        Assert.Empty(await Corrected(o.OrderId));   // версія 1 — це «готово», а не виправлення

        await Json(await Doctor.PostAsJsonAsync($"{Lab}/results/{o.Test(code)}/annul", new { reason = "Помилковий зразок: переплутано пробірки" }));
        var row = Assert.Single(await Corrected(o.OrderId));
        Assert.Equal($"result-corrected:{o.OrderId}:2", row.IdempotencyKey);
        Assert.Equal(NotifyChannels.Email, row.Channel);
        Assert.Equal($"/portal/{patient}/orders/{o.OrderId}", row.Payload);

        // ще одна версія в межах debounce не множить сповіщення
        await Json(await Admin.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/report/archive", new { reason = "Уточнення оформлення" }));
        Assert.Single(await Corrected(o.OrderId));

        _f.Smtp.Sent.Clear();
        await Dispatch();
        var sent = _f.Smtp.Sent.Single(m => m.To[0].Address == email && m.Subject.Contains("оновлено"));
        Assert.DoesNotContain("31415", sent.Body);
        Assert.DoesNotContain(code, sent.Body);
        Assert.DoesNotContain("Анульовано", sent.Body);
        Assert.Contains($"/portal/{patient}/orders/{o.OrderId}", sent.Body);
        Assert.Equal(NotifyStatuses.Sent, Assert.Single(await Corrected(o.OrderId)).Status);
        await Dispatch();
        Assert.Single(_f.Smtp.Sent, m => m.To[0].Address == email && m.Subject.Contains("оновлено"));   // повторний прохід не дублює
    }

    [Fact]
    public async Task Without_consent_the_correction_is_recorded_but_skipped_and_nothing_is_sent()
    {
        var email = $"noconsent-{Guid.NewGuid():N}@example.org";
        var code = await NewCustomTest(_f);
        var patient = await PatientAsync("БезЗгоди", false, email);
        var o = await ReleasedWithTwoTestsAsync(patient, code, 12.5);
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/results/{o.Test(code)}/annul", new { reason = "Помилковий зразок: переплутано пробірки" }));
        await Dispatch();
        var row = Assert.Single(await Corrected(o.OrderId));
        Assert.Equal(NotifyStatuses.Skipped, row.Status);
        Assert.Equal(NotifyReasons.NoConsent, row.ReasonCode);
        Assert.DoesNotContain(_f.Smtp.Sent, m => m.To[0].Address == email && m.Subject.Contains("оновлено"));
    }

    [Fact]
    public async Task Anonymous_and_confidential_orders_get_no_correction_notification()
    {
        var anonymousCode = await NewCustomTest(_f);
        var p1 = await PatientAsync("Анонім", true, $"anon-{Guid.NewGuid():N}@example.org");
        var anonymous = await ReleasedWithTwoTestsAsync(p1, anonymousCode, 11.1);
        await _f.InTenantAsync(async db => { (await db.Orders.FirstAsync(x => x.Id == anonymous.OrderId)).IsAnonymous = true; await db.SaveChangesAsync(); return 0; });
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/results/{anonymous.Test(anonymousCode)}/annul", new { reason = "Помилковий зразок: переплутано пробірки" }));
        Assert.Empty(await Corrected(anonymous.OrderId));

        var secretCode = await NewCustomTest(_f);
        var p2 = await PatientAsync("Конфід", true, $"conf-{Guid.NewGuid():N}@example.org");
        var confidential = await ReleasedWithTwoTestsAsync(p2, secretCode, 22.2);
        await _f.InTenantAsync(async db => { (await db.Tests.FirstAsync(t => t.Code == secretCode)).IsConfidential = true; await db.SaveChangesAsync(); return 0; });
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/results/{confidential.Test(secretCode)}/annul", new { reason = "Помилковий зразок: переплутано пробірки" }));
        Assert.Empty(await Corrected(confidential.OrderId));
    }

    [Fact]
    public void Template_text_never_contains_values_and_links_only_to_the_portal()
    {
        foreach (var channel in NotifyChannels.All)
        {
            var (subject, body) = NotifyTemplates.Render(NotifyTemplates.ResultCorrected, channel, "https://lab.example.org/portal/p/orders/o");
            Assert.Contains("https://lab.example.org/portal/p/orders/o", body);
            Assert.Matches("оновлен", subject + body);
        }
        Assert.Equal("Результати виправлено", NotifyTemplates.Label(NotifyTemplates.ResultCorrected));
    }
}
