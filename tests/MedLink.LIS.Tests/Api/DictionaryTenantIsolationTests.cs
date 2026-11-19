using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class DictionaryTenantIsolationTests
{
    private readonly LisApiFactory _f;
    public DictionaryTenantIsolationTests(LisApiFactory f) => _f = f;

    private sealed record DictionaryRows(string AuthorId, DateTime CreatedOn, DateTime ModifiedOn,
        int UnitFromId, string UnitFromFullName, int UnitToId, string UnitToFullName, string ConversionId, string ConversionNote,
        int AgeGroupId, string AgeGroupName, int RejectionReasonId, string RejectionReasonName, int CancelReasonId, string CancelReasonName,
        string SynonymId, string Synonym, string CalendarDayId, string CalendarDayName, string ReagentItemId, string ReagentItemName);

    private static readonly TestTenantValues TenantFirst = new(
        "0a800000-0000-4000-8000-000000000001", "Лабораторія довідників А", "0d800000-0000-4000-8000-000000000001", "м. Київ, вул. Довідкова, 1", "+380441000001",
        "0e800000-0000-4000-8000-000000000001", "test-user-dictionary-tenant-a", "0f800000-0000-4000-8000-000000000001", "Довідкова", "Анна", "Петрівна",
        new DateTime(1985, 3, 14, 0, 0, 0, DateTimeKind.Utc), "F", "3100000001", "+380501000001", "dictionary-a@example.com", "м. Київ", "Співробітниця тенанта А",
        new DateTime(2020, 1, 15, 0, 0, 0, DateTimeKind.Utc), "Адміністратор лабораторії", "CERT-DICT-A-0001", new Guid("0c800000-0000-4000-8000-000000000001"));

    private static readonly TestTenantValues TenantSecond = new(
        "0a800000-0000-4000-8000-000000000002", "Лабораторія довідників Б", "0d800000-0000-4000-8000-000000000002", "м. Львів, вул. Довідкова, 2", "+380322000002",
        "0e800000-0000-4000-8000-000000000002", "test-user-dictionary-tenant-b", "0f800000-0000-4000-8000-000000000002", "Довідковий", "Борис", "Іванович",
        new DateTime(1979, 11, 2, 0, 0, 0, DateTimeKind.Utc), "M", "3100000002", "+380501000002", "dictionary-b@example.com", "м. Львів", "Співробітник тенанта Б",
        new DateTime(2019, 6, 3, 0, 0, 0, DateTimeKind.Utc), "Адміністратор лабораторії", "CERT-DICT-B-0002", new Guid("0c800000-0000-4000-8000-000000000002"));

    private static readonly DictionaryRows RowsFirst = new("0e800000-0000-4000-8000-000000000001",
        new DateTime(2026, 11, 18, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 18, 10, 0, 0, DateTimeKind.Utc),
        8001, "Мілімоль на літр, тенант А", 8002, "Міліграм на децилітр, тенант А", "0c810000-0000-4000-8000-000000000001", "Глюкоза, тенант А",
        8001, "Дорослі, тенант А", 8001, "Гемоліз, тенант А", 8001, "Відмова пацієнта, тенант А",
        "0c820000-0000-4000-8000-000000000001", "цукор крові, тенант А", "0c830000-0000-4000-8000-000000000001", "Новий рік, тенант А",
        "0c840000-0000-4000-8000-000000000001", "Реагент глюкози, тенант А");

    private static readonly DictionaryRows RowsSecond = new("0e800000-0000-4000-8000-000000000002",
        new DateTime(2026, 11, 18, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc),
        8011, "Мілімоль на літр, тенант Б", 8012, "Міліграм на децилітр, тенант Б", "0c810000-0000-4000-8000-000000000002", "Глюкоза, тенант Б",
        8011, "Дорослі, тенант Б", 8011, "Гемоліз, тенант Б", 8011, "Відмова пацієнта, тенант Б",
        "0c820000-0000-4000-8000-000000000002", "цукор крові, тенант Б", "0c830000-0000-4000-8000-000000000002", "Новий рік, тенант Б",
        "0c840000-0000-4000-8000-000000000002", "Реагент глюкози, тенант Б");

    private async Task WriteRowsAsync(string tenantId, DictionaryRows rows)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            db.Units.AddRange(
                new LabUnit { Id = rows.UnitFromId, Code = "MMOL_L", Name = "ммоль/л", FullName = rows.UnitFromFullName, Dimension = "CONC_SUBSTANCE", SystemKind = "SI", SortOrder = 10, IsActive = true, CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId },
                new LabUnit { Id = rows.UnitToId, Code = "MG_DL", Name = "мг/дл", FullName = rows.UnitToFullName, Dimension = "CONC_MASS", SystemKind = "TRADITIONAL", SortOrder = 20, IsActive = true, CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId });
            db.UnitConversions.Add(new LabUnitConversion { Id = rows.ConversionId, TestCode = "GLU", FromUnitId = rows.UnitFromId, ToUnitId = rows.UnitToId, Factor = 18.016, Offset = 0, Note = rows.ConversionNote, IsActive = true, CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId });
            db.AgeGroups.Add(new LabAgeGroup { Id = rows.AgeGroupId, Code = "ADULT", Name = rows.AgeGroupName, AgeFrom = 18, AgeTo = 120, AgeUnit = "YEARS", SortOrder = 50, IsActive = true, CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId });
            db.RejectionReasons.Add(new LabRejectionReason { Id = rows.RejectionReasonId, Code = "HEMOLYSIS", Name = rows.RejectionReasonName, Category = "SAMPLE_QUALITY", RequiresRecollection = true, SortOrder = 10, IsActive = true, CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId });
            db.CancelReasons.Add(new LabCancelReason { Id = rows.CancelReasonId, Code = "PATIENT_REFUSED", Name = rows.CancelReasonName, Category = "PATIENT", SortOrder = 10, IsActive = true, CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId });
            db.TestSynonyms.Add(new LabTestSynonym { Id = rows.SynonymId, TestCode = "GLU", Synonym = rows.Synonym, Language = "uk", IsActive = true, CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId });
            db.WorkCalendar.Add(new LabWorkCalendarDay { Id = rows.CalendarDayId, Day = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), Kind = "HOLIDAY", Name = rows.CalendarDayName, IsActive = true, CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId });
            db.ReagentItems.Add(new LabReagentItem { Id = rows.ReagentItemId, Code = "GLU-HK", Name = rows.ReagentItemName, Manufacturer = "Roche Diagnostics", CatalogNumber = "04404483190", Unit = "тест", TestCode = "GLU", Storage = "+2…+8 °C", MinimumTests = 50, IsActive = true, CreatedOn = rows.CreatedOn, CreatedBy = rows.AuthorId, ModifiedOn = rows.ModifiedOn, ModifiedBy = rows.AuthorId });
            await db.SaveChangesAsync();
        });
    }

    private static List<string> Lines(params (string Table, IEnumerable<string> Values)[] tables) =>
        tables.Select(t => t.Table + ": " + string.Join(" | ", t.Values.OrderBy(v => v, StringComparer.Ordinal))).ToList();

    private static List<string> Expected(DictionaryRows rows) => Lines(
        ("lab_unit", new[] { rows.UnitFromFullName, rows.UnitToFullName }),
        ("lab_unit_conversion", new[] { rows.ConversionNote }),
        ("lab_age_group", new[] { rows.AgeGroupName }),
        ("lab_rejection_reason", new[] { rows.RejectionReasonName }),
        ("lab_cancel_reason", new[] { rows.CancelReasonName }),
        ("lab_test_synonym", new[] { rows.Synonym }),
        ("lab_work_calendar", new[] { rows.CalendarDayName }),
        ("lab_reagent_item", new[] { rows.ReagentItemName }));

    private async Task<List<string>> ReadThroughModelAsync(string tenantId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, async () => Lines(
            ("lab_unit", await db.Units.AsNoTracking().Select(x => x.FullName!).ToListAsync()),
            ("lab_unit_conversion", await db.UnitConversions.AsNoTracking().Select(x => x.Note!).ToListAsync()),
            ("lab_age_group", await db.AgeGroups.AsNoTracking().Select(x => x.Name).ToListAsync()),
            ("lab_rejection_reason", await db.RejectionReasons.AsNoTracking().Select(x => x.Name).ToListAsync()),
            ("lab_cancel_reason", await db.CancelReasons.AsNoTracking().Select(x => x.Name).ToListAsync()),
            ("lab_test_synonym", await db.TestSynonyms.AsNoTracking().Select(x => x.Synonym).ToListAsync()),
            ("lab_work_calendar", await db.WorkCalendar.AsNoTracking().Select(x => x.Name!).ToListAsync()),
            ("lab_reagent_item", await db.ReagentItems.AsNoTracking().Select(x => x.Name).ToListAsync())));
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
        ("lab_unit", await InTenantAsync(connection, tenantId, "SELECT full_name FROM lab_unit")),
        ("lab_unit_conversion", await InTenantAsync(connection, tenantId, "SELECT note FROM lab_unit_conversion")),
        ("lab_age_group", await InTenantAsync(connection, tenantId, "SELECT name FROM lab_age_group")),
        ("lab_rejection_reason", await InTenantAsync(connection, tenantId, "SELECT name FROM lab_rejection_reason")),
        ("lab_cancel_reason", await InTenantAsync(connection, tenantId, "SELECT name FROM lab_cancel_reason")),
        ("lab_test_synonym", await InTenantAsync(connection, tenantId, "SELECT synonym FROM lab_test_synonym")),
        ("lab_work_calendar", await InTenantAsync(connection, tenantId, "SELECT name FROM lab_work_calendar")),
        ("lab_reagent_item", await InTenantAsync(connection, tenantId, "SELECT name FROM lab_reagent_item")));

    [Fact]
    public async Task Dictionary_rows_written_in_one_tenant_are_not_visible_in_the_other()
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
}
