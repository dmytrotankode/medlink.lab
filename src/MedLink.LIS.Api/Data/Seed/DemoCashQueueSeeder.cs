// =============================================================================
// Демо-дані каси, знижок і електронної черги: довідник знижок, дві каси, закрита вчорашня зміна з Z-звітом і відкрита сьогоднішня,
// оплати готівкою й карткою, повернення, знижки на замовленнях; послуги, кабінети й талони черги на сьогодні.
// Усі операції — через ті самі сервіси, що й API (борг замовлення закривається оплатою). Один блок з маркером demo.cash-queue (ідемпотентно).
// Запускається з TenantSeeder для демо-організації за Lab:SeedDemoData=true.
// =============================================================================
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

public sealed class DemoCashQueueSeeder
{
    public const string Marker = "demo.cash-queue";
    public const string RegisterDesk = "KASA-1", RegisterPoint = "KASA-2";
    private static readonly TimeZoneInfo Kyiv = LabClock.Zone(null);
    private readonly LisDbContext _db;
    private readonly FinanceCashService _cash;
    private readonly BillingService _billing;
    private readonly IClinicSettings _settings;
    private readonly ICurrentEmployee _current;
    private readonly ILogger<DemoCashQueueSeeder> _log;

    public DemoCashQueueSeeder(LisDbContext db, FinanceCashService cash, BillingService billing, IClinicSettings settings, ICurrentEmployee current, ILogger<DemoCashQueueSeeder> log)
    { _db = db; _cash = cash; _billing = billing; _settings = settings; _current = current; _log = log; }

    private static DateTime Local(int daysAgo, int hour, int minute)
    {
        var l = DateTime.SpecifyKind(DateTime.UtcNow.ToLab(Kyiv).Date.AddDays(-daysAgo).AddHours(hour).AddMinutes(minute), DateTimeKind.Unspecified);
        if (Kyiv.IsInvalidTime(l)) l = l.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(l, Kyiv);
    }

    public async Task SeedAsync()
    {
        if (await _db.SeedMarkers.AnyAsync(m => m.Code == SeedService.MarkerCode(Marker))) return;
        var registrar = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == DemoDataSeeder.Registrar);
        if (registrar == null) return;
        await using var tx = await _db.BeginNestedAsync();
        try
        {
            _current.Set(registrar, registrar.Id, "seed"); _db.CurrentUserId = registrar.Id;
            await SeedDiscountsAsync();
            await SeedQueueAsync();
            if (await _settings.ModuleEnabledAsync(LabModules.Finance)) await SeedCashAsync();
            _db.SeedMarkers.Add(new LabSeedMarker { Code = SeedService.MarkerCode(Marker), Note = "Демо-дані каси, знижок і черги", AppliedOn = DateTime.UtcNow });
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _db.ChangeTracker.Clear();
            _log.LogError(ex, "Демо-дані каси й черги не створено");
        }
    }

    // ------------------------------------------------------------------ знижки
    private async Task SeedDiscountsAsync()
    {
        var existing = (await _db.Discounts.Select(d => d.Code).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var today = DateTime.UtcNow.Date;
        var rows = new[]
        {
            new LabDiscount { Code = "PENS", Name = "Пенсіонери", Kind = DiscountKinds.Social, Percent = 10, RequiresDocument = true },
            new LabDiscount { Code = "UBD", Name = "Учасники бойових дій", Kind = DiscountKinds.Social, Percent = 20, RequiresDocument = true },
            new LabDiscount { Code = "DISAB", Name = "Особи з інвалідністю", Kind = DiscountKinds.Social, Percent = 15, RequiresDocument = true },
            new LabDiscount { Code = "CHECKUP", Name = "Акція «Чекап здоров'я»", Kind = DiscountKinds.Promo, Percent = 15, ValidFrom = today.AddDays(-20), ValidTo = today.AddDays(40) },
            new LabDiscount { Code = "BIRTHDAY", Name = "У день народження", Kind = DiscountKinds.Promo, Percent = 10 },
            new LabDiscount { Code = "HEALTH10", Name = "Промокод HEALTH10", Kind = DiscountKinds.PromoCode, Percent = 10, PromoCode = "HEALTH10", MaxUses = 200 },
            new LabDiscount { Code = "WINTER", Name = "Зимова акція (завершена)", Kind = DiscountKinds.Promo, Percent = 25, ValidFrom = today.AddDays(-120), ValidTo = today.AddDays(-30) }
        };
        foreach (var d in rows.Where(d => !existing.Contains(d.Code))) _db.Discounts.Add(d);
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ електронна черга
    private async Task SeedQueueAsync()
    {
        var services = await _db.QueueServices.ToListAsync();
        LabQueueService Ensure(string code, string name, string kind, int sla, int order)
        {
            var s = services.FirstOrDefault(x => x.Code == code);
            if (s != null) return s;
            s = new LabQueueService { Code = code, Name = name, Kind = kind, SlaMinutes = sla, SortOrder = order, IsActive = true };
            _db.QueueServices.Add(s); services.Add(s);
            return s;
        }
        var blood = Ensure("BLD", "Забір крові", QueueServiceKinds.Blood, 15, 1);
        var material = Ensure("MAT", "Здача біоматеріалу", QueueServiceKinds.Material, 10, 2);
        var results = Ensure("RES", "Отримання результатів", QueueServiceKinds.Results, 5, 3);
        var rooms = await _db.QueueRooms.ToListAsync();
        LabQueueRoom Room(string code, string name, string serviceCodes)
        {
            var r = rooms.FirstOrDefault(x => x.Code == code);
            if (r != null) return r;
            r = new LabQueueRoom { Code = code, Name = name, ServiceCodes = serviceCodes, IsActive = true };
            _db.QueueRooms.Add(r); rooms.Add(r);
            return r;
        }
        var k1 = Room("K1", "Кабінет забору № 1", "BLD");
        var k2 = Room("K2", "Кабінет забору № 2", "BLD,MAT");
        var reg = Room("REG", "Вікно реєстратури", "RES,MAT");
        await _db.SaveChangesAsync();

        var patients = await _db.Patients.AsNoTracking().OrderBy(p => p.Id).Select(p => p.Id).Take(12).ToListAsync();
        var day = ElectronicQueueService.Day(DateTime.UtcNow, Kyiv);
        var seqs = await _db.QueueTickets.Where(t => t.QueueDay == day).GroupBy(t => t.ServiceCode).Select(g => new { g.Key, Max = g.Max(t => t.Seq) }).ToDictionaryAsync(x => x.Key, x => x.Max);
        var now = DateTime.UtcNow;
        var n = 0;
        void Ticket(LabQueueService s, string status, int minutesAgo, LabQueueRoom? room, string priority = QueuePriorities.Normal, string source = "KIOSK")
        {
            var seq = seqs.GetValueOrDefault(s.Code) + 1; seqs[s.Code] = seq;
            var issued = now.AddMinutes(-minutesAgo);
            var t = new LabQueueTicket
            {
                ServiceId = s.Id, ServiceCode = s.Code, QueueDay = day, Seq = seq, Number = $"{s.Code}-{seq:000}", Priority = priority, Status = status, Source = source,
                IssuedAt = issued, WaitingSince = issued, AccessCode = Guid.NewGuid().ToString("N")[..16], PatientId = patients.Count == 0 ? null : patients[n % patients.Count],
                IssuedById = source == "DESK" ? DemoDataSeeder.Registrar : null
            };
            n++;
            if (status is QueueTicketStatuses.Called or QueueTicketStatuses.Serving or QueueTicketStatuses.Done)
            {
                t.CalledAt = issued.AddMinutes(Math.Min(minutesAgo - 1, 4 + n % 9)); t.CallCount = 1; t.RoomId = room?.Id; t.RoomName = room?.Name;
                t.CalledById = n % 2 == 0 ? DemoDataSeeder.Nurse : DemoDataSeeder.Registrar;
            }
            if (status is QueueTicketStatuses.Serving or QueueTicketStatuses.Done) t.ServingAt = t.CalledAt!.Value.AddMinutes(1);
            if (status == QueueTicketStatuses.Done) t.DoneAt = t.ServingAt!.Value.AddMinutes(6);
            if (status == QueueTicketStatuses.NoShow) { t.CalledAt = issued.AddMinutes(10); t.CallCount = 3; t.NoShowAt = issued.AddMinutes(14); t.RoomId = room?.Id; t.RoomName = room?.Name; }
            _db.QueueTickets.Add(t);
        }
        // ранок: обслуговані, один не з'явився; зараз: обслуговується, викликаний, очікують (з пріоритетами)
        foreach (var m in new[] { 190, 175, 160, 150, 140, 128, 117, 105, 96, 84 }) Ticket(blood, QueueTicketStatuses.Done, m, m % 2 == 0 ? k1 : k2);
        Ticket(blood, QueueTicketStatuses.NoShow, 110, k1);
        foreach (var m in new[] { 170, 120, 70 }) Ticket(material, QueueTicketStatuses.Done, m, k2);
        foreach (var m in new[] { 150, 90, 40 }) Ticket(results, QueueTicketStatuses.Done, m, reg, source: "DESK");
        Ticket(blood, QueueTicketStatuses.Serving, 22, k1);
        Ticket(blood, QueueTicketStatuses.Called, 15, k2);
        Ticket(blood, QueueTicketStatuses.Waiting, 12, null, QueuePriorities.Cito);
        Ticket(blood, QueueTicketStatuses.Waiting, 9, null, QueuePriorities.Benefit);
        Ticket(blood, QueueTicketStatuses.Waiting, 7, null);
        Ticket(blood, QueueTicketStatuses.Waiting, 4, null, QueuePriorities.Child);
        Ticket(blood, QueueTicketStatuses.Waiting, 2, null);
        Ticket(material, QueueTicketStatuses.Waiting, 6, null);
        Ticket(results, QueueTicketStatuses.Waiting, 3, null, source: "DESK");
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ каса
    private async Task SeedCashAsync()
    {
        var point = await _db.Divisions.Where(d => d.Code == DemoDataSeeder.CollectionPointCode).Select(d => d.Id).FirstOrDefaultAsync();
        var codes = await _db.CashRegisters.Select(r => r.Code).ToListAsync();
        if (!codes.Contains(RegisterDesk))
            await _cash.SaveRegisterAsync(null, new CashRegisterRequest { Code = RegisterDesk, Name = "Каса реєстратури", FiscalMode = FiscalModes.Prro, FiscalNumber = "4000123987", AdapterCode = "MANUAL" });
        if (!codes.Contains(RegisterPoint))
            await _cash.SaveRegisterAsync(null, new CashRegisterRequest { Code = RegisterPoint, Name = "Каса пункту забору", FiscalMode = FiscalModes.None, AdapterCode = "MANUAL", DepartmentId = point });

        var debtors = await _db.Orders.AsNoTracking().Where(o => o.Status != OrderStatuses.Cancelled && o.PatientAmount - o.PaidAmount > 0 && o.RecordState != RecordStates.Deleted)
            .OrderBy(o => o.OrderDatetime).Select(o => new { o.Id, o.OrderNumber, o.PatientAmount, o.PaidAmount }).ToListAsync();
        if (debtors.Count == 0) return;
        // ~2/3 замовлень сплачено, решта лишається боргом
        var toPay = debtors.Take(Math.Max(1, debtors.Count * 2 / 3)).ToList();
        var yesterday = toPay.Take((toPay.Count + 1) / 2).ToList();
        var today = toPay.Skip(yesterday.Count).ToList();

        // Знижки на кількох замовленнях (до оплати — зменшують борг)
        var discountPlan = new (int Index, string Code, string? Doc)[] { (0, "PENS", "ПП 123456"), (2, "CHECKUP", null), (4, "UBD", "УБД 004512") };
        foreach (var (i, code, doc) in discountPlan.Where(p => p.Index < toPay.Count))
            await Safe(() => _billing.ApplyOrderDiscountAsync(toPay[i].Id, new OrderDiscountRequest { DiscountId = code, DocumentNumber = doc }), "знижка " + code);

        // Учора: каса реєстратури (ПРРО), зміна закрита з Z-звітом
        var desk = await _db.CashRegisters.AsNoTracking().FirstAsync(r => r.Code == RegisterDesk);
        var shiftY = await OpenAsync(desk.Id, 500);
        var k = 0;
        foreach (var o in yesterday) await PayDueAsync(o.Id, k++);
        // повернення частини оплати (пацієнт відмовився від послуги)
        var firstPaid = yesterday.FirstOrDefault();
        if (firstPaid != null) await Safe(() => _cash.PayAsync(firstPaid.Id, new PaymentRequest { Amount = 50, Method = "REFUND", RefundMethod = "CASH", RegisterId = desk.Id, Note = "Відмова від частини послуг" }), "повернення");
        // фіскальні номери чеків (ПРРО) — касир вносить з пристрою
        var fn = 4100;
        foreach (var r in await _db.FiscalReceipts.Where(r => r.ShiftId == shiftY && r.Status == FiscalReceiptStatuses.Pending).OrderBy(r => r.CreatedOn).ToListAsync())
            await _cash.ConfirmReceiptAsync(r.Id, new FiscalConfirmRequest { FiscalNumber = $"30000{fn++}" });
        var live = await _db.CashShifts.Include(s => s.Register).FirstAsync(s => s.Id == shiftY);
        var expected = await ExpectedCashAsync(shiftY, live.OpeningCash);
        await Backdate(shiftY, 1, 8, 0);
        await _cash.CloseShiftAsync(shiftY, new CloseShiftRequest { ActualCash = expected });
        await FixClosedAtAsync(shiftY, Local(1, 18, 5));

        // Сьогодні: каса пункту забору (без фіскалізації), зміна відкрита
        var pointReg = await _db.CashRegisters.AsNoTracking().FirstAsync(r => r.Code == RegisterPoint);
        var shiftT = await OpenAsync(pointReg.Id, 300);
        foreach (var o in today) await PayDueAsync(o.Id, k++, pointReg.Id);
        await Backdate(shiftT, 0, 8, 0, keepPaymentsFromNow: true);
    }

    private async Task<string> OpenAsync(string registerId, decimal opening)
    {
        var open = await _db.CashShifts.AsNoTracking().Where(s => s.RegisterId == registerId && s.Status == CashShiftStatuses.Open).Select(s => s.Id).FirstOrDefaultAsync();
        if (open != null) return open;
        await _cash.OpenShiftAsync(registerId, new OpenShiftRequest { OpeningCash = opening });
        return await _db.CashShifts.AsNoTracking().Where(s => s.RegisterId == registerId && s.Status == CashShiftStatuses.Open).Select(s => s.Id).FirstAsync();
    }

    /// <summary>Оплата всього боргу замовлення: парні — готівкою з решти, непарні — карткою з кодом авторизації термінала.</summary>
    private async Task PayDueAsync(string orderId, int k, string? registerId = null)
    {
        registerId ??= await _db.CashRegisters.AsNoTracking().Where(r => r.Code == RegisterDesk).Select(r => r.Id).FirstAsync();
        var due = await _db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.PatientAmount - o.PaidAmount).FirstAsync();
        if (due <= 0) return;
        var card = k % 2 == 1;
        var req = card
            ? new PaymentRequest { Amount = due, Method = "CARD", RegisterId = registerId, TerminalAuthCode = (482300 + k * 37).ToString(), TerminalRrn = $"6331{k:00000000}", CardMask = $"**** {(1200 + k * 53) % 10000:0000}" }
            : new PaymentRequest { Amount = due, Method = "CASH", RegisterId = registerId, CashReceived = Math.Ceiling(due / 100m) * 100m };
        await Safe(() => _cash.PayAsync(orderId, req), "оплата");
    }

    private async Task<decimal> ExpectedCashAsync(string shiftId, decimal opening)
    {
        var pays = await _db.Payments.AsNoTracking().Where(p => p.ShiftId == shiftId).Select(p => new { p.Amount, p.Method }).ToListAsync();
        return opening + pays.Where(p => p.Method == "CASH" && p.Amount > 0).Sum(p => p.Amount) + pays.Where(p => p.Amount < 0).Sum(p => p.Amount);
    }

    /// <summary>Розносить операції зміни по робочому дню (за Києвом), починаючи з hour:minute daysAgo діб тому.</summary>
    private async Task Backdate(string shiftId, int daysAgo, int hour, int minute, bool keepPaymentsFromNow = false)
    {
        var s = await _db.CashShifts.FirstAsync(x => x.Id == shiftId);
        var start = Local(daysAgo, hour, minute);
        if (start > DateTime.UtcNow) start = DateTime.UtcNow.AddHours(-2);
        s.OpenedAt = start;
        var pays = await _db.Payments.Where(p => p.ShiftId == shiftId).OrderBy(p => p.CreatedOn).ToListAsync();
        var receipts = await _db.FiscalReceipts.Where(r => r.ShiftId == shiftId).ToListAsync();
        var span = (keepPaymentsFromNow ? DateTime.UtcNow.AddMinutes(-5) : start.AddHours(9)) - start;
        for (var i = 0; i < pays.Count; i++)
        {
            var at = start.AddMinutes(10 + span.TotalMinutes * (i + 1) / (pays.Count + 1));
            pays[i].PaidAt = at;
            foreach (var r in receipts.Where(r => r.PaymentId == pays[i].Id && r.FiscalAt != null)) r.FiscalAt = at.AddSeconds(30);
        }
        await _db.SaveChangesAsync();
    }

    private async Task FixClosedAtAsync(string shiftId, DateTime closedAt)
    {
        var s = await _db.CashShifts.FirstAsync(x => x.Id == shiftId);
        s.ClosedAt = closedAt;
        if (s.ZReportJson != null && JsonNode.Parse(s.ZReportJson) is JsonObject z)
        {
            z["closedAt"] = closedAt; z["openedAt"] = s.OpenedAt;
            s.ZReportJson = z.ToJsonString();
        }
        await _db.SaveChangesAsync();
    }

    private async Task Safe(Func<Task<object>> action, string what)
    {
        try { await action(); }
        catch (LisException ex) { _log.LogWarning("Демо каси: {What} пропущено — {Error}", what, ex.Message); }
    }
}
