namespace MedLink.ExternalSandbox;

/// <summary>Налаштування емулятора (секція Sandbox; змінні середовища Sandbox__*).</summary>
public sealed class SandboxOptions
{
    /// <summary>Файл стану. Порожньо — стан лише в пам'яті.</summary>
    public string? StateFile { get; set; } = "App_Data/sandbox-state.json";
    /// <summary>Скільки записів тримати в журналі запитів.</summary>
    public int JournalSize { get; set; } = 500;
    /// <summary>Період фонового обробника (схвалення на терміналі, рішення страхової, проведення в бухгалтерії, черга ЄСОЗ), мс.</summary>
    public int TickMs { get; set; } = 1000;

    public PayOptions Pay { get; set; } = new();
    public PrroOptions Prro { get; set; } = new();
    public EhealthSandboxOptions Ehealth { get; set; } = new();
    public MisSandboxOptions Mis { get; set; } = new();
    public InsuranceSandboxOptions Insurance { get; set; } = new();
    public AccountingSandboxOptions Accounting { get; set; } = new();
    public GatewayOptions Gateway { get; set; } = new();
    public PbxOptions Pbx { get; set; } = new();
}

public sealed class PbxOptions
{
    /// <summary>Ключ АТС (заголовок X-Api-Key). Порожньо — будь-який непорожній.</summary>
    public string? ApiKey { get; set; }
    /// <summary>Скільки секунд дзвонить апарат лікаря до відповіді.</summary>
    public int RingSeconds { get; set; } = 3;
}

public sealed class PayOptions
{
    /// <summary>Ключ мерчанта (заголовок X-Token). Порожньо — будь-який непорожній ключ.</summary>
    public string? MerchantToken { get; set; }
    /// <summary>Секрет підпису callback (HMAC-SHA256 від «timestamp.body»).</summary>
    public string? CallbackSecret { get; set; }
    /// <summary>За скільки секунд картка «прикладається» до термінала.</summary>
    public int TerminalApproveSeconds { get; set; } = 3;
    public List<string> Terminals { get; set; } = new() { "T-0001", "T-0002", "T-0003" };
}

public sealed class PrroOptions
{
    /// <summary>Ключі ліцензій кас, яким дозволено вхід (порожньо — будь-який).</summary>
    public List<string> LicenseKeys { get; set; } = new();
    /// <summary>PIN касира. Порожньо — будь-який непорожній.</summary>
    public string? PinCode { get; set; }
    /// <summary>Фіскальний номер ПРРО, що повертається в чеках.</summary>
    public string FiscalNumber { get; set; } = "4000123456";
    /// <summary>Адреса сторінки перевірки чека (база QR-посилання).</summary>
    public string CheckBaseUrl { get; set; } = "https://cabinet.tax.gov.ua/cashregs/check";
}

public sealed class EhealthSandboxOptions
{
    /// <summary>Скільки опитувань job повертає pending перед результатом.</summary>
    public int JobPendingPolls { get; set; } = 1;
    /// <summary>Вимагати вхід користувача (auth) перед викликами.</summary>
    public bool RequireSession { get; set; }
    public string? RedirectUri { get; set; }
}

public sealed class MisSandboxOptions
{
    /// <summary>Секрет перевірки підпису вебхука подій ЛІС (той самий, що MisDelivery:Secret у ЛІС).</summary>
    public string? WebhookSecret { get; set; }
    /// <summary>Допустиме відхилення X-MedLink-Timestamp, с.</summary>
    public int TimestampToleranceSeconds { get; set; } = 300;
    /// <summary>Адреса ЛІС для відправки направлень (напр. http://127.0.0.1:5068).</summary>
    public string? LisBaseUrl { get; set; }
    /// <summary>Токен доступу до ЛІС (Authorization: Bearer).</summary>
    public string? LisAccessToken { get; set; }
    /// <summary>Додаткові заголовки запиту до ЛІС.</summary>
    public Dictionary<string, string> LisHeaders { get; set; } = new();
    /// <summary>Пацієнт ЛІС (mis_patient_card.id) для направлень. Порожньо — береться з GET patients.</summary>
    public string? PatientId { get; set; }
    /// <summary>Автоматична відправка направлень кожні N хвилин (0 — лише кнопкою).</summary>
    public int AutoSendMinutes { get; set; }
    /// <summary>Набір послуг направлення: код втручання МІС → показники.</summary>
    public List<MisReferralTemplate> Templates { get; set; } = new()
    {
        new() { Name = "Загальний аналіз крові", Items = { new() { InterventionCode = "DEMO-LAB-CBC", Indicators = { "WBC", "RBC", "HGB", "HCT", "PLT" } } } },
        new() { Name = "Біохімія базова", Items = { new() { InterventionCode = "DEMO-LAB-BIO", Indicators = { "GLU", "CREAT", "UREA", "CRP" } } } },
        new() { Name = "Коагулограма", Items = { new() { InterventionCode = "DEMO-LAB-COAG", Indicators = { "PT", "INR", "APTT" } } } }
    };
}

public sealed class MisReferralTemplate
{
    public string Name { get; set; } = "";
    public List<MisReferralTemplateItem> Items { get; set; } = new();
}

public sealed class MisReferralTemplateItem
{
    public string InterventionCode { get; set; } = "";
    public List<string> Indicators { get; set; } = new();
}

public sealed class InsuranceSandboxOptions
{
    /// <summary>Токени клієнтів (заголовок Client-Token). Порожньо — будь-який непорожній.</summary>
    public List<string> ClientTokens { get; set; } = new();
    /// <summary>Через скільки секунд страхова ухвалює рішення щодо гарантійного листа (0 — лише кнопкою).</summary>
    public int DecisionSeconds { get; set; } = 5;
    /// <summary>Через скільки секунд реєстр обробляється й формується акт.</summary>
    public int RegistrySeconds { get; set; } = 5;
    /// <summary>Ліміт суми однієї послуги в гарантійному листі; дорожчі послуги не погоджуються.</summary>
    public decimal ServiceLimit { get; set; } = 5000m;
}

public sealed class AccountingSandboxOptions
{
    /// <summary>Ключ (заголовок X-Api-Key). Порожньо — будь-який непорожній.</summary>
    public string? ApiKey { get; set; }
    /// <summary>Через скільки секунд пакет проводиться.</summary>
    public int PostSeconds { get; set; } = 3;
}

public sealed class GatewayOptions
{
    /// <summary>Рядок підключення до бази ЛІС (PostgreSQL) з таблицею ehe_outbox. Порожньо — шлюз вимкнено.</summary>
    public string? ConnectionString { get; set; }
    /// <summary>Організації, для яких встановлюється app.tenant_id (коли роль без BYPASSRLS). Порожньо — без встановлення.</summary>
    public List<string> TenantIds { get; set; } = new();
    public int PollSeconds { get; set; } = 3;
    public int LockSeconds { get; set; } = 60;
    public int MaxAttempts { get; set; } = 5;
    public string WorkerId { get; set; } = "medlink-gateway-sandbox";
}
