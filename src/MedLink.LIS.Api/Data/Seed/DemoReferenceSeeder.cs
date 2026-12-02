// =============================================================================
// Демо-наповнення розділів, які без даних виглядали порожніми: склад (номенклатура, залишки, рухи, інвентаризація, заявка на закупівлю),
// журнал приладів і партії реагентів патоморфології, маршрут кур'єра з геомітками, робочі штативи, пункт забору з набором тари.
// Один блок з маркером demo.reference (ідемпотентно, у власній точці збереження). Усе вигадане.
// Запускається з TenantSeeder для демо-організації за Lab:SeedDemoData=true.
// =============================================================================
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

public sealed class DemoReferenceSeeder
{
    public const string Marker = "demo.reference";
    private readonly LisDbContext _db;
    private readonly StockService _stock;
    private readonly PathologyExtService _path;
    private readonly PreanalyticsService _pre;
    private readonly WorkRackService _racks;
    private readonly CollectionPointService _points;
    private readonly ICurrentEmployee _current;
    private readonly ILogger<DemoReferenceSeeder> _log;

    public DemoReferenceSeeder(LisDbContext db, StockService stock, PathologyExtService path, PreanalyticsService pre, WorkRackService racks, CollectionPointService points, ICurrentEmployee current, ILogger<DemoReferenceSeeder> log)
    {
        _db = db; _stock = stock; _path = path; _pre = pre; _racks = racks; _points = points; _current = current; _log = log;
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
            await SeedStockAsync();
            await SeedPathologyAsync();
            await SeedLogisticsAsync();
            await SeedRacksAsync();
            _db.SeedMarkers.Add(new LabSeedMarker { Code = SeedService.MarkerCode(Marker), Note = "Демо-наповнення довідників: склад, гістологія, маршрути, штативи", AppliedOn = DateTime.UtcNow });
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _db.ChangeTracker.Clear();
            _log.LogError(ex, "Демо-наповнення довідників не створено");
        }
    }

    // ------------------------------------------------------------------ склад
    private sealed record Item(string Code, string Name, string Category, string Unit, int Pack, string Supplier, string Catalog, decimal Price, decimal Min, decimal Max, decimal Packs, string? Lot, int ExpiryMonths);

    private static readonly Item[] Items =
    {
        new("REA-GLU", "Реагент «Глюкоза» GOD-PAP, 4×50 мл", "REAGENT", "мл", 200, "Mindray", "105-000450-00", 2480m, 200, 800, 3, "GLU-77812", 9),
        new("REA-CREAT", "Реагент «Креатинін» (Яффе), 4×40 мл", "REAGENT", "мл", 160, "Mindray", "105-000451-00", 2210m, 160, 640, 2, "CRE-55120", 6),
        new("REA-ALT", "Реагент «АЛТ» IFCC, 4×40 мл", "REAGENT", "мл", 160, "Mindray", "105-000462-00", 2650m, 160, 640, 3, "ALT-31407", 8),
        new("REA-UREA", "Реагент «Сечовина», 4×40 мл", "REAGENT", "мл", 160, "Mindray", "105-000470-00", 1980m, 160, 480, 2, "URE-20918", 10),
        new("REA-CBC-DIL", "Розчин CELLPACK DCL, 20 л", "REAGENT", "л", 20, "Sysmex", "CP-DCL-20", 5900m, 20, 80, 2, "CP-24091A", 6),
        new("REA-CBC-LYS", "Лізуючий реагент SULFOLYSER, 1,5 л", "REAGENT", "л", 3, "Sysmex", "SL-1500", 7400m, 3, 12, 1, "SL-24110", 12),
        new("CTRL-BIO-L1", "Контрольна сироватка біохімічна, рівень 1, 5×5 мл", "CONTROL", "мл", 25, "Randox", "HN1530", 3350m, 25, 100, 1, "CCM1-5581", 14),
        new("CTRL-BIO-L2", "Контрольна сироватка біохімічна, рівень 2, 5×5 мл", "CONTROL", "мл", 25, "Randox", "HN1532", 3350m, 25, 100, 1, "CCM2-5582", 14),
        new("CAL-BIO", "Калібратор біохімічний, 5×5 мл", "CALIBRATOR", "мл", 25, "Mindray", "105-000500-00", 4100m, 25, 75, 1, "CAL-88120", 18),
        new("TUBE-SST", "Пробірка вакуумна з гелем і активатором згортання 5 мл", "TUBE", "шт", 100, "Greiner Bio-One", "456071", 1450m, 200, 1000, 6, null, 0),
        new("TUBE-EDTA", "Пробірка вакуумна K2-EDTA 4 мл", "TUBE", "шт", 100, "Greiner Bio-One", "454021", 1280m, 200, 1000, 5, null, 0),
        new("TUBE-CIT", "Пробірка вакуумна з цитратом натрію 3,2% 2,7 мл", "TUBE", "шт", 100, "Greiner Bio-One", "454329", 1390m, 100, 500, 3, null, 0),
        new("TIP-200", "Наконечники для дозаторів 200 мкл", "TIP", "шт", 1000, "Eppendorf", "0030000870", 780m, 1000, 5000, 4, null, 0),
        new("CUV-80", "Кювети реакційні одноразові, 80 шт", "CUVETTE", "шт", 80, "Mindray", "105-001040-00", 960m, 160, 800, 4, null, 0),
        new("PPE-GLOVE-M", "Рукавички нітрилові, розмір M, 100 шт", "PPE", "шт", 100, "Medicom", "SafeTouch-M", 310m, 300, 1500, 5, null, 0),
        new("OTH-LABEL", "Етикетки термотрансферні 40×25 мм, рулон 1000 шт", "OTHER", "шт", 1000, "Zebra", "3007207-T", 540m, 2000, 8000, 3, null, 0)
    };

    private async Task SeedStockAsync()
    {
        if (await _db.StockItems.AnyAsync()) return;
        foreach (var i in Items)
            await _stock.SaveItemAsync(null, new StockItemRequest { Code = i.Code, Name = i.Name, Category = i.Category, Unit = i.Unit, PackSize = i.Pack, Supplier = i.Supplier, CatalogNumber = i.Catalog, PackPrice = i.Price });
        var ids = await _db.StockItems.AsNoTracking().ToDictionaryAsync(x => x.Code, x => x.Id);
        foreach (var i in Items) await _stock.SaveLevelsAsync(ids[i.Code], new() { new StockLevelRequest { DivisionId = null, MinQty = i.Min, MaxQty = i.Max } });
        var now = DateTime.UtcNow;
        // надходження: основна накладна 5 тижнів тому, друга — докупівля пробірок і рукавичок 9 днів тому
        await _stock.ReceiptAsync(new StockReceiptRequest
        {
            DocumentNumber = "ПН-0412", At = now.AddDays(-35),
            Lines = Items.Where(i => i.Packs > 0).Select(i => new StockLineRequest { ItemId = ids[i.Code], Packages = (int)i.Packs, LotNumber = i.Lot, ExpiryDate = i.Lot == null ? null : now.AddMonths(i.ExpiryMonths) }).ToList()
        });
        await _stock.ReceiptAsync(new StockReceiptRequest
        {
            DocumentNumber = "ПН-0437", At = now.AddDays(-9),
            Lines = new()
            {
                new StockLineRequest { ItemId = ids["TUBE-SST"], Packages = 4 }, new StockLineRequest { ItemId = ids["TUBE-EDTA"], Packages = 3 },
                new StockLineRequest { ItemId = ids["PPE-GLOVE-M"], Packages = 3 }
            }
        });
        // видача на пункт забору й списання браку
        var point = await _db.Divisions.AsNoTracking().Where(d => d.Code == DemoDataSeeder.CollectionPointCode).Select(d => d.Id).FirstOrDefaultAsync();
        if (point != null)
            await _stock.TransferAsync(new StockTransferRequest
            {
                FromDivisionId = null, ToDivisionId = point, Comment = "Видача тари на пункт забору",
                Lines = new() { new StockLineRequest { ItemId = ids["TUBE-SST"], Qty = 200 }, new StockLineRequest { ItemId = ids["TUBE-EDTA"], Qty = 150 }, new StockLineRequest { ItemId = ids["TUBE-CIT"], Qty = 100 } }
            });
        await _stock.WriteOffAsync(new StockWriteOffRequest { Reason = "DEFECT", Comment = "Пошкоджена упаковка при розвантаженні", Lines = new() { new StockLineRequest { ItemId = ids["TIP-200"], Qty = 250 } } });
        // інвентаризація складу лабораторії: проведена з нестачею по двох позиціях
        var inv = await _stock.StartInventoryAsync(null, "Місячна інвентаризація");
        var invId = (string)inv.GetType().GetProperty("Id")!.GetValue(inv)!;
        var balances = (await _stock.BalancesAsync(null, null)).Select(b => (dynamic)b).ToList();
        var counts = new List<InventoryCountRequest>();
        foreach (var b in balances)
        {
            string itemId = b.itemId; decimal qty = b.qty;
            var code = ids.First(kv => kv.Value == itemId).Key;
            counts.Add(new InventoryCountRequest { ItemId = itemId, CountedQty = code is "TUBE-SST" ? qty - 12 : code is "PPE-GLOVE-M" ? qty - 40 : qty, Note = code is "TUBE-SST" or "PPE-GLOVE-M" ? "Нестача за підрахунком" : null });
        }
        await _stock.CountInventoryAsync(invId, counts);
        await _stock.PostInventoryAsync(invId);
        // друга, відкрита інвентаризація пункту забору
        if (point != null) await _stock.StartInventoryAsync(point, "Поточна інвентаризація пункту");
        // заявка на закупівлю за мінімальними залишками
        await _stock.RefreshPurchaseDraftsAsync();
    }

    // ------------------------------------------------------------------ патоморфологія
    private async Task SeedPathologyAsync()
    {
        if (!await _db.PathDevices.AnyAsync())
        {
            foreach (var (code, name, kind) in new[]
            {
                ("PROC-1", "Гістопроцесор Leica ASP300 S", "PROCESSOR"), ("PROC-2", "Гістопроцесор Thermo Excelsior AS", "PROCESSOR"),
                ("EMB-1", "Станція заливки Leica EG1150 H/C", "EMBEDDER"), ("MIC-1", "Ротаційний мікротом Leica RM2255", "MICROTOME"),
                ("MIC-2", "Ротаційний мікротом Thermo HM 340 E", "MICROTOME"), ("STN-1", "Автомат фарбування Leica ST5020", "STAINER"),
                ("STN-2", "Автомат ІГХ Ventana BenchMark GX", "STAINER"), ("OTH-1", "Водяна баня для розправлення зрізів Leica HI1210", "OTHER")
            })
                await _path.SaveDeviceAsync(null, new PathDeviceRequest { Code = code, Name = name, Kind = kind });
        }
        if (!await _db.ReagentLots.AnyAsync(l => l.AnalyzerId == null && l.TestCode != null))
        {
            var now = DateTime.UtcNow;
            var lots = new (string Marker, string Name, string Lot, int Tests, int Left, int Min, int Months, int OpenedDaysAgo)[]
            {
                ("ER", "Антитіло до рецептора естрогену, клон SP1", "ER-2210A", 50, 34, 8, 7, 12), ("PR", "Антитіло до рецептора прогестерону, клон 1E2", "PR-2211B", 50, 31, 8, 7, 12),
                ("HER2", "Антитіло HER2/neu, клон 4B5", "H2-0904C", 50, 12, 10, 5, 20), ("Ki-67", "Антитіло Ki-67, клон 30-9", "KI-3302A", 50, 41, 8, 9, 5),
                ("CK7", "Антитіло до цитокератину 7, клон SP52", "K7-1187D", 50, 44, 8, 11, 3), ("CK20", "Антитіло до цитокератину 20, клон SP33", "K20-1190D", 50, 6, 8, 4, 30),
                ("GATA3", "Антитіло GATA3, клон L50-823", "G3-7745A", 50, 27, 8, 8, 9), ("p53", "Антитіло p53, клон DO-7", "P5-6612B", 50, 38, 8, 10, 6),
                ("MLH1", "Антитіло MLH1, клон M1", "ML-5521A", 50, 19, 8, 6, 15), ("PMS2", "Антитіло PMS2, клон EPR3947", "PM-5530A", 50, 21, 8, 6, 15),
                ("MSH2", "Антитіло MSH2, клон G219-1129", "MS2-5541A", 50, 23, 8, 6, 15), ("MSH6", "Антитіло MSH6, клон SP93", "MS6-5550A", 50, 25, 8, 6, 15)
            };
            foreach (var l in lots)
                _db.ReagentLots.Add(new LabReagentLot
                {
                    Id = SeedId("demo-ihc-lot:" + l.Marker), AnalyzerId = null, TestCode = l.Marker, ReagentName = l.Name, LotNumber = l.Lot, Manufacturer = l.Marker is "HER2" or "MLH1" ? "Ventana / Roche" : "Ventana / Roche",
                    TestsInitial = l.Tests, TestsRemaining = l.Left, MinimumTests = l.Min, ExpiryDate = now.AddMonths(l.Months), OpenedAt = now.AddDays(-l.OpenedDaysAgo), OnboardStabilityDays = 90, IsActive = true
                });
            await _db.SaveChangesAsync();
        }
    }

    private static string SeedId(string key) => DeterministicGuid.For(key);

    // ------------------------------------------------------------------ логістика
    private async Task SeedLogisticsAsync()
    {
        var point = await _db.Divisions.AsNoTracking().Where(d => d.Code == DemoDataSeeder.CollectionPointCode).Select(d => d.Id).FirstOrDefaultAsync();
        var lab = await _db.Divisions.AsNoTracking().Where(d => d.Code == DemoDataSeeder.DeptCode).Select(d => d.Id).FirstOrDefaultAsync();
        if (point == null || lab == null || await _db.CourierRoutes.AnyAsync()) return;
        var route = await _pre.CreateRouteAsync(new CourierRouteRequest
        {
            Code = "ROUTE-1", Name = "Пункт забору → лабораторія", CourierName = "Ткаченко А.М.", CourierPhone = "+380671000005", CourierEmployeeId = DemoDataSeeder.CourierMan, MaxTransitMinutes = 120,
            Points = new() { new CourierRoutePointRequest { DepartmentId = point, PlannedOffsetMinutes = 0 }, new CourierRoutePointRequest { DepartmentId = lab, PlannedOffsetMinutes = 45 } }
        });
        var routeId = (string)route.GetType().GetProperty("Id")!.GetValue(route)!;
        await _points.SaveAsync(point, new CollectionPointProfileRequest
        {
            Address = "вул. Хрещатик, 22, Київ", WorkSchedule = "Пн–Пт 07:30–13:00; Сб 08:00–11:00", ResponsibleNurseId = DemoDataSeeder.Nurse, CourierRouteId = routeId,
            DefaultTubeSet = await DefaultTubeSetAsync()
        });
        // зворотний міні-маршрут передачі з геомітками (Київ): забір на пункті → зупинка → передача в лабораторію
        var manifest = await _db.Logistics.FirstOrDefaultAsync(m => m.OriginDepartmentId == point && m.DestinationDepartmentId == lab);
        if (manifest == null) return;
        manifest.RouteId = routeId;
        var t0 = (manifest.DispatchedAt ?? DateTime.UtcNow.AddMinutes(-50)).AddMinutes(-1);
        var geo = new (string Kind, int Offset, double Lat, double Lon, string Dep, double Temp)[]
        {
            ("PICKUP", 0, 50.4478, 30.5222, point, 4.5), ("STOP", 18, 50.4423, 30.5174, point, 4.8), ("ARRIVAL", 41, 50.4381, 30.5253, lab, 5.1)
        };
        foreach (var g in geo)
            _db.CourierCheckpoints.Add(new LabCourierCheckpoint { ManifestId = manifest.Id, DepartmentId = g.Dep, Kind = g.Kind, ScannedAt = t0.AddMinutes(g.Offset), ScannedById = DemoDataSeeder.Courier, Temperature = g.Temp, Latitude = g.Lat, Longitude = g.Lon, Note = "Сканування кур'єром" });
        await _db.SaveChangesAsync();
    }

    private async Task<List<TubeSetItem>> DefaultTubeSetAsync()
    {
        var tubes = await _db.TubeTypes.AsNoTracking().OrderBy(t => t.Id).Take(3).Select(t => t.Id).ToListAsync();
        var qty = new[] { 150, 100, 50 };
        return tubes.Select((id, i) => new TubeSetItem { TubeTypeId = id, Quantity = qty[i] }).ToList();
    }

    // ------------------------------------------------------------------ робочі штативи
    private async Task SeedRacksAsync()
    {
        if (await _db.WorkRacks.AnyAsync()) return;
        var lab = await _db.Divisions.AsNoTracking().Where(d => d.Code == DemoDataSeeder.DeptCode).Select(d => d.Id).FirstOrDefaultAsync();
        var mindray = await _db.Analyzers.AsNoTracking().Where(a => a.Code == DemoDataSeeder.MindrayCode).Select(a => a.Id).FirstOrDefaultAsync();
        var sysmex = await _db.Analyzers.AsNoTracking().Where(a => a.Code == DemoDataSeeder.SysmexCode).Select(a => a.Id).FirstOrDefaultAsync();
        await _racks.SaveAsync(null, new WorkRackRequest { Code = "SORT-1", Name = "Сортування: вхідні проби", Kind = "DEPARTMENT", DepartmentId = lab, PositionsCount = 50 });
        if (mindray != null) await _racks.SaveAsync(null, new WorkRackRequest { Code = "BIO-1", Name = "Біохімічний аналізатор: штатив 1", Kind = "ANALYZER", AnalyzerId = mindray, PositionsCount = 20 });
        if (sysmex != null) await _racks.SaveAsync(null, new WorkRackRequest { Code = "HEM-1", Name = "Гематологічний аналізатор: штатив 1", Kind = "ANALYZER", AnalyzerId = sysmex, PositionsCount = 10 });
    }
}
