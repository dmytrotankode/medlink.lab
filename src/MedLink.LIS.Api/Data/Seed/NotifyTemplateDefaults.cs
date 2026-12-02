using MedLink.LIS.Api.Services.Notifications;

namespace MedLink.LIS.Api.Data.Seed;

/// <summary>Вбудовані тексти повідомлень. Лабораторія може замінити будь-який через lab_notify_template. Підстановки: {link}, {text}, {code}.</summary>
public static class NotifyTemplateDefaults
{
    private const string AutoNote = "Це автоматичне повідомлення, відповідати на нього не потрібно.";
    private const string StaffNote = "Це автоматичне повідомлення лабораторії.";
    private const string StaffEmail = "{text}\n\nВідкрити в ЛІС: {link}\n\n" + StaffNote;
    private const string DoctorEmail = "{text}\n\nПідтвердьте, будь ласка, що ви ознайомилися з результатом: {link}\n\n" + StaffNote;

    public static readonly IReadOnlyList<NotifyTemplateDefault> All = new NotifyTemplateDefault[]
    {
        new(NotifyTemplates.ResultReady, NotifyTemplateKinds.Email, "Результати лабораторних досліджень готові",
            "Добрий день! Результати ваших лабораторних досліджень готові.\n\nПереглянути їх можна за посиланням: {link}\n\n" + AutoNote, true, false),
        new(NotifyTemplates.ResultReady, NotifyTemplateKinds.Text, null, "Лабораторія: результати готові. Перегляд: {link}", false, false),
        new(NotifyTemplates.ResultPartial, NotifyTemplateKinds.Email, "Нові результати лабораторних досліджень",
            "Добрий день! Готові нові результати ваших лабораторних досліджень.\n\nПереглянути їх можна за посиланням: {link}\n\n" + AutoNote, false, false),
        new(NotifyTemplates.ResultPartial, NotifyTemplateKinds.Text, null, "Лабораторія: готові нові результати. Перегляд: {link}", false, false),
        new(NotifyTemplates.ResultCorrected, NotifyTemplateKinds.Email, "Результати лабораторних досліджень оновлено",
            "Добрий день! Лабораторія оновила (виправила) результати ваших досліджень. Актуальну версію можна переглянути за посиланням: {link}\n\n" + AutoNote, true, false),
        new(NotifyTemplates.ResultCorrected, NotifyTemplateKinds.Text, null, "Лабораторія: результати оновлено. Перегляд: {link}", false, false),
        new(NotifyTemplates.ContactDoctor, NotifyTemplateKinds.Email, "Лабораторне дослідження виконано",
            "Добрий день! Ваше лабораторне дослідження виконано. Щоб отримати результат, зверніться, будь ласка, до свого лікаря.\n\n" + AutoNote, false, false),
        new(NotifyTemplates.ContactDoctor, NotifyTemplateKinds.Text, null, "Лабораторія: дослідження виконано. Щоб отримати результат, зверніться до лікаря.", false, false),
        new(NotifyTemplates.PortalCode, NotifyTemplateKinds.Email, "Код входу до кабінету пацієнта",
            "Ваш код для входу до кабінету пацієнта: {code}\n\nКод дійсний 10 хвилин. Якщо ви не запитували код, просто проігноруйте цей лист.", false, false),
        new(NotifyTemplates.PortalCode, NotifyTemplateKinds.Text, null, "Код входу до кабінету пацієнта: {code}. Дійсний 10 хв.", false, false),
        new(NotifyTemplates.CriticalResult, NotifyTemplateKinds.Email, "Критичний результат лабораторного дослідження", DoctorEmail, false, true),
        new(NotifyTemplates.CriticalResult, NotifyTemplateKinds.Text, null, "{text} Підтвердити: {link}", false, true),
        new(NotifyTemplates.CriticalEscalation, NotifyTemplateKinds.Email, "Ескалація: критичний результат без підтвердження", StaffEmail, false, true),
        new(NotifyTemplates.CriticalEscalation, NotifyTemplateKinds.Text, null, "{text} {link}", false, true),
        new(NotifyTemplates.CitoSlaBreach, NotifyTemplateKinds.Email, "Порушення строку виконання CITO", StaffEmail, false, true),
        new(NotifyTemplates.CitoSlaBreach, NotifyTemplateKinds.Text, null, "{text} {link}", false, true),
        new(NotifyTemplates.CapaReminder, NotifyTemplateKinds.Email, "Нагадування про коригувальну дію", StaffEmail, false, true),
        new(NotifyTemplates.CapaReminder, NotifyTemplateKinds.Text, null, "{text} {link}", false, true),
        new(NotifyTemplates.EpiSignal, NotifyTemplateKinds.Email, "Епідсигнал: кластер резистентних ізолятів", StaffEmail, false, true),
        new(NotifyTemplates.EpiSignal, NotifyTemplateKinds.Text, null, "{text} {link}", false, true)
    };
}
