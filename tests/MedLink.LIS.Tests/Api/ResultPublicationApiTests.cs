using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;
using static MedLink.LIS.Tests.Api.EhealthKit;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ResultPublicationApiTests
{
    private readonly LisApiFactory _f;
    public ResultPublicationApiTests(LisApiFactory f) => _f = f;

    private HttpClient Portal => _f.As(DemoDataSeeder.Doctor);

    private async Task SetMode(string mode, HttpClient? admin = null)
    {
        var s = await Json(await (admin ?? _f.As(DemoDataSeeder.Admin)).PutAsJsonAsync("/api/v1/lab/settings/lab", new { resultPublishOn = mode }));
        Assert.Equal(mode, S(s["resultPublishOn"]));
    }

    private Task<int> ReadyNotifications(string orderId) =>
        _f.Db(db => db.Notifications.AsNoTracking().CountAsync(n => n.OrderId == orderId && n.TemplateCode == "RESULT_READY" && n.IdempotencyKey == "result-ready:" + orderId));

    private Task<List<string?>> PublishedAudit(string orderId) =>
        _f.Db(db => db.AuditLog.AsNoTracking().Where(a => a.Action == "RESULT_PUBLISHED" && a.EntityId == orderId).Select(a => a.AfterJson).ToListAsync());

    private async Task<JsonNode> PortalOrder(string orderId) => await Json(await Portal.GetAsync($"/api/v1/lab/portal/{Patient}/orders/{orderId}"));

    private async Task<bool> InHistory(string orderId) =>
        (await Json(await Portal.GetAsync($"/api/v1/lab/portal/{Patient}/history")))["orders"]!.AsArray().Any(o => S(o!["id"]) == orderId);

    private async Task<string> ReleasedWithReferral()
    {
        var number = "P-" + Guid.NewGuid().ToString("N")[..8];
        await _f.NewMirrorReferralAsync(number);
        return await _f.ReleasedOrderAsync(new { ehealthReferralNumber = number });
    }

    [Fact]
    public async Task Default_mode_publishes_to_patient_when_order_becomes_performed()
    {
        var current = await Json(await _f.As(DemoDataSeeder.Admin).GetAsync("/api/v1/lab/settings/lab"));
        Assert.Equal("RELEASED", S(current["resultPublishOn"]));
        var orderId = await ReleasedWithReferral();

        var portal = await PortalOrder(orderId);
        Assert.Equal("RELEASED", S(portal["status"]));
        Assert.NotNull(portal["releasedAt"]);
        Assert.NotEmpty(portal["tests"]!.AsArray());
        Assert.True(await InHistory(orderId));
        Assert.Equal(1, await ReadyNotifications(orderId));
        Assert.Contains("RELEASED", Assert.Single(await PublishedAudit(orderId)));
        Assert.NotNull(await _f.Db(db => db.Orders.Where(o => o.Id == orderId).Select(o => o.PublishedAt).SingleAsync()));
    }

    [Fact]
    public async Task Signed_mode_holds_the_result_until_the_report_is_signed()
    {
        await SetMode("SIGNED");
        try
        {
            var orderId = await ReleasedWithReferral();
            var before = await PortalOrder(orderId);
            Assert.NotEqual("RELEASED", S(before["status"]));
            Assert.Null(before["releasedAt"]);
            Assert.Empty(before["tests"]!.AsArray());
            Assert.False(await InHistory(orderId));
            Assert.Equal(0, await ReadyNotifications(orderId));
            await Problem(await Portal.GetAsync($"/api/v1/lab/portal/{Patient}/orders/{orderId}/report.pdf"), 409);
            Assert.Equal("RELEASED", S((await Json(await _f.As(DemoDataSeeder.Doctor).GetAsync($"/api/v1/lab/orders/{orderId}")))["status"]));
            Assert.True(await _f.Db(db => db.AuditLog.AsNoTracking().AnyAsync(a => a.Action == "RESULT_PUBLISH_DEFERRED" && a.EntityId == orderId)));

            var doc = _f.As(DemoDataSeeder.Doctor);
            await _f.SignAndSubmitAsync(doc, orderId, await LoginAsync(doc));
            var after = await PortalOrder(orderId);
            Assert.Equal("RELEASED", S(after["status"]));
            Assert.NotEmpty(after["tests"]!.AsArray());
            Assert.True(await InHistory(orderId));
            Assert.Equal(1, await ReadyNotifications(orderId));
            Assert.Contains("SIGNED", Assert.Single(await PublishedAudit(orderId)));
        }
        finally { await SetMode("RELEASED"); }
    }

    [Fact]
    public async Task Signed_mode_publishes_orders_without_ehealth_code_on_release()
    {
        await SetMode("SIGNED");
        try
        {
            var reg = _f.As(DemoDataSeeder.Registrar); var tech = _f.As(DemoDataSeeder.Technician); var doctor = _f.As(DemoDataSeeder.Doctor);
            var o = await Json(await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, testIds = new[] { "GLU" } }));
            var orderId = S(o["id"]); var barcode = S(o["samples"]![0]!["barcode"]); var tid = S(o["tests"]![0]!["id"]);
            await Json(await tech.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 4.0 }));
            await Json(await tech.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/receive", new { }));
            var row = await Json(await tech.PutAsJsonAsync($"/api/v1/lab/results/{tid}", new { numericValue = 5.0 }));
            if (S(row["status"]) != "AUTO_VERIFIED") await Json(await doctor.PostAsJsonAsync($"/api/v1/lab/results/{tid}/verify", new { }));
            Assert.Null(await _f.Db(db => db.OrderTests.Where(t => t.Id == tid).Select(t => t.ReleasedAt).SingleAsync()));
            Assert.Empty((await PortalOrder(orderId))["tests"]!.AsArray());
            await Json(await doctor.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/release", new { }));
            var portal = await PortalOrder(orderId);
            Assert.Equal("RELEASED", S(portal["status"]));
            Assert.NotEmpty(portal["tests"]!.AsArray());
            Assert.Equal(1, await ReadyNotifications(orderId));
        }
        finally { await SetMode("RELEASED"); }
    }

    [Fact]
    public async Task Reopen_resets_publication_and_the_next_release_publishes_again()
    {
        var orderId = await ReleasedWithReferral();
        Assert.NotNull(await _f.Db(db => db.Orders.Where(o => o.Id == orderId).Select(o => o.PublishedAt).SingleAsync()));
        // Повернення в роботу без причини відхиляється, публікація не скидається.
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await _f.As(DemoDataSeeder.Admin).PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/reopen", new { reason = "  " })).StatusCode);
        Assert.NotNull(await _f.Db(db => db.Orders.Where(o => o.Id == orderId).Select(o => o.PublishedAt).SingleAsync()));
        await Json(await _f.As(DemoDataSeeder.Admin).PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/reopen", new { reason = "Повторна перевірка" }));
        var reopened = await _f.Db(db => db.Orders.Where(o => o.Id == orderId).Select(o => new { o.PublishedAt, o.PublishPending }).SingleAsync());
        Assert.Null(reopened.PublishedAt);
        Assert.False(reopened.PublishPending);
        Assert.False(await InHistory(orderId));
        await Json(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/release", new { }));
        Assert.NotNull(await _f.Db(db => db.Orders.Where(o => o.Id == orderId).Select(o => o.PublishedAt).SingleAsync()));
        Assert.Equal(2, (await PublishedAudit(orderId)).Count);
    }

    [Fact]
    public async Task Publish_mode_is_per_tenant_unknown_mode_is_rejected_and_only_the_settings_right_changes_it()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await SetMode("SIGNED", adminB);
        Assert.Equal("SIGNED", await _f.Db(db => db.Settings.AsNoTracking().Select(s => s.ResultPublishOn).SingleAsync(), tenantB.TenantId));
        Assert.Equal("RELEASED", S((await Json(await _f.As(DemoDataSeeder.Admin).GetAsync("/api/v1/lab/settings/lab")))["resultPublishOn"]));
        var orderId = await ReleasedWithReferral();
        Assert.Equal("RELEASED", S((await PortalOrder(orderId))["status"]));
        Assert.Equal(1, await ReadyNotifications(orderId));

        await Problem(await _f.As(DemoDataSeeder.Admin).PutAsJsonAsync("/api/v1/lab/settings/lab", new { resultPublishOn = "SOMETIME" }), 400);
        await Problem(await _f.As(DemoDataSeeder.Doctor).PutAsJsonAsync("/api/v1/lab/settings/lab", new { resultPublishOn = "SIGNED" }), 403);
        Assert.Equal("RELEASED", S((await Json(await _f.As(DemoDataSeeder.Admin).GetAsync("/api/v1/lab/settings/lab")))["resultPublishOn"]));
    }

    [Fact]
    public async Task Progressive_release_needs_the_clinic_switch()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        await Json(await admin.PutAsJsonAsync("/api/v1/lab/settings/lab", new { progressiveRelease = false }));
        try
        {
            var reg = _f.As(DemoDataSeeder.Registrar); var tech = _f.As(DemoDataSeeder.Technician); var doctor = _f.As(DemoDataSeeder.Doctor);
            var o = await Json(await reg.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = Patient, testIds = new[] { "GLU" } }));
            var barcode = S(o["samples"]![0]!["barcode"]); var tid = S(o["tests"]![0]!["id"]);
            await Json(await tech.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 4.0 }));
            await Json(await tech.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/receive", new { }));
            var row = await Json(await tech.PutAsJsonAsync($"/api/v1/lab/results/{tid}", new { numericValue = 5.0 }));
            if (S(row["status"]) != "AUTO_VERIFIED") await Json(await doctor.PostAsJsonAsync($"/api/v1/lab/results/{tid}/verify", new { }));
            Assert.Null(await _f.Db(db => db.OrderTests.Where(t => t.Id == tid).Select(t => t.ReleasedAt).SingleAsync()));
            Assert.False((await Json(await admin.GetAsync("/api/v1/lab/settings/lab")))["progressiveRelease"]!.GetValue<bool>());
        }
        finally { await Json(await admin.PutAsJsonAsync("/api/v1/lab/settings/lab", new { progressiveRelease = true })); }
    }
}
