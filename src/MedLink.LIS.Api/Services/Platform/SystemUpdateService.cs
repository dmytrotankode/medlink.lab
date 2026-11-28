// Версія й оновлення ЛІС (FR-TND-021, розширює п. 2.2.10 тендера): поточна версія і список змін, перевірка нової версії
// (локальний каталог пакетів або сервер оновлень), підготовка оновлення адміністратором з автоматичною резервною копією,
// журнал оновлень і перевірка збереження даних (шаблони, звіти, довідники, налаштування) між версіями.
//
// Процес не замінює власні файли: підготовка кладе в каталог пакетів файл pending/apply.json, а службовий скрипт хоста
// (apply-update.sh | apply-update.ps1 із пакета розгортання) зупиняє службу, розгортає пакет і запускає її знову. Міграції БД виконує сам ЛІС
// під час запуску. При старті нової версії RecordStartupAsync додає запис «APPLIED» з переліком міграцій і порівнянням знімків даних.
//
// Пакет — zip з update.json: { "version": "4.1.0", "releaseDate": "2026-12-01", "minVersion": "4.0.0", "changes": ["…"] }.
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Platform;

public sealed class UpdatePackageInfo
{
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string? ReleaseDate { get; set; }
    public string? MinVersion { get; set; }
    public List<string> Changes { get; set; } = new();
    public string? Sha256 { get; set; }
    public long SizeBytes { get; set; }
    /// <summary>LOCAL_PACKAGE | FEED.</summary>
    public string Source { get; set; } = "LOCAL_PACKAGE";
    /// <summary>Лише для FEED: адреса завантаження пакета.</summary>
    public string? Url { get; set; }
    public bool Downloaded { get; set; }
}

public sealed class InstallUpdateRequest
{
    public string? PackageName { get; set; }
    public string? Version { get; set; }
    public string? Comment { get; set; }
}

public sealed class SystemUpdateService
{
    public const string FeedClientName = "lis-update-feed";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private readonly LisDbContext _db;
    private readonly IConfiguration _config;
    private readonly IHostEnvironment _env;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly DbMaintenanceService _maintenance;
    private readonly IHttpClientFactory _http;
    private readonly IServiceScopeFactory _scopes;

    public SystemUpdateService(LisDbContext db, IConfiguration config, IHostEnvironment env, IAuditService audit, ICurrentEmployee current, DbMaintenanceService maintenance, IHttpClientFactory http, IServiceScopeFactory scopes)
    {
        _db = db; _config = config; _env = env; _audit = audit; _current = current; _maintenance = maintenance; _http = http; _scopes = scopes;
    }

    private string PackageDir => _config["Lab:Updates:PackageDir"] is { Length: > 0 } d ? d : Path.Combine(_env.ContentRootPath, "App_Data", "updates");
    private string PendingFile => Path.Combine(PackageDir, "pending", "apply.json");
    private string CurrentVersion => AppVersion.Current(_config);

    // ------------------------------------------------------------------ поточна версія

    public async Task<object> CurrentAsync()
    {
        var applied = (await _db.Database.GetAppliedMigrationsAsync()).ToList();
        var pending = (await _db.Database.GetPendingMigrationsAsync()).ToList();
        var assembly = typeof(AppVersion).Assembly.Location;
        return new
        {
            version = CurrentVersion,
            buildDate = string.IsNullOrEmpty(assembly) || !File.Exists(assembly) ? (DateTime?)null : File.GetLastWriteTimeUtc(assembly),
            environment = _env.EnvironmentName,
            dotnet = Environment.Version.ToString(),
            database = "PostgreSQL",
            appliedMigrations = applied.Count,
            lastMigration = applied.LastOrDefault(),
            pendingMigrations = pending,
            pendingUpdate = ReadPending(),
            packageDir = PackageDir,
            feedConfigured = !string.IsNullOrWhiteSpace(_config["Lab:Updates:FeedUrl"]),
            changes = ReadChangelog()
        };
    }

    /// <summary>Список змін із CHANGELOG.md (розділи «## версія — дата», рядки «- …»).</summary>
    public static List<object> ReadChangelog()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "CHANGELOG.md");
        if (!File.Exists(path)) return new List<object>();
        var result = new List<object>();
        string? version = null, date = null;
        var items = new List<string>();
        void Flush() { if (version != null) result.Add(new { version, date, items = items.ToList() }); items.Clear(); }
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            var m = Regex.Match(line, @"^##\s+(\S+)(?:\s+[—-]\s+(.+))?$");
            if (m.Success) { Flush(); version = m.Groups[1].Value; date = m.Groups[2].Success ? m.Groups[2].Value.Trim() : null; }
            else if (line.StartsWith("- ") && version != null) items.Add(line[2..].Trim());
        }
        Flush();
        return result;
    }

    // ------------------------------------------------------------------ перевірка нової версії

    public async Task<object> CheckAsync(CancellationToken ct = default)
    {
        var packages = ScanLocalPackages();
        string? feedError = null;
        var feedUrl = _config["Lab:Updates:FeedUrl"];
        var feedCount = 0;
        if (!string.IsNullOrWhiteSpace(feedUrl))
        {
            try
            {
                foreach (var p in await ReadFeedAsync(feedUrl, ct))
                {
                    feedCount++;
                    var local = packages.FirstOrDefault(x => x.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase));
                    if (local != null) { local.Source = "FEED"; local.Url = p.Url; if (string.IsNullOrEmpty(local.Sha256)) local.Sha256 = p.Sha256; continue; }
                    packages.Add(p);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                feedError = "Сервер оновлень недоступний: " + ex.Message;
            }
        }
        var newer = packages.Where(p => AppVersion.IsValid(p.Version) && AppVersion.Compare(p.Version, CurrentVersion) > 0)
            .OrderByDescending(p => p.Version, Comparer<string>.Create(AppVersion.Compare)).ToList();
        var latest = newer.FirstOrDefault();
        _db.SystemUpdates.Add(new LabSystemUpdate
        {
            Kind = SystemUpdateKinds.Check, FromVersion = CurrentVersion, ToVersion = latest?.Version, Source = latest?.Source ?? "LOCAL_PACKAGE", PackageName = latest?.Name,
            Message = feedError ?? (latest == null ? "Нових версій не знайдено" : $"Доступна версія {latest.Version}"), FinishedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);
        return new { currentVersion = CurrentVersion, updateAvailable = latest != null, latest, available = newer, localPackages = packages.Count(p => p.Source == "LOCAL_PACKAGE"), feedPackages = feedCount, feedError };
    }

    private List<UpdatePackageInfo> ScanLocalPackages()
    {
        var list = new List<UpdatePackageInfo>();
        if (!Directory.Exists(PackageDir)) return list;
        foreach (var file in Directory.EnumerateFiles(PackageDir, "*.zip", SearchOption.TopDirectoryOnly).OrderBy(f => f))
        {
            var info = ReadPackage(file);
            if (info != null) list.Add(info);
        }
        return list;
    }

    private static UpdatePackageInfo? ReadPackage(string file)
    {
        try
        {
            using var zip = ZipFile.OpenRead(file);
            var entry = zip.GetEntry("update.json");
            if (entry == null) return null;
            using var s = entry.Open();
            using var doc = JsonDocument.Parse(s);
            var r = doc.RootElement;
            var info = new UpdatePackageInfo
            {
                Name = Path.GetFileName(file), Version = r.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "",
                ReleaseDate = r.TryGetProperty("releaseDate", out var d) ? d.GetString() : null,
                MinVersion = r.TryGetProperty("minVersion", out var mv) ? mv.GetString() : null,
                SizeBytes = new FileInfo(file).Length, Downloaded = true
            };
            if (r.TryGetProperty("changes", out var ch) && ch.ValueKind == JsonValueKind.Array) info.Changes = ch.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList();
            using var fs = File.OpenRead(file);
            info.Sha256 = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
            return info;
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or IOException) { return null; }
    }

    private async Task<List<UpdatePackageInfo>> ReadFeedAsync(string url, CancellationToken ct)
    {
        var client = _http.CreateClient(FeedClientName);
        client.Timeout = TimeSpan.FromSeconds(15);
        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var root = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement : doc.RootElement.GetProperty("versions");
        var list = new List<UpdatePackageInfo>();
        foreach (var e in root.EnumerateArray())
        {
            string? S(string n) => e.TryGetProperty(n, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;
            var version = S("version");
            if (string.IsNullOrWhiteSpace(version)) continue;
            var info = new UpdatePackageInfo { Name = SafeFileName(S("package") ?? $"medlink-lis-{version}.zip"), Version = version, ReleaseDate = S("releaseDate"), MinVersion = S("minVersion"), Sha256 = S("sha256")?.ToLowerInvariant(), Url = S("url"), Source = "FEED" };
            if (e.TryGetProperty("changes", out var ch) && ch.ValueKind == JsonValueKind.Array) info.Changes = ch.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList();
            list.Add(info);
        }
        return list;
    }

    private static string SafeFileName(string name)
    {
        var n = Path.GetFileName(name.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(n) || n.StartsWith('.') || !n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) throw ValidationException.Field("packageName", "Ім'я пакета має бути файлом .zip без шляху");
        return n;
    }

    // ------------------------------------------------------------------ підготовка оновлення

    /// <summary>
    /// Перевіряє пакет, робить резервну копію (PRE_UPDATE) і кладе запит для скрипта хоста. Якщо копію зроблено з помилкою — оновлення не готується.
    /// </summary>
    public async Task<object> InstallAsync(InstallUpdateRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.PackageName) && string.IsNullOrWhiteSpace(req.Version)) throw ValidationException.Field("packageName", "Вкажіть пакет оновлення або версію");
        if (ReadPending() != null) throw new ConflictException("Вже підготовлено оновлення, яке чекає застосування скриптом хоста") { Code = "UPDATE_ALREADY_STAGED" };

        UpdatePackageInfo? package = null;
        if (!string.IsNullOrWhiteSpace(req.PackageName))
        {
            var path = Path.Combine(PackageDir, SafeFileName(req.PackageName));
            package = File.Exists(path) ? ReadPackage(path) : null;
            if (package == null) throw new NotFoundException($"Пакет «{req.PackageName}» не знайдено або в ньому немає update.json");
        }
        else
        {
            package = ScanLocalPackages().FirstOrDefault(p => p.Version == req.Version);
            if (package == null && !string.IsNullOrWhiteSpace(_config["Lab:Updates:FeedUrl"]))
            {
                var entry = (await ReadFeedAsync(_config["Lab:Updates:FeedUrl"]!, ct)).FirstOrDefault(p => p.Version == req.Version) ?? throw new NotFoundException($"Версію {req.Version} не знайдено на сервері оновлень");
                package = await DownloadAsync(entry, ct);
            }
            if (package == null) throw new NotFoundException($"Пакета версії {req.Version} немає в каталозі оновлень");
        }

        if (!AppVersion.IsValid(package.Version)) throw new ValidationException("У update.json некоректна версія");
        if (AppVersion.Compare(package.Version, CurrentVersion) <= 0) throw new ConflictException($"Версія пакета {package.Version} не новіша за поточну {CurrentVersion}") { Code = "UPDATE_NOT_NEWER" };
        if (!string.IsNullOrWhiteSpace(package.MinVersion) && AppVersion.Compare(CurrentVersion, package.MinVersion) < 0)
            throw new ConflictException($"Пакет потребує версії не нижче {package.MinVersion}, поточна — {CurrentVersion}. Спершу встановіть проміжне оновлення") { Code = "UPDATE_MIN_VERSION" };

        var backup = await _maintenance.CreateBackupAsync(DbBackupKinds.PreUpdate, $"Перед оновленням до {package.Version}", ct);
        if (backup.Status != "OK")
        {
            await LogFailureAsync(new LabSystemUpdate { Kind = SystemUpdateKinds.Failed, FromVersion = CurrentVersion, ToVersion = package.Version, PackageName = package.Name, PackageSha256 = package.Sha256, BackupId = backup.Id, Message = "Оновлення не підготовлено: не вдалося створити резервну копію — " + backup.Error, FinishedAt = DateTime.UtcNow }, ct);
            throw new ConflictException("Оновлення не підготовлено: резервну копію створити не вдалося. " + backup.Error) { Code = "UPDATE_BACKUP_FAILED" };
        }

        var snapshot = await SnapshotAsync(ct);
        var row = new LabSystemUpdate
        {
            Kind = SystemUpdateKinds.Staged, FromVersion = CurrentVersion, ToVersion = package.Version, Source = package.Source, PackageName = package.Name, PackageSha256 = package.Sha256,
            BackupId = backup.Id, ChangesText = string.Join("\n", package.Changes), SnapshotBeforeJson = JsonSerializer.Serialize(snapshot, Web), Message = req.Comment ?? "Оновлення підготовлено: чекає застосування скриптом хоста"
        };
        _db.SystemUpdates.Add(row);
        _audit.Log("UPDATE_STAGE", "lab_system_update", row.Id, null, new { row.FromVersion, row.ToVersion, row.PackageName, backup = backup.Id });
        await _db.SaveChangesAsync(ct);

        Directory.CreateDirectory(Path.GetDirectoryName(PendingFile)!);
        await File.WriteAllTextAsync(PendingFile, JsonSerializer.Serialize(new { updateId = row.Id, version = package.Version, package = package.Name, sha256 = package.Sha256, backupId = backup.Id, requestedAt = DateTime.UtcNow, requestedBy = _current.FullName }, Web), ct);
        return new { staged = true, update = Map(row), backup = DbMaintenanceService.Map(backup), instructions = "Запустіть на сервері скрипт apply-update із пакета розгортання (Linux: /opt/medlink-lis/apply-update.sh, Windows: C:/Program Files/MedLinkLIS/apply-update.ps1): він зупинить службу, розгорне пакет і запустить ЛІС; міграції БД виконаються під час запуску." };
    }

    /// <summary>
    /// Запис про невдачу пишемо окремою транзакцією: запит завершується помилкою 409, а транзакція запиту відкочується разом із усім, що в ній збережено.
    /// </summary>
    private async Task LogFailureAsync(LabSystemUpdate row, CancellationToken ct)
    {
        var tenantId = _db.Tenant.TenantId ?? throw new InvalidOperationException("Організацію не визначено");
        row.TenantId = tenantId;
        row.CreatedBy = string.IsNullOrWhiteSpace(_current.EmployeeId) ? row.CreatedBy : _current.EmployeeId;
        using var scope = _scopes.CreateScope();
        var other = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await other.RunAsTenantAsync(tenantId, async () =>
        {
            other.SystemUpdates.Add(row);
            await other.SaveChangesAsync(ct);
        }, ct);
    }

    private async Task<UpdatePackageInfo> DownloadAsync(UpdatePackageInfo entry, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(entry.Url)) throw new ConflictException("У записі сервера оновлень немає адреси пакета") { Code = "UPDATE_NO_URL" };
        if (string.IsNullOrWhiteSpace(entry.Sha256)) throw new ConflictException("Сервер оновлень не надав контрольну суму — пакет не завантажено") { Code = "UPDATE_NO_CHECKSUM" };
        Directory.CreateDirectory(PackageDir);
        var tmp = Path.Combine(PackageDir, entry.Name + ".part");
        var target = Path.Combine(PackageDir, entry.Name);
        var client = _http.CreateClient(FeedClientName);
        client.Timeout = TimeSpan.FromMinutes(30);
        using (var response = await client.GetAsync(entry.Url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            await using var src = await response.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(tmp);
            await src.CopyToAsync(dst, ct);
        }
        string actual;
        await using (var fs = File.OpenRead(tmp)) actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct)).ToLowerInvariant();
        if (!actual.Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(tmp);
            await LogFailureAsync(new LabSystemUpdate { Kind = SystemUpdateKinds.Failed, FromVersion = CurrentVersion, ToVersion = entry.Version, Source = "FEED", PackageName = entry.Name, PackageSha256 = actual, Message = "Контрольна сума завантаженого пакета не збігається з оголошеною сервером оновлень", FinishedAt = DateTime.UtcNow }, ct);
            throw new ConflictException("Контрольна сума пакета не збігається — завантаження відхилено") { Code = "UPDATE_CHECKSUM_MISMATCH" };
        }
        File.Move(tmp, target, true);
        var downloaded = ReadPackage(target);
        if (downloaded == null) throw new ConflictException("Завантажений файл не є пакетом оновлення") { Code = "UPDATE_BAD_PACKAGE" };
        return Mark(downloaded, "FEED", entry.Url);
    }

    private static UpdatePackageInfo Mark(UpdatePackageInfo p, string source, string? url) { p.Source = source; p.Url = url; return p; }

    public async Task<object> CancelStagedAsync()
    {
        var pending = ReadPending() ?? throw new NotFoundException("Підготовленого оновлення немає");
        File.Delete(PendingFile);
        var id = pending.TryGetValue("updateId", out var u) ? u?.ToString() : null;
        var row = id == null ? null : await _db.SystemUpdates.FirstOrDefaultAsync(x => x.Id == id);
        if (row != null) { row.Kind = SystemUpdateKinds.Failed; row.Message = "Підготовку оновлення скасовано адміністратором"; row.FinishedAt = DateTime.UtcNow; }
        _audit.Log("UPDATE_CANCEL", "lab_system_update", id, null, pending);
        await _db.SaveChangesAsync();
        return new { cancelled = true };
    }

    private Dictionary<string, object?>? ReadPending()
    {
        try { return File.Exists(PendingFile) ? JsonSerializer.Deserialize<Dictionary<string, object?>>(File.ReadAllText(PendingFile), Web) : null; }
        catch (JsonException) { return null; }
    }

    // ------------------------------------------------------------------ запис при старті нової версії

    /// <summary>
    /// Викликається при запуску ЛІС (для кожної організації). Якщо версія змінилась — додає запис «APPLIED»: перелік нових міграцій,
    /// знімок даних до/після й висновок «дані збережено» (жодна з лічильників не зменшилась). Повторний виклик для тієї ж версії нічого не додає.
    /// </summary>
    public async Task<LabSystemUpdate?> RecordStartupAsync(string? versionOverride = null, CancellationToken ct = default)
    {
        var version = versionOverride ?? CurrentVersion;
        var last = await _db.SystemUpdates.AsNoTracking().Where(u => u.Kind == SystemUpdateKinds.Applied).OrderByDescending(u => u.StartedAt).FirstOrDefaultAsync(ct);
        if (last?.ToVersion == version) return null;

        var after = await SnapshotAsync(ct);
        var applied = (await _db.Database.GetAppliedMigrationsAsync(ct)).ToList();
        var previousLastMigration = last?.SnapshotAfterJson is { } js && JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(js, Web) is { } prev && prev.TryGetValue("lastMigration", out var lm) && lm.ValueKind == JsonValueKind.String ? lm.GetString() : null;
        var newMigrations = previousLastMigration == null ? new List<string>() : applied.Where(m => string.CompareOrdinal(m, previousLastMigration) > 0).ToList();
        after["lastMigration"] = applied.LastOrDefault();

        var staged = await _db.SystemUpdates.Where(u => u.Kind == SystemUpdateKinds.Staged && u.ToVersion == version).OrderByDescending(u => u.StartedAt).FirstOrDefaultAsync(ct);
        var beforeJson = staged?.SnapshotBeforeJson ?? last?.SnapshotAfterJson;
        bool? preserved = null;
        if (beforeJson != null)
        {
            var before = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(beforeJson, Web)!;
            preserved = before.Where(kv => kv.Value.ValueKind == JsonValueKind.Number && after.TryGetValue(kv.Key, out var a) && a is int).All(kv => (int)after[kv.Key]! >= kv.Value.GetInt32());
        }

        var row = new LabSystemUpdate
        {
            Kind = SystemUpdateKinds.Applied, FromVersion = last?.ToVersion ?? staged?.FromVersion, ToVersion = version, Source = staged != null ? staged.Source : "STARTUP", PackageName = staged?.PackageName, PackageSha256 = staged?.PackageSha256,
            BackupId = staged?.BackupId, ChangesText = staged?.ChangesText, SnapshotBeforeJson = beforeJson, SnapshotAfterJson = JsonSerializer.Serialize(after, Web),
            MigrationsText = newMigrations.Count == 0 ? null : string.Join(", ", newMigrations), DataPreserved = preserved, FinishedAt = DateTime.UtcNow,
            Message = last == null ? "Початкова реєстрація версії" : preserved == false ? "Оновлення застосовано, але кількість даних зменшилась — перевірте резервну копію" : "Оновлення застосовано, дані збережено"
        };
        _db.SystemUpdates.Add(row);
        if (staged != null) staged.FinishedAt = DateTime.UtcNow;
        _audit.Log("UPDATE_APPLIED", "lab_system_update", row.Id, null, new { row.FromVersion, row.ToVersion, row.DataPreserved, migrations = newMigrations.Count });
        await _db.SaveChangesAsync(ct);
        try { if (staged != null && File.Exists(PendingFile)) File.Delete(PendingFile); } catch (IOException) { /* скрипт хоста видалить сам */ }
        return row;
    }

    /// <summary>Лічильники даних, що мають пережити оновлення: шаблони бланків і висновків, показники, прилади, направлення, платники, прайси, налаштування.</summary>
    public async Task<Dictionary<string, object?>> SnapshotAsync(CancellationToken ct = default) => new()
    {
        ["reportTemplates"] = await _db.ReportTemplates.CountAsync(ct),
        ["conclusionTemplates"] = await _db.ConclusionTemplates.CountAsync(ct),
        ["tests"] = await _db.Tests.CountAsync(ct),
        ["analyzers"] = await _db.Analyzers.CountAsync(ct),
        ["orders"] = await _db.Orders.CountAsync(ct),
        ["priceLists"] = await _db.PriceLists.CountAsync(ct),
        ["payers"] = await _db.Payers.CountAsync(ct),
        ["employees"] = await _db.Employees.CountAsync(ct)
    };

    // ------------------------------------------------------------------ журнал

    public async Task<PagedResult<object>> JournalAsync(string? kind, PagingQuery paging)
    {
        var q = _db.SystemUpdates.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(kind)) { var k = kind.ToUpperInvariant(); q = q.Where(u => u.Kind == k); }
        var total = await q.CountAsync();
        var rows = await q.OrderByDescending(u => u.StartedAt).Skip((paging.SafePage - 1) * paging.SafePageSize).Take(paging.SafePageSize).ToListAsync();
        return new PagedResult<object> { Items = rows.Select(Map).ToList(), Total = total, Page = paging.SafePage, PageSize = paging.SafePageSize };
    }

    public static object Map(LabSystemUpdate u) => new
    {
        id = u.Id, kind = u.Kind, fromVersion = u.FromVersion, toVersion = u.ToVersion, source = u.Source, packageName = u.PackageName, packageSha256 = u.PackageSha256,
        backupId = u.BackupId, changes = string.IsNullOrEmpty(u.ChangesText) ? Array.Empty<string>() : u.ChangesText.Split('\n'), migrations = u.MigrationsText,
        dataPreserved = u.DataPreserved, message = u.Message, startedAt = u.StartedAt, finishedAt = u.FinishedAt, createdBy = u.CreatedBy
    };
}
