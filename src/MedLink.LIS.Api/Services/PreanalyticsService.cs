using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Barcodes;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public static class ExternalBarcodes
{
    private static readonly Regex Format = new(@"^[A-Za-z0-9._\-/]{4,64}$", RegexOptions.Compiled);

    public static string Normalize(string? code)
    {
        var c = (code ?? "").Trim();
        if (!Format.IsMatch(c)) throw ValidationException.Field("barcode", "Штрихкод: 4–64 символи — латинські літери, цифри та . _ - /");
        return c;
    }

    public static async Task BindAsync(LisDbContext db, LabOrderSample sample, string? rawCode, string? employeeId)
    {
        var code = Normalize(rawCode);
        if (sample.Status is not (SampleStatuses.Pending or SampleStatuses.Collected))
            throw new ConflictException($"Пробірка {sample.Barcode} має статус «{UkLabels.Status(LisEntities.Sample, sample.Status)}»: рулонний штрихкод прив'язується лише до пробірки до відправлення в лабораторію") { Code = "SAMPLE_STATE" };
        if (sample.ExternalBarcode == code) return;
        if (code == sample.Barcode) throw new ConflictException("Рулонний штрихкод збігається з внутрішнім штрихкодом цієї пробірки") { Code = "BARCODE_IN_USE" };
        if (sample.ExternalBarcode != null)
            throw new ConflictException($"До пробірки {sample.Barcode} уже прив'язано штрихкод {sample.ExternalBarcode}: спершу зніміть його") { Code = "EXTERNAL_BARCODE_BOUND" };
        var owner = await db.Samples.AsNoTracking().Where(s => s.Id != sample.Id && (s.Barcode == code || s.ExternalBarcode == code)).Select(s => s.Barcode).FirstOrDefaultAsync();
        if (owner != null || await db.TransportContainers.AsNoTracking().AnyAsync(c => c.Barcode == code))
            throw new ConflictException($"Штрихкод {code} уже використовується{(owner != null ? $" пробіркою {owner}" : " транспортним контейнером")}") { Code = "BARCODE_IN_USE" };
        sample.ExternalBarcode = code;
        sample.ExternalBarcodeAt = DateTime.UtcNow;
        sample.ExternalBarcodeById = employeeId;
    }
}

public sealed class CourierRouteRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? CourierName { get; set; }
    public string? CourierPhone { get; set; }
    public string? CourierEmployeeId { get; set; }
    public int? MaxTransitMinutes { get; set; }
    public bool? IsActive { get; set; }
    public List<CourierRoutePointRequest>? Points { get; set; }
}

public sealed class CourierRoutePointRequest
{
    public string DepartmentId { get; set; } = "";
    public int? PlannedOffsetMinutes { get; set; }
}

public sealed class CheckpointRequest
{
    public string DepartmentId { get; set; } = "";
    public string? Kind { get; set; }
    public double? Temperature { get; set; }
    public string? Note { get; set; }
    public DateTime? ScannedAt { get; set; }
}

public sealed class BindBarcodeRequest { public string Barcode { get; set; } = ""; }

public sealed class AssignRouteRequest { public string? RouteId { get; set; } }

public sealed class PreanalyticsService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly SampleService _samples;

    public PreanalyticsService(LisDbContext db, IAuditService audit, ICurrentEmployee current, SampleService samples)
    {
        _db = db; _audit = audit; _current = current; _samples = samples;
    }

    public async Task<object> BindAsync(string idOrBarcode, string barcode)
    {
        var sample = await _samples.LoadAsync(idOrBarcode);
        var before = sample.ExternalBarcode;
        await ExternalBarcodes.BindAsync(_db, sample, barcode, _current.EmployeeId);
        _audit.Log("BIND_EXTERNAL_BARCODE", "lab_order_sample", sample.Id, new { externalBarcode = before }, new { sample.ExternalBarcode, sample.Barcode });
        await _db.SaveChangesAsync();
        return Describe(sample, "BOUND");
    }

    public async Task<object> UnbindAsync(string idOrBarcode)
    {
        var sample = await _samples.LoadAsync(idOrBarcode);
        if (sample.ExternalBarcode == null) throw new ConflictException($"До пробірки {sample.Barcode} рулонний штрихкод не прив'язано");
        if (sample.Status is not (SampleStatuses.Pending or SampleStatuses.Collected))
            throw new ConflictException($"Пробірка {sample.Barcode} уже відправлена або прийнята: штрихкод змінити не можна") { Code = "SAMPLE_STATE" };
        var old = sample.ExternalBarcode;
        sample.ExternalBarcode = null; sample.ExternalBarcodeAt = null; sample.ExternalBarcodeById = null;
        _audit.Log("UNBIND_EXTERNAL_BARCODE", "lab_order_sample", sample.Id, new { externalBarcode = old }, null);
        await _db.SaveChangesAsync();
        return Describe(sample, "UNBOUND");
    }

    public async Task<object> ResolveAsync(string code)
    {
        var c = (code ?? "").Trim();
        if (c.Length == 0) throw ValidationException.Field("code", "Вкажіть штрихкод");
        var sample = await _db.Samples.AsNoTracking().Include(s => s.Order).FirstOrDefaultAsync(s => s.Barcode == c || s.ExternalBarcode == c)
            ?? throw NotFoundException.For("Пробірка зі штрихкодом", c);
        return new
        {
            matchedBy = sample.Barcode == c ? "INTERNAL" : "EXTERNAL",
            sampleId = sample.Id, sample.Barcode, sample.ExternalBarcode, sample.Status, sample.OrderId, orderNumber = sample.Order?.OrderNumber
        };
    }

    private static object Describe(LabOrderSample s, string result) => new { result, sampleId = s.Id, s.Barcode, s.ExternalBarcode, s.ExternalBarcodeAt, s.Status };

    public async Task<object> ReferralSheetAsync(string orderId)
    {
        var o = await _db.Orders.AsNoTracking().Include(x => x.Patient).Include(x => x.Samples).ThenInclude(s => s.TubeType)
            .Include(x => x.Tests).FirstOrDefaultAsync(x => x.Id == orderId || x.OrderNumber == orderId) ?? throw NotFoundException.For("Замовлення", orderId);
        var tubes = o.Samples.Where(s => s.Status != SampleStatuses.Rejected).OrderBy(s => s.GroupNumb).Select(s =>
        {
            var printed = s.ExternalBarcode ?? s.Barcode;
            return new
            {
                sampleId = s.Id, s.Barcode, s.ExternalBarcode, printedCode = printed, tube = s.TubeType?.Name, tubeColor = s.TubeType?.ColorCode,
                svg = Code128Svg.Render(printed), testCodes = o.Tests.Where(t => t.SampleId == s.Id).Select(t => t.TestCode).ToList()
            };
        }).ToList();
        return new
        {
            orderId = o.Id, o.OrderNumber, patientName = o.Patient?.Caption, o.OrderDatetime, o.IsUrgentCito,
            qrText = $"MEDLINK-LIS:{o.OrderNumber}", qrSvg = QrSvg.Render($"MEDLINK-LIS:{o.OrderNumber}", 3, 2),
            orderBarcodeSvg = Code128Svg.Render(new string(o.OrderNumber.Where(char.IsDigit).ToArray()) is { Length: > 0 } d ? d : o.OrderNumber),
            tubes
        };
    }

    public async Task<List<object>> RoutesAsync(bool includeInactive)
    {
        var routes = await _db.CourierRoutes.AsNoTracking().Include(r => r.Points).ThenInclude(p => p.Department)
            .Where(r => r.RecordState != RecordStates.Deleted && (includeInactive || r.IsActive)).OrderBy(r => r.Code).ToListAsync();
        return routes.Select(RouteDto).ToList();
    }

    public async Task<object> RouteAsync(string id) => RouteDto(await LoadRouteAsync(id));

    private async Task<LabCourierRoute> LoadRouteAsync(string id) =>
        await _db.CourierRoutes.Include(r => r.Points).ThenInclude(p => p.Department).FirstOrDefaultAsync(r => (r.Id == id || r.Code == id) && r.RecordState != RecordStates.Deleted)
        ?? throw NotFoundException.For("Маршрут кур'єра", id);

    private static object RouteDto(LabCourierRoute r) => new
    {
        r.Id, r.Code, r.Name, r.CourierName, r.CourierPhone, r.CourierEmployeeId, r.MaxTransitMinutes, r.IsActive,
        points = r.Points.OrderBy(p => p.Seq).Select(p => new { p.Id, p.Seq, p.DepartmentId, departmentName = p.Department?.Name, p.PlannedOffsetMinutes })
    };

    public async Task<object> CreateRouteAsync(CourierRouteRequest req)
    {
        var code = (req.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length is 0 or > 64) throw ValidationException.Field("code", "Вкажіть код маршруту (до 64 символів)");
        if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Вкажіть назву маршруту");
        if (await _db.CourierRoutes.AnyAsync(r => r.Code == code)) throw new ConflictException($"Маршрут з кодом {code} уже існує");
        var route = new LabCourierRoute { Code = code, Name = req.Name.Trim(), CourierName = Trim(req.CourierName), CourierPhone = Trim(req.CourierPhone), CourierEmployeeId = await CourierIdAsync(req.CourierEmployeeId), MaxTransitMinutes = CheckTransit(req.MaxTransitMinutes), IsActive = req.IsActive ?? true };
        _db.CourierRoutes.Add(route);
        await SetPointsAsync(route, req.Points ?? new());
        _audit.Log("CREATE", "lab_courier_route", route.Id, null, new { route.Code, route.Name, points = route.Points.Count });
        await _db.SaveChangesAsync();
        return await RouteAsync(route.Id);
    }

    public async Task<object> UpdateRouteAsync(string id, CourierRouteRequest req)
    {
        var route = await LoadRouteAsync(id);
        var before = new { route.Name, route.CourierName, route.MaxTransitMinutes, route.IsActive, points = route.Points.OrderBy(p => p.Seq).Select(p => p.DepartmentId).ToList() };
        if (req.Name != null) { if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Назва маршруту не може бути порожньою"); route.Name = req.Name.Trim(); }
        if (req.CourierName != null) route.CourierName = Trim(req.CourierName);
        if (req.CourierPhone != null) route.CourierPhone = Trim(req.CourierPhone);
        if (req.CourierEmployeeId != null) route.CourierEmployeeId = await CourierIdAsync(req.CourierEmployeeId);
        if (req.MaxTransitMinutes.HasValue) route.MaxTransitMinutes = CheckTransit(req.MaxTransitMinutes);
        if (req.IsActive.HasValue) route.IsActive = req.IsActive.Value;
        if (req.Points != null)
        {
            _db.CourierRoutePoints.RemoveRange(route.Points.ToList());
            route.Points.Clear();
            await SetPointsAsync(route, req.Points);
        }
        _audit.Log("UPDATE", "lab_courier_route", route.Id, before, req);
        await _db.SaveChangesAsync();
        return await RouteAsync(route.Id);
    }

    public async Task DeleteRouteAsync(string id)
    {
        var route = await LoadRouteAsync(id);
        if (await _db.Logistics.AnyAsync(m => m.RouteId == route.Id))
        {
            route.IsActive = false;
            _audit.Log("DEACTIVATE", "lab_courier_route", route.Id, null, new { route.Code });
        }
        else
        {
            _db.CourierRoutes.Remove(route);
            _audit.Log("DELETE", "lab_courier_route", route.Id, new { route.Code }, null);
        }
        await _db.SaveChangesAsync();
    }

    /// <summary>Співробітник маршруту: має існувати й мати роль кур'єра; порожній рядок знімає прив'язку.</summary>
    private async Task<string?> CourierIdAsync(string? id)
    {
        var v = Trim(id);
        if (v == null) return null;
        var ok = await _db.Employees.AsNoTracking().AnyAsync(e => e.Id == v && e.RecordState != RecordStates.Deleted && e.LabSettings != null && e.LabSettings.IsActive && e.LabSettings.LabRoles.Contains(LabRoles.Courier));
        if (!ok) throw ValidationException.Field("courierEmployeeId", "Кур'єра не знайдено серед співробітників з роллю «Кур'єр»");
        return v;
    }

    private static string? Trim(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    private static int? CheckTransit(int? v)
    {
        if (v.HasValue && v.Value is < 10 or > 2880) throw ValidationException.Field("maxTransitMinutes", "Час у дорозі: від 10 до 2880 хвилин");
        return v;
    }

    private async Task SetPointsAsync(LabCourierRoute route, List<CourierRoutePointRequest> points)
    {
        var seq = 0;
        foreach (var p in points)
        {
            if (!await _db.Divisions.AnyAsync(d => d.Id == p.DepartmentId)) throw ValidationException.Field("points", $"Підрозділ '{p.DepartmentId}' не знайдено");
            if (p.PlannedOffsetMinutes is < 0 or > 2880) throw ValidationException.Field("points", "Плановий час точки: від 0 до 2880 хвилин від відправлення");
            if (route.Points.Any(x => x.DepartmentId == p.DepartmentId)) throw ValidationException.Field("points", "Підрозділ у маршруті повторюється");
            route.Points.Add(new LabCourierRoutePoint { RouteId = route.Id, DepartmentId = p.DepartmentId, Seq = ++seq, PlannedOffsetMinutes = p.PlannedOffsetMinutes });
        }
    }

    public async Task<object> AssignRouteAsync(string manifestId, string? routeId)
    {
        var m = await LoadManifestAsync(manifestId);
        if (m.Status is LisStateMachine.ManifestReceived or LisStateMachine.ManifestRejected) throw new ConflictException($"Маніфест {m.ManifestNumber} уже закрито: маршрут змінити не можна");
        string? target = null;
        if (!string.IsNullOrWhiteSpace(routeId))
        {
            var route = await LoadRouteAsync(routeId);
            if (!route.IsActive) throw new ConflictException($"Маршрут {route.Code} деактивовано");
            target = route.Id;
        }
        var before = m.RouteId;
        m.RouteId = target;
        _audit.Log("ASSIGN_ROUTE", "lab_sample_logistics", m.Id, new { routeId = before }, new { routeId = target });
        await _db.SaveChangesAsync();
        return await TrackAsync(m.Id);
    }

    private async Task<LabSampleLogistics> LoadManifestAsync(string id) =>
        await _db.Logistics.Include(m => m.OriginDepartment).Include(m => m.DestinationDepartment).FirstOrDefaultAsync(m => (m.Id == id || m.ManifestNumber == id) && m.RecordState != RecordStates.Deleted)
        ?? throw NotFoundException.For("Маніфест", id);

    public async Task<object> ScanCheckpointAsync(string manifestId, CheckpointRequest req)
    {
        var m = await LoadManifestAsync(manifestId);
        if (m.Status != LisStateMachine.ManifestDispatched)
            throw new ConflictException($"Маніфест {m.ManifestNumber} має статус «{UkLabels.Status(LisEntities.Manifest, m.Status)}»: контрольні точки скануються лише в дорозі") { Code = "MANIFEST_STATE" };
        var dep = await _db.Divisions.AsNoTracking().FirstOrDefaultAsync(d => d.Id == req.DepartmentId) ?? throw ValidationException.Field("departmentId", "Підрозділ не знайдено");
        var kind = string.IsNullOrWhiteSpace(req.Kind) ? CheckpointKinds.Stop : req.Kind.Trim().ToUpperInvariant();
        if (!CheckpointKinds.All.Contains(kind)) throw ValidationException.Field("kind", "Тип точки: PICKUP, STOP або ARRIVAL");
        var at = req.ScannedAt ?? DateTime.UtcNow;
        if (at > DateTime.UtcNow.AddMinutes(5)) throw ValidationException.Field("scannedAt", "Час сканування не може бути в майбутньому");
        if (m.DispatchedAt.HasValue && at < m.DispatchedAt.Value.AddMinutes(-1)) throw ValidationException.Field("scannedAt", "Час сканування раніше за відправлення маніфесту");
        var cp = new LabCourierCheckpoint { ManifestId = m.Id, DepartmentId = dep.Id, Kind = kind, ScannedAt = at, ScannedById = _current.EmployeeId, Temperature = req.Temperature, Note = Trim(req.Note) };
        _db.CourierCheckpoints.Add(cp);
        _audit.Log("CHECKPOINT", "lab_sample_logistics", m.Id, null, new { department = dep.Name, kind, at });
        await _db.SaveChangesAsync();
        return await TrackAsync(m.Id);
    }

    public async Task<object> TrackAsync(string manifestId)
    {
        var m = await LoadManifestAsync(manifestId);
        var ctx = await LoadContextAsync();
        var t = await BuildTrackAsync(m, ctx);
        return TrackDto(t);
    }

    public async Task<object> ViolationsReportAsync(DateTime? from, DateTime? to, string? routeId, bool onlyViolations = true)
    {
        var q = _db.Logistics.Include(m => m.OriginDepartment).Include(m => m.DestinationDepartment).Where(m => m.RecordState != RecordStates.Deleted && m.DispatchedAt != null);
        if (from.HasValue) q = q.Where(m => m.DispatchedAt >= from.Value);
        if (to.HasValue) q = q.Where(m => m.DispatchedAt < to.Value.AddDays(1).Date);
        if (!string.IsNullOrWhiteSpace(routeId)) { var rid = (await LoadRouteAsync(routeId)).Id; q = q.Where(m => m.RouteId == rid); }
        var manifests = await q.OrderByDescending(m => m.DispatchedAt).Take(2000).ToListAsync();
        var ctx = await LoadContextAsync();
        var tracks = new List<Track>();
        foreach (var m in manifests) tracks.Add(await BuildTrackAsync(m, ctx));
        var shown = tracks.Where(t => !onlyViolations || t.Violations.Count > 0).ToList();
        var byCode = tracks.SelectMany(t => t.Violations).GroupBy(v => v.Code).Select(g => new { code = g.Key, label = RouteViolationCodes.Label(g.Key), count = g.Count() }).OrderByDescending(x => x.count).ToList();
        var transits = tracks.Where(t => t.TransitMinutes.HasValue).Select(t => t.TransitMinutes!.Value).ToList();
        return new
        {
            from, to, manifests = tracks.Count, withViolations = tracks.Count(t => t.Violations.Count > 0), violationsTotal = tracks.Sum(t => t.Violations.Count),
            avgTransitMinutes = transits.Count == 0 ? (double?)null : Math.Round(transits.Average(), 1), maxTransitMinutes = transits.Count == 0 ? (int?)null : transits.Max(),
            byCode, items = shown.Select(TrackDto).ToList()
        };
    }

    private sealed record Ctx(int DefaultMaxTransit, Dictionary<string, LabCourierRoute> Routes);
    private sealed record Violation(string Code, string Detail);
    private sealed record Track(LabSampleLogistics M, LabCourierRoute? Route, List<LabCourierCheckpoint> Points, int? TransitMinutes, bool InProgress, int MaxTransit, List<Violation> Violations);

    private async Task<Ctx> LoadContextAsync()
    {
        var s = await _db.LabSettingsAsync();
        var routes = await _db.CourierRoutes.AsNoTracking().Include(r => r.Points).ThenInclude(p => p.Department).ToDictionaryAsync(r => r.Id);
        return new Ctx(s?.CourierMaxTransitMinutes ?? 240, routes);
    }

    private async Task<Track> BuildTrackAsync(LabSampleLogistics m, Ctx ctx)
    {
        var points = await _db.CourierCheckpoints.AsNoTracking().Include(c => c.Department).Where(c => c.ManifestId == m.Id).OrderBy(c => c.ScannedAt).ToListAsync();
        ctx.Routes.TryGetValue(m.RouteId ?? "", out var route);
        var maxTransit = route?.MaxTransitMinutes ?? ctx.DefaultMaxTransit;
        var inProgress = m.DispatchedAt.HasValue && m.ReceivedAt == null && m.Status == LisStateMachine.ManifestDispatched;
        DateTime? end = m.ReceivedAt ?? (inProgress ? DateTime.UtcNow : null);
        int? transit = m.DispatchedAt.HasValue && end.HasValue ? (int)Math.Max(0, Math.Round((end.Value - m.DispatchedAt.Value).TotalMinutes)) : null;
        var v = new List<Violation>();
        if (transit.HasValue && transit.Value > maxTransit)
            v.Add(new Violation(RouteViolationCodes.TransitTooLong, $"{transit} хв у дорозі при допустимих {maxTransit} хв{(inProgress ? " (маніфест ще в дорозі)" : "")}"));
        if (m.IsColdChainViolated) v.Add(new Violation(RouteViolationCodes.ColdChain, "Температура приймання поза коридором холодового ланцюга"));
        if (route != null)
        {
            var planned = route.Points.OrderBy(p => p.Seq).ToList();
            var order = planned.Select(p => p.DepartmentId).ToList();
            foreach (var cp in points.Where(c => !order.Contains(c.DepartmentId)))
                v.Add(new Violation(RouteViolationCodes.UnknownPoint, $"Точка «{cp.Department?.Name}» не входить до маршруту {route.Code}"));
            var lastIdx = -1;
            foreach (var cp in points.Where(c => order.Contains(c.DepartmentId)))
            {
                var idx = order.IndexOf(cp.DepartmentId);
                if (idx < lastIdx) v.Add(new Violation(RouteViolationCodes.OutOfOrder, $"Точку «{cp.Department?.Name}» відскановано раніше за попередні за маршрутом"));
                lastIdx = Math.Max(lastIdx, idx);
                var pp = planned[idx];
                if (pp.PlannedOffsetMinutes.HasValue && m.DispatchedAt.HasValue && (cp.ScannedAt - m.DispatchedAt.Value).TotalMinutes > pp.PlannedOffsetMinutes.Value + 15)
                    v.Add(new Violation(RouteViolationCodes.LateCheckpoint, $"Точка «{cp.Department?.Name}»: прибуття через {(int)(cp.ScannedAt - m.DispatchedAt.Value).TotalMinutes} хв при плані {pp.PlannedOffsetMinutes} хв (допуск 15 хв)"));
            }
            var closed = m.Status is LisStateMachine.ManifestReceived or LisStateMachine.ManifestRejected;
            foreach (var pp in planned.Where(p => points.All(c => c.DepartmentId != p.DepartmentId)))
            {
                var overdue = !closed && pp.PlannedOffsetMinutes.HasValue && m.DispatchedAt.HasValue && (DateTime.UtcNow - m.DispatchedAt.Value).TotalMinutes > pp.PlannedOffsetMinutes.Value + 15;
                if (closed || overdue) v.Add(new Violation(RouteViolationCodes.MissedCheckpoint, $"Пропущено точку «{pp.Department?.Name}»"));
            }
        }
        return new Track(m, route, points, transit, inProgress, maxTransit, v);
    }

    private static object TrackDto(Track t) => new
    {
        manifestId = t.M.Id, t.M.ManifestNumber, t.M.Status, originDepartmentName = t.M.OriginDepartment?.Name, destinationDepartmentName = t.M.DestinationDepartment?.Name,
        t.M.CourierName, routeId = t.Route?.Id, routeCode = t.Route?.Code, routeName = t.Route?.Name,
        t.M.DispatchedAt, t.M.ReceivedAt, transitMinutes = t.TransitMinutes, maxTransitMinutes = t.MaxTransit, inProgress = t.InProgress,
        checkpoints = t.Points.Select(c => new { c.Id, c.DepartmentId, departmentName = c.Department?.Name, c.Kind, c.ScannedAt, c.ScannedById, c.Temperature, c.Note }),
        violations = t.Violations.Select(x => new { x.Code, label = RouteViolationCodes.Label(x.Code), x.Detail })
    };

    public async Task<object> RejectionStatsAsync(DateTime? from, DateTime? to)
    {
        var q = _db.Samples.AsNoTracking().Where(s => s.RecordState != RecordStates.Deleted);
        if (from.HasValue) q = q.Where(s => s.Order!.OrderDatetime >= from.Value);
        if (to.HasValue) q = q.Where(s => s.Order!.OrderDatetime < to.Value.AddDays(1).Date);
        var rows = await q.Select(s => new
        {
            s.Status, s.RejectReasonCode, s.RejectReason, s.CollectedById, s.Order!.DepartmentId,
            Collected = s.CollectedAt != null
        }).ToListAsync();
        var rejected = rows.Where(r => r.Status == SampleStatuses.Rejected).ToList();
        var depNames = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name);
        var empNames = await _db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        var reasonNames = (await _db.RejectionReasons.AsNoTracking().Where(r => r.RecordState != RecordStates.Deleted).Select(r => new { r.Code, r.Name }).ToListAsync())
            .GroupBy(r => r.Code).ToDictionary(g => g.Key, g => g.First().Name);

        static double Rate(int part, int total) => total == 0 ? 0 : Math.Round(part * 100.0 / total, 1);
        var byReason = rejected.GroupBy(r => r.RejectReasonCode ?? "").Select(g => new
        {
            code = g.Key == "" ? null : g.Key, name = g.Key != "" && reasonNames.TryGetValue(g.Key, out var n) && n != "" ? n : (g.Select(x => x.RejectReason).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "Причину не вказано"),
            count = g.Count(), percent = Rate(g.Count(), rejected.Count)
        }).OrderByDescending(x => x.count).ToList();
        var byDepartment = rows.GroupBy(r => r.DepartmentId ?? "").Select(g => new
        {
            departmentId = g.Key == "" ? null : g.Key, name = g.Key != "" && depNames.TryGetValue(g.Key, out var n) ? n : "Без підрозділу",
            samples = g.Count(), rejected = g.Count(x => x.Status == SampleStatuses.Rejected), rate = Rate(g.Count(x => x.Status == SampleStatuses.Rejected), g.Count())
        }).Where(x => x.rejected > 0).OrderByDescending(x => x.rejected).ToList();
        var byNurse = rows.Where(r => r.CollectedById != null).GroupBy(r => r.CollectedById!).Select(g => new
        {
            employeeId = g.Key, name = empNames.TryGetValue(g.Key, out var n) ? n : g.Key,
            collected = g.Count(), rejected = g.Count(x => x.Status == SampleStatuses.Rejected), rate = Rate(g.Count(x => x.Status == SampleStatuses.Rejected), g.Count())
        }).Where(x => x.rejected > 0).OrderByDescending(x => x.rejected).ToList();
        return new { from, to, samples = rows.Count, rejected = rejected.Count, rate = Rate(rejected.Count, rows.Count), byReason, byDepartment, byNurse };
    }
}
