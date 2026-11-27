// =============================================================================
// MedLink LIS Analyzer Connector — оновлення через Інтернет (FR-TND-035):
// канал оновлень сервера ЛІС → завантаження пакета → перевірка підпису → staging → заміна файлів
// окремим процесом apply-update (служба при цьому зупиняється) → перевірка працездатності нової версії
// (перший успішний heartbeat) → інакше автоматичний відкат. Результат — у heartbeat і на екрані коннекторів.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Diagnostics;
using System.Text.Json;
using MedLink.LabConnector.Configuration;
using MedLink.LabConnector.Server;
using MedLink.LabConnector.Status;
using MedLink.LIS.Core.Contracts;
using Microsoft.Extensions.Options;

namespace MedLink.LabConnector.Update;

/// <summary>Налаштування оновлення (секція "Update" у appsettings.local.json).</summary>
public sealed class UpdateOptions
{
    /// <summary>Автоматично перевіряти канал оновлень і встановлювати нові версії.</summary>
    public bool AutoUpdate { get; set; } = true;
    public int CheckMinutes { get; set; } = 60;
    /// <summary>Відкритий ключ RSA (PEM) для перевірки підпису пакетів.</summary>
    public string? PublicKeyPem { get; set; }
    public string? PublicKeyFile { get; set; }
    /// <summary>Скільки секунд нова версія має встигнути підтвердити працездатність (heartbeat), інакше — відкат.</summary>
    public int ConfirmTimeoutSec { get; set; } = 180;

    public string? ResolvePublicKey()
    {
        if (!string.IsNullOrWhiteSpace(PublicKeyPem)) return PublicKeyPem;
        return !string.IsNullOrWhiteSpace(PublicKeyFile) && File.Exists(PublicKeyFile) ? File.ReadAllText(PublicKeyFile) : null;
    }
}

public enum UpdateOutcomeKind { NoUpdate, Rejected, Staged, Error }

public sealed record UpdateOutcome(UpdateOutcomeKind Kind, string Status, ConnectorUpdateManifestDto? Manifest = null, string? PackagePath = null);

public sealed class UpdatePending
{
    public string FromVersion { get; set; } = "";
    public string ToVersion { get; set; } = "";
    public string BackupDir { get; set; } = "";
    public int StartCount { get; set; }
    public DateTime StartedAt { get; set; }
}

public sealed class ConnectorUpdater
{
    private readonly LisApiClient _api;
    private readonly ConnectorPaths _paths;
    private readonly IOptionsMonitor<UpdateOptions> _options;
    private readonly StatusState _status;
    private readonly ILogger<ConnectorUpdater> _logger;

    public ConnectorUpdater(LisApiClient api, ConnectorPaths paths, IOptionsMonitor<UpdateOptions> options, StatusState status, ILogger<ConnectorUpdater> logger)
    {
        _api = api; _paths = paths; _options = options; _status = status; _logger = logger;
    }

    public string UpdateDir => Path.Combine(_paths.DataDir, "update");
    private string PendingFile => Path.Combine(UpdateDir, "pending.json");
    private string StatusFile => Path.Combine(UpdateDir, "status.txt");
    private string RejectedFile => Path.Combine(UpdateDir, "rejected.txt");
    public string BackupDir => Path.Combine(UpdateDir, "backup");

    /// <summary>Остання відома версія в каналі нової за поточну → завантажує, перевіряє підпис, готує staging. Нічого не змінює в каталозі встановлення.</summary>
    public async Task<UpdateOutcome> CheckAndStageAsync(string currentVersion, CancellationToken ct)
    {
        var opt = _options.CurrentValue;
        ConnectorUpdateManifestDto? manifest;
        try { manifest = await _api.GetUpdateManifestAsync(ct); }
        catch (Exception ex) { return new UpdateOutcome(UpdateOutcomeKind.Error, "ERROR: канал оновлень недоступний: " + ex.Message); }
        if (manifest == null) return new UpdateOutcome(UpdateOutcomeKind.NoUpdate, "канал оновлень порожній");
        if (!Version.TryParse(Norm(manifest.Version), out var latest) || !Version.TryParse(Norm(currentVersion), out var cur) || latest <= cur)
            return new UpdateOutcome(UpdateOutcomeKind.NoUpdate, $"версія {currentVersion} актуальна");

        var key = $"{manifest.Version}|{manifest.Sha256}";
        if (IsRejected(key)) return new UpdateOutcome(UpdateOutcomeKind.Rejected, $"REJECTED: пакет {manifest.Version} раніше відхилено");

        Directory.CreateDirectory(UpdateDir);
        var pkg = Path.Combine(UpdateDir, $"package-{manifest.Version}.zip");
        try { await _api.DownloadUpdateAsync(manifest, pkg, ct); }
        catch (Exception ex) { return new UpdateOutcome(UpdateOutcomeKind.Error, $"ERROR: не вдалося завантажити пакет {manifest.Version}: {ex.Message}"); }

        var problem = PackageSigner.Verify(manifest, pkg, opt.ResolvePublicKey());
        if (problem != null)
        {
            TryDelete(pkg);
            MarkRejected(key);
            var st = $"REJECTED: пакет {manifest.Version} відхилено — {problem}";
            _logger.LogError("{Status}", st);
            return new UpdateOutcome(UpdateOutcomeKind.Rejected, st, manifest);
        }
        return new UpdateOutcome(UpdateOutcomeKind.Staged, $"STAGED: пакет {manifest.Version} перевірено, очікує встановлення", manifest, pkg);
    }

    /// <summary>Записує «очікує підтвердження» і запускає окремий процес apply-update (копія виконуваного файлу з temp), після чого служба має зупинитись.</summary>
    public void LaunchApply(UpdateOutcome staged, string fromVersion, string installDir)
    {
        var m = staged.Manifest!;
        Directory.CreateDirectory(UpdateDir);
        SavePending(new UpdatePending { FromVersion = fromVersion, ToVersion = m.Version, BackupDir = BackupDir, StartCount = 0, StartedAt = DateTime.UtcNow });
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Не вдалося визначити виконуваний файл");
        // Копія в temp, бо файли встановлення будуть замінені, поки службу зупинено
        var tmp = Path.Combine(Path.GetTempPath(), "medlink-connector-updater-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmp);
        foreach (var f in Directory.GetFiles(Path.GetDirectoryName(exe)!)) File.Copy(f, Path.Combine(tmp, Path.GetFileName(f)), true);
        var runner = Path.Combine(tmp, Path.GetFileName(exe));
        var psi = new ProcessStartInfo(runner) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "apply-update", "--pid", Environment.ProcessId.ToString(), "--zip", staged.PackagePath!, "--install-dir", installDir, "--data-dir", _paths.DataDir, "--from", fromVersion, "--to", m.Version })
            psi.ArgumentList.Add(a);
        Process.Start(psi);
        _logger.LogWarning("Оновлення {From} → {To}: запущено apply-update, службу буде зупинено", fromVersion, m.Version);
    }

    // ------------------------------------------------------------------ стан

    public UpdatePending? LoadPending()
    {
        try { return File.Exists(PendingFile) ? JsonSerializer.Deserialize<UpdatePending>(File.ReadAllText(PendingFile)) : null; }
        catch { return null; }
    }

    public void SavePending(UpdatePending p) { Directory.CreateDirectory(UpdateDir); File.WriteAllText(PendingFile, JsonSerializer.Serialize(p)); }
    public void ClearPending() { TryDelete(PendingFile); }

    public string? LoadStatus()
    {
        try { return File.Exists(StatusFile) ? File.ReadAllText(StatusFile).Trim() : null; }
        catch { return null; }
    }

    public void SaveStatus(string status)
    {
        Directory.CreateDirectory(UpdateDir);
        File.WriteAllText(StatusFile, status);
        _status.UpdateStatus = status;
    }

    private bool IsRejected(string key) => File.Exists(RejectedFile) && File.ReadAllLines(RejectedFile).Contains(key);
    private void MarkRejected(string key) { Directory.CreateDirectory(UpdateDir); File.AppendAllLines(RejectedFile, new[] { key }); }
    private static void TryDelete(string p) { try { if (File.Exists(p)) File.Delete(p); } catch { } }
    private static string Norm(string v) => v.Trim().TrimStart('v', 'V');
}
