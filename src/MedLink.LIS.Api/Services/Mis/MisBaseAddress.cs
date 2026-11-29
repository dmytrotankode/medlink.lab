using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Mis;

/// <summary>
/// Адреса запиту до МІС. Рядок «Наша МІС» — запасний варіант.
/// Mis:BaseUrl з appsettings сюди не входить.
/// Адреса живе в mis_organization_address і не залежить від того, чи організація вже імпортована.
/// </summary>
public static class MisBaseAddress
{
    public const string SettingName = "Mis:DefaultBaseUrl";
    public static string SettingCaption => ApiText.Mis.MessageDefaultAddressCaption;
    public const string DefaultValue = "https://mis-test.medlink.healthcare/link/api";
    public static string AddressIsRequired => ApiText.Mis.ValidationAddressRequired;
    public static string AddressIsInvalid => ApiText.Mis.ValidationAddressInvalid;
    /// <summary>Довжина колонки mis_organization_address.base_url.</summary>
    public const int MaxLength = 512;

    public static string SettingId => DeterministicGuid.For(SettingName);

    public static async Task<string?> DefaultAsync(LisDbContext db, CancellationToken cancellationToken = default)
    {
        var value = await db.ApplicationSettings.AsNoTracking()
            .Where(s => s.Name == SettingName && s.IsEnabled && s.RecordState == RecordStates.Active)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(cancellationToken);
        return RequestRoot(value);
    }

    /// <summary>Збережена адреса організації або «Наша МІС», якщо її ще не зберігали.</summary>
    public static async Task<string?> ForOrganizationAsync(LisDbContext db, string organizationId, CancellationToken cancellationToken = default)
    {
        var saved = await db.MisOrganizationAddresses.AsNoTracking()
            .Where(a => a.OrganizationId == organizationId)
            .Select(a => a.BaseUrl)
            .FirstOrDefaultAsync(cancellationToken);
        return RequestRoot(saved) ?? await DefaultAsync(db, cancellationToken);
    }

    /// <summary>Зберегти адресу; рядок org_organization при цьому не створюється.</summary>
    public static async Task<string> SaveAsync(LisDbContext db, string organizationId, string baseUrl, CancellationToken cancellationToken = default)
    {
        var row = await db.MisOrganizationAddresses.FirstOrDefaultAsync(a => a.OrganizationId == organizationId, cancellationToken);
        if (row == null)
        {
            row = new MisOrganizationAddress { OrganizationId = organizationId };
            db.MisOrganizationAddresses.Add(row);
        }
        else row.ModifiedOn = DateTime.UtcNow;
        row.BaseUrl = baseUrl;
        await db.SaveChangesAsync(cancellationToken);
        return baseUrl;
    }

    public static string? RequestRoot(string? value)
    {
        var trimmed = value?.Trim().TrimEnd('/');
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
