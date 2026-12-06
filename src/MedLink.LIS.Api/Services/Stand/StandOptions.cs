// =============================================================================
// Налаштування нічної актуалізації стенду (Lab:StandConsole:*): ключ автоматики, організації стенду з профілем даних і добовим обсягом,
// вікно дозаповнення історії, заморозка. Добовий профіль обсягу: погодинні ваги й частка вихідних для кожного профілю.
// =============================================================================
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Infrastructure;

namespace MedLink.LIS.Api.Services.Stand;

public static class StandProfiles
{
    /// <summary>Обласна лікарня (ХОКЛ): стаціонар і приймальне цілодобово, районні лікарні вдень, генератор історії ХОКЛ.</summary>
    public const string Hokl = "HOKL";
    /// <summary>Комерційна КДЛ: самозвернення й клініки-партнери, каса, нічні онлайн-замовлення; дані — сервісами ЛІС.</summary>
    public const string CommercialLab = "COMMERCIAL_LAB";

    public static readonly string[] All = { Hokl, CommercialLab };

    /// <summary>Погодинні ваги комерційної лабораторії (за місцевим часом): пік 08–11, вечір мало, уночі — онлайн-замовлення на ранок.</summary>
    public static readonly double[] CommercialHourWeights = { 0.4, 0.3, 0.2, 0.2, 0.2, 0.3, 0.8, 6, 13, 14, 12, 9, 7, 6, 6, 5, 4, 3, 2, 1.2, 0.8, 0.6, 0.5, 0.4 };

    public static IReadOnlyList<double> HourWeights(string profile) => profile == Hokl ? HoklHistoryGenerator.HourProfile : CommercialHourWeights;

    /// <summary>Множник обсягу доби: вихідні менше (у лікарні — 55 %, у комерційній КДЛ субота 60 %, неділя 30 %).</summary>
    public static double DayFactor(string profile, DayOfWeek dow) => profile == Hokl
        ? dow is DayOfWeek.Saturday or DayOfWeek.Sunday ? 0.55 : 1.08
        : dow switch { DayOfWeek.Sunday => 0.3, DayOfWeek.Saturday => 0.6, _ => 1.0 };

    /// <summary>Скільки замовлень очікується за місцеву добу day від її початку до моменту untilLocal (цілі сутки — до кінця доби).</summary>
    public static double Expected(string profile, int ordersPerDay, DateTime dayLocal, DateTime untilLocal)
    {
        var w = HourWeights(profile);
        var total = w.Sum();
        var elapsed = untilLocal - dayLocal.Date;
        if (elapsed <= TimeSpan.Zero) return 0;
        var share = 0.0;
        for (var h = 0; h < 24; h++)
        {
            var part = Math.Clamp((elapsed.TotalHours - h), 0, 1);
            share += w[h] * part;
        }
        return ordersPerDay * DayFactor(profile, dayLocal.DayOfWeek) * share / total;
    }
}

/// <summary>Організація стенду, яку прокручує нічна задача.</summary>
public sealed record StandTenant(string TenantId, string Profile, int OrdersPerDay);

public sealed class StandOptions
{
    public const string Section = "Lab:StandConsole";
    public const string AutomationHeader = "X-MedLink-Stand-Key";

    public bool Enabled { get; init; }
    /// <summary>Ключ нічної задачі (заголовок X-MedLink-Stand-Key); порожній — автоматика вимкнена.</summary>
    public string? AutomationKey { get; init; }
    public IReadOnlyList<StandTenant> Tenants { get; init; } = Array.Empty<StandTenant>();
    /// <summary>Скільки останніх діб історії перевіряється на пропуски.</summary>
    public int LookbackDays { get; init; } = 7;
    /// <summary>Скільки пропущених діб дозаповнюється за один прогін (решта — наступного).</summary>
    public int MaxGapDaysPerRun { get; init; } = 3;
    /// <summary>Доба вважається заповненою, якщо в ній не менше цієї частки очікуваного обсягу.</summary>
    public double MinDayShare { get; init; } = 0.6;
    /// <summary>Заморозка за замовчуванням (год) і найдовша (год): забута заморозка не вимикає актуалізацію назавжди.</summary>
    public int FreezeDefaultHours { get; init; } = 24;
    public int FreezeMaxHours { get; init; } = 72;
    /// <summary>Мінімум сьогоднішніх замовлень після 05:00 («нічна зміна»): ХОКЛ і комерційна КДЛ.</summary>
    public int NightMinHokl { get; init; } = 15;
    public int NightMinCommercial { get; init; } = 5;

    public static StandOptions From(IConfiguration cfg)
    {
        var s = cfg.GetSection(Section);
        var rf = s.GetSection("RollForward");
        var tenants = new List<StandTenant>();
        foreach (var t in rf.GetSection("Tenants").GetChildren())
        {
            var id = t["Id"];
            if (string.IsNullOrWhiteSpace(id)) continue;
            var profile = (t["Profile"] ?? StandProfiles.CommercialLab).Trim().ToUpperInvariant();
            if (!StandProfiles.All.Contains(profile)) profile = StandProfiles.CommercialLab;
            var perDay = t.GetValue<int?>("OrdersPerDay") ?? (profile == StandProfiles.Hokl ? HoklOrdersPerDay(cfg) : 30);
            tenants.Add(new StandTenant(id.Trim(), profile, Math.Clamp(perDay, 1, 5000)));
        }
        // без переліку — лише демо-організація ХОКЛ (якщо ввімкнена)
        if (tenants.Count == 0 && HoklDemoSeeder.Enabled(cfg))
            tenants.Add(new StandTenant(HoklDemoSeeder.TenantIdOf(cfg), StandProfiles.Hokl, HoklOrdersPerDay(cfg)));
        return new StandOptions
        {
            Enabled = s.GetValue<bool>("Enabled"),
            AutomationKey = s["AutomationKey"] is { Length: > 0 } k ? k.Trim() : null,
            Tenants = tenants,
            LookbackDays = Math.Clamp(rf.GetValue<int?>("LookbackDays") ?? 7, 1, 60),
            MaxGapDaysPerRun = Math.Clamp(rf.GetValue<int?>("MaxGapDaysPerRun") ?? 3, 0, 30),
            MinDayShare = Math.Clamp(rf.GetValue<double?>("MinDayShare") ?? 0.6, 0.1, 1),
            FreezeDefaultHours = Math.Clamp(s.GetValue<int?>("FreezeDefaultHours") ?? 24, 1, 168),
            FreezeMaxHours = Math.Clamp(s.GetValue<int?>("FreezeMaxHours") ?? 72, 1, 168),
            NightMinHokl = rf.GetValue<int?>("NightMinHokl") ?? 15,
            NightMinCommercial = rf.GetValue<int?>("NightMinCommercial") ?? 5
        };
    }

    private static int HoklOrdersPerDay(IConfiguration cfg) => Math.Clamp(cfg.GetValue<int?>("Lab:Hokl:OrdersPerDay") ?? 450, 1, 5000);

    public StandTenant? TenantOf(string tenantId) => Tenants.FirstOrDefault(t => string.Equals(t.TenantId, tenantId, StringComparison.OrdinalIgnoreCase));

    /// <summary>Зерно генерації доби: стабільний хеш (організація, дата), щоб повтор тієї самої доби давав ті самі дані.</summary>
    public static int Seed(string tenantId, DateTime dayLocal, string salt = "")
    {
        var h = 2166136261u;
        foreach (var c in $"{tenantId}:{dayLocal:yyyy-MM-dd}:{salt}") { h ^= c; h *= 16777619u; }
        return (int)(h & 0x7fffffff);
    }

    public static TimeZoneInfo Zone => LabClock.Zone(null);
}
