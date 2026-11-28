// Пробний повний імпорт РЕАЛЬНИХ файлів Онкоцентру в тимчасову тестову БД. Запускається лише якщо задано змінну середовища ONCO_EXPORT_DIR
// (каталог із 1_local_analyzer_services.json і 2_ehealth_lab_services.json); без неї тест нічого не робить. Файли в репозиторій не входять.
using MedLink.LIS.Api.Services.Integ.Onco;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class OncoRealFilesImportTests
{
    private readonly LisApiFactory _f;
    public OncoRealFilesImportTests(LisApiFactory f) => _f = f;

    [Fact]
    public async Task Real_export_imports_into_a_temporary_database_and_the_rerun_changes_nothing()
    {
        var dir = Environment.GetEnvironmentVariable("ONCO_EXPORT_DIR");
        if (string.IsNullOrWhiteSpace(dir)) return;
        var local = OncoPackage.ReadFile("local", Path.Combine(dir, "1_local_analyzer_services.json"));
        var eh = OncoPackage.ReadFile("ehealth", Path.Combine(dir, "2_ehealth_lab_services.json"));

        var dry = await _f.InTenantAsync(db => new OncoDictionaryImportService(db).RunAsync(local, eh, new OncoImportOptions { DryRun = true }));
        Assert.Equal("DONE", dry.Status);
        var first = await _f.InTenantAsync(db => new OncoDictionaryImportService(db).RunAsync(local, eh, new OncoImportOptions { DryRun = false }));
        Assert.Equal("DONE", first.Status);
        Assert.Equal(dry.Totals["tests"].Created, first.Totals["tests"].Created);
        Assert.Equal(dry.Totals["reference_layers"].Created, first.Totals["reference_layers"].Created);
        var counts = await _f.InTenantAsync(async db => new { Tests = await db.Tests.CountAsync(t => t.CreatedBy != ""), Layers = await db.ReferenceLayers.CountAsync(l => l.Source == OncoImportPlanner.Source), Profiles = await db.Profiles.CountAsync(), Items = await db.ProfileItems.CountAsync() });
        Console.WriteLine($"ONCO REAL IMPORT: {System.Text.Json.JsonSerializer.Serialize(first.Totals)} / in DB: {counts}");

        var again = await _f.InTenantAsync(db => new OncoDictionaryImportService(db).RunAsync(local, eh, new OncoImportOptions { DryRun = false }));
        Assert.Equal("DONE", again.Status);
        foreach (var (entity, t) in again.Totals) Assert.True(t.Created == 0 && t.Updated == 0, $"{entity}: повторний запуск створив {t.Created} / оновив {t.Updated}");
        Assert.Equal(counts.Layers, await _f.InTenantAsync(db => db.ReferenceLayers.CountAsync(l => l.Source == OncoImportPlanner.Source)));
    }
}
