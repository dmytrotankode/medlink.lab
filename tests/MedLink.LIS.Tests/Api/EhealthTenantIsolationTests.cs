using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class EhealthTenantIsolationTests
{
    private readonly LisApiFactory _f;
    public EhealthTenantIsolationTests(LisApiFactory f) => _f = f;

    private const string SharedIdempotencyKey = "SUBMIT_DR-LAB-2611-000117";

    private sealed record EhealthRows(string EmployeeId, DateTime CreatedOn, DateTime ModifiedOn,
        string OutboxId, string OutboxEntityId, string OutboxOrderId, string OutboxPayload, string OutboxLastError, string OutboxJobId, string OutboxLockedBy,
        string SessionId, string SessionOrderIdsJson, string SessionProviderId, string SessionUserActionJson, string SessionResultJson, string SessionError);

    private static readonly TestTenantValues TenantFirst = new(
        "0a9e0000-0000-4000-8000-000000000001", "Лабораторія ЕСОЗ А", "0d9e0000-0000-4000-8000-000000000001", "м. Київ, вул. Електронна, 1", "+380441000051",
        "0e9e0000-0000-4000-8000-000000000001", "test-user-ehealth-tenant-a", "0f9e0000-0000-4000-8000-000000000001", "Електронна", "Ірина", "Василівна",
        new DateTime(1986, 4, 9, 0, 0, 0, DateTimeKind.Utc), "F", "3100000051", "+380501000051", "ehealth-a@example.com", "м. Київ", "Співробітниця з ЕСОЗ тенанта А",
        new DateTime(2021, 3, 15, 0, 0, 0, DateTimeKind.Utc), "Лікар-лаборант", "CERT-EHE-A-0001", new Guid("0c9e0000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues TenantSecond = new(
        "0a9e0000-0000-4000-8000-000000000002", "Лабораторія ЕСОЗ Б", "0d9e0000-0000-4000-8000-000000000002", "м. Львів, вул. Електронна, 2", "+380322000052",
        "0e9e0000-0000-4000-8000-000000000002", "test-user-ehealth-tenant-b", "0f9e0000-0000-4000-8000-000000000002", "Електронний", "Богдан", "Петрович",
        new DateTime(1982, 9, 27, 0, 0, 0, DateTimeKind.Utc), "M", "3100000052", "+380501000052", "ehealth-b@example.com", "м. Львів", "Співробітник з ЕСОЗ тенанта Б",
        new DateTime(2020, 11, 2, 0, 0, 0, DateTimeKind.Utc), "Лікар-лаборант", "CERT-EHE-B-0002", new Guid("0c9e0000-0000-4000-8000-000000000002"));

    private static readonly EhealthRows RowsFirst = new("0e9e0000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 18, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 18, 10, 0, 0, DateTimeKind.Utc),
        "0c9e1000-0000-4000-8000-000000000001", "0c9e3000-0000-4000-8000-000000000001", "0c9e4000-0000-4000-8000-000000000001",
        "{\"patientId\":\"0c9e5000-0000-4000-8000-000000000001\",\"tenant\":\"А\"}", "Завдання ЕСОЗ ще обробляється, тенант А", "0c9e6000-0000-4000-8000-000000000001", "ehealth-outbox-worker-a",
        "0c9e2000-0000-4000-8000-000000000001", "[\"0c9e4000-0000-4000-8000-000000000001\"]", "0c9e7000-0000-4000-8000-000000000001",
        "{\"kind\":\"push\",\"hint\":\"Підтвердьте підпис у застосунку, тенант А\"}", "[{\"ok\":true,\"tenant\":\"А\"}]", "Перша спроба відхилена користувачем, тенант А");

    private static readonly EhealthRows RowsSecond = new("0e9e0000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 18, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc),
        "0c9e1000-0000-4000-8000-000000000002", "0c9e3000-0000-4000-8000-000000000002", "0c9e4000-0000-4000-8000-000000000002",
        "{\"patientId\":\"0c9e5000-0000-4000-8000-000000000002\",\"tenant\":\"Б\"}", "Завдання ЕСОЗ ще обробляється, тенант Б", "0c9e6000-0000-4000-8000-000000000002", "ehealth-outbox-worker-b",
        "0c9e2000-0000-4000-8000-000000000002", "[\"0c9e4000-0000-4000-8000-000000000002\"]", "0c9e7000-0000-4000-8000-000000000002",
        "{\"kind\":\"push\",\"hint\":\"Підтвердьте підпис у застосунку, тенант Б\"}", "[{\"ok\":true,\"tenant\":\"Б\"}]", "Перша спроба відхилена користувачем, тенант Б");

    private async Task WriteRowsAsync(string tenantId, EhealthRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.EhealthOutbox.Add(new EheOutbox
            {
                Id = rows.OutboxId, Kind = "SUBMIT_DR", EntityId = rows.OutboxEntityId, OrderId = rows.OutboxOrderId, IdempotencyKey = SharedIdempotencyKey,
                Payload = rows.OutboxPayload, Status = "WAITING_JOB", Attempts = 1, PollAttempts = 3, NextAttemptAt = new DateTime(2026, 11, 18, 9, 15, 0, DateTimeKind.Utc),
                LastError = rows.OutboxLastError, ErrorCode = "JOB_TIMEOUT", JobId = rows.OutboxJobId, LockedBy = rows.OutboxLockedBy,
                LockedUntil = new DateTime(2026, 11, 18, 9, 16, 0, DateTimeKind.Utc), DoneAt = new DateTime(2026, 11, 18, 9, 20, 0, DateTimeKind.Utc),
                UpdatedAt = new DateTime(2026, 11, 18, 9, 20, 0, DateTimeKind.Utc),
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.EhealthSignSessions.Add(new LabEhealthSignSession
            {
                Id = rows.SessionId, KeySource = "CLOUD", Signer = "CLOUD", EmployeeId = rows.EmployeeId, OrderIdsJson = rows.SessionOrderIdsJson,
                ProviderSessionId = rows.SessionProviderId, State = "COMPLETED", UserActionJson = rows.SessionUserActionJson,
                ExpiresAt = new DateTime(2026, 11, 18, 9, 10, 0, DateTimeKind.Utc), ResultJson = rows.SessionResultJson, Error = rows.SessionError,
                CompletedAt = new DateTime(2026, 11, 18, 9, 5, 0, DateTimeKind.Utc),
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            await db.SaveChangesAsync();
        });
    }

    private static List<string> Lines(params (string Table, IEnumerable<string> Values)[] tables) =>
        tables.Select(t => t.Table + ": " + string.Join(" | ", t.Values.OrderBy(v => v, StringComparer.Ordinal))).ToList();

    private static List<string> Expected(EhealthRows rows) => Lines(
        ("ehe_outbox", new[] { rows.OutboxLastError + " / " + SharedIdempotencyKey }),
        ("lab_ehealth_sign_session", new[] { rows.SessionProviderId }));

    private async Task<List<string>> ReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("ehe_outbox", await db.EhealthOutbox.AsNoTracking().Select(x => x.LastError! + " / " + x.IdempotencyKey).ToListAsync()),
            ("lab_ehealth_sign_session", await db.EhealthSignSessions.AsNoTracking().Select(x => x.ProviderSessionId!).ToListAsync())));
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
        ("ehe_outbox", await InTenantAsync(connection, tenantId, "SELECT last_error || ' / ' || idempotency_key FROM ehe_outbox")),
        ("lab_ehealth_sign_session", await InTenantAsync(connection, tenantId, "SELECT provider_session_id FROM lab_ehealth_sign_session")));

    [Fact]
    public async Task Ehealth_rows_written_in_one_tenant_are_not_visible_in_the_other()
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

    private sealed record HeldApiRows(string PatientId, string OrderId, string SampleId, string ProfileId, string SettingsId);

    private sealed record HeldEhealthRows(string Label, string EmployeeId, DateTime CreatedOn, DateTime ModifiedOn,
        string SubmissionId, string SubmissionError, string SpecimenId, string SpecimenEhealthId, string TemplateId, string TemplateName, string ConclusionId, string ConclusionText,
        string CategoryId, string ReferralId, string ReferralNumber, string EhealthPatientId, string OrderEhealthStatus, string ResultPublishOn, int SessionMinutes,
        string RequesterId, string CompletedItemId, string DiagnosticReportId);

    private static readonly TestTenantValues HeldTenantFirst = new(
        "0a750000-0000-4000-8000-000000000001", "Лабораторія е-направлень А", "0d750000-0000-4000-8000-000000000001", "м. Київ, вул. Цифрова, 1", "+380441000191",
        "0e750000-0000-4000-8000-000000000001", "test-user-held-ehealth-tenant-a", "0f750000-0000-4000-8000-000000000001", "Цифрова", "Вікторія", "Сергіївна",
        new DateTime(1989, 7, 13, 0, 0, 0, DateTimeKind.Utc), "F", "3100000191", "+380501000191", "held-ehealth-a@example.com", "м. Київ", "Лікарка з ЕСОЗ тенанта А",
        new DateTime(2023, 1, 16, 0, 0, 0, DateTimeKind.Utc), "Лікар-лаборант", "CERT-HT91-A-0001", new Guid("0c750000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues HeldTenantSecond = new(
        "0a750000-0000-4000-8000-000000000002", "Лабораторія е-направлень Б", "0d750000-0000-4000-8000-000000000002", "м. Львів, вул. Цифрова, 2", "+380322000192",
        "0e750000-0000-4000-8000-000000000002", "test-user-held-ehealth-tenant-b", "0f750000-0000-4000-8000-000000000002", "Цифровий", "Максим", "Петрович",
        new DateTime(1984, 11, 29, 0, 0, 0, DateTimeKind.Utc), "M", "3100000192", "+380501000192", "held-ehealth-b@example.com", "м. Львів", "Лікар з ЕСОЗ тенанта Б",
        new DateTime(2021, 8, 30, 0, 0, 0, DateTimeKind.Utc), "Лікар-лаборант", "CERT-HT91-B-0002", new Guid("0c750000-0000-4000-8000-000000000002"));

    private static readonly HeldEhealthRows HeldRowsFirst = new("тенант А", "0e750000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 19, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc),
        "0b750100-0000-4000-8000-000000000001", "ЕСОЗ відповів 409, тенант А", "0b750200-0000-4000-8000-000000000001", "HT91-SPECIMEN-A-0001",
        "0b750300-0000-4000-8000-000000000001", "Висновок біохімії, тенант А", "0b750400-0000-4000-8000-000000000001", "Показники в межах норми, тенант А",
        "0b750500-0000-4000-8000-000000000001", "0b750600-0000-4000-8000-000000000001", "HT91-0000-0001-A", "HT91-EH-PATIENT-A", "SENT", "SIGNED", 25,
        "0b750700-0000-4000-8000-000000000001", "0b750800-0000-4000-8000-000000000001", "0b750900-0000-4000-8000-000000000001");

    private static readonly HeldEhealthRows HeldRowsSecond = new("тенант Б", "0e750000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 19, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc),
        "0b750100-0000-4000-8000-000000000002", "ЕСОЗ відповів 409, тенант Б", "0b750200-0000-4000-8000-000000000002", "HT91-SPECIMEN-B-0002",
        "0b750300-0000-4000-8000-000000000002", "Висновок біохімії, тенант Б", "0b750400-0000-4000-8000-000000000002", "Показники в межах норми, тенант Б",
        "0b750500-0000-4000-8000-000000000002", "0b750600-0000-4000-8000-000000000002", "HT91-0000-0002-B", "HT91-EH-PATIENT-B", "ANNULLED", "RELEASED", 35,
        "0b750700-0000-4000-8000-000000000002", "0b750800-0000-4000-8000-000000000002", "0b750900-0000-4000-8000-000000000002");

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
        var biomaterial = await HeldSharedDictionaryRowAsync(c, "biomaterials", "HT91-BM", new { code = "HT91-BM", name = "Сироватка крові, " + label, stabilityHours = 24 });
        var tube = await HeldSharedDictionaryRowAsync(c, "tube-types", "HT91-TUBE", new { code = "HT91-TUBE", name = "Пробірка з гелем, " + label, colorCode = "#D2691E", volumeMl = 5.0 });
        await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/dictionaries/tests", new { code = "HT91ALT", name = "Аланінамінотрансфераза, " + label, unit = "Од/л", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM", price = 160.0 }));
        var profile = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/dictionaries/profiles", new { code = "HT91-LIVER", name = "Печінкові проби, " + label, category = "Біохімія", price = 400.0, items = new[] { new { testCode = "HT91ALT" } } }));
        var patient = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/patients", new { lastName = "Цифрова", firstName = "Яна, " + label, birthDate = "1990-02-28", gender = "F" }));
        var order = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = patient["id"]!.GetValue<string>(), testIds = new[] { "HT91ALT" } }));
        var barcode = order["samples"]![0]!["barcode"]!.GetValue<string>();
        await HeldJson(await c.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        var settings = await HeldJson(await c.PutAsJsonAsync("/api/v1/lab/settings/lab", new { name = "Лабораторія е-направлень, " + label, directorName = "Завідувачка, " + label }));
        return new HeldApiRows(patient["id"]!.GetValue<string>(), order["id"]!.GetValue<string>(), order["samples"]![0]!["id"]!.GetValue<string>(), profile["id"]!.GetValue<string>(), settings["id"]!.GetValue<string>());
    }

    private async Task WriteHeldRowsAsync(string tenantId, HeldApiRows api, HeldEhealthRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            var serviceId = await db.ServiceCatalog.AsNoTracking().Where(s => s.Code == MedLinkDefaults.GenericLabServiceCode).Select(s => s.Id).SingleAsync();
            db.ReferralCategories.Add(new EheMedicalReferralCategory
            {
                Id = rows.CategoryId, Code = "HT91-LAB", Name = "Лабораторні дослідження, " + rows.Label, EhealthCode = "laboratory_procedure", IsUsedInEhealth = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.Referrals.Add(new EheIncomingMedicalReferral
            {
                Id = rows.ReferralId, RefNumber = rows.ReferralNumber, RegDate = new DateTime(2026, 11, 18, 8, 0, 0, DateTimeKind.Utc), Caption = "Печінкові проби, " + rows.Label,
                PatientCardId = api.PatientId, PatientShortName = "Цифрова Я., " + rows.Label, ServiceCatalogServiceId = serviceId, MedicalReferralCategoryId = rows.CategoryId,
                RequesterId = rows.RequesterId, StatusId = await db.EnumRecordIdAsync("MedicalReferralStatus", "active"),
                PriorityId = MedLinkEnums.EmptyGuid, ExpirationDate = new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc), EhealthId = "HT91-EH-REF-" + rows.ReferralNumber,
                PatientInstruction = "Натще, " + rows.Label, MedicalServiceProgramId = "HT91-PROGRAM-" + rows.ReferralNumber,
                ProcessingStatusInEhealthId = await db.EnumRecordIdAsync("MedicalReferralProcessingStatusInEhealth", "in_progress"),
                TakeInWorkDate = new DateTime(2026, 11, 19, 8, 30, 0, DateTimeKind.Utc), CompleteDateInEhealth = new DateTime(2026, 11, 19, 15, 0, 0, DateTimeKind.Utc),
                CompletedWithItemEntityId = rows.CompletedItemId, CompletedWithItemEntityName = "DiagnosticReport",
                EhealthPatientId = rows.EhealthPatientId, EhealthProgramId = "HT91-EH-PROGRAM-" + rows.ReferralNumber, EhealthStatus = "active", UsedInEhealth = true,
                LastSyncedAt = new DateTime(2026, 11, 19, 8, 45, 0, DateTimeKind.Utc), QuantityIssued = 2m, QuantityRemaining = 1m,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.EhealthSubmissions.Add(new LabEhealthSubmission
            {
                Id = rows.SubmissionId, OrderId = api.OrderId, DiagnosticReportId = rows.DiagnosticReportId, Status = "ERROR", Kind = "SUBMIT",
                PackageJson = "{\"order\":\"HT91\",\"tenant\":\"" + rows.Label + "\"}", PackageHash = "HT91-HASH-" + rows.ReferralNumber, SignedData = "HT91-SIGNED-" + rows.ReferralNumber,
                SignedBy = rows.EmployeeId, SignedByName = "Цифрова Вікторія, " + rows.Label, SignedOn = new DateTime(2026, 11, 19, 9, 20, 0, DateTimeKind.Utc), CertSerial = "HT91-CERT-" + rows.ReferralNumber,
                JobId = "HT91-JOB-" + rows.ReferralNumber, EhealthReportId = "HT91-EH-DR-" + rows.ReferralNumber, Attempts = 3, LastError = rows.SubmissionError,
                NextAttemptAt = new DateTime(2026, 11, 19, 9, 40, 0, DateTimeKind.Utc), CompletedAt = new DateTime(2026, 11, 19, 9, 50, 0, DateTimeKind.Utc),
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.EhealthSpecimens.Add(new LabEhealthSpecimen
            {
                Id = rows.SpecimenId, SampleId = api.SampleId, OrderId = api.OrderId, PatientId = rows.EhealthPatientId, EhealthId = rows.SpecimenEhealthId, Status = "REGISTERED",
                PackageJson = "{\"specimen\":\"HT91\",\"tenant\":\"" + rows.Label + "\"}", PackageHash = "HT91-SP-HASH-" + rows.ReferralNumber, SignedData = "HT91-SP-SIGNED-" + rows.ReferralNumber,
                SignedBy = rows.EmployeeId, SignedOn = new DateTime(2026, 11, 19, 9, 22, 0, DateTimeKind.Utc), JobId = "HT91-SP-JOB-" + rows.ReferralNumber,
                LastError = "Повторна реєстрація відхилена, " + rows.Label, RegisteredAt = new DateTime(2026, 11, 19, 9, 25, 0, DateTimeKind.Utc),
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.ConclusionTemplates.Add(new LabConclusionTemplate
            {
                Id = rows.TemplateId, Code = "HT91-TPL", Name = rows.TemplateName, Text = "Показники печінкових проб у межах норми, " + rows.Label, ProfileId = api.ProfileId,
                ServiceCatalogServiceId = serviceId, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.ReportConclusions.Add(new LabReportConclusion
            {
                Id = rows.ConclusionId, OrderId = api.OrderId, Source = "TEMPLATE", Text = rows.ConclusionText, TemplateId = rows.TemplateId, IndicatorCodes = "HT91ALT",
                PerformerEmployeeId = rows.EmployeeId, InterpreterEmployeeId = rows.EmployeeId,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            var order = await db.Orders.FirstAsync(x => x.Id == api.OrderId);
            order.EhealthStatus = rows.OrderEhealthStatus; order.PublishedAt = new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc); order.PublishPending = true;
            var settings = await db.Settings.FirstAsync(x => x.Id == api.SettingsId);
            settings.EhealthSessionTtlMinutes = rows.SessionMinutes; settings.EhealthSessionIdleMinutes = 15; settings.EhealthSubmitInpatient = true;
            settings.ProgressiveRelease = false; settings.ConclusionTemplatesEnabled = true; settings.ResultPublishOn = rows.ResultPublishOn;
            await db.SaveChangesAsync();
        });
    }

    private static List<string> HeldExpected(HeldEhealthRows rows) => Lines(
        ("lab_ehealth_submission", new[] { rows.SubmissionError }),
        ("lab_ehealth_specimen", new[] { rows.SpecimenEhealthId }),
        ("lab_conclusion_template", new[] { rows.TemplateName }),
        ("lab_report_conclusion", new[] { rows.ConclusionText }),
        ("lab_order", new[] { rows.OrderEhealthStatus }),
        ("ehe_incoming_medical_referral", new[] { rows.EhealthPatientId }),
        ("lab_settings", new[] { rows.ResultPublishOn + " / " + rows.SessionMinutes }));

    private async Task<List<string>> HeldReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_ehealth_submission", await db.EhealthSubmissions.AsNoTracking().Select(x => x.LastError!).ToListAsync()),
            ("lab_ehealth_specimen", await db.EhealthSpecimens.AsNoTracking().Select(x => x.EhealthId).ToListAsync()),
            ("lab_conclusion_template", await db.ConclusionTemplates.AsNoTracking().Select(x => x.Name).ToListAsync()),
            ("lab_report_conclusion", await db.ReportConclusions.AsNoTracking().Select(x => x.Text!).ToListAsync()),
            ("lab_order", await db.Orders.AsNoTracking().Select(x => x.EhealthStatus).ToListAsync()),
            ("ehe_incoming_medical_referral", await db.Referrals.AsNoTracking().Select(x => x.EhealthPatientId!).ToListAsync()),
            ("lab_settings", (await db.Settings.AsNoTracking().Select(x => new { x.ResultPublishOn, x.EhealthSessionTtlMinutes }).ToListAsync()).Select(v => v.ResultPublishOn + " / " + v.EhealthSessionTtlMinutes))));
    }

    private static async Task<List<string>> HeldReadThroughRowLevelSecurityAsync(NpgsqlConnection connection, string tenantId) => Lines(
        ("lab_ehealth_submission", await InTenantAsync(connection, tenantId, "SELECT last_error FROM lab_ehealth_submission")),
        ("lab_ehealth_specimen", await InTenantAsync(connection, tenantId, "SELECT ehealth_id FROM lab_ehealth_specimen")),
        ("lab_conclusion_template", await InTenantAsync(connection, tenantId, "SELECT name FROM lab_conclusion_template")),
        ("lab_report_conclusion", await InTenantAsync(connection, tenantId, "SELECT text FROM lab_report_conclusion")),
        ("lab_order", await InTenantAsync(connection, tenantId, "SELECT ehealth_status FROM lab_order")),
        ("ehe_incoming_medical_referral", await InTenantAsync(connection, tenantId, "SELECT ehealth_patient_id FROM ehe_incoming_medical_referral")),
        ("lab_settings", await InTenantAsync(connection, tenantId, "SELECT result_publish_on || ' / ' || ehealth_session_ttl_minutes FROM lab_settings")));

    [Fact]
    public async Task Ehealth_submission_specimen_conclusion_and_referral_columns_written_in_one_tenant_are_not_visible_in_the_other()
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
