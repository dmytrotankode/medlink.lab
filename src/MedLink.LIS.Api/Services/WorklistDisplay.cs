// Відображення рядка робочого столу (FR-WS-009…011): кольори й значки прапорців, бейджі статусів, прострочення за нормою часу профілю.
// Кольори — у термінах Quasar (ті самі, що в UI utils/statuses.js); сервер віддає їх у рядку, щоб усі екрани показували однаково.
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Core.Clinical;

namespace MedLink.LIS.Api.Services;

public sealed record DisplayBadge(string Label, string Color, string Icon, bool Blink = false);

public static class WorklistDisplay
{
    /// <summary>Норма часу, якщо тест не входить у профіль (типово, год).</summary>
    public const int DefaultTurnaroundHours = 24;

    /// <summary>FR-WS-009: NORMAL зелений, LOW/HIGH жовтий (▼/▲), CRIT_* червоний (✖, мерехтіння при появі), ABNORMAL помаранчевий, NONE сірий (○).</summary>
    public static DisplayBadge Flag(string? flag) => flag switch
    {
        ResultFlags.Normal => new("Норма", "positive", "check_circle"),
        ResultFlags.Low => new("Нижче норми ▼", "warning", "arrow_downward"),
        ResultFlags.High => new("Вище норми ▲", "warning", "arrow_upward"),
        ResultFlags.CritLow => new("Критично низько ✖", "negative", "cancel", Blink: true),
        ResultFlags.CritHigh => new("Критично високо ✖", "negative", "cancel", Blink: true),
        ResultFlags.Abnormal => new("Патологія", "orange-8", "error"),
        _ => new("Без оцінки ○", "grey-5", "radio_button_unchecked")
    };

    /// <summary>Прапорець словами для тексту (журнали, акти) — без значків і без коду CRIT_HIGH тощо.</summary>
    public static string FlagText(string? flag) => flag switch
    {
        ResultFlags.Normal => "норма",
        ResultFlags.Low => "нижче норми",
        ResultFlags.High => "вище норми",
        ResultFlags.CritLow => "критично низько",
        ResultFlags.CritHigh => "критично високо",
        ResultFlags.Abnormal => "патологія",
        _ => ""
    };

    /// <summary>
    /// FR-WS-010: PENDING «Очікує» (синій), RESULTED «Введено», NEEDS_REVIEW помаранчевий «Очікує лікаря», AUTO_VERIFIED зелений «Авто-валідовано» (значок «авто»),
    /// VERIFIED сірий «Закрито», REJECTED блідо-жовтий, RERUN фіолетовий.
    /// </summary>
    public static DisplayBadge Status(string? status) => status switch
    {
        OrderTestStatuses.Pending => new("Очікує", "blue-6", "hourglass_empty"),
        OrderTestStatuses.InAnalysis => new("В аналізі", "orange-7", "science"),
        OrderTestStatuses.Resulted => new("Введено", "blue-7", "edit_note"),
        OrderTestStatuses.NeedsReview => new("Очікує лікаря", "orange-8", "rate_review"),
        OrderTestStatuses.AutoVerified => new("Авто-валідовано", "positive", "smart_toy"),
        OrderTestStatuses.Verified => new("Закрито", "grey-7", "how_to_reg"),
        OrderTestStatuses.Rejected => new("Відхилено", "yellow-3", "block"),
        OrderTestStatuses.Rerun => new("Повтор", "purple-6", "replay"),
        OrderTestStatuses.SentOut => new("У зовнішній лабораторії", "indigo-5", "send"),
        _ => new(status ?? "—", "grey-6", "help_outline")
    };

    /// <summary>FR-WS-011: now − receivedAt > turnaroundHours профілю і статус не термінальний → «Прострочено».</summary>
    public static bool IsOverdue(DateTime? receivedAt, int turnaroundHours, string? status, DateTime now) =>
        receivedAt != null && !OrderTestStatuses.Final.Contains(status) && (now - receivedAt.Value).TotalHours > turnaroundHours;
}
