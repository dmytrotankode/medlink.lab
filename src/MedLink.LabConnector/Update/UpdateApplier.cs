// =============================================================================
// MedLink LIS Analyzer Connector — застосування пакета оновлення з відкатом (FR-TND-035).
// Файли пакета копіюються поверх каталогу встановлення; перед заміною кожен існуючий файл
// зберігається в каталозі резерву, журнал резерву дозволяє повністю відкотити зміни
// (при помилці копіювання — автоматично, інакше — командою rollback).
// Локальні налаштування (appsettings.local.json, appsettings.Printing.json) і каталог data/ не змінюються.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.IO.Compression;
using System.Text.Json;

namespace MedLink.LabConnector.Update;

public sealed record UpdateApplyResult(bool Ok, string Message, int Files);

public sealed class UpdateJournal
{
    public string FromVersion { get; set; } = "";
    public string ToVersion { get; set; } = "";
    public List<string> BackedUp { get; set; } = new();
    public List<string> Added { get; set; } = new();
}

public static class UpdateApplier
{
    public const string JournalFile = "journal.json";
    private static readonly string[] Preserved = { "appsettings.local.json", "appsettings.Printing.json" };

    public static bool IsPreserved(string relPath)
    {
        var norm = relPath.Replace('\\', '/');
        return norm.StartsWith("data/", StringComparison.OrdinalIgnoreCase) || Preserved.Contains(Path.GetFileName(norm), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Розпаковує пакет у staging і перевіряє, що це збірка коннектора. Кидає InvalidDataException для чужого/порожнього архіву.</summary>
    public static string Extract(string zipPath, string stagingDir)
    {
        if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true);
        Directory.CreateDirectory(stagingDir);
        var root = Path.GetFullPath(stagingDir) + Path.DirectorySeparatorChar;
        using (var zip = ZipFile.OpenRead(zipPath))
        {
            foreach (var e in zip.Entries)
            {
                var target = Path.GetFullPath(Path.Combine(stagingDir, e.FullName));
                if (!target.StartsWith(root, StringComparison.Ordinal)) throw new InvalidDataException("Пакет містить небезпечний шлях: " + e.FullName);
                if (string.IsNullOrEmpty(e.Name)) { Directory.CreateDirectory(target); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                e.ExtractToFile(target, true);
            }
        }
        // Збірка може лежати в підкаталозі архіву (одна коренева тека)
        var dirs = Directory.GetDirectories(stagingDir);
        if (!File.Exists(Path.Combine(stagingDir, "MedLink.LabConnector.dll")) && dirs.Length == 1 && Directory.GetFiles(stagingDir).Length == 0) stagingDir = dirs[0];
        if (!File.Exists(Path.Combine(stagingDir, "MedLink.LabConnector.dll"))) throw new InvalidDataException("Пакет не містить збірки коннектора (MedLink.LabConnector.dll)");
        return stagingDir;
    }

    /// <summary>Копіює файли зі staging поверх installDir; при будь-якій помилці відкочує вже зроблені зміни.</summary>
    public static UpdateApplyResult Apply(string stagingDir, string installDir, string backupDir, string fromVersion, string toVersion)
    {
        if (Directory.Exists(backupDir)) Directory.Delete(backupDir, true);
        Directory.CreateDirectory(backupDir);
        var journal = new UpdateJournal { FromVersion = fromVersion, ToVersion = toVersion };
        var files = Directory.GetFiles(stagingDir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(stagingDir, f)).Where(r => !IsPreserved(r)).OrderBy(r => r, StringComparer.Ordinal).ToList();
        try
        {
            foreach (var rel in files)
            {
                var dest = Path.Combine(installDir, rel);
                if (File.Exists(dest))
                {
                    var bak = Path.Combine(backupDir, "files", rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(bak)!);
                    File.Copy(dest, bak, true);
                    journal.BackedUp.Add(rel);
                }
                else journal.Added.Add(rel);
                SaveJournal(backupDir, journal);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(Path.Combine(stagingDir, rel), dest, true);
            }
            SaveJournal(backupDir, journal);
            return new UpdateApplyResult(true, $"оновлено {fromVersion} → {toVersion}, файлів: {files.Count}", files.Count);
        }
        catch (Exception ex)
        {
            var rb = Rollback(installDir, backupDir);
            return new UpdateApplyResult(false, $"помилка оновлення ({ex.Message}); {rb.Message}", 0);
        }
    }

    /// <summary>Відкат за журналом резерву: повертає збережені файли й видаляє додані оновленням.</summary>
    public static UpdateApplyResult Rollback(string installDir, string backupDir)
    {
        var jp = Path.Combine(backupDir, JournalFile);
        if (!File.Exists(jp)) return new UpdateApplyResult(false, "журнал резерву відсутній — відкат неможливий", 0);
        var j = JsonSerializer.Deserialize<UpdateJournal>(File.ReadAllText(jp)) ?? new UpdateJournal();
        int n = 0;
        foreach (var rel in j.BackedUp)
        {
            var bak = Path.Combine(backupDir, "files", rel);
            if (!File.Exists(bak)) continue;
            File.Copy(bak, Path.Combine(installDir, rel), true);
            n++;
        }
        foreach (var rel in j.Added)
        {
            var p = Path.Combine(installDir, rel);
            if (File.Exists(p)) { try { File.Delete(p); } catch { /* файл може бути зайнятий */ } }
        }
        return new UpdateApplyResult(true, $"виконано відкат до {j.FromVersion}, відновлено файлів: {n}", n);
    }

    private static void SaveJournal(string backupDir, UpdateJournal j)
        => File.WriteAllText(Path.Combine(backupDir, JournalFile), JsonSerializer.Serialize(j));
}
