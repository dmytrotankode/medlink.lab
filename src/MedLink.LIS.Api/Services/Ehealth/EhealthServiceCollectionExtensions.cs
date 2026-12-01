using MedLink.LIS.Api.Data;

namespace MedLink.LIS.Api.Services.Ehealth;

public static class EhealthServiceCollectionExtensions
{
    public static WebApplicationBuilder AddEhealthIntegration(this WebApplicationBuilder builder)
    {
        var s = builder.Services;
        s.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection("Ehealth").Get<EhealthOptions>() ?? new EhealthOptions());
        s.AddSingleton(sp => new EhealthMockState { JobPendingPolls = Math.Max(0, sp.GetRequiredService<EhealthOptions>().Mock.JobPendingPolls) });
        s.AddSingleton<EhealthReplayState>();
        s.AddTransient<EhealthMockHandler>();
        s.AddTransient<EhealthReplayHandler>();

        s.AddHttpClient(EhealthClient.HttpClientName, (sp, c) =>
            {
                var o = sp.GetRequiredService<EhealthOptions>();
                var baseUrl = o.IsLive ? o.BaseUrl : o.IsSdk ? (o.MedLink.BaseUrl ?? "") : o.IsProxy ? (o.Proxy.BaseUrl ?? "") : o.IsQueue ? "" : "https://ehealth-proxy.mock/";
                if (string.IsNullOrWhiteSpace(baseUrl)) baseUrl = "https://ehealth-proxy.not-configured.invalid/";
                c.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/");
                c.Timeout = Timeout.InfiniteTimeSpan;
            })
            .ConfigurePrimaryHttpMessageHandler(sp =>
            {
                var o = sp.GetRequiredService<EhealthOptions>();
                if (o.IsReal || o.IsQueue) return new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(10) };
                return o.IsReplay ? sp.GetRequiredService<EhealthReplayHandler>() : sp.GetRequiredService<EhealthMockHandler>();
            });

        s.AddHttpClient(DigitalSignatureProxy.HttpClientName);
        s.AddSingleton<DigitalSignatureProxy>();

        s.AddSingleton<IEhealthTokenProvider, StaticEhealthTokenProvider>();
        s.AddSingleton<IEhealthExchangeLog, DbEhealthExchangeLog>();
        s.AddScoped<EhealthIdentity>(sp => new EhealthIdentity(sp.GetRequiredService<EhealthOptions>(), sp.GetRequiredService<LisDbContext>()));
        s.AddScoped<IEhealthTenantIdentity, EhealthTenantIdentity>();
        s.AddSingleton<EhealthProfileMemory>();
        s.AddScoped<LaboratoryEhealthProfileResolver>();
        s.AddScoped<EhealthClient>();
        s.AddScoped<IEhealthGateway>(sp => sp.GetRequiredService<EhealthClient>());
        s.AddScoped<IEhealthClient>(sp => sp.GetRequiredService<EhealthClient>());
        s.AddSingleton<EhealthMockSignSessions>();
        s.AddScoped<EhealthSignerFactory>();
        s.AddScoped<IEhealthSigner>(sp => sp.GetRequiredService<EhealthSignerFactory>().Resolve());
        s.AddScoped<EhealthPackageBuilder>();
        s.AddScoped<EhealthSignService>();
        s.AddScoped<EhealthOutboxService>();
        s.AddSingleton<EhealthOutboxEngine>();
        s.AddHostedService<EhealthOutboxWorker>();
        return builder;
    }
}
