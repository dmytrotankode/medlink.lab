// Внутрішній контроль якості: матеріали/цілі (CRUD), результати з оцінкою Вестгарда, lockout, Леві-Дженнінгс, звіт
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class QcTargetRequest
{
    public string TestCode { get; set; } = "";
    public double TargetMean { get; set; }
    public double TargetSd { get; set; }
    public string? Unit { get; set; }
    public double? TeaPct { get; set; }
    /// <summary>Тимчасові цілі (від виробника) нового лоту, FR-QC-016.</summary>
    public bool? IsProvisional { get; set; }
}

public sealed class QcMaterialRequest
{
    public string AnalyzerId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Level { get; set; } = "LEVEL_2_NORMAL";
    public string LotNumber { get; set; } = "";
    public string? Manufacturer { get; set; }
    public DateTime ExpiryDate { get; set; }
    public DateTime? OpenedAt { get; set; }
    public int OpenStabilityDays { get; set; } = 30;
    public bool IsActive { get; set; } = true;
    public List<QcTargetRequest> Targets { get; set; } = new();
    /// <summary>Активні правила Вестгарда (FR-QC-002/014); null — не змінювати (при створенні — класичні 6).</summary>
    public List<string>? ActiveRules { get; set; }
}

public sealed class QcResultRequest
{
    public string QcMaterialId { get; set; } = "";
    public string TestCode { get; set; } = "";
    public double MeasuredValue { get; set; }
    public DateTime? RunAt { get; set; }
    public string? OperatorId { get; set; }
}

public sealed class LockoutResolveRequest
{
    public string Cause { get; set; } = "";
    public string Action { get; set; } = "";
    public string? Comment { get; set; }
}

public sealed class QcService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly RoutingService _routing;
    private readonly NonconformityService _nonconformities;
    private readonly QcSignatureService _signatures;
    private readonly QcEventService _events;

    /// <summary>Вікно серії для міжрівневої оцінки (FR-QC-014): результати інших рівнів того самого показника на приладі за останні N годин.</summary>
    public const int RunWindowHours = 4;

    public QcService(LisDbContext db, IAuditService audit, ICurrentEmployee current, RoutingService routing, NonconformityService nonconformities,
        QcSignatureService signatures, QcEventService events)
    {
        _db = db; _audit = audit; _current = current; _routing = routing; _nonconformities = nonconformities; _signatures = signatures; _events = events;
    }

    /// <summary>Перевірка кодів правил Вестгарда (FR-QC-014): лише відомі коди, без дублів.</summary>
    public static List<string> NormalizeRules(IEnumerable<string> rules)
    {
        var list = rules.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).Distinct().ToList();
        var unknown = list.Where(r => !WestgardRules.All.Contains(r)).ToList();
        if (unknown.Count > 0) throw ValidationException.Field("activeRules", $"Невідомі правила: {string.Join(", ", unknown)}. Допустимі: {string.Join(", ", WestgardRules.All)}");
        if (list.Count == 0) throw ValidationException.Field("activeRules", "Набір правил не може бути порожнім");
        return list;
    }

    // ------------------------------------------------------------------ materials
    public async Task<List<LabQcMaterial>> MaterialsAsync(string? analyzerId, bool? isActive) =>
        await _db.QcMaterials.AsNoTracking().Include(m => m.Targets).Include(m => m.Analyzer)
            .Where(m => m.RecordState != RecordStates.Deleted && (analyzerId == null || m.AnalyzerId == analyzerId) && (isActive == null || m.IsActive == isActive))
            .OrderBy(m => m.Analyzer!.Name).ThenBy(m => m.Level).ToListAsync();

    public async Task<LabQcMaterial> MaterialAsync(string id) =>
        await _db.QcMaterials.AsNoTracking().Include(m => m.Targets).Include(m => m.Analyzer).FirstOrDefaultAsync(m => m.Id == id) ?? throw NotFoundException.For("Контрольний матеріал", id);

    public async Task<LabQcMaterial> CreateMaterialAsync(QcMaterialRequest req)
    {
        if (!await _db.Analyzers.AnyAsync(a => a.Id == req.AnalyzerId)) throw ValidationException.Field("analyzerId", "Аналізатор не знайдено");
        if (string.IsNullOrWhiteSpace(req.LotNumber)) throw ValidationException.Field("lotNumber", "Вкажіть номер лоту");
        var m = new LabQcMaterial { AnalyzerId = req.AnalyzerId, Name = req.Name, Level = req.Level, LotNumber = req.LotNumber, Manufacturer = req.Manufacturer, ExpiryDate = req.ExpiryDate, OpenedAt = req.OpenedAt, OpenStabilityDays = req.OpenStabilityDays, IsActive = req.IsActive };
        if (req.ActiveRules != null) m.ActiveRules = NormalizeRules(req.ActiveRules);
        // одна ціль на код тесту: повтор коду в запиті оновлює ту саму ціль (останнє значення)
        foreach (var t in UniqueTargets(req.Targets)) m.Targets.Add(ToTarget(t, m.Id));
        _db.QcMaterials.Add(m);
        _audit.Log("CREATE", "lab_qc_material", m.Id, null, req);
        await _db.SaveChangesAsync();
        return await MaterialAsync(m.Id);
    }

    public async Task<LabQcMaterial> UpdateMaterialAsync(string id, QcMaterialRequest req)
    {
        var m = await _db.QcMaterials.Include(x => x.Targets).FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Контрольний матеріал", id);
        var before = new { m.Name, m.Level, m.LotNumber, m.ExpiryDate, m.IsActive, activeRules = m.ActiveRules, targets = m.Targets.Select(t => new { t.TestCode, t.TargetMean, t.TargetSd }).ToList() };
        if (req.ActiveRules != null) m.ActiveRules = NormalizeRules(req.ActiveRules);
        if (!string.IsNullOrWhiteSpace(req.AnalyzerId)) m.AnalyzerId = req.AnalyzerId;
        if (!string.IsNullOrWhiteSpace(req.Name)) m.Name = req.Name;
        if (!string.IsNullOrWhiteSpace(req.Level)) m.Level = req.Level;
        if (!string.IsNullOrWhiteSpace(req.LotNumber)) m.LotNumber = req.LotNumber;
        m.Manufacturer = req.Manufacturer ?? m.Manufacturer;
        if (req.ExpiryDate != default) m.ExpiryDate = req.ExpiryDate;
        m.OpenedAt = req.OpenedAt ?? m.OpenedAt;
        m.OpenStabilityDays = req.OpenStabilityDays;
        m.IsActive = req.IsActive;
        if (req.Targets.Count > 0)
        {
            // upsert цілей за testCode (без урахування регістру; повтор коду в запиті — одна ціль)
            foreach (var t in UniqueTargets(req.Targets))
            {
                var existing = m.Targets.FirstOrDefault(x => string.Equals(x.TestCode, t.TestCode, StringComparison.OrdinalIgnoreCase));
                if (existing == null) m.Targets.Add(ToTarget(t, m.Id));
                else
                {
                    existing.TargetMean = t.TargetMean; existing.TargetSd = t.TargetSd; existing.Unit = t.Unit ?? existing.Unit; existing.TeaPct = t.TeaPct ?? existing.TeaPct;
                    if (t.IsProvisional.HasValue) existing.IsProvisional = t.IsProvisional.Value;
                }
            }
        }
        _audit.Log("UPDATE", "lab_qc_material", m.Id, before, req);
        await _db.SaveChangesAsync();
        return await MaterialAsync(id);
    }

    public async Task DeleteMaterialAsync(string id)
    {
        var m = await _db.QcMaterials.Include(x => x.Targets).FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Контрольний матеріал", id);
        if (await _db.QcResults.AnyAsync(r => r.QcMaterialId == id)) { m.IsActive = false; m.RecordState = RecordStates.Deleted; _audit.Log("SOFT_DELETE", "lab_qc_material", id, null, null, "Є результати ВКЯ — деактивовано"); }
        else { _db.QcMaterials.Remove(m); _audit.Log("DELETE", "lab_qc_material", id, new { m.Name, m.LotNumber }, null); }
        await _db.SaveChangesAsync();
    }

    public async Task DeleteTargetAsync(string materialId, string targetId)
    {
        var t = await _db.QcTargets.FirstOrDefaultAsync(x => x.Id == targetId && x.QcMaterialId == materialId) ?? throw NotFoundException.For("Цільове значення", targetId);
        _db.QcTargets.Remove(t);
        _audit.Log("DELETE", "lab_qc_target", targetId, new { t.TestCode }, null);
        await _db.SaveChangesAsync();
    }

    /// <summary>Цілі запиту без повторів коду тесту (без урахування регістру); з повторів береться останній.</summary>
    private static IEnumerable<QcTargetRequest> UniqueTargets(IEnumerable<QcTargetRequest> targets) =>
        targets.GroupBy(t => t.TestCode ?? "", StringComparer.OrdinalIgnoreCase).Select(g => g.Last());

    private static LabQcTarget ToTarget(QcTargetRequest t, string materialId)
    {
        if (t.TargetSd <= 0) throw ValidationException.Field("targets", $"SD для {t.TestCode} має бути > 0");
        return new LabQcTarget { QcMaterialId = materialId, TestCode = t.TestCode, TargetMean = t.TargetMean, TargetSd = t.TargetSd, Unit = t.Unit, TeaPct = t.TeaPct, IsProvisional = t.IsProvisional ?? false };
    }

    // ------------------------------------------------------------------ results
    public async Task<LabQcResult> AddResultAsync(QcResultRequest req, bool isSystem = false)
    {
        var material = await _db.QcMaterials.Include(m => m.Targets).FirstOrDefaultAsync(m => m.Id == req.QcMaterialId) ?? throw NotFoundException.For("Контрольний матеріал", req.QcMaterialId);
        var target = material.Targets.FirstOrDefault(t => t.TestCode == req.TestCode) ?? throw new ValidationException($"Для матеріалу {material.Name} немає цільового значення тесту {req.TestCode}");
        var runAt = req.RunAt ?? DateTime.UtcNow;

        var previous = await _db.QcResults.AsNoTracking()
            .Where(r => r.QcMaterialId == material.Id && r.TestCode == req.TestCode && r.RunAt < runAt && r.ResolvedAt == null)
            .OrderByDescending(r => r.RunAt).Take(11).Select(r => r.MeasuredValue).ToListAsync();
        previous.Reverse();
        previous.Add(req.MeasuredValue);

        // FR-QC-002/014: правила з activeRules[] матеріалу; вікно до 12 точок
        var activeRules = material.ActiveRules;
        var single = WestgardEvaluator.EvaluateActive(previous, target.TargetMean, target.TargetSd, activeRules);
        var violated = single.ViolatedRules.ToList();
        if (activeRules.Any(WestgardRules.AcrossLevels.Contains))
        {
            // міжрівнева оцінка: останні результати інших рівнів (інших матеріалів) того самого показника на приладі в межах серії
            var since = runAt.AddHours(-RunWindowHours);
            var others = await _db.QcResults.AsNoTracking()
                .Where(r => r.AnalyzerId == material.AnalyzerId && r.TestCode == req.TestCode && r.QcMaterialId != material.Id && r.RunAt >= since && r.RunAt <= runAt && r.ResolvedAt == null)
                .Select(r => new { r.QcMaterialId, r.RunAt, r.ZScore }).ToListAsync();
            var latest = others.GroupBy(r => r.QcMaterialId).Select(g => g.OrderByDescending(r => r.RunAt).First().ZScore).ToList();
            var currentZ = (req.MeasuredValue - target.TargetMean) / target.TargetSd;
            violated.AddRange(WestgardEvaluator.EvaluateAcrossLevels(currentZ, latest, activeRules).Where(r => !violated.Contains(r)));
        }
        var isRejection = violated.Any(WestgardRules.IsRejection);
        var eval = new WestgardResult { ZScore = single.ZScore, ViolatedRules = violated, IsRejection = isRejection, IsWarning = !isRejection && violated.Any(WestgardRules.IsWarningRule) };
        var result = new LabQcResult
        {
            QcMaterialId = material.Id, AnalyzerId = material.AnalyzerId, TestCode = req.TestCode, MeasuredValue = req.MeasuredValue,
            TargetMean = target.TargetMean, TargetSd = target.TargetSd, ZScore = eval.ZScore, ViolatedRules = eval.ViolatedRules,
            IsWarning = eval.IsWarning, IsRejection = eval.IsRejection, RunAt = runAt, OperatorId = req.OperatorId ?? (isSystem ? null : _current.EmployeeId)
        };

        var qcPolicy = await _db.Settings.AsNoTracking().Select(s => new { s.QcEnforcementMode, s.QcRerouteOnFail }).FirstOrDefaultAsync();
        var qcMode = qcPolicy?.QcEnforcementMode == QcEnforcementModes.Warn ? QcEnforcementModes.Warn : QcEnforcementModes.Block;
        if (eval.IsRejection)
        {
            var lockout = await _db.Lockouts.FirstOrDefaultAsync(l => l.AnalyzerId == material.AnalyzerId && l.TestCode == req.TestCode && l.ResolvedAt == null);
            if (lockout == null)
            {
                // E2: у режимі «лише попередження» пара не блокується — результати йдуть на ручну верифікацію без зняття блокування
                lockout = new LabAnalyzerLockout
                {
                    AnalyzerId = material.AnalyzerId, TestCode = req.TestCode, QcResultId = result.Id, StartedAt = runAt, Mode = qcMode,
                    Reason = $"ВКЯ {material.Name} (лот {material.LotNumber}): порушено {string.Join(", ", eval.ViolatedRules.Where(WestgardRules.IsRejection))}; z={eval.ZScore:+0.00;-0.00}"
                };
                _db.Lockouts.Add(lockout);
                _audit.Log(qcMode == QcEnforcementModes.Warn ? "QC_WARNING" : "LOCKOUT", "lab_analyzer_lockout", lockout.Id, null, new { lockout.AnalyzerId, lockout.TestCode, lockout.Reason, lockout.Mode });
                await _nonconformities.RegisterQcLockoutAsync(lockout); // FR-GAP-034: невідповідність зберігається разом із блокуванням
            }
            else
            {
                _audit.Log("LOCKOUT_VIOLATION", "lab_analyzer_lockout", lockout.Id, null, new { qcResultId = result.Id, eval.ViolatedRules, eval.ZScore }, "Повторне порушення під час активного блокування ВКЯ");
            }
            // FR-QC-004: один активний lockout на пару; кожне порушення дописується у violations[]
            var violations = lockout.Violations;
            violations.Add(new LockoutViolation { QcResultId = result.Id, At = runAt, Value = req.MeasuredValue, Z = eval.ZScore, Rules = eval.ViolatedRules.Where(WestgardRules.IsRejection).ToList() });
            lockout.Violations = violations;
            result.LockoutEnforced = true;
            result.LockoutId = lockout.Id;
        }
        _db.QcResults.Add(result);
        _db.EnqueueRegistration(RegistrationJournalEngine.QcSource, result.Id, _current);
        _audit.Log("CREATE", "lab_qc_result", result.Id, null, new { result.TestCode, result.MeasuredValue, result.ZScore, result.ViolatedRules, result.LockoutEnforced });
        await _db.SaveChangesAsync();
        // E2: автоперенесення черги на інший прилад — лише якщо ввімкнено в налаштуваннях (за замовчуванням вимкнено) і пару заблоковано
        if (result.LockoutEnforced && qcPolicy?.QcRerouteOnFail == true && qcMode == QcEnforcementModes.Block)
        {
            await _routing.RerouteFromAsync(material.AnalyzerId, req.TestCode, "Блокування ВКЯ на приладі");
            await _db.SaveChangesAsync();
        }
        return result;
    }

    public async Task<LabQcResult> UpdateResultAsync(string id, QcResultRequest req)
    {
        var r = await _db.QcResults.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Результат ВКЯ", id);
        var before = new { r.MeasuredValue, r.RunAt, r.ZScore };
        r.MeasuredValue = req.MeasuredValue;
        if (req.RunAt.HasValue) r.RunAt = req.RunAt.Value;
        r.ZScore = Math.Round((r.MeasuredValue - r.TargetMean) / r.TargetSd, 3);
        _audit.Log("UPDATE", "lab_qc_result", id, before, new { r.MeasuredValue, r.RunAt, r.ZScore }, "Переоцінка правил виконується при наступній точці");
        await _db.SaveChangesAsync();
        return r;
    }

    public async Task DeleteResultAsync(string id)
    {
        var r = await _db.QcResults.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Результат ВКЯ", id);
        if (r.LockoutEnforced && await _db.Lockouts.AnyAsync(l => l.Id == r.LockoutId && l.ResolvedAt == null)) throw new ConflictException("Результат спричинив активне блокування ВКЯ — спочатку зніміть блокування");
        _db.QcResults.Remove(r);
        _audit.Log("DELETE", "lab_qc_result", id, new { r.TestCode, r.MeasuredValue }, null);
        await _db.SaveChangesAsync();
    }

    public async Task<List<LabQcResult>> ResultsAsync(string? materialId, string? testCode, int days) =>
        await _db.QcResults.AsNoTracking().Where(r => (materialId == null || r.QcMaterialId == materialId) && (testCode == null || r.TestCode == testCode) && r.RunAt >= DateTime.UtcNow.AddDays(-days))
            .OrderByDescending(r => r.RunAt).ToListAsync();

    // ------------------------------------------------------------------ Levey-Jennings
    public async Task<object> LeveyJenningsAsync(string? analyzerId, string testCode, string? materialId, int days)
    {
        if (string.IsNullOrWhiteSpace(testCode)) throw ValidationException.Field("testCode", "Вкажіть testCode");
        var materials = await _db.QcMaterials.AsNoTracking().Include(m => m.Targets)
            .Where(m => (materialId == null || m.Id == materialId) && (analyzerId == null || m.AnalyzerId == analyzerId) && m.Targets.Any(t => t.TestCode == testCode)).ToListAsync();
        if (materials.Count == 0) throw new NotFoundException($"Контрольний матеріал із цільовим значенням {testCode} не знайдено");
        var since = DateTime.UtcNow.AddDays(-days);
        var materialIds = materials.Select(m => m.Id).ToList();
        var counts = await _db.QcResults.AsNoTracking().Where(r => materialIds.Contains(r.QcMaterialId) && r.TestCode == testCode && r.RunAt >= since)
            .GroupBy(r => r.QcMaterialId).Select(g => new { g.Key, n = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.n);
        var material = materials.OrderByDescending(m => counts.TryGetValue(m.Id, out var n) ? n : 0).ThenByDescending(m => m.IsActive).First();
        var target = material.Targets.First(t => t.TestCode == testCode);
        var results = await _db.QcResults.AsNoTracking().Where(r => r.QcMaterialId == material.Id && r.TestCode == testCode && r.RunAt >= since).OrderBy(r => r.RunAt).ToListAsync();
        var stats = QcStatistics.Compute(results.Select(r => r.MeasuredValue), target.TargetMean);
        var activeLockout = await _db.Lockouts.AsNoTracking().FirstOrDefaultAsync(l => l.AnalyzerId == material.AnalyzerId && l.ResolvedAt == null && (l.TestCode == null || l.TestCode == testCode));
        var last = results.LastOrDefault();
        var status = activeLockout != null ? "LOCKOUT" : last?.IsRejection == true ? "LOCKOUT" : last?.IsWarning == true ? "WARNING" : "OK";
        var events = await _events.ForChartAsync(material.AnalyzerId, testCode, since, DateTime.UtcNow.AddMinutes(5)); // FR-QC-016: мітки подій
        return new
        {
            materialId = material.Id, materialName = material.Name, level = material.Level, lotNumber = material.LotNumber, analyzerId = material.AnalyzerId, testCode,
            targetMean = target.TargetMean, targetSd = target.TargetSd, unit = target.Unit, teaPct = target.TeaPct,
            cvPct = stats.CvPct, n = stats.N, mean = stats.Mean, sd = stats.Sd, bias = stats.BiasPct, currentStatus = status,
            activeLockoutId = activeLockout?.Id,
            activeRules = material.ActiveRules, isProvisional = target.IsProvisional, previousMaterialId = material.PreviousMaterialId,
            materialWarnings = material.Warnings, // FR-QC-007
            events,
            points = results.Select(r => new
            {
                id = r.Id, at = r.RunAt, value = r.MeasuredValue, z = r.ZScore, rules = r.ViolatedRules, status = r.IsRejection ? "REJECTION" : r.IsWarning ? "WARNING" : "OK", resolved = r.ResolvedAt != null,
                materialWarnings = material.WarningsAt(r.RunAt) // FR-QC-007: точка виміряна простроченим / відкритим понад стабільність матеріалом
            })
        };
    }

    // ------------------------------------------------------------------ lockouts
    public async Task<List<LabAnalyzerLockout>> LockoutsAsync(bool? active, string? analyzerId) =>
        await _db.Lockouts.AsNoTracking().Include(l => l.Analyzer)
            .Where(l => (active == null || (active.Value ? l.ResolvedAt == null : l.ResolvedAt != null)) && (analyzerId == null || l.AnalyzerId == analyzerId))
            .OrderByDescending(l => l.StartedAt).ToListAsync();

    public async Task<LabAnalyzerLockout> CreateLockoutAsync(string analyzerId, string? testCode, string reason)
    {
        if (!await _db.Analyzers.AnyAsync(a => a.Id == analyzerId)) throw NotFoundException.For("Аналізатор", analyzerId);
        if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину блокування");
        if (await _db.Lockouts.AnyAsync(l => l.AnalyzerId == analyzerId && l.TestCode == testCode && l.ResolvedAt == null)) throw new ConflictException("Активне блокування ВКЯ для цього аналізатора й тесту вже існує");
        var l = new LabAnalyzerLockout { AnalyzerId = analyzerId, TestCode = testCode, Reason = reason };
        _db.Lockouts.Add(l);
        _audit.Log("LOCKOUT_MANUAL", "lab_analyzer_lockout", l.Id, null, new { analyzerId, testCode, reason });
        await _nonconformities.RegisterQcLockoutAsync(l); // FR-GAP-034: невідповідність зберігається разом із блокуванням
        await _db.SaveChangesAsync();
        await _routing.RerouteFromAsync(analyzerId, testCode, "Блокування ВКЯ: " + reason);
        await _db.SaveChangesAsync();
        return l;
    }

    public async Task<LabAnalyzerLockout> ResolveLockoutAsync(string id, LockoutResolveRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Cause) || string.IsNullOrWhiteSpace(req.Action)) throw new ValidationException("Вкажіть причину (cause) та коригувальну дію (action)");
        var l = await _db.Lockouts.Include(x => x.Analyzer).FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Блокування ВКЯ", id);
        if (l.ResolvedAt != null) throw new ConflictException("Блокування ВКЯ вже знято");
        var now = DateTime.UtcNow;
        l.ResolvedAt = now; l.ResolvedById = _current.EmployeeId; l.Cause = req.Cause; l.Action = req.Action; l.Comment = req.Comment;
        var qc = await _db.QcResults.Where(r => r.LockoutId == l.Id).ToListAsync();
        foreach (var r in qc) { r.ResolvedAt = now; r.ResolvedById = _current.EmployeeId; r.ResolutionAction = req.Action; }
        // FR-GAP-042: протокол підписується виконавцем (ПІБ, посада, час, хеш змісту)
        var signature = await _signatures.SignAsync(QcSignatureDocuments.LockoutProtocol, l.Id, "PERFORMED", new { l.Id, l.AnalyzerId, l.TestCode, l.Reason, req.Cause, req.Action, req.Comment, at = now });
        l.ProtocolText = $"ПРОТОКОЛ РОЗБЛОКУВАННЯ АНАЛІЗАТОРА\n" +
                         $"Аналізатор: {l.Analyzer?.Name} ({l.Analyzer?.Code})\nТест: {l.TestCode ?? "усі"}\n" +
                         $"Блокування: {l.StartedAt:dd.MM.yyyy HH:mm} UTC — {l.Reason}\n" +
                         $"Правила Вестгарда: {string.Join("; ", qc.SelectMany(r => r.ViolatedRules).Distinct().Select(WestgardEvaluator.Describe))}\n" +
                         $"Причина (root cause): {req.Cause}\nКоригувальна дія: {req.Action}\nКоментар: {req.Comment}\n" +
                         $"Повторних порушень під час блокування: {Math.Max(0, l.Violations.Count - 1)}\n" +
                         $"Розблоковано: {now:dd.MM.yyyy HH:mm} UTC, {_current.FullName ?? _current.EmployeeId} ({string.Join(", ", _current.LabRoles)})\n" +
                         QcSignatureService.Line(signature);
        _audit.Log("LOCKOUT_RESOLVE", "lab_analyzer_lockout", l.Id, new { l.Reason }, new { req.Cause, req.Action, req.Comment });
        await _nonconformities.ApplyLockoutResolutionAsync(l, req.Cause, req.Action); // FR-GAP-034.2: протокол розблокування — «невідкладна дія» запису CAPA
        await _db.SaveChangesAsync();
        return l;
    }

    /// <summary>Друкований протокол розблокування аналізатора з єдиною шапкою лабораторії (FR-PRN-005).</summary>
    public async Task<string> LockoutProtocolHtmlAsync(string id)
    {
        var l = await _db.Lockouts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Блокування ВКЯ", id);
        if (l.ResolvedAt == null) throw new ConflictException("Протокол формується після розблокування");
        var lab = await _db.LabSettingsAsync();
        var body = "<pre style=\"font-family:Arial,sans-serif;white-space:pre-wrap\">" + System.Net.WebUtility.HtmlEncode(l.ProtocolText ?? "") + "</pre>"
                   + "<p style=\"margin-top:40px\">Підпис відповідальної особи: ______________________</p>";
        return PrintedForms.Page("Протокол розблокування аналізатора", lab, body);
    }

    public async Task DeleteLockoutAsync(string id)
    {
        var l = await _db.Lockouts.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Блокування ВКЯ", id);
        if (l.ResolvedAt == null) throw new ConflictException("Активне блокування ВКЯ не видаляється — спочатку зніміть його з протоколом");
        _db.Lockouts.Remove(l);
        _audit.Log("DELETE", "lab_analyzer_lockout", id, new { l.Reason }, null);
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ report
    public async Task<object> ReportAsync(string? analyzerId, DateTime? from, DateTime? to)
    {
        var f = from ?? DateTime.UtcNow.AddDays(-30);
        var t = to ?? DateTime.UtcNow;
        var results = await _db.QcResults.AsNoTracking().Include(r => r.Material).ThenInclude(m => m!.Analyzer)
            .Where(r => r.RunAt >= f && r.RunAt <= t && (analyzerId == null || r.AnalyzerId == analyzerId)).ToListAsync();
        var lockouts = await _db.Lockouts.AsNoTracking().Include(l => l.Analyzer).Where(l => l.StartedAt >= f && l.StartedAt <= t && (analyzerId == null || l.AnalyzerId == analyzerId)).ToListAsync();
        var groups = results.GroupBy(r => new { r.AnalyzerId, analyzerName = r.Material?.Analyzer?.Name, r.QcMaterialId, materialName = r.Material?.Name, r.Material?.Level, r.Material?.LotNumber, r.TestCode })
            .Select(g =>
            {
                var s = QcStatistics.Compute(g.Select(x => x.MeasuredValue), g.First().TargetMean);
                return new
                {
                    g.Key.AnalyzerId, g.Key.analyzerName, g.Key.QcMaterialId, g.Key.materialName, g.Key.Level, g.Key.LotNumber, g.Key.TestCode,
                    targetMean = g.First().TargetMean, targetSd = g.First().TargetSd, s.N, s.Mean, s.Sd, s.CvPct, s.BiasPct,
                    warnings = g.Count(x => x.IsWarning), rejections = g.Count(x => x.IsRejection),
                    rules = g.SelectMany(x => x.ViolatedRules).GroupBy(x => x).ToDictionary(x => x.Key, x => x.Count())
                };
            }).OrderBy(x => x.analyzerName).ThenBy(x => x.materialName).ThenBy(x => x.TestCode).ToList();
        return new
        {
            from = f, to = t, analyzerId, totalRuns = results.Count, totalWarnings = results.Count(r => r.IsWarning), totalRejections = results.Count(r => r.IsRejection),
            lockouts = lockouts.Select(l => new { l.Id, l.AnalyzerId, analyzerName = l.Analyzer?.Name, l.TestCode, l.Reason, l.StartedAt, l.ResolvedAt, l.Cause, l.Action, durationMin = l.ResolvedAt.HasValue ? Math.Round((l.ResolvedAt.Value - l.StartedAt).TotalMinutes) : (double?)null }),
            series = groups
        };
    }
}
