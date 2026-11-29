namespace MedLink.LIS.Api.Services.Mis;

public static class MisProviders
{
    public const string Evomis = "evomis";
}

/// <summary>Постачальник МІС. Адреса запиту береться з організації та рядка «Наша МІС», не з BaseUrl.</summary>
public sealed class MisOptions
{
    public const string SectionName = "Mis";
    public string Provider { get; set; } = MisProviders.Evomis;
    public string BaseUrl { get; set; } = "";
}
