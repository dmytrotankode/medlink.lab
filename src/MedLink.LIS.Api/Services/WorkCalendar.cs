using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public static class CalendarDayKinds
{
    public const string Holiday = "HOLIDAY";
    public const string Workday = "WORKDAY";
    public static readonly string[] All = { Holiday, Workday };
    public static string Label(string? k) => k switch { Holiday => "Вихідний", Workday => "Робочий (перенесення)", _ => k ?? "—" };
}

public sealed class WorkCalendar
{
    private readonly HashSet<DateTime> _holidays;
    private readonly HashSet<DateTime> _workdays;

    private WorkCalendar(HashSet<DateTime> holidays, HashSet<DateTime> workdays) { _holidays = holidays; _workdays = workdays; }

    public static async Task<WorkCalendar> LoadAsync(LisDbContext db)
    {
        var rows = await db.WorkCalendar.AsNoTracking().Where(x => x.IsActive && x.RecordState != RecordStates.Deleted).ToListAsync();
        return new WorkCalendar(
            rows.Where(r => r.Kind == CalendarDayKinds.Holiday).Select(r => r.Day.Date).ToHashSet(),
            rows.Where(r => r.Kind == CalendarDayKinds.Workday).Select(r => r.Day.Date).ToHashSet());
    }

    public bool IsWorkday(DateTime day)
    {
        var d = day.Date;
        if (_holidays.Contains(d)) return false;
        if (_workdays.Contains(d)) return true;
        return d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
    }

    public DateTime AddWorkdays(DateTime from, int days)
    {
        var d = from;
        var guard = 0;
        while (days > 0 && guard++ < 3660) { d = d.AddDays(1); if (IsWorkday(d)) days--; }
        return d;
    }

    public int WorkdaysBetween(DateTime from, DateTime to)
    {
        var n = 0; var d = from.Date;
        var guard = 0;
        while (d < to.Date && guard++ < 3660) { d = d.AddDays(1); if (IsWorkday(d)) n++; }
        return n;
    }

    // ------------------------------------------------------------------ TAT і обіцяний термін (FR-GAP-053)
    /// <summary>
    /// Додає тривалість, яка «тече» лише в робочі дні календаря (вихідні й свята не рахуються; робоча субота — рахується).
    /// Дні — за часовим поясом закладу; вхід і результат — UTC.
    /// </summary>
    public DateTime AddWorkingTime(DateTime fromUtc, TimeSpan duration, TimeZoneInfo zone)
    {
        var cur = fromUtc.ToLab(zone);
        var left = duration;
        var guard = 0;
        while (left > TimeSpan.Zero && guard++ < 3660)
        {
            if (!IsWorkday(cur)) { cur = cur.Date.AddDays(1); continue; }
            var endOfDay = cur.Date.AddDays(1);
            var available = endOfDay - cur;
            if (left <= available) { cur += left; left = TimeSpan.Zero; break; }
            left -= available;
            cur = endOfDay;
        }
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(cur, DateTimeKind.Unspecified), zone);
    }

    /// <summary>Тривалість між моментами без неробочих днів календаря, хв (TAT «у нормативі»).</summary>
    public double WorkingMinutesBetween(DateTime fromUtc, DateTime toUtc, TimeZoneInfo zone)
    {
        if (toUtc <= fromUtc) return 0;
        var a = fromUtc.ToLab(zone); var b = toUtc.ToLab(zone);
        double total = 0;
        var guard = 0;
        for (var d = a.Date; d <= b.Date && guard++ < 3660; d = d.AddDays(1))
        {
            if (!IsWorkday(d)) continue;
            var start = a > d ? a : d;
            var end = b < d.AddDays(1) ? b : d.AddDays(1);
            if (end > start) total += (end - start).TotalMinutes;
        }
        return total;
    }

    /// <summary>
    /// Обіцяний термін готовності замовлення пацієнту: від реєстрації + найдовший TAT послуг (профіль; без профілю — 24 год),
    /// час тече лише в робочі дні календаря. CITO — календарний час (лабораторія працює цілодобово), не більше 2 год.
    /// </summary>
    public DateTime? PromisedReadyAt(LabOrder order, TimeZoneInfo zone)
    {
        var tests = order.Tests.Where(t => t.Status != OrderTestStatuses.Rejected).ToList();
        if (tests.Count == 0) return null;
        var hours = tests.Select(t => t.Profile?.TurnaroundHours ?? 24).DefaultIfEmpty(24).Max();
        if (order.IsUrgentCito) return order.OrderDatetime.AddHours(Math.Min(hours, 2));
        return AddWorkingTime(order.OrderDatetime, TimeSpan.FromHours(hours), zone);
    }
}
