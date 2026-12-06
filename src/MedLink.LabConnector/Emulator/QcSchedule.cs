// =============================================================================
// MedLink LIS Analyzer Connector — розклад контролю якості емулятора приладу: ранкова (і денна) ВКЯ о фіксованому
// часі лабораторії (--qc-at 07:40,13:40 --qc-tz Europe/Kyiv) і навмисний провал правил Вестгарда раз на день
// на одному приладі організації (--qc-fail-rota I/K: прилад I з K провалює контроль у дні, де номер доби mod K = I).
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Globalization;

namespace MedLink.LabConnector.Emulator;

public sealed class QcSchedule
{
    public QcSchedule(IReadOnlyList<TimeSpan> slots, TimeZoneInfo zone, int failIndex = -1, int failEvery = 0, int failSlot = 0)
    {
        if (slots.Count == 0) throw new ArgumentException("Розклад ВКЯ без жодного часу", nameof(slots));
        Slots = slots.Distinct().OrderBy(s => s).ToList();
        Zone = zone;
        FailIndex = failIndex; FailEvery = failEvery; FailSlot = Math.Clamp(failSlot, 0, Slots.Count - 1);
    }

    /// <summary>Час контролю за годинником лабораторії (від початку доби).</summary>
    public IReadOnlyList<TimeSpan> Slots { get; }
    public TimeZoneInfo Zone { get; }
    /// <summary>Номер приладу в ротації провалів (0…FailEvery-1); -1 — без навмисних провалів.</summary>
    public int FailIndex { get; }
    /// <summary>Кількість приладів у ротації (0 — без навмисних провалів).</summary>
    public int FailEvery { get; }
    /// <summary>Який контроль доби провалюється (індекс у Slots, за замовчуванням ранковий).</summary>
    public int FailSlot { get; }

    /// <summary>«07:40,13:40» → [07:40, 13:40]; false, якщо формат неправильний.</summary>
    public static bool TryParseSlots(string? text, out List<TimeSpan> slots)
    {
        slots = new List<TimeSpan>();
        if (string.IsNullOrWhiteSpace(text)) return false;
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TimeSpan.TryParseExact(part, new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out var t) || t < TimeSpan.Zero || t >= TimeSpan.FromDays(1)) return false;
            slots.Add(t);
        }
        slots = slots.Distinct().OrderBy(x => x).ToList();
        return slots.Count > 0;
    }

    /// <summary>«0/3» → (0, 3); false, якщо формат неправильний.</summary>
    public static bool TryParseRota(string? text, out int index, out int every)
    {
        index = -1; every = 0;
        var parts = (text ?? "").Split('/', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !int.TryParse(parts[0], out var i) || !int.TryParse(parts[1], out var k) || k < 1 || i < 0 || i >= k) return false;
        index = i; every = k;
        return true;
    }

    /// <summary>Часовий пояс лабораторії: заданий, інакше Europe/Kyiv (Linux і Windows), інакше локальний.</summary>
    public static TimeZoneInfo ResolveZone(string? id)
    {
        foreach (var candidate in new[] { id, "Europe/Kyiv", "Europe/Kiev", "FLE Standard Time" })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            try { return TimeZoneInfo.FindSystemTimeZoneById(candidate.Trim()); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.Local;
    }

    private DateTime LocalDate(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone).Date;

    private DateTime ToUtc(DateTime localDate, TimeSpan at)
    {
        var local = DateTime.SpecifyKind(localDate.Add(at), DateTimeKind.Unspecified);
        if (Zone.IsInvalidTime(local)) local = local.AddHours(1); // перехід на літній час
        return TimeZoneInfo.ConvertTimeToUtc(local, Zone);
    }

    /// <summary>Найближчий час контролю (UTC), строго пізніший за <paramref name="utc"/>.</summary>
    public DateTime NextAfter(DateTime utc)
    {
        var day = LocalDate(utc);
        for (var d = 0; d < 3; d++)
            foreach (var s in Slots)
            {
                var at = ToUtc(day.AddDays(d), s);
                if (at > utc) return at;
            }
        return ToUtc(day.AddDays(1), Slots[0]);
    }

    /// <summary>Номер доби лабораторії (кількість днів від 01.01.0001 за місцевою датою) — основа ротації провалів.</summary>
    public long DayNumber(DateTime utc) => LocalDate(utc).Ticks / TimeSpan.TicksPerDay;

    /// <summary>Індекс часу контролю доби для моменту <paramref name="slotUtc"/> (найближчий слот за місцевим часом).</summary>
    public int SlotIndex(DateTime slotUtc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(slotUtc, DateTimeKind.Utc), Zone).TimeOfDay;
        var best = 0;
        for (var i = 1; i < Slots.Count; i++)
            if (Math.Abs((Slots[i] - local).TotalMinutes) < Math.Abs((Slots[best] - local).TotalMinutes)) best = i;
        return best;
    }

    /// <summary>Чи цей прилад провалює контроль у цю добу (ротація між приладами організації).</summary>
    public bool IsFailDay(DateTime utc) => FailEvery > 0 && FailIndex >= 0 && DayNumber(utc) % FailEvery == FailIndex;

    /// <summary>Чи контроль у момент <paramref name="slotUtc"/> — навмисний провал доби.</summary>
    public bool IsFailRun(DateTime slotUtc) => IsFailDay(slotUtc) && SlotIndex(slotUtc) == FailSlot;
}
