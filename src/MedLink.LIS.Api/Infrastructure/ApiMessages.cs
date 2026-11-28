// Мова повідомлень API (FR-TND-011): українська за замовчуванням, англійська — за заголовком Accept-Language: en.
// Помилки лишаються українською у ключах «titleUk»/«detailUk»; англійський переклад береться зі словника, а для
// повідомлень без перекладу відповідь не змінюється (український текст + код проблеми для техперсоналу).
using System.Text.RegularExpressions;

namespace MedLink.LIS.Api.Infrastructure;

public static class ApiMessages
{
    public const string Uk = "uk";
    public const string En = "en";

    /// <summary>Мова відповіді з Accept-Language: «en», «en-US;q=0.9,uk» → en; усе інше — uk.</summary>
    public static string ResolveLanguage(string? acceptLanguage)
    {
        if (string.IsNullOrWhiteSpace(acceptLanguage)) return Uk;
        var best = (lang: Uk, q: -1.0);
        foreach (var part in acceptLanguage.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var segs = part.Split(';', StringSplitOptions.TrimEntries);
            var tag = segs[0].ToLowerInvariant();
            var q = 1.0;
            foreach (var s in segs.Skip(1))
                if (s.StartsWith("q=", StringComparison.OrdinalIgnoreCase) && double.TryParse(s[2..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) q = v;
            var lang = tag.StartsWith("en") ? En : tag.StartsWith("uk") || tag.StartsWith("ua") ? Uk : null;
            if (lang != null && q > best.q) best = (lang, q);
        }
        return best.lang;
    }

    private static readonly Dictionary<string, string> Exact = new(StringComparer.Ordinal)
    {
        // заголовки
        ["Помилка валідації"] = "Validation error",
        ["Не знайдено"] = "Not found",
        ["Конфлікт стану"] = "State conflict",
        ["Дія заборонена для ролі"] = "Action is not allowed for the role",
        ["Внутрішня помилка сервера"] = "Internal server error",
        ["Дублікат"] = "Duplicate",
        ["Порушення зв'язку"] = "Reference violation",
        ["Не заповнено поле"] = "Required field is empty",
        ["Занадто довге значення"] = "Value is too long",
        ["Конфлікт одночасного запису"] = "Concurrent write conflict",
        ["Помилка збереження"] = "Save error",
        ["Організацію не визначено"] = "Organization is not defined",
        ["Коннектор не авторизований"] = "Connector is not authorized",
        // деталі
        ["Об'єкт не знайдено"] = "Object not found",
        ["Запис із таким значенням уже існує"] = "A record with this value already exists",
        ["Запис пов'язаний з іншими даними або посилається на неіснуючий запис"] = "The record is linked to other data or refers to a missing record",
        ["Одне зі значень перевищує допустиму довжину поля"] = "One of the values exceeds the field length",
        ["Дані одночасно змінено іншим користувачем — повторіть дію"] = "The data was changed by another user at the same time - repeat the action",
        ["Налаштування доступні лише співробітнику"] = "Preferences are available to an employee only",
        ["Назва обов'язкова"] = "Name is required",
        ["Назва не може бути порожньою"] = "Name must not be empty",
        ["Файл не передано (поле form-data «file»)"] = "File is not provided (form-data field \"file\")",
        ["Файл порожній"] = "File is empty",
        ["Аналізатор не знайдено"] = "Analyzer not found",
        ["Кінець періоду раніше за початок"] = "Period end is before the start",
        ["Кінець періоду раніше початку"] = "Period end is before the start",
        ["Підрозділ не знайдено"] = "Section not found",
        ["Показник не знайдено в довіднику"] = "Test not found in the dictionary",
        ["Вкажіть testCode"] = "Specify testCode",
        ["Ціна не може бути від'ємною"] = "Price must not be negative",
        ["Біоматеріал не знайдено"] = "Biomaterial not found",
        ["Ідентифікатор направлення МІС має бути GUID"] = "MIS referral identifier must be a GUID",
        ["Співробітника не знайдено"] = "Employee not found",
        ["Некоректна адреса електронної пошти"] = "Invalid e-mail address",
        ["Вкажіть причину"] = "Specify the reason",
        ["Вкажіть причину скасування"] = "Specify the cancellation reason",
        ["Вкажіть причину анулювання"] = "Specify the annulment reason",
        ["Направлення має містити хоча б одну позицію"] = "The order must contain at least one item",
        ["Порожнє тіло запиту"] = "Request body is empty",
        ["Час сканування не може бути в майбутньому"] = "Scan time must not be in the future",
        ["Формат експорту: xlsx або csv"] = "Export format: xlsx or csv",
        ["Мова бланка: uk, en або both"] = "Report language: uk, en or both",
        ["Мова бланка: uk, en, both або auto"] = "Report language: uk, en, both or auto",
        ["Тип тари не знайдено"] = "Container type not found",
        ["Тип пробірки не знайдено"] = "Tube type not found",
        ["Пункт забору не знайдено"] = "Collection point not found",
        ["Платника не знайдено"] = "Payer not found",
        ["Мікроорганізм не знайдено"] = "Microorganism not found",
        ["Лот реагенту не знайдено"] = "Reagent lot not found",
        ["Одиницю виміру не знайдено"] = "Unit of measure not found",
        ["Поліс пацієнта не знайдено"] = "Patient policy not found",
        ["Межа «від» не може перевищувати «до»"] = "The \"from\" limit must not exceed the \"to\" limit",
        ["Ключ налаштування: латиниця в нижньому регістрі, цифри, «.», «_», «-», до 64 символів"] = "Preference key: lowercase Latin letters, digits, '.', '_', '-', up to 64 characters",
    };

    private static readonly Dictionary<string, string> Entities = new(StringComparer.Ordinal)
    {
        ["Замовлення"] = "Order", ["Пацієнт"] = "Patient", ["Тест замовлення"] = "Order test", ["Аналізатор"] = "Analyzer",
        ["Контрольний матеріал"] = "Control material", ["Штатив"] = "Rack", ["Скельце"] = "Slide", ["Комірка"] = "Cell",
        ["Блок"] = "Block", ["Раунд ЗОЯ"] = "EQA round", ["Програма ЗОЯ"] = "EQA program", ["Показник"] = "Test",
        ["Лот реагенту"] = "Reagent lot", ["Звіт конструктора"] = "Designer report", ["Вкладення"] = "Attachment",
        ["Розсилка звіту"] = "Report subscription", ["Рахунок"] = "Invoice", ["РМК"] = "Referral card", ["Пробірка"] = "Tube",
        ["Прайс-лист"] = "Price list", ["Подія журналу приладу"] = "Equipment log event", ["Платник"] = "Payer",
        ["Невідповідність"] = "Nonconformity", ["Контейнер"] = "Container", ["Заявка на закупівлю"] = "Purchase request",
        ["Дослідження зіставності"] = "Comparability study", ["Додаткове поле"] = "Custom field", ["Ізолят"] = "Isolate",
        ["Шаблон підрахунку"] = "Counting template", ["Співробітник"] = "Employee",
        ["Співробітника"] = "Employee", ["Ставка"] = "Rate", ["Проба"] = "Sample", ["Маршрут"] = "Route", ["Порушення маршруту"] = "Route deviation", ["Обліковий запис"] = "Account", ["Звірка парку"] = "Fleet check", ["Запуск міграції"] = "Migration run", ["Звернення"] = "Support request", ["Канал"] = "Channel", ["Прилад у звірці (рядок)"] = "Device in the fleet check (line)",
    };

    private static readonly Regex NotFoundRx = new(@"^(?<e>.+?) з ідентифікатором '(?<id>.*)' не знайдено$", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex RequiredColRx = new(@"^Обов'язкове поле «(?<c>.*)» не заповнено$", RegexOptions.Compiled);

    /// <summary>Англійський переклад повідомлення або null, якщо перекладу немає.</summary>
    public static string? TranslateEn(string? uk)
    {
        if (string.IsNullOrEmpty(uk)) return null;
        if (Exact.TryGetValue(uk, out var en)) return en;
        if (ApiMessagesExtra.Exact.TryGetValue(uk, out var en2)) return en2;
        var m = NotFoundRx.Match(uk);
        if (m.Success)
        {
            var e = m.Groups["e"].Value;
            return $"{(Entities.TryGetValue(e, out var ee) ? ee : e)} with id '{m.Groups["id"].Value}' not found";
        }
        m = RequiredColRx.Match(uk);
        if (m.Success) return $"Required field \"{m.Groups["c"].Value}\" is empty";
        return null;
    }

    /// <summary>
    /// Текст для відповіді API мовою запиту: для en — переклад (якщо є), інакше український оригінал.
    /// Використовується для фіксованих підписів у даних (статуси, рекомендації, політики), не лише для помилок.
    /// </summary>
    public static string? Localize(string? uk, string lang) => lang == En ? TranslateEn(uk) ?? uk : uk;

    /// <summary>Поточна мова запиту (для сервісів і тестів).</summary>
    public static string Of(HttpContext? ctx) => ResolveLanguage(ctx?.Request.Headers.AcceptLanguage.ToString());
}
