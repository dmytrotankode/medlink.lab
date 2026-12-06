namespace MedLink.ExternalSandbox;

/// <summary>
/// Фоновий обробник: проходи модулів (рішення термінала й callback, рішення страхової, проведення в бухгалтерії, шлюз черги ЄСОЗ,
/// автопотік направлень МІС), збереження стану, очищення журналу за терміном зберігання.
/// </summary>
public sealed class SandboxWorker : BackgroundService
{
    private readonly IServiceProvider _sp;
    private readonly SandboxOptions _o;
    private readonly ILogger<SandboxWorker> _log;
    private DateTime _lastPurge = DateTime.MinValue;

    public SandboxWorker(IServiceProvider sp, SandboxOptions o, ILogger<SandboxWorker> log) { _sp = sp; _o = o; _log = log; }

    /// <summary>Один прохід усіх модулів (використовують і тести).</summary>
    public static async Task TickAsync(IServiceProvider sp, CancellationToken ct)
    {
        var log = sp.GetService<ILogger<SandboxWorker>>();
        foreach (var m in sp.GetRequiredService<ModuleRegistry>().All)
        {
            try { await m.TickAsync(sp, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { log?.LogWarning(ex, "Помилка проходу модуля {Module}", m.Code); }
        }
        sp.GetRequiredService<SandboxStore>().Flush();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_sp.GetRequiredService<IConfiguration>().GetValue("Sandbox:Worker", true)) return;
        var journal = _sp.GetRequiredService<SandboxJournal>();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(_sp, stoppingToken);
                if (DateTime.UtcNow - _lastPurge > TimeSpan.FromHours(1))
                {
                    _lastPurge = DateTime.UtcNow;
                    await journal.PurgeAsync(_o.Database.RetentionDays);
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogWarning(ex, "Помилка проходу стендів"); }
            try { await Task.Delay(Math.Max(200, _o.TickMs), stoppingToken); } catch (OperationCanceledException) { break; }
        }
        _sp.GetRequiredService<SandboxStore>().Flush();
        await journal.FlushAsync();
    }
}
