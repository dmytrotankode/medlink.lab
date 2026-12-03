// =============================================================================
// S1: дані стенду ХОКЛ, без яких сцени роликів показували порожні або хибні екрани. Усе застосовується через «Підготовку стенду»
// (POST /stand-console/prepare) на вже наповненій базі, без скидання: каталог МІС (словник послуг, вимкнений нічною синхронізацією
// з порожнім джерелом), розсилка звітів за розкладом, конфіденційне дослідження в робочому списку, другий пацієнт кабінету з тим самим
// e-mail (вибір картки), зовнішні дослідження у звіті маржі за поточний місяць і назва набору інструкцій Гіда.
// Блоки без маркера перевіряють стан і нічого не роблять, якщо дані вже є (ідемпотентно, за секунди). Усі назви й особи вигадані.
// =============================================================================
using MedLink.Guide;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;
using RecordStates = MedLink.LIS.Api.Data.Entities.RecordStates;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public sealed partial class HoklScreensSeeder
{
    /// <summary>Конфіденційний показник демо-організації (ВІЛ): позначка конфіденційності в робочому списку.</summary>
    public const string ConfidentialTestCode = "HIV_AGAB";
    /// <summary>Примітка направлення з конфіденційним дослідженням (за нею підготовка знаходить своє направлення).</summary>
    public const string ConfidentialOrderNote = "Постконтактна профілактика: контакт медпрацівника з кров'ю пацієнта";
    /// <summary>E-mail для входу в кабінет пацієнта, які використовує сценарій ролика (prep-hokl-stand.mjs patient) і вихідні дані стенду.</summary>
    public static readonly string[] PortalContactsDefault = { "a.bondarenko@example.ua", "pacient.okl@lab-demo.test" };
    /// <summary>Скільки зовнішніх досліджень (send-out) має бути у звіті маржі за поточний місяць.</summary>
    public const int MarginSendOutTarget = 8;

    /// <summary>Детермінований ідентифікатор другої картки кабінету для e-mail входу.</summary>
    public static string FamilyCardId(string email) => Id("portal-family:" + email.Trim().ToLowerInvariant());

    /// <summary>Звіт «Підготовки стенду» (S1).</summary>
    public sealed record StandReport(int InterventionsReactivated, int ReportSchedules, string? ConfidentialOrder, int PortalFamilyCards, int SendOutTests, int GuideSetsRenamed, IReadOnlyList<string> Failures);

    /// <summary>
    /// Підготовка стенду до запису: добові блоки (черга, журнал) і блоки S1. Повністю (live = true) — з HoklDemoSeeder.PrepareAsync («Підготовка стенду»).
    /// Наприкінці RunAsync (засівання під час старту) — лише блоки, що не змінюють замовлень і пацієнтів (live = false): повторне засівання
    /// не змінює підсумкових лічильників організації; конфіденційне направлення, друга картка кабінету й зовнішні дослідження маржі — лише в підготовці.
    /// </summary>
    public async Task<StandReport> PrepareStandAsync(bool live = true)
    {
        await PrepareDayAsync();
        int reactivated = 0, family = 0, sendOuts = 0, guide = 0;
        string? confidential = null;
        await RepairAsync("Каталог МІС", async () => reactivated = await ReactivateMisCatalogAsync());
        await StepAsync("schedules", "Розсилка звітів за розкладом", SeedReportSchedulesAsync);
        if (live)
        {
            await RepairAsync("Конфіденційне дослідження", async () => { confidential = await EnsureConfidentialOrderAsync(); return confidential == null ? 0 : 1; });
            await RepairAsync("Кабінет пацієнта", async () => family = await EnsurePortalFamilyAsync());
            await RepairAsync("Зовнішні дослідження у звіті маржі", async () => sendOuts = await EnsureMarginSendOutsAsync());
        }
        await RepairAsync("Назва набору Гіда", async () => guide = await RenameGuideSetAsync());
        var schedules = await _db.ReportSchedules.AsNoTracking().CountAsync(s => s.RecordState != RecordStates.Deleted);
        return new StandReport(reactivated, schedules, confidential, family, sendOuts, guide, Failures.ToList());
    }

    /// <summary>Блок без маркера: точка збереження, помилка відкочує лише його.</summary>
    private async Task RepairAsync(string note, Func<Task<int>> action)
    {
        await using var tx = await _db.BeginNestedAsync();
        try
        {
            await ActAsAsync();
            var n = await action();
            await tx.CommitAsync();
            if (n > 0) _log.LogInformation("ХОКЛ S1: {Note} — {N}", note, n);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "ХОКЛ S1: блок «{Note}» не виконано", note); Failures.Add(note + ": " + ex.GetType().Name + ": " + ex.Message);
            await tx.RollbackAsync();
            _db.ChangeTracker.Clear();
        }
    }

    // ------------------------------------------------------------------ каталог МІС

    /// <summary>
    /// Послуги демо-словника (версія сідера або F3, жодного разу не підтверджені реальним джерелом), вимкнені синхронізацією з порожнім
    /// каталогом, вмикаються знову; готовність співставлень перераховується — GET /mis/catalog знову повертає послуги.
    /// </summary>
    private async Task<int> ReactivateMisCatalogAsync()
    {
        var stale = await _db.Interventions.Where(i => !i.IsActive && (i.SourceVersion == null || i.SourceVersion == MisCatalogSeeder.CatalogVersion)).ToListAsync();
        if (stale.Count == 0) return 0;
        var now = DateTime.UtcNow;
        foreach (var i in stale) { i.IsActive = true; i.SyncedOn = now; }
        await _db.SaveChangesAsync();
        await _services.GetRequiredService<MisCatalogService>().RecomputeReadinessAsync();
        _db.ChangeTracker.Clear();
        return stale.Count;
    }

    // ------------------------------------------------------------------ розсилка звітів

    private async Task<int> SeedReportSchedulesAsync()
    {
        var owner = await _db.Employees.AsNoTracking().AnyAsync(e => e.Id == Emp("head")) ? Emp("head") : Emp("admin");
        var now = DateTime.UtcNow;
        var specs = new (string Key, string Name, string Type, string Params, string Freq, string At, int? Dow, int? Dom, string Emails)[]
        {
            ("management", "Зведення для керівництва — щомісяця", "management", "{\"previousMonth\":true}", "MONTHLY", "07:00", null, 1, "i.savchuk@example.ua, holovnyi.likar@example.ua"),
            ("critical", "Критичні значення за тиждень", "critical-notify", "{\"periodDays\":7}", "WEEKLY", "08:00", 1, null, "i.savchuk@example.ua"),
            ("workload", "Навантаження секцій за добу", "workload", "{\"periodDays\":1}", "DAILY", "06:30", null, null, "i.savchuk@example.ua")
        };
        var added = 0;
        foreach (var s in specs)
        {
            var id = Id("schedule:" + s.Key);
            if (await _db.ReportSchedules.AnyAsync(x => x.Id == id || (x.Name == s.Name && x.RecordState != RecordStates.Deleted))) continue;
            var next = ReportScheduleService.NextRun(s.Freq, s.At, s.Dow, s.Dom, now);
            // останній запуск — попередній плановий момент (успішно надіслано)
            DateTime? last = next == null ? null : s.Freq switch { "DAILY" => next.Value.AddDays(-1), "WEEKLY" => next.Value.AddDays(-7), _ => next.Value.AddMonths(-1) };
            _db.ReportSchedules.Add(new LabReportSchedule
            {
                Id = id, Name = s.Name, ReportType = s.Type, ParamsJson = s.Params, Frequency = s.Freq, AtTime = s.At, DayOfWeek = s.Dow, DayOfMonth = s.Dom,
                Emails = s.Emails, Format = "xlsx", NextRunAt = next, LastRunAt = last, LastStatus = "SENT", OwnerId = owner
            });
            added++;
        }
        await _db.SaveChangesAsync();
        return added;
    }

    // ------------------------------------------------------------------ конфіденційне дослідження

    /// <summary>
    /// Показник «ВІЛ» з ознакою конфіденційності і відкрите CITO-направлення з ним (проба прийнята, результату немає) — найновіше серед CITO,
    /// тобто вгорі робочого списку. Старіше за 46 хв закривається звичайним проходом підготовки (результат «Не виявлено»), тоді створюється нове.
    /// </summary>
    private async Task<string?> EnsureConfidentialOrderAsync()
    {
        var test = await EnsureConfidentialTestAsync();
        if (test == null) return null;
        var since = DateTime.UtcNow.AddMinutes(-40);
        var open = await _db.Orders.AsNoTracking()
            .Where(o => o.IsUrgentCito && o.ReleasedAt == null && !OrderStatuses.Terminal.Contains(o.Status) && o.OrderDatetime >= since && o.Tests.Any(t => t.TestCode == ConfidentialTestCode))
            .OrderByDescending(o => o.OrderDatetime).Select(o => new { o.Id, o.OrderNumber, o.OrderDatetime }).FirstOrDefaultAsync();
        if (open != null)
        {
            var newer = await _db.Orders.AsNoTracking().AnyAsync(o => o.IsUrgentCito && o.ReleasedAt == null && !OrderStatuses.Terminal.Contains(o.Status) && o.OrderDatetime > open.OrderDatetime);
            if (!newer) return open.OrderNumber;
        }

        var cutoff = DateTime.UtcNow.AddYears(-25);
        var oldest = DateTime.UtcNow.AddYears(-55);
        var patient = await _db.Patients.AsNoTracking()
            .Where(p => p.RecordState != RecordStates.Deleted && p.Birthday != null && p.Birthday < cutoff && p.Birthday > oldest && p.LastName != null && p.Name != null && p.MiddleName != null
                        && !p.LastName.StartsWith("Невідом") && p.Email == null)
            .OrderBy(p => p.Id).Select(p => p.Id).FirstOrDefaultAsync();
        if (patient == null) return null;
        var orders = _services.GetRequiredService<OrderService>();
        var samples = _services.GetRequiredService<SampleService>();
        var order = await orders.CreateAsync(new CreateOrderRequest
        {
            PatientId = patient, DepartmentId = _div.GetValueOrDefault("SURG"), IsUrgentCito = true, ReferralType = ReferralTypes.Internal, ReferrerDoctorName = "Черговий хірург відділення загальної хірургії",
            ClinicalNotes = ConfidentialOrderNote, TestIds = { ConfidentialTestCode }
        });
        foreach (var s in order.Samples)
        {
            await samples.CollectAsync(s.Barcode, new CollectSampleRequest { Checklist = new CollectChecklist(), VolumeMl = 4.0 });
            await samples.ReceiveAsync(s.Barcode, new ReceiveSampleRequest());
        }
        _db.ChangeTracker.Clear();
        return order.OrderNumber;
    }

    private async Task<LabTestDefinition?> EnsureConfidentialTestAsync()
    {
        var test = await _db.Tests.FirstOrDefaultAsync(t => t.Code == ConfidentialTestCode);
        if (test != null)
        {
            if (!test.IsConfidential || !test.IsActive) { test.IsConfidential = true; test.IsActive = true; await _db.SaveChangesAsync(); }
            return test;
        }
        // зразок — ІФА-показник того ж відділу (пробірка, біоматеріал, секція)
        var like = await _db.Tests.AsNoTracking().FirstOrDefaultAsync(t => t.Code == "ELISA_HBSAG")
                   ?? await _db.Tests.AsNoTracking().Where(t => t.IsActive && t.TubeTypeId != null && t.LabSection != null && t.LabSection.Code == "IMMUNO").OrderBy(t => t.Code).FirstOrDefaultAsync();
        if (like == null) return null;
        test = new LabTestDefinition
        {
            Id = Id("test:" + ConfidentialTestCode), Code = ConfidentialTestCode, Name = "Антитіла до ВІЛ-1/2 та антиген p24 (ІФА)", ShortName = "ВІЛ Ag/Ab", ResultType = "TEXT",
            Category = like.Category, Unit = "", DecimalPlaces = 0, BiomaterialTypeId = like.BiomaterialTypeId, TubeTypeId = like.TubeTypeId, LabSectionId = like.LabSectionId,
            TurnaroundHours = 4, Price = like.Price, IsConfidential = true, ConfidentialExternalAllowed = false, RequiresManualVerification = true, IsQcTracked = false,
            DropdownOptions = new List<string> { "Не виявлено", "Виявлено", "Сумнівно, потрібне повторне дослідження" }
        };
        _db.Tests.Add(test);
        await _db.SaveChangesAsync();
        return test;
    }

    // ------------------------------------------------------------------ кабінет пацієнта

    /// <summary>
    /// Для e-mail входу в кабінет — друга картка (донька пацієнтки, той самий e-mail): після коду кабінет показує вибір картки
    /// (кнопки portalPatient-…), першою — основна пацієнтка (список упорядковано за ПІБ).
    /// </summary>
    private async Task<int> EnsurePortalFamilyAsync()
    {
        var configured = _services.GetRequiredService<IConfiguration>()["Lab:Hokl:PortalContact"];
        var contacts = (string.IsNullOrWhiteSpace(configured) ? PortalContactsDefault : PortalContactsDefault.Prepend(configured.Trim()))
            .Select(c => c.ToLowerInvariant()).Distinct().ToList();
        var holders = await _db.Patients.AsNoTracking().Where(p => p.RecordState != RecordStates.Deleted && p.Email != null && contacts.Contains(p.Email.ToLower())).ToListAsync();
        var made = 0;
        foreach (var group in holders.GroupBy(p => p.Email!.ToLowerInvariant()))
        {
            var familyId = FamilyCardId(group.Key);
            if (group.Any(p => p.Id == familyId)) continue;
            var primary = group.Where(p => p.Id != familyId).OrderBy(p => p.Caption).First();
            var existing = await _db.Patients.FirstOrDefaultAsync(p => p.Id == familyId);
            var last = DaughterLastName(primary.LastName ?? "Бондаренко", primary.Sex);
            var middle = primary.Sex == "male" && !string.IsNullOrWhiteSpace(primary.Name) ? PatronymicOf(primary.Name!) : "Олегівна";
            if (existing == null)
            {
                existing = new OrdPatient { Id = familyId };
                _db.Patients.Add(existing);
            }
            existing.LastName = last; existing.Name = "Ярина"; existing.MiddleName = middle; existing.Sex = "female";
            existing.Birthday = new DateTime(DateTime.UtcNow.Year - 11, 4, 17, 0, 0, 0, DateTimeKind.Utc);
            existing.Email = primary.Email; existing.RecordState = RecordStates.Active;
            existing.Caption = CmnPerson.BuildCaption(existing.LastName, existing.Name, existing.MiddleName);
            await _db.SaveChangesAsync();
            made++;
        }
        _db.ChangeTracker.Clear();
        return made;
    }

    private static string DaughterLastName(string last, string? sex)
    {
        if (sex != "male") return last;
        if (last.EndsWith("ський") || last.EndsWith("цький")) return last[..^2] + "а";
        if (last.EndsWith("ий")) return last[..^2] + "а";
        if (last.EndsWith("ов") || last.EndsWith("ев") || last.EndsWith("єв") || last.EndsWith("ін") || last.EndsWith("їн")) return last + "а";
        return last;
    }

    private static string PatronymicOf(string name) => name switch
    {
        "Ігор" => "Ігорівна", "Олег" => "Олегівна", "Андрій" => "Андріївна", "Сергій" => "Сергіївна", "Микола" => "Миколаївна", "Ілля" => "Іллівна",
        _ when name.EndsWith("й") => name[..^1] + "ївна",
        _ when name.EndsWith("о") || name.EndsWith("а") => name[..^1] + "івна",
        _ => name + "івна"
    };

    // ------------------------------------------------------------------ зовнішні дослідження у звіті маржі

    /// <summary>
    /// Звіт маржі (Фінанси → Звіти, типово з 1-го числа місяця) рахує собівартість лише тих зовнішніх досліджень, що входять у платні замовлення
    /// періоду. Реєстри F3 відправляли тести стаціонарних (безоплатних) замовлень, тож блок був порожній, а маржа — 100 %. Тут кілька виконаних
    /// показників платних замовлень поточного місяця (з прайсу референс-лабораторії) оформлюються як виконані зовні: виконавець, завершений реєстр
    /// відправки з датами в межах замовлення і результати від виконавця.
    /// </summary>
    private async Task<int> EnsureMarginSendOutsAsync()
    {
        var performer = await _db.Performers.AsNoTracking().FirstOrDefaultAsync(p => p.Code == "MEDREF");
        if (performer == null) return 0;
        var prices = await _db.PerformerTests.AsNoTracking().Where(p => p.PerformerId == performer.Id && p.IsActive && p.Cost != null).ToListAsync();
        if (prices.Count == 0) return 0;
        var priceOf = prices.GroupBy(p => p.TestId).ToDictionary(g => g.Key, g => g.First());
        var testIds = priceOf.Keys.ToList();
        var externalIds = await _db.Performers.AsNoTracking().Where(p => p.Kind == PerformerKinds.External).Select(p => p.Id).ToListAsync();
        var local = DateTime.UtcNow.ToLab(LabClock.Zone(null));
        var monthStart = new DateTime(local.Year, local.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        Task<int> InMargin(DateTime from) => _db.OrderTests.AsNoTracking().CountAsync(t => t.PerformerId != null && externalIds.Contains(t.PerformerId) && t.Status != OrderTestStatuses.Rejected
            && t.Order!.OrderDatetime >= from && t.Order.Status != OrderStatuses.Cancelled && t.Order.Status != OrderStatuses.Rejected && _db.OrderCharges.Any(c => c.OrderId == t.OrderId));
        var have = await InMargin(monthStart);
        if (have >= MarginSendOutTarget) return 0;

        async Task<List<LabOrderTest>> Candidates(DateTime from) => (await _db.OrderTests.AsNoTracking().Include(t => t.Result).Include(t => t.Sample).Include(t => t.Order)
                .Where(t => t.PerformerId == null && testIds.Contains(t.TestId) && t.Result != null && t.SampleId != null
                            && (t.Status == OrderTestStatuses.Verified || t.Status == OrderTestStatuses.AutoVerified)
                            && t.Order!.Status == OrderStatuses.Released && t.Order.OrderDatetime >= from && !t.Order.IsUrgentCito && t.Order.PathologyKind == null && t.Order.LabDepartment == null
                            && !t.Order.IsAnonymous && _db.OrderCharges.Any(c => c.OrderId == t.OrderId))
                .OrderByDescending(t => t.Order!.OrderDatetime).Take(400).ToListAsync())
            .Where(t => t.Sample?.ReceivedAt != null).GroupBy(t => t.OrderId).Select(g => g.First()).ToList();
        var need = MarginSendOutTarget - have;
        var picked = (await Candidates(monthStart)).Take(need).ToList();
        // на початку місяця платних замовлень ще мало — добираємо з останнього тижня
        if (picked.Count < need)
            picked.AddRange((await Candidates(DateTime.UtcNow.AddDays(-7))).Where(t => picked.All(p => p.OrderId != t.OrderId)).Take(need - picked.Count));
        if (picked.Count == 0) return 0;

        const string courier = "Кур'єр лабораторії «Медреф»";
        var zone = LabClock.Zone(null);
        var n = 0;
        foreach (var day in picked.GroupBy(t => t.Order!.OrderDatetime.ToLab(zone).Date).OrderBy(g => g.Key))
        {
            var items = day.ToList();
            var dispatched = items.Min(t => t.Sample!.ReceivedAt!.Value).AddMinutes(15);
            var resultsAt = items.Select(t => t.Result!.EnteredAt).ToList();
            var accepted = dispatched.AddMinutes(Math.Clamp((resultsAt.Min() - dispatched).TotalMinutes / 2, 5, 60));
            var counter = await _numerators.NextCounterAsync(SendOutService.SendOutNumerator + ":" + dispatched.ToString("yyMM"));
            var number = $"SO-{dispatched:yyMM}-{counter:0000}";
            var so = new LabSendOut
            {
                Number = number, PerformerId = performer.Id, Status = SendOutStatuses.Completed, CourierName = courier, TemperatureDispatch = 5.2,
                ExternalBatchNumber = "МР-" + day.Key.ToString("yyMMdd") + "-П", DispatchedAt = dispatched, DispatchedById = Emp("tech2"), AcceptedAt = accepted,
                CompletedAt = resultsAt.Max(), Notes = "Платні дослідження клінік-замовників, виконані референс-лабораторією"
            };
            foreach (var t in items)
            {
                var price = priceOf[t.TestId];
                so.Items.Add(new LabSendOutItem
                {
                    SendOutId = so.Id, OrderTestId = t.Id, SampleId = t.SampleId, ExternalCode = price.ExternalCode, ExternalOrderNumber = "МР-" + t.Order!.OrderNumber,
                    Status = SendOutItemStatuses.Resulted, DueAt = dispatched.AddHours(price.TatHours ?? 48), ResultReceivedAt = t.Result!.EnteredAt
                });
            }
            _db.SendOuts.Add(so);
            var ids = items.Select(t => t.Id).ToList();
            await _db.OrderTests.Where(t => ids.Contains(t.Id)).ExecuteUpdateAsync(s => s.SetProperty(t => t.PerformerId, performer.Id));
            await _db.SaveChangesAsync();
            n += items.Count;
        }
        _db.ChangeTracker.Clear();
        return n;
    }

    // ------------------------------------------------------------------ Гід

    /// <summary>Набір інструкцій «Огляд лабораторії» у ХОКЛ має назву своєї лабораторії (імпорт набору приносить назву з демо ХОЦО).</summary>
    private async Task<int> RenameGuideSetAsync()
    {
        var guide = _services.GetService<GuideService>();
        var tenant = _db.CurrentTenantId;
        if (guide == null || string.IsNullOrEmpty(tenant)) return 0;
        var user = new GuideUser { TenantId = tenant, EmployeeId = Emp("admin") };
        List<SetDto> sets;
        try { sets = await guide.ListSetsAsync("lab", user); }
        catch (GuideException) { return 0; } // застосунок «lab» у Гіді ще не імпортовано
        var renamed = 0;
        foreach (var s in sets.Where(s => s.TenantId == tenant && s.Caption.Contains("ХОЦО")))
        {
            s.Caption = s.Caption.Replace("ХОЦО", "ХОКЛ");
            await guide.UpdateSetAsync(s.Id!, s, user);
            renamed++;
        }
        return renamed;
    }
}
