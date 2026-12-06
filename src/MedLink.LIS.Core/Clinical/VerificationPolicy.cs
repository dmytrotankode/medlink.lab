// =============================================================================
// MedLink LIS 4.0 — політика верифікації (рішення 1 наради з ХОКЛ 04.12.2026)
// Режим лабораторії: OFF — усе верифікує людина без позначок; PRECHECK — система позначає чисті результати,
// верифікує людина (типово, ХОКЛ); FULL — дозволене автоверифікується за правилами.
// Назовні (МІС, кабінет пацієнта, ЄСОЗ) без людського VERIFIED не йде нічого, крім AUTO_VERIFIED, отриманого в ефективному FULL.
// =============================================================================
namespace MedLink.LIS.Core.Clinical;

public static class AutoverifyModes
{
    public const string Off = "OFF", Precheck = "PRECHECK", Full = "FULL";
    public static readonly string[] All = { Off, Precheck, Full };

    public static string Normalize(string? mode) => All.FirstOrDefault(m => string.Equals(m, mode?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Precheck;

    private static int Rank(string mode) => mode switch { Off => 0, Full => 2, _ => 1 };

    /// <summary>Менший із двох режимів (OFF &lt; PRECHECK &lt; FULL).</summary>
    public static string Min(string a, string b) => Rank(Normalize(a)) <= Rank(Normalize(b)) ? Normalize(a) : Normalize(b);
}

public static class PrecheckStatuses
{
    public const string Ok = "OK", Attention = "ATTENTION";
}

/// <summary>Як верифіковано показник (lab_test_result.verification_mode).</summary>
public static class VerificationModes
{
    public const string Single = "SINGLE", Order = "ORDER", OrderClean = "ORDER_CLEAN", Batch = "BATCH", BulkCleanOrders = "BULK_CLEAN_ORDERS", AutoRules = "AUTO_RULES";
}

/// <summary>Групова дія над відхиленнями / ручними значеннями: CONFIRM — групою з явним переліком; SINGLE — лише поштучно.</summary>
public static class GroupPolicies
{
    public const string Confirm = "CONFIRM", Single = "SINGLE";
    public static string Normalize(string? v) => string.Equals(v?.Trim(), Single, StringComparison.OrdinalIgnoreCase) ? Single : Confirm;
}

public static class VerificationPolicy
{
    /// <summary>
    /// Ефективний режим для результату: режим лабораторії, обмежений призупиненням.
    /// FULL можливий лише коли жодне фіксоване правило Ф1–Ф13 не спрацювало.
    /// </summary>
    public static string EffectiveMode(string? labMode, bool suspended)
    {
        var mode = AutoverifyModes.Normalize(labMode);
        if (suspended) mode = AutoverifyModes.Min(mode, AutoverifyModes.Precheck);
        return mode;
    }

    /// <summary>Позначка попередньої перевірки: null — режим OFF; OK — чисте; ATTENTION — спрацювало правило.</summary>
    public static string? PrecheckStatus(string effectiveMode, bool clean) =>
        effectiveMode == AutoverifyModes.Off ? null : clean ? PrecheckStatuses.Ok : PrecheckStatuses.Attention;

    /// <summary>Чи можна автоматично перевести результат у AUTO_VERIFIED.</summary>
    public static bool MayAutoVerify(string effectiveMode, bool clean) => effectiveMode == AutoverifyModes.Full && clean;
}
