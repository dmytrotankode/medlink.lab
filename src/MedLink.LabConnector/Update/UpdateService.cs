// =============================================================================
// MedLink LIS Analyzer Connector — фонова служба автооновлення (FR-TND-035) та команда apply-update.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Diagnostics;
using MedLink.LabConnector.Configuration;
using MedLink.LabConnector.Server;
using MedLink.LabConnector.Status;
using Microsoft.Extensions.Options;

namespace MedLink.LabConnector.Update;

public sealed class UpdateService : BackgroundService
{
    private readonly ConnectorUpdater _updater;
    private readonly LisApiClient _api;
    private readonly StatusState _status;
    private readonly IOptionsMonitor<UpdateOptions> _options;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly ILogger<UpdateService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public UpdateService(ConnectorUpdater updater, LisApiClient api, StatusState status, IOptionsMonitor<UpdateOptions> options, IHostApplicationLifetime lifetime, ILogger<UpdateService> logger)
    {
        _updater = updater; _api = api; _status = status; _options = options; _lifetime = lifetime; _logger = logger;
        _status.UpdateStatus = updater.LoadStatus();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await ConfirmOrRollbackAsync(stoppingToken); }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { _logger.LogError(ex, "Перевірка результату оновлення: {Error}", ex.Message); }

        var nextCheck = DateTime.UtcNow.AddMinutes(1);
        while (!stoppingToken.IsCancellationRequested)
        {
            var opt = _options.CurrentValue;
            try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); } catch { break; }
            // Команда сервера UPDATE (через heartbeat) запускає перевірку негайно, навіть якщо автооновлення вимкнено за розкладом
            var requested = _status.UpdateRequested;
            var scheduled = opt.AutoUpdate && opt.CheckMinutes > 0 && DateTime.UtcNow >= nextCheck;
            if (!requested && !scheduled) continue;
            _status.UpdateRequested = false;
            nextCheck = DateTime.UtcNow.AddMinutes(Math.Max(1, opt.CheckMinutes));
            if (!_api.IsConfigured) continue;
            try { _logger.LogInformation("Перевірка каналу оновлень: {Result}", await CheckNowAsync(stoppingToken)); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { _logger.LogWarning("Автооновлення: {Error}", ex.Message); }
        }
    }

    /// <summary>Нова версія щойно запущена: підтверджуємо її працездатність (перший успішний heartbeat) або відкочуємо.</summary>
    private async Task ConfirmOrRollbackAsync(CancellationToken ct)
    {
        var p = _updater.LoadPending();
        if (p == null) return;
        p.StartCount++;
        _updater.SavePending(p);
        if (Server.ConnectorInfo.Version != p.ToVersion)
        {
            // Запущена не та версія: заміна не відбулась або вже відкочена
            _updater.ClearPending();
            return;
        }
        var deadline = DateTime.UtcNow.AddSeconds(Math.Max(30, _options.CurrentValue.ConfirmTimeoutSec));
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            if (_status.Online)
            {
                _updater.SaveStatus($"OK: оновлено {p.FromVersion} → {p.ToVersion} ({DateTime.Now:dd.MM.yyyy HH:mm})");
                _updater.ClearPending();
                _logger.LogInformation("Оновлення {From} → {To} підтверджено", p.FromVersion, p.ToVersion);
                return;
            }
            await Task.Delay(2000, ct);
        }
        _logger.LogError("Нова версія {To} не підтвердила працездатність за {Sec} с — відкат до {From}", p.ToVersion, _options.CurrentValue.ConfirmTimeoutSec, p.FromVersion);
        var rb = UpdateApplier.Rollback(AppContext.BaseDirectory, p.BackupDir);
        _updater.SaveStatus($"ROLLED_BACK: версія {p.ToVersion} не підтвердила працездатність; {rb.Message}");
        _updater.ClearPending();
        _lifetime.StopApplication();
    }

    /// <summary>Перевірка каналу (за розкладом або командою сервера UPDATE) і запуск встановлення.</summary>
    public async Task<string> CheckNowAsync(CancellationToken ct)
    {
        if (!await _gate.WaitAsync(0, ct)) return "оновлення вже виконується";
        try
        {
            var outcome = await _updater.CheckAndStageAsync(Server.ConnectorInfo.Version, ct);
            if (outcome.Kind is UpdateOutcomeKind.Rejected) _updater.SaveStatus(outcome.Status);
            if (outcome.Kind != UpdateOutcomeKind.Staged) return outcome.Status;
            _updater.LaunchApply(outcome, Server.ConnectorInfo.Version, AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
            await Task.Delay(500, ct);
            _lifetime.StopApplication();
            return outcome.Status;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Команда apply-update (окремий процес): чекає зупинки служби, замінює файли з відкатом при помилці, запускає службу.
    /// Аргументи: --pid --zip --install-dir --data-dir --from --to.
    /// </summary>
    public static async Task<int> RunApplyAsync(Cli.CommandLine cli)
    {
        var dataDir = cli.Get("data-dir") ?? "data";
        var installDir = cli.Get("install-dir") ?? throw new ArgumentException("Потрібен --install-dir");
        var zip = cli.Get("zip") ?? throw new ArgumentException("Потрібен --zip");
        var from = cli.Get("from") ?? "?"; var to = cli.Get("to") ?? "?";
        var updateDir = Path.Combine(dataDir, "update");
        Directory.CreateDirectory(updateDir);
        void Log(string s) { try { File.AppendAllText(Path.Combine(updateDir, "apply.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {s}{Environment.NewLine}"); } catch { } Console.WriteLine(s); }

        if (int.TryParse(cli.Get("pid"), out var pid))
        {
            try { using var parent = Process.GetProcessById(pid); if (!parent.WaitForExit(60_000)) { Log("Служба не зупинилась за 60 с — оновлення скасовано"); return 1; } }
            catch (ArgumentException) { /* процес уже завершився */ }
        }
        string status; int code;
        try
        {
            var staging = UpdateApplier.Extract(zip, Path.Combine(updateDir, "staging"));
            var res = UpdateApplier.Apply(staging, installDir, Path.Combine(updateDir, "backup"), from, to);
            status = res.Ok ? $"INSTALLED: {res.Message}; очікуємо підтвердження нової версії" : $"ROLLED_BACK: {res.Message}";
            code = res.Ok ? 0 : 1;
        }
        catch (Exception ex) { status = $"REJECTED: пакет не застосовано — {ex.Message}"; code = 1; }
        Log(status);
        File.WriteAllText(Path.Combine(updateDir, "status.txt"), status);
        if (code != 0) { try { File.Delete(Path.Combine(updateDir, "pending.json")); } catch { } }
        RestartService(Log);
        await Task.CompletedTask;
        return code;
    }

    /// <summary>Запуск служби після заміни файлів (Windows: sc.exe; Linux: systemctl). Консольний запуск — вручну.</summary>
    private static void RestartService(Action<string> log)
    {
        try
        {
            ProcessStartInfo? psi = null;
            if (OperatingSystem.IsWindows()) psi = new ProcessStartInfo("sc.exe", $"start {Server.ConnectorInfo.ServiceName}");
            else if (OperatingSystem.IsLinux()) psi = new ProcessStartInfo("systemctl", "start medlink-labconnector");
            if (psi == null) return;
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            using var p = Process.Start(psi);
            p?.WaitForExit(30_000);
            log($"Запуск служби: {(p?.ExitCode == 0 ? "виконано" : "код " + p?.ExitCode)}");
        }
        catch (Exception ex) { log("Не вдалося запустити службу автоматично: " + ex.Message); }
    }
}
