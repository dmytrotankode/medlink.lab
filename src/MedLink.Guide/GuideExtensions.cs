using System.Text.Json;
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

    public static IReadOnlyList<(string Name, byte[] Content)> SeedBundles()
    {
        var asm = typeof(GuideExtensions).Assembly;
        var list = new List<(string, byte[])>();
        foreach (var name in asm.GetManifestResourceNames().Where(x => x.StartsWith("MedLink.Guide.Seed.", StringComparison.Ordinal) && x.EndsWith(".json")).OrderBy(x => x, StringComparer.Ordinal))
        {
            using var stream = asm.GetManifestResourceStream(name)!;
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            list.Add((name, copy.ToArray()));
        }
        return list;
    }

    public static async Task<bool> SeedBundleAsync(this GuideService service, byte[] content, GuideUser user)
    {
        var bundle = JsonSerializer.Deserialize<GuideBundle>(content, GuideJson.Options);
        if (bundle?.App?.Code == null) return false;
        await service.ImportAsync(bundle.App.Code, bundle, user);
        return true;
    }
}
