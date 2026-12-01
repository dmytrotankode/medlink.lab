namespace MedLink.LIS.Api.Services.Integrations;

/// <summary>
/// Зовнішні сервіси (секція Lab:Integrations; змінні середовища Lab__Integrations__*). Адреса порожня — сервіс не налаштовано:
/// на екрані відповідні дії не показуються, API повертає 409 INTEGRATION_NOT_CONFIGURED. Секрети задаються лише через змінні середовища.
/// </summary>
public sealed class ExternalIntegrationsOptions
{
    public const string Section = "Lab:Integrations";

    public PaymentProviderOptions Payment { get; set; } = new();
    public InsuranceIntegrationOptions Insurance { get; set; } = new();
    public AccountingIntegrationOptions Accounting { get; set; } = new();
    /// <summary>Фоновий обробник (дочитування рішень страхової, актів, проведень). null — увімкнено поза Testing.</summary>
    public bool? WorkerEnabled { get; set; }
    public int PollIntervalSeconds { get; set; } = 30;
    public int TimeoutSeconds { get; set; } = 20;
}

/// <summary>Платіжний провайдер (еквайр) і POS-термінали.</summary>
public sealed class PaymentProviderOptions
{
    public string? BaseUrl { get; set; }
    /// <summary>Токен мерчанта (заголовок X-Token).</summary>
    public string? Token { get; set; }
    /// <summary>Секрет перевірки підпису callback провайдера.</summary>
    public string? CallbackSecret { get; set; }
    /// <summary>Публічна адреса ЛІС для callback (напр. https://host/lab-v2). Порожньо — без callback, лише опитування статусу.</summary>
    public string? CallbackBaseUrl { get; set; }
    /// <summary>Термінали кас: код каси ЛІС → ідентифікатор термінала в провайдера.</summary>
    public Dictionary<string, string> Terminals { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Скільки чекати, поки пацієнт прикладе картку.</summary>
    public int ApprovalTimeoutSeconds { get; set; } = 90;
    public int PollIntervalMs { get; set; } = 1000;

    public bool IsConfigured => Uri.TryCreate(BaseUrl, UriKind.Absolute, out _) && !string.IsNullOrWhiteSpace(Token);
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
