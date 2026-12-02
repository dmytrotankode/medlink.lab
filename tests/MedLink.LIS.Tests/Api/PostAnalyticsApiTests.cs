using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.EhealthKit;

namespace MedLink.LIS.Tests.Api;

/// <summary>Постаналітика: вхід пацієнта за одноразовим кодом, шаблони сповіщень у БД, архів бланка при видачі, довідник CITO SLA.</summary>
public class PostAnalyticsApiTests : IClassFixture<NotifyApiFactory>
{
    private const string Lab = "/api/v1/lab";
    private readonly NotifyApiFactory _f;
    public PostAnalyticsApiTests(NotifyApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    private Task SetContacts(string? email, string? phone) => _f.Db(async db =>
    {
        await db.NotifyChannelSettings.ExecuteDeleteAsync();
        var p = await db.Patients.FirstAsync(x => x.Id == Patient);
        p.Email = email; p.Phone = phone;
        return await db.SaveChangesAsync();
    });

    [Fact]
    public async Task Patient_signs_in_with_a_one_time_code_and_gets_only_own_cards()
    {
        await SetContacts("otp.patient@example.org", null);
        _f.Smtp.Sent.Clear();
        var anon = _f.CreateClient();
        var options = await Json(await anon.GetAsync($"{Lab}/portal-auth/options"));
        Assert.True(options["email"]!.GetValue<bool>());

        var unknown = await Json(await anon.PostAsJsonAsync($"{Lab}/portal-auth/code", new { contact = "nobody-" + Guid.NewGuid().ToString("N")[..6] + "@example.org" }));
        Assert.True(unknown["sent"]!.GetValue<bool>());
        Assert.Empty(_f.Smtp.Sent);

        var sent = await Json(await anon.PostAsJsonAsync($"{Lab}/portal-auth/code", new { contact = "OTP.Patient@example.org" }));
        Assert.Equal("EMAIL", S(sent["channel"]));
        Assert.DoesNotContain("otp.patient", S(sent["recipient"]));
        var mail = Assert.Single(_f.Smtp.Sent);
        Assert.Equal("otp.patient@example.org", mail.To[0].Address);
        var code = Regex.Match(mail.Body, @"\b\d{6}\b").Value;
        Assert.Equal(6, code.Length);

        var wrong = code == "000000" ? "111111" : "000000";
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync($"{Lab}/portal-auth/verify", new { contact = "otp.patient@example.org", code = wrong })).StatusCode);
        var ok = await Json(await anon.PostAsJsonAsync($"{Lab}/portal-auth/verify", new { contact = "otp.patient@example.org", code }));
        var patient = Assert.Single(ok["patients"]!.AsArray())!;
        Assert.Equal(Patient, S(patient["patientId"]));
        var config = _f.Services.GetRequiredService<IConfiguration>();
        Assert.True(PortalAccess.Validate(config, S(patient["access"]), Patient, DateTime.UtcNow));
        Assert.False(PortalAccess.Validate(config, S(patient["access"]), Guid.NewGuid().ToString(), DateTime.UtcNow));

        // код одноразовий
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync($"{Lab}/portal-auth/verify", new { contact = "otp.patient@example.org", code })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync($"{Lab}/portal-auth/code", new { contact = "abc" })).StatusCode);
    }

    [Fact]
    public async Task Templates_are_stored_per_lab_validated_and_reset_to_default()
    {
        var list = await Json(await Admin.GetAsync($"{Lab}/notifications/templates"));
        Assert.Contains(list["items"]!.AsArray(), t => S(t!["code"]) == NotifyTemplates.ResultReady && S(t["kind"]) == "EMAIL");

        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Courier).PutAsJsonAsync($"{Lab}/notifications/templates/RESULT_READY/EMAIL", new { subject = "x", body = "{link}", attachReport = true, isActive = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PutAsJsonAsync($"{Lab}/notifications/templates/RESULT_READY/EMAIL", new { subject = "Готово", body = "Без посилання", attachReport = true, isActive = true })).StatusCode);
        await Json(await Admin.PutAsJsonAsync($"{Lab}/notifications/templates/RESULT_READY/EMAIL", new { subject = "Ваші аналізи готові", body = "Перегляньте: {link}", attachReport = true, isActive = true }));
        var custom = (await Json(await Admin.GetAsync($"{Lab}/notifications/templates")))["items"]!.AsArray().Single(t => S(t!["code"]) == NotifyTemplates.ResultReady && S(t["kind"]) == "EMAIL")!;
        Assert.Equal(("Ваші аналізи готові", true), (S(custom["subject"]), custom["isCustom"]!.GetValue<bool>()));

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var other = (await Json(await adminB.GetAsync($"{Lab}/notifications/templates")))["items"]!.AsArray().Single(t => S(t!["code"]) == NotifyTemplates.ResultReady && S(t["kind"]) == "EMAIL")!;
        Assert.False(other["isCustom"]!.GetValue<bool>());

        Assert.True((await Admin.DeleteAsync($"{Lab}/notifications/templates/RESULT_READY/EMAIL")).IsSuccessStatusCode);
        var back = (await Json(await Admin.GetAsync($"{Lab}/notifications/templates")))["items"]!.AsArray().Single(t => S(t!["code"]) == NotifyTemplates.ResultReady && S(t["kind"]) == "EMAIL")!;
        Assert.False(back["isCustom"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Release_archives_the_report_version_one()
    {
        var orderId = await _f.ReleasedOrderAsync(new { });
        var archive = (await Json(await Admin.GetAsync($"{Lab}/orders/{orderId}/report/archive"))).AsArray();
        var v1 = Assert.Single(archive)!;
        Assert.Equal(1, v1["versionNo"]!.GetValue<int>());
        Assert.True(v1["isCurrent"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Cito_norm_comes_from_the_rules_and_breaches_are_listed()
    {
        try
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PutAsJsonAsync($"{Lab}/cito/sla-rules", new[] { new { kind = "DEFAULT", minutes = 2 } })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PutAsJsonAsync($"{Lab}/cito/sla-rules", new[] { new { kind = "WHATEVER", minutes = 30 } })).StatusCode);
            await Json(await Admin.PutAsJsonAsync($"{Lab}/cito/sla-rules", new[] { new { kind = "DEFAULT", minutes = 30 } }));
            var rules = await Json(await Admin.GetAsync($"{Lab}/cito/sla-rules"));
            Assert.Equal(30, rules["defaultMinutes"]!.GetValue<int>());

            var reg = _f.As(DemoDataSeeder.Registrar);
            var o = await Json(await reg.PostAsJsonAsync($"{Lab}/orders", new { patientId = Patient, isUrgentCito = true, testIds = new[] { "GLU" } }));
            var orderId = S(o["id"]);
            var order = await _f.Db(db => db.Orders.AsNoTracking().SingleAsync(x => x.Id == orderId));
            Assert.Equal(30, order.SlaMinutes);
            Assert.NotNull(order.SlaDueAt);

            var from = DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-dd");
            var to = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd");
            var breaches = await Json(await Admin.GetAsync($"{Lab}/cito/sla-breaches?from={from}&to={to}"));
            Assert.NotNull(breaches["total"]);
            Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Courier).PutAsJsonAsync($"{Lab}/cito/sla-rules", Array.Empty<object>())).StatusCode);
        }
        finally
        {
            await Admin.PutAsJsonAsync($"{Lab}/cito/sla-rules", Array.Empty<object>());
        }
    }
}
