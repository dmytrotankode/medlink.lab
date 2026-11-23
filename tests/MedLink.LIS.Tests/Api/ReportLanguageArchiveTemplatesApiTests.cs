using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;
using static MedLink.LIS.Tests.Api.EhealthKit;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ReportLanguageArchiveTemplatesApiTests
{
    private const string Lab = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public ReportLanguageArchiveTemplatesApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    private Task<string> ReleasedOrder() => _f.ReleasedOrderAsync(new { });

    private async Task SetTestNameEn(string code, string? nameEn) =>
        await _f.Db(async db => { (await db.Tests.FirstAsync(t => t.Code == code)).NameEn = nameEn; await db.SaveChangesAsync(); return 0; });

    [Fact]
    public async Task Report_english_and_bilingual_use_name_en_with_fallback_and_settings_default()
    {
        var admin = Admin;
        await SetTestNameEn("GLU", "Glucose (serum)");
        try
        {
            var orderId = await ReleasedOrder();
            var uk = await admin.GetStringAsync($"{Lab}/orders/{orderId}/report");
            Assert.Contains("РЕЗУЛЬТАТИ ЛАБОРАТОРНИХ ДОСЛІДЖЕНЬ", uk);
            Assert.Contains("lang=\"uk\"", uk);

            var en = await admin.GetStringAsync($"{Lab}/orders/{orderId}/report?lang=en");
            Assert.Contains("LABORATORY TEST RESULTS", en);
            Assert.Contains("Glucose (serum)", en);
            Assert.Contains("Reference range", en);
            Assert.Contains("lang=\"en\"", en);
            Assert.DoesNotContain("РЕЗУЛЬТАТИ ЛАБОРАТОРНИХ", en);

            var both = await admin.GetStringAsync($"{Lab}/orders/{orderId}/report?lang=both");
            Assert.Contains("РЕЗУЛЬТАТИ ЛАБОРАТОРНИХ ДОСЛІДЖЕНЬ / LABORATORY TEST RESULTS", both);
            Assert.Contains(" / Glucose (serum)", both);

            await SetTestNameEn("GLU", null);
            Assert.DoesNotContain("Glucose (serum)", await admin.GetStringAsync($"{Lab}/orders/{orderId}/report?lang=en"));

            Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"{Lab}/orders/{orderId}/report?lang=xx")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"{Lab}/orders/{orderId}/report.pdf?lang=en")).StatusCode);

            var saved = await Json(await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { reportLanguage = "en" }));
            Assert.Equal("en", S(saved["reportLanguage"]));
            Assert.Equal("en", S((await Json(await admin.GetAsync($"{Lab}/settings/lab")))["reportLanguage"]));
            Assert.Contains("LABORATORY TEST RESULTS", await admin.GetStringAsync($"{Lab}/orders/{orderId}/report"));
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { reportLanguage = "de" })).StatusCode);
        }
        finally
        {
            await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { reportLanguage = "uk" });
            await SetTestNameEn("GLU", null);
        }
    }

    [Fact]
    public async Task Report_marks_calculated_diluted_and_rerun_results_and_hides_service_comments()
    {
        var orderId = await ReleasedOrder();
        await _f.Db(async db =>
        {
            var t = await db.OrderTests.Include(x => x.Result).FirstAsync(x => x.OrderId == orderId);
            t.RerunCount = 1;
            t.Result!.DilutionFactor = 4;
            t.Result.OperatorComment = "Імпорт із файлу results.csv";
            t.Result.VerificationComment = null;
            await db.SaveChangesAsync();
            return 0;
        });
        var html = await Admin.GetStringAsync($"{Lab}/orders/{orderId}/report");
        Assert.Contains("розведення 1:4", html);
        Assert.Contains("повторний аналіз", html);
        Assert.DoesNotContain("Імпорт із файлу", html);
        Assert.Equal(HttpStatusCode.OK, (await Admin.GetAsync($"{Lab}/orders/{orderId}/report.pdf")).StatusCode);

        await _f.Db(async db =>
        {
            var t = await db.OrderTests.Include(x => x.Result).FirstAsync(x => x.OrderId == orderId);
            t.Result!.IsCalculated = true;
            t.Result.DilutionFactor = null;
            t.Result.OperatorComment = "Розраховано за формулою BIL_TOT - BIL_DIR";
            await db.SaveChangesAsync();
            return 0;
        });
        html = await Admin.GetStringAsync($"{Lab}/orders/{orderId}/report");
        Assert.Contains("(розрахунок)", html);
        Assert.DoesNotContain("повторний аналіз", html);
        Assert.DoesNotContain("BIL_TOT - BIL_DIR", html);
    }

    [Fact]
    public async Task Release_archives_report_amend_creates_new_version_and_duplicate_is_marked()
    {
        var admin = Admin; var doctor = _f.As(DemoDataSeeder.Doctor);
        var orderId = await ReleasedOrder();

        var list = await Json(await admin.GetAsync($"{Lab}/orders/{orderId}/report/archive"));
        Assert.Single(list.AsArray());
        var v1 = list[0]!;
        Assert.Equal("ISSUED", S(v1["kind"]));
        Assert.Equal(64, S(v1["contentHash"]).Length);
        Assert.True(v1["hasPdf"]!.GetValue<bool>());

        var pdfResp = await admin.GetAsync($"{Lab}/orders/{orderId}/report/archive/1.pdf");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        Assert.Equal(S(v1["contentHash"]), pdfResp.Headers.GetValues("X-MedLink-Content-Hash").Single());
        var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
        Assert.Equal(S(v1["contentHash"]), Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pdfBytes)).ToLowerInvariant());
        Assert.True((await Json(await admin.GetAsync($"{Lab}/orders/{orderId}/report/archive/1/verify")))["valid"]!.GetValue<bool>());

        var dup = await admin.GetStringAsync($"{Lab}/orders/{orderId}/report/archive/1/duplicate");
        Assert.Contains("ДУБЛІКАТ", dup);
        Assert.Contains("РЕЗУЛЬТАТИ ЛАБОРАТОРНИХ", dup);
        Assert.Equal(1, (await Json(await admin.GetAsync($"{Lab}/orders/{orderId}/report/archive")))[0]!["duplicatesPrinted"]!.GetValue<int>());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Lab}/orders/{orderId}/report/archive/9/duplicate")).StatusCode);

        await Json(await doctor.PostAsJsonAsync($"{Lab}/orders/{orderId}/reopen", new { reason = "Виправлено помилку введення" }));
        await Json(await doctor.PostAsJsonAsync($"{Lab}/orders/{orderId}/release", new { }));
        var list3 = await Json(await admin.GetAsync($"{Lab}/orders/{orderId}/report/archive"));
        Assert.Equal(2, list3.AsArray().Count);
        var v2 = list3[1]!;
        Assert.Equal("AMENDED", S(v2["kind"]));
        Assert.Equal(1, v2["amendsVersionNo"]!.GetValue<int>());
        Assert.Equal("Виправлено помилку введення", S(v2["amendReason"]));
        Assert.NotEqual(S(v1["contentHash"]), S(v2["contentHash"]));

        var live = await admin.GetStringAsync($"{Lab}/orders/{orderId}/report");
        Assert.Contains("ВИПРАВЛЕНО", live);
        Assert.Contains("Замінює бланк версії 1", live);
        Assert.DoesNotContain("Замінює бланк", await admin.GetStringAsync($"{Lab}/orders/{orderId}/report/archive/1/duplicate"));

        var manual = await doctor.PostAsJsonAsync($"{Lab}/orders/{orderId}/report/archive", new { reason = "Повторна фіксація", lang = "en" });
        Assert.Equal(HttpStatusCode.Created, manual.StatusCode);
        var v3 = await Json(manual);
        Assert.Equal(3, v3["versionNo"]!.GetValue<int>());
        Assert.Equal("en", S(v3["language"]));
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Lab}/orders/{orderId}/report/archive", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Courier).GetAsync($"{Lab}/orders/{orderId}/report/archive")).StatusCode);
    }

    [Fact]
    public async Task Report_templates_versions_activate_edit_and_roles()
    {
        var admin = Admin;
        var v1 = await Json(await admin.PostAsJsonAsync($"{Lab}/report-templates", new { variant = "final", name = "Версія 1", activate = true }));
        var v2 = await Json(await admin.PostAsJsonAsync($"{Lab}/report-templates", new { variant = "final", name = "Версія 2", title = "РЕЗУЛЬТАТИ ДОСЛІДЖЕНЬ (ТЕСТ)", headerNote = "Акредитація ТЕСТ", footerText = "Підвал ТЕСТ", languages = "uk,en" }));
        try
        {
            Assert.True(v1["isActive"]!.GetValue<bool>());
            Assert.Equal(v1["version"]!.GetValue<int>() + 1, v2["version"]!.GetValue<int>());
            Assert.False(v2["isActive"]!.GetValue<bool>());
            var list = await Json(await _f.As(DemoDataSeeder.Technician).GetAsync($"{Lab}/report-templates"));
            Assert.Contains(list.AsArray(), t => S(t!["id"]) == S(v2["id"]));
            Assert.Equal(S(v2["name"]), S((await Json(await admin.GetAsync($"{Lab}/report-templates/{S(v2["id"])}")))["name"]));

            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"{Lab}/report-templates", new { variant = "nope", name = "X" })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"{Lab}/report-templates/{S(v2["id"])}", new { languages = "uk,de" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Lab}/report-templates", new { variant = "final", name = "Не лікар" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Doctor).PostAsync($"{Lab}/report-templates/{S(v2["id"])}/activate", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Lab}/report-templates")).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"{Lab}/report-templates/{S(v1["id"])}")).StatusCode);

            var orderId = await ReleasedOrder();
            await Json(await admin.PostAsync($"{Lab}/report-templates/{S(v2["id"])}/activate", null));
            var versions = await Json(await admin.GetAsync($"{Lab}/report-templates?variant=final"));
            Assert.Single(versions.AsArray().Where(t => t!["isActive"]!.GetValue<bool>()));
            var html = await admin.GetStringAsync($"{Lab}/orders/{orderId}/report");
            Assert.Contains("РЕЗУЛЬТАТИ ДОСЛІДЖЕНЬ (ТЕСТ)", html);
            Assert.Contains("Акредитація ТЕСТ", html);
            Assert.Contains("Підвал ТЕСТ", html);

            await Json(await admin.PutAsJsonAsync($"{Lab}/report-templates/{S(v2["id"])}", new { title = "" }));
            html = await admin.GetStringAsync($"{Lab}/orders/{orderId}/report");
            Assert.Contains("LABORATORY TEST RESULTS", html);
            Assert.Contains("РЕЗУЛЬТАТИ ЛАБОРАТОРНИХ ДОСЛІДЖЕНЬ", html);
        }
        finally
        {
            await admin.PostAsync($"{Lab}/report-templates/{S(v1["id"])}/activate", null);
            await admin.DeleteAsync($"{Lab}/report-templates/{S(v2["id"])}");
            await _f.Db(async db => { var t = await db.ReportTemplates.FirstAsync(x => x.Id == S(v1["id"])); t.IsActive = false; await db.SaveChangesAsync(); return 0; });
            await admin.DeleteAsync($"{Lab}/report-templates/{S(v1["id"])}");
        }
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Lab}/report-templates/{S(v2["id"])}")).StatusCode);
    }

    [Fact]
    public async Task Templates_archive_and_report_language_are_per_tenant()
    {
        var orderId = await ReleasedOrder();
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);

        var tplB = await Json(await adminB.PostAsJsonAsync($"{Lab}/report-templates", new { variant = "cito", name = "Шаблон Б", activate = true }));
        Assert.Equal(1, tplB["version"]!.GetValue<int>());
        Assert.DoesNotContain((await Json(await Admin.GetAsync($"{Lab}/report-templates"))).AsArray(), t => S(t!["id"]) == S(tplB["id"]));
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"{Lab}/report-templates/{S(tplB["id"])}")).StatusCode);

        Assert.Empty((await Json(await adminB.GetAsync($"{Lab}/orders/{orderId}/report/archive"))).AsArray());
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.GetAsync($"{Lab}/orders/{orderId}/report/archive/1/verify")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.GetAsync($"{Lab}/orders/{orderId}/report/archive/1/duplicate")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.PostAsJsonAsync($"{Lab}/orders/{orderId}/report/archive", new { })).StatusCode);
        Assert.Single((await Json(await Admin.GetAsync($"{Lab}/orders/{orderId}/report/archive"))).AsArray());

        Assert.Equal("en", S((await Json(await adminB.PutAsJsonAsync($"{Lab}/settings/lab", new { reportLanguage = "en" })))["reportLanguage"]));
        Assert.Equal("uk", S((await Json(await Admin.GetAsync($"{Lab}/settings/lab")))["reportLanguage"]));
        Assert.Contains("lang=\"uk\"", await Admin.GetStringAsync($"{Lab}/orders/{orderId}/report"));
    }
}
