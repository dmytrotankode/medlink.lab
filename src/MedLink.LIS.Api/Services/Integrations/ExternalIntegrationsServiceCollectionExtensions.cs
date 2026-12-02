using MedLink.LIS.Api.Services.Cash;
using MedLink.LIS.Api.Services.Cash.External;

namespace MedLink.LIS.Api.Services.Integrations;

public static class ExternalIntegrationsServiceCollectionExtensions
{
    /// <summary>
    /// Клієнти зовнішніх сервісів: страхові й бухгалтерія (Lab:Integrations), еквайр і POS-термінал (Lab:Cash:Pos, IPaymentTerminal ACQUIRING),
    /// ПРРО Checkbox (Lab:Cash:Fiscal, IFiscalRegistrar CHECKBOX).
    /// </summary>
    public static IServiceCollection AddExternalIntegrations(this IServiceCollection s)
    {
        s.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection(ExternalIntegrationsOptions.Section).Get<ExternalIntegrationsOptions>() ?? new ExternalIntegrationsOptions());
        s.AddHttpClient(ExternalHttp.ClientName);
        s.AddSingleton<AcquiringClient>();
        s.AddScoped<PosTerminalClient>();
        s.AddScoped<PrroCheckboxClient>();
        s.AddScoped<IPaymentTerminal, AcquiringPaymentTerminal>();
        s.AddScoped<IFiscalRegistrar, CheckboxFiscalRegistrar>();
        s.AddScoped<InsuranceExchangeService>();
        s.AddScoped<AccountingExchangeService>();
        s.AddHostedService<ExternalExchangeWorker>();
        return s;
    }
}
