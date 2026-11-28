// Ліцензування й облік використання (FR-TND-038): ЛІС технічно не обмежує кількість користувачів, підключень і приладів.
// Договірні обмеження (Lab:License:*) лише показуються на екрані; перевищення — інформаційне попередження, запити не відхиляються.
// Облік одночасних сеансів — у пам'яті (вікно Lab:License:SessionWindowMinutes, типово 15 хв), добовий пік і кількість користувачів — у lab_usage_daily.
using System.Collections.Concurrent;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Platform;

public sealed class UsageTracker
{
    private sealed class DayCounters
    {
        public DateTime Day;
        public int Peak;
        public long Requests;
        public readonly ConcurrentDictionary<string, byte> Users = new();
    }

    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, DateTime>> _sessions = new();
    private readonly ConcurrentDictionary<string, DayCounters> _days = new();
    private readonly TimeProvider _time;
    private readonly IConfiguration _config;

    public UsageTracker(TimeProvider time, IConfiguration config) { _time = time; _config = config; }

    private TimeSpan Window => TimeSpan.FromMinutes(Math.Max(1, _config.GetValue<int?>("Lab:License:SessionWindowMinutes") ?? 15));

    /// <summary>Реєструє запит сеансу. sessionKey — заголовок X-Session-Id (вкладка браузера, вікно десктопного клієнта) або id співробітника.</summary>
    public void Touch(string tenantId, string employeeId, string sessionKey)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var sessions = _sessions.GetOrAdd(tenantId, _ => new());
        sessions[sessionKey] = now;
        var current = Current(tenantId, now);
        var counters = _days.AddOrUpdate(tenantId, _ => new DayCounters { Day = now.Date }, (_, d) => d.Day == now.Date ? d : new DayCounters { Day = now.Date });
        counters.Users.TryAdd(employeeId, 0);
        Interlocked.Increment(ref counters.Requests);
        int peak;
        while (current > (peak = Volatile.Read(ref counters.Peak)) && Interlocked.CompareExchange(ref counters.Peak, current, peak) != peak) { }
    }

    public int Current(string tenantId) => Current(tenantId, _time.GetUtcNow().UtcDateTime);

    private int Current(string tenantId, DateTime now)
    {
        if (!_sessions.TryGetValue(tenantId, out var sessions)) return 0;
        var from = now - Window;
        var count = 0;
        foreach (var kv in sessions)
        {
            if (kv.Value >= from) count++;
            else sessions.TryRemove(kv.Key, out _);
        }
        return count;
    }

    public (DateTime day, int peak, int users, long requests)? Today(string tenantId)
        => _days.TryGetValue(tenantId, out var d) && d.Day == _time.GetUtcNow().UtcDateTime.Date ? (d.Day, d.Peak, d.Users.Count, Interlocked.Read(ref d.Requests)) : null;

    public IEnumerable<string> Tenants => _days.Keys;
}

/// <summary>Глобальний фільтр дій: рахує сеанси після авторизації (співробітник уже визначений). Нічого не відхиляє.</summary>
public sealed class UsageTrackingFilter : IAsyncActionFilter
{
    private readonly UsageTracker _tracker;
    private readonly Infrastructure.ICurrentEmployee _current;
    private readonly Tenancy.ITenantContext _tenant;
    private readonly bool _enabled;

    // облік сеансів вимкнений за замовчуванням: Lab:License:Tracking=true
    public UsageTrackingFilter(UsageTracker tracker, Infrastructure.ICurrentEmployee current, Tenancy.ITenantContext tenant, IConfiguration config)
    { _tracker = tracker; _current = current; _tenant = tenant; _enabled = config.GetValue<bool?>("Lab:License:Tracking") == true; }

    public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        try
        {
            if (_enabled && _current.IsResolved && _tenant.TenantId is { } tenantId)
            {
                var header = context.HttpContext.Request.Headers["X-Session-Id"].ToString();
                var key = string.IsNullOrWhiteSpace(header) ? _current.EmployeeId : _current.EmployeeId + "|" + (header.Length > 64 ? header[..64] : header);
                _tracker.Touch(tenantId, _current.EmployeeId, key);
            }
        }
        catch { /* облік не повинен ламати запит */ }
        return next();
    }
}

public sealed class LicensingService
{
    private readonly LisDbContext _db;
    private readonly UsageTracker _tracker;
    private readonly IConfiguration _config;

    public LicensingService(LisDbContext db, UsageTracker tracker, IConfiguration config) { _db = db; _tracker = tracker; _config = config; }

    /// <summary>Переносить лічильники поточного дня організації з пам'яті в lab_usage_daily (пік — максимум, користувачі й запити — останнє значення).</summary>
    public async Task FlushAsync(CancellationToken ct = default)
    {
        var tenantId = _db.Tenant.TenantId;
        if (tenantId == null || _tracker.Today(tenantId) is not { } today) return;
        var row = await _db.UsageDaily.FirstOrDefaultAsync(u => u.Day == today.day, ct);
        if (row == null) _db.UsageDaily.Add(new LabUsageDaily { Day = today.day, PeakConcurrent = today.peak, DistinctUsers = today.users, Requests = today.requests });
        else { row.PeakConcurrent = Math.Max(row.PeakConcurrent, today.peak); row.DistinctUsers = Math.Max(row.DistinctUsers, today.users); row.Requests = Math.Max(row.Requests, today.requests); }
        await _db.SaveChangesAsync(ct);
    }

    public async Task<object> GetAsync(CancellationToken ct = default)
    {
        await FlushAsync(ct);
        var tenantId = _db.Tenant.TenantId!;
        var from = DateTime.UtcNow.Date.AddDays(-29);
        var daily = await _db.UsageDaily.AsNoTracking().Where(u => u.Day >= from).OrderByDescending(u => u.Day).ToListAsync(ct);
        int? Limit(string key) => _config.GetValue<int?>("Lab:License:" + key);
        var registered = await _db.Employees.AsNoTracking().CountAsync(e => e.RecordState == RecordStates.Active && (e.LabSettings == null || e.LabSettings.IsActive), ct);
        var analyzers = await _db.Analyzers.AsNoTracking().CountAsync(a => a.IsActive, ct);
        var connectors = await _db.Connectors.AsNoTracking().CountAsync(c => c.Status != "DISABLED", ct);
        var current = _tracker.Current(tenantId);
        var peak30 = daily.Count == 0 ? 0 : daily.Max(d => d.PeakConcurrent);
        var contract = new { maxUsers = Limit("MaxUsers"), maxConnections = Limit("MaxConnections"), maxAnalyzers = Limit("MaxAnalyzers"), validTo = _config["Lab:License:ValidTo"], holder = _config["Lab:License:Holder"] };
        var warnings = new List<string>();
        if (contract.maxUsers is { } mu && registered > mu) warnings.Add($"Активних співробітників {registered} при договірних {mu}");
        if (contract.maxConnections is { } mc && peak30 > mc) warnings.Add($"Пік одночасних підключень за 30 днів {peak30} при договірних {mc}");
        if (contract.maxAnalyzers is { } ma && analyzers > ma) warnings.Add($"Активних приладів {analyzers} при договірних {ma}");
        return new
        {
            technicalLimits = false,
            policy = "ЛІС не обмежує кількість одночасних користувачів, підключень і приладів технічно. Обмеження можуть бути лише договірними: показники нижче — облік, а не блокування.",
            contract,
            usage = new { registeredUsers = registered, activeAnalyzers = analyzers, connectors, concurrentNow = current, peakToday = Math.Max(_tracker.Today(tenantId)?.peak ?? 0, daily.FirstOrDefault(d => d.Day == DateTime.UtcNow.Date)?.PeakConcurrent ?? 0), peak30Days = peak30, sessionWindowMinutes = Math.Max(1, _config.GetValue<int?>("Lab:License:SessionWindowMinutes") ?? 15) },
            warnings,
            daily = daily.Select(d => new { day = d.Day, peakConcurrent = d.PeakConcurrent, distinctUsers = d.DistinctUsers, requests = d.Requests })
        };
    }
}
