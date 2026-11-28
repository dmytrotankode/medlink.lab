using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;
using static MedLink.LIS.Tests.Api.EhealthKit;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class WorkReportsApiTests
{
    private const string Lab = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public WorkReportsApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private static string Today => DateTime.UtcNow.ToString("yyyy-MM-dd");

    private async Task<(string OrderId, string OrderNumber)> ReceivedOrderAsync()
    {
        var reg = _f.As(DemoDataSeeder.Registrar); var tech = _f.As(DemoDataSeeder.Technician);
        var o = await Json(await reg.PostAsJsonAsync($"{Lab}/orders", new { patientId = Patient, testIds = new[] { "GLU" } }));
        var barcode = S(o["samples"]![0]!["barcode"]);
        await Json(await tech.PostAsJsonAsync($"{Lab}/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        await Json(await tech.PostAsJsonAsync($"{Lab}/samples/{barcode}/receive", new { }));
        return (S(o["id"]), S(o["orderNumber"]));
    }

    [Fact]
    public async Task Work_views_by_analyzer_patient_and_service_with_xlsx_export()
    {
        var admin = Admin;
        var (orderId, orderNumber) = await ReceivedOrderAsync();

        var summary = await Json(await admin.GetAsync($"{Lab}/work/summary?q={orderNumber}"));
        Assert.Equal(1, summary["total"]!.GetValue<int>());
        Assert.Equal(1, summary["patients"]!.GetValue<int>());
        Assert.NotNull(summary["noEquipment"]);
        Assert.NotNull(summary["analyzers"]);

        var patients = (await Json(await admin.GetAsync($"{Lab}/work/by-patient?q={orderNumber}"))).AsArray();
        var p = Assert.Single(patients)!;
        Assert.Equal(Patient, S(p["patientId"]));
        var byPatient = await Json(await admin.GetAsync($"{Lab}/work/by-patient/{Patient}?q={orderNumber}"));
        var order = byPatient["orders"]!.AsArray().Single(x => S(x!["orderId"]) == orderId)!;
        Assert.Equal(orderNumber, S(order["orderNumber"]));
        var service = order["services"]!.AsArray().Single()!;
        var test = service["tests"]!.AsArray().Single()!;
        Assert.Equal("GLU", S(test["testCode"]));
        Assert.NotNull(test["view"]);
        Assert.NotNull(test["viewLabel"]);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Lab}/work/by-patient/{Guid.NewGuid()}")).StatusCode);

        var services = (await Json(await admin.GetAsync($"{Lab}/work/by-service?q={orderNumber}"))).AsArray();
        var code = S(services.Single()!["serviceCode"]);
        var matrix = await Json(await admin.GetAsync($"{Lab}/work/by-service/{Uri.EscapeDataString(code)}?q={orderNumber}"));
        Assert.Contains("GLU", matrix["columns"]!.AsArray().Select(c => S(c)));
        Assert.Equal(orderId, S(matrix["rows"]![0]!["orderId"]));

        var analyzerKey = S(test["analyzerId"] ?? JsonValue.Create("none"));
        var byAnalyzer = await Json(await admin.GetAsync($"{Lab}/work/by-analyzer/{analyzerKey}?q={orderNumber}"));
        Assert.Contains(byAnalyzer["items"]!.AsArray(), i => S(i!["orderId"]) == orderId);

        var xlsx = await admin.GetAsync($"{Lab}/work/export?view=patient&key={Patient}&q={orderNumber}");
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsx.Content.Headers.ContentType!.MediaType);
        using var wb = new XLWorkbook(new MemoryStream(await xlsx.Content.ReadAsByteArrayAsync()));
        Assert.Equal("Робота за направленнями", wb.Worksheet(1).Cell(1, 1).GetString());
        Assert.Equal(orderNumber, wb.Worksheet(1).Cell(4, 1).GetString());

        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Lab}/work/summary")).StatusCode);
        var adminB = await _f.AsAsync(await _f.CreateTenantAsync());
        Assert.Equal(0, (await Json(await adminB.GetAsync($"{Lab}/work/summary?q={orderNumber}&status=all")))["total"]!.GetValue<int>());
        Assert.Empty((await Json(await adminB.GetAsync($"{Lab}/work/by-patient?q={orderNumber}&status=all"))).AsArray());
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.GetAsync($"{Lab}/work/by-patient/{Patient}")).StatusCode);
    }

    [Fact]
    public async Task Reports_catalogue_builds_every_type_with_numeric_xlsx_cells_pdf_and_run_log()
    {
        var admin = Admin;
        await _f.ReleasedOrderAsync(new { });
        var list = (await Json(await admin.GetAsync($"{Lab}/reports"))).AsArray();
        Assert.Equal(20, list.Count);
        var types = list.Select(x => S(x!["type"])).Where(t => t != "cumulative").ToList();
        foreach (var type in types)
        {
            var t = await Json(await admin.GetAsync($"{Lab}/reports/{type}?from={Today}&to={Today}&status=all"));
            Assert.Equal(type, S(t["type"]));
            Assert.NotEmpty(t["columns"]!.AsArray());
        }
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Lab}/reports/nope")).StatusCode);

        var load = await Json(await admin.GetAsync($"{Lab}/reports/workload?from={Today}&to={Today}"));
        Assert.Equal("Разом", S(load["totalRow"]!["section"]));
        var xlsx = await admin.GetAsync($"{Lab}/reports/workload?from={Today}&to={Today}&format=xlsx");
        using (var wb = new XLWorkbook(new MemoryStream(await xlsx.Content.ReadAsByteArrayAsync())))
        {
            var ws = wb.Worksheet(1);
            Assert.Equal("Направлень", ws.Cell(3, 3).GetString());
            Assert.Equal(XLDataType.Number, ws.Cell(4, 3).DataType);
        }
        var pdf = await admin.GetAsync($"{Lab}/reports/management?from={Today}&to={Today}&format=pdf");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);

        Assert.True(await _f.Db(db => db.ReportRuns.AnyAsync(r => r.ReportType == "workload" && r.Format == "xlsx" && r.RunBy == DemoDataSeeder.Admin)));
        Assert.True(await _f.Db(db => db.ReportRuns.AnyAsync(r => r.ReportType == "management" && r.Format == "pdf")));

        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Lab}/reports")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Lab}/reports/load")).StatusCode);
        var adminB = await _f.AsAsync(await _f.CreateTenantAsync());
        var b = await Json(await adminB.GetAsync($"{Lab}/reports/workload?from={Today}&to={Today}"));
        Assert.Equal(0, b["totalRow"]!["orders"]!.GetValue<int>());
    }

    [Fact]
    public async Task Cumulative_report_lists_each_indicator_by_date_and_logs_the_patient_access()
    {
        var admin = Admin;
        await _f.ReleasedOrderAsync(new { });
        await _f.ReleasedOrderAsync(new { });
        var from = DateTime.UtcNow.AddDays(-7).ToString("yyyy-MM-dd");
        var report = await Json(await admin.GetAsync($"{Lab}/reports/cumulative/{Patient}?from={from}&to={DateTime.UtcNow.AddMinutes(5):o}"));
        Assert.Equal(Patient, S(report["patientId"]));
        var rows = report["groups"]!.AsArray().SelectMany(g => g!["rows"]!.AsArray()).Where(r => S(r!["code"]) == "GLU").ToList();
        var glu = Assert.Single(rows)!;
        Assert.True(glu["values"]!.AsArray().Count(v => v != null) >= 2);
        var byAnalyzer = await Json(await admin.GetAsync($"{Lab}/reports/cumulative/{Patient}?from={from}&group=analyzer"));
        Assert.Equal("analyzer", S(byAnalyzer["group"]));

        var run = await _f.Db(db => db.ReportRuns.Where(r => r.ReportType == "cumulative" && r.PatientId == Patient).OrderByDescending(r => r.RunAt).FirstAsync());
        Assert.Equal(DemoDataSeeder.Admin, run.RunBy);
        Assert.True(run.RunAt > DateTime.UtcNow.AddMinutes(-5));
        Assert.True(await _f.Db(db => db.AuditLog.AnyAsync(a => a.Action == "REPORT_ACCESS" && a.Entity == "ord_patient" && a.EntityId == Patient)));

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Lab}/reports/cumulative/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Lab}/reports/cumulative/{Patient}")).StatusCode);
        var adminB = await _f.AsAsync(await _f.CreateTenantAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.GetAsync($"{Lab}/reports/cumulative/{Patient}")).StatusCode);
    }

    [Fact]
    public async Task Daily_statistics_rebuild_replaces_the_period_rows_per_tenant()
    {
        var admin = Admin;
        await _f.ReleasedOrderAsync(new { });
        var r1 = await Json(await admin.PostAsync($"{Lab}/reports/stat-daily/rebuild?from={Today}&to={Today}", null));
        var rows = r1["rows"]!.GetValue<int>();
        Assert.True(rows > 0);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Registrar).PostAsync($"{Lab}/reports/stat-daily/rebuild?from={Today}&to={Today}", null)).StatusCode);
        var r2 = await Json(await _f.As(DemoDataSeeder.Doctor).PostAsync($"{Lab}/reports/stat-daily/rebuild?from={Today}&to={Today}", null));
        Assert.Equal(rows, r2["rows"]!.GetValue<int>());
        var day = DateTime.UtcNow.Date;
        Assert.Equal(rows, await _f.Db(db => db.StatDaily.CountAsync(s => s.Day == day)));
        Assert.True(await _f.Db(db => db.StatDaily.AnyAsync(s => s.Day == day && s.TestCode == "GLU" && s.Tests > 0)));

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        Assert.Equal(0, (await Json(await adminB.PostAsync($"{Lab}/reports/stat-daily/rebuild?from={Today}&to={Today}", null)))["rows"]!.GetValue<int>());
        Assert.Equal(rows, await _f.Db(db => db.StatDaily.CountAsync(s => s.Day == day)));
        Assert.Equal(0, await _f.Db(db => db.StatDaily.CountAsync(), tenantB.TenantId));
    }
}
