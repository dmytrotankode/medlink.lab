// PWA кур'єра (FR-GAP-071): мобільна сторінка зі скануванням передач. Браузер накопичує події в офлайн-черзі (localStorage) і синхронізує
// їх пакетом, коли з'являється зв'язок. Кожна подія має client_event_id: повторна синхронізація не дублює контрольну точку.
// Відскановано можна маніфест (номер), транспортний контейнер (штрихкод) або пробірку (штрихкод / рулонний) — визначається маніфест у дорозі.
// PICKUP — кур'єр забрав передачу на пункті (маніфест CREATED відправляється), STOP — проміжна точка, ARRIVAL — передав у лабораторію.
// Кожна прийнята подія = контрольна точка маршруту (lab_courier_checkpoint) з геоміткою й температурою → трекінг і звіт порушень (FR-PRE-007).
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class CourierScanEvent
{
    public string ClientEventId { get; set; } = "";
    public string Code { get; set; } = "";
    /// <summary>PICKUP | STOP | ARRIVAL.</summary>
    public string Action { get; set; } = "";
    /// <summary>Пункт контрольної точки; для PICKUP — типово пункт відправлення, для ARRIVAL — лабораторія призначення.</summary>
    public string? DepartmentId { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? AccuracyM { get; set; }
    public double? Temperature { get; set; }
    public DateTime? ScannedAt { get; set; }
    public string? Note { get; set; }
}

public sealed class CourierSyncRequest
{
    public string? DeviceId { get; set; }
    public List<CourierScanEvent> Events { get; set; } = new();
}

/// <summary>Результат обробки події: OK | DUPLICATE (уже синхронізовано; originalResult — результат першої обробки) | REJECTED.</summary>
public sealed record CourierScanOutcome(string ClientEventId, string Result, string? OriginalResult, string? Message, string? ManifestId, string? ManifestNumber);

public sealed class CourierService
{
    public const int MaxBatch = 200;
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly LogisticsService _logistics;

    public CourierService(LisDbContext db, IAuditService audit, ICurrentEmployee current, LogisticsService logistics)
    {
        _db = db; _audit = audit; _current = current; _logistics = logistics;
    }

    /// <summary>Синхронізація офлайн-черги: кожна подія обробляється окремо (помилка однієї не зупиняє інші); результат — по кожній події.</summary>
    public async Task<object> SyncAsync(CourierSyncRequest req)
    {
        if (req.Events.Count == 0) throw ValidationException.Field("events", "Немає подій для синхронізації");
        if (req.Events.Count > MaxBatch) throw ValidationException.Field("events", $"За один запит — не більше {MaxBatch} подій");
        var results = new List<CourierScanOutcome>();
        foreach (var e in req.Events.OrderBy(e => e.ScannedAt ?? DateTime.UtcNow))
            results.Add(await ProcessAsync(e, req.DeviceId));
        return new { accepted = results.Count(r => r.Result == "OK"), duplicates = results.Count(r => r.Result == "DUPLICATE"), rejected = results.Count(r => r.Result == "REJECTED"), results };
    }

    private async Task<CourierScanOutcome> ProcessAsync(CourierScanEvent e, string? deviceId)
    {
        var clientId = (e.ClientEventId ?? "").Trim();
        if (clientId.Length is < 8 or > 64) return Outcome(clientId, "REJECTED", "Некоректний ідентифікатор події (8–64 символи)", null);
        var existing = await _db.CourierScans.AsNoTracking().FirstOrDefaultAsync(s => s.ClientEventId == clientId);
        if (existing != null) return Outcome(clientId, "DUPLICATE", existing.Message ?? "Подію вже синхронізовано", existing.ManifestId, existing.Result);

        var action = (e.Action ?? "").Trim().ToUpperInvariant();
        var scan = new LabCourierScan
        {
            ClientEventId = clientId, Code = Cut((e.Code ?? "").Trim(), 64), Action = Cut(action, 16), Latitude = e.Latitude, Longitude = e.Longitude, AccuracyM = e.AccuracyM,
            Temperature = e.Temperature, ScannedAt = Utc(e.ScannedAt) ?? DateTime.UtcNow, SyncedAt = DateTime.UtcNow, CourierId = _current.EmployeeId, DeviceId = Cut(deviceId, 128),
            TenantId = _db.CurrentTenantId
        };
        try
        {
            if (!CheckpointKinds.All.Contains(action)) throw ValidationException.Field("action", "Дія: PICKUP, STOP або ARRIVAL");
            if (scan.Code.Length == 0) throw ValidationException.Field("code", "Порожній код");
            if (e.Latitude is < -90 or > 90 || e.Longitude is < -180 or > 180) throw ValidationException.Field("latitude", "Некоректна геомітка");
            if (scan.ScannedAt > DateTime.UtcNow.AddMinutes(5)) throw ValidationException.Field("scannedAt", "Час сканування не може бути в майбутньому");
            var m = await ResolveManifestAsync(scan.Code) ?? throw new NotFoundException($"За кодом {scan.Code} не знайдено передачі (маніфесту, контейнера або пробірки в дорозі)");
            scan.ManifestId = m.Id;
            if (action == CheckpointKinds.Pickup && m.Status == LisStateMachine.ManifestCreated)
            {
                await _logistics.DispatchAsync(m.Id); // кур'єр забрав передачу — маніфест і пробірки «в дорозі»
                await _db.Entry(m).ReloadAsync();
            }
            if (m.Status != LisStateMachine.ManifestDispatched)
                throw new ConflictException($"Маніфест {m.ManifestNumber} має статус «{UkLabels.Status(LisEntities.Manifest, m.Status)}»: сканування кур'єром — лише для передач у дорозі");
            var departmentId = !string.IsNullOrWhiteSpace(e.DepartmentId) ? e.DepartmentId.Trim()
                : action == CheckpointKinds.Pickup ? m.OriginDepartmentId : action == CheckpointKinds.Arrival ? m.DestinationDepartmentId : null;
            if (departmentId == null || !await _db.Divisions.AsNoTracking().AnyAsync(d => d.Id == departmentId)) throw ValidationException.Field("departmentId", "Вкажіть пункт контрольної точки");
            if (m.DispatchedAt.HasValue && scan.ScannedAt < m.DispatchedAt.Value.AddMinutes(-1) && action != CheckpointKinds.Pickup) scan.ScannedAt = m.DispatchedAt.Value;
            var cp = new LabCourierCheckpoint
            {
                ManifestId = m.Id, DepartmentId = departmentId, Kind = action, ScannedAt = scan.ScannedAt, ScannedById = _current.EmployeeId, Temperature = e.Temperature,
                Latitude = e.Latitude, Longitude = e.Longitude, Note = Cut(string.IsNullOrWhiteSpace(e.Note) ? $"PWA кур'єра{(scan.SyncedAt - scan.ScannedAt > TimeSpan.FromMinutes(2) ? " (офлайн)" : "")}" : e.Note.Trim(), 512),
                TenantId = _db.CurrentTenantId
            };
            _db.CourierCheckpoints.Add(cp);
            scan.DepartmentId = departmentId; scan.CheckpointId = cp.Id; scan.Result = "OK";
            scan.Message = $"{ActionLabel(action)}: маніфест {m.ManifestNumber}";
            _audit.Log("COURIER_SCAN", "lab_sample_logistics", m.Id, null, new { action, scan.Code, scan.Latitude, scan.Longitude, scan.Temperature, scan.ScannedAt, offline = scan.SyncedAt - scan.ScannedAt > TimeSpan.FromMinutes(2) });
            _db.CourierScans.Add(scan);
            await _db.SaveChangesAsync();
            return Outcome(clientId, "OK", scan.Message, m.Id, null, m.ManifestNumber);
        }
        catch (Exception ex) when (ex is ValidationException or ConflictException or NotFoundException or ForbiddenException)
        {
            // відхилена подія теж фіксується (щоб офлайн-черга не повторювала її безкінечно) — без контрольної точки
            foreach (var entry in _db.ChangeTracker.Entries().Where(x => x.State is EntityState.Added or EntityState.Modified).ToList()) entry.State = entry.State == EntityState.Added ? EntityState.Detached : EntityState.Unchanged;
            scan.Result = "REJECTED"; scan.Message = Cut(ex.Message, 512); scan.CheckpointId = null;
            _db.CourierScans.Add(scan);
            await _db.SaveChangesAsync();
            return Outcome(clientId, "REJECTED", scan.Message, scan.ManifestId);
        }
    }

    /// <summary>Маніфест за кодом: номер/ID маніфесту, штрихкод транспортного контейнера або штрихкод пробірки, що зараз у передачі.</summary>
    private async Task<LabSampleLogistics?> ResolveManifestAsync(string code)
    {
        var m = await _db.Logistics.FirstOrDefaultAsync(x => (x.ManifestNumber == code || x.Id == code) && x.RecordState != RecordStates.Deleted);
        if (m != null) return m;
        var containerManifest = await _db.TransportContainers.AsNoTracking().Where(c => c.Barcode == code && c.ManifestId != null).OrderByDescending(c => c.CreatedOn).Select(c => c.ManifestId).FirstOrDefaultAsync();
        if (containerManifest != null) return await _db.Logistics.FirstOrDefaultAsync(x => x.Id == containerManifest);
        var sampleId = await _db.Samples.AsNoTracking().Where(s => s.Barcode == code || s.ExternalBarcode == code).Select(s => s.Id).FirstOrDefaultAsync();
        if (sampleId == null) return null;
        var manifestId = await _db.LogisticsItems.AsNoTracking().Where(i => i.SampleId == sampleId && i.Logistics!.Status != LisStateMachine.ManifestReceived && i.Logistics.Status != LisStateMachine.ManifestRejected)
            .OrderByDescending(i => i.CreatedOn).Select(i => i.LogisticsId).FirstOrDefaultAsync();
        return manifestId == null ? null : await _db.Logistics.FirstOrDefaultAsync(x => x.Id == manifestId);
    }

    /// <summary>Журнал сканувань кур'єрів (для лабораторії): геомітки, температура, офлайн-затримка, відхилені події.</summary>
    public async Task<List<object>> ScansAsync(string? manifestId, DateTime? from, DateTime? to)
    {
        var q = _db.CourierScans.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(manifestId)) q = q.Where(s => s.ManifestId == manifestId);
        if (from.HasValue) q = q.Where(s => s.ScannedAt >= from.Value);
        if (to.HasValue) q = q.Where(s => s.ScannedAt < (to.Value.TimeOfDay == TimeSpan.Zero ? to.Value.AddDays(1) : to.Value));
        var rows = await q.OrderByDescending(s => s.ScannedAt).Take(500).ToListAsync();
        return rows.Select(s => (object)new
        {
            s.Id, s.ClientEventId, s.Code, s.Action, s.DepartmentId, s.ManifestId, s.CheckpointId, s.Latitude, s.Longitude, s.AccuracyM, s.Temperature,
            s.ScannedAt, s.SyncedAt, offlineMinutes = (int)Math.Max(0, (s.SyncedAt - s.ScannedAt).TotalMinutes), s.CourierId, s.DeviceId, s.Result, s.Message
        }).ToList();
    }


    /// <summary>Маршрути, призначені поточному кур'єру, з пунктами і відкритими передачами; співробітник без ролі кур'єра бачить усі діючі маршрути.</summary>
    public async Task<List<object>> MyRoutesAsync()
    {
        var mine = !string.IsNullOrEmpty(_current.EmployeeId) && _current.LabRoles.Contains(LabRoles.Courier);
        var q = _db.CourierRoutes.AsNoTracking().Include(r => r.Points).ThenInclude(p => p.Department).Where(r => r.RecordState != RecordStates.Deleted && r.IsActive);
        if (mine) q = q.Where(r => r.CourierEmployeeId == _current.EmployeeId);
        var routes = await q.OrderBy(r => r.Code).ToListAsync();
        var ids = routes.Select(r => r.Id).ToList();
        var open = await _db.Logistics.AsNoTracking().Include(m => m.OriginDepartment).Include(m => m.DestinationDepartment)
            .Where(m => m.RouteId != null && ids.Contains(m.RouteId) && m.RecordState != RecordStates.Deleted && (m.Status == LisStateMachine.ManifestCreated || m.Status == LisStateMachine.ManifestDispatched))
            .OrderBy(m => m.CreatedOn).ToListAsync();
        return routes.Select(r => (object)new
        {
            r.Id, r.Code, r.Name, r.MaxTransitMinutes,
            points = r.Points.OrderBy(p => p.Seq).Select(p => new { p.Seq, p.DepartmentId, departmentName = p.Department?.Name, p.PlannedOffsetMinutes }),
            manifests = open.Where(m => m.RouteId == r.Id).Select(m => new { m.Id, m.ManifestNumber, m.Status, origin = m.OriginDepartment?.Name, destination = m.DestinationDepartment?.Name })
        }).ToList();
    }

    /// <summary>Геомітки маршруту: контрольні точки його передач із координатами за період (типово 7 діб), від найстаріших до найновіших.</summary>
    public async Task<object> RouteGeoAsync(string routeId, DateTime? from, DateTime? to)
    {
        var route = await _db.CourierRoutes.AsNoTracking().FirstOrDefaultAsync(r => (r.Id == routeId || r.Code == routeId) && r.RecordState != RecordStates.Deleted)
                    ?? throw NotFoundException.For("Маршрут кур'єра", routeId);
        var since = from ?? DateTime.UtcNow.AddDays(-7);
        var until = to ?? DateTime.UtcNow.AddDays(1);
        var manifests = await _db.Logistics.AsNoTracking().Where(m => m.RouteId == route.Id).Select(m => new { m.Id, m.ManifestNumber }).ToListAsync();
        var byId = manifests.ToDictionary(m => m.Id, m => m.ManifestNumber);
        var ids = byId.Keys.ToList();
        var cps = await _db.CourierCheckpoints.AsNoTracking().Include(c => c.Department)
            .Where(c => ids.Contains(c.ManifestId) && c.Latitude != null && c.Longitude != null && c.ScannedAt >= since && c.ScannedAt < until)
            .OrderBy(c => c.ScannedAt).Take(1000).ToListAsync();
        return new
        {
            routeId = route.Id, route.Code, route.Name, total = cps.Count,
            points = cps.Select(c => new { c.Id, kind = c.Kind, c.ScannedAt, c.Latitude, c.Longitude, departmentName = c.Department?.Name, manifestNumber = byId.GetValueOrDefault(c.ManifestId), c.Temperature })
        };
    }

    private static CourierScanOutcome Outcome(string clientEventId, string result, string? message, string? manifestId, string? originalResult = null, string? manifestNumber = null) =>
        new(clientEventId, result, originalResult, message, manifestId, manifestNumber);

    private static string ActionLabel(string a) => a switch { CheckpointKinds.Pickup => "Забрано на пункті", CheckpointKinds.Arrival => "Передано в лабораторію", _ => "Контрольна точка" };
    private static DateTime? Utc(DateTime? t) => t == null ? null : t.Value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(t.Value, DateTimeKind.Utc) : t.Value.ToUniversalTime();
    private static string Cut(string? s, int max) => s == null ? "" : s.Length > max ? s[..max] : s;
}
