// =============================================================================
// Моніторинг інсталяції (FR-GAP-074) і стан резервного копіювання (FR-GAP-073):
//  • метрики у форматі Prometheus (GET /metrics, токен Monitoring:MetricsToken): API (запити, тривалість, БД, аптайм),
//    коннектори й аналізатори кожної організації, буфер коннектора, вік резервної копії, результат перевірки відновлення;
//  • сповіщення адміністратору (lab_monitoring_alert + лист на Monitoring:AlertEmails або e-mail з реквізитів):
//    офлайн коннектор, переповнений буфер, зупинений аналізатор, застаріла копія, невдала перевірка відновлення.
// Фонова перевірка — MonitoringWorker по всіх організаціях (TenantLoop); у тестах вимкнена, перевірку запускає POST /monitoring/check.
// =============================================================================
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Notifications;
using MedLink.LIS.Api.Services.Platform;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class MonitoringOptions
{
    /// <summary>Фонова перевірка: вимкнена за замовчуванням (null = false); вмикається лише Monitoring:WorkerEnabled=true.</summary>
    public bool? WorkerEnabled { get; set; }
    public int CheckIntervalSec { get; set; } = 60;
    /// <summary>Поріг «переповненого» буфера коннектора (елементів, що чекають відправки).</summary>
    public int BufferThreshold { get; set; } = 100;
    /// <summary>Скільки хвилин активний прилад може бути без зв'язку при живому коннекторі, перш ніж вважається зупиненим.</summary>
    public int AnalyzerStoppedMinutes { get; set; } = 15;
    /// <summary>Каталог стану резервного копіювання (backup_last.json / last_ok і verify_last.json зі скриптів tools/deploy). Порожньо — не стежимо.</summary>
    public string? BackupStatusDir { get; set; }
    public int BackupMaxAgeHours { get; set; } = 26;
    public int VerifyMaxAgeDays { get; set; } = 8;
    /// <summary>Адреси для листів адміністратору через кому; порожньо — e-mail з реквізитів організації.</summary>
    public string? AlertEmails { get; set; }
    /// <summary>Токен доступу до /metrics (Authorization: Bearer … або ?token=). Порожньо — /metrics вимкнено (404).</summary>
    public string? MetricsToken { get; set; }

    public static MonitoringOptions From(IConfiguration c) => c.GetSection("Monitoring").Get<MonitoringOptions>() ?? new MonitoringOptions();
    public bool IsWorkerEnabled(IHostEnvironment env) => WorkerEnabled == true;
}

/// <summary>Лічильники HTTP API (у пам'яті процесу) для метрик Prometheus.</summary>
public sealed class ApiMetrics
{
    private readonly ConcurrentDictionary<(string Method, string Status), long> _requests = new();
    private long _durationTicks;
    private long _count;
    public DateTime StartedAtUtc { get; } = DateTime.UtcNow;

    public void Record(string method, int statusCode, TimeSpan elapsed)
    {
        _requests.AddOrUpdate((method.ToUpperInvariant(), $"{statusCode / 100}xx"), 1, (_, v) => v + 1);
        Interlocked.Add(ref _durationTicks, elapsed.Ticks);
        Interlocked.Increment(ref _count);
    }

    public IReadOnlyDictionary<(string Method, string Status), long> Requests => _requests;
    public double DurationSecondsSum => TimeSpan.FromTicks(Interlocked.Read(ref _durationTicks)).TotalSeconds;
    public long Count => Interlocked.Read(ref _count);
}

/// <summary>Middleware: рахує запити до /api (без /metrics і статики).</summary>
public sealed class ApiMetricsMiddleware(RequestDelegate next, ApiMetrics metrics, MonitoringOptions options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        // без токена /metrics вимкнено, тож лічильники не потрібні й запити не обліковуються
        if (string.IsNullOrWhiteSpace(options.MetricsToken) || !context.Request.Path.StartsWithSegments("/api")) { await next(context); return; }
        var sw = Stopwatch.StartNew();
        try { await next(context); }
        finally { metrics.Record(context.Request.Method, context.Response.StatusCode, sw.Elapsed); }
    }
}

/// <summary>Стан резервного копіювання з файлів скриптів tools/deploy/pg-backup.sh і pg-backup-verify.sh.</summary>
public sealed record BackupStatus(bool Configured, DateTime? LastBackupAt, string? LastBackupFile, long? LastBackupSizeBytes,
    DateTime? LastVerifyAt, bool? LastVerifyOk, string? LastVerifyError, int? VerifiedTables, long? VerifiedRows, double? BackupAgeHours, string Level, string Message)
{
    public static BackupStatus Read(MonitoringOptions o, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(o.BackupStatusDir))
            return new(false, null, null, null, null, null, null, null, null, null, "NOT_CONFIGURED", "Стан резервного копіювання не відстежується (Monitoring:BackupStatusDir)");
        DateTime? lastAt = null; string? file = null; long? size = null;
        var backupJson = Path.Combine(o.BackupStatusDir, "backup_last.json");
        var lastOk = Path.Combine(o.BackupStatusDir, "last_ok");
        try
        {
            if (File.Exists(backupJson))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(backupJson));
                var r = doc.RootElement;
                lastAt = Utc(r, "finishedAt");
                file = r.TryGetProperty("file", out var f) ? f.GetString() : null;
                size = r.TryGetProperty("sizeBytes", out var sz) && sz.TryGetInt64(out var v) ? v : null;
            }
            else if (File.Exists(lastOk) && DateTime.TryParse(File.ReadAllText(lastOk).Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t))
                lastAt = t;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { /* стан нечитабельний = копії немає */ }

        DateTime? verifyAt = null; bool? verifyOk = null; string? verifyError = null; int? tables = null; long? rows = null;
        var verifyJson = Path.Combine(o.BackupStatusDir, "verify_last.json");
        try
        {
            if (File.Exists(verifyJson))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(verifyJson));
                var r = doc.RootElement;
                verifyAt = Utc(r, "verifiedAt");
                verifyOk = r.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True;
                verifyError = r.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
                tables = r.TryGetProperty("tables", out var tb) && tb.TryGetInt32(out var ti) ? ti : null;
                rows = r.TryGetProperty("rows", out var rw) && rw.TryGetInt64(out var ri) ? ri : null;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { verifyOk = false; verifyError = "Файл перевірки нечитабельний: " + ex.Message; }

        double? age = lastAt.HasValue ? Math.Round((nowUtc - lastAt.Value).TotalHours, 2) : null;
        var stale = age == null || age > o.BackupMaxAgeHours;
        var verifyStale = verifyAt == null || (nowUtc - verifyAt.Value).TotalDays > o.VerifyMaxAgeDays;
        var level = stale || verifyOk == false || verifyStale ? "PROBLEM" : "OK";
        var message = stale ? (lastAt == null ? "Резервної копії немає" : $"Остання резервна копія {age:0.#} год тому (норма — до {o.BackupMaxAgeHours} год)")
            : verifyOk == false ? "Перевірка відновлення не пройдена: " + (verifyError ?? "невідома помилка")
            : verifyStale ? (verifyAt == null ? "Перевірки відновлення ще не було" : $"Перевірка відновлення застаріла (понад {o.VerifyMaxAgeDays} дн.)")
            : "Резервна копія свіжа, відновлення перевірено";
        return new(true, lastAt, file, size, verifyAt, verifyOk, verifyError, tables, rows, age, level, message);
    }

    private static DateTime? Utc(JsonElement r, string name) =>
        r.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String && DateTime.TryParse(p.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : null;
}

public sealed class MonitoringService
{
    private readonly LisDbContext _db;
    private readonly ConnectorService _connectors;
    private readonly MonitoringOptions _options;
    private readonly IEnumerable<INotifyChannelProvider> _providers;
    private readonly ICurrentEmployee _me;
    private readonly ILogger<MonitoringService> _log;

    public MonitoringService(LisDbContext db, ConnectorService connectors, MonitoringOptions options, IEnumerable<INotifyChannelProvider> providers, ICurrentEmployee me, ILogger<MonitoringService> log)
    { _db = db; _connectors = connectors; _options = options; _providers = providers; _me = me; _log = log; }

    private sealed record Condition(string Kind, string Severity, string ObjectId, string? ObjectName, string Message, long? Value);

    /// <summary>Перевірка умов поточної організації: нові сповіщення створюються (і надсилаються листом), зниклі — закриваються.</summary>
    public async Task<MonitoringCheckResult> EvaluateAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var gateway = await _connectors.GatewayStatusAsync();
        var conditions = new List<Condition>();
        var onlineConnectors = gateway.Connectors.Where(c => c.IsOnline).Select(c => c.Id).ToHashSet();
        foreach (var c in gateway.Connectors)
        {
            // лише зареєстровані й не вимкнені: PENDING ще не встановлено, DISABLED — свідомо вимкнено
            if (c.Status is not (LisStateMachine.ConnectorActive or LisStateMachine.ConnectorOffline)) continue;
            if (!c.IsOnline)
                conditions.Add(new(MonitoringAlertKinds.ConnectorOffline, MonitoringSeverities.Critical, c.Id, c.Name,
                    c.HeartbeatAgeSec is { } age ? $"Коннектор «{c.Name}» не на зв'язку {Minutes(age)}" : $"Коннектор «{c.Name}» не надсилав heartbeat",
                    c.HeartbeatAgeSec is { } a ? a / 60 : null));
            if (c.BufferedCount >= Math.Max(1, _options.BufferThreshold))
                conditions.Add(new(MonitoringAlertKinds.BufferOverflow, MonitoringSeverities.Warning, c.Id, c.Name,
                    $"У буфері коннектора «{c.Name}» {c.BufferedCount} невідправлених елементів (поріг {_options.BufferThreshold})", c.BufferedCount));
        }
        // Прилад «на зв'язку» лише поки його коннектор надсилає heartbeat: без коннектора або з мовчазним коннектором — не на зв'язку
        var lostLink = gateway.Analyzers.Where(a => !a.IsOnline).Select(a => a.Id).ToHashSet();
        foreach (var a in await _db.Analyzers.Where(a => a.IsOnline && lostLink.Contains(a.Id)).ToListAsync(ct))
        {
            a.IsOnline = false;
            a.OfflineSince ??= now;
        }
        var rawOnline = await _db.Analyzers.AsNoTracking().Where(a => a.RecordState != RecordStates.Deleted && a.IsOnline).Select(a => a.Id).ToListAsync(ct);
        foreach (var a in gateway.Analyzers.Where(a => a.IsActive && a.ConnectorId != null && onlineConnectors.Contains(a.ConnectorId) && !rawOnline.Contains(a.Id)))
        {
            // прилад, якого ніколи не було на зв'язку (OfflineSince порожній), не «зупинився» — він ще не підключений
            if (a.OfflineSince is not { } since || (now - since).TotalMinutes < _options.AnalyzerStoppedMinutes) continue;
            conditions.Add(new(MonitoringAlertKinds.AnalyzerStopped, MonitoringSeverities.Critical, a.Id, a.Name,
                $"Аналізатор «{a.Name}» без зв'язку з коннектором {Minutes((long)(now - since).TotalSeconds)}" + (a.LastError is { Length: > 0 } e ? $": {e}" : ""),
                (long)(now - since).TotalMinutes));
        }
        var backup = BackupStatus.Read(_options, now);
        if (backup.Configured)
        {
            if (backup.BackupAgeHours == null || backup.BackupAgeHours > _options.BackupMaxAgeHours)
                conditions.Add(new(MonitoringAlertKinds.BackupStale, MonitoringSeverities.Critical, "backup", "Резервне копіювання БД", backup.LastBackupAt == null ? "Резервної копії БД немає" : $"Остання резервна копія БД {backup.BackupAgeHours:0.#} год тому", backup.BackupAgeHours is { } h ? (long)h : null));
            if (backup.LastVerifyOk == false || backup.LastVerifyAt == null || (now - backup.LastVerifyAt.Value).TotalDays > _options.VerifyMaxAgeDays)
                conditions.Add(new(MonitoringAlertKinds.BackupVerifyFailed, MonitoringSeverities.Warning, "backup", "Перевірка відновлення",
                    backup.LastVerifyOk == false ? "Перевірка відновлення з резервної копії не пройдена: " + (backup.LastVerifyError ?? "невідома помилка")
                        : backup.LastVerifyAt == null ? "Перевірки відновлення з резервної копії ще не було" : $"Перевірка відновлення застаріла (понад {_options.VerifyMaxAgeDays} дн.)", null));
        }

        var open = await _db.MonitoringAlerts.Where(x => x.ResolvedAt == null).ToListAsync(ct);
        var raised = new List<LabMonitoringAlert>();
        foreach (var c in conditions)
        {
            var existing = open.FirstOrDefault(x => x.Kind == c.Kind && x.ObjectId == c.ObjectId);
            if (existing != null) { existing.LastSeenAt = now; existing.Value = c.Value; existing.Message = c.Message; existing.ObjectName = c.ObjectName; continue; }
            var alert = new LabMonitoringAlert { Kind = c.Kind, Severity = c.Severity, ObjectId = c.ObjectId, ObjectName = c.ObjectName, Message = c.Message, Value = c.Value, RaisedAt = now, LastSeenAt = now };
            _db.MonitoringAlerts.Add(alert);
            raised.Add(alert);
        }
        var resolved = open.Where(x => !conditions.Any(c => c.Kind == x.Kind && c.ObjectId == x.ObjectId)).ToList();
        foreach (var x in resolved) x.ResolvedAt = now;
        await _db.SaveChangesAsync(ct);
        if (raised.Count > 0) await NotifyAsync(raised, ct);
        return new MonitoringCheckResult(raised.Count, resolved.Count, open.Count - resolved.Count + raised.Count, now);
    }

    private static string Minutes(long seconds) => seconds >= 3600 ? $"{seconds / 3600} год {seconds % 3600 / 60} хв" : $"{Math.Max(1, seconds / 60)} хв";

    /// <summary>Лист адміністратору на кожне нове сповіщення. Канал не налаштовано або адрес немає — NOT_CONFIGURED (сповіщення лишається в ЛІС).</summary>
    private async Task NotifyAsync(List<LabMonitoringAlert> alerts, CancellationToken ct)
    {
        var email = _providers.FirstOrDefault(p => p.Channel == NotifyChannels.Email);
        var recipients = (_options.AlertEmails ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        if (recipients.Count == 0 && (await _db.Requisites.AsNoTracking().Select(r => r.Email).FirstOrDefaultAsync(ct)) is { Length: > 0 } orgEmail) recipients.Add(orgEmail);
        var orgName = await _db.Tenants.AsNoTracking().Select(t => t.Name).FirstOrDefaultAsync(ct);
        foreach (var a in alerts)
        {
            a.NotifiedAt = DateTime.UtcNow;
            if (email == null || !email.IsConfigured || recipients.Count == 0)
            {
                a.NotifyStatus = "NOT_CONFIGURED";
                a.NotifyError = email?.IsConfigured == true ? "Немає адреси адміністратора (Monitoring:AlertEmails або e-mail у реквізитах)" : "Канал електронної пошти не налаштовано";
                continue;
            }
            var errors = new List<string>();
            foreach (var to in recipients)
            {
                var r = await email.SendAsync(new NotifyMessage(a.Id, NotifyChannels.Email, to, $"[ЛІС] {MonitoringAlertKinds.Label(a.Kind)}: {a.ObjectName}",
                    $"{a.Message}\n\nОрганізація: {orgName}\nВиявлено: {a.RaisedAt:yyyy-MM-dd HH:mm} UTC\nСерйозність: {a.Severity}\n\nСповіщення закриється автоматично, коли умова зникне. Перелік — ЛІС → Аналізатори → Моніторинг."), ct);
                if (!r.Ok) errors.Add($"{to}: {r.Error}");
            }
            a.NotifyStatus = errors.Count == 0 ? "SENT" : "FAILED";
            a.NotifyError = errors.Count == 0 ? null : string.Join("; ", errors)[..Math.Min(512, string.Join("; ", errors).Length)];
        }
        await _db.SaveChangesAsync(ct);
    }

    public async Task<object> AlertsAsync(bool openOnly)
    {
        var q = _db.MonitoringAlerts.AsNoTracking();
        if (openOnly) q = q.Where(a => a.ResolvedAt == null);
        var items = await q.OrderByDescending(a => a.RaisedAt).Take(500).ToListAsync();
        return items.Select(a => new
        {
            a.Id, a.Kind, kindLabel = MonitoringAlertKinds.Label(a.Kind), a.Severity, a.ObjectId, a.ObjectName, a.Message, a.Value,
            a.RaisedAt, a.LastSeenAt, a.ResolvedAt, isOpen = a.ResolvedAt == null, a.AcknowledgedAt, a.AcknowledgedById, a.NotifyStatus, a.NotifiedAt, a.NotifyError
        }).ToList();
    }

    public async Task<object> AcknowledgeAsync(string id)
    {
        var a = await _db.MonitoringAlerts.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Сповіщення моніторингу", id);
        if (a.AcknowledgedAt == null) { a.AcknowledgedAt = DateTime.UtcNow; a.AcknowledgedById = _me.EmployeeId; await _db.SaveChangesAsync(); }
        return new { a.Id, a.AcknowledgedAt, a.AcknowledgedById };
    }

    /// <summary>Зведення для екрана «Моніторинг»: шлюз, резервні копії, відкриті сповіщення.</summary>
    public async Task<object> StatusAsync()
    {
        var gateway = await _connectors.GatewayStatusAsync();
        var backup = BackupStatus.Read(_options, DateTime.UtcNow);
        var open = await _db.MonitoringAlerts.AsNoTracking().Where(a => a.ResolvedAt == null).GroupBy(a => a.Kind).Select(g => new { kind = g.Key, count = g.Count() }).ToListAsync();
        return new
        {
            gateway = new { gateway.AnalyzersOnline, gateway.AnalyzersActive, gateway.ConnectorsOnline, gateway.ConnectorsTotal, gateway.Label, gateway.Level, connectors = gateway.Connectors, analyzers = gateway.Analyzers.Where(a => a.IsActive) },
            backup,
            openAlerts = open,
            thresholds = new { _options.BufferThreshold, _options.AnalyzerStoppedMinutes, _options.BackupMaxAgeHours, _options.VerifyMaxAgeDays },
            metricsEnabled = !string.IsNullOrWhiteSpace(_options.MetricsToken)
        };
    }
}

public sealed record MonitoringCheckResult(int Raised, int Resolved, int Open, DateTime CheckedAt);

/// <summary>Метрики Prometheus (text exposition format 0.0.4) по всіх організаціях інсталяції.</summary>
public static class PrometheusMetrics
{
    public static async Task<string> RenderAsync(IServiceProvider services, CancellationToken ct)
    {
        var sb = new StringBuilder();
        var api = services.GetRequiredService<ApiMetrics>();
        var options = services.GetRequiredService<MonitoringOptions>();
        void Help(string name, string type, string help) { sb.Append("# HELP ").Append(name).Append(' ').Append(help).Append('\n').Append("# TYPE ").Append(name).Append(' ').Append(type).Append('\n'); }
        void Line(string name, double value, params (string K, string V)[] labels)
        {
            sb.Append(name);
            if (labels.Length > 0) sb.Append('{').Append(string.Join(",", labels.Select(l => $"{l.K}=\"{Escape(l.V)}\""))).Append('}');
            sb.Append(' ').Append(value.ToString("0.###", CultureInfo.InvariantCulture)).Append('\n');
        }

        Help("medlink_lis_up", "gauge", "API ЛІС працює");
        Line("medlink_lis_up", 1, ("version", "4.0.0"));
        Help("medlink_lis_uptime_seconds", "gauge", "Час роботи процесу API");
        Line("medlink_lis_uptime_seconds", Math.Round((DateTime.UtcNow - api.StartedAtUtc).TotalSeconds));
        Help("medlink_lis_process_working_set_bytes", "gauge", "Пам'ять процесу API");
        Line("medlink_lis_process_working_set_bytes", Environment.WorkingSet);
        Help("medlink_lis_http_requests_total", "counter", "Запити до /api за методом і класом статусу");
        foreach (var ((method, status), count) in api.Requests.OrderBy(k => k.Key.Method).ThenBy(k => k.Key.Status))
            Line("medlink_lis_http_requests_total", count, ("method", method), ("status", status));
        Help("medlink_lis_http_request_duration_seconds", "summary", "Тривалість запитів до /api");
        Line("medlink_lis_http_request_duration_seconds_sum", api.DurationSecondsSum);
        Line("medlink_lis_http_request_duration_seconds_count", api.Count);

        bool dbUp;
        List<(string Id, string Name)> tenants = new();
        using (var scope = services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            try
            {
                dbUp = await db.Database.CanConnectAsync(ct);
                if (dbUp) tenants = (await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().OrderBy(t => t.Name).Select(t => new { t.Id, t.Name }).ToListAsync(ct), ct)).Select(t => (t.Id, t.Name)).ToList();
            }
            catch (Exception) { dbUp = false; }
        }
        Help("medlink_lis_db_up", "gauge", "З'єднання з PostgreSQL");
        Line("medlink_lis_db_up", dbUp ? 1 : 0);

        var backup = BackupStatus.Read(options, DateTime.UtcNow);
        if (backup.Configured)
        {
            Help("medlink_lis_backup_last_success_timestamp_seconds", "gauge", "Час останньої успішної резервної копії (Unix)");
            Line("medlink_lis_backup_last_success_timestamp_seconds", backup.LastBackupAt is { } b ? new DateTimeOffset(b, TimeSpan.Zero).ToUnixTimeSeconds() : 0);
            Help("medlink_lis_backup_age_hours", "gauge", "Вік останньої резервної копії, год");
            Line("medlink_lis_backup_age_hours", backup.BackupAgeHours ?? -1);
            Help("medlink_lis_backup_verify_ok", "gauge", "Остання перевірка відновлення пройдена (1/0)");
            Line("medlink_lis_backup_verify_ok", backup.LastVerifyOk == true ? 1 : 0);
        }

        var connectorLines = new StringBuilder();
        Help("medlink_lis_analyzers_active", "gauge", "Активні аналізатори організації");
        var perTenant = new List<(string Tenant, GatewayStatus Gateway, List<(string Kind, int Count)> Alerts)>();
        foreach (var (tenantId, _) in tenants)
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            try
            {
                var result = await db.RunAsTenantAsync(tenantId, async () =>
                {
                    var gw = await scope.ServiceProvider.GetRequiredService<ConnectorService>().GatewayStatusAsync();
                    var alerts = await db.MonitoringAlerts.AsNoTracking().Where(a => a.ResolvedAt == null).GroupBy(a => a.Kind).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
                    return (gw, alerts.Select(a => (a.Key, a.Count)).ToList());
                }, ct);
                perTenant.Add((tenantId, result.gw, result.Item2));
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { services.GetRequiredService<ILogger<MonitoringService>>().LogWarning(ex, "Метрики організації {TenantId} не зібрано", tenantId); }
        }
        foreach (var (t, gw, _) in perTenant) Line("medlink_lis_analyzers_active", gw.AnalyzersActive, ("tenant", t));
        Help("medlink_lis_analyzers_online", "gauge", "Активні аналізатори на зв'язку");
        foreach (var (t, gw, _) in perTenant) Line("medlink_lis_analyzers_online", gw.AnalyzersOnline, ("tenant", t));
        Help("medlink_lis_analyzer_online", "gauge", "Аналізатор на зв'язку (1/0)");
        foreach (var (t, gw, _) in perTenant)
            foreach (var a in gw.Analyzers.Where(a => a.IsActive))
                Line("medlink_lis_analyzer_online", a.IsOnline ? 1 : 0, ("tenant", t), ("analyzer_id", a.Id), ("analyzer", a.Code));
        Help("medlink_lis_connector_online", "gauge", "Коннектор на зв'язку за heartbeat (1/0)");
        foreach (var (t, gw, _) in perTenant)
            foreach (var c in gw.Connectors.Where(c => c.Status != LisStateMachine.ConnectorDisabled))
                Line("medlink_lis_connector_online", c.IsOnline ? 1 : 0, ("tenant", t), ("connector_id", c.Id), ("connector", c.Name), ("status", c.Status));
        Help("medlink_lis_connector_heartbeat_age_seconds", "gauge", "Секунд від останнього heartbeat коннектора");
        foreach (var (t, gw, _) in perTenant)
            foreach (var c in gw.Connectors.Where(c => c.HeartbeatAgeSec != null && c.Status != LisStateMachine.ConnectorDisabled))
                Line("medlink_lis_connector_heartbeat_age_seconds", c.HeartbeatAgeSec!.Value, ("tenant", t), ("connector_id", c.Id), ("connector", c.Name));
        Help("medlink_lis_connector_buffered_items", "gauge", "Елементів у офлайн-буфері коннектора (за heartbeat)");
        foreach (var (t, gw, _) in perTenant)
            foreach (var c in gw.Connectors.Where(c => c.Status != LisStateMachine.ConnectorDisabled))
                Line("medlink_lis_connector_buffered_items", c.BufferedCount, ("tenant", t), ("connector_id", c.Id), ("connector", c.Name));
        Help("medlink_lis_monitoring_alerts_open", "gauge", "Відкриті сповіщення моніторингу за видом");
        foreach (var (t, _, alerts) in perTenant)
            foreach (var kind in MonitoringAlertKinds.All)
                Line("medlink_lis_monitoring_alerts_open", alerts.FirstOrDefault(a => a.Kind == kind).Count, ("tenant", t), ("kind", kind));
        return sb.ToString();
    }

    private static string Escape(string v) => v.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n");
}

/// <summary>Фонова перевірка моніторингу по всіх організаціях.</summary>
public sealed class MonitoringWorker(IServiceScopeFactory scopes, MonitoringOptions options, IHostEnvironment env, ILogger<MonitoringWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.IsWorkerEnabled(env)) return;
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); } catch (OperationCanceledException) { return; }
        var interval = TimeSpan.FromSeconds(Math.Max(15, options.CheckIntervalSec));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PlatformTenantLoop.ForEachTenantAsync(scopes, log, "моніторинг", async ct =>
                {
                    using var scope = scopes.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                    var r = await db.RunInTenantAsync(() => scope.ServiceProvider.GetRequiredService<MonitoringService>().EvaluateAsync(ct), ct);
                    return r.Raised;
                }, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "Помилка перевірки моніторингу"); }
            try { await Task.Delay(interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
