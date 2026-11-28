// Консольний режим API для власника: dotnet run --project src/MedLink.LIS.Api -- --onco-import ...
// Читає JSON з указаних шляхів (не з репозиторію), працює в межах однієї організації, за замовчуванням лише повний пробний прогін.
using System.Text.Json;
using MedLink.LIS.Api.Data;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Api.Services.Integ.Onco;

public static class OncoImportCli
{
    public const string Flag = "--onco-import";

    public const string Usage = """
        Імпорт довідників Онкоцентру:
          dotnet run --project src/MedLink.LIS.Api -- --onco-import --local <1_local_analyzer_services.json> --ehealth <2_ehealth_lab_services.json>
              [--tenant <GUID організації>] [--apply] [--analyze-only] [--no-observation-tests] [--report <файл.json>]
        Без --apply виконується лише пробний прогін у транзакції з відкотом (dry-run). --analyze-only не звертається до БД.
        --tenant можна не вказувати, якщо в базі рівно одна організація.
        """;

    private static string? Arg(string[] args, string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        var localPath = Arg(args, "--local"); var ehPath = Arg(args, "--ehealth");
        if (localPath == null && ehPath == null) { Console.Error.WriteLine("Потрібен хоча б один із файлів --local / --ehealth.\n" + Usage); return 2; }
        var apply = args.Contains("--apply");
        var observation = !args.Contains("--no-observation-tests");
        OncoImportReport report;
        try
        {
            var local = localPath == null ? null : OncoPackage.ReadFile("local", localPath);
            var eh = ehPath == null ? null : OncoPackage.ReadFile("ehealth", ehPath);
            if (args.Contains("--analyze-only")) report = OncoDictionaryImportService.Analyze(local, eh, observation);
            else
            {
                using var scope = services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                var tenant = Arg(args, "--tenant");
                if (tenant == null)
                {
                    var all = await db.RunAsTenantEnumerationAsync(() => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsNoTracking(db.Tenants).Select(t => t.Id)));
                    if (all.Count != 1) { Console.Error.WriteLine($"В базі {all.Count} організацій — вкажіть --tenant <GUID>: {string.Join(", ", all)}"); return 2; }
                    tenant = all[0];
                }
                var svc = scope.ServiceProvider.GetRequiredService<OncoDictionaryImportService>();
                report = await db.RunAsTenantAsync(tenant, () => svc.RunAsync(local, eh, new OncoImportOptions { DryRun = !apply, ObservationTests = observation }));
            }
        }
        catch (Exception ex) when (ex is MedLink.LIS.Api.Infrastructure.LisException or IOException)
        {
            Console.Error.WriteLine("Помилка: " + ex.Message);
            return 1;
        }

        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        if (Arg(args, "--report") is { } path) { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!); File.WriteAllText(path, json, new System.Text.UTF8Encoding(false)); }
        Console.WriteLine($"Режим: {(report.Status == "ANALYZED" ? "аналіз без БД" : report.DryRun ? "ПРОБНИЙ ПРОГІН (відкат)" : "ЗАСТОСОВАНО")}; статус: {report.Status}");
        foreach (var (entity, t) in report.Totals)
            Console.WriteLine($"  {entity,-22} усього {t.Total,5}  створено {t.Created,5}  оновлено {t.Updated,4}  без змін {t.Unchanged,5}  чужі {t.Foreign,3}  відхилено {t.Rejected,4}  помилок {t.Errors,4}");
        foreach (var (k, n) in report.Details.OrderBy(x => x.Key)) Console.WriteLine($"  [{k}] {n}");
        foreach (var (k, n) in report.RejectReasons.OrderByDescending(x => x.Value)) Console.WriteLine($"  відхилено {n,5}: {k}");
        foreach (var w in report.Warnings.Take(30)) Console.WriteLine("  УВАГА: " + w);
        if (report.Status == "FAILED") Console.Error.WriteLine(string.Join("\n", report.Rows.Where(r => r.Action == "ERROR").Select(r => r.Reason)));
        return report.Status == "FAILED" ? 1 : 0;
    }
}
