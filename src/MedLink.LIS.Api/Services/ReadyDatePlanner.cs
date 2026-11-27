// Планова дата готовності позиції замовлення (FR-TND-022). Правила:
//  * CITO — реєстрація + норма CITO (AnalyticsService.CitoSlaMinutes = 45 хв), але не пізніше за звичайний строк;
//  * інакше — перший день постановки методики (дні тижня ExecutionWeekdays; порожньо — щодня) не раніше дня реєстрації
//    (зареєстровано після 17:00 — не раніше наступного дня), плюс (строк у добах − 1) діб (строк ≤ 24 год — готово в день постановки);
//    дата зсувається на найближчий робочий день виробничого календаря (WorkCalendar);
//  * send-out (зовнішня лабораторія) — реєстрація + TAT виконавця (за показником або за замовчуванням), у робочих днях.
// Час доби — 17:00 за часом закладу для дати без точного часу (дата показується в картці замовлення й бланку).
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public static class ReadyDatePlanner
{
    public static readonly TimeSpan EndOfWorkDay = TimeSpan.FromHours(17);

    /// <summary>Виробничий календар і часовий пояс закладу — завантажуються один раз на запит.</summary>
    public sealed record Context(WorkCalendar? Calendar, TimeZoneInfo Zone);

    public static async Task<Context> LoadContextAsync(LisDbContext db)
    {
        var timeZone = await db.Tenants.AsNoTracking().Where(t => t.Id == db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync();
        return new Context(await WorkCalendar.LoadAsync(db), LabClock.Zone(timeZone));
    }

    public static DateTime Compute(DateTime registeredAtUtc, bool cito, int turnaroundHours, string? executionWeekdays, int? sendOutHours, Context? context = null)
    {
        var routine = ComputeRoutine(registeredAtUtc, turnaroundHours, executionWeekdays, sendOutHours, context ?? new Context(null, LabClock.Zone(null)));
        if (!cito) return routine;
        // CITO ніколи не пізніше за звичайний строк
        var urgent = registeredAtUtc.AddMinutes(AnalyticsService.CitoSlaMinutes);
        return urgent < routine ? urgent : routine;
    }

    private static DateTime ComputeRoutine(DateTime registeredAtUtc, int turnaroundHours, string? executionWeekdays, int? sendOutHours, Context ctx)
    {
        bool IsWorkday(DateTime d) => ctx.Calendar?.IsWorkday(d) ?? d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
        var registeredLocal = registeredAtUtc.ToLab(ctx.Zone);
        var local = registeredLocal.Date;
        DateTime day;
        if (sendOutHours is > 0)
        {
            var days = Math.Max((int)Math.Ceiling(sendOutHours.Value / 24.0), 1);
            day = local;
            var guard = 0;
            while (days > 0 && guard++ < 3660) { day = day.AddDays(1); if (IsWorkday(day)) days--; }
        }
        else
        {
            var allowed = Parse(executionWeekdays);
            // зареєстровано після закінчення робочого дня — методика ставиться не раніше наступного дня
            day = registeredLocal.TimeOfDay >= EndOfWorkDay ? local.AddDays(1) : local;
            var guard = 0;
            while (guard++ < 14 && (!IsWorkday(day) || (allowed.Count > 0 && !allowed.Contains(IsoDay(day))))) day = day.AddDays(1);
            var extraDays = Math.Max(0, (int)Math.Ceiling(Math.Max(turnaroundHours, 1) / 24.0) - 1);
            day = day.AddDays(extraDays);
            guard = 0;
            while (guard++ < 14 && !IsWorkday(day)) day = day.AddDays(1);
        }
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(day + EndOfWorkDay, DateTimeKind.Unspecified), ctx.Zone);
    }

    public static HashSet<int> Parse(string? weekdays) =>
        (weekdays ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => int.TryParse(s, out var n) ? n : 0).Where(n => n is >= 1 and <= 7).ToHashSet();

    /// <summary>Нормалізація й перевірка «1,3,5»; null/порожньо — щодня.</summary>
    public static string? Normalize(string? weekdays)
    {
        if (string.IsNullOrWhiteSpace(weekdays)) return null;
        var raw = weekdays.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var set = Parse(weekdays);
        if (set.Count != raw.Length || set.Count == 0) throw ValidationException.Field("executionWeekdays", "Дні постановки: числа 1 (пн) … 7 (нд) через кому");
        return string.Join(",", set.OrderBy(x => x));
    }

    private static int IsoDay(DateTime d) => d.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)d.DayOfWeek;

    /// <summary>Перерахунок позиції (реєстрація, повтор, перенаправлення у/з зовнішньої лабораторії).</summary>
    public static async Task RecomputeAsync(LisDbContext db, LabOrderTest t, LabOrder? orderHint = null, DateTime? from = null, Context? context = null)
    {
        var order = orderHint ?? t.Order ?? await db.Orders.AsNoTracking().FirstAsync(o => o.Id == t.OrderId);
        var test = t.Test ?? await db.Tests.AsNoTracking().FirstAsync(x => x.Id == t.TestId);
        var profileHours = t.ProfileId == null ? (int?)null : await db.Profiles.AsNoTracking().Where(p => p.Id == t.ProfileId).Select(p => (int?)p.TurnaroundHours).FirstOrDefaultAsync();
        int? sendOut = null;
        if (t.PerformerId != null)
            sendOut = await db.PerformerTests.AsNoTracking().Where(x => x.PerformerId == t.PerformerId && x.TestId == t.TestId).Select(x => x.TatHours).FirstOrDefaultAsync()
                      ?? await db.Performers.AsNoTracking().Where(p => p.Id == t.PerformerId).Select(p => (int?)p.DefaultTatHours).FirstOrDefaultAsync() ?? 72;
        context ??= await LoadContextAsync(db);
        t.PlannedReadyAt = Compute(from ?? order.OrderDatetime, order.IsUrgentCito, profileHours ?? test.TurnaroundHours ?? 24, test.ExecutionWeekdays, sendOut, context);
    }
}
