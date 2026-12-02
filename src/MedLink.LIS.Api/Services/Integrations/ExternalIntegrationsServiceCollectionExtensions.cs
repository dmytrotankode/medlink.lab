using MedLink.LIS.Api.Services.Cash.External;

namespace MedLink.LIS.Api.Services.Integrations;

public static class ExternalIntegrationsServiceCollectionExtensions
{
    /// <summary>Клієнти зовнішніх сервісів (еквайр і POS, ПРРО, страхові, бухгалтерія) за конфігурацією Lab:Integrations і Lab:Fiscal:Checkbox.</summary>
    public static IServiceCollection AddExternalIntegrations(this IServiceCollection s)
    {
        s.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection(ExternalIntegrationsOptions.Section).Get<ExternalIntegrationsOptions>() ?? new ExternalIntegrationsOptions());
        s.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection(PrroClientOptions.Section).Get<PrroClientOptions>() ?? new PrroClientOptions());
        s.AddHttpClient(ExternalHttp.ClientName);
        s.AddSingleton<AcquiringClient>();
        s.AddScoped<PosTerminalClient>();
        s.AddScoped<PrroCheckboxClient>();
        s.AddScoped<InsuranceExchangeService>();
        s.AddScoped<AccountingExchangeService>();
        s.AddHostedService<ExternalExchangeWorker>();
        return s;
    }
}
