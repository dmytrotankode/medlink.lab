using System.Globalization;
using System.Security.Cryptography;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Barcodes;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class QueueServiceRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Kind { get; set; }
    public int? SlaMinutes { get; set; }
    public int? SortOrder { get; set; }
    public bool? IsActive { get; set; }
}

public sealed class QueueRoomRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public List<string>? ServiceCodes { get; set; }
    public bool? IsActive { get; set; }
}

public sealed class IssueTicketRequest
{
    public string? Service { get; set; }
    public string? Priority { get; set; }
    public DateTime? AppointmentAt { get; set; }
    public string? PatientId { get; set; }
    public string? OrderId { get; set; }
    public string? Note { get; set; }
}

public sealed class CallNextRequest { public string? RoomId { get; set; } }
public sealed class LinkTicketRequest { public string? Order { get; set; } }
public sealed class CheckInRequest { public string? Code { get; set; } }

public sealed class ElectronicQueueService
{
    public static readonly string[] KioskPriorities = { QueuePriorities.Normal, QueuePriorities.Benefit, QueuePriorities.Child };

    private readonly LisDbContext _db;
    private readonly INumeratorService _numerators;
    private readonly ICurrentEmployee _current;
    private readonly IAuditService _audit;
    private readonly IConfiguration _config;
    private TimeZoneInfo? _zone;

    public ElectronicQueueService(LisDbContext db, INumeratorService numerators, ICurrentEmployee current, IAuditService audit, IConfiguration config)
    { _db = db; _numerators = numerators; _current = current; _audit = audit; _config = config; }

    private async Task<TimeZoneInfo> ZoneAsync() =>
        _zone ??= LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());

    public static string Day(DateTime utc, TimeZoneInfo zone) => utc.ToLab(zone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task<string> DayAsync(DateTime utc) => Day(utc, await ZoneAsync());

    private static string NewCode(int digits)
    {
        var max = (int)Math.Pow(10, digits);
        return RandomNumberGenerator.GetInt32(0, max).ToString(new string('0', digits), CultureInfo.InvariantCulture);
    }

    private static string NewAccessCode() => Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();

    private static object ServiceView(LabQueueService s) => new { s.Id, s.Code, s.Name, s.Kind, s.SlaMinutes, s.SortOrder, s.IsActive };

    private static object RoomView(LabQueueRoom r) => new { r.Id, r.Code, r.Name, r.ServiceCodes, r.IsActive };

    private async Task<List<LabQueueService>> ServiceRowsAsync(bool activeOnly) =>
        await _db.QueueServices.AsNoTracking().Where(s => s.RecordState != RecordStates.Deleted && (!activeOnly || s.IsActive)).OrderBy(s => s.SortOrder).ThenBy(s => s.Code).ToListAsync();

    public async Task<List<object>> ServicesAsync(bool activeOnly) => (await ServiceRowsAsync(activeOnly)).Select(ServiceView).ToList();

    public async Task<List<object>> PublicServicesAsync() => (await ServiceRowsAsync(true)).Select(s => (object)new { s.Id, s.Code, s.Name, s.Kind }).ToList();

    public async Task<object> SaveServiceAsync(string? id, QueueServiceRequest req)
    {
        var s = id == null ? new LabQueueService() : await _db.QueueServices.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Послуга черги", id);
        if (req.Code != null)
        {
            var code = req.Code.Trim().ToUpperInvariant();
            if (code.Length is < 1 or > 3) throw ValidationException.Field("code", "Префікс талона — 1–3 символи (напр. «А»)");
            if (await _db.QueueServices.AnyAsync(x => x.Code == code && x.Id != s.Id)) throw ValidationException.Field("code", $"Префікс «{code}» уже використовує інша послуга");
            s.Code = code;
        }
        if (req.Name != null) s.Name = req.Name.Trim();
        if (req.Kind != null)
        {
            var kind = req.Kind.Trim().ToUpperInvariant();
            if (!QueueServiceKinds.All.Contains(kind)) throw ValidationException.Field("kind", "Тип послуги: BLOOD, MATERIAL, RESULTS або OTHER");
            s.Kind = kind;
        }
        if (req.SlaMinutes.HasValue)
        {
            if (req.SlaMinutes.Value is < 1 or > 600) throw ValidationException.Field("slaMinutes", "Норматив очікування: від 1 до 600 хвилин");
            s.SlaMinutes = req.SlaMinutes.Value;
        }
        if (req.SortOrder.HasValue) s.SortOrder = req.SortOrder.Value;
        if (req.IsActive.HasValue) s.IsActive = req.IsActive.Value;
        if (string.IsNullOrWhiteSpace(s.Code) || string.IsNullOrWhiteSpace(s.Name)) throw ValidationException.Field("name", "Вкажіть префікс і назву послуги");
        if (id == null) _db.QueueServices.Add(s); else s.ModifiedOn = DateTime.UtcNow;
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_queue_service", s.Id, null, req);
        await _db.SaveChangesAsync();
        return ServiceView(s);
    }

    public async Task<List<object>> RoomsAsync(bool activeOnly) =>
        (await _db.QueueRooms.AsNoTracking().Where(r => r.RecordState != RecordStates.Deleted && (!activeOnly || r.IsActive)).OrderBy(r => r.Code).ToListAsync()).Select(RoomView).ToList();

    public async Task<object> SaveRoomAsync(string? id, QueueRoomRequest req)
    {
        var r = id == null ? new LabQueueRoom() : await _db.QueueRooms.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Кабінет черги", id);
        if (req.Code != null)
        {
            var code = req.Code.Trim();
            if (code.Length is < 1 or > 16) throw ValidationException.Field("code", "Код кабінету — 1–16 символів");
            if (await _db.QueueRooms.AnyAsync(x => x.Code == code && x.Id != r.Id)) throw ValidationException.Field("code", $"Кабінет з кодом «{code}» уже є");
            r.Code = code;
        }
        if (req.Name != null) r.Name = req.Name.Trim();
        if (req.ServiceCodes != null)
        {
            var known = await _db.QueueServices.Select(s => s.Code).ToListAsync();
            var codes = req.ServiceCodes.Select(c => c.Trim().ToUpperInvariant()).Where(c => c.Length > 0).Distinct().ToList();
            var unknown = codes.Where(c => !known.Contains(c)).ToList();
            if (unknown.Count > 0) throw ValidationException.Field("serviceCodes", $"Невідомі послуги черги: {string.Join(", ", unknown)}");
            r.ServiceCodes = string.Join(",", codes);
        }
        if (req.IsActive.HasValue) r.IsActive = req.IsActive.Value;
        if (string.IsNullOrWhiteSpace(r.Code) || string.IsNullOrWhiteSpace(r.Name)) throw ValidationException.Field("name", "Вкажіть код і назву кабінету");
        if (id == null) _db.QueueRooms.Add(r); else r.ModifiedOn = DateTime.UtcNow;
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_queue_room", r.Id, null, req);
        await _db.SaveChangesAsync();
        return RoomView(r);
    }

    private async Task<LabQueueService> ServiceAsync(string? idOrCode)
    {
        if (string.IsNullOrWhiteSpace(idOrCode)) throw ValidationException.Field("service", "Оберіть послугу черги");
        var key = idOrCode.Trim();
        var upper = key.ToUpperInvariant();
        return await _db.QueueServices.AsNoTracking().FirstOrDefaultAsync(s => (s.Id == key || s.Code == upper) && s.RecordState != RecordStates.Deleted && s.IsActive)
            ?? throw NotFoundException.For("Послуга черги", key);
    }

    public Task<object> IssueFromKioskAsync(IssueTicketRequest req)
    {
        var p = (req.Priority ?? QueuePriorities.Normal).Trim().ToUpperInvariant();
        if (!KioskPriorities.Contains(p)) throw ValidationException.Field("priority", "На кіоску можна обрати: загальна черга, пільгова категорія або дитина. CITO і запис на час — у реєстратурі");
        return IssueAsync(new IssueTicketRequest { Service = req.Service, Priority = p }, "KIOSK");
    }

    public Task<object> IssueFromDeskAsync(IssueTicketRequest req) => IssueAsync(req, "DESK");

    private async Task<object> IssueAsync(IssueTicketRequest req, string source)
    {
        var service = await ServiceAsync(req.Service);
        var priority = (req.Priority ?? (req.AppointmentAt.HasValue ? QueuePriorities.Appointment : QueuePriorities.Normal)).Trim().ToUpperInvariant();
        if (!QueuePriorities.All.Contains(priority)) throw ValidationException.Field("priority", "Пріоритет: NORMAL, CITO, BENEFIT, CHILD або APPOINTMENT");
        if (priority == QueuePriorities.Appointment && !req.AppointmentAt.HasValue) throw ValidationException.Field("appointmentAt", "Для запису на час вкажіть час запису");
        string? patientId = null, orderId = null;
        if (!string.IsNullOrWhiteSpace(req.OrderId))
        {
            var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == req.OrderId) ?? throw NotFoundException.For("Замовлення", req.OrderId);
            orderId = order.Id; patientId = order.PatientId;
        }
        if (!string.IsNullOrWhiteSpace(req.PatientId))
        {
            if (!await _db.Patients.AnyAsync(p => p.Id == req.PatientId)) throw NotFoundException.For("Пацієнт", req.PatientId);
            patientId = req.PatientId;
        }

        var now = DateTime.UtcNow;
        var booked = req.AppointmentAt.HasValue;
        var day = await DayAsync(booked ? req.AppointmentAt!.Value.ToUniversalTime() : now);
        var seq = (int)await _numerators.NextCounterAsync($"queue:{day}:{service.Code}");
        var t = new LabQueueTicket
        {
            ServiceId = service.Id, ServiceCode = service.Code, QueueDay = day, Seq = seq, Number = $"{service.Code}-{seq:000}",
            Priority = priority, Source = source, IssuedAt = now, AppointmentAt = req.AppointmentAt?.ToUniversalTime(),
            Status = booked ? QueueTicketStatuses.Booked : QueueTicketStatuses.Waiting, WaitingSince = booked ? null : now,
            CheckInCode = booked ? NewCode(6) : null, OrderId = orderId, PatientId = patientId, AccessCode = NewAccessCode(),
            IssuedById = _current.IsResolved ? _current.EmployeeId : null, Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim()
        };
        _db.QueueTickets.Add(t);
        _audit.Log("CREATE", "lab_queue_ticket", t.Id, null, new { t.Number, t.Priority, t.Source, t.Status });
        await _db.SaveChangesAsync();
        return await TicketViewAsync(t, service, includeCheckIn: source == "DESK");
    }

    public async Task<object> CheckInAsync(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) throw ValidationException.Field("code", "Введіть код запису");
        var c = code.Trim();
        var today = await DayAsync(DateTime.UtcNow);
        var t = await _db.QueueTickets.FirstOrDefaultAsync(x => x.CheckInCode == c && x.QueueDay == today && x.Status == QueueTicketStatuses.Booked)
            ?? throw new NotFoundException("Запис із таким кодом на сьогодні не знайдено. Зверніться до реєстратури.");
        t.Status = QueueTicketStatuses.Waiting;
        t.WaitingSince = DateTime.UtcNow;
        t.ModifiedOn = DateTime.UtcNow;
        _audit.Log("CHECK_IN", "lab_queue_ticket", t.Id, null, new { t.Number });
        await _db.SaveChangesAsync();
        return await TicketViewAsync(t, null, includeCheckIn: false);
    }

    private async Task<object> TicketViewAsync(LabQueueTicket t, LabQueueService? service, bool includeCheckIn)
    {
        service ??= await _db.QueueServices.AsNoTracking().FirstOrDefaultAsync(s => s.Id == t.ServiceId);
        var ahead = t.Status == QueueTicketStatuses.Waiting ? await AheadAsync(t) : 0;
        var statusPath = $"/queue/ticket/{t.AccessCode}";
        var statusUrl = (_config["Lab:PublicBaseUrl"] ?? "").TrimEnd('/') + statusPath;
        return new
        {
            t.Id, t.Number, t.ServiceCode, serviceName = service?.Name, t.Priority, priorityLabel = QueuePriorities.Label(t.Priority),
            t.Status, statusLabel = QueueTicketStatuses.Label(t.Status), t.IssuedAt, t.AppointmentAt, t.RoomName, t.CalledAt,
            ahead, checkInCode = includeCheckIn ? t.CheckInCode : null, t.AccessCode, statusPath, statusUrl,
            qrSvg = QrSvg.Render(statusUrl, 3, 2)
        };
    }

    private async Task<int> AheadAsync(LabQueueTicket t)
    {
        var waiting = await _db.QueueTickets.AsNoTracking()
            .Where(x => x.QueueDay == t.QueueDay && x.ServiceCode == t.ServiceCode && x.Status == QueueTicketStatuses.Waiting && x.Id != t.Id)
            .Select(x => new { x.Priority, x.WaitingSince, x.AppointmentAt, x.Seq }).ToListAsync();
        var mine = (QueuePriorities.Weight(t.Priority), t.AppointmentAt ?? t.WaitingSince ?? t.IssuedAt, t.Seq);
        return waiting.Count(x => Compare((QueuePriorities.Weight(x.Priority), x.AppointmentAt ?? x.WaitingSince ?? DateTime.MaxValue, x.Seq), mine) < 0);
    }

    private static int Compare((int W, DateTime At, int Seq) a, (int W, DateTime At, int Seq) b) =>
        a.W != b.W ? a.W.CompareTo(b.W) : a.At != b.At ? a.At.CompareTo(b.At) : a.Seq.CompareTo(b.Seq);

    public async Task<object> TicketByAccessAsync(string accessCode)
    {
        var t = await _db.QueueTickets.AsNoTracking().FirstOrDefaultAsync(x => x.AccessCode == accessCode) ?? throw NotFoundException.For("Талон", "QR");
        return await TicketViewAsync(t, null, includeCheckIn: false);
    }

    public async Task<object> BoardAsync()
    {
        var today = await DayAsync(DateTime.UtcNow);
        var tickets = await _db.QueueTickets.AsNoTracking().Where(t => t.QueueDay == today).Select(t => new { t.Number, t.ServiceCode, t.Status, t.RoomName, t.CalledAt, t.CallCount, t.ModifiedOn }).ToListAsync();
        var services = await ServiceRowsAsync(activeOnly: true);
        var calls = tickets.Where(t => (t.Status == QueueTicketStatuses.Called || t.Status == QueueTicketStatuses.Serving) && t.CalledAt != null)
            .OrderByDescending(t => t.CalledAt).Take(12)
            .Select(t => new { t.Number, room = t.RoomName, t.Status, t.CalledAt, t.CallCount }).ToList();
        var lastCall = calls.Select(c => c.CalledAt).FirstOrDefault();
        return new
        {
            day = today,
            version = $"{lastCall?.Ticks ?? 0}-{calls.Sum(c => c.CallCount)}-{tickets.Count}",
            calls,
            waiting = services.Select(s => new { s.Code, s.Name, count = tickets.Count(t => t.ServiceCode == s.Code && t.Status == QueueTicketStatuses.Waiting) })
        };
    }

    public async Task<object> RoomBoardAsync(string roomIdOrCode)
    {
        var room = await _db.QueueRooms.AsNoTracking().FirstOrDefaultAsync(r => (r.Id == roomIdOrCode || r.Code == roomIdOrCode) && r.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Кабінет черги", roomIdOrCode);
        var today = await DayAsync(DateTime.UtcNow);
        var current = await _db.QueueTickets.AsNoTracking()
            .Where(t => t.QueueDay == today && t.RoomId == room.Id && (t.Status == QueueTicketStatuses.Called || t.Status == QueueTicketStatuses.Serving))
            .OrderByDescending(t => t.CalledAt).Select(t => new { t.Number, t.Status, t.CalledAt, t.CallCount }).FirstOrDefaultAsync();
        return new { room.Id, room.Code, room.Name, current, version = current == null ? "0" : $"{current.CalledAt?.Ticks}-{current.CallCount}" };
    }

    public async Task<List<object>> TicketsAsync(string? status, string? number, string? day)
    {
        var d = string.IsNullOrWhiteSpace(day) ? await DayAsync(DateTime.UtcNow) : day.Trim();
        var q = _db.QueueTickets.AsNoTracking().Where(t => t.QueueDay == d);
        if (!string.IsNullOrWhiteSpace(status)) { var st = status.Trim().ToUpperInvariant(); q = q.Where(t => t.Status == st); }
        if (!string.IsNullOrWhiteSpace(number))
        {
            var n = number.Trim().ToUpperInvariant().Replace(" ", "");
            q = int.TryParse(n, out var seq) ? q.Where(t => t.Seq == seq || t.Number == n) : q.Where(t => t.Number == n);
        }
        var list = await q.ToListAsync();
        var services = await _db.QueueServices.AsNoTracking().ToDictionaryAsync(s => s.Code, s => s);
        var orderIds = list.Where(t => t.OrderId != null).Select(t => t.OrderId!).Distinct().ToList();
        var orders = await _db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).Select(o => new { o.Id, o.OrderNumber }).ToDictionaryAsync(o => o.Id, o => o.OrderNumber);
        var now = DateTime.UtcNow;
        return list
            .OrderBy(t => t.Status == QueueTicketStatuses.Waiting ? 0 : t.Status == QueueTicketStatuses.Called || t.Status == QueueTicketStatuses.Serving ? 1 : t.Status == QueueTicketStatuses.Booked ? 2 : 3)
            .ThenBy(t => QueuePriorities.Weight(t.Priority)).ThenBy(t => t.AppointmentAt ?? t.WaitingSince ?? t.IssuedAt).ThenBy(t => t.Seq)
            .Select(t =>
            {
                services.TryGetValue(t.ServiceCode, out var s);
                var waited = t.WaitingSince == null ? (double?)null : ((t.CalledAt ?? (t.Status == QueueTicketStatuses.Waiting ? now : t.WaitingSince.Value)) - t.WaitingSince.Value).TotalMinutes;
                return (object)new
                {
                    t.Id, t.Number, t.ServiceCode, serviceName = s?.Name, t.Priority, priorityLabel = QueuePriorities.Label(t.Priority), t.Status, statusLabel = QueueTicketStatuses.Label(t.Status),
                    t.Source, t.IssuedAt, t.AppointmentAt, t.CheckInCode, t.WaitingSince, t.CalledAt, t.CallCount, t.RoomId, t.RoomName, t.ServingAt, t.DoneAt,
                    t.OrderId, orderNumber = t.OrderId != null && orders.TryGetValue(t.OrderId, out var num) ? num : null, t.PatientId, t.Note,
                    waitedMinutes = waited == null ? (double?)null : Math.Round(waited.Value, 1),
                    slaBreached = waited != null && s != null && waited.Value > s.SlaMinutes
                };
            }).ToList();
    }

    public async Task<object> CallNextAsync(CallNextRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.RoomId)) throw ValidationException.Field("roomId", "Оберіть кабінет, у який викликаєте");
        var room = await _db.QueueRooms.AsNoTracking().FirstOrDefaultAsync(r => (r.Id == req.RoomId || r.Code == req.RoomId) && r.IsActive && r.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Кабінет черги", req.RoomId);
        var codes = room.ServiceCodes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (codes.Length == 0) throw new ConflictException($"Кабінету «{room.Name}» не призначено жодної послуги черги. Призначте послуги в налаштуваннях черги.");
        var today = await DayAsync(DateTime.UtcNow);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var candidates = await _db.QueueTickets.AsNoTracking()
                .Where(t => t.QueueDay == today && t.Status == QueueTicketStatuses.Waiting && codes.Contains(t.ServiceCode))
                .Select(t => new { t.Id, t.Priority, t.AppointmentAt, t.WaitingSince, t.IssuedAt, t.Seq }).ToListAsync();
            var next = candidates.OrderBy(t => QueuePriorities.Weight(t.Priority)).ThenBy(t => t.AppointmentAt ?? t.WaitingSince ?? t.IssuedAt).ThenBy(t => t.Seq).FirstOrDefault();
            if (next == null) throw new LisException(409, "Черга порожня", $"Для кабінету «{room.Name}» немає пацієнтів, що очікують.") { Code = "QUEUE_EMPTY" };
            var now = DateTime.UtcNow;
            var who = _current.EmployeeId;
            var claimed = await _db.QueueTickets.Where(t => t.Id == next.Id && t.Status == QueueTicketStatuses.Waiting)
                .ExecuteUpdateAsync(u => u.SetProperty(t => t.Status, QueueTicketStatuses.Called).SetProperty(t => t.CalledAt, now).SetProperty(t => t.CallCount, t => t.CallCount + 1)
                    .SetProperty(t => t.RoomId, room.Id).SetProperty(t => t.RoomName, room.Name).SetProperty(t => t.CalledById, who).SetProperty(t => t.ModifiedOn, now));
            if (claimed == 1)
            {
                _audit.Log("CALL", "lab_queue_ticket", next.Id, null, new { room = room.Name });
                await _db.SaveChangesAsync();
                return await DeskTicketAsync(next.Id);
            }
        }
        throw new ConflictException("Не вдалося викликати пацієнта: черга одночасно змінюється з інших робочих місць. Спробуйте ще раз.");
    }

    private async Task<object> DeskTicketAsync(string id)
    {
        var t = await _db.QueueTickets.AsNoTracking().FirstAsync(x => x.Id == id);
        return (await TicketsAsync(null, t.Number, t.QueueDay)).First();
    }

    private async Task<LabQueueTicket> TicketAsync(string id) =>
        await _db.QueueTickets.FirstOrDefaultAsync(t => t.Id == id) ?? throw NotFoundException.For("Талон", id);

    private async Task<object> TransitionAsync(string id, string action, string[] from, Action<LabQueueTicket, DateTime> apply)
    {
        var t = await TicketAsync(id);
        if (!from.Contains(t.Status))
            throw new ConflictException($"Дія «{action}» недоступна для талона {t.Number} у стані «{QueueTicketStatuses.Label(t.Status)}».");
        var before = t.Status;
        var now = DateTime.UtcNow;
        apply(t, now);
        t.ModifiedOn = now;
        _audit.Log(action, "lab_queue_ticket", t.Id, new { status = before }, new { t.Status, t.RoomName });
        await _db.SaveChangesAsync();
        return await DeskTicketAsync(t.Id);
    }

    public Task<object> RecallAsync(string id) => TransitionAsync(id, "Повторити виклик", new[] { QueueTicketStatuses.Called },
        (t, now) => { t.CalledAt = now; t.CallCount++; });

    public Task<object> StartAsync(string id) => TransitionAsync(id, "Почати обслуговування", new[] { QueueTicketStatuses.Called },
        (t, now) => { t.Status = QueueTicketStatuses.Serving; t.ServingAt = now; });

    public Task<object> DoneAsync(string id) => TransitionAsync(id, "Обслуговано", new[] { QueueTicketStatuses.Called, QueueTicketStatuses.Serving },
        (t, now) => { t.Status = QueueTicketStatuses.Done; t.DoneAt = now; t.ServingAt ??= now; });

    public Task<object> NoShowAsync(string id) => TransitionAsync(id, "Не з'явився", new[] { QueueTicketStatuses.Called },
        (t, now) => { t.Status = QueueTicketStatuses.NoShow; t.NoShowAt = now; });

    public Task<object> ReturnAsync(string id) => TransitionAsync(id, "Повернути в чергу", new[] { QueueTicketStatuses.Called, QueueTicketStatuses.NoShow },
        (t, now) => { t.Status = QueueTicketStatuses.Waiting; t.RoomId = null; t.RoomName = null; t.NoShowAt = null; t.WaitingSince ??= now; });

    public Task<object> CancelAsync(string id) => TransitionAsync(id, "Скасувати талон", new[] { QueueTicketStatuses.Booked, QueueTicketStatuses.Waiting, QueueTicketStatuses.Called },
        (t, _) => { t.Status = QueueTicketStatuses.Cancelled; });

    public async Task<object> LinkOrderAsync(string id, LinkTicketRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Order)) throw ValidationException.Field("order", "Вкажіть номер замовлення або штрихкод");
        var key = req.Order.Trim();
        var t = await TicketAsync(id);
        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == key || o.OrderNumber == key)
            ?? await _db.Samples.AsNoTracking().Where(s => s.Barcode == key).Select(s => s.Order).FirstOrDefaultAsync()
            ?? throw NotFoundException.For("Замовлення", key);
        t.OrderId = order.Id; t.PatientId = order.PatientId; t.ModifiedOn = DateTime.UtcNow;
        _audit.Log("LINK_ORDER", "lab_queue_ticket", t.Id, null, new { order.OrderNumber });
        await _db.SaveChangesAsync();
        return await DeskTicketAsync(t.Id);
    }

    public async Task<object> ReportAsync(DateTime? from, DateTime? to)
    {
        var f = await DayAsync((from ?? DateTime.UtcNow).ToUniversalTime());
        var tt = await DayAsync((to ?? DateTime.UtcNow).ToUniversalTime());
        var tickets = await _db.QueueTickets.AsNoTracking()
            .Where(t => string.Compare(t.QueueDay, f) >= 0 && string.Compare(t.QueueDay, tt) <= 0 && t.Status != QueueTicketStatuses.Cancelled)
            .Select(t => new QueueReportItem(t.ServiceCode, t.Priority, t.Status, t.WaitingSince, t.CalledAt)).ToListAsync();
        var services = await _db.QueueServices.AsNoTracking().ToDictionaryAsync(s => s.Code, s => s);
        int Sla(QueueReportItem x) => services.TryGetValue(x.ServiceCode, out var s) ? s.SlaMinutes : 0;

        object Row(string key, string label, int? sla, List<QueueReportItem> g)
        {
            var waits = g.Where(x => x.WaitingSince != null && x.CalledAt != null).Select(x => (x.CalledAt!.Value - x.WaitingSince!.Value).TotalMinutes).OrderBy(x => x).ToList();
            return new
            {
                key, label, slaMinutes = sla,
                issued = g.Count, served = g.Count(x => x.Status == QueueTicketStatuses.Done), noShow = g.Count(x => x.Status == QueueTicketStatuses.NoShow),
                waiting = g.Count(x => x.Status == QueueTicketStatuses.Waiting || x.Status == QueueTicketStatuses.Booked),
                avgWaitMinutes = waits.Count == 0 ? (double?)null : Math.Round(waits.Average(), 1),
                p90WaitMinutes = waits.Count == 0 ? (double?)null : Math.Round(waits[Math.Min(waits.Count - 1, (int)Math.Ceiling(waits.Count * 0.9) - 1)], 1),
                slaBreaches = g.Count(x => x.WaitingSince != null && x.CalledAt != null && Sla(x) > 0 && (x.CalledAt.Value - x.WaitingSince.Value).TotalMinutes > Sla(x))
            };
        }

        var byService = tickets.GroupBy(t => t.ServiceCode).OrderBy(g => g.Key)
            .Select(g => Row(g.Key, services.TryGetValue(g.Key, out var s) ? s.Name : g.Key, services.TryGetValue(g.Key, out var s2) ? s2.SlaMinutes : null, g.ToList())).ToList();
        var byPriority = tickets.GroupBy(t => t.Priority).OrderBy(g => QueuePriorities.Weight(g.Key))
            .Select(g => Row(g.Key, QueuePriorities.Label(g.Key), null, g.ToList())).ToList();
        return new { from = f, to = tt, total = tickets.Count, byService, byPriority };
    }

    private sealed record QueueReportItem(string ServiceCode, string Priority, string Status, DateTime? WaitingSince, DateTime? CalledAt);
}
