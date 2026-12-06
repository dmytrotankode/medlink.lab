// =============================================================================
// Інваріанти стенду «на ранок» (план стенду §3.2.3). Кожен інваріант перевіряє одну умову свіжості демо-даних організації і, якщо може,
// ремонтує її справжніми сервісами ЛІС. Повторний прогін безпечний: ремонтується лише те, що не виконується.
// Інваріанти без ремонту (вхідні потоки зовнішніх сторін, ранкова ВКЯ від емуляторів) лише звітують: їх відновлюють диригент пісочниці
// й емулятори приладів.
// =============================================================================
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed.Demo;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Bi;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Stand;

/// <summary>Результат перевірки одного інваріанта.</summary>
public sealed record StandCheck(bool Ok, string Actual, string Expected, string? Note = null);

/// <summary>Рядок звіту свіжості й прогону.</summary>
public sealed record StandInvariantResult(string Code, string Title, bool Ok, string Actual, string Expected, bool Repairable, bool Repaired, int Changes, string? Note, string? Error, long Ms);

/// <summary>Контекст прогону для однієї організації.</summary>
public sealed class StandRunContext
{
    public required LisDbContext Db { get; init; }
    public required IServiceProvider Services { get; init; }
    public required StandTenant Tenant { get; init; }
    public required StandOptions Options { get; init; }
    public required DateTime Now { get; init; }
    public required string RobotId { get; init; }
    public bool DryRun { get; init; }
    public TimeZoneInfo Zone { get; } = StandOptions.Zone;
    public DateTime LocalNow => Now.ToLab(Zone);
    public DateTime TodayLocal => LocalNow.Date;
    public bool IsHokl => Tenant.Profile == StandProfiles.Hokl;
    public int OrdersAdded { get; set; }
    public int DaysFilled { get; set; }
    /// <summary>Найраніша доба, у якій змінились замовлення (для перебудови добових агрегатів).</summary>
    public DateTime? KpiDirtyFrom { get; set; }

    public DateTime ToUtc(DateTime local)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (Zone.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, Zone);
    }

    public void MarkDirty(DateTime dayLocal) { if (KpiDirtyFrom == null || dayLocal.Date < KpiDirtyFrom) KpiDirtyFrom = dayLocal.Date; }

    /// <summary>Крок у власній транзакції (або точці збереження в межах запиту пульта): помилка відкочує лише цей крок.</summary>
    public async Task<T> InTxAsync<T>(Func<Task<T>> action)
    {
        return await Db.RunInTenantAsync(async () =>
        {
            await using var tx = await Db.BeginNestedAsync();
            var r = await action();
            await tx.CommitAsync();
            return r;
        });
    }

    public T Get<T>() where T : notnull => Services.GetRequiredService<T>();
}

public interface IStandInvariant
{
    /// <summary>Ремонт сам ділить роботу на транзакції (по добі), а не одну спільну.</summary>
    bool OwnTransactions => false;
    string Code { get; }
    string Title { get; }
    /// <summary>Чи може прокрутка відремонтувати інваріант (інакше лише звіт).</summary>
    bool Repairable(StandRunContext c) => true;
    /// <summary>Чи стосується інваріант організації (немає модуля/даних — не перевіряється).</summary>
    Task<bool> AppliesAsync(StandRunContext c) => Task.FromResult(true);
    Task<StandCheck> CheckAsync(StandRunContext c);
    /// <summary>Ремонт; повертає кількість змін. Викликається лише для червоного інваріанта поза сухим режимом.</summary>
    Task<int> RepairAsync(StandRunContext c) => Task.FromResult(0);
}

public static class StandInvariants
{
    /// <summary>Порядок важливий: дати й закриття вчорашнього — перед дозаповненням, агрегати — останніми.</summary>
    public static IReadOnlyList<IStandInvariant> All { get; } = new IStandInvariant[]
    {
        new DateBombsInvariant(), new OrdStaleInvariant(), new CashInvariant(), new HistoryInvariant(), new OrdTodayInvariant(), new CitoInvariant(), new CritInvariant(),
        new QcLotsInvariant(), new QcMorningInvariant(), new LotExpInvariant(), new StockLowInvariant(), new QueueInvariant(), new JournalInvariant(), new ContainerInvariant(),
        new PreauthInvariant(), new SendOutInvariant(), new EheInvariant(), new MisInInvariant(), new DutyInvariant(), new KpiInvariant()
    };

    public static readonly string[] OpenStatuses =
    {
        OrderStatuses.New, OrderStatuses.Collected, OrderStatuses.InTransit, OrderStatuses.Received, OrderStatuses.InProgress, OrderStatuses.PartiallyCompleted, OrderStatuses.Completed
    };

    /// <summary>Замовлення лабораторії (без патоморфології й окремих відділень) за проміжок [from; to).</summary>
    public static Task<int> OrdersBetweenAsync(LisDbContext db, DateTime fromUtc, DateTime toUtc) =>
        db.Orders.AsNoTracking().CountAsync(o => o.PathologyKind == null && o.LabDepartment == null && o.OrderDatetime >= fromUtc && o.OrderDatetime < toUtc);

    public static string Yes(bool v) => v ? "так" : "ні";
}

// ------------------------------------------------------------------ дати («часові бомби»)

/// <summary>Договори платників і поліси, програми ЗОЯ, розклади звітів, акції, щорічна оцінка партнерів — не спливають самі собою.</summary>
public sealed class DateBombsInvariant : IStandInvariant
{
    public string Code => "DATE-BOMBS";
    public string Title => "Договори, поліси, ЗОЯ, розклади й акції чинні";

    private sealed record Found(List<LabPayer> Payers, List<OrdPatientInsurance> Policies, List<LabEqaProgram> Eqa, List<LabReportSchedule> Schedules, List<LabDiscount> Promos, List<LabPerformerEvaluation> Reviews)
    {
        public int Total => Payers.Count + Policies.Count + Eqa.Count + Schedules.Count + Promos.Count + Reviews.Count;
    }

    private static async Task<Found> FindAsync(StandRunContext c, bool track)
    {
        var db = c.Db;
        var today = c.Now.Date;
        var horizon = today.AddDays(183);
        var lapsed = today.AddDays(-30);
        IQueryable<T> Q<T>(IQueryable<T> q) where T : class => track ? q : q.AsNoTracking();
        var payers = await Q(db.Payers).Where(p => p.IsActive && p.RecordState != RecordStates.Deleted && p.ContractValidTo != null && p.ContractValidTo < horizon && p.ContractValidTo >= lapsed).ToListAsync();
        var policies = await Q(db.PatientInsurances).Where(p => p.IsActive && p.ValidTo != null && p.ValidTo < today.AddDays(30) && p.ValidTo >= lapsed).ToListAsync();
        var programs = await Q(db.EqaPrograms).Where(p => p.IsActive && p.RecordState != RecordStates.Deleted && p.PeriodTo != null && p.PeriodTo < today).ToListAsync();
        var current = await db.EqaPrograms.AsNoTracking().Where(p => p.IsActive && p.PeriodTo != null && p.PeriodTo >= today).Select(p => p.Name).ToListAsync();
        programs = programs.Where(p => !current.Contains(p.Name)).ToList();
        var schedules = await Q(db.ReportSchedules).Where(s => s.RecordState != RecordStates.Deleted && s.Frequency != "NONE" && s.NextRunAt != null && s.NextRunAt < c.Now.AddHours(-1)).ToListAsync();
        var promos = await Q(db.Discounts).Where(d => d.IsActive && d.RecordState != RecordStates.Deleted && d.Kind == DiscountKinds.Promo && d.ValidTo != null && d.ValidTo < today.AddDays(7) && d.ValidTo >= today.AddDays(-7)).ToListAsync();
        var reviews = await Q(db.PerformerEvaluations).Where(e => e.RecordState != RecordStates.Deleted && e.NextReviewAt != null && e.NextReviewAt < today).ToListAsync();
        // лише остання оцінка партнера (давні роки лишаються як є)
        var lastIds = (await db.PerformerEvaluations.AsNoTracking().Where(e => e.RecordState != RecordStates.Deleted)
            .Select(e => new { e.Id, e.PerformerId, e.Year }).ToListAsync()).GroupBy(e => e.PerformerId).Select(g => g.OrderByDescending(e => e.Year).First().Id).ToHashSet();
        reviews = reviews.Where(r => lastIds.Contains(r.Id)).ToList();
        return new Found(payers, policies, programs, schedules, promos, reviews);
    }

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var f = await FindAsync(c, false);
        return new StandCheck(f.Total == 0,
            $"договорів {f.Payers.Count}, полісів {f.Policies.Count}, програм ЗОЯ {f.Eqa.Count}, розкладів {f.Schedules.Count}, акцій {f.Promos.Count}, оцінок партнерів {f.Reviews.Count}",
            "договори ≥ 6 міс., поліси ≥ 30 діб, ЗОЯ на поточний рік, наступний запуск розкладів у майбутньому");
    }

    public async Task<int> RepairAsync(StandRunContext c)
    {
        var f = await FindAsync(c, true);
        var today = c.Now.Date;
        var audit = c.Get<IAuditService>();
        foreach (var p in f.Payers)
        {
            var to = new DateTime(today.Year + 1, 12, 31, 0, 0, 0, DateTimeKind.Utc);
            if (to < today.AddDays(183)) to = to.AddYears(1);
            audit.Log("STAND_ROLL_FORWARD", "lab_payer", p.Id, new { p.ContractValidTo }, new { contractValidTo = to }, "Стенд: продовжено договір платника");
            p.ContractValidTo = to;
        }
        foreach (var p in f.Policies) p.ValidTo = today.AddMonths(7);
        foreach (var s in f.Schedules) s.NextRunAt = ReportScheduleService.NextRun(s.Frequency, s.AtTime, s.DayOfWeek, s.DayOfMonth, c.Now);
        foreach (var d in f.Promos) d.ValidTo = today.AddDays(45);
        foreach (var e in f.Reviews) e.NextReviewAt = today.AddMonths(3);
        await c.Db.SaveChangesAsync();
        // ЗОЯ: нова програма на поточний рік з тими самими показниками, попередня — неактивна (історія раундів лишається за нею)
        var eqa = c.Get<EqaService>();
        foreach (var old in f.Eqa)
        {
            var analytes = await c.Db.EqaAnalytes.AsNoTracking().Where(a => a.ProgramId == old.Id).ToListAsync();
            await eqa.CreateProgramAsync(new EqaProgramRequest
            {
                Provider = old.Provider, Name = old.Name, ParticipantId = old.ParticipantId,
                ContractNumber = old.ContractNumber == null ? null : System.Text.RegularExpressions.Regex.Replace(old.ContractNumber, @"20\d\d", today.Year.ToString()),
                PeriodFrom = new DateTime(today.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc), PeriodTo = new DateTime(today.Year, 12, 31, 0, 0, 0, DateTimeKind.Utc),
                RoundsPerYear = old.RoundsPerYear, ContactPerson = old.ContactPerson, CapaOnRepeatedQuestionable = old.CapaOnRepeatedQuestionable, IsActive = true,
                Analytes = analytes.Select(a => new EqaAnalyteRequest { TestCode = a.TestCode, AnalyzerId = a.AnalyzerId, ProviderAnalyteCode = a.ProviderAnalyteCode, Method = a.Method, ProviderUnit = a.ProviderUnit, ConversionFactor = a.ConversionFactor }).ToList()
            });
            var tracked = await c.Db.EqaPrograms.FirstAsync(p => p.Id == old.Id);
            tracked.IsActive = false;
            await c.Db.SaveChangesAsync();
        }
        return f.Total;
    }
}

// ------------------------------------------------------------------ замовлення

/// <summary>Немає незавершених рутинних замовлень, старших за 36 год, і CITO, старших за 6 год («закрити вчора»).</summary>
public sealed class OrdStaleInvariant : IStandInvariant
{
    public const int ShowcaseAllowed = 3;
    public string Code => "ORD-STALE";
    public string Title => "Немає застарілих незавершених замовлень";

    private static Task<int> CountAsync(StandRunContext c)
    {
        if (!c.IsHokl) return CommercialDayGenerator.StaleQuery(c.Db, c.Now, c.RobotId).CountAsync();
        var routine = c.Now.AddHours(-36);
        var cito = c.Now.AddHours(-6);
        return c.Db.Orders.AsNoTracking().Where(HoklLiveRepair.NotAwaitingIdentification(c.Db))
            .CountAsync(o => o.PathologyKind == null && o.LabDepartment == null && o.MisReferralId == null && o.ReleasedAt == null
                             && StandInvariants.OpenStatuses.Contains(o.Status) && (o.OrderDatetime < routine || (o.IsUrgentCito && o.OrderDatetime < cito)));
    }

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var n = await CountAsync(c);
        var allowed = c.IsHokl ? ShowcaseAllowed : 0;
        return new StandCheck(n <= allowed, n.ToString(), $"≤ {allowed}", c.IsHokl ? null : "лише замовлення Робота стенду");
    }

    public async Task<int> RepairAsync(StandRunContext c) => c.IsHokl
        ? await c.Get<HoklLiveRepair>().CloseStaleAsync(c.Now)
        : await c.Get<CommercialDayGenerator>().CloseStaleAsync(c.Now, c.RobotId);
}

/// <summary>Історія за останні LookbackDays діб без пропусків (сервер лежав, стенд не прокручувався).</summary>
public sealed class HistoryInvariant : IStandInvariant
{
    public string Code => "ORD-HISTORY";
    public bool OwnTransactions => true;
    public string Title => "Історія замовлень без пропущених діб";

    public static async Task<List<(DateTime Day, int Have, int Want)>> GapsAsync(StandRunContext c)
    {
        var gaps = new List<(DateTime, int, int)>();
        for (var d = c.Options.LookbackDays; d >= 1; d--)
        {
            var day = c.TodayLocal.AddDays(-d);
            var want = (int)Math.Round(StandProfiles.Expected(c.Tenant.Profile, c.Tenant.OrdersPerDay, day, day.AddDays(1)));
            var have = await StandInvariants.OrdersBetweenAsync(c.Db, c.ToUtc(day), c.ToUtc(day.AddDays(1)));
            if (want > 0 && have < want * c.Options.MinDayShare) gaps.Add((day, have, want));
        }
        return gaps;
    }

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var gaps = await GapsAsync(c);
        return new StandCheck(gaps.Count == 0, gaps.Count == 0 ? "0" : $"{gaps.Count}: " + string.Join(", ", gaps.Select(g => $"{g.Day:dd.MM} ({g.Have}/{g.Want})")),
            $"0 діб із обсягом < {c.Options.MinDayShare:P0} очікуваного за {c.Options.LookbackDays} діб");
    }

    public async Task<int> RepairAsync(StandRunContext c)
    {
        // найсвіжіші пропуски — першими (вчора важливіше), у межах доби — за зростанням дати (номери змін каси й замовлень ідуть по порядку)
        // ремонт іде поза спільною транзакцією (OwnTransactions): підрахунок — у контексті організації, інакше RLS: «app.tenant_id is not set»
        var todo = (await c.Db.RunInTenantAsync(() => GapsAsync(c))).OrderByDescending(g => g.Day).Take(c.Options.MaxGapDaysPerRun).OrderBy(g => g.Day).ToList();
        var added = 0;
        foreach (var (day, have, want) in todo)
        {
            var n = await c.InTxAsync(() => StandDayFiller.FillAsync(c, day, want - have, c.ToUtc(day.AddDays(1))));
            added += n;
            c.DaysFilled++;
            c.MarkDirty(day);
        }
        c.OrdersAdded += added;
        return added;
    }
}

/// <summary>Сьогоднішня доба: замовлення за профілем доби до поточного моменту (після 05:00 — не менше «нічної зміни»).</summary>
public sealed class OrdTodayInvariant : IStandInvariant
{
    public string Code => "ORD-TODAY";
    public bool OwnTransactions => true;
    public string Title => "Замовлення сьогоднішньої доби";

    private static async Task<(int Have, int Want)> CountAsync(StandRunContext c)
    {
        var expected = StandProfiles.Expected(c.Tenant.Profile, c.Tenant.OrdersPerDay, c.TodayLocal, c.LocalNow);
        var night = c.LocalNow.Hour >= 5 ? (c.IsHokl ? c.Options.NightMinHokl : c.Options.NightMinCommercial) : 0;
        var want = (int)Math.Round(Math.Max(expected * c.Options.MinDayShare, night));
        var have = await StandInvariants.OrdersBetweenAsync(c.Db, c.ToUtc(c.TodayLocal), c.Now.AddMinutes(1));
        return (have, want);
    }

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var (have, want) = await CountAsync(c);
        return new StandCheck(have >= want, have.ToString(), $"≥ {want}");
    }

    public async Task<int> RepairAsync(StandRunContext c)
    {
        var (have, _) = await c.Db.RunInTenantAsync(() => CountAsync(c));
        var target = (int)Math.Round(Math.Max(StandProfiles.Expected(c.Tenant.Profile, c.Tenant.OrdersPerDay, c.TodayLocal, c.LocalNow),
            c.LocalNow.Hour >= 5 ? (c.IsHokl ? c.Options.NightMinHokl : c.Options.NightMinCommercial) : 0));
        if (target <= have) return 0;
        var n = await c.InTxAsync(() => StandDayFiller.FillAsync(c, c.TodayLocal, target - have, c.Now));
        c.OrdersAdded += n;
        c.MarkDirty(c.TodayLocal);
        return n;
    }
}

/// <summary>Дозаповнення доби генератором профілю організації (ХОКЛ — пакетний генератор історії, комерційна КДЛ — сервісами з касою).</summary>
public static class StandDayFiller
{
    public static async Task<int> FillAsync(StandRunContext c, DateTime dayLocal, int count, DateTime untilUtc)
    {
        if (count <= 0) return 0;
        var seed = StandOptions.Seed(c.Tenant.TenantId, dayLocal, untilUtc.ToString("HHmm"));
        if (c.IsHokl)
        {
            var gen = new HoklHistoryGenerator(c.Db, 1, c.Tenant.OrdersPerDay, seed, c.Now);
            var n = await gen.AddDayAsync(dayLocal, count, untilUtc, Math.Max(1, count / 6));
            await StandRobot.ActAsync(c.Db, c.Get<ICurrentEmployee>());
            return n;
        }
        var cash = await CashInvariant.DeskAsync(c.Db);
        var isToday = dayLocal.Date == c.TodayLocal;
        string? shiftId = null;
        if (cash != null)
        {
            var open = await c.Db.CashShifts.AsNoTracking().Where(s => s.RegisterId == cash.Id && s.Status == CashShiftStatuses.Open).Select(s => new { s.Id, s.OpenedAt }).FirstOrDefaultAsync();
            if (isToday) shiftId = open != null && open.OpenedAt >= c.ToUtc(c.TodayLocal) ? open.Id : null;
            else if (open == null) shiftId = await CashInvariant.OpenAsync(c, cash.Id);
        }
        var report = await c.Get<CommercialDayGenerator>().AddDayAsync(dayLocal, count, c.Now, seed, c.RobotId, shiftId, cash?.Id);
        if (!isToday && shiftId != null) await CashInvariant.CloseAsync(c, shiftId, dayLocal);
        return report.Orders;
    }
}

/// <summary>Термінові замовлення в роботі: ≥ 3 відкритих CITO за останні 3 год (комерційна КДЛ — у робочі години 08–19).</summary>
public sealed class CitoInvariant : IStandInvariant
{
    public const int Min = 3;
    public string Code => "CITO";
    public string Title => "Відкриті CITO";

    public Task<bool> AppliesAsync(StandRunContext c) => Task.FromResult(c.IsHokl || c.LocalNow.Hour is >= 8 and < 19);

    private static Task<int> CountAsync(StandRunContext c) =>
        c.Db.Orders.AsNoTracking().CountAsync(o => o.IsUrgentCito && o.PathologyKind == null && o.LabDepartment == null && o.ReleasedAt == null
                                                   && StandInvariants.OpenStatuses.Contains(o.Status) && o.OrderDatetime >= c.Now.AddHours(-3) && o.OrderDatetime <= c.Now);

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var n = await CountAsync(c);
        return new StandCheck(n >= Min, n.ToString(), $"≥ {Min}");
    }

    public async Task<int> RepairAsync(StandRunContext c)
    {
        var added = 0;
        for (var round = 0; round < 3; round++)
        {
            var open = await CountAsync(c);
            if (open >= Min) break;
            var seed = StandOptions.Seed(c.Tenant.TenantId, c.TodayLocal, "cito" + c.Now.ToString("HHmm") + round);
            if (c.IsHokl)
            {
                var gen = new HoklHistoryGenerator(c.Db, 1, 1, seed, c.Now);
                added += await gen.AddLiveAsync(0, Min - open + 2, 60);
                await StandRobot.ActAsync(c.Db, c.Get<ICurrentEmployee>());
            }
            else added += await c.Get<CommercialDayGenerator>().AddCitoAsync(Min - open, c.Now, seed, c.RobotId);
        }
        c.OrdersAdded += added;
        return added;
    }
}

/// <summary>Непідтверджені дзвінком критичні значення: 1–5 за 72 год (є що показати на екрані паніки, але не «зламана лабораторія»).</summary>
public sealed class CritInvariant : IStandInvariant
{
    public string Code => "CRIT";
    public string Title => "Критичні значення без дзвінка";

    public Task<bool> AppliesAsync(StandRunContext c) => Task.FromResult(c.IsHokl);

    private static Task<int> CountAsync(StandRunContext c)
    {
        var since = c.Now.AddHours(-72);
        return c.Db.Results.AsNoTracking().CountAsync(r => (r.Flag == ResultFlags.CritHigh || r.Flag == ResultFlags.CritLow) && r.EnteredAt >= since && r.EnteredAt <= c.Now
                                                           && !c.Db.PanicCalls.Any(p => p.ResultId == r.Id));
    }

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var n = await CountAsync(c);
        return new StandCheck(n is >= 1 and <= HoklLiveRepair.UncalledCriticalKept, n.ToString(), $"1…{HoklLiveRepair.UncalledCriticalKept}");
    }

    public async Task<int> RepairAsync(StandRunContext c)
    {
        var n = await CountAsync(c);
        if (n > HoklLiveRepair.UncalledCriticalKept) return await c.Get<HoklLiveRepair>().CapUncalledCriticalAsync(c.Now);
        if (n == 0)
        {
            await c.Get<StandConsoleService>().AnalyzerResultAsync(true);
            await StandRobot.ActAsync(c.Db, c.Get<ICurrentEmployee>());
            c.OrdersAdded++;
            return 1;
        }
        return 0;
    }
}

// ------------------------------------------------------------------ каса

/// <summary>Каса комерційної КДЛ: зміни минулих діб закриті з Z-звітом; у робочі години (08–19) відкрита сьогоднішня зміна.</summary>
public sealed class CashInvariant : IStandInvariant
{
    public string Code => "CASH";
    public string Title => "Касові зміни";

    /// <summary>Основна каса: перша активна з фіскалізацією, інакше перша активна.</summary>
    public static Task<LabCashRegister?> DeskAsync(LisDbContext db) =>
        db.CashRegisters.AsNoTracking().Where(r => r.IsActive && r.RecordState != RecordStates.Deleted).OrderBy(r => r.FiscalMode == FiscalModes.None).ThenBy(r => r.Code).FirstOrDefaultAsync();

    public async Task<bool> AppliesAsync(StandRunContext c) => !c.IsHokl && await DeskAsync(c.Db) != null;

    private static bool WorkingHours(StandRunContext c) => c.LocalNow.Hour is >= 8 and < 19;

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var start = c.ToUtc(c.TodayLocal);
        var stale = await c.Db.CashShifts.AsNoTracking().CountAsync(s => s.Status == CashShiftStatuses.Open && s.OpenedAt < start);
        var today = await c.Db.CashShifts.AsNoTracking().AnyAsync(s => s.Status == CashShiftStatuses.Open && s.OpenedAt >= start);
        var ok = stale == 0 && (!WorkingHours(c) || today);
        return new StandCheck(ok, $"відкритих з минулих діб {stale}; сьогоднішня відкрита: {StandInvariants.Yes(today)}",
            WorkingHours(c) ? "0; так" : "0 (сьогоднішня зміна — з 08:00)");
    }

    public async Task<int> RepairAsync(StandRunContext c)
    {
        var start = c.ToUtc(c.TodayLocal);
        var stale = await c.Db.CashShifts.AsNoTracking().Where(s => s.Status == CashShiftStatuses.Open && s.OpenedAt < start).Select(s => new { s.Id, s.OpenedAt }).ToListAsync();
        var n = 0;
        foreach (var s in stale) { await CloseAsync(c, s.Id, s.OpenedAt.ToLab(c.Zone).Date); n++; }
        if (WorkingHours(c) && !await c.Db.CashShifts.AsNoTracking().AnyAsync(s => s.Status == CashShiftStatuses.Open && s.OpenedAt >= start) && await DeskAsync(c.Db) is { } desk)
        {
            await OpenAsync(c, desk.Id);
            n++;
        }
        return n;
    }

    /// <summary>Відкрити зміну каси сервісом каси (ПРРО відкриває свою зміну); повертає ідентифікатор.</summary>
    public static async Task<string> OpenAsync(StandRunContext c, string registerId)
    {
        await c.Get<FinanceCashService>().OpenShiftAsync(registerId, new OpenShiftRequest { OpeningCash = 500, Note = "Робот стенду" });
        return await c.Db.CashShifts.AsNoTracking().Where(s => s.RegisterId == registerId && s.Status == CashShiftStatuses.Open).OrderByDescending(s => s.OpenedAt).Select(s => s.Id).FirstAsync();
    }

    /// <summary>
    /// Закрити зміну доби dayLocal: чеки ручної фіскалізації отримують номери, Z-звіт — сервісом каси (зовнішній ПРРО закриває свою зміну),
    /// готівка за підрахунком дорівнює очікуваній. Відкриття й закриття ставляться на 07:45 і 19:05 тієї доби (не пізніше за поточний момент).
    /// </summary>
    public static async Task CloseAsync(StandRunContext c, string shiftId, DateTime dayLocal)
    {
        var cash = c.Get<FinanceCashService>();
        var fn = 0;
        foreach (var r in await c.Db.FiscalReceipts.AsNoTracking().Where(r => r.ShiftId == shiftId && r.Status == FiscalReceiptStatuses.Pending).OrderBy(r => r.CreatedOn).Select(r => r.Id).ToListAsync())
            await cash.ConfirmReceiptAsync(r, new FiscalConfirmRequest { FiscalNumber = $"{dayLocal:yyMMdd}{++fn:0000}" });
        c.Db.ChangeTracker.Clear();
        var shift = await c.Db.CashShifts.AsNoTracking().FirstAsync(s => s.Id == shiftId);
        var pays = await c.Db.Payments.AsNoTracking().Where(p => p.ShiftId == shiftId).Select(p => new { p.Amount, p.Method }).ToListAsync();
        var expected = shift.OpeningCash + pays.Where(p => p.Method == "CASH" && p.Amount > 0).Sum(p => p.Amount) + pays.Where(p => p.Amount < 0).Sum(p => p.Amount);
        await cash.CloseShiftAsync(shiftId, new CloseShiftRequest { ActualCash = Math.Max(0, expected), Force = true, Note = "Зміну закрито наприкінці доби (Робот стенду)" });
        c.Db.ChangeTracker.Clear();
        var s = await c.Db.CashShifts.FirstAsync(x => x.Id == shiftId);
        var opened = c.ToUtc(dayLocal.Date.AddHours(7).AddMinutes(45));
        var closed = c.ToUtc(dayLocal.Date.AddHours(19).AddMinutes(5));
        if (closed > c.Now) closed = c.Now;
        if (s.OpenedAt > opened && opened < closed) s.OpenedAt = opened;
        s.ClosedAt = closed;
        if (s.ZReportJson != null && System.Text.Json.Nodes.JsonNode.Parse(s.ZReportJson) is System.Text.Json.Nodes.JsonObject z)
        {
            z["closedAt"] = closed; z["openedAt"] = s.OpenedAt;
            s.ZReportJson = z.ToJsonString();
        }
        await c.Db.SaveChangesAsync();
        c.Db.ChangeTracker.Clear();
    }
}

// ------------------------------------------------------------------ якість і склад

/// <summary>
/// Лоти ВКЯ емуляторів приладів є в довіднику організації (інакше ЛІС відкидає ранкову ВКЯ: «Лот ВКЯ … не знайдено»).
/// Вбудовані лоти емулятора (StandQcLots) реєструються лише на приладі, який обслуговує емулятор (приєднаний до коннектора за адресою
/// 127.0.0.1 — так його налаштовують tools/deploy/device-emulator/stand-setup*.sh), і лише якщо на ньому немає власного чинного лоту
/// з цілями: емулятор із --qc-lots lis надсилає ті лоти, які є в ЛІС. Якщо емулятор не обслуговує жоден прилад типу — лоти отримує
/// один прилад типу, і лише коли жоден прилад цього типу не має чинного лоту. Порожні (без точок) лоти, створені цим інваріантом
/// (автор — «Робот стенду») на приладі, де вони зайві, деактивуються (не видаляються) із записом в аудит.
/// </summary>
public sealed class QcLotsInvariant : IStandInvariant
{
    public string Code => "QC-LOTS";
    public string Title => "Лоти ВКЯ емуляторів приладів";

    private sealed record Need(LabAnalyzer Analyzer, StandQcLot Lot, LabQcMaterial? Existing, List<QcTargetRequest> Targets);
    private sealed record Plan(List<Need> Needs, List<(LabQcMaterial Material, string AnalyzerCode)> Redundant);

    private static readonly string[] LoopbackHosts = { "127.0.0.1", "localhost", "::1", "[::1]" };

    /// <summary>Прилад обслуговує емулятор стенду: приєднаний до коннектора, TCP на петльовій адресі (stand-setup*.sh, analyzer_req.py).</summary>
    public static bool ServedByEmulator(LabAnalyzer a) =>
        a.ConnectorId != null && string.Equals(a.ConnectionMode, "TCP", StringComparison.OrdinalIgnoreCase) && a.TcpHost != null
        && LoopbackHosts.Contains(a.TcpHost.Trim(), StringComparer.OrdinalIgnoreCase);

    private static bool IsBuiltIn(LabQcMaterial m, string typeCode) => StandQcLots.All.Any(l => l.TypeCode == typeCode && l.Lot == m.LotNumber);

    /// <summary>Чинний лот: активний, не прострочений, з цілями.</summary>
    private static bool Usable(LabQcMaterial m, DateTime today) => m.IsActive && m.ExpiryDate >= today && m.Targets.Count > 0;

    private static async Task<Plan> PlanAsync(StandRunContext c)
    {
        var types = StandQcLots.TypeCodes.ToList();
        var analyzers = await c.Db.Analyzers.AsNoTracking().Include(a => a.AnalyzerType).Include(a => a.ParameterMap)
            .Where(a => a.IsActive && a.RecordState != RecordStates.Deleted && a.AnalyzerType != null && types.Contains(a.AnalyzerType.Code)).ToListAsync();
        var ids = analyzers.Select(a => a.Id).ToList();
        var materials = (await c.Db.QcMaterials.AsNoTracking().Include(m => m.Targets)
                .Where(m => ids.Contains(m.AnalyzerId) && m.RecordState != RecordStates.Deleted).ToListAsync())
            .OrderBy(m => m.CreatedOn).ThenBy(m => m.Id).ToLookup(m => m.AnalyzerId);
        var materialIds = materials.SelectMany(g => g).Select(m => m.Id).ToList();
        var withHistory = (await c.Db.QcResults.AsNoTracking().Where(r => materialIds.Contains(r.QcMaterialId)).Select(r => r.QcMaterialId).Distinct().ToListAsync()).ToHashSet();
        var tests = await c.Db.Tests.AsNoTracking().Where(t => t.IsActive).Select(t => t.Code).ToListAsync();
        var testSet = tests.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var layers = await c.Db.ReferenceLayers.AsNoTracking().Where(l => l.IsActive && l.AnalyzerCode != null).Select(l => new { l.AnalyzerCode, l.TestCode }).ToListAsync();
        var today = c.Now.Date;
        var horizon = today.AddDays(14);

        // прилади, на яких ведуться вбудовані лоти емулятора
        var hosts = new HashSet<string>();
        foreach (var type in analyzers.GroupBy(a => a.AnalyzerType!.Code))
        {
            var served = type.Where(ServedByEmulator).ToList();
            if (served.Count > 0) { hosts.UnionWith(served.Select(a => a.Id)); continue; }
            // емулятор тип не обслуговує: вбудовані лоти веде один прилад — той, де вони вже чинні, або (коли жоден прилад типу
            // не має чинного лоту) перший, переважно з уже наявними вбудованими лотами
            var ordered = type.OrderBy(a => a.Code, StringComparer.Ordinal).ToList();
            var current = ordered.FirstOrDefault(a => materials[a.Id].Any(m => IsBuiltIn(m, type.Key) && Usable(m, today)));
            if (current != null) { hosts.Add(current.Id); continue; }
            if (ordered.Any(a => materials[a.Id].Any(m => Usable(m, today)))) continue;
            hosts.Add((ordered.FirstOrDefault(a => materials[a.Id].Any(m => IsBuiltIn(m, type.Key))) ?? ordered[0]).Id);
        }

        var needs = new List<Need>();
        var redundant = new List<(LabQcMaterial, string)>();
        foreach (var a in analyzers.OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            var typeCode = a.AnalyzerType!.Code;
            var mats = materials[a.Id].ToList();
            // власний чинний лот лабораторії (не вбудований) — емулятор надсилає його, вбудовані не потрібні
            var ownUsable = mats.Where(m => !IsBuiltIn(m, typeCode) && Usable(m, today)).ToList();

            var hostsBuiltIns = hosts.Contains(a.Id) && ownUsable.Count == 0;
            // основний екземпляр кожного вбудованого лоту на приладі: з історією, далі активний, далі найстаріший
            var chosen = mats.Where(m => IsBuiltIn(m, typeCode)).GroupBy(m => m.LotNumber)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(m => withHistory.Contains(m.Id)).ThenByDescending(m => m.IsActive).First());

            // зайві порожні лоти робота: прилад не веде вбудовані лоти (є власний чинний лот або прилад не обслуговує емулятор)
            // чи це повтор того самого лоту на приладі
            foreach (var m in mats.Where(m => m.IsActive && m.CreatedBy == c.RobotId && IsBuiltIn(m, typeCode) && !withHistory.Contains(m.Id)))
                if (!hostsBuiltIns || chosen[m.LotNumber].Id != m.Id) redundant.Add((m, a.Code));

            if (!hostsBuiltIns) continue;
            foreach (var lot in StandQcLots.All.Where(l => l.TypeCode == typeCode))
            {
                var targets = new List<QcTargetRequest>();
                foreach (var (channel, t) in lot.Targets)
                {
                    var code = a.ParameterMap.FirstOrDefault(m => m.AnalyzerCode.Equals(channel, StringComparison.OrdinalIgnoreCase))?.TestCode
                               ?? layers.FirstOrDefault(l => string.Equals(l.AnalyzerCode, channel, StringComparison.OrdinalIgnoreCase))?.TestCode
                               ?? (testSet.Contains(channel) ? tests.First(x => x.Equals(channel, StringComparison.OrdinalIgnoreCase)) : null)
                               ?? (StandQcLots.Aliases.TryGetValue(channel, out var alias) && testSet.Contains(alias) ? alias : null);
                    // одна ціль на код тесту (два канали можуть вести до одного тесту)
                    if (code != null && !targets.Any(x => x.TestCode.Equals(code, StringComparison.OrdinalIgnoreCase)))
                        targets.Add(new QcTargetRequest { TestCode = code, TargetMean = t.Mean, TargetSd = t.Sd });
                }
                if (targets.Count == 0) continue;
                var existing = chosen.GetValueOrDefault(lot.Lot);
                var ok = existing != null && existing.IsActive && existing.ExpiryDate >= horizon
                         && targets.All(t => existing.Targets.Any(x => x.TestCode.Equals(t.TestCode, StringComparison.OrdinalIgnoreCase)));
                if (!ok) needs.Add(new Need(a, lot, existing, targets));
            }
        }
        return new Plan(needs, redundant);
    }

    public async Task<bool> AppliesAsync(StandRunContext c)
    {
        var types = StandQcLots.TypeCodes.ToList();
        return await c.Db.Analyzers.AsNoTracking().AnyAsync(a => a.IsActive && a.AnalyzerType != null && types.Contains(a.AnalyzerType.Code));
    }

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var p = await PlanAsync(c);
        var parts = new List<string>();
        if (p.Needs.Count > 0) parts.Add($"відсутні {p.Needs.Count}: " + string.Join(", ", p.Needs.Select(n => $"{n.Lot.Lot} ({n.Analyzer.Code})")));
        if (p.Redundant.Count > 0) parts.Add($"зайві {p.Redundant.Count}: " + string.Join(", ", p.Redundant.Select(r => $"{r.Material.LotNumber} ({r.AnalyzerCode})")));
        var ok = parts.Count == 0;
        return new StandCheck(ok, ok ? "0" : string.Join("; ", parts), "0 відсутніх, прострочених або зайвих лотів");
    }

    public async Task<int> RepairAsync(StandRunContext c)
    {
        var qc = c.Get<QcService>();
        var plan = await PlanAsync(c);
        var n = 0;
        foreach (var need in plan.Needs)
        {
            var req = new QcMaterialRequest
            {
                AnalyzerId = need.Analyzer.Id, Name = $"Контроль {need.Analyzer.AnalyzerType!.Name} {LevelName(need.Lot.Level)}", Level = need.Lot.Level,
                LotNumber = need.Lot.Lot, Manufacturer = need.Lot.Manufacturer, ExpiryDate = c.Now.Date.AddMonths(12), OpenedAt = need.Existing?.OpenedAt ?? c.Now.Date,
                OpenStabilityDays = need.Existing?.OpenStabilityDays ?? 30, IsActive = true, Targets = need.Targets
            };
            if (need.Existing == null) await qc.CreateMaterialAsync(req); else await qc.UpdateMaterialAsync(need.Existing.Id, req);
            n++;
        }
        if (plan.Redundant.Count > 0)
        {
            var audit = c.Get<IAuditService>();
            var ids = plan.Redundant.Select(r => r.Material.Id).ToList();
            foreach (var m in await c.Db.QcMaterials.Where(m => ids.Contains(m.Id) && m.IsActive).ToListAsync())
            {
                m.IsActive = false;
                audit.Log("DEACTIVATE", "lab_qc_material", m.Id, new { m.LotNumber, m.AnalyzerId, isActive = true }, new { isActive = false },
                    "Робот стенду: зайвий порожній лот емулятора (на приладі є інший чинний лот з історією або прилад не обслуговує емулятор)");
                n++;
            }
            await c.Db.SaveChangesAsync();
        }
        return n;
    }

    private static string LevelName(string level) => level switch { "LEVEL_1_LOW" => "рівень 1", "LEVEL_3_HIGH" => "рівень 3", _ => "рівень 2" };
}

/// <summary>Ранкова ВКЯ: після 08:00 кожен прилад, що веде ВКЯ (результати за тиждень), має контроль за сьогодні. Надсилають емулятори приладів.</summary>
public sealed class QcMorningInvariant : IStandInvariant
{
    public string Code => "QC-MORNING";
    public string Title => "Ранкова ВКЯ на приладах";
    public bool Repairable(StandRunContext c) => false;

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        if (c.LocalNow.Hour < 8) return new StandCheck(true, "—", "перевіряється після 08:00");
        var start = c.ToUtc(c.TodayLocal);
        var week = c.Now.AddDays(-7);
        var active = await c.Db.QcResults.AsNoTracking().Where(r => r.RunAt >= week).Select(r => r.AnalyzerId).Distinct().ToListAsync();
        var today = await c.Db.QcResults.AsNoTracking().Where(r => r.RunAt >= start).Select(r => r.AnalyzerId).Distinct().ToListAsync();
        var missing = active.Except(today).ToList();
        var codes = missing.Count == 0 ? new List<string>() : await c.Db.Analyzers.AsNoTracking().Where(a => missing.Contains(a.Id)).Select(a => a.Code).ToListAsync();
        return new StandCheck(missing.Count == 0, missing.Count == 0 ? $"{today.Count} прил." : "без ВКЯ: " + string.Join(", ", codes), "ВКЯ сьогодні на кожному приладі з ВКЯ за тиждень",
            "надсилають емулятори приладів (ПР-10)");
    }
}

/// <summary>Лоти реагентів: ≥ 1 спливає за 3–14 діб, жодного простроченого активного, ≥ 1 свіжий (понад 6 міс.).</summary>
public sealed class LotExpInvariant : IStandInvariant
{
    public string Code => "LOT-EXP";
    public string Title => "Строки придатності лотів реагентів";

    public async Task<bool> AppliesAsync(StandRunContext c) => await c.Db.ReagentLots.AsNoTracking().AnyAsync(l => l.RecordState != RecordStates.Deleted);

    private static async Task<(int Expired, int Expiring, int Fresh)> CountAsync(StandRunContext c)
    {
        var today = c.Now.Date;
        var lots = c.Db.ReagentLots.AsNoTracking().Where(l => l.IsActive && l.RecordState != RecordStates.Deleted);
        return (await lots.CountAsync(l => l.ExpiryDate < today), await lots.CountAsync(l => l.ExpiryDate >= today.AddDays(3) && l.ExpiryDate <= today.AddDays(14)),
            await lots.CountAsync(l => l.ExpiryDate > today.AddMonths(6)));
    }

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var (expired, expiring, fresh) = await CountAsync(c);
        return new StandCheck(expired == 0 && expiring >= 1 && fresh >= 1, $"прострочених {expired}, спливають {expiring}, свіжих {fresh}", "0, ≥ 1, ≥ 1");
    }

    public async Task<int> RepairAsync(StandRunContext c)
    {
        var svc = c.Get<ReagentService>();
        var today = c.Now.Date;
        var n = 0;
        // прострочені — знято з приладу (лот неактивний, історія витрат лишається)
        foreach (var l in await c.Db.ReagentLots.AsNoTracking().Where(l => l.IsActive && l.RecordState != RecordStates.Deleted && l.ExpiryDate < today).ToListAsync())
        {
            await svc.UpdateAsync(l.Id, Req(l, l.LotNumber, l.ExpiryDate, l.TestsRemaining, active: false));
            n++;
        }
        var (_, expiring, fresh) = await CountAsync(c);
        var template = await c.Db.ReagentLots.AsNoTracking().Where(l => l.RecordState != RecordStates.Deleted && l.AnalyzerId != null).OrderBy(l => l.ReagentName).ThenByDescending(l => l.ExpiryDate).FirstOrDefaultAsync();
        if (template == null) return n;
        if (expiring == 0)
        {
            var lot = $"{Prefix(template.LotNumber)}-{today:yyMMdd}E";
            if (!await c.Db.ReagentLots.AsNoTracking().AnyAsync(l => l.LotNumber == lot))
            {
                await svc.CreateAsync(Req(template, lot, today.AddDays(9), Math.Max(template.MinimumTests * 2, template.TestsInitial / 4), active: true));
                n++;
            }
        }
        if (fresh == 0)
        {
            var lot = $"{Prefix(template.LotNumber)}-{today:yyMMdd}N";
            if (!await c.Db.ReagentLots.AsNoTracking().AnyAsync(l => l.LotNumber == lot))
            {
                await svc.CreateAsync(Req(template, lot, today.AddMonths(12), template.TestsInitial, active: true, opened: false));
                n++;
            }
        }
        return n;
    }

    private static string Prefix(string lot) { var i = lot.IndexOf('-'); return i > 0 ? lot[..i] : lot.Length > 8 ? lot[..8] : lot; }

    private static ReagentLotRequest Req(LabReagentLot t, string lot, DateTime expiry, int remaining, bool active, bool opened = true) => new()
    {
        AnalyzerId = t.AnalyzerId, TestCode = t.TestCode, ReagentName = t.ReagentName, ReagentItemId = t.ReagentItemId, LotNumber = lot, Manufacturer = t.Manufacturer,
        TestsInitial = Math.Max(t.TestsInitial, remaining), TestsRemaining = remaining, MinimumTests = t.MinimumTests, ExpiryDate = expiry,
        OpenedAt = opened ? t.OpenedAt : null, OnboardStabilityDays = t.OnboardStabilityDays, IsActive = active, UnitsPerTest = t.UnitsPerTest
    };
}

/// <summary>Склад: ≥ 1 позиція нижче мінімуму і ≥ 1 відкрита заявка на закупівлю; списання за виконаними тестами вчорашньої доби.</summary>
public sealed class StockLowInvariant : IStandInvariant
{
    public string Code => "STOCK-LOW";
    public string Title => "Залишки складу й заявки на закупівлю";

    public async Task<bool> AppliesAsync(StandRunContext c) => await c.Db.StockLevels.AsNoTracking().AnyAsync(l => l.MinQty > 0);

    private static async Task<(int Low, int Requests)> CountAsync(StandRunContext c) =>
        ((await c.Get<StockService>().AlertsInternalAsync()).Count, await c.Db.PurchaseRequests.AsNoTracking().CountAsync(r => r.Status == "DRAFT" || r.Status == "SENT"));

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var (low, req) = await CountAsync(c);
        return new StandCheck(low >= 1 && req >= 1, $"нижче мінімуму {low}, заявок {req}", "≥ 1, ≥ 1");
    }

    public async Task<int> RepairAsync(StandRunContext c)
    {
        var stock = c.Get<StockService>();
        await stock.AutoConsumeAsync(new StockAutoConsumeRequest { From = c.ToUtc(c.TodayLocal.AddDays(-1)), To = c.ToUtc(c.TodayLocal) });
        await stock.RefreshPurchaseDraftsAsync();
        return 1;
    }
}

// ------------------------------------------------------------------ екрани дня

/// <summary>Електронна черга: після 07:30 є сьогоднішні талони в кількох станах.</summary>
public sealed class QueueInvariant : IStandInvariant
{
    public string Code => "QUEUE";
    public string Title => "Талони електронної черги сьогодні";
    public bool Repairable(StandRunContext c) => c.IsHokl;

    public async Task<bool> AppliesAsync(StandRunContext c) => await c.Db.Settings.AsNoTracking().AnyAsync(s => s.ModuleQueue);

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        if (c.LocalNow.TimeOfDay < new TimeSpan(7, 30, 0)) return new StandCheck(true, "—", "перевіряється після 07:30");
        var day = ElectronicQueueService.Day(c.Now, c.Zone);
        var statuses = await c.Db.QueueTickets.AsNoTracking().Where(t => t.QueueDay == day).GroupBy(t => t.Status).Select(g => new { g.Key, N = g.Count() }).ToListAsync();
        var total = statuses.Sum(s => s.N);
        return new StandCheck(total > 0 && statuses.Count >= 3, $"талонів {total}, станів {statuses.Count}", "≥ 1 талон, ≥ 3 стани", c.IsHokl ? null : "щоденна черга КДЛ — ПР-2");
    }

    public async Task<int> RepairAsync(StandRunContext c)
    {
        await c.Get<HoklScreensSeeder>().PrepareDayAsync();
        await StandRobot.ActAsync(c.Db, c.Get<ICurrentEmployee>());
        return 1;
    }
}

/// <summary>Журнал відділення: після 07:30 є записи за сьогодні.</summary>
public sealed class JournalInvariant : IStandInvariant
{
    public string Code => "JOURNAL";
    public string Title => "Журнал відділення сьогодні";
    public bool Repairable(StandRunContext c) => c.IsHokl;

    public async Task<bool> AppliesAsync(StandRunContext c) => await c.Db.JournalEntries.AsNoTracking().AnyAsync();

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        if (c.LocalNow.TimeOfDay < new TimeSpan(7, 30, 0)) return new StandCheck(true, "—", "перевіряється після 07:30");
        var start = c.ToUtc(c.TodayLocal);
        var n = await c.Db.JournalEntries.AsNoTracking().CountAsync(e => e.RegisteredAt >= start);
        return new StandCheck(n > 0, n.ToString(), "≥ 1");
    }

    public async Task<int> RepairAsync(StandRunContext c)
    {
        await c.Get<HoklScreensSeeder>().PrepareDayAsync();
        await StandRobot.ActAsync(c.Db, c.Get<ICurrentEmployee>());
        return 1;
    }
}

/// <summary>Логістика: ≥ 1 транспортний контейнер у дорозі (опломбований або в дорозі).</summary>
public sealed class ContainerInvariant : IStandInvariant
{
    public string Code => "COURIER";
    public string Title => "Контейнери в дорозі";
    public bool Repairable(StandRunContext c) => false;

    public async Task<bool> AppliesAsync(StandRunContext c) => await c.Db.TransportContainers.AsNoTracking().AnyAsync();

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var n = await c.Db.TransportContainers.AsNoTracking().CountAsync(x => x.Status == ContainerStatuses.Sealed || x.Status == ContainerStatuses.InTransit);
        return new StandCheck(n >= 1, n.ToString(), "≥ 1", "маршрути дня веде робот пульту (ПР-8)");
    }
}

/// <summary>Гарантійні листи: ≥ 1 запит від сьогодні (рішення прийде від пісочниці страхової).</summary>
public sealed class PreauthInvariant : IStandInvariant
{
    public string Code => "PREAUTH";
    public string Title => "Запити гарантійних листів сьогодні";
    public bool Repairable(StandRunContext c) => false;

    public async Task<bool> AppliesAsync(StandRunContext c) => c.LocalNow.Hour >= 9 && await c.Db.Preauths.AsNoTracking().AnyAsync();

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var start = c.ToUtc(c.TodayLocal);
        var n = await c.Db.Preauths.AsNoTracking().CountAsync(p => p.RequestedAt >= start);
        return new StandCheck(n >= 1, n.ToString(), "≥ 1", "потік реєстрації — диригент дня (ПР-8)");
    }
}

/// <summary>Зовнішні лабораторії: ≥ 1 відправка в дорозі.</summary>
public sealed class SendOutInvariant : IStandInvariant
{
    public string Code => "SENDOUT";
    public string Title => "Відправки в зовнішні лабораторії";
    public bool Repairable(StandRunContext c) => false;

    public async Task<bool> AppliesAsync(StandRunContext c) => await c.Db.SendOuts.AsNoTracking().AnyAsync();

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var n = await c.Db.SendOuts.AsNoTracking().CountAsync(s => s.Status == SendOutStatuses.Dispatched);
        return new StandCheck(n >= 1, n.ToString(), "≥ 1 у дорозі", "обмін з лабораторією-партнером — ПР-12");
    }
}

/// <summary>ЄСОЗ: сьогодні є оброблені задачі черги ehe_outbox.</summary>
public sealed class EheInvariant : IStandInvariant
{
    public string Code => "EHE";
    public string Title => "Обмін з ЄСОЗ сьогодні";
    public bool Repairable(StandRunContext c) => false;

    public async Task<bool> AppliesAsync(StandRunContext c) => c.LocalNow.Hour >= 9 && await c.Db.EhealthOutbox.AsNoTracking().AnyAsync();

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var start = c.ToUtc(c.TodayLocal);
        var done = await c.Db.EhealthOutbox.AsNoTracking().CountAsync(o => o.Status == "DONE" && o.DoneAt >= start);
        return new StandCheck(done >= 1, done.ToString(), "≥ 1 DONE", "відпрацьовує пісочниця ЄСОЗ (ПР-5)");
    }
}

/// <summary>Вхідні направлення МІС: після 08:00 ≥ 5 за сьогодні.</summary>
public sealed class MisInInvariant : IStandInvariant
{
    public string Code => "MIS-IN";
    public string Title => "Направлення з МІС сьогодні";
    public bool Repairable(StandRunContext c) => false;

    public async Task<bool> AppliesAsync(StandRunContext c) => c.LocalNow.Hour >= 8 && await c.Db.Orders.AsNoTracking().AnyAsync(o => o.MisReferralId != null);

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var start = c.ToUtc(c.TodayLocal);
        var n = await c.Db.Orders.AsNoTracking().CountAsync(o => o.MisReferralId != null && o.OrderDatetime >= start);
        return new StandCheck(n >= 5, n.ToString(), "≥ 5", "надсилає диригент пісочниці МІС (ПР-4, ПР-8)");
    }
}

/// <summary>Графік чергувань на 14 діб уперед.</summary>
public sealed class DutyInvariant : IStandInvariant
{
    public string Code => "DUTY";
    public string Title => "Графік чергувань на 14 діб";
    public bool Repairable(StandRunContext c) => c.IsHokl;

    public async Task<bool> AppliesAsync(StandRunContext c) => await c.Db.DutyShifts.AsNoTracking().AnyAsync();

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var last = await c.Db.DutyShifts.AsNoTracking().MaxAsync(s => (DateTime?)s.StartsAt);
        var want = c.ToUtc(c.TodayLocal.AddDays(13));
        return new StandCheck(last >= want, last == null ? "—" : last.Value.ToLab(c.Zone).ToString("dd.MM.yyyy"), $"≥ {c.TodayLocal.AddDays(13):dd.MM.yyyy}");
    }

    public async Task<int> RepairAsync(StandRunContext c)
    {
        var n = await c.Get<HoklDutySeeder>().SeedAsync();
        await StandRobot.ActAsync(c.Db, c.Get<ICurrentEmployee>());
        return n;
    }
}

/// <summary>Добові агрегати показників: є рядок за вчора; доби, змінені прокруткою, перебудовано.</summary>
public sealed class KpiInvariant : IStandInvariant
{
    public string Code => "KPI";
    public string Title => "Добові агрегати показників";

    public async Task<StandCheck> CheckAsync(StandRunContext c)
    {
        var yesterday = c.TodayLocal.AddDays(-1);
        var has = await c.Db.KpiDaily.AsNoTracking().AnyAsync(k => k.Day == yesterday);
        var dirty = c.KpiDirtyFrom;
        return new StandCheck(has && dirty == null, $"за вчора: {StandInvariants.Yes(has)}" + (dirty == null ? "" : $"; змінено з {dirty:dd.MM}"), "так; перебудовано");
    }

    public async Task<int> RepairAsync(StandRunContext c)
    {
        var from = c.KpiDirtyFrom is { } d && d < c.TodayLocal.AddDays(-1) ? d : c.TodayLocal.AddDays(-1);
        var n = await new KpiDailyService(c.Db).RebuildAsync(from, c.TodayLocal);
        c.KpiDirtyFrom = null;
        return n;
    }
}
