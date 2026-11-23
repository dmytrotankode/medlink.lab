using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ReportsNotificationsTenantIsolationTests
{
    private readonly LisApiFactory _f;
    public ReportsNotificationsTenantIsolationTests(LisApiFactory f) => _f = f;

    private sealed record ReportRows(string AuthorId, DateTime CreatedOn, DateTime ModifiedOn,
        string TemplateId, string TemplateName, string TemplateTitle, string TemplateHeaderNote, string TemplateFooterText, string TemplateNote,
        string ChannelId, string DivisionId, string StatId, string StatAnalyzerId, string StatProfileId, string StatPackageCode, int StatTests, double StatTatP50, double StatTatP90);

    private static readonly TestTenantValues TenantFirst = new(
        "0ab00000-0000-4000-8000-000000000001", "Лабораторія звітів А", "0db00000-0000-4000-8000-000000000001", "м. Київ, вул. Звітна, 1", "+380441000031",
        "0eb00000-0000-4000-8000-000000000001", "test-user-reports-tenant-a", "0fb00000-0000-4000-8000-000000000001", "Звітна", "Марина", "Олегівна",
        new DateTime(1988, 2, 11, 0, 0, 0, DateTimeKind.Utc), "F", "3100000031", "+380501000031", "reports-a@example.com", "м. Київ", "Співробітниця зі звітів тенанта А",
        new DateTime(2021, 5, 4, 0, 0, 0, DateTimeKind.Utc), "Адміністратор звітів", "CERT-REP-A-0001", new Guid("0cc00000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues TenantSecond = new(
        "0ab00000-0000-4000-8000-000000000002", "Лабораторія звітів Б", "0db00000-0000-4000-8000-000000000002", "м. Львів, вул. Звітна, 2", "+380322000032",
        "0eb00000-0000-4000-8000-000000000002", "test-user-reports-tenant-b", "0fb00000-0000-4000-8000-000000000002", "Звітний", "Олександр", "Миколайович",
        new DateTime(1983, 10, 23, 0, 0, 0, DateTimeKind.Utc), "M", "3100000032", "+380501000032", "reports-b@example.com", "м. Львів", "Співробітник зі звітів тенанта Б",
        new DateTime(2020, 9, 14, 0, 0, 0, DateTimeKind.Utc), "Адміністратор звітів", "CERT-REP-B-0002", new Guid("0cc00000-0000-4000-8000-000000000002"));

    private static readonly ReportRows RowsFirst = new("0eb00000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 18, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 18, 10, 0, 0, DateTimeKind.Utc),
        "0cd10000-0000-4000-8000-000000000001", "Остаточний бланк, тенант А", "Результати лабораторних досліджень, тенант А",
        "Лабораторія акредитована, тенант А", "Результати не є діагнозом, тенант А", "Перша версія бланка, тенант А",
        "0cd20000-0000-4000-8000-000000000001", "0db00000-0000-4000-8000-000000000001", "0cd30000-0000-4000-8000-000000000001",
        "0cd40000-0000-4000-8000-000000000001", "0cd50000-0000-4000-8000-000000000001", "PKG-CHECKUP-A", 42, 95.5, 180.0);

    private static readonly ReportRows RowsSecond = new("0eb00000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 18, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc),
        "0cd10000-0000-4000-8000-000000000002", "Остаточний бланк, тенант Б", "Результати лабораторних досліджень, тенант Б",
        "Лабораторія акредитована, тенант Б", "Результати не є діагнозом, тенант Б", "Перша версія бланка, тенант Б",
        "0cd20000-0000-4000-8000-000000000002", "0db00000-0000-4000-8000-000000000002", "0cd30000-0000-4000-8000-000000000002",
        "0cd40000-0000-4000-8000-000000000002", "0cd50000-0000-4000-8000-000000000002", "PKG-CHECKUP-B", 57, 110.0, 205.5);

    private async Task WriteRowsAsync(string tenantId, ReportRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.ReportTemplates.Add(new LabReportTemplate
            {
                Id = rows.TemplateId, Variant = "final", Version = 1, Name = rows.TemplateName, Title = rows.TemplateTitle, HeaderNote = rows.TemplateHeaderNote,
                FooterText = rows.TemplateFooterText, Languages = "uk,en", Note = rows.TemplateNote, IsActive = true, RecordState = RecordStates.Active,
                CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId
            });
            db.NotifyChannelSettings.Add(new LabNotifyChannel
            {
                Id = rows.ChannelId, Channel = "EMAIL", IsEnabled = true, RecordState = RecordStates.Active,
                CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId
            });
            db.StatDaily.Add(new LabStatDaily
            {
                Id = rows.StatId, Day = new DateTime(2026, 11, 17, 0, 0, 0, DateTimeKind.Utc), AnalyzerId = rows.StatAnalyzerId, ProfileId = rows.StatProfileId,
                TestCode = "GLU", Source = "POLYCLINIC", PackageCode = rows.StatPackageCode, DepartmentId = rows.DivisionId, IsCito = true,
                Tests = rows.StatTests, Reruns = 3, Rejected = 1, TatP50 = rows.StatTatP50, TatP90 = rows.StatTatP90, RecordState = RecordStates.Active,
                CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId
            });
            await db.SaveChangesAsync();
        });
    }

    private static List<string> Lines(params (string Table, IEnumerable<string> Values)[] tables) =>
        tables.Select(t => t.Table + ": " + string.Join(" | ", t.Values.OrderBy(v => v, StringComparer.Ordinal))).ToList();

    private static List<string> Expected(ReportRows rows) => Lines(
        ("lab_report_template", new[] { rows.TemplateTitle }),
        ("lab_notify_channel", new[] { rows.ChannelId }),
        ("lab_stat_daily", new[] { rows.StatId }));

    private async Task<List<string>> ReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_report_template", await db.ReportTemplates.AsNoTracking().Select(x => x.Title!).ToListAsync()),
            ("lab_notify_channel", await db.NotifyChannelSettings.AsNoTracking().Select(x => x.Id).ToListAsync()),
            ("lab_stat_daily", await db.StatDaily.AsNoTracking().Select(x => x.Id).ToListAsync())));
    }

    private static async Task<List<string>> InTenantAsync(NpgsqlConnection connection, string tenantId, string sql)
    {
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, transaction))
        {
            set.Parameters.AddWithValue("tenant", tenantId);
            await set.ExecuteNonQueryAsync();
        }
        var values = new List<string>();
        await using (var command = new NpgsqlCommand(sql, connection, transaction))
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync()) values.Add(reader.GetValue(0).ToString()!);
        await transaction.CommitAsync();
        return values;
    }

    private static async Task<List<string>> ReadThroughRowLevelSecurityAsync(NpgsqlConnection connection, string tenantId) => Lines(
        ("lab_report_template", await InTenantAsync(connection, tenantId, "SELECT title FROM lab_report_template")),
        ("lab_notify_channel", await InTenantAsync(connection, tenantId, "SELECT id FROM lab_notify_channel")),
        ("lab_stat_daily", await InTenantAsync(connection, tenantId, "SELECT id FROM lab_stat_daily")));

    [Fact]
    public async Task Report_and_notification_rows_written_in_one_tenant_are_not_visible_in_the_other()
    {
        var pair = await _f.CreateTenantPairAsync(TenantFirst, TenantSecond);
        await WriteRowsAsync(pair.First.TenantId, RowsFirst);
        await WriteRowsAsync(pair.Second.TenantId, RowsSecond);

        await using var connection = new NpgsqlConnection(_f.AppConnectionString);
        await connection.OpenAsync();
        foreach (var (tenant, rows) in new[] { (pair.First, RowsFirst), (pair.Second, RowsSecond) })
        {
            var expected = Expected(rows);
            Assert.Equal(expected, await ReadThroughModelAsync(tenant.TenantId));
            Assert.Equal(expected, await ReadThroughRowLevelSecurityAsync(connection, tenant.TenantId));
        }
    }

    private sealed record HeldApiRows(string PatientId, string OrderId, string SettingsId);

    private sealed record HeldReportRows(string Label, string EmployeeId, DateTime CreatedOn, DateTime ModifiedOn,
        string ArchiveId, string ArchiveHash, string RunId, string RunParamsJson, string NotificationText, string[] IdempotencyKeys, string[] ProviderMessageIds,
        bool Subscribed, string BloodGroupTestCodes, string RhTestCodes);

    private static readonly TestTenantValues HeldTenantFirst = new(
        "0a730000-0000-4000-8000-000000000001", "Лабораторія бланків А", "0d730000-0000-4000-8000-000000000001", "м. Київ, вул. Бланкова, 1", "+380441000171",
        "0e730000-0000-4000-8000-000000000001", "test-user-held-reports-tenant-a", "0f730000-0000-4000-8000-000000000001", "Бланкова", "Ірина", "Олексіївна",
        new DateTime(1987, 12, 2, 0, 0, 0, DateTimeKind.Utc), "F", "3100000171", "+380501000171", "held-reports-a@example.com", "м. Київ", "Адміністраторка бланків тенанта А",
        new DateTime(2022, 9, 5, 0, 0, 0, DateTimeKind.Utc), "Адміністратор бланків", "CERT-HT71-A-0001", new Guid("0c730000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues HeldTenantSecond = new(
        "0a730000-0000-4000-8000-000000000002", "Лабораторія бланків Б", "0d730000-0000-4000-8000-000000000002", "м. Львів, вул. Бланкова, 2", "+380322000172",
        "0e730000-0000-4000-8000-000000000002", "test-user-held-reports-tenant-b", "0f730000-0000-4000-8000-000000000002", "Бланковий", "Тарас", "Михайлович",
        new DateTime(1982, 5, 30, 0, 0, 0, DateTimeKind.Utc), "M", "3100000172", "+380501000172", "held-reports-b@example.com", "м. Львів", "Адміністратор бланків тенанта Б",
        new DateTime(2021, 1, 25, 0, 0, 0, DateTimeKind.Utc), "Адміністратор бланків", "CERT-HT71-B-0002", new Guid("0c730000-0000-4000-8000-000000000002"));

    private static readonly HeldReportRows HeldRowsFirst = new("тенант А", "0e730000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 19, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc),
        "0b730100-0000-4000-8000-000000000001", "ht71a0000000000000000000000000000000000000000000000000000000001",
        "0b730200-0000-4000-8000-000000000001", "{\"from\":\"2026-11-01\",\"to\":\"2026-11-18\",\"tenant\":\"А\"}",
        "Результати готові, тенант А", new[] { "HT71-NOTIFY-A-0001", "HT71-NOTIFY-A-0002" }, new[] { "HT71-MSG-A-0001", "HT71-MSG-A-0002" }, true, "HT71ABO", "HT71RH");

    private static readonly HeldReportRows HeldRowsSecond = new("тенант Б", "0e730000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 19, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc),
        "0b730100-0000-4000-8000-000000000002", "ht71b0000000000000000000000000000000000000000000000000000000002",
        "0b730200-0000-4000-8000-000000000002", "{\"from\":\"2026-11-02\",\"to\":\"2026-11-17\",\"tenant\":\"Б\"}",
        "Результати готові, тенант Б", new[] { "HT71-NOTIFY-B-0001", "HT71-NOTIFY-B-0002" }, new[] { "HT71-MSG-B-0001", "HT71-MSG-B-0002" }, false, "HT71ABO,HT71ABO2", "HT71RH,HT71RH2");

    private static async Task<JsonNode> HeldJson(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> HeldSharedDictionaryRowAsync(HttpClient c, string dictionary, string code, object body)
    {
        var existing = await c.GetAsync($"/api/v1/lab/dictionaries/{dictionary}/{code}");
        if (existing.IsSuccessStatusCode) return await HeldJson(existing);
        Assert.Equal(404, (int)existing.StatusCode);
        return await HeldJson(await c.PostAsJsonAsync($"/api/v1/lab/dictionaries/{dictionary}", body));
    }

    private static async Task<HeldApiRows> HeldApiRowsAsync(HttpClient c, string label)
    {
        await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/payers", new { code = "PATIENT", name = "Пацієнт, " + label, kind = "PATIENT", isActive = true }));
        var biomaterial = await HeldSharedDictionaryRowAsync(c, "biomaterials", "HT71-BM", new { code = "HT71-BM", name = "Кров венозна, " + label, stabilityHours = 24 });
        var tube = await HeldSharedDictionaryRowAsync(c, "tube-types", "HT71-TUBE", new { code = "HT71-TUBE", name = "Пробірка ЕДТА, " + label, colorCode = "#7A3E9D", volumeMl = 3.0 });
        await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/dictionaries/tests", new { code = "HT71ABO", name = "Група крові, " + label, unit = "-", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "IMMUNO", price = 220.0 }));
        var patient = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/patients", new { lastName = "Бланкова", firstName = "Софія, " + label, birthDate = "1991-04-15", gender = "F" }));
        var order = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = patient["id"]!.GetValue<string>(), testIds = new[] { "HT71ABO" } }));
        var orderId = order["id"]!.GetValue<string>();
        var barcode = order["samples"]![0]!["barcode"]!.GetValue<string>();
        var orderTestId = order["tests"]![0]!["id"]!.GetValue<string>();
        await HeldJson(await c.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 3.0 }));
        await HeldJson(await c.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/receive", new { }));
        var row = await HeldJson(await c.PutAsJsonAsync($"/api/v1/lab/results/{orderTestId}", new { stringValue = "A(II) Rh+" }));
        if (row["status"]!.GetValue<string>() is not ("VERIFIED" or "AUTO_VERIFIED"))
            await HeldJson(await c.PostAsJsonAsync($"/api/v1/lab/results/{orderTestId}/verify", new { comment = "Перевірено, " + label }));
        await HeldJson(await c.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/release", new { }));
        var settings = await HeldJson(await c.PutAsJsonAsync("/api/v1/lab/settings/lab", new { name = "Лабораторія бланків, " + label, directorName = "Завідувачка, " + label }));
        return new HeldApiRows(patient["id"]!.GetValue<string>(), orderId, settings["id"]!.GetValue<string>());
    }

    private async Task WriteHeldRowsAsync(string tenantId, HeldApiRows api, HeldReportRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.ReportArchive.Add(new LabReportArchive
            {
                Id = rows.ArchiveId, OrderId = api.OrderId, VersionNo = 2, Kind = "AMENDED", Language = "en", Variant = "final", AmendsVersionNo = 1, AmendReason = "Виправлено одиниці, " + rows.Label,
                ContentHash = rows.ArchiveHash, Html = "<html><body>Бланк, " + rows.Label + "</body></html>", Pdf = new byte[] { 0x25, 0x50, 0x44, 0x46 }, IssuedById = rows.EmployeeId, DuplicatesPrinted = 1,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.ReportRuns.Add(new LabReportRun
            {
                Id = rows.RunId, ReportType = "cumulative", ParamsJson = rows.RunParamsJson, PatientId = api.PatientId, RunBy = rows.EmployeeId,
                RunAt = new DateTime(2026, 11, 19, 9, 45, 0, DateTimeKind.Utc), Format = "xlsx", Rows = 12,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            var notifications = await db.Notifications.Where(x => x.OrderId == api.OrderId).OrderBy(x => x.Id).ToListAsync();
            Assert.Equal(rows.IdempotencyKeys.Length, notifications.Count);
            for (var i = 0; i < notifications.Count; i++)
            {
                var notification = notifications[i];
                notification.TemplateCode = "RESULT_READY"; notification.IdempotencyKey = rows.IdempotencyKeys[i]; notification.Attempts = 2;
                notification.NextAttemptAt = new DateTime(2026, 11, 19, 9, 52, 0, DateTimeKind.Utc); notification.LastError = "Перша спроба: тайм-аут, " + rows.Label; notification.ReasonCode = "RESULTS";
                notification.RecipientMasked = "s***@example.com"; notification.ProviderMessageId = rows.ProviderMessageIds[i]; notification.LockedBy = "notification-worker-ht71";
                notification.LockedUntil = new DateTime(2026, 11, 19, 9, 56, 0, DateTimeKind.Utc); notification.UpdatedAt = new DateTime(2026, 11, 19, 9, 55, 0, DateTimeKind.Utc);
                notification.RecipientType = "DOCTOR"; notification.RecipientEmployeeId = rows.EmployeeId; notification.MessageText = rows.NotificationText;
            }
            var patient = await db.Patients.FirstAsync(x => x.Id == api.PatientId);
            patient.SubscribedToNotifications = rows.Subscribed;
            var settings = await db.Settings.FirstAsync(x => x.Id == api.SettingsId);
            settings.BloodGroupTestCodes = rows.BloodGroupTestCodes; settings.BloodGroupJournalOnlyVerified = rows.Subscribed; settings.RhTestCodes = rows.RhTestCodes;
            await db.SaveChangesAsync();
        });
    }

    private static List<string> HeldExpected(HeldReportRows rows) => Lines(
        ("lab_report_archive", new[] { rows.ArchiveHash }),
        ("lab_report_run", new[] { rows.RunParamsJson }),
        ("lab_patient_notification", new[] { rows.NotificationText + " / RESULT_READY / DOCTOR" }),
        ("ord_patient", new[] { rows.Subscribed.ToString() }),
        ("lab_settings", new[] { rows.BloodGroupTestCodes + " / " + rows.RhTestCodes + " / " + rows.Subscribed }));

    private async Task<List<string>> HeldReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_report_archive", await db.ReportArchive.AsNoTracking().Where(x => x.Kind == "AMENDED").Select(x => x.ContentHash).ToListAsync()),
            ("lab_report_run", await db.ReportRuns.AsNoTracking().Select(x => x.ParamsJson!).ToListAsync()),
            ("lab_patient_notification", await db.Notifications.AsNoTracking().Select(x => x.MessageText! + " / " + x.TemplateCode! + " / " + x.RecipientType).Distinct().ToListAsync()),
            ("ord_patient", (await db.Patients.AsNoTracking().Select(x => x.SubscribedToNotifications).ToListAsync()).Select(v => v.ToString())),
            ("lab_settings", (await db.Settings.AsNoTracking().Select(x => new { x.BloodGroupTestCodes, x.RhTestCodes, x.BloodGroupJournalOnlyVerified }).ToListAsync())
                .Select(v => v.BloodGroupTestCodes + " / " + v.RhTestCodes + " / " + v.BloodGroupJournalOnlyVerified))));
    }

    private static async Task<List<string>> HeldReadThroughRowLevelSecurityAsync(NpgsqlConnection connection, string tenantId) => Lines(
        ("lab_report_archive", await InTenantAsync(connection, tenantId, "SELECT content_hash FROM lab_report_archive WHERE kind = 'AMENDED'")),
        ("lab_report_run", await InTenantAsync(connection, tenantId, "SELECT params_json FROM lab_report_run")),
        ("lab_patient_notification", await InTenantAsync(connection, tenantId, "SELECT DISTINCT message_text || ' / ' || template_code || ' / ' || recipient_type FROM lab_patient_notification")),
        ("ord_patient", await InTenantAsync(connection, tenantId, "SELECT subscribed_to_notifications FROM ord_patient")),
        ("lab_settings", (await InTenantAsync(connection, tenantId, "SELECT blood_group_test_codes || ' / ' || rh_test_codes || ' / ' || CASE WHEN blood_group_journal_only_verified THEN 'True' ELSE 'False' END FROM lab_settings"))));

    [Fact]
    public async Task Report_archive_run_and_notification_columns_written_in_one_tenant_are_not_visible_in_the_other()
    {
        var pair = await _f.CreateTenantPairAsync(HeldTenantFirst, HeldTenantSecond);
        var apiFirst = await HeldApiRowsAsync(pair.FirstClient, HeldRowsFirst.Label);
        var apiSecond = await HeldApiRowsAsync(pair.SecondClient, HeldRowsSecond.Label);
        await WriteHeldRowsAsync(pair.First.TenantId, apiFirst, HeldRowsFirst);
        await WriteHeldRowsAsync(pair.Second.TenantId, apiSecond, HeldRowsSecond);

        await using var connection = new NpgsqlConnection(_f.AppConnectionString);
        await connection.OpenAsync();
        foreach (var (tenant, rows) in new[] { (pair.First, HeldRowsFirst), (pair.Second, HeldRowsSecond) })
        {
            var expected = HeldExpected(rows);
            Assert.Equal(expected, await HeldReadThroughModelAsync(tenant.TenantId));
            Assert.Equal(expected, await HeldReadThroughRowLevelSecurityAsync(connection, tenant.TenantId));
        }
    }
}
