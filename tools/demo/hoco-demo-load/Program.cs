using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HocoDemoLoad;

public static class Program
{
    public const string Mark = "ХОЦО-демо";

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var cs = Environment.GetEnvironmentVariable("HOCO_DEMO_PG");
        if (string.IsNullOrWhiteSpace(cs)) { Console.Error.WriteLine("Не задано HOCO_DEMO_PG (рядок підключення PostgreSQL)."); return 2; }
        return await HocoDemoTool.RunAsync(cs, args, Console.Out, Console.Error);
    }
}

public sealed record GenConfig(int Months, double Scale, int Seed, bool DryRun, DateTime? Now = null);

public static class HocoDemoTool
{
    public static string SnapshotPath()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "data", "hoco_snapshot.json");
        return File.Exists(path) ? path : Path.Combine(Directory.GetCurrentDirectory(), "data", "hoco_snapshot.json");
    }

    public static async Task<int> RunAsync(string connectionString, string[] args, TextWriter output, TextWriter error, DateTime? now = null)
    {
        var cmd = args.FirstOrDefault() ?? "status";
        string Arg(string name, string def) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : def; }
        bool Flag(string name) => args.Contains(name);

        var tenantId = Arg("--tenant", "");
        if (!Guid.TryParse(tenantId, out _)) { error.WriteLine("Вкажіть тенант ХОЦО: --tenant <uuid>."); return 2; }

        var opt = new DbContextOptionsBuilder<LisDbContext>().UseNpgsql(connectionString, o => o.CommandTimeout(300)).Options;
        await using var db = new LisDbContext(opt);
        db.ChangeTracker.AutoDetectChangesEnabled = false;

        if (cmd is "purge" or "neutralize" or "restore-analyzers" or "load" or "scenario" && !await HocoTenantOrNewAsync(db, tenantId))
        {
            error.WriteLine($"Тенант {tenantId} не є тенантом «{ClinicProfiles.HocoProfile.Caption}»: інструмент змінює лише тенант «{ClinicProfiles.HocoProfile.Caption}», який він створив.");
            return 3;
        }

        switch (cmd)
        {
            case "status":
                return await db.RunAsTenantAsync(tenantId, async () => { await StatusAsync(db, output); return 0; });
            case "purge":
                return await db.RunAsTenantAsync(tenantId, async () => { await PurgeAsync(db, output); await StatusAsync(db, output); return 0; });
            case "neutralize":
                return await db.RunAsTenantAsync(tenantId, () => Neutralize.RunAsync(db, Arg("--file", DefaultAnalyzersFile()), output));
            case "restore-analyzers":
                return await db.RunAsTenantAsync(tenantId, () => Neutralize.RestoreAsync(db, Arg("--file", DefaultAnalyzersFile()), output));
            case "scenario":
            {
                var snapshot = JsonDocument.Parse(await File.ReadAllTextAsync(SnapshotPath())).RootElement;
                return await db.RunAsTenantAsync(tenantId, () => new ScenarioSeed(db, snapshot, output, error).RunAsync(Flag("--reload"), now));
            }
            case "load":
            {
                var snapshot = JsonDocument.Parse(await File.ReadAllTextAsync(SnapshotPath())).RootElement;
                var cfg = new GenConfig(int.Parse(Arg("--months", "3")), double.Parse(Arg("--scale", "0.1"), System.Globalization.CultureInfo.InvariantCulture), int.Parse(Arg("--seed", "20261110")), Flag("--dry-run"), now);
                await EnsureTenantAsync(db, tenantId, output);
                return await db.RunAsTenantAsync(tenantId, async () =>
                {
                    var existing = await db.Orders.CountAsync();
                    if (existing > 0 && !Flag("--reload"))
                    {
                        output.WriteLine($"Уже завантажено ({existing} направлень у тенанті ХОЦО). Для повторного завантаження: --reload (спершу видаляє записи тенанта ХОЦО).");
                        await StatusAsync(db, output);
                        return 0;
                    }
                    if (existing > 0 && !cfg.DryRun) await PurgeAsync(db, output);
                    if (!cfg.DryRun) await new SettingsService(db, new AuditService(db, new CurrentEmployee())).ApplyProfileAsync(ClinicProfiles.Hoco);
                    await new Generator(db, snapshot, cfg, output).RunAsync();
                    if (!cfg.DryRun) await StatusAsync(db, output);
                    return 0;
                });
            }
            default:
                error.WriteLine("Команди: load | purge | status | neutralize | restore-analyzers | scenario (усі з --tenant <uuid>)");
                return 2;
        }
    }

    private static Task<bool> HocoTenantOrNewAsync(LisDbContext db, string tenantId) =>
        db.RunAsTenantAsync(tenantId, async () =>
        {
            var name = await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.Name).FirstOrDefaultAsync();
            return name == null || name == ClinicProfiles.HocoProfile.Caption;
        });

    private static string DefaultAnalyzersFile() =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "artifacts", "presentations", "hoco", "analyzers_before.json"));

    private static async Task EnsureTenantAsync(LisDbContext db, string tenantId, TextWriter output)
    {
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            if (await db.Tenants.AnyAsync(t => t.Id == tenantId)) return;
            db.Tenants.Add(new TnTenant { Id = tenantId, Name = ClinicProfiles.HocoProfile.Caption, Type = TenantTypes.Laboratory });
            db.TenantSettings.Add(new TnSettings { TenantId = tenantId });
            db.ChangeTracker.DetectChanges();
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            output.WriteLine($"Створено тенант «{ClinicProfiles.HocoProfile.Caption}» {tenantId}.");
        });
    }

    public static async Task<Dictionary<string, int>> CountsAsync(LisDbContext db) => new()
    {
        ["ord_patient"] = await db.Patients.CountAsync(),
        ["lab_analyzer"] = await db.Analyzers.CountAsync(),
        ["lab_test_definition"] = await db.Tests.CountAsync(),
        ["lab_reference_layer"] = await db.ReferenceLayers.CountAsync(),
        ["lab_test_profile"] = await db.Profiles.CountAsync(),
        ["lab_test_profile_item"] = await db.ProfileItems.CountAsync(),
        ["lab_order"] = await db.Orders.CountAsync(),
        ["lab_order_item"] = await db.OrderItems.CountAsync(),
        ["lab_order_sample"] = await db.Samples.CountAsync(),
        ["lab_order_test"] = await db.OrderTests.CountAsync(),
        ["lab_order_item_indicator"] = await db.OrderItemIndicators.CountAsync(),
        ["lab_test_result"] = await db.Results.CountAsync(),
        ["lab_panic_call"] = await db.PanicCalls.CountAsync(),
        ["ehe_incoming_medical_referral"] = await db.Referrals.CountAsync(),
        ["lab_analyzer_message"] = await db.AnalyzerMessages.CountAsync(),
        ["lab_conclusion_template"] = await db.ConclusionTemplates.CountAsync(),
        ["lab_report_conclusion"] = await db.ReportConclusions.CountAsync(),
        ["lab_ehealth_submission"] = await db.EhealthSubmissions.CountAsync(),
        ["ehe_outbox"] = await db.EhealthOutbox.CountAsync()
    };

    private static async Task StatusAsync(LisDbContext db, TextWriter output)
    {
        foreach (var (table, n) in await CountsAsync(db)) output.WriteLine($"{table,-28} {n,8}");
    }

    private static async Task PurgeAsync(LisDbContext db, TextWriter output)
    {
        output.WriteLine("Видалення записів тенанта ХОЦО…");
        async Task Delete(string table, Func<Task<int>> delete) => output.WriteLine($"  {table,-28} −{await delete()}");
        await Delete("ehe_outbox", () => db.EhealthOutbox.ExecuteDeleteAsync());
        await Delete("lab_ehealth_submission", () => db.EhealthSubmissions.ExecuteDeleteAsync());
        await Delete("lab_report_conclusion", () => db.ReportConclusions.ExecuteDeleteAsync());
        await Delete("lab_conclusion_template", () => db.ConclusionTemplates.ExecuteDeleteAsync());
        await Delete("lab_panic_call", () => db.PanicCalls.ExecuteDeleteAsync());
        await Delete("lab_test_result", () => db.Results.ExecuteDeleteAsync());
        await Delete("lab_order_item_indicator", () => db.OrderItemIndicators.ExecuteDeleteAsync());
        await Delete("lab_order_test", () => db.OrderTests.ExecuteDeleteAsync());
        await Delete("lab_order_sample", () => db.Samples.ExecuteDeleteAsync());
        await Delete("lab_order_item", () => db.OrderItems.ExecuteDeleteAsync());
        await Delete("lab_order", () => db.Orders.ExecuteDeleteAsync());
        await Delete("ehe_incoming_medical_referral", () => db.Referrals.ExecuteDeleteAsync());
        await Delete("lab_analyzer_message", () => db.AnalyzerMessages.ExecuteDeleteAsync());
        await Delete("lab_test_profile_item", () => db.ProfileItems.ExecuteDeleteAsync());
        await Delete("lab_test_profile", () => db.Profiles.ExecuteDeleteAsync());
        await Delete("lab_reference_layer", () => db.ReferenceLayers.ExecuteDeleteAsync());
        await Delete("lab_test_definition", () => db.Tests.ExecuteDeleteAsync());
        await Delete("lab_analyzer", () => db.Analyzers.ExecuteDeleteAsync());
        await Delete("ord_patient", () => db.Patients.ExecuteDeleteAsync());
    }
}
