namespace MedLink.LIS.Api.Services.Notifications;

public static class NotifyChannels
{
    public const string Email = "EMAIL", Sms = "SMS", Viber = "VIBER", Telegram = "TELEGRAM";
    public static readonly string[] All = { Email, Sms, Viber, Telegram };
    public static string Label(string c) => c switch { Email => "Електронна пошта", Sms => "SMS", Viber => "Viber", Telegram => "Telegram", "PUSH" => "Push", _ => c };
    public static string[] ConfigKeys(string c)
    {
        if (c == Email) return new[] { "Notify:Email:Host", "Notify:Email:From", "Notify:Email:User", "Notify:Email:Password" };
        var name = char.ToUpperInvariant(c[0]) + c[1..].ToLowerInvariant();
        return new[] { $"Notify:{name}:Url", $"Notify:{name}:ApiKey" };
    }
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
        EmployeeMissing = "EMPLOYEE_MISSING";
    public static string Label(string? r) => r switch
    {
        EmployeeMissing => "Співробітника не знайдено",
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

    public static (string Subject, string Body) RenderStaff(string? code, string channel, string text, string link)
    {
        var subject = code == CriticalEscalation ? "Ескалація: критичний результат без підтвердження"
            : code == EpiSignal ? "Епідсигнал: кластер резистентних ізолятів"
            : "Критичний результат лабораторного дослідження";
        if (channel == NotifyChannels.Email)
            return (subject, $"{text}\n\nВідкрити в ЛІС: {link}\n\nЦе автоматичне повідомлення лабораторії.");
        return ("", $"{text} {link}");
    }

    public static (string Subject, string Body) Render(string? code, string channel, string link)
    {
        if (code == ResultCorrected)
            return channel == NotifyChannels.Email
                ? ("Результати лабораторних досліджень оновлено",
                    $"Добрий день! Лабораторія оновила (виправила) результати ваших досліджень. Актуальну версію можна переглянути за посиланням: {link}\n\nЦе автоматичне повідомлення, відповідати на нього не потрібно.")
                : ("", $"Лабораторія: результати оновлено. Перегляд: {link}");
        var partial = code == ResultPartial;
        if (channel == NotifyChannels.Email)
            return (partial ? "Нові результати лабораторних досліджень" : "Результати лабораторних досліджень готові",
                (partial ? "Добрий день! Готові нові результати ваших лабораторних досліджень." : "Добрий день! Результати ваших лабораторних досліджень готові.")
                + $"\n\nПереглянути їх можна за посиланням: {link}\n\nЦе автоматичне повідомлення, відповідати на нього не потрібно.");
        return ("", partial ? $"Лабораторія: готові нові результати. Перегляд: {link}" : $"Лабораторія: результати готові. Перегляд: {link}");
    }
}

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

public sealed class NotifyHttpChannelOptions
{
    public string? Url { get; set; }
    public string? ApiKey { get; set; }
    public string? Sender { get; set; }
    public int TimeoutSeconds { get; set; } = 15;
    public bool IsConfigured => Uri.TryCreate(Url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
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
