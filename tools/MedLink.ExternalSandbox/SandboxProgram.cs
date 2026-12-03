// Емулятор зовнішніх сервісів ЛІС MedLink (один процес, модулі за префіксами):
//   /pay        еквайринг і POS-термінал;          /prro       ПРРО за протоколом Checkbox;
//   /ehealth    ЄСОЗ preprod у контракті проксі MedLink (+ шлюз черги ehe_outbox);
//   /mis        приймач подій ЛІС і відправник направлень у ЛІС; /mis/hooks/{name} — приймач демо-вебхуків екрана «Інтеграції»;
//   /insurance  страхова (поліс, гарантійний лист, реєстр і акт);  /accounting  бухгалтерія (пакет XML/CSV, проведення);
//   /pbx        АТС (початок дзвінка черговому лікарю);
//   /sandbox    службова сторінка з журналом обміну.
// ЛІС працює з ним справжніми HTTP-клієнтами: перехід на реальний сервіс — лише зміна адреси й ключів у конфігурації ЛІС.
using MedLink.ExternalSandbox.Modules;

namespace MedLink.ExternalSandbox;

public sealed class SandboxProgram
{
    public static void Main(string[] args) => Build(args).Run();

    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection("Sandbox").Get<SandboxOptions>() ?? new SandboxOptions());
        builder.Services.AddSingleton<SandboxJournal>();
        builder.Services.AddSingleton<SandboxStore>();
        builder.Services.AddSingleton<EhealthRegistry>();
        builder.Services.AddSingleton<EheOutboxGateway>();
        builder.Services.AddSingleton<MisReferralSender>();
        builder.Services.AddTransient<JournalOutboundHandler>();
        builder.Services.AddHttpClient(Outbound.ClientName, c => c.Timeout = TimeSpan.FromSeconds(15)).AddHttpMessageHandler<JournalOutboundHandler>();
        builder.Services.AddHostedService<SandboxWorker>();

        var app = builder.Build();
        var options = app.Services.GetRequiredService<SandboxOptions>();
        app.UseMiddleware<JournalMiddleware>();
        PayModule.Map(app);
        PrroModule.Map(app);
        EhealthModule.Map(app);
        MisModule.Map(app);
        InsuranceModule.Map(app);
        AccountingModule.Map(app);
        PbxModule.Map(app);
        HooksModule.Map(app);
        SandboxPage.Map(app);
        app.Logger.LogInformation("Емулятор зовнішніх сервісів: шлюз ehe_outbox {Gateway}, відправник направлень у ЛІС {Mis}",
            string.IsNullOrWhiteSpace(options.Gateway.ConnectionString) ? "вимкнено" : "увімкнено", string.IsNullOrWhiteSpace(options.Mis.LisBaseUrl) ? "вимкнено" : options.Mis.LisBaseUrl);
        return app;
    }
}
