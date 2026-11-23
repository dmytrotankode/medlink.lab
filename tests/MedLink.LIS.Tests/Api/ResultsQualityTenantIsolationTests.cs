using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ResultsQualityTenantIsolationTests
{
    private readonly LisApiFactory _f;
    public ResultsQualityTenantIsolationTests(LisApiFactory f) => _f = f;

    private sealed record QualityRows(string EmployeeId, DateTime CreatedOn, DateTime ModifiedOn,
        string SopId, string SopTitle, string SopDocumentUrl, string SopDescription,
        string AcknowledgementId, string CompetencyId, string CompetencyNote);

    private static readonly TestTenantValues TenantFirst = new(
        "0a900000-0000-4000-8000-000000000001", "Лабораторія якості А", "0d900000-0000-4000-8000-000000000001", "м. Київ, вул. Якості, 1", "+380441000011",
        "0e900000-0000-4000-8000-000000000001", "test-user-quality-tenant-a", "0f900000-0000-4000-8000-000000000001", "Якісна", "Ольга", "Іванівна",
        new DateTime(1987, 5, 20, 0, 0, 0, DateTimeKind.Utc), "F", "3100000011", "+380501000011", "quality-a@example.com", "м. Київ", "Співробітниця з якості тенанта А",
        new DateTime(2021, 2, 1, 0, 0, 0, DateTimeKind.Utc), "Менеджер з якості", "CERT-QUAL-A-0001", new Guid("0c900000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues TenantSecond = new(
        "0a900000-0000-4000-8000-000000000002", "Лабораторія якості Б", "0d900000-0000-4000-8000-000000000002", "м. Львів, вул. Якості, 2", "+380322000012",
        "0e900000-0000-4000-8000-000000000002", "test-user-quality-tenant-b", "0f900000-0000-4000-8000-000000000002", "Якісний", "Петро", "Олегович",
        new DateTime(1981, 9, 7, 0, 0, 0, DateTimeKind.Utc), "M", "3100000012", "+380501000012", "quality-b@example.com", "м. Львів", "Співробітник з якості тенанта Б",
        new DateTime(2020, 4, 13, 0, 0, 0, DateTimeKind.Utc), "Менеджер з якості", "CERT-QUAL-B-0002", new Guid("0c900000-0000-4000-8000-000000000002"));

    private static readonly QualityRows RowsFirst = new("0e900000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 18, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 18, 10, 0, 0, DateTimeKind.Utc),
        "0c910000-0000-4000-8000-000000000001", "СОП контролю якості глюкози, тенант А", "https://docs.example.com/sop/qc-glu-a.pdf",
        "Порядок внутрішньолабораторного контролю якості глюкози, тенант А",
        "0c920000-0000-4000-8000-000000000001", "0c930000-0000-4000-8000-000000000001", "Допуск до визначення глюкози, тенант А");

    private static readonly QualityRows RowsSecond = new("0e900000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 18, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc),
        "0c910000-0000-4000-8000-000000000002", "СОП контролю якості глюкози, тенант Б", "https://docs.example.com/sop/qc-glu-b.pdf",
        "Порядок внутрішньолабораторного контролю якості глюкози, тенант Б",
        "0c920000-0000-4000-8000-000000000002", "0c930000-0000-4000-8000-000000000002", "Допуск до визначення глюкози, тенант Б");

    private async Task WriteRowsAsync(string tenantId, QualityRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.Sops.Add(new LabSop
            {
                Id = rows.SopId, Code = "SOP-QC-GLU", Title = rows.SopTitle, Version = "1.0", Status = "ACTIVE",
                EffectiveFrom = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), ReviewDueAt = new DateTime(2027, 11, 1, 0, 0, 0, DateTimeKind.Utc),
                DocumentUrl = rows.SopDocumentUrl, Description = rows.SopDescription, TargetKind = "TEST", TargetCode = "GLU", ApprovedById = rows.EmployeeId,
                CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.SopAcknowledgements.Add(new LabSopAcknowledgement
            {
                Id = rows.AcknowledgementId, SopId = rows.SopId, SopCode = "SOP-QC-GLU", SopVersion = "1.0", EmployeeId = rows.EmployeeId,
                AcknowledgedAt = new DateTime(2026, 11, 18, 9, 30, 0, DateTimeKind.Utc),
                CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.Competencies.Add(new LabStaffCompetency
            {
                Id = rows.CompetencyId, EmployeeId = rows.EmployeeId, Kind = "TEST", TargetCode = "GLU",
                AssessedAt = new DateTime(2026, 11, 18, 9, 15, 0, DateTimeKind.Utc), ValidUntil = new DateTime(2027, 11, 18, 0, 0, 0, DateTimeKind.Utc),
                AssessorId = rows.EmployeeId, Note = rows.CompetencyNote, IsActive = true,
                CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            await db.SaveChangesAsync();
        });
    }

    private static List<string> Lines(params (string Table, IEnumerable<string> Values)[] tables) =>
        tables.Select(t => t.Table + ": " + string.Join(" | ", t.Values.OrderBy(v => v, StringComparer.Ordinal))).ToList();

    private static List<string> Expected(QualityRows rows) => Lines(
        ("lab_sop", new[] { rows.SopTitle }),
        ("lab_sop_acknowledgement", new[] { rows.EmployeeId }),
        ("lab_staff_competency", new[] { rows.CompetencyNote }));

    private async Task<List<string>> ReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_sop", await db.Sops.AsNoTracking().Select(x => x.Title).ToListAsync()),
            ("lab_sop_acknowledgement", await db.SopAcknowledgements.AsNoTracking().Select(x => x.EmployeeId).ToListAsync()),
            ("lab_staff_competency", await db.Competencies.AsNoTracking().Select(x => x.Note!).ToListAsync())));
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
        ("lab_sop", await InTenantAsync(connection, tenantId, "SELECT title FROM lab_sop")),
        ("lab_sop_acknowledgement", await InTenantAsync(connection, tenantId, "SELECT employee_id FROM lab_sop_acknowledgement")),
        ("lab_staff_competency", await InTenantAsync(connection, tenantId, "SELECT note FROM lab_staff_competency")));

    [Fact]
    public async Task Quality_registry_rows_written_in_one_tenant_are_not_visible_in_the_other()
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

    private sealed record HeldApiRows(string PatientId, string SecondPatientId, string OrderTestId, string SampleId, string AnalyzerId, string ParameterMapId, string LotId, string SettingsId);

    private sealed record HeldQualityRows(string Label, string EmployeeId, DateTime CreatedOn, DateTime ModifiedOn,
        string AttemptId, string AttemptComment, string CalibrationId, string CalibrationComment, string AlertId, string AlertNote, string PanicCallId,
        string ConsentId, string ConsentNote, string MergeId, string MergeReason, string ConsumptionId, string ConsumptionWarning,
        string ResultCalibrationWarning, string ResultLotNumber, int RerunCount, int UnitsPerTest, double AutoDilutionFactor, string CompetencyCheckMode);

    private static readonly TestTenantValues HeldTenantFirst = new(
        "0a710000-0000-4000-8000-000000000001", "Лабораторія результатів А", "0d710000-0000-4000-8000-000000000001", "м. Київ, вул. Результатна, 1", "+380441000151",
        "0e710000-0000-4000-8000-000000000001", "test-user-held-results-tenant-a", "0f710000-0000-4000-8000-000000000001", "Результатна", "Оксана", "Петрівна",
        new DateTime(1985, 1, 17, 0, 0, 0, DateTimeKind.Utc), "F", "3100000151", "+380501000151", "held-results-a@example.com", "м. Київ", "Лікарка з результатів тенанта А",
        new DateTime(2021, 6, 1, 0, 0, 0, DateTimeKind.Utc), "Лікар-лаборант", "CERT-HT51-A-0001", new Guid("0c710000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues HeldTenantSecond = new(
        "0a710000-0000-4000-8000-000000000002", "Лабораторія результатів Б", "0d710000-0000-4000-8000-000000000002", "м. Львів, вул. Результатна, 2", "+380322000152",
        "0e710000-0000-4000-8000-000000000002", "test-user-held-results-tenant-b", "0f710000-0000-4000-8000-000000000002", "Результатний", "Віктор", "Ігорович",
        new DateTime(1980, 7, 23, 0, 0, 0, DateTimeKind.Utc), "M", "3100000152", "+380501000152", "held-results-b@example.com", "м. Львів", "Лікар з результатів тенанта Б",
        new DateTime(2020, 3, 9, 0, 0, 0, DateTimeKind.Utc), "Лікар-лаборант", "CERT-HT51-B-0002", new Guid("0c710000-0000-4000-8000-000000000002"));

    private static readonly HeldQualityRows HeldRowsFirst = new("тенант А", "0e710000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 19, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc),
        "0b710100-0000-4000-8000-000000000001", "Повтор із розведенням 1:5, тенант А", "0b710200-0000-4000-8000-000000000001", "Калібрування прийнято, тенант А",
        "0b710300-0000-4000-8000-000000000001", "Лікаря повідомлено телефоном, тенант А", "0b710400-0000-4000-8000-000000000001",
        "0b710500-0000-4000-8000-000000000001", "Згода підписана на папері, тенант А", "0b710600-0000-4000-8000-000000000001", "Дубль картки пацієнта, тенант А",
        "0b710700-0000-4000-8000-000000000001", "Залишок лоту нижче мінімуму, тенант А",
        "Калібрування спливає через 3 дні, тенант А", "HT51-LOT-NUM-A", 2, 2, 5.0, "WARN");

    private static readonly HeldQualityRows HeldRowsSecond = new("тенант Б", "0e710000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 19, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc),
        "0b710100-0000-4000-8000-000000000002", "Повтор із розведенням 1:10, тенант Б", "0b710200-0000-4000-8000-000000000002", "Калібрування прийнято, тенант Б",
        "0b710300-0000-4000-8000-000000000002", "Лікаря повідомлено телефоном, тенант Б", "0b710400-0000-4000-8000-000000000002",
        "0b710500-0000-4000-8000-000000000002", "Згода підписана на папері, тенант Б", "0b710600-0000-4000-8000-000000000002", "Дубль картки пацієнта, тенант Б",
        "0b710700-0000-4000-8000-000000000002", "Залишок лоту нижче мінімуму, тенант Б",
        "Калібрування спливає через 5 днів, тенант Б", "HT51-LOT-NUM-B", 3, 3, 10.0, "STRICT");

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
        var biomaterial = await HeldSharedDictionaryRowAsync(c, "biomaterials", "HT51-BM", new { code = "HT51-BM", name = "Сироватка крові, " + label, stabilityHours = 24 });
        var tube = await HeldSharedDictionaryRowAsync(c, "tube-types", "HT51-TUBE", new { code = "HT51-TUBE", name = "Пробірка з гелем, " + label, colorCode = "#C8102E", volumeMl = 5.0 });
        await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/dictionaries/tests", new { code = "HT51GLU", name = "Глюкоза, " + label, unit = "ммоль/л", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM", price = 250.0 }));
        var patient = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/patients", new { lastName = "Результатна", firstName = "Ганна, " + label, birthDate = "1984-03-12", gender = "F" }));
        var secondPatient = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/patients", new { lastName = "Результатна", firstName = "Ганна (дубль), " + label, birthDate = "1984-03-12", gender = "F" }));
        var order = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = patient["id"]!.GetValue<string>(), testIds = new[] { "HT51GLU" } }));
        var barcode = order["samples"]![0]!["barcode"]!.GetValue<string>();
        await HeldJson(await c.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        await HeldJson(await c.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/receive", new { }));
        var orderTestId = order["tests"]![0]!["id"]!.GetValue<string>();
        await HeldJson(await c.PutAsJsonAsync($"/api/v1/lab/results/{orderTestId}", new { numericValue = 5.4 }));
        var analyzerType = await HeldSharedDictionaryRowAsync(c, "analyzer-types", "HT51-AT", new { code = "HT51-AT", name = "Біохімічний аналізатор, " + label, category = "BIOCHEM", exchType = "ASTM" });
        var analyzer = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/analyzers", new
        {
            code = "HT51-AN", name = "Аналізатор глюкози, " + label, analyzerTypeId = analyzerType["id"]!.GetValue<int>(), connectionMode = "TCP", tcpHost = "127.0.0.1", tcpPort = 5171,
            parameterMap = new[] { new { analyzerCode = "GLU", testCode = "HT51GLU", factor = 1.0, offset = 0.0 } }
        }));
        var analyzerId = analyzer["id"]!.GetValue<string>();
        var lot = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/reagents/lots", new
        {
            analyzerId, testCode = "HT51GLU", reagentName = "Реагент глюкози, " + label, lotNumber = "HT51-LOT", manufacturer = "Roche Diagnostics", testsInitial = 500, minimumTests = 50,
            expiryDate = new DateTime(2027, 11, 30, 0, 0, 0, DateTimeKind.Utc), openedAt = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), onboardStabilityDays = 28
        }));
        var settings = await HeldJson(await c.PutAsJsonAsync("/api/v1/lab/settings/lab", new { name = "Лабораторія результатів, " + label, directorName = "Завідувачка, " + label }));
        return new HeldApiRows(patient["id"]!.GetValue<string>(), secondPatient["id"]!.GetValue<string>(), orderTestId, order["samples"]![0]!["id"]!.GetValue<string>(),
            analyzerId, analyzer["parameterMap"]![0]!["id"]!.GetValue<string>(), lot["id"]!.GetValue<string>(), settings["id"]!.GetValue<string>());
    }

    private async Task WriteHeldRowsAsync(string tenantId, HeldApiRows api, HeldQualityRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            var result = await db.Results.FirstAsync(x => x.OrderTestId == api.OrderTestId);
            db.ResultAttempts.Add(new LabResultAttempt
            {
                Id = rows.AttemptId, OrderTestId = api.OrderTestId, AttemptNo = 2, Kind = "DILUTION", NumericValue = 27.0, StringValue = "27.0", Unit = "ммоль/л", Flag = "HIGH",
                DilutionFactor = rows.AutoDilutionFactor, RawValue = 5.4, OutOfLinearity = true, AnalyzerId = api.AnalyzerId, ReagentLotId = api.LotId, EnteredById = rows.EmployeeId,
                EnteredAt = new DateTime(2026, 11, 19, 9, 10, 0, DateTimeKind.Utc), IsAccepted = true, SupersededByRerun = true, AcceptedById = rows.EmployeeId,
                AcceptedAt = new DateTime(2026, 11, 19, 9, 20, 0, DateTimeKind.Utc), Comment = rows.AttemptComment,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.Calibrations.Add(new LabCalibration
            {
                Id = rows.CalibrationId, AnalyzerId = api.AnalyzerId, TestCode = "HT51GLU", ReagentLotId = api.LotId, CalibratorName = "Калібратор глюкози, " + rows.Label, CalibratorLot = "HT51-CAL",
                PerformedAt = new DateTime(2026, 11, 18, 8, 0, 0, DateTimeKind.Utc), CalibrationValue = 1.02, Unit = "ммоль/л", Accepted = true, RejectReason = "Немає, " + rows.Label,
                ValidUntil = new DateTime(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc), NextDueAt = new DateTime(2026, 11, 24, 8, 0, 0, DateTimeKind.Utc), PerformedById = rows.EmployeeId,
                Comment = rows.CalibrationComment,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.CriticalAlerts.Add(new LabCriticalAlert
            {
                Id = rows.AlertId, ResultId = result.Id, OrderTestId = api.OrderTestId, OrderId = (await db.OrderTests.FirstAsync(x => x.Id == api.OrderTestId)).OrderId, PatientId = api.PatientId,
                TestCode = "HT51GLU", Flag = "HH", Status = "ESCALATED", DetectedAt = new DateTime(2026, 11, 19, 9, 5, 0, DateTimeKind.Utc), DoctorEmployeeId = rows.EmployeeId,
                DoctorName = "Лікар відділення, " + rows.Label, DoctorNotifiedAt = new DateTime(2026, 11, 19, 9, 7, 0, DateTimeKind.Utc), DoctorChannels = "PHONE,SMS",
                EscalateAt = new DateTime(2026, 11, 19, 9, 35, 0, DateTimeKind.Utc), EscalatedAt = new DateTime(2026, 11, 19, 9, 36, 0, DateTimeKind.Utc), EscalatedToIds = rows.EmployeeId,
                AcknowledgedAt = new DateTime(2026, 11, 19, 9, 40, 0, DateTimeKind.Utc), PanicCallId = rows.PanicCallId, Note = rows.AlertNote,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PatientConsents.Add(new LabPatientConsent
            {
                Id = rows.ConsentId, PatientId = api.PatientId, Kind = "RESULTS_EMAIL", IsGranted = true, GrantedAt = new DateTime(2026, 11, 19, 8, 30, 0, DateTimeKind.Utc),
                RevokedAt = new DateTime(2026, 11, 19, 16, 0, 0, DateTimeKind.Utc), Source = "PAPER", Note = rows.ConsentNote, RecordedById = rows.EmployeeId,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PatientMerges.Add(new LabPatientMerge
            {
                Id = rows.MergeId, SourcePatientId = api.SecondPatientId, TargetPatientId = api.PatientId, SourceCaption = "Результатна Ганна (дубль), " + rows.Label,
                TargetCaption = "Результатна Ганна, " + rows.Label, Reason = rows.MergeReason, DifferentIpnConfirmed = true, MovedJson = "{\"orders\":1,\"consents\":0}",
                MergedById = rows.EmployeeId, MergedAt = new DateTime(2026, 11, 19, 9, 50, 0, DateTimeKind.Utc),
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.ReagentConsumptions.Add(new LabReagentConsumption
            {
                Id = rows.ConsumptionId, LotId = api.LotId, OrderTestId = api.OrderTestId, ResultId = result.Id, SampleId = api.SampleId, AnalyzerId = api.AnalyzerId, TestCode = "HT51GLU",
                Units = rows.UnitsPerTest, Shortfall = 1, Kind = "AUTO", ActorId = rows.EmployeeId, At = new DateTime(2026, 11, 19, 9, 12, 0, DateTimeKind.Utc), Warning = rows.ConsumptionWarning,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            result.IsCalculated = true; result.CalcFormula = "HT51GLU*1"; result.CalcInputsJson = "{\"HT51GLU\":5.4}"; result.DilutionFactor = rows.AutoDilutionFactor; result.RawValue = 5.4;
            result.OutOfLinearity = true; result.ReagentLotId = api.LotId; result.ReagentLotNumber = rows.ResultLotNumber; result.CalibrationWarning = rows.ResultCalibrationWarning; result.CalibrationId = rows.CalibrationId;
            var orderTest = await db.OrderTests.FirstAsync(x => x.Id == api.OrderTestId);
            orderTest.DilutionFactor = rows.AutoDilutionFactor; orderTest.RerunCount = rows.RerunCount;
            var lot = await db.ReagentLots.FirstAsync(x => x.Id == api.LotId);
            lot.UnitsPerTest = rows.UnitsPerTest;
            var map = await db.AnalyzerParameters.FirstAsync(x => x.Id == api.ParameterMapId);
            map.LinearityLow = 0.5; map.LinearityHigh = 25.0; map.AutoDilutionFactor = rows.AutoDilutionFactor;
            var settings = await db.Settings.FirstAsync(x => x.Id == api.SettingsId);
            settings.BlockOnExpiredCalibration = true; settings.CalibrationWarnDays = 9; settings.ReagentWriteOff = true; settings.CriticalNotifyEnabled = true;
            settings.CriticalEscalationMinutes = 25; settings.CriticalEscalationEmployeeId = rows.EmployeeId; settings.CompetencyCheckMode = rows.CompetencyCheckMode;
            await db.SaveChangesAsync();
        });
    }

    private static List<string> HeldExpected(HeldQualityRows rows) => Lines(
        ("lab_result_attempt", new[] { "", rows.AttemptComment }),
        ("lab_calibration", new[] { rows.CalibrationComment }),
        ("lab_critical_alert", new[] { rows.AlertNote }),
        ("lab_patient_consent", new[] { rows.ConsentNote }),
        ("lab_patient_merge", new[] { rows.MergeReason }),
        ("lab_reagent_consumption", new[] { rows.ConsumptionWarning }),
        ("lab_test_result", new[] { rows.ResultCalibrationWarning + " / " + rows.ResultLotNumber }),
        ("lab_order_test", new[] { rows.RerunCount.ToString() }),
        ("lab_reagent_lot", new[] { rows.UnitsPerTest.ToString() }),
        ("lab_analyzer_parameter_map", new[] { rows.AutoDilutionFactor.ToString() }),
        ("lab_settings", new[] { rows.CompetencyCheckMode }));

    private async Task<List<string>> HeldReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_result_attempt", await db.ResultAttempts.AsNoTracking().Select(x => x.Comment!).ToListAsync()),
            ("lab_calibration", await db.Calibrations.AsNoTracking().Select(x => x.Comment!).ToListAsync()),
            ("lab_critical_alert", await db.CriticalAlerts.AsNoTracking().Select(x => x.Note!).ToListAsync()),
            ("lab_patient_consent", await db.PatientConsents.AsNoTracking().Select(x => x.Note!).ToListAsync()),
            ("lab_patient_merge", await db.PatientMerges.AsNoTracking().Select(x => x.Reason).ToListAsync()),
            ("lab_reagent_consumption", await db.ReagentConsumptions.AsNoTracking().Select(x => x.Warning!).ToListAsync()),
            ("lab_test_result", await db.Results.AsNoTracking().Select(x => x.CalibrationWarning! + " / " + x.ReagentLotNumber!).ToListAsync()),
            ("lab_order_test", (await db.OrderTests.AsNoTracking().Select(x => x.RerunCount).ToListAsync()).Select(v => v.ToString())),
            ("lab_reagent_lot", (await db.ReagentLots.AsNoTracking().Select(x => x.UnitsPerTest).ToListAsync()).Select(v => v.ToString())),
            ("lab_analyzer_parameter_map", (await db.AnalyzerParameters.AsNoTracking().Select(x => x.AutoDilutionFactor).ToListAsync()).Select(v => v!.Value.ToString())),
            ("lab_settings", await db.Settings.AsNoTracking().Select(x => x.CompetencyCheckMode).ToListAsync())));
    }

    private static async Task<List<string>> HeldReadThroughRowLevelSecurityAsync(NpgsqlConnection connection, string tenantId) => Lines(
        ("lab_result_attempt", await InTenantAsync(connection, tenantId, "SELECT comment FROM lab_result_attempt")),
        ("lab_calibration", await InTenantAsync(connection, tenantId, "SELECT comment FROM lab_calibration")),
        ("lab_critical_alert", await InTenantAsync(connection, tenantId, "SELECT note FROM lab_critical_alert")),
        ("lab_patient_consent", await InTenantAsync(connection, tenantId, "SELECT note FROM lab_patient_consent")),
        ("lab_patient_merge", await InTenantAsync(connection, tenantId, "SELECT reason FROM lab_patient_merge")),
        ("lab_reagent_consumption", await InTenantAsync(connection, tenantId, "SELECT warning FROM lab_reagent_consumption")),
        ("lab_test_result", await InTenantAsync(connection, tenantId, "SELECT calibration_warning || ' / ' || reagent_lot_number FROM lab_test_result")),
        ("lab_order_test", await InTenantAsync(connection, tenantId, "SELECT rerun_count FROM lab_order_test")),
        ("lab_reagent_lot", await InTenantAsync(connection, tenantId, "SELECT units_per_test FROM lab_reagent_lot")),
        ("lab_analyzer_parameter_map", await InTenantAsync(connection, tenantId, "SELECT auto_dilution_factor FROM lab_analyzer_parameter_map")),
        ("lab_settings", await InTenantAsync(connection, tenantId, "SELECT competency_check_mode FROM lab_settings")));

    [Fact]
    public async Task Result_quality_tables_and_columns_written_in_one_tenant_are_not_visible_in_the_other()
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
