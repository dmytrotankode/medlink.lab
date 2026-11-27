// =============================================================================
// Конфіденційні та кодовані дослідження (FR-GAP-004): єдина точка правил маскування для всіх каналів.
//   • Конфіденційний тест — показник довідника з is_confidential (ВІЛ, генетика, ІПСШ…) або будь-який тест анонімного замовлення.
//   • Анонімне (кодоване) замовлення — lab_order.is_anonymous: пацієнт скрізь показується кодом A-{рр}-{00000}.
// Хто що бачить:
//   • Право ConfidentialResultsRead (типово LAB_ADMIN, LAB_DOCTOR): значення й ПІБ анонімного пацієнта в картці замовлення,
//     робочих списках і журналах; кожен такий перегляд пишеться в аудит (CONFIDENTIAL_READ: хто, коли, які тести, канал).
//   • Інші ролі (лаборант, реєстратор, медсестра, кур'єр): замість значення — «конфіденційно», прапорець і норма приховані;
//     замість ПІБ анонімного пацієнта — код. Введення результату (PUT) не обмежується — лаборант виконує дослідження.
//   • Портали (кабінет пацієнта, лікаря, клініки) і масова видача: значення ніколи не показується — «Результат конфіденційний — отримайте особисто»;
//     анонімні замовлення в кабінеті пацієнта не показуються взагалі, сповіщення пацієнту про них не надсилаються.
//   • Бланк: конфіденційні значення друкуються лише на явний запит співробітника з правом (?includeConfidential=true, аудит);
//     інакше в рядку — «видається особисто». Анонімний пацієнт на бланку й етикетках — лише кодом.
//   • МІС: події містять лише факт і статус (без значень) з ознакою confidential.
// =============================================================================
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public static class ConfidentialPolicy
{
    /// <summary>Підміна значення у внутрішніх списках для ролей без права.</summary>
    public const string Masked = "конфіденційно";
    /// <summary>Підміна значення в порталах і бланку.</summary>
    public const string PatientMessage = "Результат конфіденційний — отримайте особисто";
    /// <summary>Коротка підміна в рядку бланка.</summary>
    public const string ReportMessage = "видається особисто";
    public const string ReadAuditAction = "CONFIDENTIAL_READ";
    public const string AnonymousCodeNumerator = "lab_anonymous_code";
    public const string AnonymousCodeMask = "A-{yy}-{00000}";

    public static bool CanRead(IRolePolicy policy) => policy.Can(nameof(ApplicationOperations.ConfidentialResultsRead));

    /// <summary>Тест конфіденційний: показник довідника позначено або замовлення анонімне.</summary>
    public static bool IsConfidential(LabOrderTest t, LabOrder? order = null) => t.Test?.IsConfidential == true || t.Profile?.IsConfidential == true || (order ?? t.Order)?.IsAnonymous == true;

    /// <summary>У замовленні є хоча б один конфіденційний тест (або замовлення анонімне).</summary>
    public static bool HasConfidential(LabOrder o) => o.IsAnonymous || o.Tests.Any(t => t.Test?.IsConfidential == true || t.Profile?.IsConfidential == true);

    /// <summary>Тести замовлення, позначені конфіденційними в довіднику (коли навігацію Test не завантажено).</summary>
    public static async Task<HashSet<string>> ConfidentialTestIdsAsync(LisDbContext db, IEnumerable<string> testIds)
    {
        var ids = testIds.Distinct().ToList();
        return (await db.Tests.AsNoTracking().Where(d => ids.Contains(d.Id) && d.IsConfidential).Select(d => d.Id).ToListAsync()).ToHashSet();
    }

    /// <summary>Показники замовлення (lab_order_test.id), конфіденційні за довідником показника або послуги (FR-GAP-004.1) — без завантаження навігацій.</summary>
    public static async Task<HashSet<string>> ConfidentialOrderTestIdsAsync(LisDbContext db, IEnumerable<LabOrderTest> tests)
    {
        var list = tests.ToList();
        var testIds = list.Select(t => t.TestId).Distinct().ToList();
        var profileIds = list.Where(t => t.ProfileId != null).Select(t => t.ProfileId!).Distinct().ToList();
        var byTest = (await db.Tests.AsNoTracking().Where(d => testIds.Contains(d.Id) && d.IsConfidential).Select(d => d.Id).ToListAsync()).ToHashSet();
        var byProfile = profileIds.Count == 0 ? new HashSet<string>() : (await db.Profiles.AsNoTracking().Where(p => profileIds.Contains(p.Id) && p.IsConfidential).Select(p => p.Id).ToListAsync()).ToHashSet();
        return list.Where(t => byTest.Contains(t.TestId) || (t.ProfileId != null && byProfile.Contains(t.ProfileId))).Select(t => t.Id).ToHashSet();
    }

    /// <summary>
    /// Передача конфіденційного результату назовні (МІС/ЄСОЗ, send-out) — FR-GAP-004.4: лише якщо показник дозволяє (ConfidentialExternalAllowed);
    /// для анонімного замовлення — ніколи з персональними даними (вирішує викликач).
    /// </summary>
    public static bool ExternalAllowed(LabOrderTest t, LabOrder? order = null) => !IsConfidential(t, order) || (t.Test?.ConfidentialExternalAllowed == true && (order ?? t.Order)?.IsAnonymous != true);

    /// <summary>Чи приховати значення тесту від поточного користувача.</summary>
    public static bool MasksValue(LabOrderTest t, bool canRead, LabOrder? order = null) => !canRead && IsConfidential(t, order);

    /// <summary>Як підписати анонімного пацієнта: «Анонімно A-26-00001».</summary>
    public static string AnonymousCaption(LabOrder o) => string.IsNullOrEmpty(o.AnonymousCode) ? "Анонімно" : $"Анонімно {o.AnonymousCode}";

    /// <summary>Чи приховати ПІБ пацієнта від поточного користувача (внутрішні екрани).</summary>
    public static bool MasksPatient(LabOrder? o, bool canRead) => o?.IsAnonymous == true && !canRead;

    /// <summary>ПІБ для внутрішніх екранів: код для анонімного замовлення без права, інакше ПІБ картки.</summary>
    public static string PatientName(LabOrder? o, bool canRead) => o == null ? "" : MasksPatient(o, canRead) ? AnonymousCaption(o) : o.Patient?.Caption ?? "";

    /// <summary>ПІБ для друкованих і зовнішніх документів (бланк, етикетка, портали) — для анонімного замовлення завжди код.</summary>
    public static string PrintedPatientName(LabOrder? o) => o == null ? "" : o.IsAnonymous ? AnonymousCaption(o) : o.Patient?.Caption ?? "";

    /// <summary>
    /// Аудит перегляду значень конфіденційних результатів (один запис на замовлення). Пише лише для користувача з правом
    /// (іншим значення не віддаються). Якщо в контексті немає інших незбережених змін — зберігає запис одразу (GET-запити).
    /// </summary>
    /// <param name="order">Замовлення (картка): для анонімного замовлення фіксується й перегляд ПІБ пацієнта.</param>
    public static async Task LogReadAsync(LisDbContext db, IAuditService audit, IRolePolicy policy, IEnumerable<LabOrderTest> tests, string channel, LabOrder? order = null)
    {
        if (!CanRead(policy)) return;
        var rows = tests.Where(t => t.Result != null && IsConfidential(t, order)).ToList();
        var identity = order?.IsAnonymous == true;
        if (rows.Count == 0 && !identity) return;
        var saveNow = !db.ChangeTracker.HasChanges();
        if (rows.Count == 0)
            audit.Log(ReadAuditAction, "lab_order", order!.Id, null, new { channel, anonymousCode = order.AnonymousCode, anonymousIdentity = true }, "Перегляд даних анонімного пацієнта");
        // FR-GAP-004.6: той самий перегляд — у журналі доступу до результатів (з IP); збереження — разом із записом аудиту нижче
        foreach (var g in rows.GroupBy(t => t.OrderId))
            await audit.LogAccessAsync(channel == "report" ? Data.Entities.ResultAccessActions.Print : Data.Entities.ResultAccessActions.View, channel, g.Key, g.Select(t => t.TestCode), confidential: true);
        if (rows.Count == 0) await audit.LogAccessAsync(Data.Entities.ResultAccessActions.View, channel, order!.Id, null, confidential: true, comment: "Дані анонімного пацієнта");
        foreach (var g in rows.GroupBy(t => t.OrderId))
            audit.Log(ReadAuditAction, "lab_order", g.Key, null,
                new { channel, tests = g.Select(t => t.TestCode).Distinct().ToList(), orderTestIds = g.Select(t => t.Id).ToList(), anonymousCode = identity ? order!.AnonymousCode : null, anonymousIdentity = identity },
                "Перегляд конфіденційного результату");
        if (saveNow) await db.SaveChangesAsync();
    }
}
