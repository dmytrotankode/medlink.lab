// =============================================================================
// HTML-частини листів черги сповіщень (текстова частина листа лишається без змін — шаблон лабораторії):
//   • пацієнту «результати готові / нові / оновлено / зверніться до лікаря» — вітання, короткий текст, кнопка «Переглянути результати», QR;
//   • код входу до кабінету пацієнта — код великими цифрами;
//   • ескалація критичного результату завідувачу (ланці) — картка замовлення: номер, пацієнт (анонімний — кодом), показник і значення
//     з референтним інтервалом (конфіденційний — «конфіденційно»), час виявлення, ланка; кнопка «Відкрити замовлення» і QR;
//   • інші листи співробітникам — текст повідомлення і кнопка переходу.
// Якщо лабораторія змінила текст шаблону, HTML будується з її тексту (абзаци), а не з вбудованого.
// =============================================================================
namespace MedLink.LIS.Api.Services.Notifications;

/// <summary>Дані картки ескалації (вже з урахуванням правил конфіденційності).</summary>
public sealed record EscalationMailCard(string OrderNumber, string Patient, string Indicator, string Value, string? Reference, string Detected, string Step);

public static class NotifyEmailHtml
{
    public const string AutoNote = "Це автоматичне повідомлення, відповідати на нього не потрібно.";
    public const string StaffNote = "Це автоматичне повідомлення лабораторії.";
    public const string QrCaption = "Відскануйте QR-код камерою телефона, щоб відкрити сторінку на мобільному.";
    public const string FallbackPrefix = "Якщо кнопка не відкривається, скористайтеся посиланням:";

    private static bool IsDefault(string templateCode, string body) =>
        NotifyTemplates.Default(templateCode, NotifyTemplateKinds.Email) is { } d && string.Equals(d.Body.Trim(), body.Trim(), StringComparison.Ordinal);

    /// <summary>Абзаци тексту шаблону (без службових приміток — вони йдуть у підвал).</summary>
    private static IEnumerable<string> Paragraphs(string text) =>
        text.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p != AutoNote && p != StaffNote);

    /// <summary>Лист пацієнту. templateBody — тіло шаблону до підстановки (щоб розпізнати вбудований текст), filledBody — після.</summary>
    public static HtmlMailContent Patient(EmailBrand brand, string? templateCode, string templateBody, string subject, string filledBody, string? link, bool hasPdf)
    {
        var c = new EmailComposer(brand).Preheader(subject);
        var hasLink = !string.IsNullOrWhiteSpace(link) && filledBody.Contains(link!, StringComparison.Ordinal);
        var curated = templateCode != null && IsDefault(templateCode, templateBody);
        switch (curated ? templateCode : null)
        {
            case NotifyTemplates.ResultReady:
                c.Title("Результати готові").Paragraph("Добрий день!").Paragraph("Результати ваших лабораторних досліджень готові. Переглянути їх можна в кабінеті пацієнта.");
                break;
            case NotifyTemplates.ResultPartial:
                c.Title("Готові нові результати").Paragraph("Добрий день!").Paragraph("Готова частина результатів ваших лабораторних досліджень. Решту ми надішлемо, щойно вони будуть готові.");
                break;
            case NotifyTemplates.ResultCorrected:
                c.Title("Результати оновлено").Paragraph("Добрий день!").Paragraph("Лабораторія оновила (виправила) результати ваших досліджень. Актуальна версія вже доступна в кабінеті пацієнта.");
                break;
            case NotifyTemplates.ContactDoctor:
                c.Title("Дослідження виконано").Paragraph("Добрий день!").Paragraph("Ваше лабораторне дослідження виконано. Щоб отримати результат, зверніться, будь ласка, до свого лікаря.");
                hasLink = false;
                break;
            default:
                c.Title(subject);
                foreach (var p in Paragraphs(filledBody)) c.ParagraphWithLink(p, hasLink ? link! : "");
                break;
        }
        if (hasPdf) c.Paragraph("Бланк результатів додано до листа у форматі PDF.");
        if (hasLink)
        {
            c.Button("Переглянути результати", link!).Qr(link!, QrCaption);
            if (curated) c.LinkNote(FallbackPrefix, link!);
        }
        return c.FooterNote(AutoNote).Build();
    }

    /// <summary>Лист із кодом входу до кабінету пацієнта.</summary>
    public static HtmlMailContent PortalCode(EmailBrand brand, string templateBody, string subject, string filledBody, string code)
    {
        var c = new EmailComposer(brand).Preheader($"Ваш код: {code}");
        if (IsDefault(NotifyTemplates.PortalCode, templateBody))
            c.Title("Код входу до кабінету пацієнта").Paragraph("Ваш код для входу до кабінету пацієнта:").Code(code)
             .Paragraph("Код дійсний 10 хвилин. Якщо ви не запитували код, просто проігноруйте цей лист.");
        else
        {
            c.Title(subject);
            foreach (var p in Paragraphs(filledBody)) c.Paragraph(p);
            c.Code(code);
        }
        return c.FooterNote(AutoNote).Build();
    }

    /// <summary>Ескалація критичного результату: картка замовлення, кнопка й QR на замовлення, посилання на журнал критичних значень.</summary>
    public static HtmlMailContent Escalation(EmailBrand brand, string subject, EscalationMailCard card, string orderUrl, string? journalUrl)
    {
        var c = new EmailComposer(brand)
            .Preheader($"Замовлення №{card.OrderNumber}: {card.Indicator}")
            .Title("Критичний результат без підтвердження")
            .Paragraph("Лікарю повідомлено про критичне значення, але дзвінок лікарю не зафіксовано. Перевірте, будь ласка, і зв'яжіться з лікарем.")
            .Card("Критичне значення", new (string, string, bool)[]
            {
                ("Замовлення", "№" + card.OrderNumber, false),
                ("Пацієнт", card.Patient, false),
                ("Показник", card.Indicator, false),
                ("Результат", card.Value, true),
                ("Референтний інтервал", card.Reference ?? "", false),
                ("Виявлено", card.Detected, false),
                ("Ескалація", card.Step, false)
            }, EmailTone.Critical)
            .Button("Відкрити замовлення", orderUrl, EmailTone.Critical)
            .Qr(orderUrl, "Відскануйте QR-код камерою телефона, щоб відкрити замовлення на мобільному.");
        if (!string.IsNullOrWhiteSpace(journalUrl)) c.SecondaryLink("Журнал критичних значень", journalUrl!);
        return c.FooterNote(StaffNote).Build();
    }

    /// <summary>Інші листи співробітникам (критичний результат лікарю, CITO, CAPA, епідсигнал): текст повідомлення і кнопка.</summary>
    public static HtmlMailContent Staff(EmailBrand brand, string? templateCode, string subject, string text, string? link)
    {
        var c = new EmailComposer(brand).Preheader(text).Title(subject);
        foreach (var p in Paragraphs(text)) c.Paragraph(p);
        if (!string.IsNullOrWhiteSpace(link))
        {
            var critical = templateCode is NotifyTemplates.CriticalResult;
            c.Button(critical ? "Підтвердити ознайомлення" : "Відкрити в ЛІС", link!, critical ? EmailTone.Critical : EmailTone.Info)
             .Qr(link!, "Відскануйте QR-код камерою телефона, щоб відкрити на мобільному.");
        }
        return c.FooterNote(StaffNote).Build();
    }
}
