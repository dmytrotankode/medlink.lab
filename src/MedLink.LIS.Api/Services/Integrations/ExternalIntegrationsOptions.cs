namespace MedLink.LIS.Api.Services.Integrations;

/// <summary>
/// Зовнішні сервіси (секція Lab:Integrations; змінні середовища Lab__Integrations__*). Адреса порожня — сервіс не налаштовано:
/// на екрані відповідні дії не показуються, API повертає 409 INTEGRATION_NOT_CONFIGURED. Секрети задаються лише через змінні середовища.
/// </summary>
public sealed class ExternalIntegrationsOptions
{
    public const string Section = "Lab:Integrations";

    public InsuranceIntegrationOptions Insurance { get; set; } = new();
    public AccountingIntegrationOptions Accounting { get; set; } = new();
    /// <summary>АТС для набору дзвінка черговому лікарю з ЛІС (click-to-call). Не налаштовано — лише посилання tel:.</summary>
    public PbxIntegrationOptions Pbx { get; set; } = new();
    /// <summary>Фоновий обробник (дочитування рішень страхової, актів, проведень). null — увімкнено поза Testing.</summary>
    public bool? WorkerEnabled { get; set; }
    public int PollIntervalSeconds { get; set; } = 30;
    public int TimeoutSeconds { get; set; } = 20;
}

/// <summary>Страхові компанії: ключ — код платника ЛІС (lab_payer.code), напр. INGO-BASIC; Default — для решти страхових платників.</summary>
public sealed class InsuranceIntegrationOptions
{
    public Dictionary<string, InsurerEndpoint> Insurers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public InsurerEndpoint? Default { get; set; }

    public InsurerEndpoint? For(string? payerCode) =>
        payerCode != null && Insurers.TryGetValue(payerCode, out var e) && e.IsConfigured ? e : Default is { IsConfigured: true } d ? d : null;

    public bool IsConfigured => Insurers.Values.Any(e => e.IsConfigured) || Default?.IsConfigured == true;
}

public sealed class InsurerEndpoint
{
    /// <summary>Адреса API страхової (до /v1), напр. https://api.insurer.ua/insurance.</summary>
    public string? BaseUrl { get; set; }
    /// <summary>Токен клініки (заголовок Client-Token).</summary>
    public string? ClientToken { get; set; }
    public bool IsConfigured => Uri.TryCreate(BaseUrl, UriKind.Absolute, out _) && !string.IsNullOrWhiteSpace(ClientToken);
}

/// <summary>Бухгалтерська система (BAS/1С): прийом пакетів обміну.</summary>
public sealed class AccountingIntegrationOptions
{
    public string? BaseUrl { get; set; }
    public string? ApiKey { get; set; }
    /// <summary>XML (пакет обміну) або CSV (реєстр).</summary>
    public string Format { get; set; } = "XML";
    /// <summary>ЄДРПОУ організації в заголовку пакета.</summary>
    public string? OrganizationEdrpou { get; set; }
    public bool IsConfigured => Uri.TryCreate(BaseUrl, UriKind.Absolute, out _) && !string.IsNullOrWhiteSpace(ApiKey);
}

/// <summary>АТС: початок дзвінка з робочого місця. BaseUrl — до /pbx/api/v1, ApiKey — заголовок X-Api-Key, Extension — внутрішній номер, з якого набирається дзвінок.</summary>
public sealed class PbxIntegrationOptions
{
    public string? BaseUrl { get; set; }
    public string? ApiKey { get; set; }
    public string? Extension { get; set; }
    public bool IsConfigured => Uri.TryCreate(BaseUrl, UriKind.Absolute, out _) && !string.IsNullOrWhiteSpace(ApiKey);
}
