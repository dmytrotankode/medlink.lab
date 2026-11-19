using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class PreanalyticsLogisticsTenantIsolationTests
{
    private readonly LisApiFactory _f;
    public PreanalyticsLogisticsTenantIsolationTests(LisApiFactory f) => _f = f;

    private sealed record LogisticsRows(string AuthorId, DateTime CreatedOn, DateTime ModifiedOn, string DivisionId,
        string RouteId, string RouteName, string CourierName, string CourierPhone, int MaxTransitMinutes,
        string RoutePointId, int PlannedOffsetMinutes,
        string ContainerTypeId, string ContainerTypeName, int Capacity, double TempMinC, double TempMaxC);

    private static readonly TestTenantValues TenantFirst = new(
        "0aa00000-0000-4000-8000-000000000001", "Лабораторія логістики А", "0da00000-0000-4000-8000-000000000001", "м. Київ, вул. Логістична, 1", "+380441000021",
        "0ea00000-0000-4000-8000-000000000001", "test-user-logistics-tenant-a", "0fa00000-0000-4000-8000-000000000001", "Логістична", "Ірина", "Василівна",
        new DateTime(1986, 4, 9, 0, 0, 0, DateTimeKind.Utc), "F", "3100000021", "+380501000021", "logistics-a@example.com", "м. Київ", "Співробітниця логістики тенанта А",
        new DateTime(2021, 3, 1, 0, 0, 0, DateTimeKind.Utc), "Координатор логістики", "CERT-LOG-A-0001", new Guid("0ca00000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues TenantSecond = new(
        "0aa00000-0000-4000-8000-000000000002", "Лабораторія логістики Б", "0da00000-0000-4000-8000-000000000002", "м. Львів, вул. Логістична, 2", "+380322000022",
        "0ea00000-0000-4000-8000-000000000002", "test-user-logistics-tenant-b", "0fa00000-0000-4000-8000-000000000002", "Логістичний", "Андрій", "Петрович",
        new DateTime(1982, 8, 16, 0, 0, 0, DateTimeKind.Utc), "M", "3100000022", "+380501000022", "logistics-b@example.com", "м. Львів", "Співробітник логістики тенанта Б",
        new DateTime(2020, 7, 20, 0, 0, 0, DateTimeKind.Utc), "Координатор логістики", "CERT-LOG-B-0002", new Guid("0ca00000-0000-4000-8000-000000000002"));

    private static readonly LogisticsRows RowsFirst = new("0ea00000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 18, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 18, 10, 0, 0, DateTimeKind.Utc), "0da00000-0000-4000-8000-000000000001",
        "0cb10000-0000-4000-8000-000000000001", "Північний маршрут, тенант А", "Ткаченко Олег", "+380671000021", 180,
        "0cb20000-0000-4000-8000-000000000001", 45,
        "0cb30000-0000-4000-8000-000000000001", "Термобокс на 12 місць, тенант А", 12, 2.0, 8.0);

    private static readonly LogisticsRows RowsSecond = new("0ea00000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 18, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc), "0da00000-0000-4000-8000-000000000002",
        "0cb10000-0000-4000-8000-000000000002", "Північний маршрут, тенант Б", "Коваль Марія", "+380671000022", 210,
        "0cb20000-0000-4000-8000-000000000002", 60,
        "0cb30000-0000-4000-8000-000000000002", "Термобокс на 12 місць, тенант Б", 12, 4.0, 6.0);

    private async Task WriteRowsAsync(string tenantId, LogisticsRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.CourierRoutes.Add(new LabCourierRoute
            {
                Id = rows.RouteId, Code = "ROUTE-NORTH", Name = rows.RouteName, CourierName = rows.CourierName, CourierPhone = rows.CourierPhone,
                MaxTransitMinutes = rows.MaxTransitMinutes, IsActive = true, RecordState = RecordStates.Active,
                CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId
            });
            db.CourierRoutePoints.Add(new LabCourierRoutePoint
            {
                Id = rows.RoutePointId, RouteId = rows.RouteId, DepartmentId = rows.DivisionId, Seq = 1, PlannedOffsetMinutes = rows.PlannedOffsetMinutes,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId
            });
            db.ContainerTypes.Add(new LabTransportContainerType
            {
                Id = rows.ContainerTypeId, Code = "THERMOBOX-12", Name = rows.ContainerTypeName, Capacity = rows.Capacity, TempMinC = rows.TempMinC, TempMaxC = rows.TempMaxC,
                IsReusable = true, IsActive = true, RecordState = RecordStates.Active,
                CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId
            });
            await db.SaveChangesAsync();
        });
    }

    private static List<string> Lines(params (string Table, IEnumerable<string> Values)[] tables) =>
        tables.Select(t => t.Table + ": " + string.Join(" | ", t.Values.OrderBy(v => v, StringComparer.Ordinal))).ToList();

    private static List<string> Expected(LogisticsRows rows) => Lines(
        ("lab_courier_route", new[] { rows.RouteName }),
        ("lab_courier_route_point", new[] { rows.DivisionId }),
        ("lab_transport_container_type", new[] { rows.ContainerTypeName }));

    private async Task<List<string>> ReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_courier_route", await db.CourierRoutes.AsNoTracking().Select(x => x.Name).ToListAsync()),
            ("lab_courier_route_point", await db.CourierRoutePoints.AsNoTracking().Select(x => x.DepartmentId).ToListAsync()),
            ("lab_transport_container_type", await db.ContainerTypes.AsNoTracking().Select(x => x.Name).ToListAsync())));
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
        ("lab_courier_route", await InTenantAsync(connection, tenantId, "SELECT name FROM lab_courier_route")),
        ("lab_courier_route_point", await InTenantAsync(connection, tenantId, "SELECT department_id FROM lab_courier_route_point")),
        ("lab_transport_container_type", await InTenantAsync(connection, tenantId, "SELECT name FROM lab_transport_container_type")));

    [Fact]
    public async Task Logistics_rows_written_in_one_tenant_are_not_visible_in_the_other()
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

    private sealed record HeldApiRows(string SampleId, string Barcode, string ManifestId, string SettingsId);

    private sealed record HeldLogisticsRows(string Label, string EmployeeId, string DivisionId, DateTime CreatedOn, DateTime ModifiedOn,
        string RouteId, string ContainerTypeId, string CheckpointId, string CheckpointNote, string ContainerId, string ContainerBarcode, string ContainerNotes,
        string ItemId, int ItemPosition, string EventId, string EventDetails, string ExternalBarcode, int CourierMaxTransitMinutes);

    private static readonly TestTenantValues HeldTenantFirst = new(
        "0a720000-0000-4000-8000-000000000001", "Лабораторія преаналітики А", "0d720000-0000-4000-8000-000000000001", "м. Київ, вул. Кур'єрська, 1", "+380441000161",
        "0e720000-0000-4000-8000-000000000001", "test-user-held-logistics-tenant-a", "0f720000-0000-4000-8000-000000000001", "Кур'єрська", "Наталія", "Андріївна",
        new DateTime(1988, 9, 4, 0, 0, 0, DateTimeKind.Utc), "F", "3100000161", "+380501000161", "held-logistics-a@example.com", "м. Київ", "Координаторка доставки тенанта А",
        new DateTime(2022, 4, 11, 0, 0, 0, DateTimeKind.Utc), "Координатор доставки", "CERT-HT61-A-0001", new Guid("0c720000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues HeldTenantSecond = new(
        "0a720000-0000-4000-8000-000000000002", "Лабораторія преаналітики Б", "0d720000-0000-4000-8000-000000000002", "м. Львів, вул. Кур'єрська, 2", "+380322000162",
        "0e720000-0000-4000-8000-000000000002", "test-user-held-logistics-tenant-b", "0f720000-0000-4000-8000-000000000002", "Кур'єрський", "Роман", "Васильович",
        new DateTime(1983, 2, 27, 0, 0, 0, DateTimeKind.Utc), "M", "3100000162", "+380501000162", "held-logistics-b@example.com", "м. Львів", "Координатор доставки тенанта Б",
        new DateTime(2021, 10, 18, 0, 0, 0, DateTimeKind.Utc), "Координатор доставки", "CERT-HT61-B-0002", new Guid("0c720000-0000-4000-8000-000000000002"));

    private static readonly HeldLogisticsRows HeldRowsFirst = new("тенант А", "0e720000-0000-4000-8000-000000000001", "0d720000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 19, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc),
        "0b720100-0000-4000-8000-000000000001", "0b720200-0000-4000-8000-000000000001", "0b720300-0000-4000-8000-000000000001", "Зупинка на пункті забору, тенант А",
        "0b720400-0000-4000-8000-000000000001", "HT61C001", "Контейнер опломбовано, тенант А",
        "0b720500-0000-4000-8000-000000000001", 1, "0b720600-0000-4000-8000-000000000001", "Пломбу накладено, тенант А", "HT61-ROLL-A-0001", 150);

    private static readonly HeldLogisticsRows HeldRowsSecond = new("тенант Б", "0e720000-0000-4000-8000-000000000002", "0d720000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 19, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc),
        "0b720100-0000-4000-8000-000000000002", "0b720200-0000-4000-8000-000000000002", "0b720300-0000-4000-8000-000000000002", "Зупинка на пункті забору, тенант Б",
        "0b720400-0000-4000-8000-000000000002", "HT61C002", "Контейнер опломбовано, тенант Б",
        "0b720500-0000-4000-8000-000000000002", 2, "0b720600-0000-4000-8000-000000000002", "Пломбу накладено, тенант Б", "HT61-ROLL-B-0002", 195);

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

    private static async Task<HeldApiRows> HeldApiRowsAsync(HttpClient c, HeldLogisticsRows rows)
    {
        await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/payers", new { code = "PATIENT", name = "Пацієнт, " + rows.Label, kind = "PATIENT", isActive = true }));
        var biomaterial = await HeldSharedDictionaryRowAsync(c, "biomaterials", "HT61-BM", new { code = "HT61-BM", name = "Сироватка крові, " + rows.Label, stabilityHours = 24 });
        var tube = await HeldSharedDictionaryRowAsync(c, "tube-types", "HT61-TUBE", new { code = "HT61-TUBE", name = "Пробірка з гелем, " + rows.Label, colorCode = "#E8B400", volumeMl = 5.0 });
        await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/dictionaries/tests", new { code = "HT61CREA", name = "Креатинін, " + rows.Label, unit = "мкмоль/л", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM", price = 180.0 }));
        var patient = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/patients", new { lastName = "Доставна", firstName = "Олена, " + rows.Label, birthDate = "1979-08-21", gender = "F" }));
        var order = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = patient["id"]!.GetValue<string>(), testIds = new[] { "HT61CREA" } }));
        var barcode = order["samples"]![0]!["barcode"]!.GetValue<string>();
        await HeldJson(await c.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        var manifest = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/logistics/manifests", new
        {
            originDepartmentId = rows.DivisionId, destinationDepartmentId = rows.DivisionId, courierName = "Кур'єр, " + rows.Label, courierPhone = "+380671000161", temperatureDispatch = 5.0, barcodes = new[] { barcode }
        }));
        var settings = await HeldJson(await c.PutAsJsonAsync("/api/v1/lab/settings/lab", new { name = "Лабораторія преаналітики, " + rows.Label, directorName = "Завідувачка, " + rows.Label }));
        return new HeldApiRows(order["samples"]![0]!["id"]!.GetValue<string>(), barcode, manifest["id"]!.GetValue<string>(), settings["id"]!.GetValue<string>());
    }

    private async Task WriteHeldRowsAsync(string tenantId, HeldApiRows api, HeldLogisticsRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.CourierRoutes.Add(new LabCourierRoute
            {
                Id = rows.RouteId, Code = "HT61-ROUTE", Name = "Маршрут доставки, " + rows.Label, CourierName = "Кур'єр, " + rows.Label, CourierPhone = "+380671000162",
                MaxTransitMinutes = rows.CourierMaxTransitMinutes, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.ContainerTypes.Add(new LabTransportContainerType
            {
                Id = rows.ContainerTypeId, Code = "HT61-BOX", Name = "Термоконтейнер, " + rows.Label, Capacity = 24, TempMinC = 2.0, TempMaxC = 8.0, IsReusable = true, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.CourierCheckpoints.Add(new LabCourierCheckpoint
            {
                Id = rows.CheckpointId, ManifestId = api.ManifestId, DepartmentId = rows.DivisionId, Kind = "STOP", ScannedAt = new DateTime(2026, 11, 19, 9, 30, 0, DateTimeKind.Utc),
                ScannedById = rows.EmployeeId, Temperature = 5.5, Note = rows.CheckpointNote,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.TransportContainers.Add(new LabTransportContainer
            {
                Id = rows.ContainerId, Barcode = rows.ContainerBarcode, TypeId = rows.ContainerTypeId, Status = "RECEIVED", OriginDepartmentId = rows.DivisionId, DestinationDepartmentId = rows.DivisionId,
                ManifestId = api.ManifestId, PackedAt = new DateTime(2026, 11, 19, 9, 5, 0, DateTimeKind.Utc), PackedById = rows.EmployeeId,
                SealedAt = new DateTime(2026, 11, 19, 9, 10, 0, DateTimeKind.Utc), SealedById = rows.EmployeeId, TemperatureSeal = 4.5,
                DispatchedAt = new DateTime(2026, 11, 19, 9, 15, 0, DateTimeKind.Utc), DispatchedById = rows.EmployeeId,
                ReceivedAt = new DateTime(2026, 11, 19, 10, 15, 0, DateTimeKind.Utc), ReceivedById = rows.EmployeeId, TemperatureReceipt = 6.0, IsColdChainViolated = false,
                ReturnedAt = new DateTime(2026, 11, 19, 15, 0, 0, DateTimeKind.Utc), ReturnedById = rows.EmployeeId, Notes = rows.ContainerNotes,
                ExtraBarcodesJson = "[\"HT61-EXTRA-1\"]", MissingCount = 0, ExtraCount = 1, DamagedCount = 0,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.ContainerItems.Add(new LabTransportContainerItem
            {
                Id = rows.ItemId, ContainerId = rows.ContainerId, SampleId = api.SampleId, Barcode = api.Barcode, Position = rows.ItemPosition, Status = "RECEIVED",
                PackedAt = new DateTime(2026, 11, 19, 9, 6, 0, DateTimeKind.Utc), PackedById = rows.EmployeeId, ReceivedAt = new DateTime(2026, 11, 19, 10, 16, 0, DateTimeKind.Utc),
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.ContainerEvents.Add(new LabTransportContainerEvent
            {
                Id = rows.EventId, ContainerId = rows.ContainerId, EventType = "SEAL", At = new DateTime(2026, 11, 19, 9, 10, 0, DateTimeKind.Utc), EmployeeId = rows.EmployeeId,
                SampleBarcode = api.Barcode, Position = rows.ItemPosition, Temperature = 4.5, Details = rows.EventDetails,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            var sample = await db.Samples.FirstAsync(x => x.Id == api.SampleId);
            sample.ExternalBarcode = rows.ExternalBarcode; sample.ExternalBarcodeAt = new DateTime(2026, 11, 19, 8, 50, 0, DateTimeKind.Utc); sample.ExternalBarcodeById = rows.EmployeeId;
            var manifest = await db.Logistics.FirstAsync(x => x.Id == api.ManifestId);
            manifest.RouteId = rows.RouteId;
            var settings = await db.Settings.FirstAsync(x => x.Id == api.SettingsId);
            settings.CourierMaxTransitMinutes = rows.CourierMaxTransitMinutes;
            await db.SaveChangesAsync();
        });
    }

    private static List<string> HeldExpected(HeldLogisticsRows rows) => Lines(
        ("lab_courier_checkpoint", new[] { rows.CheckpointNote }),
        ("lab_transport_container", new[] { rows.ContainerNotes + " / " + rows.ContainerBarcode }),
        ("lab_transport_container_item", new[] { rows.ItemPosition.ToString() }),
        ("lab_transport_container_event", new[] { rows.EventDetails }),
        ("lab_order_sample", new[] { rows.ExternalBarcode }),
        ("lab_sample_logistics", new[] { rows.RouteId }),
        ("lab_settings", new[] { rows.CourierMaxTransitMinutes.ToString() }));

    private async Task<List<string>> HeldReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_courier_checkpoint", await db.CourierCheckpoints.AsNoTracking().Select(x => x.Note!).ToListAsync()),
            ("lab_transport_container", await db.TransportContainers.AsNoTracking().Select(x => x.Notes! + " / " + x.Barcode).ToListAsync()),
            ("lab_transport_container_item", (await db.ContainerItems.AsNoTracking().Select(x => x.Position).ToListAsync()).Select(v => v.ToString())),
            ("lab_transport_container_event", await db.ContainerEvents.AsNoTracking().Select(x => x.Details!).ToListAsync()),
            ("lab_order_sample", await db.Samples.AsNoTracking().Select(x => x.ExternalBarcode!).ToListAsync()),
            ("lab_sample_logistics", await db.Logistics.AsNoTracking().Select(x => x.RouteId!).ToListAsync()),
            ("lab_settings", (await db.Settings.AsNoTracking().Select(x => x.CourierMaxTransitMinutes).ToListAsync()).Select(v => v.ToString()))));
    }

    private static async Task<List<string>> HeldReadThroughRowLevelSecurityAsync(NpgsqlConnection connection, string tenantId) => Lines(
        ("lab_courier_checkpoint", await InTenantAsync(connection, tenantId, "SELECT note FROM lab_courier_checkpoint")),
        ("lab_transport_container", await InTenantAsync(connection, tenantId, "SELECT notes || ' / ' || barcode FROM lab_transport_container")),
        ("lab_transport_container_item", await InTenantAsync(connection, tenantId, "SELECT position FROM lab_transport_container_item")),
        ("lab_transport_container_event", await InTenantAsync(connection, tenantId, "SELECT details FROM lab_transport_container_event")),
        ("lab_order_sample", await InTenantAsync(connection, tenantId, "SELECT external_barcode FROM lab_order_sample")),
        ("lab_sample_logistics", await InTenantAsync(connection, tenantId, "SELECT route_id FROM lab_sample_logistics")),
        ("lab_settings", await InTenantAsync(connection, tenantId, "SELECT courier_max_transit_minutes FROM lab_settings")));

    [Fact]
    public async Task Courier_checkpoint_container_and_logistics_columns_written_in_one_tenant_are_not_visible_in_the_other()
    {
        var pair = await _f.CreateTenantPairAsync(HeldTenantFirst, HeldTenantSecond);
        var apiFirst = await HeldApiRowsAsync(pair.FirstClient, HeldRowsFirst);
        var apiSecond = await HeldApiRowsAsync(pair.SecondClient, HeldRowsSecond);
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
