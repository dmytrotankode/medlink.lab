// =============================================================================
// Демо-дані екрана «Зайнятість ресурсів» (FR-UTL-001…010): щоб теплові карти, завантаженість приладів, навантаження персоналу, пунктів
// забору й черги, прогноз реагентів і рекомендації не були порожніми. Один блок з маркером demo.utilization (ідемпотентно, у власній
// точці збереження); типових налаштувань, на які спираються тести, не змінює. Усе вигадане.
//  • 36 направлень за 13 діб з піками о 9–11 та 14–15, результати з двох приладів; пункти забору чергуються;
//  • стадії проб (центрифугування, аналіз), ТО у пікову годину, простій і lockout ВКЯ;
//  • талони електронної черги за 10 діб (частина понад SLA) — послугу черги й кабінети беремо з наявних;
//  • лот реагенту з високим темпом витрати (списання за 14 діб) — для прогнозу вичерпання.
// Запускається з TenantSeeder для демо-організації лише за Lab:SeedDemoData=true і Lab:DemoExtended=true.
// =============================================================================
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

public sealed class DemoUtilizationSeeder
{
    public const string Marker = "demo.utilization";
    private static readonly int[] PeakHours = { 8, 9, 9, 9, 10, 10, 10, 11, 11, 12, 13, 14, 14, 14, 15, 15, 16, 17, 19 };
    private readonly LisDbContext _db;
    private readonly DemoDataSeeder _base;
    private readonly OrderService _orders;
    private readonly ICurrentEmployee _current;
    private readonly ILogger<DemoUtilizationSeeder> _log;

    public DemoUtilizationSeeder(LisDbContext db, DemoDataSeeder baseSeeder, OrderService orders, ICurrentEmployee current, ILogger<DemoUtilizationSeeder> log)
    {
        _db = db; _base = baseSeeder; _orders = orders; _current = current; _log = log;
    }

    private static readonly TimeZoneInfo Kyiv = LabClock.Zone(null);

    /// <summary>Місцевий (київський) час «daysAgo діб тому, hour:minute» → UTC.</summary>
    private static DateTime Local(int daysAgo, int hour, int minute)
    {
        var l = DateTime.SpecifyKind(DateTime.UtcNow.ToLab(Kyiv).Date.AddDays(-daysAgo).AddHours(hour).AddMinutes(minute), DateTimeKind.Unspecified);
        if (Kyiv.IsInvalidTime(l)) l = l.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(l, Kyiv);
    }

    public async Task SeedAsync()
    {
        if (await _db.SeedMarkers.AnyAsync(m => m.Code == SeedService.MarkerCode(Marker))) return;
        if (!await _db.Employees.AnyAsync(e => e.Id == DemoDataSeeder.Admin)) return;
        await using var tx = await _db.BeginNestedAsync();
        try
        {
            var admin = await _db.Employees.AsNoTracking().FirstAsync(e => e.Id == DemoDataSeeder.Admin);
            _current.Set(admin, admin.Id, "seed"); _db.CurrentUserId = admin.Id;
            await SeedOrdersAsync();
            await SeedEquipmentAsync();
            await SeedQueueAsync();
            await SeedReagentAsync();
            _db.SeedMarkers.Add(new LabSeedMarker { Code = SeedService.MarkerCode(Marker), Note = "Демо-дані екрана «Зайнятість ресурсів»", AppliedOn = DateTime.UtcNow });
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _db.ChangeTracker.Clear();
            _log.LogError(ex, "Демо-дані зайнятості ресурсів не створено");
        }
    }

    private async Task SeedOrdersAsync()
    {
        var sysmex = await _db.Analyzers.Where(a => a.Code == DemoDataSeeder.SysmexCode).Select(a => a.Id).FirstOrDefaultAsync();
        var mindray = await _db.Analyzers.Where(a => a.Code == DemoDataSeeder.MindrayCode).Select(a => a.Id).FirstOrDefaultAsync();
        if (sysmex == null || mindray == null) return;
        var points = await _db.Divisions.AsNoTracking().Where(d => d.Type == DivisionTypes.CollectionPoint).OrderBy(d => d.Code).Select(d => d.Id).ToListAsync();
        if (points.Count == 0) return;
        var patients = await _db.Patients.AsNoTracking().OrderBy(p => p.Id).Select(p => p.Id).Take(24).ToListAsync();
        if (patients.Count == 0) return;
        var staffReceive = new[] { DemoDataSeeder.Technician, DemoDataSeeder.Registrar };
        for (var i = 0; i < 36; i++)
        {
            var hour = PeakHours[(i * 7) % PeakHours.Length];
            var daysAgo = 1 + i % 13;
            var onSysmex = i % 2 == 0;
            var req = new CreateOrderRequest { PatientId = patients[i % patients.Count], DoctorId = DemoDataSeeder.Doctor, DepartmentId = points[i % points.Count], ClinicalNotes = "Демо: зайнятість ресурсів" };
            foreach (var code in onSysmex ? new[] { "WBC", "HGB", "RBC", "PLT" } : new[] { "GLU", "CREAT", "UREA", "ALT", "AST" }) req.TestIds.Add(code);
            try
            {
                var o = await _orders.CreateAsync(req);
                await _base.CollectReceive(o);
                await _base.Enter(o, onSysmex ? new() { ["WBC"] = 6.1, ["HGB"] = 134, ["RBC"] = 4.5, ["PLT"] = 250 } : new() { ["GLU"] = 5.0, ["CREAT"] = 80, ["UREA"] = 5.0, ["ALT"] = 25, ["AST"] = 22 }, onSysmex ? sysmex : mindray);
                await RetimeAsync(o.Id, daysAgo, hour, (i * 11) % 50, points[i % points.Count], staffReceive[i % staffReceive.Length]);
            }
            catch (Exception ex)
            {
                _db.ChangeTracker.Clear();
                _log.LogWarning(ex, "Демо зайнятості: направлення {N} пропущено", i);
            }
        }
    }

    /// <summary>Переносить подієві мітки направлення на задану добу й годину (за Києвом) і розставляє виконавців.</summary>
    private async Task RetimeAsync(string orderId, int daysAgo, int hour, int minute, string pointId, string receiverId)
    {
        var order = await _db.Orders.Include(o => o.Samples).Include(o => o.Tests).ThenInclude(t => t.Result).FirstAsync(o => o.Id == orderId);
        var t0 = Local(daysAgo, hour, minute);
        order.OrderDatetime = t0.AddMinutes(-5);
        foreach (var s in order.Samples)
        {
            s.CollectedAt = t0; s.CollectedById = DemoDataSeeder.Nurse;
            s.ReceivedAt = t0.AddMinutes(35 + minute % 20); s.ReceivedById = receiverId;
            _db.StageEvents.Add(new LabSampleStageEvent { SampleId = s.Id, StageCode = "CENTRIFUGE", At = s.ReceivedAt.Value.AddMinutes(8), ById = receiverId, Note = "Центрифугування" });
            _db.StageEvents.Add(new LabSampleStageEvent { SampleId = s.Id, StageCode = "ANALYSIS", At = s.ReceivedAt.Value.AddMinutes(20), ById = DemoDataSeeder.Technician, Note = "Аналіз на приладі" });
        }
        var k = 0;
        foreach (var t in order.Tests.Where(t => t.Result != null))
        {
            var entered = t0.AddMinutes(75 + minute % 30 + k++);
            t.AnalysisStartedAt = entered.AddMinutes(-(4 + minute % 6));
            t.Result!.EnteredAt = entered; t.Result.MeasuredAt = entered; t.Result.EnteredById = DemoDataSeeder.Technician;
        }
        await _db.SaveChangesAsync();
    }

    private async Task SeedEquipmentAsync()
    {
        var analyzers = await _db.Analyzers.AsNoTracking().Where(a => a.Code == DemoDataSeeder.SysmexCode || a.Code == DemoDataSeeder.MindrayCode).ToListAsync();
        var sysmex = analyzers.FirstOrDefault(a => a.Code == DemoDataSeeder.SysmexCode);
        var mindray = analyzers.FirstOrDefault(a => a.Code == DemoDataSeeder.MindrayCode);
        if (mindray != null)
            _db.EquipmentDowntimes.Add(new LabEquipmentDowntime
            {
                AnalyzerId = mindray.Id, Status = AnalyzerServiceStatuses.Maintenance, StartedAt = Local(3, 13, 0), EndedAt = Local(3, 15, 30), Reason = "Заміна лампи фотометра (демо)",
                StartedById = DemoDataSeeder.Technician, EndedById = DemoDataSeeder.Technician, ReturnMode = "QC"
            });
        if (sysmex != null)
        {
            _db.Lockouts.Add(new LabAnalyzerLockout
            {
                AnalyzerId = sysmex.Id, Reason = "Правило 1-3s: контроль рівня 2 поза межами (демо)", StartedAt = Local(6, 9, 20), ResolvedAt = Local(6, 11, 50), ResolvedById = DemoDataSeeder.Doctor,
                Cause = "Закінчення реагенту-розчинника", Action = "Заміна реагенту, повторний контроль"
            });
            // щоденне ТО в пікову годину — підстава для рекомендації «перенести ТО»
            foreach (var d in new[] { 2, 4, 8 })
                _db.EquipmentEvents.Add(new LabEquipmentEvent
                {
                    AnalyzerId = sysmex.Id, Kind = EquipmentEventKinds.MaintDaily, StartedAt = Local(d, 10, 5), EndedAt = Local(d, 10, 35), Description = "Щоденне ТО (демо: у пікову годину)",
                    Source = "MANUAL", PerformerId = DemoDataSeeder.Technician, RecordedById = DemoDataSeeder.Technician
                });
        }
        await _db.SaveChangesAsync();
    }

    private async Task SeedQueueAsync()
    {
        var service = await _db.QueueServices.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.Kind == QueueServiceKinds.Blood ? 0 : 1).ThenBy(s => s.Code).FirstOrDefaultAsync();
        if (service == null)
        {
            service = new LabQueueService { Code = "BLD", Name = "Забір крові", Kind = QueueServiceKinds.Blood, SlaMinutes = 15, SortOrder = 1, IsActive = true };
            _db.QueueServices.Add(service);
            await _db.SaveChangesAsync();
        }
        var rooms = await _db.QueueRooms.AsNoTracking().Where(r => r.IsActive).ToListAsync();
        var n = 0;
        for (var day = 1; day <= 10; day++)
        {
            var seq = 100;
            foreach (var hour in new[] { 8, 8, 9, 9, 9, 10, 10, 10, 11, 12, 14, 14, 15, 16 })
            {
                var issued = Local(day, hour, 3 + (n * 7) % 50);
                var wait = hour is 9 or 10 ? 12 + (n * 5) % 25 : 3 + (n * 3) % 9;
                var room = rooms.Count == 0 ? null : rooms[n % rooms.Count];
                seq++; n++;
                _db.QueueTickets.Add(new LabQueueTicket
                {
                    ServiceId = service.Id, ServiceCode = service.Code, QueueDay = ElectronicQueueService.Day(issued, Kyiv), Seq = seq, Number = $"{service.Code}-{seq:000}", Priority = QueuePriorities.Normal,
                    Status = n % 17 == 0 ? QueueTicketStatuses.NoShow : QueueTicketStatuses.Done, Source = "KIOSK", IssuedAt = issued, WaitingSince = issued, CalledAt = issued.AddMinutes(wait),
                    ServingAt = issued.AddMinutes(wait + 1), DoneAt = issued.AddMinutes(wait + 8), RoomId = room?.Id, RoomName = room?.Name, CalledById = n % 2 == 0 ? DemoDataSeeder.Nurse : DemoDataSeeder.Registrar,
                    AccessCode = Guid.NewGuid().ToString("N")[..16]
                });
            }
        }
        await _db.SaveChangesAsync();
    }

    private async Task SeedReagentAsync()
    {
        var mindray = await _db.Analyzers.AsNoTracking().Where(a => a.Code == DemoDataSeeder.MindrayCode).Select(a => a.Id).FirstOrDefaultAsync();
        if (mindray == null) return;
        var lot = new LabReagentLot
        {
            AnalyzerId = mindray, TestCode = "ALT", ReagentName = "ALT (IFCC) · набір для прогнозу", LotNumber = "UTL-DEMO-01", Manufacturer = "Mindray", TestsInitial = 500, TestsRemaining = 90, MinimumTests = 50,
            ExpiryDate = DateTime.UtcNow.Date.AddDays(120), OpenedAt = DateTime.UtcNow.AddDays(-40), UnitsPerTest = 1, IsActive = true
        };
        _db.ReagentLots.Add(lot);
        await _db.SaveChangesAsync();
        for (var d = 1; d <= 14; d++)
            for (var k = 0; k < 12; k++)
                _db.ReagentConsumptions.Add(new LabReagentConsumption { LotId = lot.Id, AnalyzerId = mindray, TestCode = "ALT", Units = 1, Kind = "AUTO", At = Local(d, 8 + k % 10, k * 4) });
        await _db.SaveChangesAsync();
    }
}
