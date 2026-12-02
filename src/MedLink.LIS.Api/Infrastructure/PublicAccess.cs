namespace MedLink.LIS.Api.Infrastructure;

public static class PublicAccess
{
    public const string ApiPrefix = "api/v1/lab/";

    public sealed record Entry(string RoutePrefix, string Access, string? Module);

    public static readonly Entry[] Routes =
    {
        new("connector/", "Коннектор аналізатора: ключ API коннектора (X-MedLink-ApiKey); реєстрація — разовий ключ інсталяції", null),
        new("verify/", "Перевірка бланка за QR-токеном; без ПІБ", null),
        new("queue/public/", "Електронна черга: інфокіоск, табло, мале табло кабінету (посилання з тенантом) і стан талона за кодом із QR; без ПІБ", Domain.LabModules.Queue),
        new("partner/", "Портали лікаря-замовника й клініки-клієнта: ключ партнера (X-MedLink-Partner-Key), лише коли ввімкнено відповідний портал", null),
        new("integration/patient-app/", "Служба застосунку пацієнта (шлюз PIS): службовий ключ інтеграції (X-MedLink-Patient-App-Key) лише для прив'язаних пацієнтів; PDF — за коротким підписаним посиланням", null),
        new("portal/", "Кабінет пацієнта: підписаний код доступу з посилання (X-MedLink-Portal-Access або ?access=) або співробітник із правом", null),
        new("integrations/callbacks/", "Зворотні виклики зовнішніх сервісів (еквайр): підпис HMAC-SHA256 спільним секретом, організація з адреси", null),
        new("notify/telegram/webhook", "Вебхук Telegram-бота: секрет вебхука (X-Telegram-Bot-Api-Secret-Token); без налаштованого бота — 404", null),
        new("notify/viber/webhook", "Вебхук Viber-бота: підпис HMAC тіла ключем бота (X-Viber-Content-Signature); без налаштованого бота — 404", null),
        new("portal-auth/", "Вхід пацієнта до кабінету за одноразовим кодом (e-mail / SMS): обмеження спроб, без ПІБ у відповідях", null),
        new("critical-ack/", "Підтвердження лікарем прочитання критичного результату за посиланням: підписаний код (?t=), без входу до ЛІС", null),
        new("digital-signature","Проксі бібліотеки КЕП у браузері до серверів ЦСК: лише запити до фіксованого списку ЦСК", null)
    };

    public static Entry? Find(string routeTemplate)
    {
        var route = routeTemplate.TrimStart('/');
        if (!route.StartsWith(ApiPrefix, StringComparison.OrdinalIgnoreCase)) return null;
        var rest = route[ApiPrefix.Length..];
        return Routes.FirstOrDefault(e => rest.StartsWith(e.RoutePrefix, StringComparison.OrdinalIgnoreCase));
    }
}
