using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed record RoutingCandidate(string AnalyzerId, string Name, string Kind, int Priority, int Queue, int AvgTatMinutes, bool Available, string? Reason, bool Online);

public sealed class RoutingService
{
    public static readonly string[] QueueStatuses = { OrderTestStatuses.Pending, OrderTestStatuses.Rerun, OrderTestStatuses.InAnalysis };
    private static readonly string[] MovableStatuses = { OrderTestStatuses.Pending, OrderTestStatuses.Rerun };
    private static readonly string[] UnroutedSections = { "MICRO", "PATH", "CYTO" };
    public const int SeparateIndicatorPriority = 10;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;

    public RoutingService(LisDbContext db, IAuditService audit, ICurrentEmployee current) { _db = db; _audit = audit; _current = current; }

    public sealed class Snapshot
    {
        public Dictionary<string, LabAnalyzer> Analyzers { get; init; } = new();
        public ILookup<string, LabAnalyzerParameterMap> ParamsByTest { get; init; } = null!;
        public Dictionary<(string AnalyzerId, string ProfileId), LabAnalyzerService> Services { get; init; } = new();
        public HashSet<(string AnalyzerId, string? TestCode)> Lockouts { get; init; } = new();
        public Dictionary<string, int> Queue { get; init; } = new();
        public LabSettings Settings { get; init; } = new();
        public DateTime Now { get; init; } = DateTime.UtcNow;
        /// <summary>Коди показників з активним маршрутом send-out до зовнішньої лабораторії (готовність FR-MIS-014, FR-SVA-008).</summary>
        public HashSet<string> SendOutTests { get; init; } = new(StringComparer.OrdinalIgnoreCase);

        public bool IsLocked(string analyzerId, string testCode) => Lockouts.Contains((analyzerId, testCode)) || Lockouts.Contains((analyzerId, null));

        public bool IsLongOffline(LabAnalyzer a)
        {
            if (a.IsOnline || a.Kind == AnalyzerKinds.Manual || a.OfflineSince == null) return false;
            return (Now - a.OfflineSince.Value).TotalMinutes > Settings.RerouteOnOfflineMinutes;
        }
    }

    public async Task<Snapshot> SnapshotAsync()
    {
        var analyzers = await _db.Analyzers.AsNoTracking().Where(a => a.IsActive && a.RecordState != RecordStates.Deleted && a.ServiceStatus != AnalyzerServiceStatuses.Retired && a.ServiceStatus != AnalyzerServiceStatuses.WrittenOff).ToListAsync();
        var ids = analyzers.Select(a => a.Id).ToList();
        var parms = await _db.AnalyzerParameters.AsNoTracking().Where(p => ids.Contains(p.AnalyzerId) && p.IsEnabled).ToListAsync();
        var services = await _db.AnalyzerServices.AsNoTracking().Where(s => ids.Contains(s.AnalyzerId)).ToListAsync();
        var locks = await _db.Lockouts.AsNoTracking().Where(l => l.ResolvedAt == null && l.Mode != QcEnforcementModes.Warn).Select(l => new { l.AnalyzerId, l.TestCode }).ToListAsync();
        var queue = await _db.OrderTests.AsNoTracking().Where(t => t.AssignedAnalyzerId != null && QueueStatuses.Contains(t.Status))
            .GroupBy(t => t.AssignedAnalyzerId!).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var sendOut = await _db.PerformerTests.AsNoTracking()
            .Where(p => p.IsActive && p.Performer!.IsActive && p.Performer.Kind == PerformerKinds.External && p.Performer.RecordState != RecordStates.Deleted && p.Test != null)
            .Select(p => p.Test!.Code).Distinct().ToListAsync();
        return new Snapshot
        {
            Analyzers = analyzers.ToDictionary(a => a.Id),
            ParamsByTest = parms.ToLookup(p => p.TestCode),
            Services = services.GroupBy(s => (s.AnalyzerId, s.ProfileId)).ToDictionary(g => g.Key, g => g.First()),
            Lockouts = locks.Select(l => (l.AnalyzerId, l.TestCode)).ToHashSet(),
            Queue = queue,
            Settings = await _db.Settings.AsNoTracking().FirstOrDefaultAsync() ?? new LabSettings(),
            SendOutTests = sendOut.ToHashSet(StringComparer.OrdinalIgnoreCase)
        };
    }

    public static List<RoutingCandidate> Candidates(Snapshot s, string testCode, string? profileId)
    {
        var list = new List<RoutingCandidate>();
        foreach (var p in s.ParamsByTest[testCode])
        {
            if (!s.Analyzers.TryGetValue(p.AnalyzerId, out var a)) continue;
            int priority;
            if (profileId != null && s.Services.TryGetValue((a.Id, profileId), out var svc))
            {
                if (!svc.IsEnabled) continue;
                priority = p.Priority ?? svc.Priority;
            }
            else priority = p.Priority ?? SeparateIndicatorPriority;
            string? reason = null;
            if (a.ServiceStatus == AnalyzerServiceStatuses.Maintenance) reason = "технічне обслуговування";
            else if (a.ServiceStatus == AnalyzerServiceStatuses.Repair) reason = "ремонт";
            else if (s.IsLocked(a.Id, testCode)) reason = "блокування ВКЯ";
            else if (s.IsLongOffline(a)) reason = "немає зв'язку";
            list.Add(new RoutingCandidate(a.Id, a.Name, a.Kind, priority, s.Queue.GetValueOrDefault(a.Id), a.AvgTatMinutes, reason == null, reason, a.IsOnline || a.Kind == AnalyzerKinds.Manual));
        }
        return list.GroupBy(c => c.AnalyzerId).Select(g => g.OrderBy(c => c.Priority).First())
            .OrderBy(c => c.Priority).ThenBy(c => c.Queue).ThenBy(c => c.Name).ToList();
    }

    public static (double, double, double) Key(RoutingCandidate c, string strategy, bool cito)
    {
        double load = c.Queue * Math.Max(1, c.AvgTatMinutes);
        if (cito) return (c.AvgTatMinutes, c.Priority, load);
        return strategy switch
        {
            "PRIORITY" => (c.Priority, 0, 0),
            "LEAST_LOAD" => (load, c.Priority, 0),
            _ => (c.Priority, c.Queue, 0)
        };
    }

    private static bool IsLive(RoutingCandidate c) => c.Online && c.Kind != AnalyzerKinds.Manual;

    public static Dictionary<string, RoutingCandidate?> Assign(Snapshot s, IReadOnlyList<string> testCodes, string? profileId, bool cito)
    {
        var strategy = s.Settings.RoutingStrategy;
        var byTest = testCodes.Distinct().ToDictionary(c => c, c => Candidates(s, c, profileId).Where(x => x.Available).ToList());
        var analyzers = byTest.SelectMany(kv => kv.Value.Select(c => (Code: kv.Key, Cand: c))).GroupBy(x => x.Cand.AnalyzerId)
            .Select(g => new { Id = g.Key, Cover = g.Select(x => x.Code).Distinct().Count(), Best = g.Select(x => x.Cand).OrderBy(x => Key(x, strategy, cito)).First() }).ToList();
        var result = new Dictionary<string, RoutingCandidate?>();
        // Прилад на зв'язку (не ручна постановка) має перевагу над приладом без зв'язку, навіть якщо той виконує всю пробу:
        // інакше проба потрапляє в чергу приладу, який її не отримає.
        var anyLive = analyzers.Any(a => IsLive(a.Best));
        var whole = analyzers.Where(a => a.Cover == byTest.Count && (!anyLive || IsLive(a.Best))).OrderBy(a => Key(a.Best, strategy, cito)).FirstOrDefault();
        foreach (var (code, cands) in byTest)
        {
            if (whole != null) { result[code] = cands.First(c => c.AnalyzerId == whole.Id); continue; }
            var pick = cands.OrderByDescending(c => anyLive && c.Online).ThenByDescending(c => analyzers.First(a => a.Id == c.AnalyzerId).Cover).ThenBy(c => Key(c, strategy, cito)).FirstOrDefault();
            result[code] = pick;
        }
        return result;
    }

    public async Task RouteAsync(LabOrder order, IEnumerable<LabOrderTest> tests, bool propose, Snapshot? snapshot = null)
    {
        var list = tests.ToList();
        if (list.Count == 0) return;
        var s = snapshot ?? await SnapshotAsync();
        var sectionCodes = await _db.Sections.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Code);
        var formulas = await _db.Tests.AsNoTracking().Where(t => t.Formula != null && t.Formula != "").Select(t => t.Id).ToListAsync();
        var now = DateTime.UtcNow;
        foreach (var group in list.GroupBy(t => (t.SampleId, t.ProfileId, t.OrderItemId)))
        {
            var routable = new List<LabOrderTest>();
            foreach (var t in group)
            {
                if (t.PerformerId != null) { t.RoutingStatus = RoutingStatuses.SendOut; continue; }
                var section = t.Test?.LabSectionId == null ? null : sectionCodes.GetValueOrDefault(t.Test.LabSectionId);
                if (section != null && UnroutedSections.Contains(section)) continue;
                if (formulas.Contains(t.TestId)) continue;
                routable.Add(t);
            }
            if (routable.Count == 0) continue;
            var assigned = Assign(s, routable.Select(t => t.TestCode).ToList(), group.Key.ProfileId, order.IsUrgentCito);
            var split = assigned.Values.Where(v => v != null).Select(v => v!.AnalyzerId).Distinct().Count() > 1;
            foreach (var t in routable)
            {
                var pick = assigned[t.TestCode];
                var candidates = Candidates(s, t.TestCode, t.ProfileId);
                if (pick == null)
                {
                    t.RoutingStatus = RoutingStatuses.NoEquipment;
                    t.AssignedAnalyzerId = null;
                }
                else
                {
                    t.AssignedAnalyzerId = pick.AnalyzerId;
                    t.RoutingStatus = propose ? RoutingStatuses.Proposed : RoutingStatuses.Routed;
                    t.RoutedBy = "AUTO";
                    t.EnqueuedOn = propose ? null : now;
                    s.Queue[pick.AnalyzerId] = s.Queue.GetValueOrDefault(pick.AnalyzerId) + 1;
                }
                _db.RoutingLog.Add(new LabRoutingLog
                {
                    OrderTestId = t.Id, OrderId = order.Id, TestCode = t.TestCode, Event = propose ? RoutingEvents.Propose : RoutingEvents.Route,
                    CandidatesJson = JsonSerializer.Serialize(candidates.Select(c => new { c.AnalyzerId, c.Name, c.Priority, c.Queue, c.AvgTatMinutes, c.Available, c.Reason }), Json),
                    AnalyzerId = pick?.AnalyzerId, Rule = order.IsUrgentCito ? "CITO_MIN_TAT" : s.Settings.RoutingStrategy,
                    Reason = pick == null ? "Жоден прилад не виконує показник (або всі недоступні)" : split ? "Показники проби розподілено між приладами" : null,
                    ActorId = _current.EmployeeId, At = now
                });
            }
        }
    }

    /// <summary>
    /// Зміна приладу для показника (E1): у черзі (PENDING/RERUN) і в роботі (IN_ANALYSIS без результату — прилад зламався посеред серії;
    /// показник повертається в чергу нового приладу). allowAny — дозволити активний прилад поза відповідністю «послуга ↔ прилад».
    /// </summary>
    public async Task<LabOrderTest> ReassignAsync(string orderTestId, string analyzerId, string? reason, bool distribution = false, bool allowAny = false)
    {
        var t = await _db.OrderTests.Include(x => x.Order).Include(x => x.Test).Include(x => x.Result).FirstOrDefaultAsync(x => x.Id == orderTestId) ?? throw NotFoundException.For("Тест замовлення", orderTestId);
        var inWork = t.Status == OrderTestStatuses.InAnalysis;
        if ((!distribution || inWork) && string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину зміни приладу");
        if (!MovableStatuses.Contains(t.Status) && !inWork) throw new ConflictException($"Показник {DisplayName(t)} уже має результат або завершений — змінити прилад неможливо");
        if (t.Result != null && (t.Result.NumericValue != null || !string.IsNullOrEmpty(t.Result.StringValue))) throw new ConflictException($"Показник {DisplayName(t)} уже має результат — змінити прилад неможливо");
        var s = await SnapshotAsync();
        var cand = Candidates(s, t.TestCode, t.ProfileId).FirstOrDefault(c => c.AnalyzerId == analyzerId);
        var outOfMap = false;
        if (cand == null)
        {
            if (!allowAny) throw new ValidationException($"Прилад не виконує показник {DisplayName(t)} — оберіть прилад із переліку кандидатів або «Інші активні прилади»");
            _ = await _db.Analyzers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == analyzerId && x.IsActive) ?? throw NotFoundException.For("Прилад", analyzerId);
            outOfMap = true;
        }
        else if (!cand.Available) throw new ConflictException($"Прилад {cand.Name} недоступний: {cand.Reason}");
        var from = t.AssignedAnalyzerId;
        if (from == analyzerId) return t;
        if (inWork) { t.Status = OrderTestStatuses.Pending; }
        if (t.RoutingStatus is RoutingStatuses.NoEquipment or RoutingStatuses.Manual && !distribution) t.RoutingStatus = RoutingStatuses.Routed;
        t.AssignedAnalyzerId = analyzerId;
        t.RoutedBy = "MANUAL";
        if (t.RoutingStatus != RoutingStatuses.Proposed) { t.RoutingStatus = RoutingStatuses.Routed; t.EnqueuedOn = DateTime.UtcNow; }
        _db.RoutingLog.Add(new LabRoutingLog
        {
            OrderTestId = t.Id, OrderId = t.OrderId, TestCode = t.TestCode, Event = distribution ? RoutingEvents.Change : RoutingEvents.Reroute,
            FromAnalyzerId = from, AnalyzerId = analyzerId, RoutedBy = "MANUAL", Reason = reason, ActorId = _current.EmployeeId, Rule = outOfMap ? "MANUAL_ANY" : inWork ? "MANUAL_IN_WORK" : "MANUAL"
        });
        _audit.Log(inWork ? "ANALYZER_CHANGED_IN_WORK" : "REROUTE", "lab_order_test", t.Id, new { analyzerId = from, status = inWork ? OrderTestStatuses.InAnalysis : t.Status }, new { analyzerId, t.Status, outOfMap }, reason);
        return t;
    }

    private static string DisplayName(LabOrderTest t) => string.IsNullOrWhiteSpace(t.TestName) ? t.TestCode : t.TestName!;

    /// <summary>
    /// «Перенести чергу…» (E1): показники черги приладу (у черзі й у роботі без результату) — на вибраний прилад або, без вибору, на найкращого кандидата.
    /// orderTestIds — лише позначені рядки.
    /// </summary>
    public async Task<object> MoveQueueAsync(string fromAnalyzerId, string? targetAnalyzerId, string? reason, IReadOnlyCollection<string>? orderTestIds, bool allowAny)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину перенесення черги");
        var source = await _db.Analyzers.AsNoTracking().FirstOrDefaultAsync(a => a.Id == fromAnalyzerId) ?? throw NotFoundException.For("Прилад", fromAnalyzerId);
        if (targetAnalyzerId == fromAnalyzerId) throw ValidationException.Field("targetAnalyzerId", "Оберіть інший прилад");
        var statuses = new[] { OrderTestStatuses.Pending, OrderTestStatuses.Rerun, OrderTestStatuses.InAnalysis };
        var ids = await _db.OrderTests.AsNoTracking().Where(t => t.AssignedAnalyzerId == fromAnalyzerId && statuses.Contains(t.Status) && t.Result == null && t.PerformerId == null)
            .Select(t => t.Id).ToListAsync();
        if (orderTestIds is { Count: > 0 }) ids = ids.Where(x => orderTestIds.Contains(x)).ToList();
        if (ids.Count == 0) throw new ConflictException($"У черзі приладу {source.Name} немає показників для перенесення");
        var s = await SnapshotAsync();
        var moved = new List<object>(); var skipped = new List<object>();
        foreach (var id in ids)
        {
            var t = await _db.OrderTests.Include(x => x.Order).FirstAsync(x => x.Id == id);
            var target = targetAnalyzerId ?? Candidates(s, t.TestCode, t.ProfileId).Where(c => c.AnalyzerId != fromAnalyzerId && c.Available)
                .OrderBy(c => Key(c, s.Settings.RoutingStrategy, t.Order?.IsUrgentCito ?? false)).Select(c => c.AnalyzerId).FirstOrDefault();
            if (target == null) { skipped.Add(new { orderTestId = t.Id, t.TestCode, testName = t.TestName, reason = "Немає іншого приладу, що виконує показник" }); continue; }
            try { await ReassignAsync(t.Id, target, reason, allowAny: allowAny); moved.Add(new { orderTestId = t.Id, t.TestCode, testName = t.TestName, analyzerId = target, analyzer = s.Analyzers.GetValueOrDefault(target)?.Name }); }
            catch (LisException ex) { skipped.Add(new { orderTestId = t.Id, t.TestCode, testName = t.TestName, reason = ex.Message }); }
        }
        _audit.Log("ANALYZER_QUEUE_MOVED", "lab_analyzer", fromAnalyzerId, null, new { targetAnalyzerId, moved = moved.Count, skipped = skipped.Count }, reason);
        return new { analyzerId = fromAnalyzerId, analyzer = source.Name, targetAnalyzerId, moved, skipped };
    }

    public async Task<object> PreviewAsync(string? profileId, List<string> testCodes, bool cito)
    {
        var s = await SnapshotAsync();
        var profile = profileId == null ? null : await _db.Profiles.AsNoTracking().FirstOrDefaultAsync(p => p.Id == profileId || p.Code == profileId);
        var assigned = Assign(s, testCodes, profile?.Id, cito);
        return new
        {
            strategy = s.Settings.RoutingStrategy, cito,
            tests = testCodes.Select(c => new
            {
                code = c, analyzerId = assigned.GetValueOrDefault(c)?.AnalyzerId, analyzer = assigned.GetValueOrDefault(c)?.Name,
                routingStatus = assigned.GetValueOrDefault(c) == null ? RoutingStatuses.NoEquipment : RoutingStatuses.Routed,
                candidates = Candidates(s, c, profile?.Id)
            }),
            split = assigned.Values.Where(v => v != null).Select(v => v!.AnalyzerId).Distinct().Count() > 1
        };
    }

    public async Task<object> CandidatesForTestAsync(string orderTestId)
    {
        var t = await _db.OrderTests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == orderTestId) ?? throw NotFoundException.For("Тест замовлення", orderTestId);
        var s = await SnapshotAsync();
        var cands = Candidates(s, t.TestCode, t.ProfileId);
        var hasResult = await _db.Results.AsNoTracking().AnyAsync(r => r.OrderTestId == t.Id && (r.NumericValue != null || r.StringValue != null));
        return new
        {
            orderTestId = t.Id, t.TestCode, t.Status, currentAnalyzerId = t.AssignedAnalyzerId,
            movable = (MovableStatuses.Contains(t.Status) || t.Status == OrderTestStatuses.InAnalysis) && !hasResult, inWork = t.Status == OrderTestStatuses.InAnalysis,
            candidates = cands.Select(c => new { c.AnalyzerId, c.Name, c.Priority, c.Queue, c.Available, c.Reason, c.Online, current = c.AnalyzerId == t.AssignedAnalyzerId }),
            // E1: інші активні прилади — показник на них не налаштований, вибір лише свідомо (allowAny)
            others = s.Analyzers.Values.Where(a => cands.All(c => c.AnalyzerId != a.Id)).OrderBy(a => a.Name).Select(a => new { analyzerId = a.Id, name = a.Name, current = a.Id == t.AssignedAnalyzerId })
        };
    }

    public async Task<object> RerouteOrderAsync(string orderId, string analyzerId, string? reason, IReadOnlyCollection<string>? orderTestIds)
    {
        if (string.IsNullOrWhiteSpace(analyzerId)) throw ValidationException.Field("analyzerId", "Оберіть прилад");
        if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину перенаправлення");
        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId) ?? throw NotFoundException.For("Замовлення", orderId);
        var target = await _db.Analyzers.AsNoTracking().FirstOrDefaultAsync(a => a.Id == analyzerId) ?? throw NotFoundException.For("Прилад", analyzerId);
        var tests = await _db.OrderTests.Where(t => t.OrderId == orderId && t.Status != OrderTestStatuses.Rejected).ToListAsync();
        if (orderTestIds is { Count: > 0 }) tests = tests.Where(t => orderTestIds.Contains(t.Id)).ToList();
        var moved = new List<object>(); var skipped = new List<object>(); var skipTexts = new List<string>();
        foreach (var t in tests)
        {
            if (t.AssignedAnalyzerId == analyzerId) { skipped.Add(new { orderTestId = t.Id, t.TestCode, reason = "Уже на цьому приладі" }); skipTexts.Add($"{t.TestCode} — вже на цьому приладі"); continue; }
            try { await ReassignAsync(t.Id, analyzerId, reason); moved.Add(new { orderTestId = t.Id, t.TestCode }); }
            catch (LisException ex) { skipped.Add(new { orderTestId = t.Id, t.TestCode, reason = ex.Message }); skipTexts.Add($"{t.TestCode} — {ex.Message}"); }
        }
        if (tests.Count == 0) throw new ConflictException("У замовленні немає показників для перенаправлення");
        if (moved.Count == 0 && !tests.All(t => t.AssignedAnalyzerId == analyzerId))
            throw new ConflictException($"На прилад {target.Name} не вдалося перенаправити жоден показник: {string.Join("; ", skipTexts.Take(5))}");
        _audit.Log("REROUTE_ORDER", "lab_order", orderId, null, new { analyzerId, moved = moved.Count, skipped = skipped.Count }, reason);
        return new { orderId, order.OrderNumber, analyzerId, analyzer = target.Name, moved, skipped };
    }

    public async Task<List<LabOrderTest>> AffectedAsync(string analyzerId, string? testCode = null, string? profileId = null) =>
        await _db.OrderTests.Include(t => t.Order).Include(t => t.Test)
            .Where(t => t.AssignedAnalyzerId == analyzerId && MovableStatuses.Contains(t.Status) && (testCode == null || t.TestCode == testCode) && (profileId == null || t.ProfileId == profileId)
                        && t.Result == null)
            .ToListAsync();

    public async Task<object> RerouteFromAsync(string analyzerId, string? testCode, string reason, string? profileId = null, bool onlineOnly = false, bool unassignIfStuck = false)
    {
        var affected = await AffectedAsync(analyzerId, testCode, profileId);
        var s = await SnapshotAsync();
        int moved = 0, stuck = 0;
        foreach (var t in affected)
        {
            var cand = Candidates(s, t.TestCode, t.ProfileId).Where(c => c.AnalyzerId != analyzerId && c.Available && (!onlineOnly || c.Online))
                .OrderBy(c => Key(c, s.Settings.RoutingStrategy, t.Order?.IsUrgentCito ?? false)).FirstOrDefault();
            if (cand == null)
            {
                stuck++;
                if (unassignIfStuck) { t.AssignedAnalyzerId = null; t.RoutingStatus = RoutingStatuses.NoEquipment; }
                continue;
            }
            _db.RoutingLog.Add(new LabRoutingLog
            {
                OrderTestId = t.Id, OrderId = t.OrderId, TestCode = t.TestCode, Event = RoutingEvents.Reroute, FromAnalyzerId = analyzerId, AnalyzerId = cand.AnalyzerId,
                RoutedBy = "AUTO", Reason = reason, Rule = s.Settings.RoutingStrategy, ActorId = _current.EmployeeId
            });
            t.AssignedAnalyzerId = cand.AnalyzerId;
            t.RoutedBy = "AUTO";
            if (t.RoutingStatus != RoutingStatuses.Proposed) t.RoutingStatus = RoutingStatuses.Routed;
            s.Queue[cand.AnalyzerId] = s.Queue.GetValueOrDefault(cand.AnalyzerId) + 1;
            moved++;
        }
        return new { affected = affected.Count, moved, stuck };
    }

    /// <summary>
    /// Тривала відсутність зв'язку (FR-RTE-010): прилади без heartbeat довше за lab_settings.reroute_on_offline_minutes і кількість тестів у їхніх чергах,
    /// які можна переназначити на online-кандидатів (пропозиція лаборанту).
    /// </summary>
    public async Task<object> OfflineProposalsAsync()
    {
        var s = await SnapshotAsync();
        var rows = new List<object>();
        foreach (var a in s.Analyzers.Values.Where(s.IsLongOffline).OrderBy(a => a.Name))
        {
            var affected = await AffectedAsync(a.Id);
            var movable = affected.Count(t => Candidates(s, t.TestCode, t.ProfileId).Any(c => c.AnalyzerId != a.Id && c.Available && c.Online));
            rows.Add(new { analyzerId = a.Id, name = a.Name, offlineSince = a.OfflineSince, offlineMinutes = (int)(s.Now - a.OfflineSince!.Value).TotalMinutes, queued = affected.Count, movable });
        }
        return new { thresholdMinutes = s.Settings.RerouteOnOfflineMinutes, autoReroute = s.Settings.AutoRerouteOffline, analyzers = rows };
    }

    /// <summary>
    /// Переназначення черг приладів без зв'язку (FR-RTE-010) лише на online-кандидатів. Автоматично (фонова служба) — тільки при
    /// lab_settings.auto_reroute_offline=true; вручну (force) — рішенням лаборанта. Кожне переміщення — у журналі маршрутизації.
    /// Повертає загальну кількість переміщених тестів і деталі по приладах.
    /// </summary>
    public async Task<(int Moved, List<object> Analyzers, bool Enabled)> AutoRerouteOfflineAsync(bool force)
    {
        var s = await SnapshotAsync();
        var done = new List<object>();
        if (!force && !s.Settings.AutoRerouteOffline) return (0, done, false);
        var total = 0;
        foreach (var a in s.Analyzers.Values.Where(s.IsLongOffline).OrderBy(a => a.Name).ToList())
        {
            if ((await AffectedAsync(a.Id)).Count == 0) continue;
            var res = await RerouteFromAsync(a.Id, null, $"Прилад без зв'язку понад {s.Settings.RerouteOnOfflineMinutes} хв (FR-RTE-010)", onlineOnly: true);
            var moved = (int)res.GetType().GetProperty("moved")!.GetValue(res)!;
            total += moved;
            _audit.Log(force ? "REROUTE_OFFLINE" : "AUTO_REROUTE_OFFLINE", "lab_analyzer", a.Id, null, res);
            done.Add(new { analyzerId = a.Id, name = a.Name, result = res });
        }
        return (total, done, true);
    }

    public async Task<object> QueueAsync(string analyzerId)
    {
        var a = await _db.Analyzers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == analyzerId) ?? throw NotFoundException.For("Аналізатор", analyzerId);
        var rows = await QueueQuery(analyzerId).ToListAsync();
        return new
        {
            analyzerId, analyzer = a.Name, a.Kind, a.IsOnline, a.Location, a.AvgTatMinutes,
            items = rows.Select((t, i) => new
            {
                position = i + 1, orderTestId = t.Id, t.OrderId, orderNumber = t.Order!.OrderNumber, barcode = t.Sample?.Barcode, sampleStatus = t.Sample?.Status,
                patientName = t.Order.Patient?.Caption, t.TestCode, t.TestName, t.Status, t.RoutingStatus, t.RoutedBy, isCito = t.Order.IsUrgentCito,
                source = ReferralSources.Of(t.Order), t.Order.PackageCode, department = t.Order.RequestingDepartmentName ?? t.Order.Department?.Name,
                bed = Bed(t.Order), waiting = t.Sample == null || t.Sample.ReceivedAt == null
            })
        };
    }

    public IQueryable<LabOrderTest> QueueQuery(string analyzerId) => _db.OrderTests.AsNoTracking()
        .Include(t => t.Order).ThenInclude(o => o!.Patient).Include(t => t.Order).ThenInclude(o => o!.Department).Include(t => t.Sample)
        .Where(t => t.AssignedAnalyzerId == analyzerId && QueueStatuses.Contains(t.Status) && t.Result == null)
        .OrderByDescending(t => t.Order!.IsUrgentCito).ThenBy(t => t.Order!.PlannedCollectionAt ?? t.Order.OrderDatetime).ThenBy(t => t.Sample!.ReceivedAt).ThenBy(t => t.DisplayOrder);

    public async Task<Dictionary<string, int>> PositionsAsync(IEnumerable<LabOrderTest> tests)
    {
        var res = new Dictionary<string, int>();
        foreach (var g in tests.Where(t => t.AssignedAnalyzerId != null && QueueStatuses.Contains(t.Status)).GroupBy(t => t.AssignedAnalyzerId!))
        {
            var ids = await QueueQuery(g.Key).Select(t => t.Id).ToListAsync();
            foreach (var t in g) { var i = ids.IndexOf(t.Id); if (i >= 0) res[t.Id] = i + 1; }
        }
        return res;
    }

    public async Task<object> LogAsync(string? orderTestId, string? orderId, int take = 200)
    {
        var q = _db.RoutingLog.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(orderTestId)) q = q.Where(l => l.OrderTestId == orderTestId);
        if (!string.IsNullOrWhiteSpace(orderId)) q = q.Where(l => l.OrderId == orderId);
        var rows = await q.OrderByDescending(l => l.At).Take(Math.Clamp(take, 1, 2000)).ToListAsync();
        var names = await _db.Analyzers.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Name);
        return rows.Select(l => new
        {
            l.Id, l.At, l.Event, l.OrderTestId, l.OrderId, l.TestCode, l.Rule, l.RoutedBy, l.Reason, l.ActorId,
            fromAnalyzer = l.FromAnalyzerId == null ? null : names.GetValueOrDefault(l.FromAnalyzerId), l.FromAnalyzerId,
            analyzer = l.AnalyzerId == null ? null : names.GetValueOrDefault(l.AnalyzerId), l.AnalyzerId,
            candidates = l.CandidatesJson == null ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(l.CandidatesJson)
        });
    }

    public static string? Bed(LabOrder o) =>
        o.Ward == null && o.Bed == null && o.Room == null ? null : string.Join(", ", new[] { o.Ward == null ? null : "палата " + o.Ward, o.Bed == null ? null : "ліжко " + o.Bed }.Where(x => x != null));
}
