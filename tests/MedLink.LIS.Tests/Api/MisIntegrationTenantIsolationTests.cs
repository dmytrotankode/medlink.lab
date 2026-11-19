using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class MisIntegrationTenantIsolationTests
{
    private readonly LisApiFactory _f;
    public MisIntegrationTenantIsolationTests(LisApiFactory f) => _f = f;

    private sealed record MisRows(string EmployeeId, DateTime CreatedOn, DateTime ModifiedOn,
        string InterventionId, string InterventionName, string ServiceGroup,
        string PackageId, string PackageName, string PackagePurpose, string PackageItemsJson,
        string RoutingId, string RoutingOrderTestId, string RoutingOrderId, string RoutingCandidatesJson, string RoutingFromAnalyzerId, string RoutingAnalyzerId, string RoutingReason,
        string EventId, string EventOrderId, string EventMisReferralId, string EventPayload, string EventLastError, string EventLockedBy);

    private static readonly TestTenantValues TenantFirst = new(
        "0ac00000-0000-4000-8000-000000000001", "Лабораторія інтеграції МІС А", "0dc00000-0000-4000-8000-000000000001", "м. Київ, вул. Інтеграційна, 1", "+380441000041",
        "0ec00000-0000-4000-8000-000000000001", "test-user-mis-tenant-a", "0fc00000-0000-4000-8000-000000000001", "Інтеграційна", "Тетяна", "Сергіївна",
        new DateTime(1984, 6, 17, 0, 0, 0, DateTimeKind.Utc), "F", "3100000041", "+380501000041", "mis-a@example.com", "м. Київ", "Співробітниця з інтеграції тенанта А",
        new DateTime(2021, 8, 2, 0, 0, 0, DateTimeKind.Utc), "Координатор інтеграції", "CERT-MIS-A-0001", new Guid("0ce00000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues TenantSecond = new(
        "0ac00000-0000-4000-8000-000000000002", "Лабораторія інтеграції МІС Б", "0dc00000-0000-4000-8000-000000000002", "м. Львів, вул. Інтеграційна, 2", "+380322000042",
        "0ec00000-0000-4000-8000-000000000002", "test-user-mis-tenant-b", "0fc00000-0000-4000-8000-000000000002", "Інтеграційний", "Дмитро", "Андрійович",
        new DateTime(1980, 12, 5, 0, 0, 0, DateTimeKind.Utc), "M", "3100000042", "+380501000042", "mis-b@example.com", "м. Львів", "Співробітник з інтеграції тенанта Б",
        new DateTime(2020, 10, 19, 0, 0, 0, DateTimeKind.Utc), "Координатор інтеграції", "CERT-MIS-B-0002", new Guid("0ce00000-0000-4000-8000-000000000002"));

    private static readonly MisRows RowsFirst = new("0ec00000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 18, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 18, 10, 0, 0, DateTimeKind.Utc),
        "0cf10000-0000-4000-8000-000000000001", "Загальний аналіз крові, тенант А", "LAB-HEMATOLOGY-A",
        "0cf20000-0000-4000-8000-000000000001", "Пакет при госпіталізації, тенант А", "Обстеження при надходженні, тенант А",
        "[{\"serviceCode\":\"LAB-CBC-01\",\"indicators\":[\"WBC\",\"RBC\",\"HGB\"]}]",
        "0cf30000-0000-4000-8000-000000000001", "0cf50000-0000-4000-8000-000000000001", "0cf60000-0000-4000-8000-000000000001",
        "[{\"analyzerId\":\"0cf80000-0000-4000-8000-000000000001\",\"priority\":1,\"available\":true}]",
        "0cf70000-0000-4000-8000-000000000001", "0cf80000-0000-4000-8000-000000000001", "Прилад на обслуговуванні, тенант А",
        "0cf40000-0000-4000-8000-000000000001", "0cf60000-0000-4000-8000-000000000001", "0cf90000-0000-4000-8000-000000000001",
        "{\"event\":\"RESULT_READY\",\"tenant\":\"А\"}", "Перша спроба: HTTP 503, тенант А", "mis-delivery-worker-a");

    private static readonly MisRows RowsSecond = new("0ec00000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 18, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc),
        "0cf10000-0000-4000-8000-000000000002", "Загальний аналіз крові, тенант Б", "LAB-HEMATOLOGY-B",
        "0cf20000-0000-4000-8000-000000000002", "Пакет при госпіталізації, тенант Б", "Обстеження при надходженні, тенант Б",
        "[{\"serviceCode\":\"LAB-CBC-01\",\"indicators\":[\"WBC\",\"PLT\"]}]",
        "0cf30000-0000-4000-8000-000000000002", "0cf50000-0000-4000-8000-000000000002", "0cf60000-0000-4000-8000-000000000002",
        "[{\"analyzerId\":\"0cf80000-0000-4000-8000-000000000002\",\"priority\":2,\"available\":true}]",
        "0cf70000-0000-4000-8000-000000000002", "0cf80000-0000-4000-8000-000000000002", "Прилад на обслуговуванні, тенант Б",
        "0cf40000-0000-4000-8000-000000000002", "0cf60000-0000-4000-8000-000000000002", "0cf90000-0000-4000-8000-000000000002",
        "{\"event\":\"RESULT_READY\",\"tenant\":\"Б\"}", "Перша спроба: HTTP 503, тенант Б", "mis-delivery-worker-b");

    private async Task WriteRowsAsync(string tenantId, MisRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.Interventions.Add(new LabEhealthIntervention
            {
                Id = rows.InterventionId, Code = "LAB-CBC-01", CodeSystem = "eHealth/ICPC2/process", Name = rows.InterventionName, Category = "laboratory_procedure",
                ServiceGroup = rows.ServiceGroup, IsActive = true, SourceVersion = "2026.11", SyncedOn = new DateTime(2026, 11, 18, 3, 0, 0, DateTimeKind.Utc),
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.ServicePackages.Add(new LabServicePackage
            {
                Id = rows.PackageId, Code = "PKG-ADMISSION", Name = rows.PackageName, Context = "INPATIENT", Purpose = rows.PackagePurpose, IsCito = true,
                ItemsJson = rows.PackageItemsJson, SourceVersion = "2026.11", SyncedOn = new DateTime(2026, 11, 18, 3, 5, 0, DateTimeKind.Utc), IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.RoutingLog.Add(new LabRoutingLog
            {
                Id = rows.RoutingId, OrderTestId = rows.RoutingOrderTestId, OrderId = rows.RoutingOrderId, TestCode = "WBC", Event = "REROUTE",
                CandidatesJson = rows.RoutingCandidatesJson, FromAnalyzerId = rows.RoutingFromAnalyzerId, AnalyzerId = rows.RoutingAnalyzerId, Rule = "PRIORITY_THEN_LOAD",
                RoutedBy = "MANUAL", Reason = rows.RoutingReason, ActorId = rows.EmployeeId, At = new DateTime(2026, 11, 18, 9, 20, 0, DateTimeKind.Utc),
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.MisEvents.Add(new LabMisEventLog
            {
                Id = rows.EventId, OrderId = rows.EventOrderId, MisReferralId = rows.EventMisReferralId, Event = "RESULT_READY", Payload = rows.EventPayload,
                Status = "DELIVERED", Attempts = 2, LastError = rows.EventLastError, At = new DateTime(2026, 11, 18, 9, 30, 0, DateTimeKind.Utc),
                NextAttemptAt = new DateTime(2026, 11, 18, 9, 31, 0, DateTimeKind.Utc), DeliveredAt = new DateTime(2026, 11, 18, 9, 31, 30, DateTimeKind.Utc), HttpStatus = 200,
                LockedBy = rows.EventLockedBy, LockedUntil = new DateTime(2026, 11, 18, 9, 32, 0, DateTimeKind.Utc), UpdatedAt = new DateTime(2026, 11, 18, 9, 31, 30, DateTimeKind.Utc),
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            await db.SaveChangesAsync();
        });
    }

    private static List<string> Lines(params (string Table, IEnumerable<string> Values)[] tables) =>
        tables.Select(t => t.Table + ": " + string.Join(" | ", t.Values.OrderBy(v => v, StringComparer.Ordinal))).ToList();

    private static List<string> Expected(MisRows rows) => Lines(
        ("lab_ehealth_intervention", new[] { rows.InterventionName }),
        ("lab_service_package", new[] { rows.PackageName }),
        ("lab_routing_log", new[] { rows.RoutingReason }),
        ("lab_mis_event_log", new[] { rows.EventLastError }));

    private async Task<List<string>> ReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_ehealth_intervention", await db.Interventions.AsNoTracking().Select(x => x.Name).ToListAsync()),
            ("lab_service_package", await db.ServicePackages.AsNoTracking().Select(x => x.Name).ToListAsync()),
            ("lab_routing_log", await db.RoutingLog.AsNoTracking().Select(x => x.Reason!).ToListAsync()),
            ("lab_mis_event_log", await db.MisEvents.AsNoTracking().Select(x => x.LastError!).ToListAsync())));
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
        ("lab_ehealth_intervention", await InTenantAsync(connection, tenantId, "SELECT name FROM lab_ehealth_intervention")),
        ("lab_service_package", await InTenantAsync(connection, tenantId, "SELECT name FROM lab_service_package")),
        ("lab_routing_log", await InTenantAsync(connection, tenantId, "SELECT reason FROM lab_routing_log")),
        ("lab_mis_event_log", await InTenantAsync(connection, tenantId, "SELECT last_error FROM lab_mis_event_log")));

    [Fact]
    public async Task Mis_integration_rows_written_in_one_tenant_are_not_visible_in_the_other()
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

    private sealed record HeldApiRows(string OrderId, string OrderTestId, string TestId, string ProfileId, string AnalyzerId, string ParameterMapId, string SettingsId, int BiomaterialId);

    private sealed record HeldMisRows(string Label, string EmployeeId, DateTime CreatedOn, DateTime ModifiedOn,
        string InterventionId, string MapId, string MapNote, string MapTestId, int MapTestOrder, string ServiceId, string ServiceNote,
        string ItemId, string ItemComment, string IndicatorId, string IndicatorSelectedBy, string MisReferralNumber, string RoutingStatus,
        string AnalyzerLocation, int MapPriority, string SyncCron, string MisReferralId, string MisHospitalizationId, string ServiceRequestId, string Ward);

    private static readonly TestTenantValues HeldTenantFirst = new(
        "0a740000-0000-4000-8000-000000000001", "Лабораторія маршрутизації А", "0d740000-0000-4000-8000-000000000001", "м. Київ, вул. Маршрутна, 1", "+380441000181",
        "0e740000-0000-4000-8000-000000000001", "test-user-held-mis-tenant-a", "0f740000-0000-4000-8000-000000000001", "Маршрутна", "Лариса", "Юріївна",
        new DateTime(1986, 10, 8, 0, 0, 0, DateTimeKind.Utc), "F", "3100000181", "+380501000181", "held-mis-a@example.com", "м. Київ", "Координаторка МІС тенанта А",
        new DateTime(2022, 2, 14, 0, 0, 0, DateTimeKind.Utc), "Координатор МІС", "CERT-HT81-A-0001", new Guid("0c740000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues HeldTenantSecond = new(
        "0a740000-0000-4000-8000-000000000002", "Лабораторія маршрутизації Б", "0d740000-0000-4000-8000-000000000002", "м. Львів, вул. Маршрутна, 2", "+380322000182",
        "0e740000-0000-4000-8000-000000000002", "test-user-held-mis-tenant-b", "0f740000-0000-4000-8000-000000000002", "Маршрутний", "Степан", "Олегович",
        new DateTime(1981, 3, 19, 0, 0, 0, DateTimeKind.Utc), "M", "3100000182", "+380501000182", "held-mis-b@example.com", "м. Львів", "Координатор МІС тенанта Б",
        new DateTime(2020, 12, 7, 0, 0, 0, DateTimeKind.Utc), "Координатор МІС", "CERT-HT81-B-0002", new Guid("0c740000-0000-4000-8000-000000000002"));

    private static readonly HeldMisRows HeldRowsFirst = new("тенант А", "0e740000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 19, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc),
        "0b740100-0000-4000-8000-000000000001", "0b740200-0000-4000-8000-000000000001", "Відповідність перевірено, тенант А", "0b740300-0000-4000-8000-000000000001", 1,
        "0b740400-0000-4000-8000-000000000001", "Основний прилад послуги, тенант А", "0b740500-0000-4000-8000-000000000001", "Узяти натще, тенант А",
        "0b740600-0000-4000-8000-000000000001", "DOCTOR", "HT81-MIS-REF-A-0001", "QUEUED", "Кабінет 101, тенант А", 1, "0 4 * * *",
        "0b740700-0000-4000-8000-000000000001", "0b740800-0000-4000-8000-000000000001", "HT81-SR-A-0001", "W1");

    private static readonly HeldMisRows HeldRowsSecond = new("тенант Б", "0e740000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 19, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc),
        "0b740100-0000-4000-8000-000000000002", "0b740200-0000-4000-8000-000000000002", "Відповідність перевірено, тенант Б", "0b740300-0000-4000-8000-000000000002", 2,
        "0b740400-0000-4000-8000-000000000002", "Основний прилад послуги, тенант Б", "0b740500-0000-4000-8000-000000000002", "Узяти натще, тенант Б",
        "0b740600-0000-4000-8000-000000000002", "LAB", "HT81-MIS-REF-B-0002", "ROUTED", "Кабінет 202, тенант Б", 2, "0 5 * * *",
        "0b740700-0000-4000-8000-000000000002", "0b740800-0000-4000-8000-000000000002", "HT81-SR-B-0002", "W2");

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
        var biomaterial = await HeldSharedDictionaryRowAsync(c, "biomaterials", "HT81-BM", new { code = "HT81-BM", name = "Кров венозна, " + label, stabilityHours = 24 });
        var tube = await HeldSharedDictionaryRowAsync(c, "tube-types", "HT81-TUBE", new { code = "HT81-TUBE", name = "Пробірка ЕДТА, " + label, colorCode = "#6A2C91", volumeMl = 3.0 });
        await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/dictionaries/tests", new { code = "HT81WBC", name = "Лейкоцити, " + label, unit = "10^9/л", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "HEMATOLOGY", price = 120.0 }));
        var profile = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/dictionaries/profiles", new { code = "HT81-CBC", name = "Загальний аналіз крові, " + label, category = "Гематологія", price = 300.0, items = new[] { new { testCode = "HT81WBC" } } }));
        var patient = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/patients", new { lastName = "Маршрутна", firstName = "Дарина, " + label, birthDate = "1993-06-09", gender = "F" }));
        var order = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = patient["id"]!.GetValue<string>(), testIds = new[] { "HT81WBC" } }));
        var analyzerType = await HeldSharedDictionaryRowAsync(c, "analyzer-types", "HT81-AT", new { code = "HT81-AT", name = "Гематологічний аналізатор, " + label, category = "HEMATOLOGY", exchType = "ASTM" });
        var analyzer = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/analyzers", new
        {
            code = "HT81-AN", name = "Гематологічний аналізатор, " + label, analyzerTypeId = analyzerType["id"]!.GetValue<int>(), connectionMode = "TCP", tcpHost = "127.0.0.1", tcpPort = 5181,
            parameterMap = new[] { new { analyzerCode = "WBC", testCode = "HT81WBC", factor = 1.0, offset = 0.0 } }
        }));
        var settings = await HeldJson(await c.PutAsJsonAsync("/api/v1/lab/settings/lab", new { name = "Лабораторія маршрутизації, " + label, directorName = "Завідувачка, " + label }));
        return new HeldApiRows(order["id"]!.GetValue<string>(), order["tests"]![0]!["id"]!.GetValue<string>(), order["tests"]![0]!["testId"]!.GetValue<string>(), profile["id"]!.GetValue<string>(),
            analyzer["id"]!.GetValue<string>(), analyzer["parameterMap"]![0]!["id"]!.GetValue<string>(), settings["id"]!.GetValue<string>(), biomaterial["id"]!.GetValue<int>());
    }

    private async Task WriteHeldRowsAsync(string tenantId, HeldApiRows api, HeldMisRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.Interventions.Add(new LabEhealthIntervention
            {
                Id = rows.InterventionId, Code = "HT81-INT", CodeSystem = "eHealth/ICPC2/process", Name = "Загальний аналіз крові, " + rows.Label, Category = "laboratory_procedure",
                ServiceGroup = "HT81-HEMATOLOGY", IsActive = true, SourceVersion = "2026.11", SyncedOn = new DateTime(2026, 11, 19, 4, 0, 0, DateTimeKind.Utc),
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.InterventionMaps.Add(new LabInterventionMap
            {
                Id = rows.MapId, InterventionId = rows.InterventionId, ProfileId = api.ProfileId, IndicatorSelectionMode = "FIXED", MinSelected = 1, Readiness = "READY", IsPathology = false, IsActive = true,
                Note = rows.MapNote,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.InterventionMapTests.Add(new LabInterventionMapTest
            {
                Id = rows.MapTestId, MapId = rows.MapId, TestId = api.TestId, IsDefault = true, IsRequired = true, DisplayOrder = rows.MapTestOrder,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.AnalyzerServices.Add(new LabAnalyzerService
            {
                Id = rows.ServiceId, AnalyzerId = api.AnalyzerId, ProfileId = api.ProfileId, IsEnabled = true, Priority = rows.MapPriority, AvgTatMinutes = 45, BiomaterialTypeId = api.BiomaterialId, Note = rows.ServiceNote,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.OrderItems.Add(new LabOrderItem
            {
                Id = rows.ItemId, OrderId = api.OrderId, InterventionId = rows.InterventionId, InterventionCode = "HT81-INT", InterventionName = "Загальний аналіз крові, " + rows.Label,
                ProfileId = api.ProfileId, SelectionSource = "REFERRING_DOCTOR", SelectionMode = "FIXED", Status = "ACTIVE", EhealthServiceRequestId = rows.ServiceRequestId,
                PackageItemNo = rows.MapTestOrder, IsCito = true, Comment = rows.ItemComment, DisplayOrder = rows.MapTestOrder,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.OrderItemIndicators.Add(new LabOrderItemIndicator
            {
                Id = rows.IndicatorId, ItemId = rows.ItemId, TestId = api.TestId, TestCode = "HT81WBC", IsRequired = true, IsSelected = true, IsAutoAdded = false, SelectedBy = rows.IndicatorSelectedBy,
                SelectedOn = new DateTime(2026, 11, 19, 9, 5, 0, DateTimeKind.Utc), OrderTestId = api.OrderTestId,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            var order = await db.Orders.FirstAsync(x => x.Id == api.OrderId);
            order.ReferralContext = "INPATIENT"; order.MisReferralId = rows.MisReferralId; order.MisReferralNumber = rows.MisReferralNumber;
            order.MisHospitalizationId = rows.MisHospitalizationId; order.RequestingDepartmentName = "Терапевтичне відділення, " + rows.Label;
            order.Ward = rows.Ward; order.Room = "R12"; order.Bed = "B3"; order.PlannedCollectionAt = new DateTime(2026, 11, 20, 7, 0, 0, DateTimeKind.Utc);
            order.PackageCode = "HT81-PKG"; order.PackageName = "Пакет при госпіталізації, " + rows.Label; order.PackageChangedByDoctor = true; order.DistributionStatus = "DONE";
            order.DistributedById = rows.EmployeeId; order.DistributedAt = new DateTime(2026, 11, 19, 9, 15, 0, DateTimeKind.Utc);
            var orderTest = await db.OrderTests.FirstAsync(x => x.Id == api.OrderTestId);
            orderTest.OrderItemId = rows.ItemId; orderTest.RoutingStatus = rows.RoutingStatus; orderTest.RoutedBy = "AUTO"; orderTest.EnqueuedOn = new DateTime(2026, 11, 19, 9, 16, 0, DateTimeKind.Utc);
            orderTest.DistributedById = rows.EmployeeId; orderTest.DistributedAt = new DateTime(2026, 11, 19, 9, 15, 0, DateTimeKind.Utc);
            var analyzer = await db.Analyzers.FirstAsync(x => x.Id == api.AnalyzerId);
            analyzer.Kind = "ANALYZER"; analyzer.ServiceStatus = "MAINTENANCE"; analyzer.Location = rows.AnalyzerLocation; analyzer.AvgTatMinutes = 42;
            analyzer.OfflineSince = new DateTime(2026, 11, 19, 8, 0, 0, DateTimeKind.Utc);
            var map = await db.AnalyzerParameters.FirstAsync(x => x.Id == api.ParameterMapId);
            map.IsEnabled = true; map.Priority = rows.MapPriority;
            var settings = await db.Settings.FirstAsync(x => x.Id == api.SettingsId);
            settings.RoutingStrategy = "LEAST_LOADED"; settings.RerouteOnOfflineMinutes = 21; settings.AutoRerouteOffline = true; settings.RequireDistributionConfirmation = false;
            settings.DistributionTargetMinutes = 11; settings.InterventionCategories = "laboratory_procedure,diagnostic_procedure"; settings.InterventionSyncCron = rows.SyncCron;
            await db.SaveChangesAsync();
        });
    }

    private static List<string> HeldExpected(HeldMisRows rows) => Lines(
        ("lab_intervention_map", new[] { rows.MapNote }),
        ("lab_intervention_map_test", new[] { rows.MapTestOrder.ToString() }),
        ("lab_analyzer_service", new[] { rows.ServiceNote }),
        ("lab_order_item", new[] { rows.ItemComment }),
        ("lab_order_item_indicator", new[] { rows.IndicatorSelectedBy }),
        ("lab_order", new[] { rows.MisReferralNumber }),
        ("lab_order_test", new[] { rows.RoutingStatus }),
        ("lab_analyzer", new[] { rows.AnalyzerLocation }),
        ("lab_analyzer_parameter_map", new[] { rows.MapPriority.ToString() }),
        ("lab_settings", new[] { rows.SyncCron }));

    private async Task<List<string>> HeldReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_intervention_map", await db.InterventionMaps.AsNoTracking().Select(x => x.Note!).ToListAsync()),
            ("lab_intervention_map_test", (await db.InterventionMapTests.AsNoTracking().Select(x => x.DisplayOrder).ToListAsync()).Select(v => v.ToString())),
            ("lab_analyzer_service", await db.AnalyzerServices.AsNoTracking().Select(x => x.Note!).ToListAsync()),
            ("lab_order_item", await db.OrderItems.AsNoTracking().Select(x => x.Comment!).ToListAsync()),
            ("lab_order_item_indicator", await db.OrderItemIndicators.AsNoTracking().Select(x => x.SelectedBy!).ToListAsync()),
            ("lab_order", await db.Orders.AsNoTracking().Select(x => x.MisReferralNumber!).ToListAsync()),
            ("lab_order_test", await db.OrderTests.AsNoTracking().Select(x => x.RoutingStatus!).ToListAsync()),
            ("lab_analyzer", await db.Analyzers.AsNoTracking().Select(x => x.Location!).ToListAsync()),
            ("lab_analyzer_parameter_map", (await db.AnalyzerParameters.AsNoTracking().Select(x => x.Priority).ToListAsync()).Select(v => v!.Value.ToString())),
            ("lab_settings", await db.Settings.AsNoTracking().Select(x => x.InterventionSyncCron).ToListAsync())));
    }

    private static async Task<List<string>> HeldReadThroughRowLevelSecurityAsync(NpgsqlConnection connection, string tenantId) => Lines(
        ("lab_intervention_map", await InTenantAsync(connection, tenantId, "SELECT note FROM lab_intervention_map")),
        ("lab_intervention_map_test", await InTenantAsync(connection, tenantId, "SELECT display_order FROM lab_intervention_map_test")),
        ("lab_analyzer_service", await InTenantAsync(connection, tenantId, "SELECT note FROM lab_analyzer_service")),
        ("lab_order_item", await InTenantAsync(connection, tenantId, "SELECT comment FROM lab_order_item")),
        ("lab_order_item_indicator", await InTenantAsync(connection, tenantId, "SELECT selected_by FROM lab_order_item_indicator")),
        ("lab_order", await InTenantAsync(connection, tenantId, "SELECT mis_referral_number FROM lab_order")),
        ("lab_order_test", await InTenantAsync(connection, tenantId, "SELECT routing_status FROM lab_order_test")),
        ("lab_analyzer", await InTenantAsync(connection, tenantId, "SELECT location FROM lab_analyzer")),
        ("lab_analyzer_parameter_map", await InTenantAsync(connection, tenantId, "SELECT priority FROM lab_analyzer_parameter_map")),
        ("lab_settings", await InTenantAsync(connection, tenantId, "SELECT intervention_sync_cron FROM lab_settings")));

    [Fact]
    public async Task Mis_mapping_order_item_and_routing_columns_written_in_one_tenant_are_not_visible_in_the_other()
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
