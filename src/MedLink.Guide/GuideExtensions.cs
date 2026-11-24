using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.Guide;

public static class GuideExtensions
{
    public static IServiceCollection AddGuide(this IServiceCollection services, IConfiguration? configuration, Action<GuideOptions>? configure)
    {
        var options = new GuideOptions();
        configuration?.GetSection("Guide").Bind(options);
        configure?.Invoke(options);
        if (options.ConfigureDb == null) throw new InvalidOperationException("Guide: не задано ConfigureDb.");

        services.AddSingleton(options);
        services.AddDbContext<GuideDbContext>((sp, o) => sp.GetRequiredService<GuideOptions>().ConfigureDb!(sp, o));
        services.AddScoped(sp =>
        {
            var db = sp.GetRequiredService<GuideDbContext>();
            options.PrepareDb?.Invoke(sp, db);
            return new GuideService(db, options);
        });
        return services;
    }
}
