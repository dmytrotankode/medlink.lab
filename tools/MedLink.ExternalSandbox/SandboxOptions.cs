namespace MedLink.ExternalSandbox;

/// <summary>Налаштування емулятора (секція Sandbox; змінні середовища Sandbox__*).</summary>
public sealed class SandboxOptions
{
    /// <summary>Файл стану. Порожньо — стан лише в пам'яті.</summary>
    public string? StateFile { get; set; } = "App_Data/sandbox-state.json";
    /// <summary>Скільки записів тримати в журналі в пам'яті (без бази — це весь журнал).</summary>
    public int JournalSize { get; set; } = 500;
    /// <summary>Найбільша довжина тіла запиту чи відповіді в журналі, символів.</summary>
    public int JournalBodyLimit { get; set; } = 16000;
    /// <summary>Період фонового обробника (схвалення на терміналі, рішення страхової, проведення в бухгалтерії, черга ЄСОЗ), мс.</summary>
    public int TickMs { get; set; } = 1000;
    /// <summary>Префікс шляху за зворотним проксі (напр. /lab-v2: пульт відкривається як /lab-v2/sandbox/). Порожньо — без префікса.</summary>
    public string? PathBase { get; set; }
    /// <summary>Ключ оператора пульту (/sandbox). Порожньо — пульт без входу (на стенді його закриває basic auth nginx).</summary>
    public string? OperatorKey { get; set; }
    /// <summary>Сценарій «Без відповіді»: скільки секунд тримати запит до відповіді 504 (клієнт ЛІС зазвичай здається раніше).</summary>
    public int TimeoutHoldSeconds { get; set; } = 120;
    /// <summary>Найбільша затримка сценарію «Повільно» чи правила, с.</summary>
    public int MaxDelaySeconds { get; set; } = 300;
    public SandboxDatabaseOptions Database { get; set; } = new();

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
    /// <summary>Застаріле: статичний токен доступу до ЛІС (те саме, що LisAuth Mode=Token).</summary>
    public string? LisAccessToken { get; set; }
    /// <summary>Сервісний акаунт МІС у ЛІС (без токена користувача): Token | StandLogin | ClientCredentials.</summary>
    public MisLisAuthOptions LisAuth { get; set; } = new();
    /// <summary>Організації ЛІС, куди МІС надсилає направлення (кожна — свій сервісний акаунт). Порожньо — одна організація з LisAuth.</summary>
    public List<MisOrganizationOptions> Organizations { get; set; } = new();
    /// <summary>Додаткові заголовки запиту до ЛІС.</summary>
    public Dictionary<string, string> LisHeaders { get; set; } = new();
    /// <summary>Пацієнт ЛІС (mis_patient_card.id) для направлень. Порожньо — береться з GET patients.</summary>
    public string? PatientId { get; set; }
    /// <summary>Автоматична відправка направлень кожні N хвилин (0 — лише кнопкою). Використовує й диригент дня.</summary>
    public int AutoSendMinutes { get; set; }
    /// <summary>Години автовідправки за київським часом, напр. «07-19». Порожньо — цілодобово.</summary>
    public string? AutoSendHours { get; set; }
    /// <summary>Послуги направлення з каталогу організації (GET api/v1/lab/mis/catalog), а не з шаблонів Templates.</summary>
    public bool CatalogTemplates { get; set; } = true;
    /// <summary>Скільки хвилин тримати каталог організації в кеші (далі — перевірка з ETag).</summary>
    public int CatalogCacheMinutes { get; set; } = 10;
    /// <summary>Скільки послуг каталогу в одному направленні (випадково 1…N).</summary>
    public int ServicesPerReferral { get; set; } = 2;
    /// <summary>Частка CITO серед згенерованих направлень, %.</summary>
    public int CitoPercent { get; set; } = 8;
    /// <summary>Частка стаціонарних направлень, %.</summary>
    public int InpatientPercent { get; set; } = 60;
    public List<string> Departments { get; set; } = new() { "Терапевтичне відділення", "Кардіологічне відділення", "Хірургічне відділення", "Неврологічне відділення", "Приймальне відділення (ЕМД)" };
    public List<string> Doctors { get; set; } = new() { "Коваленко Олена Петрівна", "Мельник Андрій Іванович", "Шевченко Ірина Миколаївна", "Бондар Сергій Олегович" };
    /// <summary>Лист призначень стаціонару (з 01.01): розклад на N діб, перше виконання о годині Hour за Києвом.</summary>
    public MisPrescriptionOptions Prescriptions { get; set; } = new();
    /// <summary>Набір послуг направлення: код втручання МІС → показники (кнопки шаблонів і запасний варіант без каталогу).</summary>
    public List<MisReferralTemplate> Templates { get; set; } = new()
    {
        new() { Name = "Загальний аналіз крові", Items = { new() { InterventionCode = "DEMO-LAB-CBC", Indicators = { "WBC", "RBC", "HGB", "HCT", "PLT" } } } },
        new() { Name = "Біохімія базова", Items = { new() { InterventionCode = "DEMO-LAB-BIO", Indicators = { "GLU", "CREAT", "UREA", "CRP" } } } },
        new() { Name = "Коагулограма", Items = { new() { InterventionCode = "DEMO-LAB-COAG", Indicators = { "PT", "INR", "APTT" } } } }
    };
}

public static class MisAuthModes
{
    public const string None = "None", Token = "Token", StandLogin = "StandLogin", ClientCredentials = "ClientCredentials";
}

/// <summary>Як МІС отримує доступ до ЛІС без токена користувача.</summary>
public sealed class MisLisAuthOptions
{
    /// <summary>None | Token (статичний токен) | StandLogin (POST api/stand/login від службового співробітника, автооновлення) | ClientCredentials (OAuth2 сервера ідентифікації).</summary>
    public string Mode { get; set; } = MisAuthModes.None;
    public string? Token { get; set; }
    /// <summary>StandLogin: співробітник «МІС-інтеграція» організації (lab_employee.id) з правами MisReferralCreate, MisReferralCancel, MisServiceCatalogRead.</summary>
    public string? EmployeeId { get; set; }
    /// <summary>ClientCredentials: адреса токена (напр. https://id-test.medlink.healthcare/connect/token), клієнт і секрет.</summary>
    public string? TokenUrl { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public string? Scope { get; set; }
    /// <summary>За скільки хвилин до закінчення токена отримувати новий.</summary>
    public int RefreshBeforeMinutes { get; set; } = 30;
}

/// <summary>Організація ЛІС, з якою працює МІС: назва для пульту, свій сервісний акаунт, за потреби — своя адреса ЛІС і пацієнт.</summary>
public sealed class MisOrganizationOptions
{
    public string Code { get; set; } = "default";
    public string Name { get; set; } = "Організація ЛІС";
    public string? TenantId { get; set; }
    public string? LisBaseUrl { get; set; }
    public string? PatientId { get; set; }
    public MisLisAuthOptions LisAuth { get; set; } = new();
}

public sealed class MisPrescriptionOptions
{
    /// <summary>На скільки діб розклад (кількість виконань при щоденному інтервалі).</summary>
    public int Days { get; set; } = 3;
    /// <summary>Година першого виконання за Києвом (ранковий забір).</summary>
    public int Hour { get; set; } = 6;
    /// <summary>Скільки пацієнтів у листі призначень відділення.</summary>
    public int Patients { get; set; } = 3;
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
