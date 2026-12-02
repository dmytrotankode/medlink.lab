// Епідмоніторинг: сигнали кластерів резистентних ізолятів (MRSA, ESBL, CRE, VRE, CRAB/CRPA) у відділенні за K днів.
// Перевірка — після антибіотикограми з фенотипом резистентності і за запитом; новий сигнал іде сповіщенням епідеміологу
// (бактеріолог, менеджер якості; якщо їх немає — завідувач) через чергу сповіщень співробітникам.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Bi;

public sealed class EpiRuleRequest
{
    public string Phenotype { get; set; } = "";
    public int MinIsolates { get; set; } = 3;
    public int WindowDays { get; set; } = 14;
    public bool IsActive { get; set; } = true;
}

public sealed class EpiStatusRequest
{
    public string Status { get; set; } = "";
    public string? Note { get; set; }
}

public sealed record EpiScanResult(int Created, int Updated, int Notifications);

public sealed class EpiSignalService
{
    public const string ScreenLink = "/laboratory/epi-signals";
    /// <summary>Глибина перевірки, днів: кластери шукаються серед ізолятів за цей період.</summary>
    public const int LookbackDays = 90;
    private static readonly string[] EpidemiologistRoles = { "EPIDEMIOLOGIST", LabRoles.Bacteriologist, LabRoles.QualityManager };
    private readonly LisDbContext _db;
    private readonly ICurrentEmployee _current;
    public EpiSignalService(LisDbContext db, ICurrentEmployee current) { _db = db; _current = current; }

    public static List<EpiRule> DefaultRules() => EpiPhenotypes.All.Select(p => new EpiRule(p, 3, 14)).ToList();

    public async Task<List<object>> RulesAsync()
    {
        var stored = await _db.EpiSignalRules.AsNoTracking().ToListAsync();
        return EpiPhenotypes.All.Select(p =>
        {
            var r = stored.FirstOrDefault(x => x.Phenotype == p);
            return (object)new { phenotype = p, label = EpiPhenotypes.Label(p), minIsolates = r?.MinIsolates ?? 3, windowDays = r?.WindowDays ?? 14, isActive = r?.IsActive ?? true };
        }).ToList();
    }

    public async Task<List<object>> SaveRulesAsync(List<EpiRuleRequest> rules)
    {
        foreach (var r in rules)
        {
            var code = (r.Phenotype ?? "").Trim().ToUpperInvariant();
            if (!EpiPhenotypes.All.Contains(code)) throw ValidationException.Field("phenotype", $"Невідомий фенотип «{r.Phenotype}»");
            if (r.MinIsolates is < 2 or > 50) throw ValidationException.Field("minIsolates", "Кількість ізолятів — від 2 до 50");
            if (r.WindowDays is < 1 or > 90) throw ValidationException.Field("windowDays", "Вікно — від 1 до 90 днів");
            var row = await _db.EpiSignalRules.FirstOrDefaultAsync(x => x.Phenotype == code);
            if (row == null) _db.EpiSignalRules.Add(row = new LabEpiSignalRule { Phenotype = code });
            row.MinIsolates = r.MinIsolates; row.WindowDays = r.WindowDays; row.IsActive = r.IsActive;
        }
        await _db.SaveChangesAsync();
        return await RulesAsync();
    }

    private async Task<List<EpiRule>> ActiveRulesAsync()
    {
        var stored = await _db.EpiSignalRules.AsNoTracking().ToListAsync();
        return EpiPhenotypes.All.Select(p => stored.FirstOrDefault(x => x.Phenotype == p) is { } r ? (r.IsActive ? new EpiRule(p, r.MinIsolates, r.WindowDays) : null) : new EpiRule(p, 3, 14))
            .Where(r => r != null).Select(r => r!).ToList();
    }

    public async Task<EpiScanResult> ScanAsync(DateTime? at = null)
    {
        var now = at ?? DateTime.UtcNow;
        var rules = await ActiveRulesAsync();
        if (rules.Count == 0) return new EpiScanResult(0, 0, 0);
        var from = now.AddDays(-LookbackDays);
        var isolates = await _db.Isolates.AsNoTracking()
            .Where(i => i.ResistancePhenotypes != null && i.ResistancePhenotypes != "" && i.IsClinicallySignificant && i.RecordState != RecordStates.Deleted
                        && i.Culture!.RecordState != RecordStates.Deleted && (i.Culture.SpecimenTakenAt ?? i.Culture.IncubationStart) >= from && (i.Culture.SpecimenTakenAt ?? i.Culture.IncubationStart) <= now)
            .Select(i => new
            {
                i.Id, i.OrganismId, i.ResistancePhenotypes,
                PatientId = i.Culture!.Order != null ? i.Culture.Order.PatientId : null,
                OrganismCode = i.Organism != null ? i.Organism.Code : null, Latin = i.Organism != null ? i.Organism.LatinName : null,
                Requesting = i.Culture.Order != null ? i.Culture.Order.RequestingDepartmentName : null,
                Ward = i.Culture.Order != null ? i.Culture.Order.Ward : null,
                DepartmentId = i.Culture.Order != null ? i.Culture.Order.DepartmentId : null,
                At = i.Culture.SpecimenTakenAt ?? i.Culture.IncubationStart
            }).ToListAsync();
        var divisions = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name);
        var obs = isolates.SelectMany(i => (i.ResistancePhenotypes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(ph => new EpiIsolate(
            i.Id, i.PatientId ?? i.Id, i.OrganismCode ?? i.OrganismId.ToString(), i.Latin ?? "—", ph.ToUpperInvariant(),
            AntibiogramService.WardOf(i.Requesting, i.Ward, i.DepartmentId, divisions), i.At))).ToList();
        var clusters = EpiClusterDetector.Detect(obs, rules);
        if (clusters.Count == 0) return new EpiScanResult(0, 0, 0);
        var signals = await _db.EpiSignals.ToListAsync();
        var actions = EpiClusterDetector.Reconcile(clusters, signals.Select(s => new EpiExistingSignal(s.Id, s.Phenotype, s.OrganismCode, s.Ward, s.Status != EpiSignalStatuses.Closed, s.IsolateIdList)));
        int created = 0, updated = 0, notifications = 0;
        var recipients = actions.Any(a => a.MergeIntoSignalId == null) ? await RecipientsAsync() : new List<OrgEmployee>();
        foreach (var a in actions)
        {
            var rule = rules.First(r => string.Equals(r.Phenotype, a.Cluster.Phenotype, StringComparison.OrdinalIgnoreCase));
            if (a.MergeIntoSignalId != null)
            {
                var s = signals.First(x => x.Id == a.MergeIntoSignalId);
                var ids = s.IsolateIdList.Concat(a.NewIsolateIds).Distinct().ToList();
                s.IsolateIds = string.Join(",", ids); s.IsolateCount = ids.Count;
                if (a.Cluster.WindowStart < s.WindowStart) s.WindowStart = a.Cluster.WindowStart;
                if (a.Cluster.WindowEnd > s.WindowEnd) s.WindowEnd = a.Cluster.WindowEnd;
                updated++;
                continue;
            }
            var signal = new LabEpiSignal
            {
                Phenotype = a.Cluster.Phenotype, OrganismCode = a.Cluster.OrganismCode, OrganismName = a.Cluster.Organism, Ward = a.Cluster.Ward, WindowStart = a.Cluster.WindowStart, WindowEnd = a.Cluster.WindowEnd,
                IsolateIds = string.Join(",", a.Cluster.IsolateIds), IsolateCount = a.Cluster.IsolateIds.Count, MinIsolates = rule.MinIsolates, WindowDays = rule.WindowDays, DetectedAt = now
            };
            _db.EpiSignals.Add(signal);
            signals.Add(signal);
            created++;
            var text = $"Епідсигнал: {EpiPhenotypes.Label(signal.Phenotype)} {signal.OrganismName} — {signal.IsolateCount} пацієнтів у відділенні «{signal.Ward}» за {Math.Max(1, (int)Math.Ceiling((signal.WindowEnd - signal.WindowStart).TotalDays))} дн. ({signal.WindowStart:dd.MM}–{signal.WindowEnd:dd.MM}).";
            foreach (var e in recipients)
                foreach (var ch in NotifyQueue.StaffChannels(e.Person))
                    if (await NotifyQueue.EnqueueStaffAsync(_db, NotifyRecipients.Staff, e.Id, "", null, ch, NotifyTemplates.EpiSignal, text, ScreenLink, $"epi:{signal.Id}:{e.Id}:{ch}", now) != null)
                    {
                        notifications++; signal.NotifiedCount++;
                    }
            _db.AuditLog.Add(new LabAuditLog
            {
                UserId = MedLinkEnums.EmptyGuid, UserName = "Система (епідмоніторинг)", Action = "EPI_SIGNAL", Entity = "lab_epi_signal", EntityId = signal.Id,
                AfterJson = System.Text.Json.JsonSerializer.Serialize(new { signal.Phenotype, signal.OrganismCode, signal.Ward, signal.IsolateCount, notified = signal.NotifiedCount }), At = now
            });
        }
        await _db.SaveChangesAsync();
        return new EpiScanResult(created, updated, notifications);
    }

    private async Task<List<OrgEmployee>> RecipientsAsync()
    {
        var staff = await _db.Employees.AsNoTracking().Include(e => e.Person).Include(e => e.LabSettings)
            .Where(e => e.RecordState != RecordStates.Deleted && e.LabSettings != null && e.LabSettings.IsActive).ToListAsync();
        var epi = staff.Where(e => e.LabSettings!.LabRoles.Any(r => EpidemiologistRoles.Contains(r))).ToList();
        if (epi.Count > 0) return epi;
        return await CriticalAlertEngine.HeadsAsync(_db, await _db.Settings.AsNoTracking().FirstOrDefaultAsync() ?? new LabSettings(), CancellationToken.None);
    }

    public async Task<object> ListAsync(string? status, DateTime? from, DateTime? to)
    {
        var q = _db.EpiSignals.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) { var s = status.Trim().ToUpperInvariant(); q = q.Where(x => x.Status == s); }
        if (from.HasValue) q = q.Where(x => x.WindowEnd >= from.Value);
        if (to.HasValue) { var t = to.Value.TimeOfDay == TimeSpan.Zero ? to.Value.Date.AddDays(1) : to.Value; q = q.Where(x => x.WindowStart < t); }
        var list = await q.OrderByDescending(x => x.DetectedAt).Take(500).ToListAsync();
        var people = list.SelectMany(x => new[] { x.ReviewedById, x.ClosedById }).Where(x => x != null).Distinct().ToList();
        var names = await _db.Employees.AsNoTracking().Where(e => people.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption);
        var tf = from ?? DateTime.UtcNow.AddDays(-LookbackDays);
        var tt = to ?? DateTime.UtcNow;
        return new
        {
            items = list.Select(x => new
            {
                x.Id, x.Phenotype, phenotypeLabel = EpiPhenotypes.Label(x.Phenotype), x.OrganismCode, x.OrganismName, x.Ward, x.WindowStart, x.WindowEnd, x.IsolateCount, x.MinIsolates, x.WindowDays,
                x.Status, statusLabel = EpiSignalStatuses.Label(x.Status), x.DetectedAt, x.ReviewedAt, reviewedBy = x.ReviewedById == null ? null : names.GetValueOrDefault(x.ReviewedById),
                x.ClosedAt, closedBy = x.ClosedById == null ? null : names.GetValueOrDefault(x.ClosedById), x.Note, x.NotifiedCount
            }),
            counts = EpiSignalStatuses.All.ToDictionary(s => s, s => list.Count(x => x.Status == s)),
            timeline = await TimelineAsync(tf, tt)
        };
    }

    /// <summary>Нові резистентні ізоляти за тижнями й відділеннями (перший ізолят фенотипу від пацієнта).</summary>
    private async Task<object> TimelineAsync(DateTime from, DateTime to)
    {
        var isolates = await _db.Isolates.AsNoTracking()
            .Where(i => i.ResistancePhenotypes != null && i.ResistancePhenotypes != "" && i.RecordState != RecordStates.Deleted && (i.Culture!.SpecimenTakenAt ?? i.Culture.IncubationStart) >= from && (i.Culture.SpecimenTakenAt ?? i.Culture.IncubationStart) <= to)
            .Select(i => new
            {
                i.Id, i.ResistancePhenotypes,
                PatientId = i.Culture!.Order != null ? i.Culture.Order.PatientId : null,
                Requesting = i.Culture.Order != null ? i.Culture.Order.RequestingDepartmentName : null,
                Ward = i.Culture.Order != null ? i.Culture.Order.Ward : null,
                DepartmentId = i.Culture.Order != null ? i.Culture.Order.DepartmentId : null,
                At = i.Culture.SpecimenTakenAt ?? i.Culture.IncubationStart
            }).ToListAsync();
        var divisions = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name);
        var rows = isolates.SelectMany(i => (i.ResistancePhenotypes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(ph => (Patient: i.PatientId ?? i.Id, Phenotype: ph.ToUpperInvariant(), Ward: AntibiogramService.WardOf(i.Requesting, i.Ward, i.DepartmentId, divisions), At: i.At)))
            .OrderBy(r => r.At).GroupBy(r => (r.Patient, r.Phenotype)).Select(g => g.First()).ToList();
        var weeks = new List<DateTime>();
        for (var w = from.Date.AddDays(-(((int)from.DayOfWeek + 6) % 7)); w <= to; w = w.AddDays(7)) weeks.Add(w);
        DateTime Week(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));
        return new
        {
            weeks = weeks.Select(w => w.ToString("yyyy-MM-dd")).ToList(),
            wards = rows.GroupBy(r => r.Ward).OrderByDescending(g => g.Count()).Select(g => new
            {
                ward = g.Key, total = g.Count(),
                counts = weeks.Select(w => g.Count(r => Week(r.At) == w)).ToList(),
                phenotypes = g.GroupBy(r => r.Phenotype).Select(p => new { phenotype = p.Key, label = EpiPhenotypes.Label(p.Key), n = p.Count() }).OrderByDescending(p => p.n).ToList()
            }).ToList()
        };
    }

    public async Task<object> IsolatesAsync(string id)
    {
        var s = await _db.EpiSignals.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Сигнал", id);
        var ids = s.IsolateIdList;
        var isolates = await _db.Isolates.AsNoTracking().Include(i => i.Organism).Include(i => i.Culture).ThenInclude(c => c!.Order).ThenInclude(o => o!.Patient)
            .Where(i => ids.Contains(i.Id)).ToListAsync();
        return isolates.OrderBy(i => i.Culture!.SpecimenTakenAt ?? i.Culture.IncubationStart).Select(i => new
        {
            isolateId = i.Id, cultureId = i.CultureOrderId, orderNumber = i.Culture!.Order?.OrderNumber, patient = i.Culture.Order?.Patient?.Caption, at = i.Culture.SpecimenTakenAt ?? i.Culture.IncubationStart,
            specimen = AntibiogramService.SpecimenOf(i.Culture), organism = i.Organism?.LatinName, phenotypes = (i.ResistancePhenotypes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
        }).ToList();
    }

    public async Task<object> SetStatusAsync(string id, EpiStatusRequest req)
    {
        var s = await _db.EpiSignals.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Сигнал", id);
        var status = (req.Status ?? "").Trim().ToUpperInvariant();
        if (!EpiSignalStatuses.All.Contains(status)) throw ValidationException.Field("status", "Статус: NEW, REVIEWED або CLOSED");
        if (s.Status == EpiSignalStatuses.Closed && status != EpiSignalStatuses.Closed) throw new ConflictException("Закритий сигнал не відкривається повторно") { Code = "EPI_SIGNAL_CLOSED" };
        var now = DateTime.UtcNow;
        var actor = string.IsNullOrWhiteSpace(_current.EmployeeId) ? null : _current.EmployeeId;
        if (status == EpiSignalStatuses.Reviewed && s.ReviewedAt == null) { s.ReviewedAt = now; s.ReviewedById = actor; }
        if (status == EpiSignalStatuses.Closed)
        {
            if (string.IsNullOrWhiteSpace(req.Note) && string.IsNullOrWhiteSpace(s.Note)) throw ValidationException.Field("note", "Вкажіть висновок для закриття сигналу");
            s.ReviewedAt ??= now; s.ReviewedById ??= actor; s.ClosedAt = now; s.ClosedById = actor;
        }
        if (!string.IsNullOrWhiteSpace(req.Note)) s.Note = req.Note.Trim().Length > 1024 ? req.Note.Trim()[..1024] : req.Note.Trim();
        s.Status = status;
        await _db.SaveChangesAsync();
        return new { s.Id, s.Status, statusLabel = EpiSignalStatuses.Label(s.Status), s.ReviewedAt, s.ClosedAt, s.Note };
    }
}
