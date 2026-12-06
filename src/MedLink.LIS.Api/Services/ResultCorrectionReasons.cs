// =============================================================================
// Причини виправлення та видалення результату (B3): код зі списку + вільний текст.
// Список фіксований у коді (довідник причин відхилення — окрема сутність); сервер вимагає причину незалежно від інтерфейсу.
// =============================================================================
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;

namespace MedLink.LIS.Api.Services;

public sealed record ResultCorrectionReason(string Code, string Name, bool RequiresText);

public static class ResultCorrectionReasons
{
    public const string OtherCode = "OTHER";

    public static readonly IReadOnlyList<ResultCorrectionReason> All = new[]
    {
        new ResultCorrectionReason("TYPO", "Помилка введення", false),
        new ResultCorrectionReason("INSTRUMENT_ERROR", "Збій або помилка приладу", false),
        new ResultCorrectionReason("RERUN_CONFIRMED", "Підтверджено повторним вимірюванням", false),
        new ResultCorrectionReason("INTERFERENCE", "Інтерференція (гемоліз, ліпемія, іктеричність)", false),
        new ResultCorrectionReason("WRONG_SAMPLE", "Помилкова проба або пацієнт", false),
        new ResultCorrectionReason("DUPLICATE", "Дубль запису", false),
        new ResultCorrectionReason(OtherCode, "Інше", true)
    };

    /// <summary>Службові причини внутрішніх потоків (не з вибору користувача).</summary>
    public static readonly IReadOnlyDictionary<string, string> Internal = new Dictionary<string, string>
    {
        ["RECOUNT"] = "Повторний підрахунок лейкоформули",
        ["REIMPORT"] = "Повторний імпорт файлу",
        ["EXTERNAL_RESULT"] = "Результат зовнішньої лабораторії"
    };

    public static string? NameOf(string? code) => code == null ? null : All.FirstOrDefault(r => r.Code == code)?.Name ?? (Internal.TryGetValue(code, out var n) ? n : null);

    /// <summary>Перевіряє код і текст; без причини — 422 REASON_REQUIRED. Для «Інше» текст обов'язковий.</summary>
    public static (string Code, string? Text) Require(string? code, string? text, string what)
    {
        var t = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        if (t != null && t.Length > 1000) t = t.Substring(0, 1000);
        var c = string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();
        // Сумісність: застарілий клієнт передає лише текст — це «Інше» з текстом
        if (c == null && t != null) c = OtherCode;
        if (c == null) throw Required($"Вкажіть причину: {what} без причини неможливе");
        var r = All.FirstOrDefault(x => x.Code == c) ?? throw Required($"Невідома причина «{code}»: оберіть причину зі списку");
        if (r.RequiresText && (t == null || t.Length < 3)) throw Required("Для причини «Інше» опишіть причину (щонайменше 3 символи)");
        return (r.Code, t);
    }

    private static LisException Required(string message) => new(422, ApiText.Errors.ValidationTitle, message) { Code = "REASON_REQUIRED" };
}
