// =============================================================================
// Демо-організація «Обласна клінічна лікарня» (окремий тенант). Вмикається конфігурацією Lab:Hokl:Enabled=true.
// Структура (ідемпотентно, маркер hokl.org): реквізити, org_organization/org_department (як в evomis) і tn_division, лабораторні
// підрозділи, персонал з ролями, районні лікарні-замовники з договірним прайсом, парк приладів з картою каналів ABL800 і коннектором,
// критичні значення, панель «Травма», склад і лоти реагентів з цінами закупівель.
// Історія (маркер hokl.history): замовлення, проби, результати, критичні дзвінки, посіви з антибіотикограмою за Lab:Hokl:Days діб
// з добовим профілем і розподілом за відділеннями; CITO переважно з приймального й реанімацій; нарахування районним лікарням.
// Скидання (ResetAsync) видаляє транзакційні дані тенанта (замовлення, пацієнтів і все, що на них посилається) і будує історію заново.
// =============================================================================
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Bi;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public sealed class HoklDemoSeeder
{
    public const string DefaultTenantId = "0c0f1a00-0000-4000-8000-0000000000c1";
    public const string OrgMarker = "hokl.org", HistoryMarker = "hokl.history", KpiMarker = "hokl.kpi";
    /// <summary>Одноразовий маркер профілю налаштувань HOKL_TRANSITION (рішення наради 04.12.2026). Нова версія профілю — новий суфікс маркера.</summary>
    public const string SettingsProfileMarker = "hokl.settings.hokl_transition.v1";
    public const string ConnectorName = "Коннектор ургентної лабораторії";
    public const string DistrictPriceList = "OKL-DISTRICT";

    private readonly LisDbContext _db;
    private readonly IConfiguration _cfg;
    private readonly ICurrentEmployee _current;
    private readonly CriticalValueService _critical;
    private readonly MassCasualtyService _mass;
    private readonly IServiceProvider _services;
    private readonly ILogger<HoklDemoSeeder> _log;

    public HoklDemoSeeder(LisDbContext db, IConfiguration cfg, ICurrentEmployee current, CriticalValueService critical, MassCasualtyService mass, IServiceProvider services, ILogger<HoklDemoSeeder> log)
    {
        _db = db; _cfg = cfg; _current = current; _critical = critical; _mass = mass; _services = services; _log = log;
    }

    public static bool Enabled(IConfiguration cfg) => cfg.GetValue<bool>("Lab:Hokl:Enabled");
    public static string TenantIdOf(IConfiguration cfg) => cfg["Lab:Hokl:TenantId"] is { Length: > 0 } id ? id : DefaultTenantId;
    public static string EmployeeId(string key) => DeterministicGuid.For("hokl:employee:" + key);
    private int Days => Math.Clamp(_cfg.GetValue<int?>("Lab:Hokl:Days") ?? 90, 1, 400);
    private int OrdersPerDay => Math.Clamp(_cfg.GetValue<int?>("Lab:Hokl:OrdersPerDay") ?? 450, 1, 5000);
    private int KpiYears => Math.Clamp(_cfg.GetValue<int?>("Lab:Hokl:KpiYears") ?? 3, 0, 5);
    private int RandomSeed => _cfg.GetValue<int?>("Lab:Hokl:Seed") ?? 20261201;

    public bool IsHoklTenant => _db.CurrentTenantId == TenantIdOf(_cfg);

    /// <summary>Під час старту: створює тенант, сіє довідники (як для будь-якої організації) і дані ХОКЛ.</summary>
    public static async Task RunOnStartupAsync(IServiceProvider services, IConfiguration cfg, ILogger logger)
    {
        if (!Enabled(cfg)) return;
        var tenantId = TenantIdOf(cfg);
        try
        {
            await EnsureTenantAsync(services, tenantId);
            await TenantSeeder.SeedTenantAsync(services, tenantId, cfg, logger);
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            // без спільної транзакції: кожен етап (структура, історія, агрегати, наповнення екранів) фіксується окремо — збій пізнього етапу
            // на великому обсязі не відкочує вже створену організацію і персонал
            using (db.Tenant.RunAs(tenantId))
            using (db.Division.RunAs(null))
                await scope.ServiceProvider.GetRequiredService<HoklDemoSeeder>().SeedAsync();
        }
        catch (Exception ex) { logger.LogError(ex, "Демо-організацію ХОКЛ не створено"); }
    }

    public static async Task EnsureTenantAsync(IServiceProvider services, string tenantId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            if (await db.Tenants.AnyAsync(t => t.Id == tenantId)) return;
            db.Tenants.Add(new TnTenant { Id = tenantId, Name = HoklData.TenantName, Type = TenantTypes.Laboratory });
            db.TenantSettings.Add(new TnSettings { TenantId = tenantId });
            await db.SaveChangesAsync();
        });
    }

    private Task<bool> MarkedAsync(string marker) => _db.SeedMarkers.AnyAsync(m => m.Code == SeedService.MarkerCode(marker));

    private async Task MarkAsync(string marker, string note)
    {
        _db.SeedMarkers.Add(new LabSeedMarker { Code = SeedService.MarkerCode(marker), Note = note, AppliedOn = DateTime.UtcNow });
        await _db.SaveChangesAsync();
    }

    /// <summary>Ідемпотентне заповнення (у контексті тенанта ХОКЛ).</summary>
    public async Task SeedAsync()
    {
        if (!IsHoklTenant) throw new InvalidOperationException("Сідер ХОКЛ виконується лише в тенанті ХОКЛ");
        await StageAsync("Структура", async () =>
        {
            if (!await MarkedAsync(OrgMarker))
            {
                await SeedOrganizationAsync();
                await MarkAsync(OrgMarker, "Структура демо-організації ХОКЛ");
            }
            else
            {
                await EnsureStaffAsync(); // персонал, доданий після першого засівання (патоморфологія)
                await EnsureChannelMapsAsync();
            }
            await ActAsAdminAsync();
            await _services.GetRequiredService<HoklClientsSeeder>().EnsureClientsAsync();
        });
        await StageAsync("Історія замовлень", async () =>
        {
            if (await MarkedAsync(HistoryMarker)) return;
            var n = await new HoklHistoryGenerator(_db, Days, OrdersPerDay, RandomSeed, DateTime.UtcNow).RunAsync();
            await MarkAsync(HistoryMarker, $"Історія ХОКЛ: {n} замовлень");
            _log.LogInformation("ХОКЛ: історія — {Orders} замовлень", n);
        });
        if (KpiYears > 0)
            await StageAsync("Добові агрегати показників", async () =>
            {
                if (await MarkedAsync(KpiMarker)) return;
                var n = await SeedKpiHistoryAsync();
                await MarkAsync(KpiMarker, $"Добові агрегати показників: {n} рядків за {KpiYears} р.");
            });
        await StageAsync("Патоморфологія", async () =>
        {
            if (await MarkedAsync(HoklPathologySeeder.Marker)) return;
            var cases = await _services.GetRequiredService<HoklPathologySeeder>().SeedAsync();
            await ActAsAdminAsync();
            if (cases > 0) await MarkAsync(HoklPathologySeeder.Marker, $"Патоморфологія ХОКЛ: {cases} справ");
        });
        await SeedDemoContentAsync();
    }

    /// <summary>
    /// Етап засівання у власній транзакції тенанта (під час старту — фіксується одразу; у запиті з наявною транзакцією — виконується в ній).
    /// Пише в журнал тривалість і пам'ять процесу: на повному обсязі (≈ 40 тис. замовлень) сідер має вкладатися в ліміт пам'яті стенду.
    /// </summary>
    private async Task StageAsync(string name, Func<Task> action)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        await _db.RunInTenantAsync(action);
        _db.ChangeTracker.Clear();
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        _log.LogInformation("ХОКЛ: етап «{Stage}» — {Ms} мс, пам'ять процесу {WorkingSetMb} МБ (керована {ManagedMb} МБ)",
            name, sw.ElapsedMilliseconds, process.WorkingSet64 / (1024 * 1024), GC.GetTotalMemory(false) / (1024 * 1024));
    }

    /// <summary>Наповнення екранів роликів: клініки-замовники, контроль якості, документи, лікарі й чергування. Кожен крок ідемпотентний і не зупиняє інші.</summary>
    private async Task SeedDemoContentAsync()
    {
        // кожен крок — окремий етап із точкою збереження: помилка кроку відкочує лише його, а не перериває транзакцію для наступних
        async Task Step(string marker, string note, Func<Task<int>> action) => await StageAsync(note, async () =>
        {
            await using var tx = await _db.BeginNestedAsync();
            try
            {
                await ActAsAdminAsync();
                if (marker != "" && await MarkedAsync(marker)) return;
                var n = await action();
                await ActAsAdminAsync();
                if (marker != "") await MarkAsync(marker, $"{note}: {n}");
                await tx.CommitAsync();
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "ХОКЛ: крок «{Note}» не виконано", note);
                await tx.RollbackAsync();
                _db.ChangeTracker.Clear();
            }
        });
        // профіль ХОКЛ застосовується один раз (маркер): пізніші зміни адміністратора в «Налаштуваннях лабораторії» не перезаписуються
        await Step("", "Профіль налаштувань ХОКЛ (перехідний період)", EnsureTransitionProfileAsync);
        await Step(HoklClientsSeeder.Marker, "Клініки-замовники", () => _services.GetRequiredService<HoklClientsSeeder>().RepairHistoryAsync());
        await Step("", "Лікарі й чергування", () => _services.GetRequiredService<HoklDutySeeder>().SeedAsync());
        await Step(HoklQualitySeeder.Marker, "Контроль якості", () => _services.GetRequiredService<HoklQualitySeeder>().SeedAsync());
        await Step(HoklDocumentsSeeder.Marker, "Документи", () => _services.GetRequiredService<HoklDocumentsSeeder>().SeedAsync());
        await Step("hokl.regjournals", "Реєстраційні журнали", async () =>
        {
            await _services.GetRequiredService<RegJournalsDemoSeeder>().SeedAsync();
            return await _db.RegJournals.CountAsync();
        });
        await Step(HoklLiveRepair.Marker, "Закриття застарілих замовлень і CITO", async () => (await _services.GetRequiredService<HoklLiveRepair>().RepairHistoryAsync()).Closed);
        await Step(HoklLiveRepair.TatMarker, "Реалістичний час виконання (TAT)", () => _services.GetRequiredService<HoklLiveRepair>().RetimeTatAsync());
        await Step("", "Свіжі CITO і поточні замовлення", async () => (await _services.GetRequiredService<HoklLiveRepair>().PrepareLiveAsync()).GeneratedOrders);
        await Step("", "Екрани роликів", async () => { await _services.GetRequiredService<HoklScreensSeeder>().RunAsync(); return 0; });
        // A5: останнім кроком і щоразу — жоден попередній крок не лишає автоверифікованих відхилень
        await Step("", "Відхилення без автоверифікації", () => _services.GetRequiredService<HoklLiveRepair>().FixAutoVerifiedDeviationsAsync());
    }

    /// <summary>
    /// Один раз застосовує профіль HOKL_TRANSITION до налаштувань лабораторії тенанта (з аудитом APPLY_PROFILE) і ставить маркер
    /// SettingsProfileMarker. Повторний виклик (рестарт, повторне засівання, скидання даних) нічого не змінює — значення, які адміністратор
    /// змінив пізніше, зберігаються. Повертає 1, якщо профіль застосовано, інакше 0.
    /// </summary>
    public async Task<int> EnsureTransitionProfileAsync()
    {
        if (await MarkedAsync(SettingsProfileMarker)) return 0;
        await _services.GetRequiredService<SettingsService>().ApplyProfileAsync(ClinicProfiles.HoklTransition);
        await MarkAsync(SettingsProfileMarker, "Профіль налаштувань ХОКЛ — перехідний період (нарада 04.12.2026)");
        _log.LogInformation("ХОКЛ: застосовано профіль налаштувань {Profile}", ClinicProfiles.HoklTransition);
        return 1;
    }

    /// <summary>Агрегати сирої історії — з оперативних даних; старші періоди до KpiYears років — модель із сезонністю (HoklKpiHistory).</summary>
    private async Task<int> SeedKpiHistoryAsync()
    {
        var zone = LabClock.Zone(null);
        var firstRaw = await _db.Orders.AsNoTracking().Where(o => o.LabDepartment == null).Select(o => (DateTime?)o.OrderDatetime).MinAsync();
        var today = DateTime.UtcNow.ToLab(zone).Date;
        var rows = 0;
        if (firstRaw.HasValue) rows += await new KpiDailyService(_db).RebuildAsync(firstRaw.Value.ToLab(zone).Date, today);
        rows += await new HoklKpiHistory(_db, KpiYears, OrdersPerDay, RandomSeed, DateTime.UtcNow).RunAsync();
        return rows;
    }

    private async Task EnsureStaffAsync()
    {
        var missing = new List<HoklStaff>();
        foreach (var s in HoklData.Staff)
            if (!await _db.Employees.AnyAsync(e => e.Id == EmployeeId(s.Key))) missing.Add(s);
        if (missing.Count == 0) return;
        var divisions = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Code, d => d.Id);
        foreach (var s in missing) await AddEmployeeAsync(s, divisions[s.Division]);
        await _db.SaveChangesAsync();
        foreach (var s in missing) await RightsSeedHelper.SetLabSecurityProfilesAsync(_db, EmployeeId(s.Key), new[] { s.Role });
        await _db.SaveChangesAsync();
    }

    private async Task ActAsAdminAsync()
    {
        var admin = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == EmployeeId("admin"));
        if (admin == null) return;
        _current.Set(admin, admin.Id, "seed");
        _db.CurrentUserId = admin.Id;
    }

    // ------------------------------------------------------------------ структура

    private async Task SeedOrganizationAsync()
    {
        var tenantId = _db.CurrentTenantId;
        var tenant = await _db.Tenants.FirstAsync(t => t.Id == tenantId);
        tenant.Name = HoklData.TenantName;
        var settings = await _db.Settings.FirstOrDefaultAsync();
        if (settings != null)
        {
            settings.Name = HoklData.LabName; settings.Edrpou = HoklData.Edrpou; settings.Address = HoklData.Address;
            settings.ReagentWriteOff = true;
        }
        var req = await _db.Requisites.FirstOrDefaultAsync();
        if (req == null) _db.Requisites.Add(req = new TnRequisites { TenantId = tenantId });
        req.LegalName = HoklData.LegalName; req.Edrpou = HoklData.Edrpou; req.Address = HoklData.Address;

        // Організація і відділення в структурах evomis
        if (!await _db.MisOrganizations.AnyAsync(o => o.Id == tenantId))
            _db.MisOrganizations.Add(new OrgOrganization { Id = tenantId, Caption = HoklData.TenantName, FullName = HoklData.LegalName, Code = HoklData.Edrpou, Category = "hospital" });
        await _db.SaveChangesAsync();

        var clinicalType = await _db.EnumRecordIdAsync("DepartmentType", OrgDictionaryService.DepartmentTypeCodeFor(DivisionTypes.Clinical));
        var labType = await _db.EnumRecordIdAsync("DepartmentType", OrgDictionaryService.DepartmentTypeCodeFor(DivisionTypes.Laboratory));
        var existing = (await _db.Divisions.Select(d => d.Code).ToListAsync()).ToHashSet();
        foreach (var (code, name) in HoklData.LabDivisions)
            AddDivision(code, name, DivisionTypes.Laboratory, labType, existing);
        foreach (var d in HoklData.Departments)
            AddDivision(d.Code, d.Name, d.Inpatient ? DivisionTypes.Clinical : DivisionTypes.CollectionPoint, clinicalType, existing);
        var emd = HoklData.Departments.First(d => d.Code == "EMD");
        AddDivision(MassCasualtyService.EmergencyDivisionCode, emd.Name, DivisionTypes.Clinical, clinicalType, existing);
        await _db.SaveChangesAsync();

        // Персонал (вигадані імена)
        var divisions = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Code, d => d.Id);
        foreach (var s in HoklData.Staff) await AddEmployeeAsync(s, divisions[s.Division]);
        await _db.SaveChangesAsync();
        foreach (var s in HoklData.Staff) await RightsSeedHelper.SetLabSecurityProfilesAsync(_db, EmployeeId(s.Key), new[] { s.Role });
        await _db.SaveChangesAsync();
        await ActAsAdminAsync();

        await SeedAnalyzersAsync(divisions);
        await SeedDistrictsAsync();
        await SeedStockAsync();
        await SeedMicroTestAsync();
        await _mass.EnsurePanelAsync();
        if (!await _db.CriticalValues.AnyAsync()) await _critical.ImportDefaultsAsync();
        await _db.SaveChangesAsync();
    }

    private void AddDivision(string code, string name, string type, string departmentTypeId, HashSet<string> existing)
    {
        if (!existing.Add(code)) return;
        var id = DeterministicGuid.For("hokl:division:" + code);
        _db.Divisions.Add(new TnDivision { Id = id, Code = code, Name = name, Type = type, DepartmentTypeId = departmentTypeId, Address = HoklData.Address });
        _db.MisDepartments.Add(new OrgDepartment { Id = id, Caption = name, FullName = name, Code = code, OrganizationId = _db.CurrentTenantId, DepartmentTypeId = departmentTypeId, Location = HoklData.Address });
    }

    private async Task AddEmployeeAsync(HoklStaff s, string divisionId)
    {
        var id = EmployeeId(s.Key);
        if (await _db.Employees.AnyAsync(e => e.Id == id)) return;
        var person = new CmnPerson { Id = DeterministicGuid.For("hokl:person:" + s.Key), LastName = s.LastName, Name = s.FirstName, MiddleName = s.MiddleName, NoIpn = true };
        person.Caption = CmnPerson.BuildCaption(person.LastName, person.Name, person.MiddleName);
        _db.Persons.Add(person);
        _db.Employees.Add(new OrgEmployee
        {
            Id = id, Person = person, PersonId = person.Id, Caption = person.Caption, TenantId = _db.CurrentTenantId, DepartmentId = divisionId,
            Membership = new IdMembership { Id = id, TenantId = _db.CurrentTenantId, UserId = person.Id, RoleIds = await RightsSeedHelper.RoleIdsAsync(_db, new[] { s.Role }) },
            PositionTypeIds = new List<string> { await _db.EnumRecordIdAsync("OrgPositionType", OrgDictionaryService.PositionTypeCodeFor(s.Role)) },
            WorkingStartDate = new DateTime(2018, 9, 1, 0, 0, 0, DateTimeKind.Utc),
            LabSettings = new LabEmployeeSettings { EmployeeId = id, TenantId = _db.CurrentTenantId, LabRoles = new List<string> { s.Role }, PositionName = s.Position, IsActive = true }
        });
    }

    private async Task SeedAnalyzersAsync(Dictionary<string, string> divisions)
    {
        var types = await _db.AnalyzerTypes.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id, StringComparer.OrdinalIgnoreCase);
        var fallback = types.Values.First();
        var connector = await _db.Connectors.FirstOrDefaultAsync(c => c.Name == ConnectorName);
        if (connector == null)
        {
            connector = new LabConnectorInstallation { Name = ConnectorName, InstallKey = Guid.NewGuid().ToString("N"), Status = "PENDING", HostName = "urg-lab-pc" };
            _db.Connectors.Add(connector);
        }
        var codes = (await _db.Analyzers.Select(a => a.Code).ToListAsync()).ToHashSet();
        foreach (var a in HoklData.Analyzers)
        {
            if (!codes.Add(a.Code)) continue;
            var an = new LabAnalyzer
            {
                Id = DeterministicGuid.For("hokl:analyzer:" + a.Code), Code = a.Code, Name = a.Name, AnalyzerTypeId = types.GetValueOrDefault(a.TypeCode, fallback),
                DepartmentId = divisions[a.Division], Location = a.Location, AvgTatMinutes = a.AvgTatMinutes, Kind = a.Kind, ConnectionMode = "TCP", IsActive = true,
                ConnectorId = a.Code.StartsWith("OKL-ABL800") ? connector.Id : null
            };
            FillChannelMap(an);
            _db.Analyzers.Add(an);
        }
        await _db.SaveChangesAsync();
    }

    private static void FillChannelMap(LabAnalyzer an)
    {
        foreach (var (channel, test) in HoklData.ChannelMapFor(an.Code))
            an.ParameterMap.Add(new LabAnalyzerParameterMap { AnalyzerId = an.Id, AnalyzerCode = channel, TestCode = test, Factor = 1, IsEnabled = true });
    }

    /// <summary>Бази, засіяні до появи карт каналів КДЛ: дозаповнити порожні карти (заповнені вручну не чіпаються).</summary>
    private async Task EnsureChannelMapsAsync()
    {
        var codes = HoklData.Analyzers.Select(a => a.Code).Where(c => HoklData.ChannelMapFor(c).Length > 0).ToList();
        var empty = await _db.Analyzers.Include(a => a.ParameterMap).Where(a => codes.Contains(a.Code) && !a.ParameterMap.Any()).ToListAsync();
        if (empty.Count == 0) return;
        await ActAsAdminAsync();
        foreach (var an in empty) FillChannelMap(an);
        await _db.SaveChangesAsync();
    }

    private async Task SeedDistrictsAsync()
    {
        var list = await _db.PriceLists.FirstOrDefaultAsync(l => l.Code == DistrictPriceList);
        if (list == null)
        {
            list = new LabPriceList { Code = DistrictPriceList, Name = "Договірний прайс для районних лікарень", ValidFrom = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), IsActive = true };
            var profiles = await _db.Profiles.AsNoTracking().ToDictionaryAsync(p => p.Code, p => p.Id);
            var tests = await _db.Tests.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id);
            foreach (var p in HoklData.Panels)
            {
                if (p.ProfileCode != null && profiles.TryGetValue(p.ProfileCode, out var pid)) list.Items.Add(new LabPriceListItem { PriceListId = list.Id, ProfileId = pid, Price = p.Price });
                else if (p.Tests.Length == 1 && tests.TryGetValue(p.Tests[0], out var tid)) list.Items.Add(new LabPriceListItem { PriceListId = list.Id, TestId = tid, Price = p.Price });
            }
            _db.PriceLists.Add(list);
            await _db.SaveChangesAsync();
        }
        var codes = (await _db.Payers.Select(p => p.Code).ToListAsync()).ToHashSet();
        foreach (var d in HoklData.Districts)
        {
            if (!codes.Add(d.Code)) continue;
            _db.Payers.Add(new LabPayer
            {
                Id = DeterministicGuid.For("hokl:payer:" + d.Code), Code = d.Code, Name = d.Organization, Kind = PayerKinds.Clinic, OrganizationName = d.Organization + " (" + d.Name + ")",
                ContractNumber = d.Contract, ContractDate = new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc), ContractValidTo = new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc),
                PriceListId = list.Id, CoveragePct = 100, IsActive = true
            });
        }
        await _db.SaveChangesAsync();
    }

    private async Task SeedStockAsync()
    {
        var analyzers = await _db.Analyzers.AsNoTracking().ToDictionaryAsync(a => a.Code, a => a.Id);
        var items = (await _db.StockItems.Select(i => i.Code).ToListAsync()).ToHashSet();
        var now = DateTime.UtcNow;
        var k = 0;
        foreach (var r in HoklData.Reagents)
        {
            if (!items.Add(r.Code)) continue;
            k++;
            var packPrice = Math.Round(r.Amount / r.Packs, 2);
            var item = new LabStockItem { Code = r.Code, Name = r.Name, Category = StockCategories.Reagent, Unit = "уп.", PackSize = 1, Supplier = r.Supplier, CatalogNumber = r.Tender, PackPrice = packPrice, IsActive = true };
            _db.StockItems.Add(item);
            var lot = $"{r.Code[6..]}-{2600 + k}";
            _db.StockMovements.Add(new LabStockMovement
            {
                ItemId = item.Id, Kind = StockMovementKinds.Receipt, Qty = r.Packs, LotNumber = lot, ExpiryDate = now.Date.AddMonths(10 + k % 6), UnitValue = packPrice,
                DocumentNumber = r.Tender, Reason = "Поставка за договором закупівлі", At = now.Date.AddDays(-80 + k * 3)
            });
            _db.StockMovements.Add(new LabStockMovement
            {
                ItemId = item.Id, Kind = StockMovementKinds.WriteOff, Qty = -Math.Max(1, r.Packs / 3), LotNumber = lot, UnitValue = packPrice, Reason = "TEST", At = now.Date.AddDays(-5)
            });
            if (!analyzers.TryGetValue(r.Analyzer, out var analyzerId)) continue;
            var total = r.Packs * r.TestsPerPack;
            _db.ReagentLots.Add(new LabReagentLot
            {
                AnalyzerId = analyzerId, TestCode = r.TestCode, ReagentName = r.Name, LotNumber = lot, Manufacturer = r.Supplier, TestsInitial = total,
                TestsRemaining = (int)(total * (0.25 + 0.1 * (k % 5))), MinimumTests = Math.Max(20, total / 10), ExpiryDate = now.Date.AddMonths(10 + k % 6),
                OpenedAt = now.Date.AddDays(-30 - k), OnboardStabilityDays = 60, IsActive = true
            });
        }
        await _db.SaveChangesAsync();
    }

    public const string CultureTestCode = "CULTURE_AST";

    private async Task SeedMicroTestAsync()
    {
        if (await _db.Tests.AnyAsync(t => t.Code == CultureTestCode)) return;
        var section = await _db.Sections.AsNoTracking().Where(s => s.Code == "MICRO").Select(s => s.Id).FirstOrDefaultAsync();
        var tube = await _db.TubeTypes.AsNoTracking().Where(t => t.Code == "SWAB").Select(t => (int?)t.Id).FirstOrDefaultAsync();
        var bio = await _db.BiomaterialTypes.AsNoTracking().Where(b => b.Code == "BM_12").Select(b => (int?)b.Id).FirstOrDefaultAsync()
                  ?? await _db.BiomaterialTypes.AsNoTracking().Select(b => b.Id).FirstAsync();
        _db.Tests.Add(new LabTestDefinition
        {
            Code = CultureTestCode, Name = "Бактеріологічний посів з визначенням чутливості до антибіотиків", ShortName = "Посів", ResultType = "TEXT", Category = "MICROBIOLOGY",
            Unit = "", DecimalPlaces = 0, LabSectionId = section, TubeTypeId = tube, BiomaterialTypeId = bio, TurnaroundHours = 72, RequiresManualVerification = true, IsQcTracked = false, Price = 420, IsActive = true
        });
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ лічильники і скидання

    public async Task<Dictionary<string, int>> CountsAsync() => new()
    {
        ["departments"] = await _db.Divisions.CountAsync(),
        ["employees"] = await _db.Employees.CountAsync(),
        ["analyzers"] = await _db.Analyzers.CountAsync(),
        ["districts"] = await _db.Payers.CountAsync(p => p.Kind == PayerKinds.Clinic),
        ["reagentLots"] = await _db.ReagentLots.CountAsync(),
        ["patients"] = await _db.Patients.CountAsync(),
        ["orders"] = await _db.Orders.CountAsync(),
        ["citoOrders"] = await _db.Orders.CountAsync(o => o.IsUrgentCito),
        ["tests"] = await _db.OrderTests.CountAsync(),
        ["results"] = await _db.Results.CountAsync(),
        ["panicCalls"] = await _db.PanicCalls.CountAsync(),
        ["isolates"] = await _db.Isolates.CountAsync(),
        ["charges"] = await _db.OrderCharges.CountAsync()
    };


    /// <summary>
    /// Підготовка стенду до запису (безпечна, без скидання історії): прибирає тимчасові картки масового надходження й усе, що на них посилається,
    /// закриває застарілі замовлення, створює свіжі CITO та поточні замовлення, наповнює електронну чергу і журнал відділення за сьогодні.
    /// </summary>
    public async Task<object> PrepareAsync()
    {
        if (!IsHoklTenant) throw new ConflictException("Підготовка доступна лише для демо-організації ХОКЛ") { Code = "NOT_DEMO_TENANT" };
        await ActAsAdminAsync();
        var temp = await MassCasualtyService.TemporaryPatientIdsAsync(_db);
        var removed = await TenantPurge.DeleteRowsAsync(_db, "ord_patient", temp);
        _db.ChangeTracker.Clear();
        await ActAsAdminAsync();
        var queueDay = ElectronicQueueService.Day(DateTime.UtcNow, LabClock.Zone(null));
        var repair = _services.GetRequiredService<HoklLiveRepair>();
        var live = await repair.PrepareLiveAsync();
        // S1: давні критичні без дзвінка — лише в підготовці стенду (засівання під час старту лічильників не змінює)
        var panicCalls = await repair.CapUncalledCriticalAsync(DateTime.UtcNow);
        await ActAsAdminAsync();
        var stand = await _services.GetRequiredService<HoklScreensSeeder>().PrepareStandAsync(); // черга й журнал за сьогодні, каталог МІС, конфіденційне, кабінет, маржа, Гід (S1)
        await ActAsAdminAsync();
        var stand2 = await _services.GetRequiredService<HoklScreensSeeder>().PrepareStand2Async(backupCheck: true); // архів і акти утилізації, схожа картка, прилад без зв'язку, перевірка відновлення (S2)
        await ActAsAdminAsync();
        var doctors = await _services.GetRequiredService<HoklDutySeeder>().SeedAsync(); // лікарі відділень, ознака лікаря, e-mail і графік чергувань на поточні дні
        var hooks = MedLink.LIS.Api.Services.Fhir.IntegrationHttp.SandboxBase(_cfg) is { } sandbox ? await MedLink.LIS.Api.Services.Fhir.DemoIntegrationsSeeder.PointToSandboxAsync(_db, sandbox) : 0; // вебхуки демо-даних — у пісочницю МІС
        return new
        {
            doctorsAndShifts = doctors, integrationsToSandbox = hooks,
            massCardsRemoved = temp.Count, ordersRemoved = removed.GetValueOrDefault("lab_order"), live.Closed, live.GeneratedOrders, live.OpenCito, live.OpenOrders,
            queueTicketsToday = await _db.QueueTickets.CountAsync(t => t.QueueDay == queueDay), panicCallsAdded = panicCalls, stand, stand2
        };
    }
    /// <summary>Повертає дані ХОКЛ до вихідного стану: видаляє замовлення, пацієнтів і залежні записи тенанта, будує історію заново.</summary>
    public async Task<Dictionary<string, int>> ResetAsync()
    {
        if (!IsHoklTenant) throw new ConflictException("Скидання доступне лише для демо-організації ХОКЛ") { Code = "NOT_DEMO_TENANT" };
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var marker = SeedService.MarkerCode(HistoryMarker);
        // запит уже може йти в транзакції тенанта (RLS) — тоді точка збереження замість власної транзакції
        await using (var tx = await _db.BeginNestedAsync())
        {
            await TenantPurge.DeleteDependentsAsync(_db, new[] { "lab_order", "ord_patient" }, new[] { "lab_panic_call", "lab_patient_merge", "lab_invoice", "lab_report_handover_act", "lab_courier_checkpoint", "lab_sample_logistics", "lab_work_rack", "lab_plate_run", "lab_send_out", "lab_preauth" });
            await _db.SeedMarkers.Where(m => m.Code == marker).ExecuteDeleteAsync();
            var pathMarker = SeedService.MarkerCode(HoklPathologySeeder.Marker);
            await _db.SeedMarkers.Where(m => m.Code == pathMarker).ExecuteDeleteAsync();
            var docMarker = SeedService.MarkerCode(HoklDocumentsSeeder.Marker);
            await _db.SeedMarkers.Where(m => m.Code == docMarker).ExecuteDeleteAsync();
            await _db.SeedMarkers.Where(m => m.Code == SeedService.MarkerCode(HoklLiveRepair.Marker)).ExecuteDeleteAsync();
            await _db.SeedMarkers.Where(m => m.Code == SeedService.MarkerCode(HoklLiveRepair.TatMarker)).ExecuteDeleteAsync();
            await HoklScreensSeeder.ClearMarkersAsync(_db);
            await tx.CommitAsync();
        }
        _db.ChangeTracker.Clear();
        await _db.ReagentLots.ExecuteUpdateAsync(s => s.SetProperty(l => l.TestsRemaining, l => l.TestsInitial / 2));
        await SeedAsync();
        _log.LogInformation("ХОКЛ: дані скинуто до вихідного стану за {Ms} мс", sw.ElapsedMilliseconds);
        return await CountsAsync();
    }
}
