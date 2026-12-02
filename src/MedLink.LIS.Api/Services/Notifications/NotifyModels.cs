namespace MedLink.LIS.Api.Services.Notifications;

public static class NotifyChannels
{
    public const string Email = "EMAIL", Sms = "SMS", Viber = "VIBER", Telegram = "TELEGRAM";
    /// <summary>Мобільний push: заділ каналу (немає в All і не надсилається), підключається разом з мобільним застосунком.</summary>
    public const string Push = "PUSH";
    public static readonly string[] All = { Email, Sms, Viber, Telegram };
    public static string Label(string c) => c switch { Email => "Електронна пошта", Sms => "SMS", Viber => "Viber", Telegram => "Telegram", "PUSH" => "Push", _ => c };
    /// <summary>Вид шаблону для каналу: EMAIL — лист, TEXT — коротке повідомлення (SMS, Viber, Telegram).</summary>
    public static string TemplateKind(string c) => c == Email ? NotifyTemplateKinds.Email : NotifyTemplateKinds.Text;
}

public static class NotifyTemplateKinds
{
    public const string Email = "EMAIL", Text = "TEXT";
    public static readonly string[] All = { Email, Text };
    public static string Label(string k) => k == Email ? NotifyChannels.Label(NotifyChannels.Email) : "SMS, Viber, Telegram";
}

public static class NotifyStatuses
{
    public const string Queued = "QUEUED", Sending = "SENDING", Sent = "SENT", Failed = "FAILED", Skipped = "SKIPPED", NotConfigured = "NOT_CONFIGURED";
    public static readonly string[] All = { Queued, Sending, Sent, Failed, Skipped, NotConfigured };
    public static string Label(string s) => s switch
    {
        Queued => "У черзі", Sending => "Відправляється", Sent => "Надіслано", Failed => "Помилка", Skipped => "Пропущено", NotConfigured => "Не налаштовано", _ => s
    };
    public static bool CanRetry(string s) => s is Failed or Skipped or NotConfigured;
}

public static class NotifyReasons
{
    public const string NotConfigured = "NOT_CONFIGURED", ChannelOff = "CHANNEL_OFF", NoConsent = "NO_CONSENT", NoContact = "NO_CONTACT", PatientMissing = "PATIENT_MISSING", Unsupported = "UNSUPPORTED_CHANNEL", Superseded = "SUPERSEDED",
        EmployeeMissing = "EMPLOYEE_MISSING", NoMessengerLink = "NO_MESSENGER_LINK";
    public static string Label(string? r) => r switch
    {
        EmployeeMissing => "Співробітника не знайдено", NoMessengerLink => MedLink.LIS.Api.Localization.ApiText.Text("Notify.Reason.NoMessengerLink"),
        NotConfigured => "Канал не налаштовано", ChannelOff => "Канал вимкнено адміністратором", NoConsent => "Немає згоди пацієнта на сповіщення",
        NoContact => "У пацієнта немає контакту для цього каналу", PatientMissing => "Пацієнта не знайдено", Unsupported => "Канал не підтримується", Superseded => "Замінено підсумковим сповіщенням", _ => ""
    };
}

public static class NotifyRecipients
{
    /// <summary>STAFF — проміжна ланка ланцюга ескалації критичного результату (напр. старша медсестра, FR-GAP-020).</summary>
    public const string Patient = "PATIENT", Doctor = "DOCTOR", Head = "HEAD", Staff = "STAFF";
    /// <summary>CLINIC — контакт клініки-направника з картки платника (id платника — у recipient_payer_id), FR-REF-004.</summary>
    public const string Clinic = "CLINIC";
    public static bool IsStaff(string? t) => t is Doctor or Head or Staff or Clinic;
    public static string Label(string? t) => t switch { Doctor => "Лікар-направник", Head => "Завідувач КДЛ", Staff => "Ланка ескалації", Clinic => "Клініка-направник", _ => "Пацієнт" };
}

public static class NotifyTemplates
{
    public const string ResultReady = "RESULT_READY", ResultPartial = "RESULT_PARTIAL";
    /// <summary>Лабораторія випустила виправлену версію бланка (AMENDED): пацієнту — без значень, лише «результати оновлено» і посилання на кабінет.</summary>
    public const string ResultCorrected = "RESULT_CORRECTED";
    public const string CriticalResult = "CRITICAL_RESULT", CriticalEscalation = "CRITICAL_ESCALATION";
    /// <summary>CITO-замовлення КДЛ не видано у строк SLA (CitoSlaEngine) — завідувачу.</summary>
    public const string CitoSlaBreach = "CITO_SLA_BREACH";
    /// <summary>Нагадування відповідальному про строк коригувальної дії CAPA (FR-GAP-034.7).</summary>
    public const string CapaReminder = "CAPA_REMINDER";
    /// <summary>Повідомлення пацієнту про замовлення лише з конфіденційними тестами (FR-GAP-004.4): «зверніться до лікаря», без посилання на результати.</summary>
    public const string ContactDoctor = "CONTACT_DOCTOR";
    /// <summary>Кластер резистентних ізолятів у відділенні (епідмоніторинг) — епідеміологу.</summary>
    public const string EpiSignal = "EPI_SIGNAL";

    public static string Label(string? code) => code switch
    {
        ResultReady => "Усі результати готові", ResultPartial => "Частина результатів готова", ResultCorrected => "Результати виправлено",
        CriticalResult => "Критичний результат (лікарю)", CriticalEscalation => "Ескалація критичного результату", CitoSlaBreach => "Порушення строку CITO",
        CapaReminder => "Нагадування про коригувальну дію", ContactDoctor => "Зверніться до лікаря", EpiSignal => "Епідсигнал: кластер резистентних ізолятів", _ => "Повідомлення"
    };

    /// <summary>Одноразовий код входу пацієнта до кабінету.</summary>
    public const string PortalCode = "PORTAL_CODE";

    /// <summary>Вбудовані тексти (довідник у Data/Seed). Лабораторія може замінити будь-який через lab_notify_template.</summary>
    public static IReadOnlyList<NotifyTemplateDefault> Defaults => MedLink.LIS.Api.Data.Seed.NotifyTemplateDefaults.All;

    /// <summary>Шаблони, до яких можна додати PDF бланка.</summary>
    public static bool SupportsAttachment(string code) => code is ResultReady or ResultCorrected;

    public static NotifyTemplateDefault? Default(string? code, string kind) => Defaults.FirstOrDefault(d => d.Code == code && d.Kind == kind);

    public static string Fill(string template, string? link = null, string? text = null, string? code = null) =>
        template.Replace("{link}", link ?? "").Replace("{text}", text ?? "").Replace("{code}", code ?? "").Trim();

    public static (string Subject, string Body) RenderStaff(string? code, string channel, string text, string link)
    {
        var d = Default(code, NotifyChannels.TemplateKind(channel)) ?? Default(CriticalResult, NotifyChannels.TemplateKind(channel))!;
        return (d.Subject ?? "", Fill(d.Body, link, text));
    }

    public static (string Subject, string Body) Render(string? code, string channel, string link)
    {
        var d = Default(code, NotifyChannels.TemplateKind(channel)) ?? Default(ResultReady, NotifyChannels.TemplateKind(channel))!;
        return (d.Subject ?? "", Fill(d.Body, link));
    }
}

public sealed record NotifyTemplateDefault(string Code, string Kind, string? Subject, string Body, bool AttachReport, bool Staff);

public static class NotifyMask
{
    public static string? Recipient(string channel, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        if (channel == NotifyChannels.Email)
        {
            var at = v.IndexOf('@');
            return at <= 1 ? "***" + (at >= 0 ? v[at..] : "") : v[0] + "***" + v[at..];
        }
        return v.Length <= 4 ? "***" : new string('*', Math.Min(6, v.Length - 4)) + v[^4..];
    }

    public static string NormalizePhone(string v)
    {
        var digits = new string(v.Where(char.IsDigit).ToArray());
        return string.IsNullOrEmpty(digits) ? "" : "+" + digits;
    }
}

public sealed class NotifyEmailOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string? User { get; set; }
    public string? Password { get; set; }
    public string? From { get; set; }
    public string? FromName { get; set; }
    public int TimeoutSeconds { get; set; } = 20;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(From);
}

public static class NotifyProviderNames
{
    /// <summary>TurboSMS (api.turbosms.ua): SMS і Viber за номером телефону.</summary>
    public const string TurboSms = "TurboSms";
    /// <summary>Viber REST Bot API (chatapi.viber.com): лише пацієнтам, які підключили бота.</summary>
    public const string ViberBot = "ViberBot";
    /// <summary>Telegram Bot API (api.telegram.org): лише пацієнтам, які підключили бота.</summary>
    public const string TelegramBot = "TelegramBot";
    /// <summary>Власний HTTP-шлюз лабораторії: POST JSON {messageId, channel, to, text, sender}.</summary>
    public const string Gateway = "Gateway";
}

public sealed class NotifyHttpChannelOptions
{
    /// <summary>TurboSms | ViberBot | TelegramBot | Gateway. Порожньо: Gateway, якщо задано Url, інакше типовий для каналу.</summary>
    public string? Provider { get; set; }
    /// <summary>Адреса API. Для TurboSMS / Viber / Telegram необов'язкова (типова адреса провайдера); для Gateway — обов'язкова.</summary>
    public string? Url { get; set; }
    /// <summary>Токен: TurboSMS — токен API, Viber — X-Viber-Auth-Token, Telegram — токен бота, Gateway — Bearer.</summary>
    public string? ApiKey { get; set; }
    /// <summary>Підпис відправника: альфа-ім'я TurboSMS або ім'я бота Viber.</summary>
    public string? Sender { get; set; }
    /// <summary>Telegram: ім'я бота без @ (для посилання t.me/…?start=).</summary>
    public string? BotUsername { get; set; }
    /// <summary>Viber: chatURI публічного акаунта (для посилання viber://pa?chatURI=…).</summary>
    public string? ChatUri { get; set; }
    /// <summary>Telegram: секрет вебхука (заголовок X-Telegram-Bot-Api-Secret-Token).</summary>
    public string? WebhookSecret { get; set; }
    public int TimeoutSeconds { get; set; } = 15;

    public bool HasValidUrl => Uri.TryCreate(Url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
    public bool IsConfigured => HasValidUrl;

    public string EffectiveProvider(string channel)
    {
        if (!string.IsNullOrWhiteSpace(Provider))
        {
            var p = Provider.Trim();
            foreach (var known in new[] { NotifyProviderNames.TurboSms, NotifyProviderNames.ViberBot, NotifyProviderNames.TelegramBot, NotifyProviderNames.Gateway })
                if (string.Equals(p, known, StringComparison.OrdinalIgnoreCase)) return known;
            return p;
        }
        if (!string.IsNullOrWhiteSpace(Url)) return NotifyProviderNames.Gateway;
        return channel switch { NotifyChannels.Viber => NotifyProviderNames.ViberBot, NotifyChannels.Telegram => NotifyProviderNames.TelegramBot, _ => NotifyProviderNames.TurboSms };
    }

    public string BaseUrl(string fallback) => (HasValidUrl ? Url! : fallback).TrimEnd('/');
}

public sealed class NotifyOptions
{
    public bool? WorkerEnabled { get; set; }
    public int PollIntervalSeconds { get; set; } = 10;
    public int MaxAttempts { get; set; } = 5;
    public int BackoffBaseSeconds { get; set; } = 30;
    public int BackoffMaxSeconds { get; set; } = 3600;
    public int SendingTimeoutMinutes { get; set; } = 5;
    public NotifyEmailOptions Email { get; set; } = new();
    public NotifyHttpChannelOptions Sms { get; set; } = new();
    public NotifyHttpChannelOptions Viber { get; set; } = new();
    public NotifyHttpChannelOptions Telegram { get; set; } = new();

    public NotifyHttpChannelOptions? Http(string channel) => channel switch { NotifyChannels.Sms => Sms, NotifyChannels.Viber => Viber, NotifyChannels.Telegram => Telegram, _ => null };

    public TimeSpan RetryDelay(int attempt) =>
        TimeSpan.FromSeconds(Math.Min((double)BackoffMaxSeconds, BackoffBaseSeconds * Math.Pow(2, Math.Max(0, attempt - 1))));
}
