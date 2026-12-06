// =============================================================================
// Демо-доба електронної черги стенду (ПР-2): довідник послуг і кабінетів організації та талони сьогоднішньої доби за профілем дня.
// План доби детермінований (зерно — організація й дата, ідентифікатори — DeterministicGuid): з 07:30 до «зараз» — обслуговані,
// кілька «не з'явився», поточні «обслуговується», «викликано» й «очікує» (з пріоритетами), записи на час із кодом підтвердження
// на кіоску (на пізніші години — «записаний»). Обслуговані талони забору крові прив'язуються до сьогоднішніх замовлень.
// Повторний виклик безпечний: додає талони, що настали з минулого виклику, і доводить до кінцевого стану лише талони робота,
// яких ніхто не торкався (modified_on порожній); талони, з якими працював користувач, не змінюються.
// Викликається: старт ЛІС (DemoCashQueueSeeder — комерційна КДЛ, HoklScreensSeeder.PrepareDayAsync — ХОКЛ), «Підготовка стенду»
// і нічна прокрутка стенду (SeedTodayAsync у контексті організації).
// =============================================================================
using System.Security.Cryptography;
using System.Text;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

/// <summary>Послуга черги (кнопка кіоску). Priority — пріоритет талонів цієї послуги (напр. BENEFIT для пільгової кнопки).</summary>
public sealed record QueueServiceSpec(string Code, string Name, string Kind, int SlaMinutes, int SortOrder, double Share, string? Priority = null);

/// <summary>Кабінет виклику і послуги, які він обслуговує (коди через кому).</summary>
public sealed record QueueRoomSpec(string Code, string Name, string ServiceCodes);

/// <summary>Профіль демо-доби черги організації.</summary>
public sealed class QueueDayProfile
{
    public required string Key { get; init; }
    public required IReadOnlyList<QueueServiceSpec> Services { get; init; }
    public required IReadOnlyList<QueueRoomSpec> Rooms { get; init; }
    /// <summary>Талонів за повну добу (без записів на час).</summary>
    public int TicketsPerDay { get; init; } = 50;
    /// <summary>Записів на час (код підтвердження на кіоску).</summary>
    public int Bookings { get; init; } = 6;
    public TimeSpan Opens { get; init; } = new(7, 30, 0);
    public TimeSpan Closes { get; init; } = new(18, 0, 0);
    /// <summary>Співробітник реєстратури (видача талонів «у реєстратурі»).</summary>
    public string? DeskEmployeeId { get; init; }
    /// <summary>Співробітники кабінетів (хто викликав).</summary>
    public IReadOnlyList<string> StaffEmployeeIds { get; init; } = Array.Empty<string>();
    /// <summary>Частка обслугованих талонів забору крові, прив'язаних до сьогоднішніх замовлень.</summary>
    public double LinkShare { get; init; } = 0.7;
}

/// <summary>Підсумок виклику: доба, створено, доведено до кінця, прив'язано до замовлень, стани всіх талонів доби.</summary>
public sealed record QueueDayReport(string Day, int Created, int Advanced, int Linked, IReadOnlyDictionary<string, int> Statuses);

public static class QueueDayProfiles
{
    /// <summary>Комерційна КДЛ (організація «МедЛінк КДЛ» і нові демо-організації): забір крові, біоматеріал, результати; два кабінети й вікно.</summary>
    public static readonly QueueDayProfile Commercial = new()
    {
        Key = "commercial",
        Services = new QueueServiceSpec[]
        {
            new("BLD", "Забір крові", QueueServiceKinds.Blood, 15, 1, 0.65),
            new("MAT", "Здача біоматеріалу", QueueServiceKinds.Material, 10, 2, 0.15),
            new("RES", "Отримання результатів", QueueServiceKinds.Results, 5, 3, 0.20)
        },
        Rooms = new QueueRoomSpec[]
        {
            new("K1", "Кабінет забору № 1", "BLD"),
            new("K2", "Кабінет забору № 2", "BLD,MAT"),
            new("REG", "Вікно реєстратури", "RES,MAT")
        },
        TicketsPerDay = 45, Bookings = 6,
        DeskEmployeeId = DemoDataSeeder.Registrar, StaffEmployeeIds = new[] { DemoDataSeeder.Nurse, DemoDataSeeder.Registrar }
    };
}

public sealed class QueueDaySeeder
{
    /// <summary>Автор талонів робота стенду (created_by): за ним повторний виклик відрізняє свої талони від виданих користувачами.</summary>
    public static readonly string RobotId = DeterministicGuid.For("stand:queue-robot");

    private readonly LisDbContext _db;
    private readonly INumeratorService _numerators;
    private readonly IConfiguration _config;
    private readonly ILogger<QueueDaySeeder> _log;

    public QueueDaySeeder(LisDbContext db, INumeratorService numerators, IConfiguration config, ILogger<QueueDaySeeder> log)
    { _db = db; _numerators = numerators; _config = config; _log = log; }

    /// <summary>Профіль поточної організації: ХОКЛ — HoklQueueSeeder.Profile, інші — комерційна КДЛ.</summary>
    public QueueDayProfile ProfileForCurrentTenant() =>
        _db.CurrentTenantId == HoklDemoSeeder.TenantIdOf(_config) ? HoklQueueSeeder.Profile : QueueDayProfiles.Commercial;

    /// <summary>Точка входу для нічної прокрутки й підготовки стенду (у контексті організації): доба «зараз» за профілем організації.</summary>
    public Task<QueueDayReport> SeedTodayAsync(DateTime? nowUtc = null) => SeedDayAsync(ProfileForCurrentTenant(), nowUtc ?? DateTime.UtcNow);

    // ------------------------------------------------------------------ довідник

    /// <summary>
    /// Додає відсутні послуги й кабінети профілю; наявні (і змінені адміністратором) не перейменовує. Якщо кабінети в організації вже є,
    /// нових не додає, а послугу, яку не обслуговує жоден кабінет, дописує кабінетам, що обслуговують послугу того самого типу.
    /// </summary>
    public async Task<int> EnsureDirectoryAsync(QueueDayProfile profile)
    {
        var changed = 0;
        var services = await _db.QueueServices.Where(s => s.RecordState != RecordStates.Deleted).ToListAsync();
        foreach (var spec in profile.Services.Where(spec => services.All(s => s.Code != spec.Code)))
        {
            var s = new LabQueueService { Code = spec.Code, Name = spec.Name, Kind = spec.Kind, SlaMinutes = spec.SlaMinutes, SortOrder = spec.SortOrder, IsActive = true };
            _db.QueueServices.Add(s); services.Add(s); changed++;
        }
        var rooms = await _db.QueueRooms.Where(r => r.RecordState != RecordStates.Deleted).ToListAsync();
        if (rooms.Count == 0)
            foreach (var spec in profile.Rooms)
            {
                var r = new LabQueueRoom { Code = spec.Code, Name = spec.Name, ServiceCodes = spec.ServiceCodes, IsActive = true };
                _db.QueueRooms.Add(r); rooms.Add(r); changed++;
            }
        foreach (var s in services.Where(s => s.IsActive && !rooms.Any(r => r.IsActive && Codes(r).Contains(s.Code))))
        {
            var sameKind = services.Where(x => x.Kind == s.Kind && x.Code != s.Code).Select(x => x.Code).ToHashSet();
            foreach (var r in rooms.Where(r => r.IsActive && Codes(r).Any(sameKind.Contains)))
            {
                r.ServiceCodes = string.Join(",", Codes(r).Append(s.Code)); changed++;
            }
        }
        if (changed > 0) await _db.SaveChangesAsync();
        return changed;
    }

    private static List<string> Codes(LabQueueRoom r) => r.ServiceCodes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    // ------------------------------------------------------------------ доба

    private sealed class Planned
    {
        public required string Key { get; init; }
        public required string ServiceCode { get; init; }
        public required string Priority { get; init; }
        public required string Source { get; init; }
        public required DateTime IssuedAt { get; init; }
        public DateTime? AppointmentAt { get; init; }
        public string? CheckInCode { get; init; }
        /// <summary>Від коли талон в очікуванні (видача або підтвердження запису на кіоску).</summary>
        public required DateTime WaitingFrom { get; init; }
        public required DateTime CalledAt { get; init; }
        public required DateTime ServingAt { get; init; }
        public required DateTime DoneAt { get; init; }
        public bool NoShow { get; init; }
        public int Slot { get; init; }
    }

    public async Task<QueueDayReport> SeedDayAsync(QueueDayProfile profile, DateTime nowUtc)
    {
        await EnsureDirectoryAsync(profile);
        var tenantId = _db.CurrentTenantId;
        var zone = LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());
        var localNow = nowUtc.ToLab(zone);
        var date = localNow.Date;
        var day = ElectronicQueueService.Day(nowUtc, zone);
        DateTime Utc(DateTime local)
        {
            local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
            if (zone.IsInvalidTime(local)) local = local.AddHours(1);
            return TimeZoneInfo.ConvertTimeToUtc(local, zone);
        }

        var services = await _db.QueueServices.AsNoTracking().Where(s => s.IsActive && s.RecordState != RecordStates.Deleted).ToListAsync();
        var rooms = await _db.QueueRooms.AsNoTracking().Where(r => r.IsActive && r.RecordState != RecordStates.Deleted).OrderBy(r => r.Code).ToListAsync();
        if (services.Count == 0) return new QueueDayReport(day, 0, 0, 0, new Dictionary<string, int>());
        var plan = BuildPlan(profile, tenantId, date, Utc, services);
        var planIds = plan.Select(p => Id(tenantId, day, p.Key)).ToHashSet();

        // хвіст «зараз»: якщо в робочий час серед талонів доби немає того, хто обслуговується, викликаний і чекає — додаються свіжі (раз на пів години)
        if (localNow.TimeOfDay >= profile.Opens && localNow.TimeOfDay < profile.Closes)
        {
            var dayRows = await _db.QueueTickets.AsNoTracking().Where(t => t.QueueDay == day)
                .Select(t => new { t.Id, t.Status, t.CreatedBy, t.ModifiedOn, t.IssuedAt }).ToListAsync();
            var rowById = dayRows.ToDictionary(r => r.Id);
            bool Untouched(string createdBy, DateTime? modifiedOn) => createdBy == RobotId && modifiedOn == null;
            var all = dayRows.Where(r => !planIds.Contains(r.Id))
                .Select(r => Untouched(r.CreatedBy, r.ModifiedOn) && r.IssuedAt < nowUtc.AddMinutes(-40) && r.Status is QueueTicketStatuses.Waiting or QueueTicketStatuses.Called or QueueTicketStatuses.Serving
                    ? QueueTicketStatuses.Done : r.Status)
                .Concat(plan.Where(p => p.IssuedAt <= nowUtc).Select(p =>
                    rowById.TryGetValue(Id(tenantId, day, p.Key), out var r) && (!Untouched(r.CreatedBy, r.ModifiedOn) || State(p, nowUtc) is not (QueueTicketStatuses.Done or QueueTicketStatuses.NoShow))
                        ? r.Status : State(p, nowUtc)))
                .ToList();
            var slot = (int)((localNow.TimeOfDay - profile.Opens).TotalMinutes / 30);
            var blood = services.Where(s => s.Kind == QueueServiceKinds.Blood).OrderBy(s => s.SortOrder).FirstOrDefault() ?? services[0];
            Planned Tail(string status, double issued, double called, double serving, double done) => new()
            {
                Key = $"tail:{slot}:{status}", ServiceCode = blood.Code, Priority = QueuePriorities.Normal, Source = "KIOSK", Slot = slot,
                IssuedAt = nowUtc.AddMinutes(issued), WaitingFrom = nowUtc.AddMinutes(issued), CalledAt = nowUtc.AddMinutes(called), ServingAt = nowUtc.AddMinutes(serving), DoneAt = nowUtc.AddMinutes(done)
            };
            if (!all.Contains(QueueTicketStatuses.Serving)) plan.Add(Tail(QueueTicketStatuses.Serving, -16, -6, -4, 3));
            if (!all.Contains(QueueTicketStatuses.Called)) plan.Add(Tail(QueueTicketStatuses.Called, -11, -1, 2, 8));
            if (all.Count(s => s == QueueTicketStatuses.Waiting) < 2)
            {
                plan.Add(Tail(QueueTicketStatuses.Waiting, -7, 6, 8, 14));
                plan.Add(Tail(QueueTicketStatuses.Waiting + "2", -3, 11, 13, 19));
            }
            if (localNow.TimeOfDay < profile.Closes - TimeSpan.FromMinutes(45)
                && !plan.Any(p => p.AppointmentAt > nowUtc.AddMinutes(15) && p.IssuedAt <= nowUtc))
            {
                var at = nowUtc.AddMinutes(40);
                plan.Add(new Planned
                {
                    Key = $"tail:{slot}:BOOKED", ServiceCode = blood.Code, Priority = QueuePriorities.Appointment, Source = "DESK", Slot = slot,
                    IssuedAt = nowUtc.AddMinutes(-5), AppointmentAt = at, CheckInCode = CheckInCode(tenantId, day, "tail" + slot),
                    WaitingFrom = at.AddMinutes(-6), CalledAt = at.AddMinutes(2), ServingAt = at.AddMinutes(3), DoneAt = at.AddMinutes(9)
                });
            }
        }

        var ids = plan.ToDictionary(p => Id(tenantId, day, p.Key), p => p);
        var idList = ids.Keys.ToList();
        var existing = await _db.QueueTickets.Where(t => idList.Contains(t.Id)).ToDictionaryAsync(t => t.Id);
        var maxSeq = await _db.QueueTickets.AsNoTracking().Where(t => t.QueueDay == day).GroupBy(t => t.ServiceCode).Select(g => new { g.Key, Max = g.Max(t => t.Seq) }).ToDictionaryAsync(x => x.Key, x => x.Max);
        var patients = await _db.Patients.AsNoTracking().Where(p => p.Caption != null && !p.Caption.StartsWith("Невідом") && p.RecordState != RecordStates.Deleted)
            .OrderBy(p => p.Id).Select(p => p.Id).Take(60).ToListAsync();
        var staff = await ExistingEmployeesAsync(profile.StaffEmployeeIds.Append(profile.DeskEmployeeId ?? "").Where(x => x.Length > 0).ToList());
        var desk = profile.DeskEmployeeId != null && staff.Contains(profile.DeskEmployeeId) ? profile.DeskEmployeeId : null;
        var callers = profile.StaffEmployeeIds.Where(staff.Contains).ToList();
        var roomsByService = services.ToDictionary(s => s.Code, s => rooms.Where(r => Codes(r).Contains(s.Code)).ToList());
        var serviceById = services.ToDictionary(s => s.Code);

        int created = 0, advanced = 0;
        var touched = new List<LabQueueTicket>();
        foreach (var (id, p) in ids.OrderBy(x => x.Value.IssuedAt))
        {
            if (p.IssuedAt > nowUtc || !serviceById.TryGetValue(p.ServiceCode, out var service)) continue;
            var state = State(p, nowUtc);
            var serviceRooms = roomsByService.GetValueOrDefault(p.ServiceCode) ?? new List<LabQueueRoom>();
            var room = serviceRooms.Count == 0 ? null : serviceRooms[Math.Abs(StableHash(p.Key)) % serviceRooms.Count];
            var caller = callers.Count == 0 ? null : callers[Math.Abs(StableHash(p.Key + ":caller")) % callers.Count];
            if (existing.TryGetValue(id, out var t))
            {
                // робот доводить до кінцевого стану лише свої талони, яких ніхто не торкався
                if (t.ModifiedOn != null || t.CreatedBy != RobotId || t.Status is QueueTicketStatuses.Done or QueueTicketStatuses.NoShow or QueueTicketStatuses.Cancelled) continue;
                if (state is not (QueueTicketStatuses.Done or QueueTicketStatuses.NoShow)) continue;
                Apply(t, p, state, room, caller);
                advanced++; touched.Add(t);
                continue;
            }
            var seq = await NextSeqAsync(day, p.ServiceCode, maxSeq.GetValueOrDefault(p.ServiceCode));
            maxSeq[p.ServiceCode] = Math.Max(seq, maxSeq.GetValueOrDefault(p.ServiceCode));
            var withPatient = p.Source == "DESK" || p.AppointmentAt != null;
            t = new LabQueueTicket
            {
                Id = id, ServiceId = service.Id, ServiceCode = service.Code, QueueDay = day, Seq = seq, Number = $"{service.Code}-{seq:000}",
                Priority = p.Priority, Source = p.Source, IssuedAt = p.IssuedAt, AppointmentAt = p.AppointmentAt, CheckInCode = p.CheckInCode,
                AccessCode = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant(),
                PatientId = withPatient && patients.Count > 0 ? patients[Math.Abs(StableHash(p.Key + ":patient")) % patients.Count] : null,
                IssuedById = p.Source == "DESK" ? desk : null, CreatedBy = RobotId, CreatedOn = p.IssuedAt
            };
            Apply(t, p, state, room, caller);
            _db.QueueTickets.Add(t);
            created++; touched.Add(t);
        }
        // хвости минулих пів годин, яких ніхто не торкався: через 40 хв після видачі (запис на час — через 20 хв після часу запису) — обслуговані
        var stale = await _db.QueueTickets.Where(t => t.QueueDay == day && t.CreatedBy == RobotId && t.ModifiedOn == null && !idList.Contains(t.Id)
                                                       && (t.Status == QueueTicketStatuses.Waiting || t.Status == QueueTicketStatuses.Called || t.Status == QueueTicketStatuses.Serving || t.Status == QueueTicketStatuses.Booked)).ToListAsync();
        foreach (var t in stale.Where(t => t.Status == QueueTicketStatuses.Booked ? t.AppointmentAt < nowUtc.AddMinutes(-20) : t.IssuedAt < nowUtc.AddMinutes(-40)))
        {
            t.WaitingSince ??= t.Status == QueueTicketStatuses.Booked && t.AppointmentAt != null ? t.AppointmentAt.Value.AddMinutes(-5) : t.IssuedAt;
            t.CalledAt ??= t.WaitingSince.Value.AddMinutes(8);
            t.CallCount = Math.Max(1, t.CallCount);
            t.ServingAt ??= t.CalledAt.Value.AddMinutes(1);
            t.DoneAt = t.ServingAt.Value.AddMinutes(5);
            t.Status = QueueTicketStatuses.Done;
            if (t.RoomId == null && roomsByService.GetValueOrDefault(t.ServiceCode) is { Count: > 0 } rs) { t.RoomId = rs[0].Id; t.RoomName = rs[0].Name; }
            advanced++; touched.Add(t);
        }
        // прив'язка до замовлень — до збереження: нові талони зберігаються одним записом і лишаються «неторканими» (modified_on порожній)
        var linked = await LinkOrdersAsync(profile, day, Utc(date), nowUtc, touched);
        await _db.SaveChangesAsync();

        var statuses = await _db.QueueTickets.AsNoTracking().Where(t => t.QueueDay == day).GroupBy(t => t.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        if (created + advanced > 0) _log.LogInformation("Черга {Day} ({Profile}): створено {Created}, завершено {Advanced}, прив'язано {Linked}", day, profile.Key, created, advanced, linked);
        return new QueueDayReport(day, created, advanced, linked, statuses);
    }

    private static string State(Planned p, DateTime now)
    {
        if (p.AppointmentAt != null && now < p.WaitingFrom) return QueueTicketStatuses.Booked;
        if (now < p.CalledAt) return QueueTicketStatuses.Waiting;
        if (p.NoShow) return now < p.CalledAt.AddMinutes(5) ? QueueTicketStatuses.Called : QueueTicketStatuses.NoShow;
        if (now < p.ServingAt) return QueueTicketStatuses.Called;
        if (now < p.DoneAt) return QueueTicketStatuses.Serving;
        return QueueTicketStatuses.Done;
    }

    private static void Apply(LabQueueTicket t, Planned p, string state, LabQueueRoom? room, string? caller)
    {
        t.Status = state;
        t.WaitingSince = state == QueueTicketStatuses.Booked ? null : p.WaitingFrom;
        t.CalledAt = null; t.ServingAt = null; t.DoneAt = null; t.NoShowAt = null; t.CallCount = 0;
        if (state is QueueTicketStatuses.Called or QueueTicketStatuses.Serving or QueueTicketStatuses.Done or QueueTicketStatuses.NoShow)
        {
            t.CalledAt = p.CalledAt; t.CallCount = 1; t.RoomId = room?.Id; t.RoomName = room?.Name; t.CalledById = caller;
        }
        if (state is QueueTicketStatuses.Serving or QueueTicketStatuses.Done) t.ServingAt = p.ServingAt;
        if (state == QueueTicketStatuses.Done) t.DoneAt = p.DoneAt;
        if (state == QueueTicketStatuses.NoShow) { t.CallCount = 3; t.NoShowAt = p.CalledAt.AddMinutes(5); }
    }

    /// <summary>План доби: талони за погодинним профілем (пік 08:00–11:00) і записи на час. Час виклику й обслуговування — у плані, стан — від «зараз».</summary>
    private static List<Planned> BuildPlan(QueueDayProfile profile, string tenantId, DateTime date, Func<DateTime, DateTime> utc, List<LabQueueService> services)
    {
        var rnd = new Random(StableHash($"{tenantId}:{date:yyyy-MM-dd}"));
        var specs = profile.Services.Where(s => services.Any(x => x.Code == s.Code)).ToList();
        var extra = services.Where(s => specs.All(x => x.Code != s.Code)).Select(s => new QueueServiceSpec(s.Code, s.Name, s.Kind, s.SlaMinutes, s.SortOrder, 0.05)).ToList();
        specs.AddRange(extra);
        var totalShare = specs.Sum(s => s.Share);
        var blood = specs.FirstOrDefault(s => s.Kind == QueueServiceKinds.Blood && s.Priority == null) ?? specs[0];
        var list = new List<Planned>();

        // погодинні ваги від відкриття до закриття: ранковий пік, далі спад
        var hours = new List<(DateTime From, double Minutes, double Weight)>();
        for (var t = profile.Opens; t < profile.Closes; t = TimeSpan.FromHours(Math.Floor(t.TotalHours) + 1))
        {
            var end = TimeSpan.FromHours(Math.Min(Math.Floor(t.TotalHours) + 1, profile.Closes.TotalHours));
            var h = (int)t.TotalHours;
            var w = h switch { < 8 => 6, < 10 => 12, < 11 => 10, < 12 => 8, < 13 => 6, < 14 => 5, < 15 => 4, < 16 => 3, _ => 2 };
            hours.Add((date.Add(t), (end - t).TotalMinutes, w * (end - t).TotalMinutes / 60));
        }
        var weightSum = hours.Sum(h => h.Weight);
        var i = 0;
        bool child = false, benefit = false, cito = false;
        foreach (var (from, minutes, weight) in hours)
        {
            var count = (int)Math.Round(profile.TicketsPerDay * weight / weightSum);
            var peak = from.Hour is >= 8 and < 11;
            for (var k = 0; k < count; k++, i++)
            {
                var roll = rnd.NextDouble() * totalShare;
                var spec = specs.First(s => (roll -= s.Share) <= 0 || s == specs[^1]);
                var priority = spec.Priority ?? QueuePriorities.Normal;
                var source = spec.Kind == QueueServiceKinds.Results ? (rnd.NextDouble() < 0.7 ? "DESK" : "KIOSK") : (rnd.NextDouble() < 0.15 ? "DESK" : "KIOSK");
                if (spec.Priority == null && spec.Kind == QueueServiceKinds.Blood)
                {
                    var p = rnd.NextDouble();
                    // закладені пріоритети: дитина (перший талон на кров від 5-го), пільга (від 12-го), CITO з реєстратури (від 20-го), далі зрідка;
                    // «перший від» — бо 5-й / 12-й / 20-й талон може випасти на іншу послугу (план залежить від організації і дати)
                    if ((!child && i >= 5) || p < 0.04) { priority = QueuePriorities.Child; child = true; }
                    else if ((!benefit && i >= 12) || p < 0.08) { priority = QueuePriorities.Benefit; benefit = true; }
                    else if ((!cito && i >= 20) || p < 0.095) { priority = QueuePriorities.Cito; source = "DESK"; cito = true; }
                }
                var issued = utc(from.AddMinutes(rnd.NextDouble() * minutes));
                var wait = peak ? 6 + rnd.NextDouble() * 10 : 2 + rnd.NextDouble() * 6;
                if (priority != QueuePriorities.Normal) wait = Math.Min(wait, 3 + rnd.NextDouble() * 2);
                var called = issued.AddMinutes(wait);
                var serving = called.AddMinutes(1 + rnd.NextDouble() * 2);
                var duration = spec.Kind == QueueServiceKinds.Blood ? 4 + rnd.NextDouble() * 3 : 2 + rnd.NextDouble() * 2;
                list.Add(new Planned
                {
                    Key = "t:" + i, ServiceCode = spec.Code, Priority = priority, Source = source, IssuedAt = issued, WaitingFrom = issued,
                    CalledAt = called, ServingAt = serving, DoneAt = serving.AddMinutes(duration), NoShow = i == 8 || (i > 10 && rnd.NextDouble() < 0.03)
                });
            }
        }

        // записи на час: видані напередодні в реєстратурі, підтвердження на кіоску кодом за 3–10 хв до часу запису
        var slots = new[] { new TimeSpan(8, 20, 0), new TimeSpan(9, 40, 0), new TimeSpan(10, 50, 0), new TimeSpan(12, 10, 0), new TimeSpan(14, 30, 0), new TimeSpan(16, 20, 0), new TimeSpan(17, 10, 0) };
        for (var b = 0; b < Math.Min(profile.Bookings, slots.Length); b++)
        {
            var at = utc(date.Add(slots[b]).AddMinutes(rnd.Next(0, 10)));
            var checkIn = at.AddMinutes(-(3 + rnd.NextDouble() * 7));
            var called = at.AddMinutes(rnd.NextDouble() * 3);
            var serving = called.AddMinutes(1 + rnd.NextDouble());
            list.Add(new Planned
            {
                Key = "b:" + b, ServiceCode = blood.Code, Priority = QueuePriorities.Appointment, Source = "DESK",
                IssuedAt = utc(date.AddDays(-1).AddHours(14).AddMinutes(b * 13)), AppointmentAt = at, CheckInCode = CheckInCode(tenantId, date.ToString("yyyy-MM-dd"), "b" + b),
                WaitingFrom = checkIn, CalledAt = called, ServingAt = serving, DoneAt = serving.AddMinutes(4 + rnd.NextDouble() * 3)
            });
        }
        return list;
    }

    /// <summary>Обслуговані талони забору крові → сьогоднішні замовлення без талона (частка LinkShare), у порядку часу.</summary>
    private async Task<int> LinkOrdersAsync(QueueDayProfile profile, string day, DateTime dayStartUtc, DateTime nowUtc, List<LabQueueTicket> touched)
    {
        var bloodCodes = (await _db.QueueServices.AsNoTracking().Where(s => s.Kind == QueueServiceKinds.Blood).Select(s => s.Code).ToListAsync()).ToHashSet();
        var candidates = touched.Where(t => t.Status == QueueTicketStatuses.Done && t.OrderId == null && bloodCodes.Contains(t.ServiceCode)
                                            && Math.Abs(StableHash(t.Id + ":link")) % 100 < profile.LinkShare * 100).OrderBy(t => t.DoneAt).ToList();
        if (candidates.Count == 0) return 0;
        var linkedOrders = _db.QueueTickets.Where(t => t.QueueDay == day && t.OrderId != null).Select(t => t.OrderId);
        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.OrderDatetime >= dayStartUtc && o.OrderDatetime <= nowUtc && o.Status != OrderStatuses.Cancelled && o.Status != OrderStatuses.Rejected
                        && o.PatientId != "" && o.RecordState != RecordStates.Deleted && !o.IsAnonymous && !linkedOrders.Contains(o.Id))
            .OrderBy(o => o.OrderDatetime).Select(o => new { o.Id, o.PatientId }).Take(candidates.Count).ToListAsync();
        for (var k = 0; k < orders.Count; k++) { candidates[k].OrderId = orders[k].Id; candidates[k].PatientId = orders[k].PatientId; }
        return orders.Count;
    }

    private async Task<int> NextSeqAsync(string day, string code, int atLeastAbove)
    {
        // лічильник той самий, що в ElectronicQueueService (queue:{доба}:{послуга}): живі талони кіоску не повторюють номерів
        for (var guard = 0; guard < 1000; guard++)
        {
            var seq = (int)await _numerators.NextCounterAsync($"queue:{day}:{code}");
            if (seq > atLeastAbove) return seq;
        }
        return atLeastAbove + 1;
    }

    private async Task<HashSet<string>> ExistingEmployeesAsync(List<string> ids) =>
        ids.Count == 0 ? new HashSet<string>() : (await _db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)).Select(e => e.Id).ToListAsync()).ToHashSet();

    private static string Id(string tenantId, string day, string key) => DeterministicGuid.For($"queue-day:{tenantId}:{day}:{key}");

    private static string CheckInCode(string tenantId, string day, string key) => (Math.Abs(StableHash($"checkin:{tenantId}:{day}:{key}")) % 900000 + 100000).ToString();

    private static int StableHash(string s) => BitConverter.ToInt32(MD5.HashData(Encoding.UTF8.GetBytes(s)), 0) & int.MaxValue;
}
