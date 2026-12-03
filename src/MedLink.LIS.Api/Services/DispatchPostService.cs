// Диспетчерський пост (FR-TND-015): екран оперативного контролю лабораторії.
// Панелі: етапи направлень і проб, прострочені за TAT, CITO, аналізатори й коннектори, черги підрозділів, відкриті критичні значення, електронна черга.
// Склад панелей, пороги й інтервал автооновлення налаштовує адміністратор (lab_dispatch_panel, lab_dispatch_settings); без налаштувань — типові значення.
// Видимість даних відповідає правам співробітника: підрозділи-відділення (DivisionContext) і підрозділи лабораторії (AccessControlService).
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class DispatchPanelRequest
{
    public string Code { get; set; } = "";
    public string? Title { get; set; }
    public bool? IsEnabled { get; set; }
    public int? DisplayOrder { get; set; }
    public int? WarnMinutes { get; set; }
    public int? CritMinutes { get; set; }
    public int? MaxRows { get; set; }
}

public sealed class DispatchConfigRequest
{
    public int? RefreshSeconds { get; set; }
    public int? DefaultSlaHours { get; set; }
    public int? CitoSlaHours { get; set; }
    public List<DispatchPanelRequest>? Panels { get; set; }
}

public sealed class DispatchPostService
{
    public const int MinRefreshSeconds = 10, MaxRefreshSeconds = 60;
    private const string AuditEntity = "lab_dispatch_panel";
    private static readonly string[] ActiveOrderStatuses =
    {
        OrderStatuses.New, OrderStatuses.Collected, OrderStatuses.InTransit, OrderStatuses.Received, OrderStatuses.InProgress, OrderStatuses.PartiallyCompleted
    };
    private static readonly string[] OpenTestStatuses = { OrderTestStatuses.Pending, OrderTestStatuses.InAnalysis, OrderTestStatuses.Rerun };

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly AccessControlService _access;
    private readonly ConnectorService _connectors;

    public DispatchPostService(LisDbContext db, IAuditService audit, AccessControlService access, ConnectorService connectors)
    {
        _db = db; _audit = audit; _access = access; _connectors = connectors;
    }

    // ------------------------------------------------------------------ налаштування

    private sealed record PanelConfig(string Code, string Title, string DefaultTitle, bool IsEnabled, int DisplayOrder, int WarnMinutes, int CritMinutes, int MaxRows);

    private async Task<LabDispatchSettings> SettingsAsync(bool tracked = false)
    {
        var q = tracked ? _db.DispatchSettings : _db.DispatchSettings.AsNoTracking();
        return await q.OrderBy(s => s.CreatedOn).FirstOrDefaultAsync() ?? new LabDispatchSettings();
    }

    private async Task<List<PanelConfig>> PanelsAsync()
    {
        var rows = await _db.DispatchPanels.AsNoTracking().Where(p => p.RecordState != RecordStates.Deleted).ToListAsync();
        var list = new List<PanelConfig>();
        for (var i = 0; i < DispatchPanels.All.Length; i++)
        {
            var code = DispatchPanels.All[i];
            var row = rows.FirstOrDefault(r => r.Code == code);
            var (warn, crit) = DispatchPanels.DefaultThresholds(code);
            list.Add(row == null
                ? new PanelConfig(code, DispatchPanels.Title(code), DispatchPanels.Title(code), true, i * 10, warn, crit, 20)
                : new PanelConfig(code, string.IsNullOrWhiteSpace(row.Title) ? DispatchPanels.Title(code) : row.Title!, DispatchPanels.Title(code), row.IsEnabled, row.DisplayOrder, row.WarnMinutes, row.CritMinutes, row.MaxRows));
        }
        return list.OrderBy(p => p.DisplayOrder).ThenBy(p => Array.IndexOf(DispatchPanels.All, p.Code)).ToList();
    }

    public async Task<object> ConfigAsync()
    {
        var s = await SettingsAsync();
        return new
        {
            refreshSeconds = s.RefreshSeconds, defaultSlaHours = s.DefaultSlaHours, citoSlaHours = s.CitoSlaHours,
            minRefreshSeconds = MinRefreshSeconds, maxRefreshSeconds = MaxRefreshSeconds,
            panels = (await PanelsAsync()).Select(p => new { p.Code, p.Title, p.DefaultTitle, p.IsEnabled, p.DisplayOrder, p.WarnMinutes, p.CritMinutes, p.MaxRows })
        };
    }

    public async Task<object> SaveConfigAsync(DispatchConfigRequest req)
    {
        if (req.RefreshSeconds is < MinRefreshSeconds or > MaxRefreshSeconds)
            throw ValidationException.Field("refreshSeconds", $"Інтервал автооновлення — від {MinRefreshSeconds} до {MaxRefreshSeconds} с (вимога: зміни видно не пізніше ніж за хвилину)");
        if (req.DefaultSlaHours is < 1 or > 720) throw ValidationException.Field("defaultSlaHours", "Строк виконання за замовчуванням — від 1 до 720 год");
        if (req.CitoSlaHours is < 1 or > 72) throw ValidationException.Field("citoSlaHours", "Строк виконання CITO — від 1 до 72 год");
        var before = await ConfigAsync();
        if (req.RefreshSeconds != null || req.DefaultSlaHours != null || req.CitoSlaHours != null)
        {
            var existing = await _db.DispatchSettings.OrderBy(x => x.CreatedOn).FirstOrDefaultAsync();
            var s = existing ?? _db.DispatchSettings.Add(new LabDispatchSettings()).Entity;
            if (req.RefreshSeconds != null) s.RefreshSeconds = req.RefreshSeconds.Value;
            if (req.DefaultSlaHours != null) s.DefaultSlaHours = req.DefaultSlaHours.Value;
            if (req.CitoSlaHours != null) s.CitoSlaHours = req.CitoSlaHours.Value;
        }
        if (req.Panels != null)
        {
            var rows = await _db.DispatchPanels.ToListAsync();
            var current = await PanelsAsync();
            foreach (var p in req.Panels)
            {
                var code = (p.Code ?? "").Trim().ToUpperInvariant();
                if (!DispatchPanels.All.Contains(code)) throw ValidationException.Field("panels", $"Невідома панель «{p.Code}». Доступні: {string.Join(", ", DispatchPanels.All)}");
                var cfg = current.First(c => c.Code == code);
                var warn = p.WarnMinutes ?? cfg.WarnMinutes;
                var crit = p.CritMinutes ?? cfg.CritMinutes;
                if (warn < 0 || crit < 0 || warn > 10080 || crit > 10080) throw ValidationException.Field("panels", $"Панель {code}: пороги — від 0 до 10080 хв");
                if (crit < warn) throw ValidationException.Field("panels", $"Панель {code}: поріг «критично» не може бути меншим за поріг «увага»");
                var maxRows = p.MaxRows ?? cfg.MaxRows;
                if (maxRows is < 1 or > 200) throw ValidationException.Field("panels", $"Панель {code}: рядків — від 1 до 200");
                var row = rows.FirstOrDefault(r => r.Code == code) ?? _db.DispatchPanels.Add(new LabDispatchPanel { Code = code }).Entity;
                row.Title = p.Title != null ? (string.IsNullOrWhiteSpace(p.Title) ? null : p.Title.Trim()) : (row.Title ?? (cfg.Title == cfg.DefaultTitle ? null : cfg.Title));
                row.IsEnabled = p.IsEnabled ?? cfg.IsEnabled;
                row.DisplayOrder = p.DisplayOrder ?? cfg.DisplayOrder;
                row.WarnMinutes = warn; row.CritMinutes = crit; row.MaxRows = maxRows;
            }
        }
        await _db.SaveChangesAsync();
        var after = await ConfigAsync();
        _audit.Log("DISPATCH_CONFIG", AuditEntity, null, before, after);
        await _db.SaveChangesAsync();
        return after;
    }

    // ------------------------------------------------------------------ табло

    private static string Severity(double minutes, int warn, int crit) => minutes >= crit ? "crit" : minutes >= warn ? "warn" : "ok";

    private static string StageLabel(string status) => status switch
    {
        OrderStatuses.New => "Зареєстровано", OrderStatuses.Collected => "Забрано", OrderStatuses.InTransit => "В дорозі", OrderStatuses.Received => "Прийнято",
        OrderStatuses.InProgress => "В роботі", OrderStatuses.PartiallyCompleted => "В роботі (частково готово)", OrderStatuses.Completed => "Готово", _ => status
    };

    private sealed record OrderRow(string Id, string Number, DateTime At, string Status, bool Cito, string? Patient, string? Department, int? ProfileHours, int? TestHours, DateTime? PlannedReady);

    /// <summary>Табло диспетчера: усі увімкнені панелі за один запит (дані — станом на зараз).</summary>
    public async Task<object> BoardAsync()
    {
        var now = DateTime.UtcNow;
        var settings = await SettingsAsync();
        var panels = (await PanelsAsync()).Where(p => p.IsEnabled).ToList();
        PanelConfig Cfg(string code) => (panels.FirstOrDefault(p => p.Code == code) ?? new PanelConfig(code, DispatchPanels.Title(code), DispatchPanels.Title(code), true, 0, DispatchPanels.DefaultThresholds(code).Warn, DispatchPanels.DefaultThresholds(code).Crit, 20));
        var overdueCfg = Cfg(DispatchPanels.Overdue);

        // відкриті направлення з урахуванням підрозділів співробітника (відділення — глобальний фільтр запитів, підрозділи лабораторії — нижче)
        var ordersQuery = _db.Orders.AsNoTracking().Where(o => o.RecordState != RecordStates.Deleted && o.LabDepartment == null && (ActiveOrderStatuses.Contains(o.Status) || o.Status == OrderStatuses.Completed));
        var allowedSections = await _access.AllowedSectionIdsAsync();
        if (allowedSections != null)
        {
            var ids = allowedSections.ToList();
            ordersQuery = ordersQuery.Where(o => o.Tests.Any(t => t.Test != null && t.Test.LabSectionId != null && ids.Contains(t.Test.LabSectionId)));
        }
        var orders = await ordersQuery.Select(o => new OrderRow(o.Id, o.OrderNumber, o.OrderDatetime, o.Status, o.IsUrgentCito,
                o.IsAnonymous ? "Анонімно " + o.AnonymousCode : o.Patient != null ? o.Patient.Caption : null,
                o.RequestingDepartmentName ?? (o.Department != null ? o.Department.Name : null),
                o.Tests.Where(t => t.Profile != null).Select(t => (int?)t.Profile!.TurnaroundHours).Min(),
                o.Tests.Where(t => t.Test != null && t.Test.TurnaroundHours != null).Select(t => t.Test!.TurnaroundHours).Max(),
                o.Tests.Where(t => t.PlannedReadyAt != null).Select(t => t.PlannedReadyAt).Max())).ToListAsync();

        // строк: планова готовність найпізнішого дослідження (з урахуванням календаря, днів постановки й CITO); без неї — строк профілю чи показника з довідника, інакше типовий із налаштувань
        DateTime DueOf(OrderRow o) => o.PlannedReady ?? o.At.AddHours(o.Cito ? Math.Min(o.ProfileHours ?? o.TestHours ?? settings.CitoSlaHours, settings.CitoSlaHours) : o.ProfileHours ?? o.TestHours ?? settings.DefaultSlaHours);
        var inWork = orders.Where(o => o.Status != OrderStatuses.Completed).ToList();
        var overdueOrders = inWork.Select(o => new { o, over = (now - DueOf(o)).TotalMinutes }).Where(x => x.over > overdueCfg.WarnMinutes).OrderByDescending(x => x.over).ToList();
        var overdueIds = overdueOrders.Select(x => x.o.Id).ToHashSet();
        var citoOrders = inWork.Where(o => o.Cito).OrderBy(o => o.At).ToList();

        var result = new List<object>();
        foreach (var p in panels)
        {
            switch (p.Code)
            {
                case DispatchPanels.Stages:
                    result.Add(await StagesAsync(p, orders, now));
                    break;
                case DispatchPanels.Overdue:
                    result.Add(new
                    {
                        p.Code, p.Title, severity = overdueOrders.Count == 0 ? "ok" : overdueOrders.Max(x => x.over) >= p.CritMinutes ? "crit" : "warn", count = overdueOrders.Count,
                        items = overdueOrders.Take(p.MaxRows).Select(x => new
                        {
                            orderId = x.o.Id, orderNumber = x.o.Number, patientName = x.o.Patient, department = x.o.Department, isCito = x.o.Cito, status = x.o.Status, statusLabel = StageLabel(x.o.Status),
                            registeredAt = x.o.At, dueAt = DueOf(x.o), overdueMinutes = (int)Math.Round(x.over), severity = Severity(x.over, p.WarnMinutes, p.CritMinutes)
                        })
                    });
                    break;
                case DispatchPanels.Cito:
                    result.Add(new
                    {
                        p.Code, p.Title, severity = citoOrders.Count == 0 ? "ok" : Severity(citoOrders.Max(o => (now - o.At).TotalMinutes), p.WarnMinutes, p.CritMinutes), count = citoOrders.Count,
                        items = citoOrders.Take(p.MaxRows).Select(o => new
                        {
                            orderId = o.Id, orderNumber = o.Number, patientName = o.Patient, department = o.Department, status = o.Status, statusLabel = StageLabel(o.Status), registeredAt = o.At,
                            ageMinutes = (int)(now - o.At).TotalMinutes, overdue = overdueIds.Contains(o.Id), severity = Severity((now - o.At).TotalMinutes, p.WarnMinutes, p.CritMinutes)
                        })
                    });
                    break;
                case DispatchPanels.Analyzers:
                    result.Add(await AnalyzersAsync(p, now));
                    break;
                case DispatchPanels.Sections:
                    result.Add(await SectionsAsync(p, now, allowedSections, overdueIds));
                    break;
                case DispatchPanels.Criticals:
                    result.Add(await CriticalsAsync(p, now));
                    break;
                case DispatchPanels.Queue:
                    result.Add(await QueueAsync(p, now));
                    break;
            }
        }
        return new
        {
            generatedAt = now, refreshSeconds = settings.RefreshSeconds,
            summary = new { openOrders = inWork.Count, overdue = overdueOrders.Count, cito = citoOrders.Count },
            panels = result
        };
    }

    private async Task<object> StagesAsync(PanelConfig p, List<OrderRow> orders, DateTime now)
    {
        // «В роботі» об'єднує IN_PROGRESS і PARTIALLY_COMPLETED
        var rows = new[] { OrderStatuses.New, OrderStatuses.Collected, OrderStatuses.InTransit, OrderStatuses.Received, OrderStatuses.InProgress, OrderStatuses.Completed }.Select(code =>
        {
            var inStage = orders.Where(o => code == OrderStatuses.InProgress ? o.Status is OrderStatuses.InProgress or OrderStatuses.PartiallyCompleted : o.Status == code).ToList();
            var stuck = inStage.Count(o => (now - o.At).TotalMinutes >= p.WarnMinutes);
            return new { stage = code, label = StageLabel(code), orders = inStage.Count, cito = inStage.Count(o => o.Cito), stuck, severity = code != OrderStatuses.Completed && inStage.Any(o => (now - o.At).TotalMinutes >= p.CritMinutes) ? "crit" : stuck > 0 && code != OrderStatuses.Completed ? "warn" : "ok" };
        }).ToList();
        var orderIds = orders.Select(o => o.Id).ToList();
        var samples = (await _db.Samples.AsNoTracking().Where(s => s.RecordState != RecordStates.Deleted && orderIds.Contains(s.OrderId)).GroupBy(s => s.Status).Select(g => new { status = g.Key, count = g.Count() }).ToListAsync())
            .OrderBy(s => Array.IndexOf(new[] { SampleStatuses.Pending, SampleStatuses.Collected, SampleStatuses.InTransit, SampleStatuses.Received, SampleStatuses.Processing, SampleStatuses.Stored, SampleStatuses.Rejected }, s.status)).ToList();
        return new { p.Code, p.Title, severity = rows.Any(r => r.severity == "crit") ? "crit" : rows.Any(r => r.severity == "warn") ? "warn" : "ok", stages = rows, samples };
    }

    private async Task<object> AnalyzersAsync(PanelConfig p, DateTime now)
    {
        var analyzers = await _db.Analyzers.AsNoTracking().Where(a => a.RecordState != RecordStates.Deleted && a.IsActive).OrderBy(a => a.Name).ToListAsync();
        var lockouts = await _db.Lockouts.AsNoTracking().Where(l => l.ResolvedAt == null).Select(l => l.AnalyzerId).ToListAsync();
        var queued = (await _db.OrderTests.AsNoTracking().Where(t => t.AssignedAnalyzerId != null && OpenTestStatuses.Contains(t.Status)).GroupBy(t => t.AssignedAnalyzerId!).Select(g => new { id = g.Key, count = g.Count() }).ToListAsync())
            .ToDictionary(x => x.id, x => x.count);
        var analyzerRows = analyzers.Select(a =>
        {
            var offline = !a.IsOnline && a.Kind != AnalyzerKinds.Manual;
            var offlineMinutes = offline ? (now - (a.OfflineSince ?? a.LastMessageAt ?? now)).TotalMinutes : 0;
            var locked = lockouts.Count(l => l == a.Id);
            var sev = a.ServiceStatus != AnalyzerServiceStatuses.Active ? "warn" : locked > 0 ? "crit" : offline ? Severity(offlineMinutes, p.WarnMinutes, p.CritMinutes) : "ok";
            return new { a.Id, a.Code, a.Name, a.Kind, a.IsOnline, a.ServiceStatus, a.LastMessageAt, a.LastError, offlineMinutes = (int)offlineMinutes, lockouts = locked, queue = queued.GetValueOrDefault(a.Id), severity = sev };
        }).ToList();
        var connectors = await _db.Connectors.AsNoTracking().Where(c => c.RecordState != RecordStates.Deleted && (c.Status == Domain.LisStateMachine.ConnectorActive || c.Status == Domain.LisStateMachine.ConnectorOffline)).OrderBy(c => c.Name).ToListAsync();
        var connectorRows = connectors.Select(c =>
        {
            var online = c.LastHeartbeatAt.HasValue && (now - c.LastHeartbeatAt.Value).TotalSeconds < c.HeartbeatIntervalSec * 3;
            var silent = c.LastHeartbeatAt.HasValue ? (now - c.LastHeartbeatAt.Value).TotalMinutes : double.MaxValue;
            return new { c.Id, c.Name, c.Version, isOnline = online, c.LastHeartbeatAt, c.BufferedCount, versionOutdated = _connectors.IsOutdated(c.Version), severity = online ? "ok" : Severity(silent == double.MaxValue ? p.CritMinutes : silent, p.WarnMinutes, p.CritMinutes) };
        }).ToList();
        var all = analyzerRows.Select(a => a.severity).Concat(connectorRows.Select(c => c.severity)).ToList();
        return new
        {
            p.Code, p.Title, severity = all.Contains("crit") ? "crit" : all.Contains("warn") ? "warn" : "ok",
            analyzersTotal = analyzerRows.Count, analyzersOnline = analyzerRows.Count(a => a.IsOnline || a.Kind == AnalyzerKinds.Manual), connectorsTotal = connectorRows.Count, connectorsOnline = connectorRows.Count(c => c.isOnline),
            analyzers = analyzerRows.OrderByDescending(a => a.severity == "crit").ThenByDescending(a => a.severity == "warn").Take(p.MaxRows), connectors = connectorRows.OrderBy(c => c.isOnline).Take(p.MaxRows)
        };
    }

    private async Task<object> SectionsAsync(PanelConfig p, DateTime now, IReadOnlySet<string>? allowed, HashSet<string> overdueOrderIds)
    {
        var sections = await _db.Sections.AsNoTracking().Where(s => s.RecordState != RecordStates.Deleted && s.IsActive).OrderBy(s => s.Code).Select(s => new { s.Id, s.Code, s.Name }).ToListAsync();
        if (allowed != null) sections = sections.Where(s => allowed.Contains(s.Id)).ToList();
        var open = await _db.OrderTests.AsNoTracking()
            .Where(t => t.RecordState != RecordStates.Deleted && OpenTestStatuses.Contains(t.Status) && t.Test != null && t.Test.LabSectionId != null
                        && (t.Order!.Status == OrderStatuses.Received || t.Order.Status == OrderStatuses.InProgress || t.Order.Status == OrderStatuses.PartiallyCompleted))
            .Select(t => new { SectionId = t.Test!.LabSectionId!, t.OrderId, t.Order!.IsUrgentCito, Since = t.Sample != null && t.Sample.ReceivedAt != null ? t.Sample.ReceivedAt : t.Order.OrderDatetime })
            .ToListAsync();
        var rows = sections.Select(s =>
        {
            var mine = open.Where(t => t.SectionId == s.Id).ToList();
            var oldest = mine.Count == 0 ? 0 : mine.Max(t => (now - t.Since!.Value).TotalMinutes);
            return new
            {
                sectionId = s.Id, s.Code, s.Name, tests = mine.Count, orders = mine.Select(t => t.OrderId).Distinct().Count(), cito = mine.Where(t => t.IsUrgentCito).Select(t => t.OrderId).Distinct().Count(),
                overdueOrders = mine.Select(t => t.OrderId).Distinct().Count(id => overdueOrderIds.Contains(id)), oldestWaitMinutes = (int)oldest, severity = mine.Count == 0 ? "ok" : Severity(oldest, p.WarnMinutes, p.CritMinutes)
            };
        }).OrderByDescending(r => r.tests).ToList();
        return new { p.Code, p.Title, severity = rows.Any(r => r.severity == "crit") ? "crit" : rows.Any(r => r.severity == "warn") ? "warn" : "ok", items = rows.Take(p.MaxRows) };
    }

    private async Task<object> CriticalsAsync(PanelConfig p, DateTime now)
    {
        var alerts = await _db.CriticalAlerts.AsNoTracking().Where(a => a.RecordState != RecordStates.Deleted && (a.Status == CriticalAlertStatuses.Open || a.Status == CriticalAlertStatuses.Escalated))
            .OrderBy(a => a.DetectedAt).ToListAsync();
        var orderIds = alerts.Select(a => a.OrderId).Distinct().ToList();
        var numbers = await _db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).Select(o => new { o.Id, o.OrderNumber }).ToDictionaryAsync(o => o.Id, o => o.OrderNumber);
        // сповіщення, що стосуються недоступних співробітнику відділень, не показуються (замовлення відфільтровано глобальним фільтром)
        alerts = alerts.Where(a => numbers.ContainsKey(a.OrderId)).ToList();
        var testCodes = alerts.Select(a => a.TestCode).Distinct().ToList();
        var testNames = await _db.Tests.AsNoTracking().Where(t => testCodes.Contains(t.Code)).Select(t => new { t.Code, t.Name }).ToListAsync();
        var testNameByCode = testNames.GroupBy(t => t.Code).ToDictionary(g => g.Key, g => g.First().Name);
        return new
        {
            p.Code, p.Title, count = alerts.Count, severity = alerts.Count == 0 ? "ok" : Severity(alerts.Max(a => (now - a.DetectedAt).TotalMinutes), p.WarnMinutes, p.CritMinutes),
            items = alerts.Take(p.MaxRows).Select(a => new
            {
                alertId = a.Id, a.OrderId, orderNumber = numbers.GetValueOrDefault(a.OrderId), a.TestCode, testName = testNameByCode.GetValueOrDefault(a.TestCode), a.Flag, a.Status, statusLabel = CriticalAlertStatuses.Label(a.Status), a.DetectedAt,
                ageMinutes = (int)(now - a.DetectedAt).TotalMinutes, a.DoctorName, a.DoctorNotifiedAt, a.EscalatedAt, a.EscalateAt, severity = Severity((now - a.DetectedAt).TotalMinutes, p.WarnMinutes, p.CritMinutes)
            })
        };
    }

    private async Task<object> QueueAsync(PanelConfig p, DateTime now)
    {
        var day = now.ToString("yyyy-MM-dd");
        var services = await _db.QueueServices.AsNoTracking().Where(s => s.RecordState != RecordStates.Deleted && s.IsActive).OrderBy(s => s.SortOrder).ToListAsync();
        var waiting = await _db.QueueTickets.AsNoTracking().Where(t => t.RecordState != RecordStates.Deleted && t.QueueDay == day && (t.Status == QueueTicketStatuses.Waiting || t.Status == QueueTicketStatuses.Called))
            .Select(t => new { t.ServiceId, t.Status, Since = t.WaitingSince ?? t.IssuedAt, t.Priority }).ToListAsync();
        var rows = services.Select(s =>
        {
            var mine = waiting.Where(t => t.ServiceId == s.Id).ToList();
            var oldest = mine.Count == 0 ? 0 : mine.Max(t => (now - t.Since).TotalMinutes);
            var sev = mine.Count == 0 ? "ok" : oldest >= Math.Max(s.SlaMinutes, p.CritMinutes) ? "crit" : oldest >= p.WarnMinutes ? "warn" : "ok";
            return new { serviceId = s.Id, s.Code, s.Name, waiting = mine.Count(t => t.Status == QueueTicketStatuses.Waiting), called = mine.Count(t => t.Status == QueueTicketStatuses.Called), cito = mine.Count(t => t.Priority == QueuePriorities.Cito), oldestWaitMinutes = (int)oldest, slaMinutes = s.SlaMinutes, severity = sev };
        }).ToList();
        return new { p.Code, p.Title, severity = rows.Any(r => r.severity == "crit") ? "crit" : rows.Any(r => r.severity == "warn") ? "warn" : "ok", items = rows.Take(p.MaxRows) };
    }
}
