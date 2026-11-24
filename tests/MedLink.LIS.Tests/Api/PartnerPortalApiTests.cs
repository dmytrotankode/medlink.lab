using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class PartnerPortalApiTests
{
    private const string Api = "/api/v1/lab/";
    private readonly LisApiFactory _f;
    public PartnerPortalApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Problem(HttpResponseMessage r, HttpStatusCode status)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static async Task SetModules(HttpClient admin, Dictionary<string, bool> modules) =>
        await Json(await admin.PutAsJsonAsync(Api + "settings/lab", new { modules }));

    private async Task WithModules(Dictionary<string, bool> on, Func<Task> body)
    {
        await SetModules(Admin, on);
        try { await body(); }
        finally { await SetModules(Admin, on.ToDictionary(k => k.Key, _ => false)); }
    }

    private HttpClient Partner(string key)
    {
        var c = _f.CreateClient();
        c.DefaultRequestHeaders.Add(PartnerPortalService.Header, key);
        return c;
    }

    private IConfiguration Config => _f.Services.GetRequiredService<IConfiguration>();

    private async Task<(int Final, int Preliminary)> ReportSizesAsync(string orderId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var reports = scope.ServiceProvider.GetRequiredService<ReportService>();
        return await db.RunAsTenantAsync(_f.TenantId, async () =>
            ((await reports.PdfAsync(orderId, "localhost", "final"))!.Length, (await reports.PdfAsync(orderId, "localhost", "preliminary"))!.Length));
    }

    [Fact]
    public async Task Doctor_portal_off_by_default_key_admin_only_shown_once_hashed_and_revoked_key_refused()
    {
        var off = await Problem(await Admin.PostAsJsonAsync(Api + "partner-keys", new { kind = "DOCTOR", subjectId = DemoDataSeeder.Doctor }), HttpStatusCode.NotFound);
        Assert.Equal("MODULE_DISABLED", off["code"]?.GetValue<string>());

        await WithModules(new() { ["doctorPortal"] = true }, async () =>
        {
            await Problem(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync(Api + "partner-keys", new { kind = "DOCTOR", subjectId = DemoDataSeeder.Doctor }), HttpStatusCode.Forbidden);
            await Problem(await _f.As(DemoDataSeeder.Doctor).GetAsync(Api + "partner-keys"), HttpStatusCode.Forbidden);
            await Problem(await Admin.PostAsJsonAsync(Api + "partner-keys", new { kind = "DOCTOR", subjectId = DemoDataSeeder.Doctor, days = 731 }), HttpStatusCode.BadRequest);
            await Problem(await Admin.PostAsJsonAsync(Api + "partner-keys", new { kind = "CLINIC", subjectId = "CLINIC-ZD" }), HttpStatusCode.NotFound);
            var issued = await Json(await Admin.PostAsJsonAsync(Api + "partner-keys", new { kind = "DOCTOR", subjectId = DemoDataSeeder.Doctor, issuedTo = "Лікар (тест)", days = 30 }));
            var key = S(issued["key"]);
            Assert.StartsWith("mlp_", key);
            var list = await Admin.GetStringAsync(Api + "partner-keys?kind=DOCTOR");
            Assert.DoesNotContain(key, list);
            Assert.Contains(S(issued["id"]), list);
            var row = await _f.Db(db => db.PartnerAccesses.AsNoTracking().FirstAsync(a => a.Id == S(issued["id"])));
            Assert.Equal(PartnerPortalService.Hash(key), row.KeyHash);
            Assert.Equal(key[^4..], row.KeyHint);

            Assert.Equal("PARTNER_KEY_REQUIRED", (await Problem(await _f.CreateClient().GetAsync(Api + "partner/me"), HttpStatusCode.Unauthorized))["code"]?.GetValue<string>());
            Assert.Equal("PARTNER_KEY_INVALID", (await Problem(await Partner("mlp_wrong").GetAsync(Api + "partner/me"), HttpStatusCode.Forbidden))["code"]?.GetValue<string>());
            var me = await Json(await Partner(key).GetAsync(Api + "partner/me"));
            Assert.Equal("DOCTOR", S(me["kind"]));
            Assert.False(me["canCreateOrders"]!.GetValue<bool>());
            Assert.NotNull((await _f.Db(db => db.PartnerAccesses.AsNoTracking().FirstAsync(a => a.Id == S(issued["id"])))).LastUsedAt);

            await Json(await Admin.PostAsync(Api + $"partner-keys/{S(issued["id"])}/revoke", null));
            var revoked = await Problem(await Partner(key).GetAsync(Api + "partner/orders"), HttpStatusCode.Forbidden);
            Assert.Equal("PARTNER_KEY_INVALID", revoked["code"]?.GetValue<string>());
            Assert.Null(revoked["items"]);
            Assert.Contains("REVOKED", await Admin.GetStringAsync(Api + "partner-keys?kind=DOCTOR"));

            var expiring = await Json(await Admin.PostAsJsonAsync(Api + "partner-keys", new { kind = "DOCTOR", subjectId = DemoDataSeeder.Doctor, days = 1 }));
            await _f.Db(async db => { var a = await db.PartnerAccesses.FirstAsync(x => x.Id == S(expiring["id"])); a.ExpiresAt = DateTime.UtcNow.AddMinutes(-1); await db.SaveChangesAsync(); return 0; });
            Assert.Equal("PARTNER_KEY_INVALID", (await Problem(await Partner(S(expiring["key"])).GetAsync(Api + "partner/me"), HttpStatusCode.Forbidden))["code"]?.GetValue<string>());
        });
    }

    [Fact]
    public async Task Doctor_sees_only_own_orders_released_results_final_form_once_published_and_critical_without_values()
    {
        await WithModules(new() { ["doctorPortal"] = true }, async () =>
        {
            var orderId = await _f.ReleasedOrderAsync(new { doctorId = DemoDataSeeder.Doctor });
            var key = S((await Json(await Admin.PostAsJsonAsync(Api + "partner-keys", new { kind = "DOCTOR", subjectId = DemoDataSeeder.Doctor })))["key"]);
            var otherKey = S((await Json(await Admin.PostAsJsonAsync(Api + "partner-keys", new { kind = "DOCTOR", subjectId = DemoDataSeeder.Technician })))["key"]);
            var portal = Partner(key);

            var orders = (await Json(await portal.GetAsync(Api + "partner/orders"))).AsArray();
            Assert.Contains(orders, x => S(x!["id"]) == orderId);
            Assert.DoesNotContain(orderId, await Partner(otherKey).GetStringAsync(Api + "partner/orders"));
            await Problem(await Partner(otherKey).GetAsync(Api + $"partner/orders/{orderId}"), HttpStatusCode.NotFound);
            await Problem(await Partner(otherKey).GetAsync(Api + $"partner/orders/{orderId}/report.pdf"), HttpStatusCode.NotFound);

            var detail = await Json(await portal.GetAsync(Api + $"partner/orders/{orderId}"));
            Assert.Contains("\"value\":\"5", detail.ToJsonString());
            Assert.Equal("RELEASED", S(detail["status"]));
            var pdf = await portal.GetAsync(Api + $"partner/orders/{orderId}/report.pdf");
            Assert.True(pdf.IsSuccessStatusCode, await pdf.Content.ReadAsStringAsync());
            var publishedForm = (await pdf.Content.ReadAsByteArrayAsync()).Length;
            var (finalSize, preliminarySize) = await ReportSizesAsync(orderId);
            Assert.True(Math.Abs(finalSize - preliminarySize) > 100, $"final {finalSize}, preliminary {preliminarySize}");
            Assert.True(Math.Abs(publishedForm - finalSize) < Math.Abs(publishedForm - preliminarySize), $"published order: form {publishedForm}, final {finalSize}, preliminary {preliminarySize}");

            await _f.Db(async db => { var o = await db.Orders.FirstAsync(x => x.Id == orderId); o.PublishPending = true; await db.SaveChangesAsync(); return 0; });
            var pending = await Json(await portal.GetAsync(Api + $"partner/orders/{orderId}"));
            Assert.NotEqual("RELEASED", S(pending["status"]));
            var pendingPdf = await portal.GetAsync(Api + $"partner/orders/{orderId}/report.pdf");
            Assert.True(pendingPdf.IsSuccessStatusCode);
            var pendingForm = (await pendingPdf.Content.ReadAsByteArrayAsync()).Length;
            Assert.True(Math.Abs(pendingForm - preliminarySize) < Math.Abs(pendingForm - finalSize), $"unpublished order: form {pendingForm}, final {finalSize}, preliminary {preliminarySize}");
            var audit = await _f.Db(db => db.AuditLog.AsNoTracking().Where(a => a.EntityId == orderId && a.Action == "PARTNER_REPORT").CountAsync());
            Assert.Equal(2, audit);
            await _f.Db(async db => { var o = await db.Orders.FirstAsync(x => x.Id == orderId); o.PublishPending = false; await db.SaveChangesAsync(); return 0; });

            var o = await _f.Db(db => db.Orders.AsNoTracking().Include(x => x.Tests).FirstAsync(x => x.Id == orderId));
            await _f.Db(async db =>
            {
                db.CriticalAlerts.Add(new LabCriticalAlert { ResultId = Guid.NewGuid().ToString(), OrderTestId = o.Tests[0].Id, OrderId = orderId, PatientId = o.PatientId, TestCode = "GLU", Flag = "HH", EscalateAt = DateTime.UtcNow.AddMinutes(30) });
                await db.SaveChangesAsync();
                return 0;
            });
            var critical = (await Json(await portal.GetAsync(Api + "partner/critical"))).AsArray();
            var c = critical.First(x => S(x!["orderId"]) == orderId)!;
            Assert.Equal("Критично високе", S(c["flagLabel"]));
            Assert.Null(c["value"]);
            Assert.True((await Json(await portal.GetAsync(Api + "partner/orders"))).AsArray().First(x => S(x!["id"]) == orderId)!["hasCritical"]!.GetValue<bool>());
            Assert.DoesNotContain(orderId, await Partner(otherKey).GetStringAsync(Api + "partner/critical"));

            await Problem(await portal.GetAsync(Api + "partner/catalog"), HttpStatusCode.Forbidden);
            await Problem(await portal.PostAsJsonAsync(Api + "partner/orders", new { lastName = "А", firstName = "Б", birthDate = "1990-01-01", codes = new[] { "GLU" } }), HttpStatusCode.Forbidden);
            await Problem(await portal.GetAsync(Api + $"partner/orders/{orderId}/labels"), HttpStatusCode.Forbidden);
            await Problem(await portal.GetAsync(Api + "partner/invoices"), HttpStatusCode.Forbidden);

            await SetModules(Admin, new() { ["doctorPortal"] = false });
            Assert.Equal("MODULE_DISABLED", (await Problem(await portal.GetAsync(Api + "partner/me"), HttpStatusCode.NotFound))["code"]?.GetValue<string>());
        });
    }

    [Fact]
    public async Task Clinic_portal_creates_order_prints_labels_sees_status_and_acts_only_for_own_client()
    {
        await WithModules(new() { ["clinicPortal"] = true }, async () =>
        {
            await Problem(await Admin.PostAsJsonAsync(Api + "partner-keys", new { kind = "CLINIC", subjectId = "NO-SUCH-CLIENT" }), HttpStatusCode.NotFound);
            await Problem(await Admin.PostAsJsonAsync(Api + "partner-keys", new { kind = "DOCTOR", subjectId = DemoDataSeeder.Doctor }), HttpStatusCode.NotFound);
            var issued = await Json(await Admin.PostAsJsonAsync(Api + "partner-keys", new { kind = "CLINIC", subjectId = "CLINIC-ZD", issuedTo = "Реєстратура клініки" }));
            var portal = Partner(S(issued["key"]));
            var me = await Json(await portal.GetAsync(Api + "partner/me"));
            Assert.True(me["canCreateOrders"]!.GetValue<bool>());
            var catalog = await Json(await portal.GetAsync(Api + "partner/catalog"));
            Assert.Contains(catalog["tests"]!.AsArray(), t => S(t!["code"]) == "GLU");

            await Problem(await portal.PostAsJsonAsync(Api + "partner/orders", new { lastName = "Без", firstName = "Дати", codes = new[] { "GLU" } }), HttpStatusCode.BadRequest);
            await Problem(await portal.PostAsJsonAsync(Api + "partner/orders", new { lastName = "Х", firstName = "Y", birthDate = "1990-01-01", codes = new[] { "NO_SUCH" } }), HttpStatusCode.BadRequest);
            var suffix = Guid.NewGuid().ToString("N")[..5];
            var created = await Json(await portal.PostAsJsonAsync(Api + "partner/orders", new { lastName = "Порталенко" + suffix, firstName = "Ольга", birthDate = "1991-02-03", gender = "F", clinicNumber = "P-" + suffix, doctorName = "Лікар клініки", codes = new[] { "GLU" } }));
            var orderId = S(created["id"]);

            var staffView = await Json(await Admin.GetAsync(Api + $"orders/{orderId}"));
            Assert.Contains("EXTERNAL_CLINIC", staffView.ToJsonString());
            var payerId = await _f.Db(db => db.Payers.AsNoTracking().Where(p => p.Code == "CLINIC-ZD").Select(p => p.Id).FirstAsync());
            Assert.Equal(payerId, await _f.Db(db => db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.PayerId).FirstAsync()));
            var again = await Json(await portal.PostAsJsonAsync(Api + "partner/orders", new { lastName = "Порталенко" + suffix, firstName = "Ольга", birthDate = "1991-02-03", codes = new[] { "GLU" } }));
            Assert.Equal(await _f.Db(db => db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.PatientId).FirstAsync()),
                await _f.Db(db => db.Orders.AsNoTracking().Where(o => o.Id == S(again["id"])).Select(o => o.PatientId).FirstAsync()));
            var list = (await Json(await portal.GetAsync(Api + $"partner/orders?search=P-{suffix}"))).AsArray();
            Assert.Single(list);
            Assert.Equal("P-" + suffix, S(list[0]!["clinicNumber"]));
            Assert.NotEmpty((await Json(await portal.GetAsync(Api + $"partner/orders/{orderId}/labels"))).AsArray());
            await Problem(await portal.GetAsync(Api + $"partner/orders/{orderId}/report.pdf"), HttpStatusCode.Conflict);

            var foreign = await _f.ReleasedOrderAsync(new { });
            await Problem(await portal.GetAsync(Api + $"partner/orders/{foreign}/labels"), HttpStatusCode.NotFound);
            Assert.DoesNotContain(foreign, await portal.GetStringAsync(Api + "partner/orders"));

            var invoices = await portal.GetStringAsync(Api + "partner/invoices");
            Assert.DoesNotContain("printUrl", invoices);
            await Problem(await portal.GetAsync(Api + $"partner/invoices/{Guid.NewGuid()}/print"), HttpStatusCode.NotFound);
        });
    }

    [Fact]
    public async Task Partner_key_works_only_inside_its_tenant()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await WithModules(new() { ["doctorPortal"] = true }, async () =>
        {
            var orderA = await _f.ReleasedOrderAsync(new { doctorId = DemoDataSeeder.Doctor });
            await Problem(await adminB.PostAsJsonAsync(Api + "partner-keys", new { kind = "DOCTOR", subjectId = tenantB.EmployeeId }), HttpStatusCode.NotFound);
            await SetModules(adminB, new() { ["doctorPortal"] = true });
            await Problem(await adminB.PostAsJsonAsync(Api + "partner-keys", new { kind = "DOCTOR", subjectId = DemoDataSeeder.Doctor }), HttpStatusCode.NotFound);
            var keyB = await Json(await adminB.PostAsJsonAsync(Api + "partner-keys", new { kind = "DOCTOR", subjectId = tenantB.EmployeeId }));
            var keyA = await Json(await Admin.PostAsJsonAsync(Api + "partner-keys", new { kind = "DOCTOR", subjectId = DemoDataSeeder.Doctor }));
            var portalB = Partner(S(keyB["key"]));
            Assert.Equal(tenantB.EmployeeId, S((await Json(await portalB.GetAsync(Api + "partner/me")))["subjectId"]));
            Assert.Empty((await Json(await portalB.GetAsync(Api + "partner/orders"))).AsArray());
            await Problem(await portalB.GetAsync(Api + $"partner/orders/{orderA}"), HttpStatusCode.NotFound);
            Assert.DoesNotContain(S(keyA["id"]), await adminB.GetStringAsync(Api + "partner-keys"));
            await Problem(await adminB.PostAsync(Api + $"partner-keys/{S(keyA["id"])}/revoke", null), HttpStatusCode.NotFound);
            Assert.Contains(orderA, await Partner(S(keyA["key"])).GetStringAsync(Api + "partner/orders"));
            await SetModules(adminB, new() { ["doctorPortal"] = false });
            await Problem(await portalB.GetAsync(Api + "partner/me"), HttpStatusCode.NotFound);
            await Json(await Partner(S(keyA["key"])).GetAsync(Api + "partner/me"));
        });
    }

    [Fact]
    public async Task Patient_portal_opens_by_signed_link_refuses_expired_foreign_or_missing_code_and_staff_need_the_right()
    {
        var orderId = await _f.ReleasedOrderAsync(new { });
        var patientId = await _f.Db(db => db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.PatientId).FirstAsync());
        var anon = _f.CreateClient();

        await Problem(await _f.As(DemoDataSeeder.Courier).GetAsync(Api + $"portal-links/{patientId}"), HttpStatusCode.Forbidden);
        var link = await Json(await _f.As(DemoDataSeeder.Registrar).GetAsync(Api + $"portal-links/{patientId}"));
        var token = S(link["access"]);
        Assert.Equal($"/portal/{patientId}/orders?access={Uri.EscapeDataString(token)}", S(link["path"]));
        Assert.True(link["expiresAt"]!.GetValue<DateTime>() > DateTime.UtcNow.AddDays(80));

        Assert.Equal("PORTAL_ACCESS_REQUIRED", (await Problem(await anon.GetAsync(Api + $"portal/{patientId}/orders"), HttpStatusCode.Unauthorized))["code"]?.GetValue<string>());
        var byQuery = (await Json(await anon.GetAsync(Api + $"portal/{patientId}/orders?access={Uri.EscapeDataString(token)}"))).AsArray();
        Assert.Contains(byQuery, o => S(o!["id"]) == orderId);
        var withHeader = _f.CreateClient();
        withHeader.DefaultRequestHeaders.Add(PortalAccess.Header, token);
        Assert.Equal(orderId, S((await Json(await withHeader.GetAsync(Api + $"portal/{patientId}/orders/{orderId}")))["id"]));
        Assert.True((await withHeader.GetAsync(Api + $"portal/{patientId}/orders/{orderId}/report.pdf")).IsSuccessStatusCode);
        await Json(await withHeader.GetAsync(Api + $"portal/{patientId}/trend/GLU"));
        await Json(await withHeader.GetAsync(Api + $"portal/{patientId}/history"));
        await Json(await withHeader.GetAsync(Api + $"portal/{patientId}/notifications"));

        var expired = PortalAccess.CreateToken(Config, patientId, DateTime.UtcNow.AddDays(-10), 3);
        Assert.Equal("PORTAL_ACCESS_INVALID", (await Problem(await anon.GetAsync(Api + $"portal/{patientId}/orders?access={Uri.EscapeDataString(expired)}"), HttpStatusCode.Forbidden))["code"]?.GetValue<string>());
        var other = await _f.Db(db => db.Patients.AsNoTracking().Where(p => p.Id != patientId).Select(p => p.Id).FirstAsync());
        await Problem(await anon.GetAsync(Api + $"portal/{other}/orders?access={Uri.EscapeDataString(token)}"), HttpStatusCode.Forbidden);
        await Problem(await anon.GetAsync(Api + $"portal/{patientId}/orders?access=forged.token"), HttpStatusCode.Forbidden);

        Assert.Contains((await Json(await _f.As(DemoDataSeeder.Registrar).GetAsync(Api + $"portal/{patientId}/orders"))).AsArray(), o => S(o!["id"]) == orderId);
        await Problem(await _f.As(DemoDataSeeder.Courier).GetAsync(Api + $"portal/{patientId}/orders/{orderId}"), HttpStatusCode.Forbidden);
        Assert.Equal(orderId, S((await Json(await _f.As(DemoDataSeeder.Courier).GetAsync(Api + $"portal/{patientId}/orders/{orderId}?access={Uri.EscapeDataString(token)}")))["id"]));
        await Problem(await _f.As(DemoDataSeeder.Courier).GetAsync(Api + $"portal/{patientId}/orders/{orderId}?access={Uri.EscapeDataString(expired)}"), HttpStatusCode.Forbidden);

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Problem(await adminB.GetAsync(Api + $"portal/{patientId}/orders"), HttpStatusCode.NotFound);
        await Problem(await adminB.GetAsync(Api + $"portal-links/{patientId}"), HttpStatusCode.NotFound);
        var patientB = await _f.Db(async db =>
        {
            var p = new OrdPatient { LastName = "Іншого", Name = "Тенанта", Caption = "Іншого Тенанта", Birthday = new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc), Sex = "female" };
            db.Patients.Add(p);
            await db.SaveChangesAsync();
            return p.Id;
        }, tenantB.TenantId);
        var tokenB = S((await Json(await adminB.GetAsync(Api + $"portal-links/{patientB}")))["access"]);
        Assert.Empty((await Json(await anon.GetAsync(Api + $"portal/{patientB}/orders?access={Uri.EscapeDataString(tokenB)}"))).AsArray());
        await Problem(await anon.GetAsync(Api + $"portal/{patientB}/orders/{orderId}?access={Uri.EscapeDataString(tokenB)}"), HttpStatusCode.NotFound);
    }
}
