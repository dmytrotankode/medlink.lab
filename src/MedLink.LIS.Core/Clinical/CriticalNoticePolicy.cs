// =============================================================================
// MedLink LIS 4.0 — політика сповіщення про критичні значення (рішення 2 наради з ХОКЛ 04.12.2026)
// Верифікація критичного не блокується (AFTER_WITHIN_N): значення одразу йде лікарю в МІС, сповіщення фіксується протягом N хв,
// без запису — ескалація завідувачу. Пацієнт бачить критичне значення в кабінеті лише після запису сповіщення.
// =============================================================================
namespace MedLink.LIS.Core.Clinical;

public static class CriticalNotifyModes
{
    public const string BeforeVerify = "BEFORE_VERIFY", AfterWithinN = "AFTER_WITHIN_N", Optional = "OPTIONAL";
    public static readonly string[] All = { BeforeVerify, AfterWithinN, Optional };
    public static string Normalize(string? mode) => All.FirstOrDefault(m => string.Equals(m, mode?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? AfterWithinN;
}

public static class CriticalNoticeMethods
{
    public const string Phone = "PHONE", InPerson = "IN_PERSON", Mis = "MIS", Lis = "LIS", Sms = "SMS", Messenger = "MESSENGER", Other = "OTHER";
    public static readonly string[] All = { Phone, InPerson, Mis, Lis, Sms, Messenger, Other };

    public static string? Normalize(string? m) => All.FirstOrDefault(x => string.Equals(x, m?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Розбір налаштування critical_methods («PHONE,IN_PERSON,…»); порожньо — усі, крім SMS і месенджерів.</summary>
    public static List<string> Parse(string? csv)
    {
        var list = (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Normalize).Where(x => x != null).Cast<string>().Distinct().ToList();
        return list.Count > 0 ? list : new List<string> { Phone, InPerson, Mis, Lis, Other };
    }
}

public static class CriticalRecipientRoles
{
    public const string OrderingDoctor = "ORDERING_DOCTOR", DutyDoctor = "DUTY_DOCTOR", DeptHead = "DEPT_HEAD", Nurse = "NURSE", Other = "OTHER";
    public static readonly string[] All = { OrderingDoctor, DutyDoctor, DeptHead, Nurse, Other };
}

public static class CriticalNoticePolicy
{
    /// <summary>Чи блокує відсутність запису сповіщення верифікацію критичного значення.</summary>
    public static bool VerifyRequiresNotice(string? mode) => CriticalNotifyModes.Normalize(mode) == CriticalNotifyModes.BeforeVerify;

    /// <summary>Сповіщення вважається записаним: для телефону — з read-back (якщо він вимагається), для інших способів — сам запис.</summary>
    public static bool CountsAsNotified(string? method, bool readbackConfirmed, bool readbackRequired = true) =>
        readbackConfirmed || !readbackRequired || !string.Equals(method ?? CriticalNoticeMethods.Phone, CriticalNoticeMethods.Phone, StringComparison.OrdinalIgnoreCase);

    /// <summary>Строк запису сповіщення: виявлення + N хв (5–240).</summary>
    public static DateTime DueAt(DateTime detectedAt, int minutes) => detectedAt.AddMinutes(Math.Clamp(minutes, 5, 240));
}
