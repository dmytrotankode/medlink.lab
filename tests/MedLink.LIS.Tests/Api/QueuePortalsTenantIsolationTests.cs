using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class QueuePortalsTenantIsolationTests
{
    private readonly LisApiFactory _f;
    public QueuePortalsTenantIsolationTests(LisApiFactory f) => _f = f;

    private const string SharedServiceCode = "QP";
    private const string SharedRoomCode = "QP-ROOM-1";

    private sealed record QueuePortalRows(string EmployeeId, DateTime CreatedOn, DateTime ModifiedOn,
        string ServiceId, string ServiceName,
        string RoomId, string RoomName,
        string AccessId, string SubjectName, string IssuedTo, string KeyHash, string KeyHint);

    private static readonly TestTenantValues TenantFirst = new(
        "0a3f0000-0000-4000-8000-000000000001", "Лабораторія черги А", "0d3f0000-0000-4000-8000-000000000001", "м. Київ, вул. Чергова, 1", "+380441000081",
        "0e3f0000-0000-4000-8000-000000000001", "test-user-queue-portals-tenant-a", "0f3f0000-0000-4000-8000-000000000001", "Чергова", "Ірина", "Петрівна",
        new DateTime(1989, 4, 12, 0, 0, 0, DateTimeKind.Utc), "F", "3100000081", "+380501000081", "queue-portals-a@example.com", "м. Київ", "Реєстраторка черги тенанта А",
        new DateTime(2023, 2, 6, 0, 0, 0, DateTimeKind.Utc), "Реєстратор", "CERT-QPT-A-0001", new Guid("0c3f0000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues TenantSecond = new(
        "0a3f0000-0000-4000-8000-000000000002", "Лабораторія черги Б", "0d3f0000-0000-4000-8000-000000000002", "м. Львів, вул. Чергова, 2", "+380322000082",
        "0e3f0000-0000-4000-8000-000000000002", "test-user-queue-portals-tenant-b", "0f3f0000-0000-4000-8000-000000000002", "Черговий", "Богдан", "Іванович",
        new DateTime(1985, 9, 3, 0, 0, 0, DateTimeKind.Utc), "M", "3100000082", "+380501000082", "queue-portals-b@example.com", "м. Львів", "Реєстратор черги тенанта Б",
        new DateTime(2022, 8, 15, 0, 0, 0, DateTimeKind.Utc), "Реєстратор", "CERT-QPT-B-0002", new Guid("0c3f0000-0000-4000-8000-000000000002"));

    private static readonly QueuePortalRows RowsFirst = new("0e3f0000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 19, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc),
        "0c3f1000-0000-4000-8000-000000000001", "Забір крові, тенант А",
        "0c3f2000-0000-4000-8000-000000000001", "Кабінет забору 1, тенант А",
        "0c3f3000-0000-4000-8000-000000000001", "Чергова Ірина Петрівна", "Контактна особа порталу, тенант А", "fake-key-hash-queue-portals-tenant-a", "QPA1");

    private static readonly QueuePortalRows RowsSecond = new("0e3f0000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 19, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc),
        "0c3f1000-0000-4000-8000-000000000002", "Забір крові, тенант Б",
        "0c3f2000-0000-4000-8000-000000000002", "Кабінет забору 1, тенант Б",
        "0c3f3000-0000-4000-8000-000000000002", "Черговий Богдан Іванович", "Контактна особа порталу, тенант Б", "fake-key-hash-queue-portals-tenant-b", "QPB1");

    private async Task WriteRowsAsync(string tenantId, QueuePortalRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.QueueServices.Add(new LabQueueService
            {
                Id = rows.ServiceId, Code = SharedServiceCode, Name = rows.ServiceName, Kind = "BLOOD", SlaMinutes = 20, SortOrder = 1, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.QueueRooms.Add(new LabQueueRoom
            {
                Id = rows.RoomId, Code = SharedRoomCode, Name = rows.RoomName, ServiceCodes = SharedServiceCode, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PartnerAccesses.Add(new LabPartnerAccess
            {
                Id = rows.AccessId, Kind = "DOCTOR", SubjectId = rows.EmployeeId, SubjectName = rows.SubjectName, IssuedTo = rows.IssuedTo,
                KeyHash = rows.KeyHash, KeyHint = rows.KeyHint, ExpiresAt = new DateTime(2027, 11, 19, 0, 0, 0, DateTimeKind.Utc),
                RevokedAt = new DateTime(2026, 11, 19, 15, 0, 0, DateTimeKind.Utc), RevokedById = rows.EmployeeId,
                LastUsedAt = new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc), IssuedById = rows.EmployeeId,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            await db.SaveChangesAsync();
        });
    }

    private static List<string> Lines(params (string Table, IEnumerable<string> Values)[] tables) =>
        tables.Select(t => t.Table + ": " + string.Join(" | ", t.Values.OrderBy(v => v, StringComparer.Ordinal))).ToList();

    private static List<string> Expected(QueuePortalRows rows) => Lines(
        ("lab_queue_service", new[] { rows.ServiceName + " / " + SharedServiceCode }),
        ("lab_queue_room", new[] { rows.RoomName + " / " + SharedRoomCode }),
        ("lab_partner_access", new[] { rows.SubjectName + " / " + rows.KeyHint }));

    private async Task<List<string>> ReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_queue_service", await db.QueueServices.AsNoTracking().Select(x => x.Name + " / " + x.Code).ToListAsync()),
            ("lab_queue_room", await db.QueueRooms.AsNoTracking().Select(x => x.Name + " / " + x.Code).ToListAsync()),
            ("lab_partner_access", await db.PartnerAccesses.AsNoTracking().Select(x => x.SubjectName + " / " + x.KeyHint).ToListAsync())));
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
        ("lab_queue_service", await InTenantAsync(connection, tenantId, "SELECT name || ' / ' || code FROM lab_queue_service")),
        ("lab_queue_room", await InTenantAsync(connection, tenantId, "SELECT name || ' / ' || code FROM lab_queue_room")),
        ("lab_partner_access", await InTenantAsync(connection, tenantId, "SELECT subject_name || ' / ' || key_hint FROM lab_partner_access")));

    [Fact]
    public async Task Queue_and_partner_access_rows_written_in_one_tenant_are_not_visible_in_the_other()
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

    private sealed record HeldApiRows(string PatientId, string OrderId);

    private sealed record HeldQueueRows(string Label, string EmployeeId, DateTime CreatedOn, DateTime ModifiedOn,
        string ServiceId, string RoomId, string RoomName, string TicketId, string TicketNumber, string CheckInCode, string AccessCode, string TicketNote);

    private static readonly TestTenantValues HeldTenantFirst = new(
        "0a770000-0000-4000-8000-000000000001", "Лабораторія талонів А", "0d770000-0000-4000-8000-000000000001", "м. Київ, вул. Талонна, 1", "+380441000111",
        "0e770000-0000-4000-8000-000000000001", "test-user-held-queue-tenant-a", "0f770000-0000-4000-8000-000000000001", "Талонна", "Христина", "Василівна",
        new DateTime(1992, 3, 3, 0, 0, 0, DateTimeKind.Utc), "F", "3100000111", "+380501000111", "held-queue-a@example.com", "м. Київ", "Реєстраторка черги тенанта А",
        new DateTime(2023, 5, 15, 0, 0, 0, DateTimeKind.Utc), "Реєстратор", "CERT-HT111-A-0001", new Guid("0c770000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues HeldTenantSecond = new(
        "0a770000-0000-4000-8000-000000000002", "Лабораторія талонів Б", "0d770000-0000-4000-8000-000000000002", "м. Львів, вул. Талонна, 2", "+380322000112",
        "0e770000-0000-4000-8000-000000000002", "test-user-held-queue-tenant-b", "0f770000-0000-4000-8000-000000000002", "Талонний", "Остап", "Іванович",
        new DateTime(1986, 12, 24, 0, 0, 0, DateTimeKind.Utc), "M", "3100000112", "+380501000112", "held-queue-b@example.com", "м. Львів", "Реєстратор черги тенанта Б",
        new DateTime(2022, 10, 3, 0, 0, 0, DateTimeKind.Utc), "Реєстратор", "CERT-HT111-B-0002", new Guid("0c770000-0000-4000-8000-000000000002"));

    private static readonly HeldQueueRows HeldRowsFirst = new("тенант А", "0e770000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 19, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc),
        "0b770100-0000-4000-8000-000000000001", "0b770200-0000-4000-8000-000000000001", "Кабінет забору 3, тенант А",
        "0b770300-0000-4000-8000-000000000001", "QT-001", "HT111A01", "HT111-ACCESS-A-0001", "Пацієнт із дитиною, тенант А");

    private static readonly HeldQueueRows HeldRowsSecond = new("тенант Б", "0e770000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 19, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc),
        "0b770100-0000-4000-8000-000000000002", "0b770200-0000-4000-8000-000000000002", "Кабінет забору 3, тенант Б",
        "0b770300-0000-4000-8000-000000000002", "QT-001", "HT111B02", "HT111-ACCESS-B-0002", "Пацієнт із дитиною, тенант Б");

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
        var biomaterial = await HeldSharedDictionaryRowAsync(c, "biomaterials", "HT111-BM", new { code = "HT111-BM", name = "Кров венозна, " + label, stabilityHours = 24 });
        var tube = await HeldSharedDictionaryRowAsync(c, "tube-types", "HT111-TUBE", new { code = "HT111-TUBE", name = "Пробірка ЕДТА, " + label, colorCode = "#8E44AD", volumeMl = 3.0 });
        await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/dictionaries/tests", new { code = "HT111HGB", name = "Гемоглобін, " + label, unit = "г/л", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "HEMATOLOGY", price = 90.0 }));
        var patient = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/patients", new { lastName = "Талонна", firstName = "Марта, " + label, birthDate = "2015-09-01", gender = "F" }));
        var order = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = patient["id"]!.GetValue<string>(), testIds = new[] { "HT111HGB" } }));
        return new HeldApiRows(patient["id"]!.GetValue<string>(), order["id"]!.GetValue<string>());
    }

    private async Task WriteHeldRowsAsync(string tenantId, HeldApiRows api, HeldQueueRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.QueueServices.Add(new LabQueueService
            {
                Id = rows.ServiceId, Code = "QT", Name = "Забір крові, " + rows.Label, Kind = "BLOOD", SlaMinutes = 15, SortOrder = 1, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.QueueRooms.Add(new LabQueueRoom
            {
                Id = rows.RoomId, Code = "QT-ROOM-3", Name = rows.RoomName, ServiceCodes = "QT", IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.QueueTickets.Add(new LabQueueTicket
            {
                Id = rows.TicketId, ServiceId = rows.ServiceId, ServiceCode = "QT", QueueDay = "2026-11-19", Seq = 1, Number = rows.TicketNumber, Priority = "CHILD", Status = "DONE", Source = "DESK",
                IssuedAt = new DateTime(2026, 11, 19, 8, 0, 0, DateTimeKind.Utc), AppointmentAt = new DateTime(2026, 11, 19, 8, 15, 0, DateTimeKind.Utc), CheckInCode = rows.CheckInCode,
                WaitingSince = new DateTime(2026, 11, 19, 8, 5, 0, DateTimeKind.Utc), CalledAt = new DateTime(2026, 11, 19, 8, 20, 0, DateTimeKind.Utc), CallCount = 2,
                RoomId = rows.RoomId, RoomName = rows.RoomName, ServingAt = new DateTime(2026, 11, 19, 8, 22, 0, DateTimeKind.Utc), DoneAt = new DateTime(2026, 11, 19, 8, 30, 0, DateTimeKind.Utc),
                NoShowAt = new DateTime(2026, 11, 19, 8, 21, 0, DateTimeKind.Utc), OrderId = api.OrderId, PatientId = api.PatientId, IssuedById = rows.EmployeeId, CalledById = rows.EmployeeId,
                AccessCode = rows.AccessCode, Note = rows.TicketNote,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            await db.SaveChangesAsync();
        });
    }

    private static List<string> HeldExpected(HeldQueueRows rows) => Lines(("lab_queue_ticket", new[] { rows.TicketNote + " / " + rows.AccessCode }));

    private async Task<List<string>> HeldReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_queue_ticket", await db.QueueTickets.AsNoTracking().Select(x => x.Note! + " / " + x.AccessCode).ToListAsync())));
    }

    private static async Task<List<string>> HeldReadThroughRowLevelSecurityAsync(NpgsqlConnection connection, string tenantId) => Lines(
        ("lab_queue_ticket", await InTenantAsync(connection, tenantId, "SELECT note || ' / ' || access_code FROM lab_queue_ticket")));

    [Fact]
    public async Task Queue_ticket_rows_written_in_one_tenant_are_not_visible_in_the_other()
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
