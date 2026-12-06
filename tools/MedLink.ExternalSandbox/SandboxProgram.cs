// Стенди зовнішніх систем ЛІС MedLink (один процес, модулі за префіксами):
//   /pay        банк-еквайр і POS-термінал;          /prro       ПРРО за протоколом Checkbox;
//   /ehealth    ЄСОЗ preprod у контракті проксі MedLink (+ шлюз черги ehe_outbox);
//   /mis        МІС лікарні: приймач подій ЛІС, направлення/скасування/лист призначень у ЛІС; /mis/hooks/{name} — демо-вебхуки;
//   /insurance  страхова (поліс, гарантійний лист, реєстр і акт);  /accounting  бухгалтерія (пакет XML/CSV, проведення);
//   /pbx        АТС (початок дзвінка черговому лікарю);
//   /notify     SMS і Viber (API TurboSMS), боти Viber і Telegram, «телефон пацієнта»; IMAP-скринька лабораторії (Sandbox:Notify:Imap);
//   /sandbox    пульт оператора: сценарії відповідей кожної системи, журнал обміну, дії «зовнішньої сторони».
// ЛІС працює зі стендами справжніми HTTP-клієнтами: перехід на реальний сервіс — лише зміна адреси й ключів у конфігурації ЛІС.
// За nginx під /lab-v2/sandbox/ задайте Sandbox:PathBase=/lab-v2 — посилання пульту будуються від нього.
using MedLink.ExternalSandbox.Modules;
using MedLink.ExternalSandbox.Modules.Notify;

namespace MedLink.ExternalSandbox;

public sealed class SandboxProgram
{
    public static void Main(string[] args) => Build(args).Run();

    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        var s = builder.Services;
        s.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection("Sandbox").Get<SandboxOptions>() ?? new SandboxOptions());
        s.AddSingleton(sp =>
        {
            var db = new SandboxDatabase(sp.GetRequiredService<SandboxOptions>(), sp.GetRequiredService<ILogger<SandboxDatabase>>());
            db.Initialize();
            return db;
        });
        s.AddSingleton(sp => new SandboxStore(sp.GetRequiredService<SandboxOptions>(), sp.GetService<IHostEnvironment>(), sp.GetRequiredService<ILogger<SandboxStore>>(), sp.GetRequiredService<SandboxDatabase>()));
        s.AddSingleton(sp => new SandboxJournal(sp.GetRequiredService<SandboxOptions>(), sp.GetRequiredService<SandboxDatabase>(), sp.GetRequiredService<ILogger<SandboxJournal>>()));
        s.AddSingleton(sp => new ScenarioEngine(sp.GetRequiredService<SandboxStore>()));
        s.AddSingleton(sp => new EhealthRegistry(sp.GetRequiredService<SandboxStore>(), sp.GetRequiredService<SandboxOptions>(), sp.GetRequiredService<ScenarioEngine>()));
        s.AddSingleton(sp => new EheOutboxGateway(sp.GetRequiredService<SandboxOptions>(), sp.GetRequiredService<EhealthRegistry>(), sp.GetRequiredService<SandboxStore>(),
            sp.GetRequiredService<SandboxJournal>(), sp.GetRequiredService<ILogger<EheOutboxGateway>>(), sp.GetRequiredService<ScenarioEngine>()));
        s.AddSingleton(sp => new MisLisClient(sp.GetRequiredService<SandboxOptions>(), sp.GetRequiredService<IHttpClientFactory>()));
        s.AddSingleton(sp => new MisReferralSender(sp.GetRequiredService<SandboxOptions>(), sp.GetRequiredService<SandboxStore>(), sp.GetRequiredService<IHttpClientFactory>(), sp.GetRequiredService<MisLisClient>()));

        ISandboxModule[] modules = { new PaySystem(), new PrroSystem(), new EhealthSystem(), new MisSystem(), new InsuranceSystem(), new AccountingSystem(), new PbxSystem(), new NotifySystem() };
        s.AddSingleton(new ModuleRegistry(modules));
        s.AddTransient<JournalOutboundHandler>();
        s.AddHttpClient(Outbound.ClientName, c => c.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<JournalOutboundHandler>();
        s.AddHostedService<SandboxWorker>();
        s.AddSingleton(sp => new ImapServer(sp.GetRequiredService<SandboxOptions>(), sp.GetRequiredService<SandboxStore>(), sp.GetRequiredService<SandboxJournal>(), sp.GetRequiredService<ILogger<ImapServer>>()));
        s.AddHostedService(sp => sp.GetRequiredService<ImapServer>());

        var app = builder.Build();
        var options = app.Services.GetRequiredService<SandboxOptions>();
        var registry = app.Services.GetRequiredService<ModuleRegistry>();
        var db = app.Services.GetRequiredService<SandboxDatabase>();
        if (!string.IsNullOrWhiteSpace(options.PathBase)) app.UsePathBase("/" + options.PathBase.Trim('/'));
        app.Use((ctx, next) => SandboxConsole.OperatorGuard(ctx, () => next(ctx)));
        app.UseMiddleware<ExchangeMiddleware>();
        foreach (var m in registry.All) m.Map(app);
        SandboxConsole.Map(app, registry);
        app.Logger.LogInformation("Стенди зовнішніх систем: база {Db}, шлюз ehe_outbox {Gateway}, МІС → ЛІС {Mis}, префікс {PathBase}",
            db.Enabled ? db.DatabaseName : db.Configured ? "недоступна: " + db.LastError : "не налаштовано (пам'ять/файл)",
            string.IsNullOrWhiteSpace(options.Gateway.ConnectionString) ? "вимкнено" : "увімкнено",
            string.IsNullOrWhiteSpace(options.Mis.LisBaseUrl) && options.Mis.Organizations.Count == 0 ? "вимкнено" : "увімкнено", options.PathBase ?? "—");
        return app;
    }
}
