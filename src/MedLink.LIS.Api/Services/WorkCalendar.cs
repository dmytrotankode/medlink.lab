using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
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
}
