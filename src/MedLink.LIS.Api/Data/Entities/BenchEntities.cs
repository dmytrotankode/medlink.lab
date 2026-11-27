// Робоче місце лаборанта й лікаря (ТЗ 28.9–28.10, FR-TL-008…014, FR-GAP-011/013/020/021, FR-WRK-009, FR-TAT-006):
// шаблони й сеанси підрахунку формули, словник результатів, інтерпретації лікаря та їхні шаблони,
// довідник критичних значень, ланцюг ескалації, налаштування користувача.
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>
/// [ЛІС] Шаблон підрахунку клітин (FR-TL-008/009/011): набір «клітина → клавіша → показник», ціль (100/200/400/500/1000).
/// Прив'язка — до показника-групи (код тесту або профілю, з якого відкривається лічильник), напр. «Лейкоцитарна формула» або «Мієлограма».
/// </summary>
[Table("lab_counting_template")]
public class LabCountingTemplate : TenantEntity
{
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>Коди показників/профілів через кому, з рядка яких відкривається цей шаблон (напр. «WBC_DIFF,DIFF»). Порожньо — доступний з будь-якого.</summary>
    [MaxLength(512)] public string? AppliesTo { get; set; }
    /// <summary>Типова ціль підрахунку (кількість клітин).</summary>
    public int DefaultTarget { get; set; } = 100;
    /// <summary>Дозволені цілі через кому (напр. «100,200,400»).</summary>
    [MaxLength(64)] public string AllowedTargets { get; set; } = "100,200,400";
    /// <summary>Клітини шаблону (JSON-масив CountingCell): код, назва, клавіша, код показника %, код показника абс., поза сумою.</summary>
    public string CellsJson { get; set; } = "[]";
    /// <summary>Кнопки морфологічних коментарів (JSON-масив рядків).</summary>
    public string? MorphologyJson { get; set; }
    /// <summary>Код показника WBC для перерахунку абсолютних значень (типово WBC).</summary>
    [MaxLength(64)] public string? WbcTestCode { get; set; } = "WBC";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>[ЛІС] Збережений сеанс підрахунку (FR-TL-010): що порахували, ціль, WBC, коментарі; попередні сеанси лишаються в історії.</summary>
[Table("lab_differential_count")]
public class LabDifferentialCount : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    /// <summary>Тест замовлення, з рядка якого відкрито лічильник (показник-група); може бути порожнім.</summary>
    [MaxLength(64)] public string? OrderTestId { get; set; }
    [MaxLength(64)] public string TemplateCode { get; set; } = "";
    public int Target { get; set; }
    /// <summary>Порахована кількість клітин, що входять у суму.</summary>
    public int Total { get; set; }
    /// <summary>JSON: код клітини → кількість.</summary>
    public string CountsJson { get; set; } = "{}";
    /// <summary>WBC (×10⁹/л), використаний для абсолютних значень; null — абсолютні не рахувались.</summary>
    public double? Wbc { get; set; }
    [MaxLength(2000)] public string? MorphologyComment { get; set; }
    [MaxLength(64)] public string? CountedById { get; set; }
    public DateTime CountedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Чинний (останній) підрахунок замовлення за цим шаблоном; попередні — false.</summary>
    public bool IsCurrent { get; set; } = true;
}

/// <summary>
/// [ЛІС] Словник результатів якісних/напівкількісних/текстових показників (FR-TL-012): короткий код → значення, позначка відхилення, порядок.
/// </summary>
[Table("lab_result_dictionary_item")]
public class LabResultDictionaryItem : TenantEntity
{
    [MaxLength(64)] public string TestCode { get; set; } = "";
    /// <summary>Короткий код для швидкого введення («н», «в», «сл», «+»).</summary>
    [MaxLength(16)] public string ShortCode { get; set; } = "";
    [MaxLength(256)] public string Value { get; set; } = "";
    /// <summary>Значення є відхиленням (прапорець ABNORMAL, «A» на бланку).</summary>
    public bool IsAbnormal { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// [ЛІС] Інтерпретація лікаря (FR-GAP-013.1): коментар до показника (order_test_id) або загальний до замовлення (order_test_id порожній).
/// Кожна зміна — нова версія; попередні лишаються (is_current=false). Друкується на бланку.
/// </summary>
[Table("lab_result_interpretation")]
public class LabResultInterpretation : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(64)] public string? OrderTestId { get; set; }
    [MaxLength(4000)] public string Text { get; set; } = "";
    /// <summary>Шаблон, з якого вставлено текст (може бути змінений лікарем).</summary>
    [MaxLength(64)] public string? TemplateId { get; set; }
    public int Version { get; set; } = 1;
    public bool IsCurrent { get; set; } = true;
    [MaxLength(64)] public string? AuthorId { get; set; }
    public DateTime AuthoredAt { get; set; } = DateTime.UtcNow;
    /// <summary>Змінено після видачі замовлення — створено виправлений бланк (FR-GAP-010).</summary>
    public bool ChangedAfterRelease { get; set; }
}

/// <summary>
/// [ЛІС] Шаблон інтерпретації з умовою (FR-GAP-013.2): показник + умова (прапорець H/L/A/N/C або діапазон значень),
/// необов'язково — другий показник замовлення з власною умовою (напр. ТТГ ↑ і вільний Т4 ↓).
/// </summary>
[Table("lab_interpretation_template")]
public class LabInterpretationTemplate : TenantEntity
{
    [MaxLength(64)] public string TestCode { get; set; } = "";
    /// <summary>ANY | H | L | A (будь-яке відхилення) | N (норма) | C (критичне).</summary>
    [MaxLength(8)] public string FlagCondition { get; set; } = "ANY";
    public double? ValueFrom { get; set; }
    public double? ValueTo { get; set; }
    [MaxLength(64)] public string? SecondTestCode { get; set; }
    [MaxLength(8)] public string? SecondFlagCondition { get; set; }
    public double? SecondValueFrom { get; set; }
    public double? SecondValueTo { get; set; }
    [MaxLength(256)] public string Title { get; set; } = "";
    [MaxLength(4000)] public string Text { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// [ЛІС] Довідник критичних (панічних) значень лабораторії (FR-GAP-021) — окремо від шарів норм: межі, затвердження завідувачем, дата перегляду.
/// Затверджений активний запис має пріоритет над crit-межами шарів норм.
/// </summary>
[Table("lab_critical_value")]
public class LabCriticalValue : TenantEntity
{
    [MaxLength(64)] public string TestCode { get; set; } = "";
    public double? CritLow { get; set; }
    public double? CritHigh { get; set; }
    [MaxLength(64)] public string? Unit { get; set; }
    [MaxLength(1000)] public string? Note { get; set; }
    /// <summary>Джерело переліку (міжнародний перелік, рішення лабораторії тощо).</summary>
    [MaxLength(256)] public string? Source { get; set; }
    [MaxLength(64)] public string? ApprovedById { get; set; }
    public DateTime? ApprovedAt { get; set; }
    /// <summary>Наступний перегляд переліку (типово +12 міс. від затвердження).</summary>
    public DateTime? ReviewDueAt { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// [ЛІС] Ланка ланцюга ескалації критичного результату (FR-GAP-020): через скільки хвилин від виявлення без дзвінка — кого сповістити
/// (напр. 1 — старша медсестра відділення через 15 хв, 2 — завідувач КДЛ через 30 хв). Порожній ланцюг — одна ланка з налаштувань лабораторії.
/// </summary>
[Table("lab_critical_escalation_step")]
public class LabCriticalEscalationStep : TenantEntity
{
    public int StepNo { get; set; }
    [MaxLength(128)] public string Title { get; set; } = "";
    /// <summary>Хвилин від виявлення критичного результату до цієї ланки.</summary>
    public int AfterMinutes { get; set; } = 30;
    /// <summary>Співробітник (org_employee); порожньо — усі активні адміністратори лабораторії.</summary>
    [MaxLength(64)] public string? EmployeeId { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>[ЛІС] Особисті налаштування користувача (FR-WRK-009, FR-TL-008, FR-WS-015): обраний розріз і фільтри, розкладка лічильника тощо.</summary>
[Table("lab_user_preference")]
public class LabUserPreference : TenantEntity
{
    [MaxLength(64)] public string EmployeeId { get; set; } = "";
    [MaxLength(64)] public string PrefKey { get; set; } = "";
    public string ValueJson { get; set; } = "null";
}

/// <summary>Клітина шаблону підрахунку (елемент lab_counting_template.cells_json).</summary>
public sealed class CountingCell
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Клавіша: «1»…«9», «0», «/», «*», «-», «+», «.» або латинська літера.</summary>
    public string Key { get; set; } = "";
    /// <summary>Показник відсотка (%), куди записується результат.</summary>
    public string? PercentTestCode { get; set; }
    /// <summary>Показник абсолютного значення (×10⁹/л) = % × WBC / 100.</summary>
    public string? AbsoluteTestCode { get; set; }
    /// <summary>Рахується окремо «на 100 лейкоцитів» і не входить у суму (нормобласти).</summary>
    public bool ExcludedFromTotal { get; set; }
}
