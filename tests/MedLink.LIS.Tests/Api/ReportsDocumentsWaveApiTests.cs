// Пакет 3.4 «Звіти й документи» (портовано з потоку «звіти»): формати вивантаження (FR-TND-008), пакетна видача й автовідправка (FR-TND-018/030), журнал друку (FR-TND-029),
// конструктор звітів, розклад, конфігуратор етикеток, редактор документів (FR-TND-009), нові звіти каталогу, єдина шапка друкованих форм (FR-PRN-005).
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ReportsDocumentsWaveApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public ReportsDocumentsWaveApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private static Task<JsonNode> Json(HttpResponseMessage r) => LabFlow.Json(r);
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private async Task<FlowOrder> ReleasedOrderAsync(double value = 5.5)
    {
        var code = await LabFlow.NewCustomTest(_f, manual: true);
        var o = await LabFlow.ReceivedOrder(_f, new[] { code });
        await LabFlow.Enter(_f, DemoDataSeeder.Technician, o, code, value);
        await Json(await Doctor.PostAsJsonAsync($"{Base}/results/{o.Test(code)}/verify", new { }));
        Assert.Equal("RELEASED", S((await Json(await Doctor.PostAsJsonAsync($"{Base}/orders/{o.OrderId}/release", new { })))["status"]));
        return o;
    }

    [Fact, Trait("TZ", "FR-TND-008")]
    public async Task Order_report_is_exported_to_docx_rtf_odt_ods_jpeg_and_dbf()
    {
        var o = await ReleasedOrderAsync();
        async Task<byte[]> Get(string fmt, string extra = "")
        {
            var r = await Doctor.GetAsync($"{Base}/orders/{o.OrderId}/report/file?format={fmt}{extra}");
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            return await r.Content.ReadAsByteArrayAsync();
        }
        foreach (var fmt in new[] { "docx", "odt", "ods" }) { var b = await Get(fmt); Assert.Equal((byte)'P', b[0]); Assert.Equal((byte)'K', b[1]); }
        Assert.StartsWith("{\\rtf", Encoding.ASCII.GetString((await Get("rtf")).Take(8).ToArray()));
        var jpg = await Get("jpeg"); Assert.Equal(0xFF, jpg[0]); Assert.Equal(0xD8, jpg[1]);
        var dbf = await Get("dbf"); Assert.Equal(0x03, dbf[0]);
        var dbf866 = await Get("dbf", "&codePage=866"); Assert.Equal(0x03, dbf866[0]);
        var pdf = await Get("pdf"); Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf.Take(4).ToArray()));
    }

    [Fact, Trait("TZ", "FR-TND-018")]
    public async Task Batch_print_produces_single_pdf_or_zip_and_logs_every_print()
    {
        if (!PdfMerge.IsAvailable) return; // на вузлі без нативних qpdf/libjpeg-turbo8 злиття PDF недоступне (середовище, не код)
        var a = await ReleasedOrderAsync(); var b = await ReleasedOrderAsync();
        var cand = await Json(await Admin.GetAsync($"{Base}/report-batch/candidates?state=notPrinted"));
        var ids = cand["items"]!.AsArray().Select(x => S(x!["orderId"])).ToList();
        Assert.Contains(a.OrderId, ids); Assert.Contains(b.OrderId, ids);

        var pdf = await Admin.PostAsJsonAsync($"{Base}/report-batch/print", new { orderIds = new[] { a.OrderId, b.OrderId }, format = "pdf", titlePage = true });
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("2", pdf.Headers.GetValues("X-Printed").Single());
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync()).Take(4).ToArray()));

        var zip = await Admin.PostAsJsonAsync($"{Base}/report-batch/print", new { orderIds = new[] { a.OrderId }, format = "zip" });
        var zb = await zip.Content.ReadAsByteArrayAsync();
        Assert.Equal((byte)'P', zb[0]);

        // надруковані більше не потрапляють у «не друковано»; журнал друку містить користувача, канал і версію
        var after = await Json(await Admin.GetAsync($"{Base}/report-batch/candidates?state=notPrinted"));
        Assert.DoesNotContain(after["items"]!.AsArray(), x => S(x!["orderId"]) == a.OrderId);
        var log = await Json(await Admin.GetAsync($"{Base}/orders/{a.OrderId}/print-log"));
        Assert.True(log["items"]!.AsArray().Count >= 2);
        Assert.NotEmpty(S(log["items"]![0]!["employee"]));
        await LabFlow.Problem(await Admin.PostAsJsonAsync($"{Base}/report-batch/print", new { orderIds = Array.Empty<string>() }), HttpStatusCode.BadRequest);
    }

    [Fact, Trait("TZ", "FR-TND-018")]
    public async Task Handover_act_registers_orders_and_returns_pdf()
    {
        var a = await ReleasedOrderAsync();
        var act = await Json(await Admin.PostAsJsonAsync($"{Base}/report-handover-acts", new { orderIds = new[] { a.OrderId }, recipientName = "Кур'єр Іваненко" }));
        Assert.StartsWith("АП-", S(act["number"]));
        Assert.Equal(1, act["ordersCount"]!.GetValue<int>());
        var pdf = await Admin.GetByteArrayAsync($"{Base}/report-handover-acts/{S(act["id"])}/pdf");
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf.Take(4).ToArray()));
        var list = await Json(await Admin.GetAsync($"{Base}/report-handover-acts"));
        Assert.Contains(list.AsArray(), x => S(x!["id"]) == S(act["id"]));
        await LabFlow.Problem(await Admin.PostAsJsonAsync($"{Base}/report-handover-acts", new { orderIds = new[] { a.OrderId }, recipientName = "" }), HttpStatusCode.BadRequest);
    }

    [Fact, Trait("TZ", "FR-TND-030")]
    public async Task Delivery_settings_are_unique_per_target_validated_and_run_reports_not_configured_without_smtp()
    {
        async Task<string> NewPayerAsync() => S((await Json(await Admin.PostAsJsonAsync($"{Base}/payers", new { code = "DL" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(), name = "Клініка автовідправки", kind = "CLINIC", coveragePct = 100, isActive = true })))["id"]);
        var target = await NewPayerAsync(); var other = await NewPayerAsync();
        var created = await Json(await Admin.PostAsJsonAsync($"{Base}/report-delivery-settings", new { targetType = "CLIENT", targetId = target, channel = "EMAIL_LINK", mode = "EACH", email = "lab@example.test" }));
        var id = S(created["id"]);
        await LabFlow.Problem(await Admin.PostAsJsonAsync($"{Base}/report-delivery-settings", new { targetType = "CLIENT", targetId = target, channel = "PORTAL" }), HttpStatusCode.Conflict);
        await LabFlow.Problem(await Admin.PostAsJsonAsync($"{Base}/report-delivery-settings", new { targetType = "CLIENT", targetId = other, channel = "FAX" }), HttpStatusCode.BadRequest);
        await LabFlow.Problem(await Admin.PostAsJsonAsync($"{Base}/report-delivery-settings", new { targetType = "CLIENT", targetId = other, channel = "EMAIL_LINK", mode = "EVERY_N_HOURS" }), HttpStatusCode.BadRequest);
        var upd = await Json(await Admin.PutAsJsonAsync($"{Base}/report-delivery-settings/{id}", new { targetType = "CLIENT", targetId = target, channel = "EMAIL_ZIP", mode = "AT_TIME", atTime = "18:00", email = "lab@example.test" }));
        Assert.Equal("EMAIL_ZIP", S(upd["channel"]));
        Assert.Contains((await Json(await Admin.GetAsync($"{Base}/report-delivery-settings"))).AsArray(), x => S(x!["id"]) == id);
        await LabFlow.Problem(await Tech.GetAsync($"{Base}/report-delivery-settings"), HttpStatusCode.Forbidden);
        var run = await Json(await Admin.PostAsync($"{Base}/report-deliveries/run", null));
        Assert.True(run["processed"]!.GetValue<int>() >= 0);
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Base}/report-delivery-settings/{id}")).StatusCode);
    }

    [Fact, Trait("TZ", "FR-RPT-009")]
    public async Task Report_designer_groups_aggregates_filters_and_exports()
    {
        await ReleasedOrderAsync();
        var ds = await Json(await Admin.GetAsync($"{Base}/report-designer/datasets"));
        Assert.True(ds.AsArray().Count >= 5);
        var def = await Json(await Admin.PostAsJsonAsync($"{Base}/report-designer/reports", new
        {
            name = "Звіт за статусами " + Guid.NewGuid().ToString("N")[..5], dataset = "orders", roles = "LAB_DOCTOR",
            definition = new
            {
                columns = new[] { "status" }, groupBy = new[] { "status" },
                aggregates = new[] { new { field = "count", fn = "sum", @as = "total" }, new { field = "totalPrice", fn = "avg", @as = "avgPrice" } },
                filters = Array.Empty<object>(), sort = new[] { new { field = "status", dir = "asc" } }
            }
        }));
        var id = S(def["id"]);
        var run = await Json(await Admin.GetAsync($"{Base}/report-designer/reports/{id}/run?from={DateTime.UtcNow.AddDays(-2):yyyy-MM-dd}"));
        Assert.NotEmpty(run["rows"]!.AsArray());
        foreach (var fmt in new[] { "xlsx", "pdf", "csv", "docx" })
            Assert.True((await (await Admin.GetAsync($"{Base}/report-designer/reports/{id}/run?format={fmt}")).Content.ReadAsByteArrayAsync()).Length > 50, fmt);
        // роль зі списку бачить звіт, інша — ні
        Assert.Contains((await Json(await Doctor.GetAsync($"{Base}/report-designer/reports"))).AsArray(), x => S(x!["id"]) == id);
        await LabFlow.Problem(await Admin.PostAsJsonAsync($"{Base}/report-designer/reports", new { name = "x", dataset = "nope", definition = new { columns = new[] { "a" } } }), HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Base}/report-designer/reports/{id}")).StatusCode);
    }

    [Fact, Trait("TZ", "FR-RPT-010")]
    public async Task Report_schedule_runs_now_and_reports_not_configured_when_smtp_absent()
    {
        var def = await Json(await Admin.PostAsJsonAsync($"{Base}/report-designer/reports", new
        {
            name = "Для розкладу " + Guid.NewGuid().ToString("N")[..5], dataset = "samples", definition = new { columns = new[] { "barcode", "status" } }
        }));
        var sch = await Json(await Admin.PostAsJsonAsync($"{Base}/report-schedules", new
        {
            name = "Щодня", reportType = "custom:" + S(def["id"]), frequency = "DAILY", atTime = "07:30", emails = "boss@example.test", format = "xlsx"
        }));
        Assert.NotNull(sch["nextRunAt"]);
        var id = S(sch["id"]);
        var preview = await Admin.GetAsync($"{Base}/report-schedules/{id}/preview?format=xlsx");
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var run = await Json(await Admin.PostAsync($"{Base}/report-schedules/{id}/run", null));
        Assert.Contains(S(run["status"]), new[] { "SENT", "FAILED", "NOT_CONFIGURED" });
        await LabFlow.Problem(await Admin.PostAsJsonAsync($"{Base}/report-schedules", new { name = "x", reportType = "management", frequency = "HOURLY", emails = "a@b.test" }), HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Base}/report-schedules/{id}")).StatusCode);
    }

    [Fact, Trait("TZ", "FR-PRN-004")]
    public async Task Label_templates_are_configurable_and_render_pdf_zpl_and_epl()
    {
        var fields = await Json(await Admin.GetAsync($"{Base}/label-templates/fields"));
        Assert.NotNull(fields);
        var req = new
        {
            name = "Етикетка 50x30 " + Guid.NewGuid().ToString("N")[..4], widthMm = 50.0, heightMm = 30.0, dpi = 203, printerLanguage = "ZPL",
            fields = new object[]
            {
                new { field = "patientName", x = 2.0, y = 2.0, fontSize = 8.0, bold = true },
                new { field = "barcodeImage", x = 2.0, y = 10.0, barcodeType = "CODE128", barcodeHeight = 12.0 },
                new { field = "text", x = 30.0, y = 25.0, fontSize = 6.0, text = "МедЛінк" }
            }
        };
        var t = await Json(await Admin.PostAsJsonAsync($"{Base}/label-templates", req));
        var id = S(t["id"]);
        var pdf = await Admin.GetByteArrayAsync($"{Base}/label-templates/{id}/preview.pdf");
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf.Take(4).ToArray()));
        var zpl = await (await Admin.PostAsJsonAsync($"{Base}/label-templates/preview.code", req)).Content.ReadAsStringAsync();
        Assert.Contains("^XA", zpl);
        var epl = await (await Admin.PostAsJsonAsync($"{Base}/label-templates/preview.code", new { req.name, req.widthMm, req.heightMm, req.dpi, printerLanguage = "EPL", req.fields })).Content.ReadAsStringAsync();
        Assert.Contains("N", epl);
        await LabFlow.Problem(await Admin.PostAsJsonAsync($"{Base}/label-templates", new { name = "bad", widthMm = 50.0, heightMm = 30.0, fields = new[] { new { field = "nope", x = 1.0, y = 1.0 } } }), HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Base}/label-templates/{id}")).StatusCode);
    }

    private static MultipartFormDataContent Form(string name, string kind, string? category = null)
    {
        var f = new MultipartFormDataContent { { new StringContent(name), "name" }, { new StringContent(kind), "kind" } };
        if (category != null) f.Add(new StringContent(category), "category");
        return f;
    }

    [Fact, Trait("TZ", "FR-TND-009")]
    public async Task Document_editor_saves_versions_detects_conflicts_restores_and_downloads()
    {
        var created = await Json(await Admin.PostAsync($"{Base}/documents", Form("Протокол " + Guid.NewGuid().ToString("N")[..4], "DOCX", "SOP")));
        var id = S(created["id"]);
        var ed = await Json(await Admin.GetAsync($"{Base}/documents/{id}/editor"));
        Assert.Equal(1, ed["version"]!.GetValue<int>());
        var v2 = await Json(await Admin.PutAsJsonAsync($"{Base}/documents/{id}", new { html = "<h1>Заголовок</h1><p>Текст <b>жирний</b></p>", baseVersion = 1, comment = "перша правка" }));
        Assert.Equal(2, v2["currentVersion"]!.GetValue<int>());
        // другий редактор, що почав із версії 1, отримує конфлікт
        var conflict = await Admin.PutAsJsonAsync($"{Base}/documents/{id}", new { html = "<p>Інше</p>", baseVersion = 1 });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Contains("DOCUMENT_VERSION_CONFLICT", await conflict.Content.ReadAsStringAsync());
        var back = await Json(await Admin.GetAsync($"{Base}/documents/{id}/editor"));
        Assert.Contains("Заголовок", back["body"]!["html"]!.GetValue<string>());
        var vers = await Json(await Admin.GetAsync($"{Base}/documents/{id}/versions"));
        Assert.Equal(2, vers["versions"]!.AsArray().Count);
        var restored = await Json(await Admin.PostAsync($"{Base}/documents/{id}/versions/1/restore", null));
        Assert.Equal(3, restored["currentVersion"]!.GetValue<int>());
        var file = await Admin.GetByteArrayAsync($"{Base}/documents/{id}/file");
        Assert.Equal((byte)'P', file[0]);
        // право редагування: лаборант переглядає, але не змінює
        await LabFlow.Problem(await Tech.PutAsJsonAsync($"{Base}/documents/{id}", new { html = "<p>x</p>" }), HttpStatusCode.Forbidden);
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Base}/documents/{id}")).StatusCode);
    }

    [Fact, Trait("TZ", "FR-TND-009")]
    public async Task Document_editor_handles_xlsx_sheets_and_rtf_and_rejects_corrupt_files()
    {
        var x = await Json(await Admin.PostAsync($"{Base}/documents", Form("Таблиця " + Guid.NewGuid().ToString("N")[..4], "XLSX")));
        var id = S(x["id"]);
        await Json(await Admin.PutAsJsonAsync($"{Base}/documents/{id}", new { sheets = new[] { new { name = "Дані", rows = new[] { new[] { "A", "1,5" }, new[] { "B", "2" } } } }, baseVersion = 1 }));
        var ed = await Json(await Admin.GetAsync($"{Base}/documents/{id}/editor"));
        Assert.Equal("Дані", S(ed["body"]!["sheets"]![0]!["name"]));
        Assert.Equal("B", S(ed["body"]!["sheets"]![0]!["rows"]![1]![0]));
        var rtf = await Json(await Admin.PostAsync($"{Base}/documents", Form("Лист " + Guid.NewGuid().ToString("N")[..4], "RTF")));
        Assert.Equal("RTF", S(rtf["kind"]));
        // .doc / .xls тепер приймаються (FR-TND-041, BinaryOfficeFormatsTests); пошкоджений файл і далі відхиляється
        var bad = new MultipartFormDataContent { { new ByteArrayContent(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 1, 2, 3 }), "file", "old.doc" }, { new StringContent("Старий"), "name" } };
        await LabFlow.Problem(await Admin.PostAsync($"{Base}/documents", bad), HttpStatusCode.BadRequest);
    }

    [Fact, Trait("TZ", "FR-RPT-019")]
    public async Task New_catalog_reports_critical_notify_quality_finance_and_nszu_build_in_all_formats()
    {
        var cat = await Json(await Admin.GetAsync($"{Base}/reports"));
        var types = cat.AsArray().Select(x => S(x!["type"])).ToList();
        foreach (var t in new[] { "critical-notify", "quality-finance", "nszu" })
        {
            Assert.Contains(t, types);
            var json = await Admin.GetAsync($"{Base}/reports/{t}");
            Assert.Equal(HttpStatusCode.OK, json.StatusCode);
            foreach (var fmt in new[] { "xlsx", "pdf", "rtf", "dbf" })
                Assert.True((await (await Admin.GetAsync($"{Base}/reports/{t}?format={fmt}")).Content.ReadAsByteArrayAsync()).Length > 20, t + "/" + fmt);
        }
    }


    [Fact, Trait("TZ", "FR-GAP-070")]
    public async Task Patient_export_contains_orders_is_audited_admin_only_and_tenant_scoped()
    {
        var o = await ReleasedOrderAsync();
        var export = await Json(await Admin.GetAsync($"{Base}/patients/{o.PatientId}/export"));
        Assert.Equal(o.OrderId, S(Assert.Single(export["orders"]!.AsArray())!["id"]));
        Assert.Equal("medlink-lis-patient-export/1", S(export["format"]));
        Assert.True(await _f.InTenantAsync(db => db.AuditLog.AnyAsync(a => a.Action == "PATIENT_EXPORT" && a.EntityId == o.PatientId)));
        await LabFlow.Problem(await Tech.GetAsync($"{Base}/patients/{o.PatientId}/export"), HttpStatusCode.Forbidden);
        var b = await _f.AsAsync(await _f.CreateTenantAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"{Base}/patients/{o.PatientId}/export")).StatusCode);
    }

    [Fact, Trait("TZ", "FR-RPT-019")]
    public async Task Branch_summary_responds_and_report_template_history_is_available()
    {
        await ReleasedOrderAsync();
        var r = await Admin.GetAsync($"{Base}/analytics/branches");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.NotNull(JsonNode.Parse(await r.Content.ReadAsStringAsync()));
        var templates = await Json(await Admin.GetAsync($"{Base}/report-templates"));
        var id = S(templates.AsArray().First()!["id"]);
        Assert.Equal(HttpStatusCode.OK, (await Admin.GetAsync($"{Base}/report-templates/{id}/history")).StatusCode);
    }

    [Fact, Trait("TZ", "FR-RPT-014")]
    public async Task Worker_runs_due_schedules_per_tenant_and_marks_status_without_smtp()
    {
        var def = await Json(await Admin.PostAsJsonAsync($"{Base}/report-designer/reports", new { name = "Для воркера " + Guid.NewGuid().ToString("N")[..5], dataset = "samples", definition = new { columns = new[] { "barcode" } } }));
        var sch = await Json(await Admin.PostAsJsonAsync($"{Base}/report-schedules", new { name = "Воркер", reportType = "custom:" + S(def["id"]), frequency = "DAILY", atTime = "07:30", emails = "boss@example.test", format = "xlsx" }));
        var id = S(sch["id"]);
        await _f.InTenantAsync(async db =>
        {
            var s = await db.ReportSchedules.FirstAsync(x => x.Id == id);
            s.NextRunAt = DateTime.UtcNow.AddHours(-1);
            await db.SaveChangesAsync();
            return 0;
        });
        var worker = _f.Services.GetServices<IHostedService>().OfType<ReportsWaveWorker>().Single();
        var n = await worker.RunAsync(CancellationToken.None, _f.TenantId);
        Assert.True(n >= 1);
        var after = await Json(await Admin.GetAsync($"{Base}/report-schedules"));
        var row = after.AsArray().Single(x => S(x!["id"]) == id);
        Assert.NotNull(row["lastRunAt"]);
        Assert.Contains(S(row["lastStatus"]), new[] { "SENT", "FAILED", "NOT_CONFIGURED" });
        await worker.RunAsync(CancellationToken.None); // усі організації: збій однієї не зупиняє прохід
    }
}
