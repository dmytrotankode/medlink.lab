// Підключення моста до МІС MedLink одним рядком у Program.cs. Артем може не брати цей пакет: достатньо прибрати рядок виклику,
// каталог Services/MedLinkBridge, MedLinkController і три місця виклику IMisRecords (OrderService, PatientService, OrgDictionaryService).
using Microsoft.Extensions.Options;

namespace MedLink.LIS.Api.Services.MedLinkBridge;

public static class MedLinkBridgeServiceCollectionExtensions
{
    /// <summary>Реєструє мережеві адаптери моста. Поки Lab:MedLink:Enabled=false (за замовчуванням), нічого не підключається й не змінюється.</summary>
    public static WebApplicationBuilder AddMedLinkBridge(this WebApplicationBuilder builder)
    {
        builder.Services.Configure<MedLinkOptions>(builder.Configuration.GetSection(MedLinkOptions.Section));
        builder.Services.AddSingleton<IMedLinkDirectory>(sp => new MedLinkDirectory(sp.GetRequiredService<IOptions<MedLinkOptions>>().Value,
            sp.GetRequiredService<IConfiguration>().GetConnectionString("DefaultConnection")));
        builder.Services.AddScoped<MedLinkSyncService>();
        builder.Services.AddScoped<IMisRecords, MisRecords>();
        return builder;
    }
}
