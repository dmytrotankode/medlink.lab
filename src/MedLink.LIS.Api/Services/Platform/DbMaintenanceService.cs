// Утиліти БД для адміністратора (FR-TND-005, розширює FR-GAP-073): резервна копія за запитом і за розкладом, перелік копій,
// перевірка відновлення в тимчасові таблиці сеансу, перевірка цілісності, VACUUM/ANALYZE, розмір таблиць, архівування журналу аудиту.
//
// Резервна копія — архів zip: manifest.json + CSV кожної таблиці `lab` зі стовпцем tenant_id (COPY … TO STDOUT; RLS залишає лише рядки
// поточної організації). Це логічна копія даних організації; повна копія кластера PostgreSQL (pg_dump) лишається в tools/deploy/pg-backup.sh.
// «Тимчасова БД» перевірки відновлення — тимчасові таблиці сеансу (CREATE TEMP TABLE … LIKE): дані завантажуються COPY FROM, рахуються й
// відкидаються; бойові таблиці не змінюються.
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace MedLink.LIS.Api.Services.Platform;

public sealed record IntegrityIssue(string code, string severity, string message);

public sealed class DbMaintenanceService
{
    private const string Manifest = "manifest.json";
    private static readonly string[] ExcludedTables = { "lab_db_backup", "__EFMigrationsHistory" };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly IConfiguration _config;
    private readonly IHostEnvironment _env;
    private readonly ILogger<DbMaintenanceService> _log;

    public DbMaintenanceService(LisDbContext db, IAuditService audit, IConfiguration config, IHostEnvironment env, ILogger<DbMaintenanceService> log)
    {
        _db = db; _audit = audit; _config = config; _env = env; _log = log;
    }

    private string BackupRoot => _config["Lab:Maintenance:BackupDir"] is { Length: > 0 } d ? d : Path.Combine(_env.ContentRootPath, "App_Data", "backups");
    private string TenantDir => Path.Combine(BackupRoot, _db.Tenant.TenantId ?? throw new InvalidOperationException("Організацію не визначено"));

    private NpgsqlConnection Conn => (NpgsqlConnection)_db.Database.GetDbConnection();

    /// <summary>У запиті з'єднання вже відкрите транзакцією організації; поза запитом (воркер, тест) відкриваємо його самі.</summary>
    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (Conn.State != System.Data.ConnectionState.Open) await _db.Database.OpenConnectionAsync(ct);
    }

    // ------------------------------------------------------------------ огляд

    public async Task<object> OverviewAsync()
    {
        var backups = await _db.DbBackups.AsNoTracking().OrderByDescending(b => b.CreatedOn).Take(1).ToListAsync();
        var last = backups.FirstOrDefault();
        return new
        {
            backupDir = BackupRoot,
            scheduleHours = _config.GetValue<int?>("Lab:Maintenance:BackupIntervalHours") ?? 0,
            retention = _config.GetValue<int?>("Lab:Maintenance:BackupRetention") ?? 14,
            vacuumAvailable = !string.IsNullOrWhiteSpace(_config.GetConnectionString("MigratorConnection")),
            lastBackupAt = last?.CreatedOn, lastBackupStatus = last?.Status,
            backups = await _db.DbBackups.CountAsync(),
            auditRows = await _db.AuditLog.CountAsync(),
            auditArchiveRows = await _db.AuditLogArchive.CountAsync()
        };
    }

    // ------------------------------------------------------------------ резервні копії

    public async Task<List<object>> ListBackupsAsync()
        => (await _db.DbBackups.AsNoTracking().OrderByDescending(b => b.CreatedOn).Take(200).ToListAsync()).Select(Map).ToList();

    public static object Map(LabDbBackup b) => new
    {
        id = b.Id, kind = b.Kind, fileName = b.FileName, sizeBytes = b.SizeBytes, tableCount = b.TableCount, rowCount = b.RowCount, sha256 = b.Sha256,
        appVersion = b.AppVersion, status = b.Status, error = b.Error, note = b.Note, createdAt = b.CreatedOn, createdBy = b.CreatedBy,
        verifiedAt = b.VerifiedAt, verifyStatus = b.VerifyStatus, verifyTables = b.VerifyTables, verifyRows = b.VerifyRows, verifyMessage = b.VerifyMessage
    };

    /// <summary>Створює копію. Помилка запису не губиться: у переліку лишається рядок зі станом FAILED і причиною.</summary>
    public async Task<LabDbBackup> CreateBackupAsync(string kind = DbBackupKinds.Manual, string? note = null, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        Directory.CreateDirectory(TenantDir);
        var id = Guid.NewGuid().ToString();
        var fileName = $"{kind.ToLowerInvariant()}-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{id[..8]}.zip";
        var path = Path.Combine(TenantDir, fileName);
        var row = new LabDbBackup { Id = id, Kind = kind, FileName = fileName, Note = note, AppVersion = AppVersion.Current(_config) };
        try
        {
            var tables = await TenantTablesAsync(ct);
            var manifest = new List<object>();
            long totalRows = 0;
            await using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (var table in tables)
                {
                    var entry = zip.CreateEntry(table + ".csv", CompressionLevel.Fastest);
                    long newlines = 0;
                    var inQuotes = false;
                    await using (var entryStream = entry.Open())
                    await using (var writer = new StreamWriter(entryStream, new UTF8Encoding(false)))
                    using (var reader = await Conn.BeginTextExportAsync($"COPY (SELECT * FROM \"{table}\") TO STDOUT (FORMAT csv, HEADER true)", ct))
                    {
                        var buffer = new char[8192];
                        int n;
                        while ((n = await reader.ReadAsync(buffer, 0, buffer.Length)) > 0)
                        {
                            for (var i = 0; i < n; i++)
                            {
                                if (buffer[i] == '"') inQuotes = !inQuotes;
                                else if (buffer[i] == '\n' && !inQuotes) newlines++;
                            }
                            await writer.WriteAsync(buffer.AsMemory(0, n), ct);
                        }
                    }
                    var rows = Math.Max(0, newlines - 1); // перший рядок — заголовок
                    totalRows += rows;
                    manifest.Add(new { name = table, rows, file = table + ".csv" });
                }
                var m = zip.CreateEntry(Manifest, CompressionLevel.Optimal);
                await using var ms = m.Open();
                await JsonSerializer.SerializeAsync(ms, new { format = 1, appVersion = row.AppVersion, tenantId = _db.Tenant.TenantId, createdAt = DateTime.UtcNow, tables = manifest }, Json, ct);
            }
            row.TableCount = tables.Count;
            row.RowCount = totalRows;
            row.SizeBytes = new FileInfo(path).Length;
            row.Sha256 = await HashAsync(path, ct);
            row.Status = "OK";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogError(ex, "Помилка резервного копіювання");
            row.Status = "FAILED";
            row.Error = Trim(ex.Message, 900);
            try { if (File.Exists(path)) File.Delete(path); } catch { /* файл буде видалено вручну */ }
        }
        _db.DbBackups.Add(row);
        _audit.Log("DB_BACKUP", "lab_db_backup", row.Id, null, new { row.Kind, row.FileName, row.Status, row.TableCount, row.RowCount, row.SizeBytes });
        await _db.SaveChangesAsync(ct);
        if (row.Status == "OK" && kind == DbBackupKinds.Scheduled) await ApplyRetentionAsync(ct);
        return row;
    }

    private async Task ApplyRetentionAsync(CancellationToken ct)
    {
        var keep = Math.Max(1, _config.GetValue<int?>("Lab:Maintenance:BackupRetention") ?? 14);
        var old = await _db.DbBackups.Where(b => b.Kind == DbBackupKinds.Scheduled).OrderByDescending(b => b.CreatedOn).Skip(keep).ToListAsync(ct);
        foreach (var b in old)
        {
            TryDeleteFile(b.FileName);
            _db.DbBackups.Remove(b);
        }
        if (old.Count > 0) await _db.SaveChangesAsync(ct);
    }

    /// <summary>Копія за розкладом: якщо з останньої успішної копії минуло більше Lab:Maintenance:BackupIntervalHours (0 — розклад вимкнено).</summary>
    public async Task<int> RunScheduledAsync(CancellationToken ct = default)
    {
        var hours = _config.GetValue<int?>("Lab:Maintenance:BackupIntervalHours") ?? 0;
        if (hours <= 0) return 0;
        var since = DateTime.UtcNow.AddHours(-hours);
        if (await _db.DbBackups.AnyAsync(b => b.Status == "OK" && b.CreatedOn > since, ct)) return 0;
        await CreateBackupAsync(DbBackupKinds.Scheduled, "За розкладом", ct);
        return 1;
    }

    public async Task<(string path, string fileName)> GetFileAsync(string id)
    {
        var b = await _db.DbBackups.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Резервну копію", id);
        var path = Path.Combine(TenantDir, b.FileName);
        if (b.Status != "OK" || !File.Exists(path)) throw new NotFoundException("Файл резервної копії відсутній на диску");
        _audit.Log("DB_BACKUP_DOWNLOAD", "lab_db_backup", id, null, new { b.FileName });
        await _db.SaveChangesAsync();
        return (path, b.FileName);
    }

    public async Task DeleteBackupAsync(string id)
    {
        var b = await _db.DbBackups.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Резервну копію", id);
        TryDeleteFile(b.FileName);
        _db.DbBackups.Remove(b);
        _audit.Log("DB_BACKUP_DELETE", "lab_db_backup", id, new { b.FileName, b.Kind });
        await _db.SaveChangesAsync();
    }

    private void TryDeleteFile(string fileName)
    {
        try { var p = Path.Combine(TenantDir, fileName); if (File.Exists(p)) File.Delete(p); } catch (Exception ex) { _log.LogWarning(ex, "Не вдалося видалити файл копії {File}", fileName); }
    }

    // ------------------------------------------------------------------ перевірка відновлення

    public async Task<object> VerifyBackupAsync(string id, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        var b = await _db.DbBackups.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFoundException.For("Резервну копію", id);
        if (b.Status != "OK") throw new ConflictException("Копію не створено — перевіряти нічого") { Code = "BACKUP_NOT_OK" };
        var path = Path.Combine(TenantDir, b.FileName);
        var problems = new List<string>();
        var tables = 0;
        long rows = 0;
        if (!File.Exists(path)) problems.Add("Файл копії відсутній на диску");
        else
        {
            if (!string.Equals(await HashAsync(path, ct), b.Sha256, StringComparison.OrdinalIgnoreCase)) problems.Add("Контрольна сума файлу не збігається з записаною при створенні копії");
            else
            {
                try { (tables, rows) = await RestoreIntoTempAsync(path, problems, ct); }
                catch (InvalidDataException) { problems.Add("Файл не є коректним архівом zip"); }
            }
        }
        b.VerifiedAt = DateTime.UtcNow;
        b.VerifyStatus = problems.Count == 0 ? "OK" : "FAILED";
        b.VerifyTables = tables;
        b.VerifyRows = rows;
        b.VerifyMessage = problems.Count == 0 ? $"Копію відновлено в тимчасові таблиці: {tables} таблиць, {rows} рядків; кількість рядків збігається з маніфестом" : Trim(string.Join("; ", problems), 950);
        _audit.Log("DB_BACKUP_VERIFY", "lab_db_backup", id, null, new { b.VerifyStatus, tables, rows, problems });
        await _db.SaveChangesAsync(ct);
        return new { ok = problems.Count == 0, tables, rows, problems, backup = Map(b) };
    }

    private async Task<(int tables, long rows)> RestoreIntoTempAsync(string path, List<string> problems, CancellationToken ct)
    {
        using var zip = ZipFile.OpenRead(path);
        var manifestEntry = zip.GetEntry(Manifest);
        if (manifestEntry == null) { problems.Add("В архіві немає manifest.json"); return (0, 0); }
        JsonDocument doc;
        await using (var ms = manifestEntry.Open()) doc = await JsonDocument.ParseAsync(ms, cancellationToken: ct);
        var tableCount = 0;
        long rowTotal = 0;
        using (doc)
        {
            var index = 0;
            foreach (var t in doc.RootElement.GetProperty("tables").EnumerateArray())
            {
                var name = t.GetProperty("name").GetString()!;
                var expected = t.GetProperty("rows").GetInt64();
                index++;
                if (!IsSafeName(name)) { problems.Add($"Некоректне ім'я таблиці в маніфесті: {name}"); continue; }
                var entry = zip.GetEntry(t.GetProperty("file").GetString()!);
                if (entry == null) { problems.Add($"{name}: у архіві немає файлу даних"); continue; }
                var temp = "lisv_" + index;
                await using var nested = await _db.BeginPlatformNestedAsync(ct);
                try
                {
                    await ExecAsync($"CREATE TEMP TABLE \"{temp}\" (LIKE \"{name}\") ON COMMIT DROP", ct);
                    using (var input = new StreamReader(entry.Open(), new UTF8Encoding(false)))
                    await using (var writer = await Conn.BeginTextImportAsync($"COPY \"{temp}\" FROM STDIN (FORMAT csv, HEADER true)", ct))
                    {
                        var buffer = new char[8192];
                        int n;
                        while ((n = await input.ReadAsync(buffer, 0, buffer.Length)) > 0) await writer.WriteAsync(buffer.AsMemory(0, n), ct);
                    }
                    var actual = Convert.ToInt64(await ScalarAsync($"SELECT count(*) FROM \"{temp}\"", ct));
                    await ExecAsync($"DROP TABLE \"{temp}\"", ct);
                    await nested.CommitAsync(ct);
                    if (actual != expected) problems.Add($"{name}: у маніфесті {expected} рядків, відновлено {actual}");
                    else { tableCount++; rowTotal += actual; }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    await nested.RollbackAsync(ct);
                    problems.Add($"{name}: не вдалося відновити — {Trim(ex.Message, 200)}");
                }
            }
        }
        return (tableCount, rowTotal);
    }

    // ------------------------------------------------------------------ цілісність

    public async Task<object> IntegrityAsync(CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        var issues = new List<IntegrityIssue>();
        foreach (var name in await QueryStringsAsync("SELECT c.relname FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = current_schema() AND NOT i.indisvalid", ct))
            issues.Add(new IntegrityIssue("INVALID_INDEX", "error", $"Індекс {name} недійсний — потрібне перебудування (REINDEX)"));
        foreach (var name in await QueryStringsAsync("SELECT co.conname FROM pg_constraint co JOIN pg_namespace n ON n.oid = co.connamespace WHERE n.nspname = current_schema() AND NOT co.convalidated", ct))
            issues.Add(new IntegrityIssue("UNVALIDATED_CONSTRAINT", "warning", $"Обмеження {name} не перевірене на наявних даних"));

        // сироти зовнішніх ключів: рядки дочірніх таблиць без батьківського запису (у межах організації — RLS)
        var fks = new List<(string child, string col, string parent, string pcol, string name)>();
        await using (var cmd = Conn.CreateCommand())
        {
            cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction() as NpgsqlTransaction;
            cmd.CommandText = @"SELECT cc.relname, ca.attname, pc.relname, pa.attname, co.conname
FROM pg_constraint co
JOIN pg_namespace n ON n.oid = co.connamespace AND n.nspname = current_schema()
JOIN pg_class cc ON cc.oid = co.conrelid
JOIN pg_class pc ON pc.oid = co.confrelid
JOIN pg_attribute ca ON ca.attrelid = co.conrelid AND ca.attnum = co.conkey[1]
JOIN pg_attribute pa ON pa.attrelid = co.confrelid AND pa.attnum = co.confkey[1]
WHERE co.contype = 'f' AND array_length(co.conkey, 1) = 1 ORDER BY 1, 5";
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) fks.Add((r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)));
        }
        foreach (var fk in fks)
        {
            var orphans = Convert.ToInt64(await ScalarAsync($"SELECT count(*) FROM \"{fk.child}\" c WHERE c.\"{fk.col}\" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM \"{fk.parent}\" p WHERE p.\"{fk.pcol}\" = c.\"{fk.col}\")", ct));
            if (orphans > 0) issues.Add(new IntegrityIssue("ORPHAN_ROWS", "error", $"{fk.child}.{fk.col}: {orphans} рядків без запису в {fk.parent} (обмеження {fk.name})"));
        }

        // файли копій, які є в переліку, але зникли з диска
        foreach (var b in await _db.DbBackups.AsNoTracking().Where(x => x.Status == "OK").ToListAsync(ct))
            if (!File.Exists(Path.Combine(TenantDir, b.FileName)))
                issues.Add(new IntegrityIssue("BACKUP_FILE_MISSING", "warning", $"Файл резервної копії {b.FileName} відсутній на диску"));

        _audit.Log("DB_INTEGRITY", "lab", null, null, new { checkedForeignKeys = fks.Count, issues = issues.Count });
        await _db.SaveChangesAsync(ct);
        return new { ok = issues.All(i => i.severity != "error"), checkedForeignKeys = fks.Count, checkedAt = DateTime.UtcNow, issues };
    }

    // ------------------------------------------------------------------ розміри таблиць

    public async Task<object> TableSizesAsync(CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        var items = new List<object>();
        long total = 0;
        await using (var cmd = Conn.CreateCommand())
        {
            cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction() as NpgsqlTransaction;
            cmd.CommandText = @"SELECT c.relname, pg_total_relation_size(c.oid), pg_relation_size(c.oid), GREATEST(c.reltuples, 0)::bigint
FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = current_schema() AND c.relkind = 'r' ORDER BY 2 DESC";
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                total += r.GetInt64(1);
                items.Add(new { table = r.GetString(0), totalBytes = r.GetInt64(1), dataBytes = r.GetInt64(2), estimatedRows = r.GetInt64(3) });
            }
        }
        var database = Convert.ToInt64(await ScalarAsync("SELECT pg_database_size(current_database())", ct));
        return new { databaseBytes = database, schemaBytes = total, tables = items.Count, items, note = "Розмір таблиць спільний для всієї бази; кількість рядків — оцінка планувальника (оновлюється ANALYZE)." };
    }

    // ------------------------------------------------------------------ VACUUM / ANALYZE

    public async Task<object> VacuumAsync(string? mode, CancellationToken ct = default)
    {
        var cs = _config.GetConnectionString("MigratorConnection");
        if (string.IsNullOrWhiteSpace(cs))
            throw new ConflictException("Не налаштовано з'єднання власника схеми (ConnectionStrings:MigratorConnection): обслуговування таблиць виконує лише власник") { Code = "MAINTENANCE_NO_OWNER_CONNECTION" };
        var analyzeOnly = string.Equals(mode, "ANALYZE", StringComparison.OrdinalIgnoreCase);
        if (!analyzeOnly && !string.IsNullOrWhiteSpace(mode) && !string.Equals(mode, "VACUUM_ANALYZE", StringComparison.OrdinalIgnoreCase))
            throw ValidationException.Field("mode", "Дозволені режими: ANALYZE, VACUUM_ANALYZE");
        var started = DateTime.UtcNow;
        var tables = 0;
        await using (var owner = new NpgsqlConnection(cs))
        {
            await owner.OpenAsync(ct);
            var names = new List<string>();
            await using (var cmd = new NpgsqlCommand("SELECT c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = current_schema() AND c.relkind = 'r' ORDER BY 1", owner))
            await using (var r = await cmd.ExecuteReaderAsync(ct))
                while (await r.ReadAsync(ct)) names.Add(r.GetString(0));
            foreach (var name in names)
            {
                await using var run = new NpgsqlCommand($"{(analyzeOnly ? "ANALYZE" : "VACUUM (ANALYZE)")} \"{name}\"", owner) { CommandTimeout = 600 };
                await run.ExecuteNonQueryAsync(ct);
                tables++;
            }
        }
        var result = new { mode = analyzeOnly ? "ANALYZE" : "VACUUM_ANALYZE", tables, seconds = Math.Round((DateTime.UtcNow - started).TotalSeconds, 2) };
        _audit.Log("DB_VACUUM", "lab", null, null, result);
        await _db.SaveChangesAsync(ct);
        return result;
    }

    // ------------------------------------------------------------------ архівування

    /// <summary>Переносить записи журналу аудиту старші за N років у lab_audit_log_archive (одна транзакція; дані не втрачаються).</summary>
    public async Task<object> ArchiveAuditAsync(int years, CancellationToken ct = default)
    {
        if (years < 1 || years > 50) throw ValidationException.Field("years", "Вік даних для архівування — від 1 до 50 років");
        var cutoff = DateTime.UtcNow.AddYears(-years);
        var moved = await _db.Database.ExecuteSqlRawAsync(@"INSERT INTO lab_audit_log_archive (id, tenant_id, user_id, user_name, action, entity, entity_id, before_json, after_json, ""at"", ip, comment, archived_at)
SELECT id, tenant_id, user_id, user_name, action, entity, entity_id, before_json, after_json, ""at"", ip, comment, now() AT TIME ZONE 'utc'
FROM lab_audit_log WHERE ""at"" < {0} ON CONFLICT (id) DO NOTHING", new object[] { cutoff }, ct);
        var removed = await _db.Database.ExecuteSqlRawAsync("DELETE FROM lab_audit_log WHERE \"at\" < {0}", new object[] { cutoff }, ct);
        _audit.Log("DB_ARCHIVE", "lab_audit_log", null, null, new { years, cutoff, moved, removed });
        await _db.SaveChangesAsync(ct);
        return new { years, cutoff, moved, removed, archiveTotal = await _db.AuditLogArchive.CountAsync(ct) };
    }

    // ------------------------------------------------------------------ допоміжне

    private async Task<List<string>> TenantTablesAsync(CancellationToken ct)
        => (await QueryStringsAsync(@"SELECT c.table_name FROM information_schema.columns c
JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
WHERE c.table_schema = current_schema() AND c.column_name = 'tenant_id' ORDER BY 1", ct)).Where(n => !ExcludedTables.Contains(n) && IsSafeName(n)).ToList();

    private static bool IsSafeName(string n) => n.Length is > 0 and <= 63 && n.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_');

    private async Task<List<string>> QueryStringsAsync(string sql, CancellationToken ct)
    {
        var list = new List<string>();
        await using var cmd = Conn.CreateCommand();
        cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction() as NpgsqlTransaction;
        cmd.CommandText = sql;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(r.GetString(0));
        return list;
    }

    private async Task<object?> ScalarAsync(string sql, CancellationToken ct)
    {
        await using var cmd = Conn.CreateCommand();
        cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction() as NpgsqlTransaction;
        cmd.CommandText = sql;
        return await cmd.ExecuteScalarAsync(ct);
    }

    private async Task ExecAsync(string sql, CancellationToken ct)
    {
        await using var cmd = Conn.CreateCommand();
        cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction() as NpgsqlTransaction;
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<string> HashAsync(string path, CancellationToken ct)
    {
        await using var fs = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(fs, ct)).ToLowerInvariant();
    }

    private static string Trim(string s, int max) => s.Length > max ? s[..max] : s;
}
