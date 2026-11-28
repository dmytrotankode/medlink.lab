// Пакет 3.10 «Платформа»: обслуговування БД (копії, перевірка відновлення, цілісність, архів аудиту), версії й оновлення, звернення до підтримки,
// облік ліцензій і використання, моніторинг (сповіщення, метрики Prometheus), звірка парку приладів, боти підтримки, міграція з TerraLab
// (FR-TND-005/021/036/038/040/042/043, FR-GAP-073/074). Тести хвилі, адаптовані до фабрики feedback; усе фонове в тестах вимкнене.
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Services.Integ;
using MedLink.LIS.Api.Services.Notifications;
using MedLink.LIS.Api.Services.Platform;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Core.Protocols;
using MedLink.LabConnector.Cli;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net;
using Microsoft.AspNetCore.TestHost;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

// ------------------------------------------------------------------ PlatformApiTests
/// <summary>Підтримка перевизначень AddSettings / ConfigureExtraServices у фабриках пакета (спільна LisApiFactory дає ExtraSettings і ConfigureWebHost).</summary>
public abstract class PlatformFactoryBase : LisApiFactory
{
    protected virtual void AddSettings(IDictionary<string, string?> d) { }
    protected virtual void ConfigureExtraServices(IServiceCollection s) { }

    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings { get { var d = new Dictionary<string, string?>(); AddSettings(d); return d; } }

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(ConfigureExtraServices);
    }
}

/// <summary>Підміна SMTP: фіксує листи й за потреби імітує збій.</summary>
public sealed class PlatformSmtp : ISmtpTransport
{
    public List<System.Net.Mail.MailMessage> Sent { get; } = new();
    public Func<System.Net.Mail.MailMessage, Exception?>? Fail { get; set; }
    public Task SendAsync(NotifyEmailOptions options, System.Net.Mail.MailMessage message, CancellationToken ct)
    {
        var ex = Fail?.Invoke(message);
        if (ex != null) throw ex;
        lock (Sent) Sent.Add(message);
        return Task.CompletedTask;
    }
}

/// <summary>Фабрика з тимчасовими каталогами копій і пакетів, підміною SMTP і сервера оновлень.</summary>
public sealed class PlatformFactory : PlatformFactoryBase
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "lis-tnd-" + Guid.NewGuid().ToString("N"));
    public string BackupDir => Path.Combine(Root, "backups");
    public string UpdateDir => Path.Combine(Root, "updates");
    public PlatformSmtp Smtp { get; } = new();
    public FeedHttpFactory Feed { get; } = new();

    protected override void AddSettings(IDictionary<string, string?> d)
    {
        d["Lab:Maintenance:BackupDir"] = BackupDir;
        d["Lab:Updates:PackageDir"] = UpdateDir;
        d["Lab:Updates:FeedUrl"] = "https://updates.test/feed.json";
        d["Lab:Version"] = "4.0.0"; d["Lab:Maintenance:BackupRetention"] = "2";
        d["Notify:Email:Host"] = "smtp.test"; d["Notify:Email:From"] = "lab@example.org";
        d["Lab:Support:Email"] = "support@example.org"; d["Lab:Support:Phone"] = "+380 44 000-00-00"; d["Lab:Support:Telegram"] = "@medlink_support_bot";
        d["Lab:License:Tracking"] = "true"; d["Lab:License:MaxUsers"] = "1"; d["Lab:License:MaxConnections"] = "5"; d["Lab:License:MaxAnalyzers"] = "15";
    }

    protected override void ConfigureExtraServices(IServiceCollection s)
    {
        s.AddSingleton<ISmtpTransport>(Smtp);
        var original = s.LastOrDefault(x => x.ServiceType == typeof(IHttpClientFactory));
        s.AddSingleton<IHttpClientFactory>(sp =>
        {
            if (Feed.Inner == null && original?.ImplementationFactory != null) Feed.Inner = (IHttpClientFactory)original.ImplementationFactory(sp);
            return Feed;
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { if (Directory.Exists(Root)) Directory.Delete(Root, true); } catch { /* тимчасовий каталог */ }
    }
}

/// <summary>Підміна сервера оновлень: відповіді за адресою; решта клієнтів — справжні.</summary>
public sealed class FeedHttpFactory : IHttpClientFactory
{
    public Dictionary<string, byte[]> Responses { get; } = new();
    public IHttpClientFactory? Inner { get; set; }
    public HttpClient CreateClient(string name) => name == SystemUpdateService.FeedClientName || Inner == null ? new HttpClient(new Handler(this)) : Inner.CreateClient(name);

    private sealed class Handler : HttpMessageHandler
    {
        private readonly FeedHttpFactory _f;
        public Handler(FeedHttpFactory f) => _f = f;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(_f.Responses.TryGetValue(request.RequestUri!.ToString(), out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}

[Collection("api")]
public class PlatformApiTests : IClassFixture<PlatformFactory>
{
    private const string Sys = "/api/v1/lab/system";
    private const string Sup = "/api/v1/lab/support";
    private readonly PlatformFactory _f;
    public PlatformApiTests(PlatformFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private HttpClient Registrar => _f.As(DemoDataSeeder.Registrar);
    private static Task<JsonNode> Json(HttpResponseMessage r) => LabFlow.Json(r);
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static async Task Problem(HttpResponseMessage r, HttpStatusCode status, string? code = null)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"очікувано {(int)status}, отримано {(int)r.StatusCode}: {text}");
        if (code != null) Assert.Contains($"\"code\":\"{code}\"", text.Replace(" ", ""));
    }

    private async Task<JsonNode> NewBackup(string? note = null) => await Json(await Admin.PostAsJsonAsync($"{Sys}/db/backups", new { note }));

    private static (string zip, string sha) Package(string version, string[]? changes = null, string? minVersion = null)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        using (var w = new StreamWriter(zip.CreateEntry("update.json").Open()))
            w.Write(new JsonObject { ["version"] = version, ["releaseDate"] = "2026-12-01", ["minVersion"] = minVersion, ["changes"] = new JsonArray((changes ?? new[] { "Зміна " + version }).Select(c => (JsonNode?)JsonValue.Create(c)).ToArray()) }.ToJsonString());
        var bytes = ms.ToArray();
        return (Convert.ToBase64String(bytes), Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }

    private string PutPackage(string name, string version, string[]? changes = null, string? minVersion = null)
    {
        Directory.CreateDirectory(_f.UpdateDir);
        var (b64, sha) = Package(version, changes, minVersion);
        File.WriteAllBytes(Path.Combine(_f.UpdateDir, name), Convert.FromBase64String(b64));
        return sha;
    }

    private async Task CancelPendingAsync()
    {
        if (File.Exists(Path.Combine(_f.UpdateDir, "pending", "apply.json"))) await Admin.PostAsync($"{Sys}/updates/cancel", null);
    }

    private async Task<T> InTenant<T>(Func<LisDbContext, Task<T>> action) => await _f.InTenantAsync(action);

    // ------------------------------------------------------------------ FR-TND-005

    [Fact]
    public async Task Backup_on_demand_appears_in_list_and_restore_verification_reports_tables_and_rows()
    {
        // багаторядковий текст з лапками перевіряє підрахунок рядків CSV
        await Json(await Tech.PostAsJsonAsync("/api/v1/lab/nonconformities", new { stage = "ANALYTICAL", severity = "LOW", source = "OTHER", description = "Рядок 1\nРядок 2 з \"лапками\"\n\nРядок 4" }));
        var backup = await NewBackup("перед тестом");
        var id = S(backup["id"]);
        Assert.Equal("OK", S(backup["status"]));
        Assert.Equal("MANUAL", S(backup["kind"]));
        Assert.True(backup["tableCount"]!.GetValue<int>() > 50);
        Assert.True(backup["rowCount"]!.GetValue<long>() > 0);
        Assert.Equal(64, S(backup["sha256"]).Length);

        var list = await Json(await Admin.GetAsync($"{Sys}/db/backups"));
        Assert.Contains(list["items"]!.AsArray(), x => S(x!["id"]) == id);

        // архів містить маніфест, а кількість рядків таблиці в ньому дорівнює кількості в БД
        var zipBytes = await (await Admin.GetAsync($"{Sys}/db/backups/{id}/download")).Content.ReadAsByteArrayAsync();
        using (var zip = new ZipArchive(new MemoryStream(zipBytes)))
        {
            var manifest = JsonNode.Parse(new StreamReader(zip.GetEntry("manifest.json")!.Open()).ReadToEnd())!;
            var nc = manifest["tables"]!.AsArray().Single(t => S(t!["name"]) == "lab_nonconformity");
            Assert.Equal(await InTenant(db => db.Nonconformities.CountAsync()), nc!["rows"]!.GetValue<int>());
            Assert.NotNull(zip.GetEntry("lab_order.csv"));
            Assert.Contains("Рядок 2 з \"\"лапками\"\"", new StreamReader(zip.GetEntry("lab_nonconformity.csv")!.Open()).ReadToEnd());
        }

        var verify = await Json(await Admin.PostAsync($"{Sys}/db/backups/{id}/verify", null));
        Assert.True(verify["ok"]!.GetValue<bool>(), verify.ToJsonString());
        Assert.Equal(backup["tableCount"]!.GetValue<int>(), verify["tables"]!.GetValue<int>());
        Assert.Equal(backup["rowCount"]!.GetValue<long>(), verify["rows"]!.GetValue<long>());
        var after = (await Json(await Admin.GetAsync($"{Sys}/db/backups")))["items"]!.AsArray().Single(x => S(x!["id"]) == id)!;
        Assert.Equal("OK", S(after["verifyStatus"]));
        Assert.NotNull(after["verifiedAt"]);

        // дії журналюються
        Assert.True(await InTenant(db => db.AuditLog.AnyAsync(a => a.Action == "DB_BACKUP" && a.EntityId == id)));
        Assert.True(await InTenant(db => db.AuditLog.AnyAsync(a => a.Action == "DB_BACKUP_VERIFY" && a.EntityId == id)));
    }

    [Fact]
    public async Task Verification_detects_tampered_and_missing_backup_files()
    {
        var backup = await NewBackup();
        var id = S(backup["id"]);
        var path = Path.Combine(_f.BackupDir, _f.TenantId, S(backup["fileName"]));
        await File.AppendAllTextAsync(path, "x");
        var tampered = await Json(await Admin.PostAsync($"{Sys}/db/backups/{id}/verify", null));
        Assert.False(tampered["ok"]!.GetValue<bool>());
        Assert.Contains("Контрольна сума", S(tampered["problems"]![0]));

        File.Delete(path);
        var missing = await Json(await Admin.PostAsync($"{Sys}/db/backups/{id}/verify", null));
        Assert.False(missing["ok"]!.GetValue<bool>());
        Assert.Contains("відсутній", S(missing["problems"]![0]));
        Assert.Equal("FAILED", S((await Json(await Admin.GetAsync($"{Sys}/db/backups")))["items"]!.AsArray().Single(x => S(x!["id"]) == id)!["verifyStatus"]));
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"{Sys}/db/backups/{id}/download")).StatusCode);

        // видалення запису з переліку
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Sys}/db/backups/{id}")).StatusCode);
        Assert.DoesNotContain((await Json(await Admin.GetAsync($"{Sys}/db/backups")))["items"]!.AsArray(), x => S(x!["id"]) == id);
    }

    [Fact]
    public async Task Maintenance_is_admin_only()
    {
        await Problem(await Doctor.PostAsync($"{Sys}/db/backups", null), HttpStatusCode.Forbidden);
        await Problem(await Tech.PostAsync($"{Sys}/db/integrity", null), HttpStatusCode.Forbidden);
        await Problem(await Doctor.GetAsync($"{Sys}/db/table-sizes"), HttpStatusCode.Forbidden);
        await Problem(await Doctor.GetAsync($"{Sys}/licensing"), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Integrity_check_is_clean_on_healthy_database()
    {
        var clean = await Json(await Admin.PostAsync($"{Sys}/db/integrity", null));
        Assert.True(clean["ok"]!.GetValue<bool>(), clean.ToJsonString());
        Assert.True(clean["checkedForeignKeys"]!.GetValue<int>() > 100);

    }

    [Fact]
    public async Task Table_sizes_and_vacuum_work_and_vacuum_validates_mode()
    {
        var sizes = await Json(await Admin.GetAsync($"{Sys}/db/table-sizes"));
        Assert.True(sizes["databaseBytes"]!.GetValue<long>() > 1_000_000);
        var order = sizes["items"]!.AsArray().Single(x => S(x!["table"]) == "lab_order")!;
        Assert.True(order["totalBytes"]!.GetValue<long>() > 0);
        Assert.True(sizes["tables"]!.GetValue<int>() > 100);

        var vacuum = await Json(await Admin.PostAsJsonAsync($"{Sys}/db/vacuum", new { mode = "ANALYZE" }));
        Assert.Equal("ANALYZE", S(vacuum["mode"]));
        Assert.True(vacuum["tables"]!.GetValue<int>() > 100);
        Assert.Equal("VACUUM_ANALYZE", S((await Json(await Admin.PostAsync($"{Sys}/db/vacuum", null)))["mode"]));
        await Problem(await Admin.PostAsJsonAsync($"{Sys}/db/vacuum", new { mode = "FULL" }), HttpStatusCode.BadRequest);
        Assert.True(await InTenant(db => db.AuditLog.AnyAsync(a => a.Action == "DB_VACUUM")));
    }

    [Fact]
    public async Task Archive_moves_old_audit_rows_to_archive_and_keeps_recent_ones()
    {
        var old = DateTime.UtcNow.AddYears(-8);
        var oldIds = new[] { Guid.NewGuid().ToString(), Guid.NewGuid().ToString() };
        var recentId = Guid.NewGuid().ToString();
        await InTenant(async db =>
        {
            foreach (var id in oldIds) db.AuditLog.Add(new LabAuditLog { Id = id, Action = "TEST_OLD", Entity = "test", At = old, Comment = "archive-test" });
            db.AuditLog.Add(new LabAuditLog { Id = recentId, Action = "TEST_RECENT", Entity = "test", At = DateTime.UtcNow.AddDays(-1), Comment = "archive-test" });
            return await db.SaveChangesAsync();
        });

        await Problem(await Admin.PostAsJsonAsync($"{Sys}/db/archive", new { years = 0 }), HttpStatusCode.BadRequest);
        var result = await Json(await Admin.PostAsJsonAsync($"{Sys}/db/archive", new { years = 5 }));
        Assert.True(result["moved"]!.GetValue<int>() >= 2);
        Assert.Equal(result["moved"]!.GetValue<int>(), result["removed"]!.GetValue<int>());

        Assert.Equal(0, await InTenant(db => db.AuditLog.CountAsync(a => oldIds.Contains(a.Id))));
        Assert.Equal(2, await InTenant(db => db.AuditLogArchive.CountAsync(a => oldIds.Contains(a.Id))));
        Assert.Equal(1, await InTenant(db => db.AuditLog.CountAsync(a => a.Id == recentId)));
        Assert.Equal("archive-test", await InTenant(db => db.AuditLogArchive.Where(a => a.Id == oldIds[0]).Select(a => a.Comment).SingleAsync()));

        // повторне архівування нічого не переносить; дія записана в аудит
        Assert.Equal(0, (await Json(await Admin.PostAsJsonAsync($"{Sys}/db/archive", new { years = 5 })))["moved"]!.GetValue<int>());
        Assert.True(await InTenant(db => db.AuditLog.AnyAsync(a => a.Action == "DB_ARCHIVE")));
    }

    [Fact]
    public async Task Scheduled_backup_runs_only_when_due_and_retention_keeps_latest_files()
    {
        var config = _f.Services.GetRequiredService<IConfiguration>();
        try
        {
            config["Lab:Maintenance:BackupIntervalHours"] = "0";
            Assert.Equal(0, await WithService<DbMaintenanceService, int>(s => s.RunScheduledAsync())); // розклад вимкнено
            await InTenant(db => db.DbBackups.ExecuteDeleteAsync());

            config["Lab:Maintenance:BackupIntervalHours"] = "24";
            Assert.Equal(1, await WithService<DbMaintenanceService, int>(s => s.RunScheduledAsync())); // копії ще немає — створюється
            Assert.Equal(0, await WithService<DbMaintenanceService, int>(s => s.RunScheduledAsync())); // свіжа копія є — не створюється
            var first = await InTenant(db => db.DbBackups.SingleAsync(b => b.Kind == "SCHEDULED"));
            Assert.Equal("OK", first.Status);

            // зберігання: у тестовій конфігурації лишаються 2 останні копії за розкладом, файл найстарішої видаляється
            for (var i = 0; i < 2; i++) await WithService<DbMaintenanceService, LabDbBackup>(s => s.CreateBackupAsync(DbBackupKinds.Scheduled, "за розкладом"));
            var kept = await InTenant(db => db.DbBackups.Where(b => b.Kind == "SCHEDULED").OrderBy(b => b.CreatedOn).ToListAsync());
            Assert.Equal(2, kept.Count);
            Assert.DoesNotContain(kept, b => b.Id == first.Id);
            Assert.False(File.Exists(Path.Combine(_f.BackupDir, _f.TenantId, first.FileName)));
            Assert.All(kept, b => Assert.True(File.Exists(Path.Combine(_f.BackupDir, _f.TenantId, b.FileName))));
        }
        finally { config["Lab:Maintenance:BackupIntervalHours"] = "0"; }
    }

    private async Task<TResult> WithService<TSvc, TResult>(Func<TSvc, Task<TResult>> action) where TSvc : notnull
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(_f.TenantId, () => action(scope.ServiceProvider.GetRequiredService<TSvc>()));
    }

    // ------------------------------------------------------------------ FR-TND-021

    [Fact]
    public void Version_comparison_handles_numeric_parts_and_suffixes()
    {
        Assert.True(AppVersion.Compare("4.10.0", "4.9.9") > 0);
        Assert.True(AppVersion.Compare("4.0.0", "4.0.0-rc1") > 0);
        Assert.Equal(0, AppVersion.Compare("4.0", "4.0.0"));
        Assert.True(AppVersion.Compare("4.0.1", "4.1.0") < 0);
        Assert.True(AppVersion.IsValid("4.1.0-rc.1"));
        Assert.False(AppVersion.IsValid("v4"));
    }

    [Fact]
    public async Task Version_screen_shows_current_version_changes_and_migrations()
    {
        var v = await Json(await Admin.GetAsync($"{Sys}/version"));
        Assert.Equal("4.0.0", S(v["version"]));
        Assert.True(v["appliedMigrations"]!.GetValue<int>() >= 10);
        Assert.Empty(v["pendingMigrations"]!.AsArray());
        Assert.Contains(v["changes"]!.AsArray(), c => S(c!["version"]) == "4.0.0" && c["items"]!.AsArray().Count > 0);
        Assert.True(v["feedConfigured"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Update_from_local_package_stages_with_backup_then_startup_records_applied_and_data_survive()
    {
        var sha = PutPackage("medlink-lis-4.2.0.zip", "4.2.0", new[] { "Нова функція A", "Виправлення B" });
        PutPackage("medlink-lis-3.0.0.zip", "3.0.0");
        PutPackage("medlink-lis-9.0.0.zip", "9.0.0", minVersion: "8.0.0");
        try
        {
            var check = await Json(await Admin.PostAsync($"{Sys}/updates/check", null));
            Assert.True(check["updateAvailable"]!.GetValue<bool>());
            Assert.Equal("9.0.0", S(check["latest"]!["version"]));
            Assert.DoesNotContain(check["available"]!.AsArray(), p => S(p!["version"]) == "3.0.0"); // старішу версію не пропонуємо
            var local = check["available"]!.AsArray().Single(p => S(p!["version"]) == "4.2.0")!;
            Assert.Equal(sha, S(local["sha256"]));
            Assert.Equal("Виправлення B", S(local["changes"]![1]));

            // пакет не новіший і пакет із вищою мінімальною версією відхиляються
            await Problem(await Admin.PostAsJsonAsync($"{Sys}/updates/install", new { packageName = "medlink-lis-3.0.0.zip" }), HttpStatusCode.Conflict, "UPDATE_NOT_NEWER");
            await Problem(await Admin.PostAsJsonAsync($"{Sys}/updates/install", new { packageName = "medlink-lis-9.0.0.zip" }), HttpStatusCode.Conflict, "UPDATE_MIN_VERSION");
            await Problem(await Admin.PostAsJsonAsync($"{Sys}/updates/install", new { packageName = "../etc/passwd" }), HttpStatusCode.BadRequest);
            await Problem(await Admin.PostAsJsonAsync($"{Sys}/updates/install", new { packageName = "missing.zip" }), HttpStatusCode.NotFound);
            await Problem(await Doctor.PostAsync($"{Sys}/updates/check", null), HttpStatusCode.Forbidden);

            // шаблон висновку, який має пережити оновлення
            var templateCode = "UPD" + Guid.NewGuid().ToString("N")[..6];
            await InTenant(async db => { db.ConclusionTemplates.Add(new LabConclusionTemplate { Code = templateCode, Name = "Шаблон до оновлення", Text = "Текст" }); return await db.SaveChangesAsync(); });

            var staged = await Json(await Admin.PostAsJsonAsync($"{Sys}/updates/install", new { packageName = "medlink-lis-4.2.0.zip" }));
            Assert.True(staged["staged"]!.GetValue<bool>());
            Assert.Equal("STAGED", S(staged["update"]!["kind"]));
            Assert.Equal("PRE_UPDATE", S(staged["backup"]!["kind"]));
            Assert.Equal("OK", S(staged["backup"]!["status"]));
            var pending = JsonNode.Parse(File.ReadAllText(Path.Combine(_f.UpdateDir, "pending", "apply.json")))!;
            Assert.Equal("4.2.0", S(pending["version"]));
            Assert.Equal(sha, S(pending["sha256"]));
            Assert.Equal(S(staged["backup"]!["id"]), S(pending["backupId"]));
            await Problem(await Admin.PostAsJsonAsync($"{Sys}/updates/install", new { packageName = "medlink-lis-4.2.0.zip" }), HttpStatusCode.Conflict, "UPDATE_ALREADY_STAGED");

            // «перезапуск» з новою версією: запис застосування з порівнянням даних
            var applied = await WithService<SystemUpdateService, LabSystemUpdate?>(s => s.RecordStartupAsync("4.2.0"));
            Assert.NotNull(applied);
            Assert.Equal("APPLIED", applied!.Kind);
            Assert.Equal("4.0.0", applied.FromVersion);
            Assert.Equal("4.2.0", applied.ToVersion);
            Assert.True(applied.DataPreserved);
            Assert.Equal(S(staged["backup"]!["id"]), applied.BackupId);
            Assert.Contains("Нова функція A", applied.ChangesText);
            Assert.False(File.Exists(Path.Combine(_f.UpdateDir, "pending", "apply.json")));
            Assert.True(await InTenant(db => db.ConclusionTemplates.AnyAsync(t => t.Code == templateCode)));

            // повторний старт тієї ж версії запису не додає
            Assert.Null(await WithService<SystemUpdateService, LabSystemUpdate?>(s => s.RecordStartupAsync("4.2.0")));

            var journal = await Json(await Admin.GetAsync($"{Sys}/updates?pageSize=100"));
            var kinds = journal["items"]!.AsArray().Select(x => S(x!["kind"])).ToList();
            Assert.Contains("CHECK", kinds);
            Assert.Contains("STAGED", kinds);
            Assert.Contains("APPLIED", kinds);
            Assert.Single((await Json(await Admin.GetAsync($"{Sys}/updates?kind=APPLIED")))["items"]!.AsArray(), x => S(x!["toVersion"]) == "4.2.0");
        }
        finally { await CancelPendingAsync(); }
    }

    [Fact]
    public async Task Startup_record_flags_data_loss_and_cancel_clears_staged_update()
    {
        PutPackage("medlink-lis-5.0.0.zip", "5.0.0");
        try
        {
            var code = "LOSS" + Guid.NewGuid().ToString("N")[..6];
            await InTenant(async db => { db.ConclusionTemplates.Add(new LabConclusionTemplate { Code = code, Name = "Зникне", Text = "Текст" }); return await db.SaveChangesAsync(); });
            await Json(await Admin.PostAsJsonAsync($"{Sys}/updates/install", new { packageName = "medlink-lis-5.0.0.zip" }));
            await InTenant(db => db.ConclusionTemplates.Where(t => t.Code == code).ExecuteDeleteAsync());
            var applied = await WithService<SystemUpdateService, LabSystemUpdate?>(s => s.RecordStartupAsync("5.0.0"));
            Assert.False(applied!.DataPreserved);
            Assert.Contains("зменшилась", applied.Message);

            PutPackage("medlink-lis-5.1.0.zip", "5.1.0");
            await Json(await Admin.PostAsJsonAsync($"{Sys}/updates/install", new { packageName = "medlink-lis-5.1.0.zip" }));
            await Json(await Admin.PostAsync($"{Sys}/updates/cancel", null));
            Assert.False(File.Exists(Path.Combine(_f.UpdateDir, "pending", "apply.json")));
            Assert.Contains((await Json(await Admin.GetAsync($"{Sys}/updates?kind=FAILED")))["items"]!.AsArray(), x => S(x!["toVersion"]) == "5.1.0" && S(x["message"]).Contains("скасовано"));
            await Problem(await Admin.PostAsync($"{Sys}/updates/cancel", null), HttpStatusCode.NotFound);
        }
        finally { await CancelPendingAsync(); }
    }

    [Fact]
    public async Task Update_server_feed_is_checked_and_package_is_downloaded_with_checksum_verification()
    {
        var (b64, sha) = Package("6.0.0", new[] { "З сервера оновлень" });
        var bytes = Convert.FromBase64String(b64);
        var (badB64, _) = Package("6.0.1");
        _f.Feed.Responses["https://updates.test/files/medlink-lis-6.0.0.zip"] = bytes;
        _f.Feed.Responses["https://updates.test/files/medlink-lis-6.0.1.zip"] = Convert.FromBase64String(badB64);
        _f.Feed.Responses["https://updates.test/feed.json"] = Encoding.UTF8.GetBytes(new JsonObject
        {
            ["versions"] = new JsonArray(
                new JsonObject { ["version"] = "6.0.0", ["package"] = "medlink-lis-6.0.0.zip", ["sha256"] = sha, ["url"] = "https://updates.test/files/medlink-lis-6.0.0.zip", ["changes"] = new JsonArray("З сервера оновлень") },
                new JsonObject { ["version"] = "6.0.1", ["package"] = "medlink-lis-6.0.1.zip", ["sha256"] = new string('0', 64), ["url"] = "https://updates.test/files/medlink-lis-6.0.1.zip" })
        }.ToJsonString());
        try
        {
            var check = await Json(await Admin.PostAsync($"{Sys}/updates/check", null));
            Assert.Equal(2, check["feedPackages"]!.GetValue<int>());
            var feedEntry = check["available"]!.AsArray().Single(p => S(p!["version"]) == "6.0.0")!;
            Assert.Equal("FEED", S(feedEntry["source"]));
            Assert.False(feedEntry["downloaded"]!.GetValue<bool>());

            // невірна контрольна сума: пакет не зберігається, у журналі — помилка
            await Problem(await Admin.PostAsJsonAsync($"{Sys}/updates/install", new { version = "6.0.1" }), HttpStatusCode.Conflict, "UPDATE_CHECKSUM_MISMATCH");
            Assert.False(File.Exists(Path.Combine(_f.UpdateDir, "medlink-lis-6.0.1.zip")));
            Assert.Contains((await Json(await Admin.GetAsync($"{Sys}/updates?kind=FAILED")))["items"]!.AsArray(), x => S(x!["toVersion"]) == "6.0.1");

            var staged = await Json(await Admin.PostAsJsonAsync($"{Sys}/updates/install", new { version = "6.0.0" }));
            Assert.Equal("FEED", S(staged["update"]!["source"]));
            Assert.Equal(sha, Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(_f.UpdateDir, "medlink-lis-6.0.0.zip")))).ToLowerInvariant());
        }
        finally { await CancelPendingAsync(); }
    }

    // ------------------------------------------------------------------ FR-TND-036

    [Fact]
    public async Task Support_request_gets_number_status_service_data_and_is_emailed_to_support()
    {
        var info = await Json(await Tech.GetAsync($"{Sup}/info"));
        Assert.Equal(2, info["regulation"]!["urgentHours"]!.GetValue<int>());
        Assert.Equal(5, info["regulation"]!["plannedWorkdays"]!.GetValue<int>());
        Assert.Equal("@medlink_support_bot", S(info["channels"]!["telegram"]));

        _f.Smtp.Sent.Clear();
        var created = await Json(await Tech.PostAsJsonAsync($"{Sup}/requests", new
        {
            subject = "Не друкується етикетка", description = "Етикетка 40x25 не виходить на принтер Zebra після реєстрації направлення.", severity = "URGENT",
            browser = "Chrome 130", recentErrors = "TypeError: x is undefined (OrderCard.vue:120)", phone = "+380501112233", contactEmail = "tech@lab.example", page = "/laboratory/phlebotomy"
        }));
        var id = S(created["id"]);
        Assert.StartsWith("SUP-", S(created["number"]));
        Assert.Equal("NEW", S(created["status"]));
        Assert.Equal("URGENT", S(created["severity"]));
        Assert.Equal("4.0.0", S(created["appVersion"]));
        Assert.Equal("Chrome 130", S(created["browser"]));
        Assert.Equal(DemoDataSeeder.Technician, S(created["authorId"]));
        var due = created["responseDueAt"]!.GetValue<DateTime>();
        Assert.InRange((due - DateTime.UtcNow).TotalMinutes, 118, 121); // екстрене — 2 години
        Assert.Equal("SENT", S(created["deliveryStatus"]));

        var mail = Assert.Single(_f.Smtp.Sent);
        Assert.Equal("support@example.org", mail.To[0].Address);
        Assert.Contains(S(created["number"]), mail.Subject);
        Assert.Contains("ЕКСТРЕНЕ", mail.Body);
        Assert.Contains("4.0.0", mail.Body);
        Assert.Contains("TypeError: x is undefined", mail.Body);
        Assert.Contains("/laboratory/phlebotomy", mail.Body);

        // планове: строк — п'ять робочих днів
        var planned = await Json(await Tech.PostAsJsonAsync($"{Sup}/requests", new { subject = "Питання щодо звіту", description = "Як налаштувати щоденний звіт навантаження?" }));
        Assert.Equal("PLANNED", S(planned["severity"]));
        Assert.True((planned["responseDueAt"]!.GetValue<DateTime>() - DateTime.UtcNow).TotalDays >= 4.9);
        Assert.NotEqual(S(created["number"]), S(planned["number"]));

        // автор бачить своє, стороннього звернення — не бачить; адміністратор — усі
        Assert.Contains((await Json(await Tech.GetAsync($"{Sup}/requests")))["items"]!.AsArray(), x => S(x!["id"]) == id);
        Assert.DoesNotContain((await Json(await Registrar.GetAsync($"{Sup}/requests")))["items"]!.AsArray(), x => S(x!["id"]) == id);
        await Problem(await Registrar.GetAsync($"{Sup}/requests/{id}"), HttpStatusCode.NotFound);
        Assert.Contains((await Json(await Admin.GetAsync($"{Sup}/requests?status=NEW")))["items"]!.AsArray(), x => S(x!["id"]) == id);

        // зміна стану — лише адміністратор; відповідь фіксує час реакції
        await Problem(await Tech.PutAsJsonAsync($"{Sup}/requests/{id}/status", new { status = "CLOSED" }), HttpStatusCode.Forbidden);
        await Problem(await Admin.PutAsJsonAsync($"{Sup}/requests/{id}/status", new { status = "DONE" }), HttpStatusCode.BadRequest);
        var inProgress = await Json(await Admin.PutAsJsonAsync($"{Sup}/requests/{id}/status", new { status = "IN_PROGRESS", note = "Прийнято інженером підтримки" }));
        Assert.Equal("IN_PROGRESS", S(inProgress["status"]));
        Assert.NotNull(inProgress["respondedAt"]);
        Assert.Equal("Прийнято інженером підтримки", S((await Json(await Tech.GetAsync($"{Sup}/requests/{id}")))["supportNote"]));
        Assert.NotNull((await Json(await Admin.PutAsJsonAsync($"{Sup}/requests/{id}/status", new { status = "RESOLVED" })))["closedAt"]);
    }

    [Fact]
    public async Task Support_request_is_saved_even_when_email_fails_and_input_is_validated()
    {
        _f.Smtp.Fail = _ => new InvalidOperationException("SMTP недоступний");
        try
        {
            var created = await Json(await Tech.PostAsJsonAsync($"{Sup}/requests", new { subject = "Збій пошти", description = "Перевірка збереження звернення при недоступній пошті." }));
            Assert.Equal("FAILED", S(created["deliveryStatus"]));
            Assert.Contains("SMTP", S(created["deliveryError"]));
            Assert.Contains((await Json(await Tech.GetAsync($"{Sup}/requests")))["items"]!.AsArray(), x => S(x!["id"]) == S(created["id"]));
        }
        finally { _f.Smtp.Fail = null; }
        await Problem(await Tech.PostAsJsonAsync($"{Sup}/requests", new { subject = "ab", description = "Достатньо довгий опис проблеми" }), HttpStatusCode.BadRequest);
        await Problem(await Tech.PostAsJsonAsync($"{Sup}/requests", new { subject = "Тема", description = "коротко" }), HttpStatusCode.BadRequest);
        await Problem(await Tech.PostAsJsonAsync($"{Sup}/requests", new { subject = "Тема", description = "Достатньо довгий опис проблеми", severity = "HIGH" }), HttpStatusCode.BadRequest);
        await Problem(await Tech.PostAsJsonAsync($"{Sup}/requests", new { subject = "Тема", description = "Достатньо довгий опис проблеми", contactEmail = "not-an-email" }), HttpStatusCode.BadRequest);
    }

    // ------------------------------------------------------------------ FR-TND-038

    [Fact]
    public async Task Thirty_concurrent_sessions_are_all_served_counted_and_never_blocked_by_contract_limits()
    {
        // договірний ліміт у тестовій конфігурації — 5 підключень і 1 користувач: ЛІС лише попереджає, але не блокує
        var tasks = Enumerable.Range(0, 30).Select(async i =>
        {
            var client = _f.As(DemoDataSeeder.Admin);
            client.DefaultRequestHeaders.Add("X-Session-Id", "session-" + i);
            return (await client.GetAsync("/api/v1/lab/context/me")).StatusCode;
        }).ToArray();
        var codes = await Task.WhenAll(tasks);
        Assert.All(codes, c => Assert.Equal(HttpStatusCode.OK, c));

        var lic = await Json(await Admin.GetAsync($"{Sys}/licensing"));
        Assert.False(lic["technicalLimits"]!.GetValue<bool>());
        Assert.True(lic["usage"]!["concurrentNow"]!.GetValue<int>() >= 30);
        Assert.True(lic["usage"]!["peakToday"]!.GetValue<int>() >= 30);
        Assert.True(lic["usage"]!["registeredUsers"]!.GetValue<int>() >= 6);
        Assert.True(lic["usage"]!["activeAnalyzers"]!.GetValue<int>() >= 1);
        Assert.Equal(5, lic["contract"]!["maxConnections"]!.GetValue<int>());
        Assert.Contains(lic["warnings"]!.AsArray(), w => S(w).Contains("підключень"));
        Assert.Contains(lic["warnings"]!.AsArray(), w => S(w).Contains("співробітників"));

        // добовий пік збережено в БД
        var row = await InTenant(db => db.UsageDaily.AsNoTracking().SingleAsync(u => u.Day == DateTime.UtcNow.Date));
        Assert.True(row.PeakConcurrent >= 30);
        Assert.True(row.Requests >= 30);
        Assert.Contains(lic["daily"]!.AsArray(), d => d!["peakConcurrent"]!.GetValue<int>() >= 30);
    }

    [Fact]
    public void Usage_tracker_counts_distinct_sessions_in_window_and_forgets_expired_ones()
    {
        var clock = new ManualClock();
        var tracker = new UsageTracker(clock, new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Lab:License:SessionWindowMinutes"] = "10" }).Build());
        for (var i = 0; i < 40; i++) tracker.Touch("t1", "u" + (i % 7), "s" + i);
        tracker.Touch("t1", "u0", "s0"); // повторний запит того самого сеансу
        Assert.Equal(40, tracker.Current("t1"));
        Assert.Equal(0, tracker.Current("t2")); // організації не змішуються
        Assert.Equal(40, tracker.Today("t1")!.Value.peak);
        Assert.Equal(7, tracker.Today("t1")!.Value.users);

        clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(0, tracker.Current("t1"));
        Assert.Equal(40, tracker.Today("t1")!.Value.peak); // пік дня зберігається
    }
}

// ------------------------------------------------------------------ MonitoringApiTests
public class MonitoringApiTests : IClassFixture<PlatformFactory>, IDisposable
{
    private readonly PlatformFactory _f;
    private readonly MonitoringOptions _o;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lis-mon-" + Guid.NewGuid().ToString("N"));
    private readonly (int Buffer, string? Emails, string? Token, string? Dir) _saved;

    public MonitoringApiTests(PlatformFactory f)
    {
        _f = f;
        _o = f.Services.GetRequiredService<MonitoringOptions>();
        _saved = (_o.BufferThreshold, _o.AlertEmails, _o.MetricsToken, _o.BackupStatusDir);
        _o.AlertEmails = "admin@lab.test"; _o.BufferThreshold = 50; _o.MetricsToken = "metrics-token-123"; _o.BackupStatusDir = null;
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        (_o.BufferThreshold, _o.AlertEmails, _o.MetricsToken, _o.BackupStatusDir) = _saved;
        try { Directory.Delete(_dir, true); } catch { /* тимчасовий каталог */ }
    }

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    private static async Task<JsonNode> J(HttpResponseMessage r)
    {
        var t = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {t}");
        return JsonNode.Parse(t)!;
    }

    private async Task Heartbeat(string apiKey, int buffered, params (string Id, bool Connected)[] analyzers)
        => Assert.True((await ConnectorClient(_f, apiKey).PostAsJsonAsync("/api/v1/lab/connector/heartbeat", new
        {
            version = "4.0.0", uptimeSec = 60, bufferedCount = buffered,
            analyzers = analyzers.Select(a => new { analyzerId = a.Id, isConnected = a.Connected }).ToArray()
        })).IsSuccessStatusCode);

    private async Task<JsonNode> Check() => await J(await Admin.PostAsync("/api/v1/lab/monitoring/check", null));

    private async Task<List<JsonNode>> Alerts(string objectId, bool openOnly = false)
    {
        var all = await J(await Admin.GetAsync("/api/v1/lab/monitoring/alerts" + (openOnly ? "?open=true" : "")));
        return all.AsArray().Where(a => a!["objectId"]!.GetValue<string>() == objectId).Select(a => a!).ToList();
    }

    private List<System.Net.Mail.MailMessage> Mails(string name) => _f.Smtp.Sent.Where(m => m.Subject.Contains(name)).ToList();

    [Fact]
    public async Task Buffer_overflow_raises_one_alert_emails_admin_and_resolves_when_buffer_drains()
    {
        var (id, key, _) = await NewConnector(_f, "Буфер-" + Guid.NewGuid().ToString("N")[..6]);
        await Heartbeat(key, 120);
        await Check();
        var a = Assert.Single(await Alerts(id));
        Assert.Equal("BUFFER_OVERFLOW", a["kind"]!.GetValue<string>());
        Assert.True(a["isOpen"]!.GetValue<bool>());
        Assert.Equal("SENT", a["notifyStatus"]!.GetValue<string>());
        var name = a["objectName"]!.GetValue<string>();
        var mail = Assert.Single(Mails(name));
        Assert.Contains("admin@lab.test", mail.To.ToString());

        // повторна перевірка не створює дубль і не шле другий лист
        await Check();
        Assert.Single(await Alerts(id));
        Assert.Single(Mails(name));

        // буфер спорожнів — сповіщення закривається автоматично
        await Heartbeat(key, 0);
        await Check();
        Assert.Empty(await Alerts(id, openOnly: true));
        Assert.NotNull((await Alerts(id)).Single()["resolvedAt"]);
    }

    [Fact]
    public async Task Connector_offline_and_stopped_analyzer_raise_alerts_and_acknowledge_works()
    {
        var (id, key, _) = await NewConnector(_f, "Офлайн-" + Guid.NewGuid().ToString("N")[..6]);
        var an = await NewAnalyzer(_f, id);
        await Heartbeat(key, 0, (an, true));

        // прилад втратив зв'язок давно, коннектор живий → «прилад зупинено»
        await Heartbeat(key, 0, (an, false));
        await _f.InTenantAsync(async db =>
        {
            var x = await db.Analyzers.FirstAsync(y => y.Id == an);
            x.IsOnline = false; x.OfflineSince = DateTime.UtcNow.AddMinutes(-40);
            await db.SaveChangesAsync();
            return 0;
        });
        await Check();
        Assert.Equal("ANALYZER_STOPPED", Assert.Single(await Alerts(an))["kind"]!.GetValue<string>());

        // коннектор замовк: heartbeat застарів
        await _f.InTenantAsync(async db =>
        {
            var c = await db.Connectors.FirstAsync(y => y.Id == id);
            c.LastHeartbeatAt = DateTime.UtcNow.AddHours(-2);
            await db.SaveChangesAsync();
            return 0;
        });
        await Check();
        var off = Assert.Single(await Alerts(id));
        Assert.Equal("CONNECTOR_OFFLINE", off["kind"]!.GetValue<string>());
        Assert.Equal("CRITICAL", off["severity"]!.GetValue<string>());

        var ack = await J(await Admin.PostAsync($"/api/v1/lab/monitoring/alerts/{off["id"]!.GetValue<string>()}/ack", null));
        Assert.NotNull(ack["acknowledgedAt"]);
        Assert.Equal(DemoDataSeeder.Admin, ack["acknowledgedById"]!.GetValue<string>());

        // heartbeat повернувся — сповіщення про коннектор закрите
        await Heartbeat(key, 0, (an, true));
        await Check();
        Assert.Empty(await Alerts(id, openOnly: true));
    }

    [Fact]
    public async Task Backup_status_files_drive_status_alerts_and_resolve_when_fresh()
    {
        _o.BackupStatusDir = _dir;
        await Check();
        var status = await J(await Admin.GetAsync("/api/v1/lab/monitoring/status"));
        Assert.Equal("PROBLEM", status["backup"]!["level"]!.GetValue<string>());
        Assert.Contains("BACKUP_STALE", (await Alerts("backup", true)).Select(a => a["kind"]!.GetValue<string>()));

        var now = DateTime.UtcNow.ToString("o");
        File.WriteAllText(Path.Combine(_dir, "backup_last.json"), JsonSerializer.Serialize(new { finishedAt = now, file = "daily/x.dump", sizeBytes = 12345 }));
        File.WriteAllText(Path.Combine(_dir, "verify_last.json"), JsonSerializer.Serialize(new { ok = false, verifiedAt = now, error = "таблицю не відновлено", tables = 3, rows = 10 }));
        await Check();
        var open = (await Alerts("backup", true)).Select(a => a["kind"]!.GetValue<string>()).ToList();
        Assert.DoesNotContain("BACKUP_STALE", open);
        Assert.Contains("BACKUP_VERIFY_FAILED", open);

        File.WriteAllText(Path.Combine(_dir, "verify_last.json"), JsonSerializer.Serialize(new { ok = true, verifiedAt = now, tables = 3, rows = 10 }));
        await Check();
        Assert.Empty(await Alerts("backup", true));
        status = await J(await Admin.GetAsync("/api/v1/lab/monitoring/status"));
        Assert.Equal("OK", status["backup"]!["level"]!.GetValue<string>());
        Assert.Equal(12345, status["backup"]!["lastBackupSizeBytes"]!.GetValue<long>());
    }

    [Fact]
    public async Task Metrics_endpoint_requires_token_and_exposes_prometheus_text()
    {
        var (id, key, _) = await NewConnector(_f, "Метрика-" + Guid.NewGuid().ToString("N")[..6]);
        await Heartbeat(key, 7);
        var anon = _f.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/metrics")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/metrics?token=wrong")).StatusCode);

        var req = new HttpRequestMessage(HttpMethod.Get, "/metrics");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "metrics-token-123");
        var ok = await anon.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.StartsWith("text/plain", ok.Content.Headers.ContentType!.ToString());
        var body = await ok.Content.ReadAsStringAsync();
        Assert.Contains("# TYPE medlink_lis_up gauge", body);
        Assert.Contains("medlink_lis_up{version=\"4.0.0\"} 1", body);
        Assert.Contains("medlink_lis_db_up 1", body);
        Assert.Contains("medlink_lis_http_requests_total{", body);
        Assert.Matches($"medlink_lis_connector_online\\{{[^}}]*connector_id=\"{id}\"[^}}]*\\}} 1", body);
        Assert.Matches($"medlink_lis_connector_buffered_items\\{{[^}}]*connector_id=\"{id}\"[^}}]*\\}} 7", body);
        Assert.Contains("medlink_lis_analyzers_active{", body);

        // ?token= теж працює
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync("/metrics?token=metrics-token-123")).StatusCode);

        // без налаштованого токена кінцева точка вимкнена
        _o.MetricsToken = null;
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync("/metrics?token=metrics-token-123")).StatusCode);
    }

    [Fact]
    public async Task Monitoring_requires_admin_rights()
    {
        var tech = _f.As(DemoDataSeeder.Technician);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync("/api/v1/lab/monitoring/status")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync("/api/v1/lab/monitoring/alerts")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.PostAsync("/api/v1/lab/monitoring/check", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.PostAsync("/api/v1/lab/monitoring/alerts/no-such-id/ack", null)).StatusCode);
    }

    [Fact]
    public async Task Alert_of_another_tenant_is_invisible_and_cannot_be_acknowledged()
    {
        var (id, key, _) = await NewConnector(_f, "Ізол-" + Guid.NewGuid().ToString("N")[..6]);
        await Heartbeat(key, 500);
        await Check();
        var alert = Assert.Single(await Alerts(id));
        var tenantB = await _f.CreateTenantAsync();
        var bc = await _f.AsAsync(tenantB);
        Assert.DoesNotContain(id, (await J(await bc.GetAsync("/api/v1/lab/monitoring/alerts"))).AsArray().Select(a => a!["objectId"]!.GetValue<string>()));
        Assert.Equal(HttpStatusCode.NotFound, (await bc.PostAsync($"/api/v1/lab/monitoring/alerts/{alert["id"]!.GetValue<string>()}/ack", null)).StatusCode);
    }
}

// ------------------------------------------------------------------ FleetCheckTests
public class FleetCheckCoreTests
{
    private const string Csv =
        "name;manufacturer;code;interface;virtual_com;serial;qty;protocol;notes\n" +
        "Sysmex XS-1000i;Sysmex;;RS232;;SN-1;2;ASTM;\n" +
        "COBAS 411;Roche;;USB;yes;SN-2;1;;\n" +
        "COBAS 311;Roche;;USB;;SN-3;1;;\n" +
        "Невідомий аналізатор ZZ-9;Виробник;;USB;no;SN-4;1;;\n" +
        "Інший прилад;Виробник;;LAN;;SN-5;1;;\n";

    [Fact, Trait("TZ", "FR-TND-042")]
    public void Statuses_are_profile_found_needs_usb_vcom_and_no_profile()
    {
        var rows = FleetCheck.Evaluate(FleetCheck.ParseCsv(Csv));
        Assert.Equal(5, rows.Count);
        Assert.Equal(FleetCheck.ProfileFound, rows[0].Status);
        Assert.Equal("SYSMEX XS-1000I", rows[0].ProfileCode);
        Assert.Equal(2, rows[0].Quantity);
        Assert.Equal(FleetCheck.ProfileFound, rows[1].Status);       // USB з віртуальним COM — усе гаразд
        Assert.False(rows[1].NeedsUsbVcom);
        Assert.Equal(FleetCheck.NeedsUsbVcom, rows[2].Status);       // USB, невідомо чи є віртуальний COM
        Assert.True(rows[2].NeedsUsbVcom);
        Assert.Equal(FleetCheck.NoProfile, rows[3].Status);
        Assert.Contains("віртуальн", rows[3].Recommendation);        // для USB без профілю — застереження про COM
        Assert.Equal(FleetCheck.NoProfile, rows[4].Status);
        Assert.Null(rows[4].ProfileCode);
        Assert.Equal(2, rows[0].Line); // перший прилад — рядок 2 файлу
    }

    [Fact, Trait("TZ", "FR-TND-042")]
    public void Explicit_profile_code_wins_and_template_is_parsable_with_expected_outcomes()
    {
        var withCode = FleetCheck.Evaluate(FleetCheck.ParseCsv("name;code;interface\nЛабораторний прилад;MINDRAYBS30;RS232\n"));
        Assert.Equal("MINDRAYBS30", withCode[0].ProfileCode);
        Assert.Equal(100, withCode[0].MatchScore);
        var template = FleetCheck.Evaluate(FleetCheck.ParseCsv(FleetCheck.CsvTemplate));
        Assert.Equal(new[] { FleetCheck.ProfileFound, FleetCheck.ProfileFound, FleetCheck.NoProfile }, template.Select(r => r.Status).ToArray());
    }

    [Fact, Trait("TZ", "FR-TND-042")]
    public void Csv_parsing_supports_ukrainian_headers_commas_quotes_and_rejects_bad_files()
    {
        var devices = FleetCheck.ParseCsv("﻿Модель,Виробник,Інтерфейс,Віртуальний COM,Кількість\n\"Sysmex XS-1000i, v2\",Sysmex,usb,так,3\n");
        Assert.Equal("Sysmex XS-1000i, v2", devices[0].Name);
        Assert.Equal("USB", devices[0].Interface);
        Assert.Equal("yes", devices[0].VirtualCom);
        Assert.Equal(3, devices[0].Quantity);
        Assert.Throws<FormatException>(() => FleetCheck.ParseCsv("тільки заголовок\n"));
        Assert.Throws<FormatException>(() => FleetCheck.ParseCsv("manufacturer;interface\nA;USB\n"));
        var csv = FleetCheck.ToCsv(FleetCheck.Evaluate(devices));
        Assert.StartsWith("line;name;", csv);
        Assert.Contains("PROFILE_FOUND", csv);
    }

    [Fact, Trait("TZ", "FR-TND-042")]
    public void Connector_cli_command_prints_report_and_strict_mode_returns_nonzero()
    {
        var dir = Path.Combine(Path.GetTempPath(), "fleet-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "fleet.csv"); var report = Path.Combine(dir, "report.csv");
        File.WriteAllText(file, Csv);
        var original = Console.Out;
        try
        {
            var sw = new StringWriter(); Console.SetOut(sw);
            Assert.Equal(0, Commands.FleetCheck(CommandLine.Parse(new[] { "fleet-check", file, "--out", report })));
            var text = sw.ToString();
            Assert.Contains("Приладів: 5. Є профіль: 2. Потрібен USB-віртуальний COM: 1. Немає профілю: 2.", text);
            Assert.True(File.Exists(report));
            Assert.Contains("NEEDS_USB_VCOM", File.ReadAllText(report));
            Assert.Equal(2, Commands.FleetCheck(CommandLine.Parse(new[] { "fleet-check", file, "--strict" })));
            var json = new StringWriter(); Console.SetOut(json);
            Assert.Equal(0, Commands.FleetCheck(CommandLine.Parse(new[] { "fleet-check", file, "--json" })));
            Assert.Contains("\"status\"", json.ToString().ToLowerInvariant());
            var tpl = new StringWriter(); Console.SetOut(tpl);
            Assert.Equal(0, Commands.FleetCheck(CommandLine.Parse(new[] { "fleet-check", "--template" })));
            Assert.StartsWith("name;manufacturer;", tpl.ToString());
            Assert.Throws<FileNotFoundException>(() => Commands.FleetCheck(CommandLine.Parse(new[] { "fleet-check", Path.Combine(dir, "missing.csv") })));
        }
        finally { Console.SetOut(original); Directory.Delete(dir, true); }
    }
}

[Collection("api")]
public class FleetCheckApiTests : IClassFixture<LisApiFactory>
{
    private const string Url = "/api/v1/lab/fleet";
    private const string Csv = "name;manufacturer;interface;virtual_com;serial\nSysmex XS-1000i;Sysmex;RS232;;SN-A\nCOBAS 311;Roche;USB;;SN-B\nНевідомий ZZ-9;X;LAN;;SN-C\n";
    private readonly LisApiFactory _f;
    public FleetCheckApiTests(LisApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    [Fact, Trait("TZ", "FR-TND-042")]
    public async Task Check_is_saved_with_summary_and_can_be_downloaded_and_printed_as_a_passport()
    {
        var run = await LabFlow.Json(await Admin.PostAsJsonAsync($"{Url}/checks", new { name = "Парк клініки", fileName = "fleet.csv", csv = Csv }));
        var id = run["id"]!.GetValue<string>();
        Assert.Equal(3, run["summary"]!["devices"]!.GetValue<int>());
        Assert.Equal(1, run["summary"]!["profileFound"]!.GetValue<int>());
        Assert.Equal(1, run["summary"]!["needsUsbVcom"]!.GetValue<int>());
        Assert.Equal(1, run["summary"]!["noProfile"]!.GetValue<int>());
        var one = await LabFlow.Json(await Admin.GetAsync($"{Url}/checks/{id}"));
        Assert.Equal(3, one["items"]!.AsArray().Count);
        var list = await LabFlow.Json(await Admin.GetAsync($"{Url}/checks"));
        Assert.Contains(list["items"]!.AsArray(), i => i!["id"]!.GetValue<string>() == id);
        var csv = await Admin.GetAsync($"{Url}/checks/{id}/report.csv");
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Contains("NEEDS_USB_VCOM", await csv.Content.ReadAsStringAsync());
        var passport = await Admin.GetAsync($"{Url}/passport?checkId={id}&line=2");
        Assert.Equal("text/html", passport.Content.Headers.ContentType!.MediaType);
        var html = await passport.Content.ReadAsStringAsync();
        Assert.Contains("Паспорт підключення приладу", html);
        Assert.Contains("Sysmex XS-1000i", html);
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"{Url}/passport?checkId={id}&line=99")).StatusCode);
        // без збереження: звірка не потрапляє в журнал
        var dry = await LabFlow.Json(await Admin.PostAsJsonAsync($"{Url}/checks", new { csv = Csv, save = false }));
        Assert.Null(dry["id"]);
    }

    [Fact, Trait("TZ", "FR-TND-042")]
    public async Task Template_profiles_and_validation_work_and_access_is_isolated_and_restricted()
    {
        var tpl = await LabFlow.Json(await Admin.GetAsync($"{Url}/template"));
        Assert.StartsWith("name;manufacturer;", tpl["csv"]!.GetValue<string>());
        var profiles = await LabFlow.Json(await Admin.GetAsync($"{Url}/profiles"));
        Assert.True(profiles["items"]!.AsArray().Count >= 60);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PostAsJsonAsync($"{Url}/checks", new { csv = "manufacturer\nX\n" })).StatusCode);
        var run = await LabFlow.Json(await Admin.PostAsJsonAsync($"{Url}/checks", new { csv = Csv }));
        var adminB = await _f.AsAsync(await _f.CreateTenantAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.GetAsync($"{Url}/checks/{run["id"]!.GetValue<string>()}")).StatusCode);
        Assert.DoesNotContain(run["id"]!.GetValue<string>(), await (await adminB.GetAsync($"{Url}/checks")).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Url}/checks", new { csv = Csv })).StatusCode);
    }
}

// ------------------------------------------------------------------ SupportBotsTests
public sealed record BotCall(string Client, string Url, string Body, Dictionary<string, string> Headers);

/// <summary>Підміняє лише клієнти support-telegram / support-viber; решта (ЕСОЗ-мок демо-сіду) лишається справжньою.</summary>
public sealed class BotHttpFactory : IHttpClientFactory
{
    public List<BotCall> Calls { get; } = new();
    public Func<BotCall, HttpStatusCode> Respond { get; set; } = _ => HttpStatusCode.OK;
    public IHttpClientFactory? Inner { get; set; }
    private static readonly HashSet<string> Faked = new() { TelegramSupportChannel.HttpClientName, ViberSupportChannel.HttpClientName };
    public HttpClient CreateClient(string name) => Inner != null && !Faked.Contains(name) ? Inner.CreateClient(name) : new(new Handler(this, name));

    private sealed class Handler : HttpMessageHandler
    {
        private readonly BotHttpFactory _f; private readonly string _name;
        public Handler(BotHttpFactory f, string name) { _f = f; _name = name; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct);
            var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
            var call = new BotCall(_name, request.RequestUri!.ToString(), body, headers);
            lock (_f.Calls) _f.Calls.Add(call);
            var code = _f.Respond(call);
            var json = _name == ViberSupportChannel.HttpClientName ? "{\"status\":0,\"message_token\":\"vb-1\"}" : "{\"ok\":true,\"result\":{\"message_id\":77}}";
            return new HttpResponseMessage(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
}

public sealed class BotsFactory : PlatformFactoryBase
{
    public const string TgToken = "111:test-telegram-token", TgSecret = "tg-secret-test-1234", ViberToken = "viber-auth-token-test";
    public BotHttpFactory Http { get; } = new();

    protected override void AddSettings(IDictionary<string, string?> d)
    {
        d["Lab:PublicBaseUrl"] = "https://lab.example.org";
        d["Lab:Support:Bots:Telegram:Token"] = TgToken; d["Lab:Support:Bots:Telegram:WebhookSecret"] = TgSecret;
        d["Lab:Support:Bots:Viber:AuthToken"] = ViberToken;
    }

    protected override void ConfigureExtraServices(IServiceCollection s)
    {
        var original = s.LastOrDefault(d => d.ServiceType == typeof(IHttpClientFactory));
        s.AddSingleton<IHttpClientFactory>(sp =>
        {
            if (Http.Inner == null && original?.ImplementationFactory != null) Http.Inner = (IHttpClientFactory)original.ImplementationFactory(sp);
            return Http;
        });
    }
}

/// <summary>Без токенів у конфігурації: режим «не підключено».</summary>
public sealed class BotsOffFactory : PlatformFactoryBase
{
    protected override void AddSettings(IDictionary<string, string?> d) => d["Lab:PublicBaseUrl"] = ""; // без публічної адреси вебхук зареєструвати не можна
}

[Collection("api")]
public class SupportBotsTests : IClassFixture<BotsFactory>
{
    private readonly BotsFactory _f;
    public SupportBotsTests(BotsFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private string TgUrl(string? tenant = null) => $"/api/support-bots/telegram/{tenant ?? _f.TenantId}";
    private string ViberUrl(string? tenant = null) => $"/api/support-bots/viber/{tenant ?? _f.TenantId}";
    private static string NextId() => Random.Shared.NextInt64(100_000, 900_000_000).ToString();

    private Task<HttpResponseMessage> Telegram(string chat, string text, string? secret = BotsFactory.TgSecret, string? updateId = null, string? tenant = null)
    {
        var body = new JsonObject
        {
            ["update_id"] = long.Parse(updateId ?? NextId()),
            ["message"] = new JsonObject { ["text"] = text, ["chat"] = new JsonObject { ["id"] = long.Parse(chat) }, ["from"] = new JsonObject { ["first_name"] = "Тест", ["last_name"] = "Користувач" } }
        };
        var req = new HttpRequestMessage(HttpMethod.Post, TgUrl(tenant)) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
        if (secret != null) req.Headers.Add(TelegramSupportChannel.SecretHeader, secret);
        return _f.CreateClient().SendAsync(req);
    }

    private Task<HttpResponseMessage> Viber(string sender, string text, string? token = BotsFactory.ViberToken, string? messageToken = null, bool badSignature = false)
    {
        var body = new JsonObject { ["event"] = "message", ["message_token"] = messageToken ?? NextId(), ["sender"] = new JsonObject { ["id"] = sender, ["name"] = "Тест Viber" }, ["message"] = new JsonObject { ["type"] = "text", ["text"] = text } }.ToJsonString();
        var req = new HttpRequestMessage(HttpMethod.Post, ViberUrl()) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (token != null) req.Headers.Add(ViberSupportChannel.SignatureHeader, badSignature ? new string('0', 64) : BotSecurity.HmacHex(token, Encoding.UTF8.GetBytes(body)));
        return _f.CreateClient().SendAsync(req);
    }

    private Task<LabSupportBotChat?> ChatAsync(string channel, string external) =>
        _f.InTenantAsync(db => db.SupportBotChats.AsNoTracking().FirstOrDefaultAsync(c => c.Channel == channel && c.ExternalChatId == external));

    [Fact, Trait("TZ", "FR-TND-043")]
    public async Task Telegram_message_creates_a_numbered_request_and_the_bot_answers_with_it()
    {
        var chat = NextId();
        _f.Http.Calls.Clear();
        var response = await Telegram(chat, "Не відкривається форма замовлення");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var botChat = await ChatAsync("TELEGRAM", chat);
        Assert.NotNull(botChat?.RequestId);
        var request = await _f.InTenantAsync(db => db.SupportRequests.AsNoTracking().SingleAsync(r => r.Id == botChat!.RequestId));
        Assert.StartsWith("SUP-", request.Number);
        Assert.Contains("Не відкривається форма", request.Description);
        Assert.Equal("NEW", request.Status);
        var send = _f.Http.Calls.Last(c => c.Client == TelegramSupportChannel.HttpClientName);
        Assert.Equal($"https://api.telegram.org/bot{BotsFactory.TgToken}/sendMessage", send.Url);
        Assert.Contains(request.Number, send.Body);
        Assert.Contains(chat, send.Body);
        // звернення видно в модулі підтримки зі стандартного списку
        var list = await (await Admin.GetAsync("/api/v1/lab/support/requests")).Content.ReadAsStringAsync();
        Assert.Contains(request.Number, list);
    }

    [Fact, Trait("TZ", "FR-TND-043")]
    public async Task Following_messages_are_appended_status_command_answers_and_urgent_prefix_raises_severity()
    {
        var chat = NextId();
        await Telegram(chat, "Перша проблема");
        _f.Http.Calls.Clear();
        await Telegram(chat, "!Тепер екстрено: аналізатор не віддає результати");
        var botChat = (await ChatAsync("TELEGRAM", chat))!;
        var request = await _f.InTenantAsync(db => db.SupportRequests.AsNoTracking().SingleAsync(r => r.Id == botChat.RequestId));
        Assert.Contains("Перша проблема", request.Description);
        Assert.Contains("аналізатор не віддає", request.Description);
        Assert.Equal("URGENT", request.Severity);
        Assert.Contains("Додано до звернення " + request.Number, System.Text.RegularExpressions.Regex.Unescape(_f.Http.Calls.Last().Body));
        _f.Http.Calls.Clear();
        await Telegram(chat, "/status");
        var statusReply = System.Text.RegularExpressions.Regex.Unescape(_f.Http.Calls.Last().Body);
        Assert.Contains(request.Number, statusReply);
        Assert.Contains("прийнято", statusReply);
        // /new починає нове звернення
        await Telegram(chat, "/new");
        await Telegram(chat, "Інша тема");
        var next = (await ChatAsync("TELEGRAM", chat))!;
        Assert.NotEqual(botChat.RequestId, next.RequestId);
    }

    [Fact, Trait("TZ", "FR-TND-043")]
    public async Task Duplicate_delivery_of_the_same_update_is_ignored()
    {
        var chat = NextId(); var update = NextId();
        await Telegram(chat, "Дубль", updateId: update);
        _f.Http.Calls.Clear();
        var again = await Telegram(chat, "Дубль", updateId: update);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Empty(_f.Http.Calls); // відповіді вдруге немає
        var count = await _f.InTenantAsync(db => db.SupportRequests.AsNoTracking().CountAsync(r => r.Description.Contains("Дубль") && r.AuthorId.EndsWith(chat)));
        Assert.Equal(1, count);
    }

    [Fact, Trait("TZ", "FR-TND-043")]
    public async Task Webhook_with_bad_or_missing_signature_is_rejected_without_touching_data()
    {
        var chat = NextId();
        Assert.Equal(HttpStatusCode.NotFound, (await Telegram(chat, "Підробка", secret: "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Telegram(chat, "Без підпису", secret: null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Viber(chat, "Підробка", badSignature: true)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Viber(chat, "Без підпису", token: null)).StatusCode);
        Assert.Null(await ChatAsync("TELEGRAM", chat));
        Assert.Null(await ChatAsync("VIBER", chat));
        // невідомий канал і чужа/неіснуюча організація
        Assert.Equal(HttpStatusCode.NotFound, (await _f.CreateClient().PostAsync($"/api/support-bots/whatsapp/{_f.TenantId}", new StringContent("{}"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Telegram(chat, "Інша організація", tenant: Guid.NewGuid().ToString())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Telegram(chat, "Не GUID", tenant: "abc")).StatusCode);
    }

    [Fact, Trait("TZ", "FR-TND-043")]
    public async Task Viber_message_with_valid_signature_creates_a_request_and_support_replies_through_the_api()
    {
        var sender = "vb-" + NextId();
        _f.Http.Calls.Clear();
        Assert.Equal(HttpStatusCode.OK, (await Viber(sender, "Прошу допомогти з довідником")).StatusCode);
        var chat = (await ChatAsync("VIBER", sender))!;
        Assert.NotNull(chat.RequestId);
        var sent = _f.Http.Calls.Last(c => c.Client == ViberSupportChannel.HttpClientName);
        Assert.Equal("https://chatapi.viber.com/pa/send_message", sent.Url);
        Assert.Equal(BotsFactory.ViberToken, sent.Headers["X-Viber-Auth-Token"]);
        // відповідь підтримки
        _f.Http.Calls.Clear();
        var reply = await LabFlow.Json(await Admin.PostAsJsonAsync($"/api/v1/lab/support/requests/{chat.RequestId}/reply", new { text = "Перевіряємо, зачекайте.", status = "IN_PROGRESS" }));
        Assert.Equal("SENT", reply["deliveryStatus"]!.GetValue<string>());
        Assert.Equal("IN_PROGRESS", reply["status"]!.GetValue<string>());
        Assert.Contains("Перевіряємо", System.Text.RegularExpressions.Regex.Unescape(_f.Http.Calls.Last().Body)); // JSON екранує кирилицю
        var thread = await LabFlow.Json(await Admin.GetAsync($"/api/v1/lab/support/requests/{chat.RequestId}/messages"));
        Assert.Equal("VIBER", thread["channel"]!.GetValue<string>());
        var items = thread["items"]!.AsArray();
        Assert.Contains(items, i => i!["direction"]!.GetValue<string>() == "IN" && i["text"]!.GetValue<string>().Contains("довідником"));
        Assert.Contains(items, i => i!["direction"]!.GetValue<string>() == "OUT" && i["text"]!.GetValue<string>().Contains("Перевіряємо"));
    }

    [Fact, Trait("TZ", "FR-TND-043")]
    public async Task Failed_delivery_is_recorded_and_reply_to_a_non_bot_request_is_a_conflict()
    {
        var chat = NextId();
        await Telegram(chat, "Питання");
        var botChat = (await ChatAsync("TELEGRAM", chat))!;
        _f.Http.Respond = _ => HttpStatusCode.BadGateway;
        try
        {
            var reply = await LabFlow.Json(await Admin.PostAsJsonAsync($"/api/v1/lab/support/requests/{botChat.RequestId}/reply", new { text = "Відповідь" }));
            Assert.Equal("FAILED", reply["deliveryStatus"]!.GetValue<string>());
            Assert.Contains("502", reply["error"]!.GetValue<string>());
        }
        finally { _f.Http.Respond = _ => HttpStatusCode.OK; }
        var plain = await LabFlow.Json(await Admin.PostAsJsonAsync("/api/v1/lab/support/requests", new { subject = "Звичайне звернення", description = "Створено з екрана, не через бот" }));
        var response = await Admin.PostAsJsonAsync($"/api/v1/lab/support/requests/{plain["id"]!.GetValue<string>()}/reply", new { text = "x" });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PostAsJsonAsync($"/api/v1/lab/support/requests/{botChat.RequestId}/reply", new { text = " " })).StatusCode);
    }

    [Fact, Trait("TZ", "FR-TND-043")]
    public async Task Status_lists_channels_and_webhook_registration_calls_the_messenger_api()
    {
        var status = await LabFlow.Json(await Admin.GetAsync("/api/v1/lab/support/bots"));
        var channels = status["channels"]!.AsArray();
        Assert.Equal(2, channels.Count);
        Assert.All(channels, c => Assert.Equal("CONNECTED", c!["state"]!.GetValue<string>()));
        Assert.DoesNotContain(BotsFactory.TgToken, status.ToJsonString()); // токени не віддаються
        Assert.DoesNotContain(BotsFactory.ViberToken, status.ToJsonString());
        _f.Http.Calls.Clear();
        var reg = await LabFlow.Json(await Admin.PostAsync("/api/v1/lab/support/bots/telegram/webhook", null));
        Assert.Equal("SENT", reg["status"]!.GetValue<string>());
        Assert.Equal($"https://lab.example.org/api/support-bots/telegram/{_f.TenantId}", reg["url"]!.GetValue<string>());
        var call = _f.Http.Calls.Last();
        Assert.EndsWith("/setWebhook", call.Url);
        Assert.Contains(BotsFactory.TgSecret, call.Body);
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.PostAsync("/api/v1/lab/support/bots/whatsapp/webhook", null)).StatusCode);
    }

    [Fact, Trait("TZ", "FR-TND-043")]
    public async Task Bot_requests_belong_to_their_organization_and_management_is_admin_only()
    {
        var chat = NextId();
        await Telegram(chat, "Лише для організації A");
        var requestId = (await ChatAsync("TELEGRAM", chat))!.RequestId!;
        var adminB = await _f.AsAsync(await _f.CreateTenantAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.GetAsync($"/api/v1/lab/support/requests/{requestId}/messages")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.PostAsJsonAsync($"/api/v1/lab/support/requests/{requestId}/reply", new { text = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).GetAsync("/api/v1/lab/support/bots")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"/api/v1/lab/support/requests/{requestId}/reply", new { text = "x" })).StatusCode);
    }

    [Fact, Trait("TZ", "FR-TND-043")]
    public void Channels_parse_updates_and_verify_signatures_without_the_database()
    {
        var cfg = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Lab:Support:Bots:Telegram:Token"] = "t", ["Lab:Support:Bots:Telegram:WebhookSecret"] = "s", ["Lab:Support:Bots:Viber:AuthToken"] = "v"
        }).Build();
        var tg = new TelegramSupportChannel(cfg, new BotHttpFactory());
        var vb = new ViberSupportChannel(cfg, new BotHttpFactory());
        Assert.Empty(tg.ParseUpdate("не json"));
        Assert.Empty(tg.ParseUpdate("{\"message\":{\"chat\":{\"id\":1}}}"));
        var m = Assert.Single(tg.ParseUpdate("{\"update_id\":5,\"message\":{\"text\":\"привіт\",\"chat\":{\"id\":42},\"from\":{\"first_name\":\"А\"}}}"));
        Assert.Equal(("42", "А", "привіт", "5"), (m.ChatId, m.DisplayName, m.Text, m.ExternalMessageId));
        Assert.Empty(vb.ParseUpdate("{\"event\":\"delivered\"}"));
        var body = Encoding.UTF8.GetBytes("{\"event\":\"message\"}");
        Assert.True(vb.VerifyWebhook(new Dictionary<string, string> { ["x-viber-content-signature"] = BotSecurity.HmacHex("v", body).ToUpperInvariant() }, body));
        Assert.False(vb.VerifyWebhook(new Dictionary<string, string>(), body));
        Assert.True(tg.VerifyWebhook(new Dictionary<string, string> { ["x-telegram-bot-api-secret-token"] = "s" }, body));
        Assert.False(tg.VerifyWebhook(new Dictionary<string, string> { ["x-telegram-bot-api-secret-token"] = "S" }, body));
    }
}

[Collection("api")]
public class SupportBotsNotConnectedTests : IClassFixture<BotsOffFactory>
{
    private readonly BotsOffFactory _f;
    public SupportBotsNotConnectedTests(BotsOffFactory f) => _f = f;

    [Fact, Trait("TZ", "FR-TND-043")]
    public async Task Without_tokens_the_channels_are_not_connected_and_webhooks_are_refused()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var status = await LabFlow.Json(await admin.GetAsync("/api/v1/lab/support/bots"));
        Assert.All(status["channels"]!.AsArray(), c => { Assert.Equal("NOT_CONNECTED", c!["state"]!.GetValue<string>()); Assert.False(c["connected"]!.GetValue<bool>()); });
        var tg = new HttpRequestMessage(HttpMethod.Post, $"/api/support-bots/telegram/{_f.TenantId}") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        tg.Headers.Add(TelegramSupportChannel.SecretHeader, "");
        Assert.Equal(HttpStatusCode.NotFound, (await _f.CreateClient().SendAsync(tg)).StatusCode);
        // без Lab:PublicBaseUrl реєстрація вебхука неможлива — зрозуміла відмова, а не помилка сервера
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync("/api/v1/lab/support/bots/viber/webhook", null)).StatusCode);
    }
}

// ------------------------------------------------------------------ TerraLabMigrationTests
[Collection("api")]
public class TerraLabMigrationTests : IDisposable
{
    private const string Url = "/api/v1/lab/migration/terralab";
    // кожен тест — власна база: ключі джерела (id TerraLab) однакові, а перенесене запам'ятовується за ними
    private readonly LisApiFactory _f = new();
    public void Dispose() => _f.Dispose();

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "terralab", name));
    private static string Unique() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    /// <summary>Синтетичний пакет terralab-export: довідники — із зразків дампа, решта вигадана. Суфікс робить коди унікальними між тестами.</summary>
    private static string Package(string sfx, bool withBadResult = false)
    {
        var p = new JsonObject
        {
            ["format"] = "terralab-export",
            ["version"] = 1,
            ["biomaterials"] = new JsonArray(
                new JsonObject { ["id"] = 1, ["code"] = "BM-" + sfx + "-1", ["name"] = "Цільна кров (капілярна)" },
                new JsonObject { ["id"] = 7, ["code"] = "BM-" + sfx + "-7", ["name"] = "Сеча" }),
            ["tubes"] = new JsonArray(
                new JsonObject { ["id"] = 2, ["code"] = "К2 ЕДТА", ["name"] = "К2 ЕДТА", ["color"] = 128, ["volume"] = "1,5" },
                new JsonObject { ["id"] = 12, ["code"] = "Ємкість для забору сечі", ["name"] = "Ємкість для забору сечі-стерільна", ["color"] = 65280, ["volume"] = "60" }),
            ["methods"] = new JsonArray(new JsonObject { ["id"] = 5, ["code"] = null, ["name"] = "Гексокіназний " + sfx }),
            ["analyzerTypes"] = new JsonArray(new JsonObject { ["id"] = 99, ["code"] = "TL-ANA-" + sfx, ["name"] = "Тестовий аналізатор " + sfx }),
            ["services"] = new JsonArray(
                new JsonObject { ["id"] = 101, ["code"] = "TLGLU" + sfx, ["name"] = "Глюкоза (TerraLab)", ["unit"] = "ммоль/л", ["biomaterialId"] = 1, ["tubeId"] = 2, ["methodId"] = 5, ["days"] = 1 },
                new JsonObject { ["id"] = 102, ["code"] = "TLCOL" + sfx, ["name"] = "Колір сечі (TerraLab)", ["resultType"] = "TEXT", ["biomaterialId"] = 7, ["tubeId"] = 12 }),
            ["partners"] = new JsonArray(
                new JsonObject { ["id"] = 7001, ["code"] = "TLP" + sfx + "A", ["name"] = "Клініка Тестова " + sfx, ["edrpou"] = "9" + sfx.GetHashCode().ToString().TrimStart('-').PadLeft(7, '0')[..7], ["kind"] = "CLINIC", ["phone"] = "+380000000000" },
                new JsonObject { ["id"] = 7002, ["name"] = "Підприємство Тестове " + sfx }),
            ["patients"] = new JsonArray(
                new JsonObject { ["id"] = 1001, ["lastName"] = "Тестенко" + sfx, ["firstName"] = "Тест", ["middleName"] = "Тестович", ["birthDate"] = "1980-05-17", ["gender"] = "M", ["phone"] = "+380000000001" },
                new JsonObject { ["id"] = 1002, ["lastName"] = "Зразкова" + sfx, ["firstName"] = "Зразок", ["birthDate"] = "1992-11-03", ["gender"] = "F" }),
            ["results"] = new JsonArray(
                new JsonObject { ["id"] = 5001, ["patientId"] = 1001, ["barcode"] = "T" + sfx + "01", ["serviceId"] = 101, ["value"] = "5,2", ["unit"] = "ммоль/л", ["normLow"] = 3.9, ["normHigh"] = 5.9, ["takenAt"] = "2023-01-10T08:30:00", ["resultAt"] = "2023-01-10T11:00:00", ["partnerId"] = 7001 },
                new JsonObject { ["id"] = 5002, ["patientId"] = 1001, ["barcode"] = "T" + sfx + "01", ["serviceId"] = 102, ["value"] = "солом'яно-жовтий", ["takenAt"] = "2023-01-10T08:30:00" },
                new JsonObject { ["id"] = 5003, ["patientId"] = 1002, ["barcode"] = "T" + sfx + "02", ["serviceCode"] = "TLGLU" + sfx, ["value"] = "7,4", ["normLow"] = 3.9, ["normHigh"] = 5.9, ["takenAt"] = "2023-02-02T09:00:00" })
        };
        if (withBadResult)
            ((JsonArray)p["results"]!).Add(new JsonObject { ["id"] = 5999, ["patientId"] = 4242, ["serviceId"] = 101, ["value"] = "1", ["takenAt"] = "2023-02-02T09:00:00" });
        return p.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    private async Task<JsonNode> RunAsync(HttpClient client, string content, bool dryRun, string? kind = null, string fileName = "terralab.json")
    {
        var r = await client.PostAsJsonAsync($"{Url}/runs", new { fileName, content, kind, dryRun });
        return await LabFlow.Json(r);
    }

    private record Counts(int Biomaterials, int Tubes, int Methods, int AnalyzerTypes, int Tests, int Payers, int Patients, int Orders, int Results, int Maps);

    private Task<Counts> CountsAsync() => _f.InTenantAsync(async db => new Counts(
        await db.BiomaterialTypes.CountAsync(), await db.TubeTypes.CountAsync(), await db.MethodTypes.CountAsync(), await db.AnalyzerTypes.CountAsync(), await db.Tests.CountAsync(),
        await db.Payers.CountAsync(), await db.Patients.CountAsync(), await db.Orders.IgnoreQueryFilters().CountAsync(o => o.TenantId == _f.TenantId), await db.Results.CountAsync(), await db.MigrationMaps.CountAsync()));

    [Fact, Trait("TZ", "FR-TND-040")]
    public void Delphi_colors_and_text_extracts_from_the_legacy_dump_are_understood()
    {
        Assert.Equal("#008000", TerraLabMigrationService.DelphiColor("32768"));
        Assert.Equal("#FF00FF", TerraLabMigrationService.DelphiColor("16711935"));
        Assert.Equal("#4274A7", TerraLabMigrationService.DelphiColor("-16777190")); // системний колір — типовий
        var tubes = TerraLabMigrationService.ParsePackage(Fixture("tubes.txt"), "tubes")["tubes"]!.AsArray();
        Assert.Equal(12, tubes.Count);
        Assert.Equal("К2 ЕДТА", tubes[1]!["name"]!.GetValue<string>());
        Assert.Null(tubes[7]!["volume"]); // «None» у вивантаженні — немає значення
        var methods = TerraLabMigrationService.ParsePackage(Fixture("methods.txt"), "methods")["methods"]!.AsArray();
        Assert.True(methods.Count >= 40);
        Assert.Equal("Аналітична хімія", methods[0]!["name"]!.GetValue<string>());
        var types = TerraLabMigrationService.ParsePackage(Fixture("analyzer_types.txt"), "analyzerTypes")["analyzerTypes"]!.AsArray();
        Assert.True(types.Count >= 60);
        var bio = TerraLabMigrationService.ParsePackage(Fixture("biomaterials.txt"), "biomaterials")["biomaterials"]!.AsArray();
        Assert.Equal("Цільна кров (капілярна)", bio[0]!["name"]!.GetValue<string>());
        Assert.Throws<MedLink.LIS.Api.Infrastructure.ValidationException>(() => TerraLabMigrationService.ParsePackage("1|x|y", null));
        Assert.Throws<MedLink.LIS.Api.Infrastructure.ValidationException>(() => TerraLabMigrationService.ParsePackage("{\"format\":\"other\"}", null));
    }

    [Fact, Trait("TZ", "FR-TND-040")]
    public async Task Dry_run_writes_nothing_but_reports_what_would_be_created()
    {
        var sfx = Unique();
        var before = await CountsAsync();
        var run = await RunAsync(Admin, Package(sfx), dryRun: true);
        Assert.Equal("DRY_RUN", run["mode"]!.GetValue<string>());
        Assert.False(run["applied"]!.GetValue<bool>());
        var t = run["totals"]!;
        Assert.True(2 == t["tubes"]!["created"]!.GetValue<int>(), run.ToJsonString().Length > 3000 ? run.ToJsonString()[..3000] : run.ToJsonString());
        Assert.Equal(2, t["services"]!["created"]!.GetValue<int>());
        Assert.Equal(2, t["patients"]!["created"]!.GetValue<int>());
        Assert.Equal(3, t["results"]!["created"]!.GetValue<int>());
        Assert.Equal(0, t["results"]!["errors"]!.GetValue<int>());
        Assert.Contains(run["report"]!.AsArray(), r => r!["entity"]!.GetValue<string>() == "services" && r["action"]!.GetValue<string>() == "CREATE" && r["targetKey"]!.GetValue<string>() == "TLGLU" + sfx);
        var after = await CountsAsync();
        Assert.Equal(before with { }, after with { Maps = before.Maps }); // жодної сутності й жодної відповідності не створено
        Assert.Equal(before.Maps, after.Maps);
        // запуск лишається в журналі міграцій зі звітом
        var report = await LabFlow.Json(await Admin.GetAsync($"{Url}/reports/{run["id"]!.GetValue<string>()}"));
        Assert.Equal("DRY_RUN", report["mode"]!.GetValue<string>());
        Assert.NotEmpty(report["report"]!.AsArray());
        var list = await LabFlow.Json(await Admin.GetAsync($"{Url}/reports"));
        Assert.Contains(list["items"]!.AsArray(), i => i!["id"]!.GetValue<string>() == run["id"]!.GetValue<string>());
    }

    [Fact, Trait("TZ", "FR-TND-040")]
    public async Task Apply_imports_dictionaries_tests_partners_patients_and_history_and_is_idempotent()
    {
        var sfx = Unique();
        var package = Package(sfx);
        var before = await CountsAsync();
        var first = await RunAsync(Admin, package, dryRun: false);
        Assert.True(first["applied"]!.GetValue<bool>());
        var after = await CountsAsync();
        Assert.Equal(before.Biomaterials + 2, after.Biomaterials);
        Assert.Equal(before.Tubes + 2, after.Tubes);
        Assert.Equal(before.Methods + 1, after.Methods);
        Assert.Equal(before.AnalyzerTypes + 1, after.AnalyzerTypes);
        Assert.Equal(before.Tests + 2, after.Tests);
        Assert.Equal(before.Payers + 2, after.Payers);
        Assert.Equal(before.Patients + 2, after.Patients);
        Assert.Equal(before.Orders + 2, after.Orders);   // два замовлення: штрихкоди T..01 і T..02
        Assert.Equal(before.Results + 3, after.Results);

        await _f.InTenantAsync(async db =>
        {
            var test = await db.Tests.AsNoTracking().SingleAsync(x => x.Code == "TLGLU" + sfx);
            Assert.Equal("ммоль/л", test.Unit);
            Assert.NotNull(test.TubeTypeId); Assert.NotNull(test.MethodId); Assert.NotNull(test.LabSectionId);
            var tube = await db.TubeTypes.AsNoTracking().SingleAsync(x => x.Code == "TL-T2");
            Assert.Equal("#800000", tube.ColorCode); // 128 = 0x80 → червона складова
            Assert.Equal(1.5, tube.VolumeMl);
            var patient = await db.Patients.AsNoTracking().Include(p => p.Identifiers).SingleAsync(p => p.LastName == "Тестенко" + sfx);
            Assert.Equal("male", patient.Sex);
            Assert.Equal(new DateTime(1980, 5, 17), patient.Birthday);
            Assert.Contains(patient.Identifiers, i => i.System == "TERRALAB" && i.Value == "1001");
            var order = await db.Orders.IgnoreQueryFilters().AsNoTracking().Include(o => o.Tests).ThenInclude(t => t.Result).SingleAsync(o => o.OrderNumber == "TL-T" + sfx + "01");
            Assert.Equal(OrderStatuses.Released, order.Status);
            Assert.Equal(patient.Id, order.PatientId);
            Assert.Equal(2, order.Tests.Count);
            var glu = order.Tests.Single(t => t.TestCode == "TLGLU" + sfx);
            Assert.Equal(5.2, glu.Result!.NumericValue);
            Assert.Equal("NORMAL", glu.Result.Flag);
            Assert.Equal(new DateTime(2023, 1, 10, 8, 30, 0), order.OrderDatetime);
            Assert.NotNull(order.PublishedAt); // історія не розсилається пацієнтам повторно
            var highOrder = await db.Orders.IgnoreQueryFilters().AsNoTracking().Include(o => o.Tests).ThenInclude(t => t.Result).SingleAsync(o => o.OrderNumber == "TL-T" + sfx + "02");
            Assert.Equal("HIGH", highOrder.Tests.Single().Result!.Flag);
            return 0;
        });
        // замовлення можна відкрити як звичайне через API
        var orders = await LabFlow.Json(await Admin.GetAsync("/api/v1/lab/orders?search=TL-T" + sfx + "01"));
        Assert.Contains("TL-T" + sfx + "01", orders.ToJsonString());

        // повторний запуск: усе вже перенесено — нічого не дублюється
        var second = await RunAsync(Admin, package, dryRun: false);
        var again = await CountsAsync();
        Assert.Equal(after, again);
        foreach (var entity in new[] { "biomaterials", "tubes", "methods", "analyzerTypes", "services", "partners", "patients", "results" })
        {
            var tot = second["totals"]![entity]!;
            Assert.Equal(0, tot["created"]!.GetValue<int>());
            Assert.Equal(tot["total"]!.GetValue<int>(), tot["skipped"]!.GetValue<int>());
        }
        // і пробний прогін після застосування показує «нічого створювати»
        var dry = await RunAsync(Admin, package, dryRun: true);
        Assert.Equal(0, dry["totals"]!["patients"]!["created"]!.GetValue<int>());
    }

    [Fact, Trait("TZ", "FR-TND-040")]
    public async Task Bad_rows_are_reported_and_do_not_stop_the_migration()
    {
        var sfx = Unique();
        var run = await RunAsync(Admin, Package(sfx, withBadResult: true), dryRun: false);
        var t = run["totals"]!["results"]!;
        Assert.Equal(4, t["total"]!.GetValue<int>());
        Assert.Equal(3, t["created"]!.GetValue<int>());
        Assert.Equal(1, t["errors"]!.GetValue<int>());
        var error = run["report"]!.AsArray().Single(r => r!["action"]!.GetValue<string>() == "ERROR")!;
        Assert.Equal("5999", error["sourceKey"]!.GetValue<string>());
        Assert.Contains("4242", error["reason"]!.GetValue<string>());
        Assert.Equal("ERROR", run["report"]!.AsArray()[0]!["action"]!.GetValue<string>()); // помилки — на початку звіту
        // порожній файл і чужий формат — 400 зі зрозумілим текстом
        var empty = await Admin.PostAsJsonAsync($"{Url}/runs", new { content = "", dryRun = true });
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        var wrong = await Admin.PostAsJsonAsync($"{Url}/runs", new { content = "{\"format\":\"x\"}", dryRun = true });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
    }

    [Fact, Trait("TZ", "FR-TND-040")]
    public async Task Existing_patients_and_partners_are_linked_not_duplicated()
    {
        var sfx = Unique();
        var edrpou = "7" + Random.Shared.Next(1_000_000, 9_999_999);
        await _f.InTenantAsync(async db =>
        {
            var patient = new OrdPatient { LastName = "Тестенко" + sfx, Name = "Тест", MiddleName = "Тестович", Birthday = new DateTime(1980, 5, 17), Sex = "male" };
            patient.Caption = patient.LastName + " " + patient.Name;
            db.Patients.Add(patient);
            db.Payers.Add(new LabPayer { Code = "EXISTING" + sfx, Name = "Існуючий контрагент", Kind = "CLINIC", Edrpou = edrpou });
            await db.SaveChangesAsync();
            return 0;
        });
        var package = JsonNode.Parse(Package(sfx))!;
        package["partners"]![0]!["edrpou"] = edrpou;
        var before = await CountsAsync();
        var run = await RunAsync(Admin, package.ToJsonString(), dryRun: false);
        var after = await CountsAsync();
        Assert.Equal(1, run["totals"]!["patients"]!["linked"]!.GetValue<int>());
        Assert.Equal(1, run["totals"]!["patients"]!["created"]!.GetValue<int>());
        Assert.Equal(1, run["totals"]!["partners"]!["linked"]!.GetValue<int>());
        Assert.Equal(before.Patients + 1, after.Patients);
        Assert.Equal(before.Payers + 1, after.Payers);
        // історія прив'язується до наявного пацієнта
        var orders = await _f.InTenantAsync(async db =>
        {
            var existing = await db.Patients.AsNoTracking().SingleAsync(p => p.LastName == "Тестенко" + sfx);
            return await db.Orders.IgnoreQueryFilters().AsNoTracking().CountAsync(o => o.PatientId == existing.Id && o.OrderNumber.StartsWith("TL-"));
        });
        Assert.Equal(1, orders);
    }

    [Fact, Trait("TZ", "FR-TND-040")]
    public async Task Text_extracts_of_the_legacy_dump_can_be_imported_through_the_api()
    {
        var tubes = await RunAsync(Admin, Fixture("tubes.txt"), dryRun: false, kind: "tubes", fileName: "tubes.txt");
        Assert.Equal(12, tubes["totals"]!["tubes"]!["total"]!.GetValue<int>());
        Assert.Equal(12, tubes["totals"]!["tubes"]!["created"]!.GetValue<int>() + tubes["totals"]!["tubes"]!["skipped"]!.GetValue<int>());
        var types = await RunAsync(Admin, Fixture("analyzer_types.txt"), dryRun: true, kind: "analyzerTypes", fileName: "analyzer_types.txt");
        var tt = types["totals"]!["analyzerTypes"]!;
        Assert.True(tt["total"]!.GetValue<int>() >= 60);
        Assert.Equal(0, tt["errors"]!.GetValue<int>());
        var bio = await RunAsync(Admin, Fixture("biomaterials.txt"), dryRun: true, kind: "biomaterials", fileName: "biomaterials.txt");
        Assert.Equal(0, bio["totals"]!["biomaterials"]!["errors"]!.GetValue<int>());
        var catalog = await LabFlow.Json(await Admin.GetAsync($"{Url}/catalog"));
        Assert.Equal("terralab-export", catalog["format"]!.GetValue<string>());
        Assert.Equal(8, catalog["entities"]!.AsArray().Count);
    }

    [Fact, Trait("TZ", "FR-TND-040")]
    public async Task Migration_belongs_to_the_organization_and_is_limited_to_the_administrator()
    {
        var sfx = Unique();
        var package = Package(sfx);
        await RunAsync(Admin, package, dryRun: false);
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        // у організації B ті самі дані переносяться окремо: відповідності A її не стосуються
        var runB = await RunAsync(adminB, package.Replace("terralab.json", "x"), dryRun: false);
        Assert.Equal(2, runB["totals"]!["patients"]!["created"]!.GetValue<int>());
        Assert.Equal(0, runB["totals"]!["patients"]!["skipped"]!.GetValue<int>());
        var reportsB = await (await adminB.GetAsync($"{Url}/reports")).Content.ReadAsStringAsync();
        Assert.DoesNotContain(sfx, reportsB.Replace(runB["id"]!.GetValue<string>(), ""));
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.GetAsync($"{Url}/reports/{Guid.NewGuid()}")).StatusCode);
        // не адміністратор
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Url}/runs", new { content = package, dryRun = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).GetAsync($"{Url}/reports")).StatusCode);
    }
}
