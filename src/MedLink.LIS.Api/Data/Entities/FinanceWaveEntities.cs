// Пакет 3.7 «Фінанси-хвиля»: довідник знижок і промокодів, знижка замовлення (FR-BIL-001).
// Ліміти програми й кредитний ліміт платника — колонки lab_payer, сума знижки й надлишку понад ліміт — колонки lab_order.
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>Види знижок (FR-BIL-001).</summary>
public static class DiscountKinds
{
    /// <summary>Соціальна категорія (пенсіонери, ветерани…): обирається реєстратором, може вимагати номер документа.</summary>
    public const string Social = "SOCIAL";
    /// <summary>Акція: діє в період дії, обирається реєстратором.</summary>
    public const string Promo = "PROMO";
    /// <summary>Промокод: застосовується введенням коду, ліміт використань.</summary>
    public const string PromoCode = "PROMOCODE";
    /// <summary>Ручна знижка співробітника з причиною (лише з правом lab.order_discount_manual).</summary>
    public const string Manual = "MANUAL";
    public static readonly string[] Dictionary = { Social, Promo, PromoCode };
    public static string Label(string? k) => k switch { Social => "Соціальна категорія", Promo => "Акція", PromoCode => "Промокод", Manual => "Ручна знижка", _ => k ?? "" };
}

/// <summary>[ЛІС] Довідник знижок: соціальні категорії, акції, промокоди (FR-BIL-001).</summary>
[Table("lab_discount")]
public class LabDiscount : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>SOCIAL | PROMO | PROMOCODE (DiscountKinds).</summary>
    [MaxLength(16)] public string Kind { get; set; } = DiscountKinds.Promo;
    /// <summary>Знижка у відсотках від частки пацієнта (0…100).</summary>
    public decimal Percent { get; set; }
    /// <summary>Промокод (лише для PROMOCODE), без урахування регістру.</summary>
    [MaxLength(32)] public string? PromoCode { get; set; }
    public DateTime? ValidFrom { get; set; }
    public DateTime? ValidTo { get; set; }
    /// <summary>Скільки разів можна застосувати (порожньо — без обмеження).</summary>
    public int? MaxUses { get; set; }
    public int UsedCount { get; set; }
    /// <summary>Соціальна категорія: потрібен номер підтвердного документа.</summary>
    public bool RequiresDocument { get; set; }
    public bool IsActive { get; set; } = true;
    [MaxLength(512)] public string? Note { get; set; }

    public bool IsValidAt(DateTime at) => IsActive && RecordState != RecordStates.Deleted
        && (ValidFrom == null || ValidFrom.Value.Date <= at.Date) && (ValidTo == null || ValidTo.Value.Date >= at.Date);
}

/// <summary>[ЛІС] Знижка, застосована до замовлення (одна чинна на замовлення; попередні лишаються в історії з is_active = false).</summary>
[Table("lab_order_discount")]
public class LabOrderDiscount : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    /// <summary>Позиція довідника (порожньо — ручна знижка).</summary>
    [MaxLength(64)] public string? DiscountId { get; set; }
    [MaxLength(16)] public string Kind { get; set; } = DiscountKinds.Manual;
    [MaxLength(32)] public string? Code { get; set; }
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>Відсоток знижки (для ручної — або відсоток, або сума).</summary>
    public decimal? Percent { get; set; }
    /// <summary>Фіксована сума ручної знижки, грн.</summary>
    public decimal? FixedAmount { get; set; }
    /// <summary>Фактична сума знижки після останнього перерахунку.</summary>
    public decimal Amount { get; set; }
    [MaxLength(512)] public string? Reason { get; set; }
    [MaxLength(64)] public string? DocumentNumber { get; set; }
    [MaxLength(64)] public string? GrantedById { get; set; }
    public DateTime GrantedAt { get; set; } = DateTime.UtcNow;
    public bool IsActive { get; set; } = true;
}
