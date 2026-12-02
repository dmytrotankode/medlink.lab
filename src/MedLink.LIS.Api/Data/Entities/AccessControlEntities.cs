// Права за підрозділами лабораторії, звітами, довідниками й групами функцій (FR-TND-014) і налаштування диспетчерського посту (FR-TND-015).
// Права операцій і ролі співробітника лишаються в профілях безпеки MedLink (ApplicationOperations, lab_employee_settings.lab_role);
// тут — лише звуження «до якого підрозділу, звіту, довідника, групи і яких дій з даними» поверх них.
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>Типи ресурсів правил доступу.</summary>
public static class AccessResourceTypes
{
    /// <summary>Підрозділ лабораторії (lab_section): resource_code = id секції. Правило «суб'єкт бачить секцію»; суб'єкт без жодного правила бачить усі секції.</summary>
    public const string Section = "SECTION";
    /// <summary>Звіт каталогу «Звіти» (resource_code = тип звіту). Є правила для звіту — доступ лише вказаним ролям.</summary>
    public const string Report = "REPORT";
    /// <summary>Довідник (resource_code = ім'я довідника API, напр. tests). Є правила — дії з даними лише за прапорцями ролі.</summary>
    public const string Dictionary = "DICTIONARY";
    /// <summary>Група функцій (партії, мікробіологія, патоморфологія, обладнання, ВКЯ, ЗОЯ, склад): resource_code = код групи (RightsGroups). Є правила — доступ до маршрутів групи лише вказаним ролям (перегляд/запис за прапорцями).</summary>
    public const string Group = "GROUP";
    public static readonly string[] All = { Section, Report, Dictionary, Group };
}

/// <summary>Типи суб'єктів правил доступу.</summary>
public static class AccessSubjectTypes
{
    /// <summary>Роль ЛІС (subject_id = код ролі з Domain.LabRoles).</summary>
    public const string Role = "ROLE";
    /// <summary>Співробітник (subject_id = org_employee.id); лише для підрозділів.</summary>
    public const string Employee = "EMPLOYEE";
}

/// <summary>
/// [ЛІС] Правило доступу (FR-TND-014). Підрозділи — «білий список» суб'єкта; звіти й довідники — «білий список» ролей для ресурсу.
/// Адміністратор лабораторії обмежень не має (не можна заблокувати себе).
/// </summary>
[Table("lab_access_rule")]
public class LabAccessRule : TenantEntity
{
    /// <summary>SECTION | REPORT | DICTIONARY | GROUP (AccessResourceTypes).</summary>
    [MaxLength(16)] public string ResourceType { get; set; } = "";
    [MaxLength(128)] public string ResourceCode { get; set; } = "";
    /// <summary>ROLE | EMPLOYEE (AccessSubjectTypes).</summary>
    [MaxLength(16)] public string SubjectType { get; set; } = AccessSubjectTypes.Role;
    [MaxLength(64)] public string SubjectId { get; set; } = "";
    /// <summary>Перегляд (підрозділ, звіт, довідник).</summary>
    public bool CanRead { get; set; } = true;
    /// <summary>Створення записів довідника.</summary>
    public bool CanCreate { get; set; }
    /// <summary>Зміна записів довідника.</summary>
    public bool CanUpdate { get; set; }
    /// <summary>Видалення записів довідника.</summary>
    public bool CanDelete { get; set; }
}

/// <summary>Коди панелей диспетчерського посту.</summary>
public static class DispatchPanels
{
    public const string Stages = "STAGES", Overdue = "OVERDUE", Cito = "CITO", Analyzers = "ANALYZERS", Sections = "SECTIONS", Criticals = "CRITICALS", Queue = "QUEUE";
    public static readonly string[] All = { Stages, Overdue, Cito, Analyzers, Sections, Criticals, Queue };

    public static string Title(string code) => code switch
    {
        Stages => "Етапи направлень і проб",
        Overdue => "Прострочені (TAT)",
        Cito => "CITO в роботі",
        Analyzers => "Аналізатори й коннектори",
        Sections => "Черги підрозділів",
        Criticals => "Відкриті критичні значення",
        Queue => "Електронна черга",
        _ => code
    };

    /// <summary>Пороги за замовчуванням (хв): жовтий / червоний рівень; для OVERDUE — відхилення від строку, для CRITICALS — час без дзвінка лікарю тощо.</summary>
    public static (int Warn, int Crit) DefaultThresholds(string code) => code switch
    {
        Overdue => (15, 120),
        Cito => (30, 60),
        Analyzers => (5, 30),
        Sections => (60, 180),
        Criticals => (15, 30),
        Queue => (15, 30),
        _ => (120, 480)
    };
}

/// <summary>[ЛІС] Налаштування панелі диспетчерського посту організації: показувати, порядок, пороги, ліміт рядків (FR-TND-015). Немає запису — типові значення панелі.</summary>
[Table("lab_dispatch_panel")]
public class LabDispatchPanel : TenantEntity
{
    /// <summary>STAGES | OVERDUE | CITO | ANALYZERS | SECTIONS | CRITICALS | QUEUE (DispatchPanels).</summary>
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(128)] public string? Title { get; set; }
    public bool IsEnabled { get; set; } = true;
    public int DisplayOrder { get; set; }
    /// <summary>Поріг «увага» (хв).</summary>
    public int WarnMinutes { get; set; }
    /// <summary>Поріг «критично» (хв).</summary>
    public int CritMinutes { get; set; }
    /// <summary>Скільки рядків списку показувати.</summary>
    public int MaxRows { get; set; } = 20;
}

/// <summary>[ЛІС] Спільні налаштування диспетчерського посту організації: інтервал автооновлення і строк виконання за замовчуванням.</summary>
[Table("lab_dispatch_settings")]
public class LabDispatchSettings : TenantEntity
{
    /// <summary>Автооновлення екрана (сек, 10…60): прострочене направлення з'являється не пізніше ніж за хвилину.</summary>
    public int RefreshSeconds { get; set; } = 30;
    /// <summary>Строк виконання, якщо у замовленні немає профілю з TurnaroundHours (год).</summary>
    public int DefaultSlaHours { get; set; } = 24;
    /// <summary>Максимальний строк виконання CITO (год): мінімум з профілю і цього значення.</summary>
    public int CitoSlaHours { get; set; } = 2;
}
