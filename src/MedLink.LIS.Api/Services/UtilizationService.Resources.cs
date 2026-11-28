// Аналіз зайнятості: персонал (FR-UTL-002), пункти забору й електронна черга (FR-UTL-003), прогноз потреби в реагентах (FR-UTL-004).
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class StaffRow
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Role { get; set; }
    public string RoleLabel { get; set; } = "";
    public int Actions { get; set; }
    public double EstimatedMinutes { get; set; }
    public int ActiveDays { get; set; }
    public double AvgActionsPerActiveDay { get; set; }
    public double LoadPct { get; set; }
    public string Level { get; set; } = UtilLevels.Normal;
    public int? PeakHour { get; set; }
    public int[] Hourly { get; set; } = new int[24];
    public Dictionary<string, int> Shifts { get; set; } = new();
    public Dictionary<string, int> Kinds { get; set; } = new();
}

public sealed class ShiftRow
{
    public string Code { get; set; } = "";
    public string Label { get; set; } = "";
    public int Hours { get; set; }
    public int Actions { get; set; }
    public double Minutes { get; set; }
    public int Employees { get; set; }
    /// <summary>Пар «співробітник × доба», що працювали в зміні (знаменник завантаженості).</summary>
    public int EmployeeShifts { get; set; }
    public double LoadPct { get; set; }
    public string Level { get; set; } = UtilLevels.Normal;
}

public sealed class StaffResult
{
    public UtilParams Parameters { get; set; } = null!;
    public List<ShiftRow> Shifts { get; set; } = new();
    public List<object> Roles { get; set; } = new();
    public List<StaffRow> Employees { get; set; } = new();
    public int[] Hourly { get; set; } = new int[24];
    public Dictionary<string, object?> Totals { get; set; } = new();
}

public sealed class PointRow
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Collected { get; set; }
    public double PerWorkHour { get; set; }
    public int? PeakHour { get; set; }
    public List<int> PeakHours { get; set; } = new();
    public int[] Hourly { get; set; } = new int[24];
    public int Rejected { get; set; }
    public double? AvgTransitMinutes { get; set; }
}

public sealed class PointsResult
{
    public UtilParams Parameters { get; set; } = null!;
    public List<PointRow> Points { get; set; } = new();
    public List<Dictionary<string, object?>> QueueByHour { get; set; } = new();
    public List<Dictionary<string, object?>> QueueByService { get; set; } = new();
    public List<int[]> QueueHourlyByService { get; set; } = new();
    public Dictionary<string, object?> Totals { get; set; } = new();
}

public sealed partial class UtilizationService
{
    private static string RoleLabel(string? role) => role switch
    {
        LabRoles.Admin => "Адміністратор", LabRoles.Doctor => "Лікар-лаборант", LabRoles.Technician => "Лаборант", LabRoles.Phlebotomist => "Медсестра (забір)",
        LabRoles.SeniorNurse => "Старша медсестра", LabRoles.Pathologist => "Патологоанатом", LabRoles.Histotechnician => "Гістотехнік",
        LabRoles.Registrar => "Реєстратор", LabRoles.Courier => "Кур'єр", LabRoles.LogisticsMan => "Логіст",
        LabRoles.LabHead => "Завідувач лабораторії", LabRoles.QualityManager => "Менеджер якості", LabRoles.Bacteriologist => "Лікар-бактеріолог", LabRoles.Auditor => "Аудитор", _ => "Без ролі ЛІС"
    };

    /// <summary>Сутності, дії над якими вже враховані доменними подіями (щоб журнал аудиту не дублював їх).</summary>
    private static readonly string[] CoveredAuditEntities = { "lab_test_result", "lab_order_sample", "lab_sample_stage_event", "lab_queue_ticket", "lab_equipment_event" };

    /// <summary>Основна роль співробітника: у моделі Артема їх може бути кілька, пріоритет — лабораторні.</summary>
    private static string? PrimaryRole(List<string>? roles) =>
        roles == null || roles.Count == 0 ? null
        : new[] { LabRoles.Technician, LabRoles.Doctor, LabRoles.Phlebotomist, LabRoles.SeniorNurse, LabRoles.Registrar, LabRoles.Admin }.FirstOrDefault(roles.Contains) ?? roles[0];

    private sealed record Act(string EmployeeId, DateTime At, string Kind);
    private sealed record QRow(string ServiceCode, string Status, int Hour, double? Wait, bool Breach);

    // ------------------------------------------------------------------------------------------------- персонал (FR-UTL-002)
    public async Task<StaffResult> StaffAsync(UtilizationFilter f, UtilParams? resolved = null)
    {
        var p = resolved ?? await ResolveAsync(f);
        var acts = new List<Act>();
        void Add(IEnumerable<(string? Id, DateTime At)> src, string kind)
        {
            foreach (var (id, at) in src)
                if (!string.IsNullOrWhiteSpace(id) && id != MedLinkEnums.EmptyGuid) acts.Add(new Act(id!, at, kind));
        }
        Add((await _db.Samples.AsNoTracking().Where(s => s.CollectedAt != null && s.CollectedAt >= p.From && s.CollectedAt <= p.To).Select(s => new { s.CollectedById, At = s.CollectedAt!.Value }).ToListAsync()).Select(x => (x.CollectedById, x.At)), "SAMPLE_COLLECT");
        Add((await _db.Samples.AsNoTracking().Where(s => s.ReceivedAt != null && s.ReceivedAt >= p.From && s.ReceivedAt <= p.To).Select(s => new { s.ReceivedById, At = s.ReceivedAt!.Value }).ToListAsync()).Select(x => (x.ReceivedById, x.At)), "SAMPLE_RECEIVE");
        Add((await _db.StageEvents.AsNoTracking().Where(s => s.At >= p.From && s.At <= p.To).Select(s => new { s.ById, s.At }).ToListAsync()).Select(x => (x.ById, x.At)), "STAGE");
        Add((await _db.Results.AsNoTracking().Where(r => r.AnnulledAt == null && r.EnteredAt >= p.From && r.EnteredAt <= p.To).Select(r => new { r.EnteredById, r.EnteredAt }).ToListAsync()).Select(x => (x.EnteredById, x.EnteredAt)), "RESULT_ENTER");
        Add((await _db.Results.AsNoTracking().Where(r => r.AnnulledAt == null && r.VerifiedAt != null && r.VerifiedAt >= p.From && r.VerifiedAt <= p.To).Select(r => new { r.VerifiedById, At = r.VerifiedAt!.Value }).ToListAsync()).Select(x => (x.VerifiedById, x.At)), "RESULT_VERIFY");
        Add((await _db.QueueTickets.AsNoTracking().Where(t => t.CalledAt != null && t.CalledAt >= p.From && t.CalledAt <= p.To).Select(t => new { t.CalledById, At = t.CalledAt!.Value }).ToListAsync()).Select(x => (x.CalledById, x.At)), "QUEUE_CALL");
        Add((await _db.EquipmentEvents.AsNoTracking().Where(e => e.StartedAt >= p.From && e.StartedAt <= p.To).Select(e => new { e.RecordedById, At = e.StartedAt }).ToListAsync()).Select(x => (x.RecordedById, x.At)), "EQUIPMENT_LOG");
        Add((await _db.AuditLog.AsNoTracking().Where(a => a.UserId != null && a.At >= p.From && a.At <= p.To && !CoveredAuditEntities.Contains(a.Entity)).Select(a => new { a.UserId, a.At }).ToListAsync()).Select(x => (x.UserId, x.At)), "AUDIT");

        var empIds = acts.Select(a => a.EmployeeId).Distinct().ToList();
        var emps = (await _db.Employees.AsNoTracking().Where(e => empIds.Contains(e.Id)).Select(e => new { e.Id, e.Caption, Roles = e.LabSettings != null ? e.LabSettings.LabRoles : null }).ToListAsync()).ToDictionary(e => e.Id);

        var shiftPairs = UtilShifts.All.ToDictionary(s => s, _ => new HashSet<(string, DateTime)>());
        var shiftActs = UtilShifts.All.ToDictionary(s => s, _ => 0);
        var shiftEmps = UtilShifts.All.ToDictionary(s => s, _ => new HashSet<string>());
        var total = new int[24];
        var rows = new List<StaffRow>();
        foreach (var g in acts.GroupBy(a => a.EmployeeId))
        {
            emps.TryGetValue(g.Key, out var e);
            var row = new StaffRow { Id = g.Key, Name = e?.Caption ?? "Невідомий співробітник", Role = PrimaryRole(e?.Roles), RoleLabel = RoleLabel(PrimaryRole(e?.Roles)), Actions = g.Count() };
            var days = new HashSet<DateTime>();
            foreach (var a in g)
            {
                var l = a.At.ToLab(p.Zone);
                row.Hourly[l.Hour]++; total[l.Hour]++;
                days.Add(l.Date);
                var sh = p.ShiftOf(l.Hour);
                row.Shifts[sh] = row.Shifts.GetValueOrDefault(sh) + 1;
                row.Kinds[a.Kind] = row.Kinds.GetValueOrDefault(a.Kind) + 1;
                shiftPairs[sh].Add((g.Key, l.Date)); shiftActs[sh]++; shiftEmps[sh].Add(g.Key);
            }
            row.ActiveDays = days.Count;
            row.EstimatedMinutes = R1(row.Actions * p.MinutesPerAction);
            row.AvgActionsPerActiveDay = R1((double)row.Actions / Math.Max(1, days.Count));
            row.LoadPct = Pct(row.EstimatedMinutes, days.Count * p.ShiftHours * 60.0);
            row.Level = LevelOf(row.LoadPct, p);
            row.PeakHour = PeakHour(row.Hourly);
            rows.Add(row);
        }
        rows = rows.OrderByDescending(r => r.Actions).ThenBy(r => r.Name).ToList();

        var shifts = UtilShifts.All.Select(s =>
        {
            var minutes = shiftActs[s] * p.MinutesPerAction;
            var pct = Pct(minutes, shiftPairs[s].Count * p.ShiftLength(s) * 60.0);
            return new ShiftRow { Code = s, Label = UtilShifts.Label(s), Hours = p.ShiftLength(s), Actions = shiftActs[s], Minutes = R1(minutes), Employees = shiftEmps[s].Count, EmployeeShifts = shiftPairs[s].Count, LoadPct = pct, Level = shiftActs[s] == 0 ? UtilLevels.Low : LevelOf(pct, p) };
        }).ToList();
        var roles = rows.GroupBy(r => r.Role ?? "").OrderByDescending(g => g.Sum(r => r.Actions)).Select(g => (object)new
        {
            role = string.IsNullOrEmpty(g.Key) ? null : g.Key, label = RoleLabel(g.Key == "" ? null : g.Key), employees = g.Count(), actions = g.Sum(r => r.Actions), minutes = R1(g.Sum(r => r.EstimatedMinutes)),
            avgActionsPerEmployee = R1(g.Average(r => (double)r.Actions)), loadPct = R1(g.Average(r => r.LoadPct))
        }).ToList();
        return new StaffResult
        {
            Parameters = p, Shifts = shifts, Roles = roles, Employees = rows, Hourly = total,
            Totals = new()
            {
                ["employees"] = rows.Count, ["actions"] = acts.Count, ["estimatedMinutes"] = R1(acts.Count * p.MinutesPerAction), ["peakHour"] = PeakHour(total),
                ["peakHours"] = PeakHours(total, p), ["quietHour"] = QuietHour(total, p), ["overloaded"] = rows.Count(r => r.Level == UtilLevels.High)
            }
        };
    }

    // ------------------------------------------------------------------------------------------------- пункти забору й черга (FR-UTL-003)
    public async Task<PointsResult> PointsAsync(UtilizationFilter f, UtilParams? resolved = null)
    {
        var p = resolved ?? await ResolveAsync(f);
        // пункт забору = підрозділ реєстрації замовлення (у лінії Артема окремого пункту забору в пробі немає)
        var samples = await _db.Samples.AsNoTracking().Where(s => s.CollectedAt != null && s.CollectedAt >= p.From && s.CollectedAt <= p.To)
            .Select(s => new { CollectionPointId = s.Order != null ? s.Order.DepartmentId : null, At = s.CollectedAt!.Value, s.ReceivedAt, Rejected = s.RejectReason != null || s.RejectReasonCode != null }).ToListAsync();
        var pointIds = samples.Select(s => s.CollectionPointId).Where(x => x != null).Distinct().ToList();
        var names = await _db.Divisions.AsNoTracking().Where(d => d.Type == DivisionTypes.CollectionPoint || pointIds.Contains(d.Id)).Select(d => new { d.Id, d.Name }).ToDictionaryAsync(d => d.Id, d => d.Name);
        var points = new List<PointRow>();
        foreach (var g in samples.GroupBy(s => s.CollectionPointId ?? ""))
        {
            var hourly = new int[24];
            foreach (var s in g) hourly[s.At.ToLab(p.Zone).Hour]++;
            var transit = g.Where(s => s.ReceivedAt != null && s.ReceivedAt > s.At && (s.ReceivedAt.Value - s.At).TotalHours < 48).Select(s => (s.ReceivedAt!.Value - s.At).TotalMinutes).ToList();
            points.Add(new PointRow
            {
                Id = g.Key, Name = g.Key == "" ? "Без пункту забору" : names.GetValueOrDefault(g.Key) ?? "Невідомий підрозділ", Collected = g.Count(), PerWorkHour = R1(g.Count() / p.WorkHours),
                PeakHour = PeakHour(hourly), PeakHours = PeakHours(hourly, p), Hourly = hourly, Rejected = g.Count(s => s.Rejected), AvgTransitMinutes = transit.Count == 0 ? null : R1(transit.Average())
            });
        }
        // пункти без проб у періоді теж показуємо (нульове навантаження)
        foreach (var n in names.Where(n => !points.Any(x => x.Id == n.Key))) points.Add(new PointRow { Id = n.Key, Name = n.Value });
        points = points.OrderByDescending(x => x.Collected).ThenBy(x => x.Name).ToList();

        // електронна черга: талони за період (без скасованих)
        var tickets = await _db.QueueTickets.AsNoTracking().Where(t => t.IssuedAt >= p.From && t.IssuedAt <= p.To && t.Status != QueueTicketStatuses.Cancelled)
            .Select(t => new { t.ServiceCode, t.Status, t.IssuedAt, t.WaitingSince, t.CalledAt, t.RoomId }).ToListAsync();
        var services = await _db.QueueServices.AsNoTracking().ToDictionaryAsync(s => s.Code, s => s);
        int Sla(string code) => services.TryGetValue(code, out var s) ? s.SlaMinutes : 0;
        var rich = tickets.Select(t => new QRow(t.ServiceCode, t.Status, t.IssuedAt.ToLab(p.Zone).Hour,
            t.WaitingSince != null && t.CalledAt != null && t.CalledAt > t.WaitingSince ? (t.CalledAt.Value - t.WaitingSince.Value).TotalMinutes : null,
            t.WaitingSince != null && t.CalledAt != null && Sla(t.ServiceCode) > 0 && (t.CalledAt.Value - t.WaitingSince.Value).TotalMinutes > Sla(t.ServiceCode))).ToList();
        Dictionary<string, object?> Agg(IEnumerable<QRow> src)
        {
            var list = src.ToList();
            var waits = list.Where(x => x.Wait != null).Select(x => x.Wait!.Value).OrderBy(x => x).ToList();
            return new()
            {
                ["issued"] = list.Count, ["served"] = list.Count(x => x.Status == QueueTicketStatuses.Done), ["noShow"] = list.Count(x => x.Status == QueueTicketStatuses.NoShow),
                ["avgWaitMinutes"] = waits.Count == 0 ? null : R1(waits.Average()),
                ["p90WaitMinutes"] = waits.Count == 0 ? null : R1(waits[Math.Min(waits.Count - 1, (int)Math.Ceiling(waits.Count * 0.9) - 1)]),
                ["slaBreaches"] = list.Count(x => x.Breach)
            };
        }
        var byHour = Enumerable.Range(0, 24).Select(h => { var d = Agg(rich.Where(x => x.Hour == h)); d["hour"] = h; return d; }).ToList();
        var order = rich.GroupBy(x => x.ServiceCode).OrderBy(g => g.Key).ToList();
        var byService = order.Select(g => { var d = Agg(g); d["code"] = g.Key; d["name"] = services.TryGetValue(g.Key, out var s) ? s.Name : g.Key; d["slaMinutes"] = Sla(g.Key); return d; }).ToList();
        var hourlyBySvc = order.Select(g => { var a = new int[24]; foreach (var x in g) a[x.Hour]++; return a; }).ToList();
        var rooms = await _db.QueueRooms.AsNoTracking().CountAsync(r => r.IsActive);
        var issued = rich.Count;
        var queueHourly = byHour.Select(d => (int)d["issued"]!).ToArray();
        var allBreaches = rich.Count(x => x.Breach);
        return new PointsResult
        {
            Parameters = p, Points = points, QueueByHour = byHour, QueueByService = byService, QueueHourlyByService = hourlyBySvc,
            Totals = new()
            {
                ["points"] = points.Count(x => x.Id != ""), ["collected"] = samples.Count, ["withoutPoint"] = samples.Count(s => s.CollectionPointId == null), ["peakHour"] = PeakHour(points.Aggregate(new int[24], (acc, x) => { for (var i = 0; i < 24; i++) acc[i] += x.Hourly[i]; return acc; })),
                ["queueIssued"] = issued, ["queueSlaBreaches"] = allBreaches, ["queueSlaBreachPct"] = Pct(allBreaches, issued), ["queuePeakHour"] = PeakHour(queueHourly), ["queuePeakHours"] = PeakHours(queueHourly, p),
                ["queueRooms"] = rooms
            }
        };
    }
}

