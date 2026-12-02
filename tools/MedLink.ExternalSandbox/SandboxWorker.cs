using MedLink.ExternalSandbox.Modules;

namespace MedLink.ExternalSandbox;

/// <summary>Фоновий обробник: термінал і callback, рішення страхової, проведення в бухгалтерії, шлюз черги ЄСОЗ, автовідправка направлень, збереження стану.</summary>
public sealed class SandboxWorker : BackgroundService
{
    private readonly IServiceProvider _sp;
    private readonly SandboxOptions _o;
    private readonly ILogger<SandboxWorker> _log;

    public SandboxWorker(IServiceProvider sp, SandboxOptions o, ILogger<SandboxWorker> log) { _sp = sp; _o = o; _log = log; }

    /// <summary>Один прохід усіх модулів (використовують і тести).</summary>
    public static async Task TickAsync(IServiceProvider sp, CancellationToken ct)
    {
        var store = sp.GetRequiredService<SandboxStore>();
        var o = sp.GetRequiredService<SandboxOptions>();
        await PayModule.TickAsync(store, o, sp.GetRequiredService<IHttpClientFactory>(), sp.GetRequiredService<SandboxJournal>(), ct);
        InsuranceModule.Tick(store, o);
        AccountingModule.Tick(store);
        store.Flush();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_sp.GetRequiredService<IConfiguration>().GetValue("Sandbox:Worker", true)) return;
        var gateway = _sp.GetRequiredService<EheOutboxGateway>();
        var sender = _sp.GetRequiredService<MisReferralSender>();
        var lastGateway = DateTime.MinValue; var lastMis = DateTime.UtcNow;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(_sp, stoppingToken);
                if (gateway.Enabled && DateTime.UtcNow - lastGateway >= TimeSpan.FromSeconds(Math.Max(1, _o.Gateway.PollSeconds)))
                {
                    lastGateway = DateTime.UtcNow;
                    await gateway.RunOnceAsync(stoppingToken);
                }
                if (_o.Mis.AutoSendMinutes > 0 && sender.Configured && DateTime.UtcNow - lastMis >= TimeSpan.FromMinutes(_o.Mis.AutoSendMinutes))
                {
                    lastMis = DateTime.UtcNow;
                    await sender.SendAsync(null, stoppingToken);
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogWarning(ex, "Помилка проходу емулятора"); }
            try { await Task.Delay(Math.Max(200, _o.TickMs), stoppingToken); } catch (OperationCanceledException) { break; }
        }
        _sp.GetRequiredService<SandboxStore>().Flush();
    }
}
