using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class PathologyTenantIsolationTests
{
    private readonly LisApiFactory _f;
    public PathologyTenantIsolationTests(LisApiFactory f) => _f = f;

    private const string SharedDeviceCode = "PATH-DEV-01";
    private const string SharedRoomCode = "PATH-ROOM-01";
    private const string SharedIcdoCode = "8140/3";
    private const string SharedStainCode = "PATH-HE";
    private const string SharedMaterialCode = "PATH-BIO";
    private const string SharedRejectCode = "PATH-REJ-01";
    private const string SharedCytoCode = "NILM";
    private const string SharedPriceCode = "FIRST_BLOCK";

    private sealed record PathologyRows(string EmployeeId, DateTime CreatedOn, DateTime ModifiedOn,
        string DeviceId, string DeviceName,
        string RoomId, string RoomName,
        string TemplateId, string TemplateName, string TemplateMacro, string TemplateMicro,
        string IcdoId, string IcdoName,
        string StainId, string StainName, decimal StainPrice,
        string ReflexId, string ReflexPanel, string ReflexWhy,
        string MaterialId, string MaterialName, decimal MaterialPrice,
        string FixativeId, string FixativeName,
        string RejectId, string RejectName,
        string CytoId, string CytoName,
        string PriceId, string PriceName, decimal PriceAmount);

    private static readonly TestTenantValues TenantFirst = new(
        "0a5d0000-0000-4000-8000-000000000001", "Лабораторія патоморфології А", "0d5d0000-0000-4000-8000-000000000001", "м. Київ, вул. Гістологічна, 1", "+380441000091",
        "0e5d0000-0000-4000-8000-000000000001", "test-user-pathology-tenant-a", "0f5d0000-0000-4000-8000-000000000001", "Гістологічна", "Олена", "Миколаївна",
        new DateTime(1982, 6, 21, 0, 0, 0, DateTimeKind.Utc), "F", "3100000091", "+380501000091", "pathology-a@example.com", "м. Київ", "Патоморфологиня тенанта А",
        new DateTime(2021, 3, 1, 0, 0, 0, DateTimeKind.Utc), "Лікар-патоморфолог", "CERT-PAT-A-0001", new Guid("0c5d0000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues TenantSecond = new(
        "0a5d0000-0000-4000-8000-000000000002", "Лабораторія патоморфології Б", "0d5d0000-0000-4000-8000-000000000002", "м. Львів, вул. Гістологічна, 2", "+380322000092",
        "0e5d0000-0000-4000-8000-000000000002", "test-user-pathology-tenant-b", "0f5d0000-0000-4000-8000-000000000002", "Гістологічний", "Андрій", "Степанович",
        new DateTime(1979, 11, 8, 0, 0, 0, DateTimeKind.Utc), "M", "3100000092", "+380501000092", "pathology-b@example.com", "м. Львів", "Патоморфолог тенанта Б",
        new DateTime(2020, 9, 14, 0, 0, 0, DateTimeKind.Utc), "Лікар-патоморфолог", "CERT-PAT-B-0002", new Guid("0c5d0000-0000-4000-8000-000000000002"));

    private static readonly PathologyRows RowsFirst = new("0e5d0000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 19, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc),
        "0c5d1000-0000-4000-8000-000000000001", "Мікротом ротаційний, тенант А",
        "0c5d2000-0000-4000-8000-000000000001", "Архів блоків, тенант А",
        "0c5d3000-0000-4000-8000-000000000001", "Молочна залоза, тенант А", "Макроопис молочної залози, тенант А", "Мікроопис молочної залози, тенант А",
        "0c5d4000-0000-4000-8000-000000000001", "Аденокарцинома, тенант А",
        "0c5d5000-0000-4000-8000-000000000001", "Гематоксилін-еозин, тенант А", 120.50m,
        "0c5d6000-0000-4000-8000-000000000001", "ER, PR, HER2, Ki-67, тенант А", "Панель для раку молочної залози, тенант А",
        "0c5d7000-0000-4000-8000-000000000001", "Біопсія діагностична, тенант А", 420.00m,
        "0c5d8000-0000-4000-8000-000000000001", "Формалін 10%, тенант А",
        "0c5d9000-0000-4000-8000-000000000001", "Контейнер без маркування, тенант А",
        "0c5da000-0000-4000-8000-000000000001", "Без інтраепітеліальних уражень, тенант А",
        "0c5db000-0000-4000-8000-000000000001", "Вирізка: перший блок, тенант А", 420.00m);

    private static readonly PathologyRows RowsSecond = new("0e5d0000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 19, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc),
        "0c5d1000-0000-4000-8000-000000000002", "Мікротом ротаційний, тенант Б",
        "0c5d2000-0000-4000-8000-000000000002", "Архів блоків, тенант Б",
        "0c5d3000-0000-4000-8000-000000000002", "Молочна залоза, тенант Б", "Макроопис молочної залози, тенант Б", "Мікроопис молочної залози, тенант Б",
        "0c5d4000-0000-4000-8000-000000000002", "Аденокарцинома, тенант Б",
        "0c5d5000-0000-4000-8000-000000000002", "Гематоксилін-еозин, тенант Б", 135.75m,
        "0c5d6000-0000-4000-8000-000000000002", "ER, PR, HER2, Ki-67, тенант Б", "Панель для раку молочної залози, тенант Б",
        "0c5d7000-0000-4000-8000-000000000002", "Біопсія діагностична, тенант Б", 455.00m,
        "0c5d8000-0000-4000-8000-000000000002", "Формалін 10%, тенант Б",
        "0c5d9000-0000-4000-8000-000000000002", "Контейнер без маркування, тенант Б",
        "0c5da000-0000-4000-8000-000000000002", "Без інтраепітеліальних уражень, тенант Б",
        "0c5db000-0000-4000-8000-000000000002", "Вирізка: перший блок, тенант Б", 465.00m);

    private async Task WriteRowsAsync(string tenantId, PathologyRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.PathDevices.Add(new LabPathDevice
            {
                Id = rows.DeviceId, Code = SharedDeviceCode, Name = rows.DeviceName, Kind = "MICROTOME", IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathStorageRooms.Add(new LabPathStorageRoom
            {
                Id = rows.RoomId, Code = SharedRoomCode, Name = rows.RoomName, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathTemplates.Add(new LabPathTemplate
            {
                Id = rows.TemplateId, Name = rows.TemplateName, Macro = rows.TemplateMacro, Micro = rows.TemplateMicro, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.Icdo.Add(new LabIcdo
            {
                Id = rows.IcdoId, Axis = "MORPH", Code = SharedIcdoCode, Name = rows.IcdoName, Version = "ICD-O-3.2",
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.StainMethods.Add(new LabStainMethod
            {
                Id = rows.StainId, Code = SharedStainCode, Name = rows.StainName, IsIhc = false, Price = rows.StainPrice, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.IhcReflexRules.Add(new LabIhcReflexRule
            {
                Id = rows.ReflexId, TopoFrom = "C50", TopoTo = "C50", MorphCodes = "8500/3", Panel = rows.ReflexPanel, Why = rows.ReflexWhy, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathMaterialTypes.Add(new LabPathMaterialType
            {
                Id = rows.MaterialId, Code = SharedMaterialCode, Name = rows.MaterialName, SlaDays = 5, ServiceGroup = "PATHOLOGY", BasePrice = rows.MaterialPrice, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.Fixatives.Add(new LabFixative
            {
                Id = rows.FixativeId, Name = rows.FixativeName, MinHours = 6, MaxHours = 72, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathRejectReasons.Add(new LabPathRejectReason
            {
                Id = rows.RejectId, Code = SharedRejectCode, Name = rows.RejectName, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathCytoItems.Add(new LabPathCytoItem
            {
                Id = rows.CytoId, Kind = "CATEGORY", Code = SharedCytoCode, Name = rows.CytoName, IsHigh = false, IsNormal = true, Materials = "GYN", SortOrder = 1, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathPriceItems.Add(new LabPathPrice
            {
                Id = rows.PriceId, Code = SharedPriceCode, Name = rows.PriceName, Amount = rows.PriceAmount, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            await db.SaveChangesAsync();
        });
    }

    private static List<string> Lines(params (string Table, IEnumerable<string> Values)[] tables) =>
        tables.Select(t => t.Table + ": " + string.Join(" | ", t.Values.OrderBy(v => v, StringComparer.Ordinal))).ToList();

    private static List<string> Expected(PathologyRows rows) => Lines(
        ("lab_path_device", new[] { rows.DeviceName + " / " + SharedDeviceCode }),
        ("lab_path_storage_room", new[] { rows.RoomName + " / " + SharedRoomCode }),
        ("lab_path_template", new[] { rows.TemplateName + " / " + rows.TemplateMacro }),
        ("dct_icdo", new[] { rows.IcdoName + " / " + SharedIcdoCode }),
        ("lab_stain_method", new[] { rows.StainName + " / " + SharedStainCode }),
        ("lab_ihc_reflex_rule", new[] { rows.ReflexPanel + " / " + rows.ReflexWhy }),
        ("lab_path_material_type", new[] { rows.MaterialName + " / " + SharedMaterialCode }),
        ("lab_fixative", new[] { rows.FixativeName }),
        ("lab_path_reject_reason", new[] { rows.RejectName + " / " + SharedRejectCode }),
        ("lab_path_cyto_item", new[] { rows.CytoName + " / " + SharedCytoCode }),
        ("lab_path_price", new[] { rows.PriceName + " / " + SharedPriceCode }));

    private async Task<List<string>> ReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_path_device", await db.PathDevices.AsNoTracking().Select(x => x.Name + " / " + x.Code).ToListAsync()),
            ("lab_path_storage_room", await db.PathStorageRooms.AsNoTracking().Select(x => x.Name + " / " + x.Code).ToListAsync()),
            ("lab_path_template", await db.PathTemplates.AsNoTracking().Select(x => x.Name + " / " + x.Macro).ToListAsync()),
            ("dct_icdo", await db.Icdo.AsNoTracking().Select(x => x.Name + " / " + x.Code).ToListAsync()),
            ("lab_stain_method", await db.StainMethods.AsNoTracking().Select(x => x.Name + " / " + x.Code).ToListAsync()),
            ("lab_ihc_reflex_rule", await db.IhcReflexRules.AsNoTracking().Select(x => x.Panel + " / " + x.Why).ToListAsync()),
            ("lab_path_material_type", await db.PathMaterialTypes.AsNoTracking().Select(x => x.Name + " / " + x.Code).ToListAsync()),
            ("lab_fixative", await db.Fixatives.AsNoTracking().Select(x => x.Name).ToListAsync()),
            ("lab_path_reject_reason", await db.PathRejectReasons.AsNoTracking().Select(x => x.Name + " / " + x.Code).ToListAsync()),
            ("lab_path_cyto_item", await db.PathCytoItems.AsNoTracking().Select(x => x.Name + " / " + x.Code).ToListAsync()),
            ("lab_path_price", await db.PathPriceItems.AsNoTracking().Select(x => x.Name + " / " + x.Code).ToListAsync())));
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
        ("lab_path_device", await InTenantAsync(connection, tenantId, "SELECT name || ' / ' || code FROM lab_path_device")),
        ("lab_path_storage_room", await InTenantAsync(connection, tenantId, "SELECT name || ' / ' || code FROM lab_path_storage_room")),
        ("lab_path_template", await InTenantAsync(connection, tenantId, "SELECT name || ' / ' || macro FROM lab_path_template")),
        ("dct_icdo", await InTenantAsync(connection, tenantId, "SELECT name || ' / ' || code FROM dct_icdo")),
        ("lab_stain_method", await InTenantAsync(connection, tenantId, "SELECT name || ' / ' || code FROM lab_stain_method")),
        ("lab_ihc_reflex_rule", await InTenantAsync(connection, tenantId, "SELECT panel || ' / ' || why FROM lab_ihc_reflex_rule")),
        ("lab_path_material_type", await InTenantAsync(connection, tenantId, "SELECT name || ' / ' || code FROM lab_path_material_type")),
        ("lab_fixative", await InTenantAsync(connection, tenantId, "SELECT name FROM lab_fixative")),
        ("lab_path_reject_reason", await InTenantAsync(connection, tenantId, "SELECT name || ' / ' || code FROM lab_path_reject_reason")),
        ("lab_path_cyto_item", await InTenantAsync(connection, tenantId, "SELECT name || ' / ' || code FROM lab_path_cyto_item")),
        ("lab_path_price", await InTenantAsync(connection, tenantId, "SELECT name || ' / ' || code FROM lab_path_price")));

    [Fact]
    public async Task Pathology_dictionary_rows_written_in_one_tenant_are_not_visible_in_the_other()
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

    private sealed record HeldApiRows(string OrderId, string PerformerId, string SettingsId);

    private sealed record HeldCaseRows(string Label, string EmployeeId, DateTime CreatedOn, DateTime ModifiedOn,
        string RoomId, string ReferralId, string ReferringDoctor, string ObjectId, string ObjectDescription, string BlockId, string BlockStorage, string SlideId, string SlideWsiNote,
        string StageLogId, string StageComment, string ReportId, string ReportConclusion, string IhcId, string IhcResult, string CitoId, string CitoText,
        string IssueId, string IssueRecipient, string DispatchId, string DispatchAddress, string SendOutId, string SendOutNote,
        string CaseNo, string MisOperationId, string DoubleSignTypes, string ObjectBarcode, string BlockBarcode, string SlideBarcode);

    private static readonly TestTenantValues HeldTenantFirst = new(
        "0a780000-0000-4000-8000-000000000001", "Лабораторія гістології А", "0d780000-0000-4000-8000-000000000001", "м. Київ, вул. Біопсійна, 1", "+380441000121",
        "0e780000-0000-4000-8000-000000000001", "test-user-held-pathology-tenant-a", "0f780000-0000-4000-8000-000000000001", "Біопсійна", "Тамара", "Олегівна",
        new DateTime(1980, 4, 18, 0, 0, 0, DateTimeKind.Utc), "F", "3100000121", "+380501000121", "held-pathology-a@example.com", "м. Київ", "Патологиня тенанта А",
        new DateTime(2021, 9, 1, 0, 0, 0, DateTimeKind.Utc), "Лікар-патоморфолог", "CERT-HT121-A-0001", new Guid("0c780000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues HeldTenantSecond = new(
        "0a780000-0000-4000-8000-000000000002", "Лабораторія гістології Б", "0d780000-0000-4000-8000-000000000002", "м. Львів, вул. Біопсійна, 2", "+380322000122",
        "0e780000-0000-4000-8000-000000000002", "test-user-held-pathology-tenant-b", "0f780000-0000-4000-8000-000000000002", "Біопсійний", "Назар", "Романович",
        new DateTime(1977, 10, 9, 0, 0, 0, DateTimeKind.Utc), "M", "3100000122", "+380501000122", "held-pathology-b@example.com", "м. Львів", "Патолог тенанта Б",
        new DateTime(2019, 2, 4, 0, 0, 0, DateTimeKind.Utc), "Лікар-патоморфолог", "CERT-HT121-B-0002", new Guid("0c780000-0000-4000-8000-000000000002"));

    private static readonly HeldCaseRows HeldRowsFirst = new("тенант А", "0e780000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 19, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc),
        "0b780100-0000-4000-8000-000000000001", "0b780200-0000-4000-8000-000000000001", "Хірург Коваль, тенант А", "0b780300-0000-4000-8000-000000000001", "Фрагмент слизової, тенант А",
        "0b780400-0000-4000-8000-000000000001", "Шафа 1, полиця 2, тенант А", "0b780500-0000-4000-8000-000000000001", "Скан без артефактів, тенант А",
        "0b780600-0000-4000-8000-000000000001", "Проводка завершена, тенант А", "0b780700-0000-4000-8000-000000000001", "Хронічний гастрит, тенант А",
        "0b780800-0000-4000-8000-000000000001", "Ki-67 10%, тенант А", "0b780900-0000-4000-8000-000000000001", "Терміновий висновок, тенант А",
        "0b780a00-0000-4000-8000-000000000001", "Онкодиспансер, тенант А", "0b780b00-0000-4000-8000-000000000001", "clinic-a@example.com",
        "0b780c00-0000-4000-8000-000000000001", "Консультація референс-центру, тенант А",
        "HT121-B26-0001", "HT121-OP-A-0001", "MALIGNANT", "HT121OA1", "HT121BA1", "HT121SA1");

    private static readonly HeldCaseRows HeldRowsSecond = new("тенант Б", "0e780000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 19, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc),
        "0b780100-0000-4000-8000-000000000002", "0b780200-0000-4000-8000-000000000002", "Хірург Коваль, тенант Б", "0b780300-0000-4000-8000-000000000002", "Фрагмент слизової, тенант Б",
        "0b780400-0000-4000-8000-000000000002", "Шафа 1, полиця 2, тенант Б", "0b780500-0000-4000-8000-000000000002", "Скан без артефактів, тенант Б",
        "0b780600-0000-4000-8000-000000000002", "Проводка завершена, тенант Б", "0b780700-0000-4000-8000-000000000002", "Хронічний гастрит, тенант Б",
        "0b780800-0000-4000-8000-000000000002", "Ki-67 10%, тенант Б", "0b780900-0000-4000-8000-000000000002", "Терміновий висновок, тенант Б",
        "0b780a00-0000-4000-8000-000000000002", "Онкодиспансер, тенант Б", "0b780b00-0000-4000-8000-000000000002", "clinic-b@example.com",
        "0b780c00-0000-4000-8000-000000000002", "Консультація референс-центру, тенант Б",
        "HT121-B26-0002", "HT121-OP-B-0002", "MALIGNANT,IHC", "HT121OB2", "HT121BB2", "HT121SB2");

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
        var biomaterial = await HeldSharedDictionaryRowAsync(c, "biomaterials", "HT121-BM", new { code = "HT121-BM", name = "Біоптат, " + label, stabilityHours = 72 });
        var tube = await HeldSharedDictionaryRowAsync(c, "tube-types", "HT121-CONT", new { code = "HT121-CONT", name = "Контейнер з формаліном, " + label, colorCode = "#2E86C1", volumeMl = 20.0 });
        await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/dictionaries/tests", new { code = "HT121HIST", name = "Гістологічне дослідження, " + label, unit = "-", biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "PATHOLOGY", price = 900.0 }));
        var patient = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/patients", new { lastName = "Біопсійна", firstName = "Ніна, " + label, birthDate = "1965-01-30", gender = "F" }));
        var order = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = patient["id"]!.GetValue<string>(), testIds = new[] { "HT121HIST" } }));
        var performer = await HeldJson(await c.PostAsJsonAsync("/api/v1/lab/performers", new { code = "HT121-REF", name = "Референс-центр патології, " + label, kind = "EXTERNAL", exchangeMode = "MANUAL", isActive = true }));
        var settings = await HeldJson(await c.PutAsJsonAsync("/api/v1/lab/settings/lab", new { name = "Лабораторія гістології, " + label, directorName = "Завідувачка, " + label }));
        return new HeldApiRows(order["id"]!.GetValue<string>(), performer["id"]!.GetValue<string>(), settings["id"]!.GetValue<string>());
    }

    private async Task WriteHeldRowsAsync(string tenantId, HeldApiRows api, HeldCaseRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.PathStorageRooms.Add(new LabPathStorageRoom
            {
                Id = rows.RoomId, Code = "HT121-ROOM", Name = "Архів блоків, " + rows.Label, IsActive = true,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathReferrals.Add(new LabPathReferral
            {
                Id = rows.ReferralId, OrderId = api.OrderId, Form014Json = "{\"form\":\"014/о\",\"tenant\":\"" + rows.Label + "\"}", BiopsyKind = "PRIMARY", PrimaryCaseNo = rows.CaseNo,
                ClinicalData = "Біль в епігастрії, " + rows.Label, ClinicalDxIcd10 = "K29.5", ReferringDoctor = rows.ReferringDoctor, ReferringDepartment = "Хірургічне відділення, " + rows.Label,
                MedicalCardNo = "HT121-MC-" + rows.CaseNo, OperationText = "Ендоскопічна біопсія, " + rows.Label, MarkingText = "Маркування A, " + rows.Label,
                ExternalInstitution = "Обласна лікарня, " + rows.Label, ExternalNumber = "HT121-EXT-" + rows.CaseNo, ExternalDate = new DateTime(2026, 11, 17, 0, 0, 0, DateTimeKind.Utc),
                ExternalSlides = 2, ExternalBlocks = 1, TemplateName = "Шлунок, " + rows.Label, IntakeStatus = "ACCEPTED", Stage = "SIGNED",
                AcceptedAt = new DateTime(2026, 11, 19, 9, 5, 0, DateTimeKind.Utc), AcceptedById = rows.EmployeeId, RejectReason = "Немає, " + rows.Label, RejectComment = "Прийнято без зауважень, " + rows.Label,
                Macro = "Три фрагменти до 0,3 см, " + rows.Label, GrossFinishedAt = new DateTime(2026, 11, 19, 9, 30, 0, DateTimeKind.Utc), GrossById = rows.EmployeeId,
                PathologistId = rows.EmployeeId, PathologistName = "Патолог, " + rows.Label, AssistantId = rows.EmployeeId, AssistantName = "Асистент, " + rows.Label, Price = 900.00m,
                CitoNotifiedAt = new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc), CycleDay = 14, LastMenstrualDate = new DateTime(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc), MenopauseState = "NONE",
                ResultEmail = rows.DispatchAddress, CytoMaterial = "BRUSH", PreparedAt = new DateTime(2026, 11, 19, 9, 40, 0, DateTimeKind.Utc), ScreenAssessment = "NILM",
                ScreenNote = "Скринінг без змін, " + rows.Label, ScreenerId = rows.EmployeeId, ScreenerName = "Скринер, " + rows.Label, ScreenedAt = new DateTime(2026, 11, 19, 9, 50, 0, DateTimeKind.Utc),
                DoubleSignReason = "MALIGNANT", CitoDiscrepancy = "NONE", CitoDiscrepancyNote = "Розбіжностей немає, " + rows.Label,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathObjects.Add(new LabPathObject
            {
                Id = rows.ObjectId, OrderId = api.OrderId, Letter = "A", Mark = "A1", Description = rows.ObjectDescription, Localization = "Антральний відділ, " + rows.Label, Fragments = 3, Fixative = "Формалін 10%",
                TakenAt = new DateTime(2026, 11, 18, 14, 0, 0, DateTimeKind.Utc), FixationStartAt = new DateTime(2026, 11, 18, 14, 10, 0, DateTimeKind.Utc), Barcode = rows.ObjectBarcode, IsLabeled = true,
                IsExternal = false, Accepted = true, RejectReason = "Немає, " + rows.Label, DisplayOrder = 1, RemainderState = "STORED", RemainderNote = "Залишок в архіві, " + rows.Label,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathBlocks.Add(new LabPathBlock
            {
                Id = rows.BlockId, ObjectId = rows.ObjectId, OrderId = api.OrderId, Code = "A1-1", Pieces = 3, IsExternal = false, Barcode = rows.BlockBarcode, StorageLocation = rows.BlockStorage,
                RoomId = rows.RoomId, Status = "ARCHIVED", Stage = "EMBEDDED", Track = "STANDARD",
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathSlides.Add(new LabPathSlide
            {
                Id = rows.SlideId, BlockId = rows.BlockId, OrderId = api.OrderId, Code = "A1-1-1", StainMethod = "Гематоксилін-еозин (Г-Е)", IsIhc = true, Marker = "Ki-67", AntibodyLot = "HT121-AB-LOT",
                IsExternal = false, Status = "READY", Barcode = rows.SlideBarcode, WsiUrl = "https://wsi.example.com/ht121/" + rows.SlideBarcode, WsiFormat = "SVS", WsiScanner = "Aperio GT 450",
                WsiMagnification = 40, WsiScannedAt = new DateTime(2026, 11, 19, 11, 0, 0, DateTimeKind.Utc), WsiAttachedAt = new DateTime(2026, 11, 19, 11, 5, 0, DateTimeKind.Utc),
                WsiAttachedById = rows.EmployeeId, WsiNote = rows.SlideWsiNote, ControlResult = "OK", ControlAt = new DateTime(2026, 11, 19, 10, 50, 0, DateTimeKind.Utc), OrderedFrom = "PATH",
                CoveredAt = new DateTime(2026, 11, 19, 10, 40, 0, DateTimeKind.Utc), DisposedAt = new DateTime(2026, 12, 19, 0, 0, 0, DateTimeKind.Utc), DisposeReason = "Строк зберігання, " + rows.Label,
                ReplacesSlideId = rows.SlideId,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathStageLog.Add(new LabPathStageLog
            {
                Id = rows.StageLogId, OrderId = api.OrderId, BlockId = rows.BlockId, SlideId = rows.SlideId, Stage = "PROCESSING", PerformedBy = rows.EmployeeId, PerformedByName = "Гістолог, " + rows.Label,
                PerformedAt = new DateTime(2026, 11, 19, 9, 35, 0, DateTimeKind.Utc), Device = "Процесор тканин, " + rows.Label, Comment = rows.StageComment,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathReports.Add(new LabPathReport
            {
                Id = rows.ReportId, OrderId = api.OrderId, Version = 1, Kind = "MAIN", AddendumType = "NONE", Macro = "Три фрагменти, " + rows.Label, Micro = "Запальна інфільтрація, " + rows.Label,
                ConclusionText = rows.ReportConclusion, Icd10 = "K29.5", IcdoTopo = "C16.3", IcdoMorph = "8000/0", Grade = "G1", Pt = "pT0", Pn = "pN0", LnTotal = 0, LnPositive = 0, Margin = "R0",
                Lvi = false, Pni = false, ChangesDiagnosis = false, Reason = "Первинний висновок, " + rows.Label, Adequacy = "ADEQUATE", CytoCategory = "NILM", Recommendation = "Контроль через рік, " + rows.Label,
                ConsultantName = "Консультант, " + rows.Label, IsPreliminarySent = true, SignedBy = rows.EmployeeId, SignedByName = "Патолог, " + rows.Label,
                SignedAt = new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc), SignatureRef = "HT121-SIG-" + rows.CaseNo, FirstSignedBy = rows.EmployeeId, FirstSignedByName = "Перший підписант, " + rows.Label,
                FirstSignedAt = new DateTime(2026, 11, 19, 11, 50, 0, DateTimeKind.Utc), FirstSignatureRef = "HT121-SIG1-" + rows.CaseNo,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathIhcResults.Add(new LabPathIhcResult
            {
                Id = rows.IhcId, ReportId = rows.ReportId, SlideId = rows.SlideId, Marker = "Ki-67", ResultText = rows.IhcResult, Score = "10", Unit = "%",
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathCitoNotices.Add(new LabPathCitoNotice
            {
                Id = rows.CitoId, OrderId = api.OrderId, Text = rows.CitoText, NotifiedPerson = rows.ReferringDoctor, Method = "PHONE", ReadBack = true, MinutesFromReceipt = 18, NotifiedById = rows.EmployeeId,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathIssues.Add(new LabPathIssue
            {
                Id = rows.IssueId, BlockId = rows.BlockId, OrderId = api.OrderId, Recipient = rows.IssueRecipient, Document = "Довіреність №7, " + rows.Label, Purpose = "Консультація, " + rows.Label,
                IssuedAt = new DateTime(2026, 11, 19, 13, 0, 0, DateTimeKind.Utc), DueBack = new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc), ReturnedAt = new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc),
                IssuedById = rows.EmployeeId, Scope = "EXTERNAL", RecipientUnit = "Відділення патології, " + rows.Label,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathDispatches.Add(new LabPathDispatch
            {
                Id = rows.DispatchId, OrderId = api.OrderId, ReportId = rows.ReportId, Channel = "EMAIL", Address = rows.DispatchAddress, Status = "SENT", Error = "Немає помилок, " + rows.Label, RequestedById = rows.EmployeeId,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            db.PathSendOuts.Add(new LabPathSendOut
            {
                Id = rows.SendOutId, OrderId = api.OrderId, BlockId = rows.BlockId, PerformerId = api.PerformerId, Purpose = "Імуногістохімія, " + rows.Label, Status = "RETURNED",
                SentAt = new DateTime(2026, 11, 19, 13, 30, 0, DateTimeKind.Utc), SentById = rows.EmployeeId, DueAt = new DateTime(2026, 11, 26, 0, 0, 0, DateTimeKind.Utc), ExternalNumber = "HT121-RC-" + rows.CaseNo,
                ReturnedAt = new DateTime(2026, 11, 25, 0, 0, 0, DateTimeKind.Utc), ResultText = "HER2 негативний, " + rows.Label, AddendumVersion = 2, Note = rows.SendOutNote,
                RecordState = RecordStates.Active, CreatedOn = rows.CreatedOn, CreatedBy = rows.EmployeeId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.EmployeeId
            });
            var order = await db.Orders.FirstAsync(x => x.Id == api.OrderId);
            order.LabDepartment = "PATHOLOGY"; order.PathologyKind = "HISTOLOGY"; order.MisOperationId = rows.MisOperationId; order.CaseNo = rows.CaseNo;
            order.SlaDueAt = new DateTime(2026, 11, 26, 0, 0, 0, DateTimeKind.Utc);
            var settings = await db.Settings.FirstAsync(x => x.Id == api.SettingsId);
            settings.PathDoubleSignTypes = rows.DoubleSignTypes; settings.PathologyCitoTargetMinutes = 25; settings.PathologyFixationMinHours = 8; settings.PathologyFixationMaxHours = 48;
            settings.PathologyMirrorToSimplexCabinet = true;
            await db.SaveChangesAsync();
        });
    }

    private static List<string> HeldExpected(HeldCaseRows rows) => Lines(
        ("lab_path_referral", new[] { rows.ReferringDoctor }),
        ("lab_path_object", new[] { rows.ObjectDescription }),
        ("lab_path_block", new[] { rows.BlockStorage }),
        ("lab_path_slide", new[] { rows.SlideWsiNote }),
        ("lab_path_stage_log", new[] { rows.StageComment }),
        ("lab_path_report", new[] { rows.ReportConclusion }),
        ("lab_path_ihc_result", new[] { rows.IhcResult }),
        ("lab_path_cito_notice", new[] { rows.CitoText }),
        ("lab_path_issue", new[] { rows.IssueRecipient }),
        ("lab_path_dispatch", new[] { rows.DispatchAddress }),
        ("lab_path_sendout", new[] { rows.SendOutNote }),
        ("lab_order", new[] { rows.CaseNo + " / " + rows.MisOperationId }),
        ("lab_settings", new[] { rows.DoubleSignTypes }));

    private async Task<List<string>> HeldReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_path_referral", await db.PathReferrals.AsNoTracking().Select(x => x.ReferringDoctor!).ToListAsync()),
            ("lab_path_object", await db.PathObjects.AsNoTracking().Select(x => x.Description!).ToListAsync()),
            ("lab_path_block", await db.PathBlocks.AsNoTracking().Select(x => x.StorageLocation!).ToListAsync()),
            ("lab_path_slide", await db.PathSlides.AsNoTracking().Select(x => x.WsiNote!).ToListAsync()),
            ("lab_path_stage_log", await db.PathStageLog.AsNoTracking().Select(x => x.Comment!).ToListAsync()),
            ("lab_path_report", await db.PathReports.AsNoTracking().Select(x => x.ConclusionText!).ToListAsync()),
            ("lab_path_ihc_result", await db.PathIhcResults.AsNoTracking().Select(x => x.ResultText!).ToListAsync()),
            ("lab_path_cito_notice", await db.PathCitoNotices.AsNoTracking().Select(x => x.Text).ToListAsync()),
            ("lab_path_issue", await db.PathIssues.AsNoTracking().Select(x => x.Recipient).ToListAsync()),
            ("lab_path_dispatch", await db.PathDispatches.AsNoTracking().Select(x => x.Address).ToListAsync()),
            ("lab_path_sendout", await db.PathSendOuts.AsNoTracking().Select(x => x.Note!).ToListAsync()),
            ("lab_order", await db.Orders.AsNoTracking().Select(x => x.CaseNo! + " / " + x.MisOperationId!).ToListAsync()),
            ("lab_settings", await db.Settings.AsNoTracking().Select(x => x.PathDoubleSignTypes!).ToListAsync())));
    }

    private static async Task<List<string>> HeldReadThroughRowLevelSecurityAsync(NpgsqlConnection connection, string tenantId) => Lines(
        ("lab_path_referral", await InTenantAsync(connection, tenantId, "SELECT referring_doctor FROM lab_path_referral")),
        ("lab_path_object", await InTenantAsync(connection, tenantId, "SELECT description FROM lab_path_object")),
        ("lab_path_block", await InTenantAsync(connection, tenantId, "SELECT storage_location FROM lab_path_block")),
        ("lab_path_slide", await InTenantAsync(connection, tenantId, "SELECT wsi_note FROM lab_path_slide")),
        ("lab_path_stage_log", await InTenantAsync(connection, tenantId, "SELECT comment FROM lab_path_stage_log")),
        ("lab_path_report", await InTenantAsync(connection, tenantId, "SELECT conclusion_text FROM lab_path_report")),
        ("lab_path_ihc_result", await InTenantAsync(connection, tenantId, "SELECT result_text FROM lab_path_ihc_result")),
        ("lab_path_cito_notice", await InTenantAsync(connection, tenantId, "SELECT text FROM lab_path_cito_notice")),
        ("lab_path_issue", await InTenantAsync(connection, tenantId, "SELECT recipient FROM lab_path_issue")),
        ("lab_path_dispatch", await InTenantAsync(connection, tenantId, "SELECT address FROM lab_path_dispatch")),
        ("lab_path_sendout", await InTenantAsync(connection, tenantId, "SELECT note FROM lab_path_sendout")),
        ("lab_order", await InTenantAsync(connection, tenantId, "SELECT case_no || ' / ' || mis_operation_id FROM lab_order")),
        ("lab_settings", await InTenantAsync(connection, tenantId, "SELECT path_double_sign_types FROM lab_settings")));

    [Fact]
    public async Task Pathology_case_rows_and_columns_written_in_one_tenant_are_not_visible_in_the_other()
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
