using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.EhealthKit;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class BloodGroupJournalSectionExportApiTests
{
    private const string Lab = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public BloodGroupJournalSectionExportApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    private async Task<(string Abo, string Rh)> BloodTestsAsync()
    {
        var tag = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var abo = "BGJ_ABO_" + tag; var rh = "BGJ_RH_" + tag;
        await _f.Db(async db =>
        {
            var model = await db.Tests.AsNoTracking().FirstAsync(t => t.Code == "GLU");
            db.Tests.AddRange(
                new LabTestDefinition { Code = abo, Name = "Група крові ABO " + tag, ResultType = "TEXT", BiomaterialTypeId = model.BiomaterialTypeId, TubeTypeId = model.TubeTypeId, MethodId = model.MethodId, IsActive = true },
                new LabTestDefinition { Code = rh, Name = "Резус-фактор " + tag, ResultType = "TEXT", BiomaterialTypeId = model.BiomaterialTypeId, TubeTypeId = model.TubeTypeId, MethodId = model.MethodId, IsActive = true });
            return await db.SaveChangesAsync();
        });
        return (abo, rh);
    }

    private async Task<(string OrderId, string OrderNumber)> BloodOrderAsync(string abo, string rh, string aboValue, string rhValue, bool verify)
    {
        var reg = _f.As(DemoDataSeeder.Registrar); var tech = _f.As(DemoDataSeeder.Technician); var doctor = _f.As(DemoDataSeeder.Doctor);
        var o = await Json(await reg.PostAsJsonAsync($"{Lab}/orders", new { patientId = Patient, testIds = new[] { abo, rh } }));
        foreach (var s in o["samples"]!.AsArray())
        {
            await Json(await tech.PostAsJsonAsync($"{Lab}/samples/{S(s!["barcode"])}/collect", new { volumeMl = 4.0 }));
            await Json(await tech.PostAsJsonAsync($"{Lab}/samples/{S(s["barcode"])}/receive", new { }));
        }
        foreach (var t in o["tests"]!.AsArray())
        {
            var code = S(t!["testCode"]);
            var row = await Json(await tech.PutAsJsonAsync($"{Lab}/results/{S(t["id"])}", new { stringValue = code == abo ? aboValue : rhValue }));
            if (verify && S(row["status"]) != "AUTO_VERIFIED") await Json(await doctor.PostAsJsonAsync($"{Lab}/results/{S(t["id"])}/verify", new { }));
        }
        return (S(o["id"]), S(o["orderNumber"]));
    }

    [Fact]
    public async Task Blood_group_journal_lists_the_period_in_json_csv_pdf_with_settings_rights_and_masking()
    {
        var admin = Admin;
        var (abo, rh) = await BloodTestsAsync();
        try
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { bloodGroupTestCodes = "BAD CODE!" })).StatusCode);
            var saved = await Json(await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { bloodGroupTestCodes = abo, rhTestCodes = rh + "; " + rh, bloodGroupJournalOnlyVerified = false }));
            Assert.Equal((abo, rh), (S(saved["bloodGroupTestCodes"]), S(saved["rhTestCodes"])));

            var verified = await BloodOrderAsync(abo, rh, "A(II)", "Rh+", verify: true);
            var unverified = await BloodOrderAsync(abo, rh, "O(I)", "Rh-", verify: false);
            var today = DateTime.UtcNow.ToString("yyyy-MM-dd");

            var j = await Json(await admin.GetAsync($"{Lab}/reports/blood-group-journal?from={today}&to={today}"));
            var rows = j["rows"]!.AsArray();
            Assert.Equal(2, j["total"]!.GetValue<int>());
            var first = rows.Single(r => S(r!["orderNumber"]) == verified.OrderNumber)!;
            Assert.Equal(("A(II)", "Rh+"), (S(first["bloodGroup"]), S(first["rh"])));
            Assert.False(string.IsNullOrEmpty(S(first["patientName"])));
            Assert.False(string.IsNullOrEmpty(S(first["performer"])));
            Assert.Contains(rows, r => S(r!["orderNumber"]) == unverified.OrderNumber && S(r["bloodGroup"]) == "O(I)");
            Assert.Equal(8, j["columns"]!.AsArray().Count);

            var csv = await admin.GetAsync($"{Lab}/reports/blood-group-journal?from={today}&to={today}&format=csv");
            Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
            var bytes = await csv.Content.ReadAsByteArrayAsync();
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
            var text = Encoding.UTF8.GetString(bytes[3..]);
            Assert.StartsWith("№;Дата;Пацієнт;№ замовлення;Група крові;Резус;Виконавець;Прилад / методика", text);
            Assert.Contains(";A(II);Rh+;", text);
            Assert.Contains(";O(I);Rh-;", text);
            var pdf = await admin.GetAsync($"{Lab}/reports/blood-group-journal?from={today}&to={today}&format=pdf");
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"{Lab}/reports/blood-group-journal?format=xml")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"{Lab}/reports/blood-group-journal?from={today}&to=2020-01-01")).StatusCode);

            await Json(await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { bloodGroupJournalOnlyVerified = true }));
            var onlyVerified = await Json(await admin.GetAsync($"{Lab}/reports/blood-group-journal?from={today}&to={today}"));
            Assert.Equal(new[] { verified.OrderNumber }, onlyVerified["rows"]!.AsArray().Select(r => S(r!["orderNumber"])).ToArray());

            Assert.True(await _f.Db(db => db.ReportRuns.AnyAsync(r => r.ReportType == BloodGroupJournalService.ReportType && r.Format == "csv" && r.RunBy == DemoDataSeeder.Admin)));
            Assert.True(await _f.Db(db => db.AuditLog.AnyAsync(a => a.Action == "REPORT_ACCESS" && a.Entity == "lab_report_run")));

            Assert.Equal(HttpStatusCode.OK, (await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Lab}/reports/blood-group-journal")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await _f.As(DemoDataSeeder.Technician).GetAsync($"{Lab}/reports/blood-group-journal")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Courier).GetAsync($"{Lab}/reports/blood-group-journal")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Nurse).GetAsync($"{Lab}/reports/blood-group-journal")).StatusCode);

            var masked = await Task.Run(async () =>
            {
                using var scope = _f.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                ((CurrentEmployee)scope.ServiceProvider.GetRequiredService<ICurrentEmployee>()).Set(null, DemoDataSeeder.Admin, null);
                PersonalDataAccess.Use(true, new[] { LabRoles.Courier });
                try
                {
                    return await db.RunAsTenantAsync(_f.TenantId, async () =>
                        (await scope.ServiceProvider.GetRequiredService<BloodGroupJournalService>().BuildAsync(DateTime.UtcNow.Date, DateTime.UtcNow.Date)).Rows.Single(r => r.OrderNumber == verified.OrderNumber).PatientName);
                }
                finally { PersonalDataAccess.Use(false, null); }
            });
            Assert.Matches(@"^(\p{Lu}\. ?)+$", masked);
            Assert.NotEqual(S(first["patientName"]), masked);
        }
        finally
        {
            await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { bloodGroupTestCodes = "BLOOD_ABO", rhTestCodes = "RH_FACTOR", bloodGroupJournalOnlyVerified = false });
        }
    }

    [Fact]
    public async Task Blood_group_journal_is_per_tenant_and_follows_the_module_switch()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var b = await Json(await adminB.GetAsync($"{Lab}/reports/blood-group-journal"));
        Assert.Equal(0, b["total"]!.GetValue<int>());
        await Json(await adminB.PutAsJsonAsync($"{Lab}/settings/lab", new { modules = new Dictionary<string, bool> { ["blood_group_journal"] = false } }));
        var off = await adminB.GetAsync($"{Lab}/reports/blood-group-journal");
        Assert.Equal(HttpStatusCode.NotFound, off.StatusCode);
        Assert.Contains("MODULE_DISABLED", await off.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await Admin.GetAsync($"{Lab}/reports/blood-group-journal")).StatusCode);
    }

    [Fact]
    public async Task Section_journal_exports_xlsx_with_performer_rights_and_tenant()
    {
        var orderId = await _f.ReleasedOrderAsync(new { });
        var entries = await Json(await Admin.GetAsync($"{Lab}/orders/{orderId}/journal-entries"));
        var entry = entries.AsArray().First()!;
        var sectionId = S(entry["labSectionId"]);
        var journalNumber = S(entry["journalNumber"]);
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");

        var page = await Json(await Admin.GetAsync($"{Lab}/sections/{sectionId}/journal?date={today}"));
        var item = page["items"]!.AsArray().First(i => S(i!["journalNumber"]) == journalNumber)!;
        Assert.NotNull(item["performers"]);
        Assert.True(item.AsObject().ContainsKey("registeredByName"));

        var r = await _f.As(DemoDataSeeder.Doctor).GetAsync($"{Lab}/sections/{sectionId}/journal/export?date={today}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", r.Content.Headers.ContentType!.MediaType);
        using var wb = new XLWorkbook(new MemoryStream(await r.Content.ReadAsByteArrayAsync()));
        var ws = wb.Worksheet(1);
        Assert.StartsWith("Журнал відділення «", ws.Cell(1, 1).GetString());
        Assert.Equal("Номер журналу", ws.Cell(3, 1).GetString());
        Assert.Equal("Виконавець", ws.Cell(3, 9).GetString());
        var row = ws.RowsUsed().First(x => x.Cell(1).GetString() == journalNumber);
        Assert.Equal(XLDataType.Number, row.Cell(2).DataType);
        Assert.Equal(XLDataType.DateTime, row.Cell(3).DataType);
        Assert.Contains("GLU", row.Cell(7).GetString());
        Assert.True(await _f.Db(db => db.AuditLog.AnyAsync(a => a.Action == "EXPORT" && a.Entity == "lab_section_journal" && a.EntityId == sectionId)));

        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Lab}/sections/{sectionId}/journal/export")).StatusCode);
        var adminB = await _f.AsAsync(await _f.CreateTenantAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.GetAsync($"{Lab}/sections/{sectionId}/journal/export")).StatusCode);
    }

    [Fact]
    public async Task Mis_link_is_built_from_the_settings_template_and_is_tenant_scoped()
    {
        var admin = Admin;
        var orderId = await _f.ReleasedOrderAsync(new { });
        try
        {
            Assert.False((await Json(await admin.GetAsync($"{Lab}/orders/{orderId}/mis-link")))["enabled"]!.GetValue<bool>());
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { misOpenUrlTemplate = "ftp://mis.example/{patientId}" })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { misOpenUrlTemplate = "https://{orderId}.example/" })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { misOpenUrlTemplate = "https://mis.example/{nope}" })).StatusCode);
            await Json(await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { misOpenUrlTemplate = "https://mis.example/patients/{patientId}/orders/{orderId}" }));
            Assert.True((await Json(await admin.GetAsync($"{Lab}/context/me")))["clinic"]!["misOpenEnabled"]!.GetValue<bool>());
            var link = await Json(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Lab}/orders/{orderId}/mis-link"));
            Assert.True(link["available"]!.GetValue<bool>());
            Assert.Equal($"https://mis.example/patients/{Patient}/orders/{orderId}", S(link["url"]));

            await Json(await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { misOpenUrlTemplate = "https://mis.example/visit/{visitId}" }));
            var noVisit = await Json(await admin.GetAsync($"{Lab}/orders/{orderId}/mis-link"));
            Assert.False(noVisit["available"]!.GetValue<bool>());
            Assert.Equal(new[] { "visitId" }, noVisit["missing"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray());

            var adminB = await _f.AsAsync(await _f.CreateTenantAsync());
            Assert.Equal(HttpStatusCode.NotFound, (await adminB.GetAsync($"{Lab}/orders/{orderId}/mis-link")).StatusCode);
        }
        finally
        {
            await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { misOpenUrlTemplate = "" });
        }
        Assert.False((await Json(await admin.GetAsync($"{Lab}/orders/{orderId}/mis-link")))["enabled"]!.GetValue<bool>());
    }
}
