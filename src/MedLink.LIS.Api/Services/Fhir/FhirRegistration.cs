// Реєстрація FHIR-інтерфейсу та екрана «Інтеграції» (вебхуки подій, доставка) у контейнері.
namespace MedLink.LIS.Api.Services.Fhir;

public static class FhirRegistration
{
    public static IServiceCollection AddFhirIntegrations(this IServiceCollection services, IConfiguration cfg)
    {
        // параметри читаються з остаточної конфігурації застосунку (а не з тієї, що є на момент реєстрації)
        services.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection(FhirOptions.SectionName).Get<FhirOptions>() ?? new FhirOptions());
        services.AddSingleton<FhirBaseUrl>();
        services.AddSingleton<IntegrationHttp>();
        services.AddSingleton<IntegrationDeliveryEngine>();
        services.AddScoped<FhirAccessService>();
        services.AddScoped<FhirReadService>();
        services.AddScoped<FhirOrderService>();
        services.AddScoped<FhirSubscriptionService>();
        services.AddScoped<WebhookService>();
        services.AddScoped<DemoIntegrationsSeeder>();
        services.AddHostedService<IntegrationDeliveryWorker>();
        return services;
    }
}
