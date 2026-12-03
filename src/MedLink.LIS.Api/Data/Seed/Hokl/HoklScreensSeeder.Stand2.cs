// =============================================================================
// S2: дані стенду ХОКЛ для сцен, що після S1 лишались порожніми: архів зразків і акти утилізації (зберігання), схожі картки пацієнта
// (підказка «Можливі дублікати»), газоаналізатор ВАІТ без зв'язку з чергою (кнопка «Переназначити чергу») і перевірена відновленням
// резервна копія (обслуговування БД). Застосовується «Підготовкою стенду» (POST /stand-console/prepare) і наприкінці наповнення ХОКЛ,
// без скидання й ідемпотентно: блок нічого не робить, якщо потрібний стан уже є, і лише доповнює те, що «постаріло» з часом.
// Резервна копія створюється й перевіряється справжньою службою обслуговування БД у фоні (на стенді це хвилина), щоб не тримати запит.
// Усі особи вигадані.
// =============================================================================
using System.Text.Json;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Platform;
using Microsoft.EntityFrameworkCore;
using RecordStates = MedLink.LIS.Api.Data.Entities.RecordStates;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public sealed partial class HoklScreensSeeder
{
    /// <summary>Прізвище, яке сценарій набирає в реєстрі пацієнтів; перша картка цього прізвища отримує схожу картку.</summary>
    public const string DuplicateLastName = "Сидоренко";
    /// <summary>Детермінований ідентифікатор схожої картки (повторна реєстрація того самого пацієнта).</summary>
    public static readonly string DuplicateTwinId = Id("patient-twin");
    /// <summary>Газоаналізатор, що «втратив зв'язок» (черга переназначається на ургентний).</summary>
    public const string OfflineAnalyzerCode = "OKL-ABL800-ICU";
    /// <summary>Скільки хвилин прилад без зв'язку на момент підготовки.</summary>
    public const int OfflineMinutes = 95;
    /// <summary>Холодильник архіву сироваток і кріобокс морозильної камери.</summary>
    public static readonly string FridgeRackId = Id("rack:fridge"), FreezerRackId = Id("rack:freezer");
    public const string FridgeRackCode = "ХК-01", FreezerRackCode = "МК-01";
    /// <summary>Примітка резервної копії, яку створює перевірка відновлення стенду (за нею знаходяться попередні копії перевірки).</summary>
    public const string BackupCheckNote = "Щотижнева перевірка відновлення";
    /// <summary>Скільки діб перевірена копія вважається свіжою.</summary>
    public const int BackupCheckDays = 7;

    private const int FridgeCurrentTarget = 36, FreezerTarget = 30, DueKept = 6;
    private static readonly string[] StoredBiomaterials = { "BM_04", "BM_05" }; // сироватка, плазма

    /// <summary>Фонова перевірка відновлення (остання запущена), щоб тест або наступна підготовка могли дочекатися.</summary>
    public static Task? BackupCheckTask { get; private set; }
    private static readonly object BackupGate = new();

    /// <summary>Звіт «Підготовки стенду» (S2).</summary>
    public sealed record Stand2Report(string BackupCheck, int StoredCells, int DisposalDue, IReadOnlyList<string> DisposalActs, string? DuplicatePatient, string? OfflineAnalyzer, int OfflineQueue, IReadOnlyList<string> Failures);

    /// <summary>Блоки S2. backupCheck — запустити фонову копію з перевіркою відновлення, якщо свіжої перевіреної копії немає (лише «Підготовка стенду»).</summary>
    public async Task<Stand2Report> PrepareStand2Async(bool backupCheck)
    {
        _div = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Code, d => d.Id);
        string? twin = null, offline = null;
        int queue = 0;
        var acts = new List<string>();
        await RepairAsync("Архів зразків і акти утилізації", async () => { acts = await EnsureStorageAsync(); return acts.Count; });
        await RepairAsync("Схожа картка пацієнта", async () => { twin = await EnsureDuplicatePatientAsync(); return twin == null ? 0 : 1; });
        await RepairAsync("Прилад без зв'язку", async () => { (offline, queue) = await EnsureOfflineAnalyzerAsync(); return queue; });
        var backup = "OFF";
        if (backupCheck && _services.GetRequiredService<IConfiguration>().GetValue("Lab:Hokl:BackupCheck", true))
            await RepairAsync("Перевірка відновлення", async () => { backup = await StartBackupCheckAsync(); return 0; });
        var now = DateTime.UtcNow;
        var stored = await _db.Cells.AsNoTracking().CountAsync(c => (c.RackId == FridgeRackId || c.RackId == FreezerRackId) && !c.IsDisposed && c.SampleId != null);
        var due = await _db.Cells.AsNoTracking().CountAsync(c => c.RackId == FridgeRackId && !c.IsDisposed && c.SampleId != null && c.ExpiryAt < now);
        return new Stand2Report(backup, stored, due, acts, twin, offline, queue, Failures.ToList());
    }

    // ------------------------------------------------------------------ архів зразків і акти утилізації

    private sealed record Placed(LabArchiveCell Cell, LabOrderSample Sample, string RackCode, string? SectionName, int RetentionDays, string? Temperature);

    /// <summary>
    /// Два місця зберігання: кріобокс морозильної камери (аліквоти сироваток для повторних досліджень, строк 90 діб) і штатив холодильника
    /// архіву (сироватки й плазма за політикою зберігання, 7 діб). При першому наповненні — історія: підписаний комісією акт утилізації тижневої
    /// давнини і сьогоднішній акт, що чекає підписів; кілька прострочених пробірок лишаються в списку «до утилізації». Далі підготовка
    /// доповнює штатив свіжими пробірками й складає підписаний акт на те, що прострочене понад добу (як щоденна робота лабораторії).
    /// </summary>
    private async Task<List<string>> EnsureStorageAsync()
    {
        var bio = await _db.BiomaterialTypes.AsNoTracking().Where(b => StoredBiomaterials.Contains(b.Code)).Select(b => b.Id).ToListAsync();
        if (bio.Count == 0) return new();
        await EnsureRackAsync(FreezerRackId, FreezerRackCode, "Кріобокс 1 — аліквоти сироваток", "Морозильна камера Pozis ММШ-220, каб. 114", "полиця 2", -20);
        await EnsureRackAsync(FridgeRackId, FridgeRackCode, "Штатив архіву сироваток і плазми", "Холодильник фармацевтичний Liebherr, каб. 112", "полиця 1", 4);
        var retention = _services.GetRequiredService<RetentionService>();
        var sections = await _db.Sections.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name);
        var now = DateTime.UtcNow;
        var acts = new List<string>();
        var first = !await _db.DisposalActs.AsNoTracking().AnyAsync();

        async Task<Placed?> Place(string rackId, string rackCode, int row, int col, LabOrderSample s, DateTime storedAt, int? manualDays, string storedBy)
        {
            var cell = await _db.Cells.FirstOrDefaultAsync(c => c.RackId == rackId && c.RowNum == row && c.ColNum == col);
            if (cell != null && cell.SampleId != null && !cell.IsDisposed) return null;
            if (cell == null) { cell = new LabArchiveCell { RackId = rackId, RowNum = row, ColNum = col }; _db.Cells.Add(cell); }
            var policy = await retention.ResolveAsync(s.LabSectionId, s.BiomaterialTypeId);
            var days = manualDays ?? policy?.RetentionDays ?? RetentionService.DefaultRetentionDays;
            cell.SampleId = s.Id; cell.Barcode = s.Barcode; cell.StoredAt = storedAt; cell.StoredById = Emp(storedBy); cell.ExpiryAt = storedAt.AddDays(days);
            cell.IsDisposed = false; cell.DisposedAt = null; cell.DisposalReason = null;
            var tracked = await _db.Samples.FirstAsync(x => x.Id == s.Id);
            tracked.Status = SampleStatuses.Stored;
            return new Placed(cell, s, rackCode, s.LabSectionId != null ? sections.GetValueOrDefault(s.LabSectionId) : null, days, manualDays != null ? "−20 °C" : policy?.StorageTemperature);
        }

        // вільні комірки штатива за рядками (зайнята — пробірка не списана)
        async Task<List<(int Row, int Col)>> Free(string rackId, int rows, int cols)
        {
            var taken = (await _db.Cells.AsNoTracking().Where(c => c.RackId == rackId && c.SampleId != null && !c.IsDisposed).Select(c => new { c.RowNum, c.ColNum }).ToListAsync())
                .Select(c => (c.RowNum, c.ColNum)).ToHashSet();
            var list = new List<(int, int)>();
            for (var r = 1; r <= rows; r++) for (var c = 1; c <= cols; c++) if (!taken.Contains((r, c))) list.Add((r, c));
            return list;
        }

        // кріобокс: аліквоти сироваток останнього місяця, строк 90 діб
        var inFreezer = await _db.Cells.AsNoTracking().CountAsync(c => c.RackId == FreezerRackId && c.SampleId != null && !c.IsDisposed);
        if (inFreezer < FreezerTarget)
        {
            var picked = await PickSamplesAsync(bio, now.AddDays(-30), now.AddDays(-1), FreezerTarget - inFreezer);
            var free = await Free(FreezerRackId, 8, 12);
            for (var i = 0; i < picked.Count && i < free.Count; i++)
                await Place(FreezerRackId, FreezerRackCode, free[i].Row, free[i].Col, picked[i], picked[i].ReceivedAt!.Value.AddHours(5), 90, "tech2");
            await _db.SaveChangesAsync();
        }

        if (first)
        {
            // історія: дві хвилі списання — тиждень тому (підписано) і сьогодні (чекає підписів), та кілька прострочених у списку «до утилізації»
            var old = await PickSamplesAsync(bio, now.AddDays(-16), now.AddDays(-14), 18);
            var recent = await PickSamplesAsync(bio, now.AddDays(-11), now.AddDays(-9.5), 10);
            var due = await PickSamplesAsync(bio, now.AddDays(-9.5), now.AddDays(-8), DueKept);
            var placedOld = new List<Placed>();
            var free = await Free(FridgeRackId, 8, 12);
            free.Reverse(); // історичні — у нижніх рядах штатива
            var k = 0;
            foreach (var s in old) if (k < free.Count && await Place(FridgeRackId, FridgeRackCode, free[k].Row, free[k++].Col, s, s.ReceivedAt!.Value.AddHours(3), null, "tech2") is { } p) placedOld.Add(p);
            await _db.SaveChangesAsync();
            var actOld = LocalToUtc(now.ToLab(LabClock.Zone(null)).Date.AddDays(-6).AddHours(9).AddMinutes(40));
            if (placedOld.Count > 0) acts.Add(await ComposeActAsync(placedOld.Where(p => p.Cell.ExpiryAt < actOld).ToList(), actOld, signed: true));
            var placedRecent = new List<Placed>();
            foreach (var s in recent) if (k < free.Count && await Place(FridgeRackId, FridgeRackCode, free[k].Row, free[k++].Col, s, s.ReceivedAt!.Value.AddHours(3), null, "tech2") is { } p) placedRecent.Add(p);
            foreach (var s in due) if (k < free.Count) await Place(FridgeRackId, FridgeRackCode, free[k].Row, free[k++].Col, s, s.ReceivedAt!.Value.AddHours(3), null, "tech2");
            await _db.SaveChangesAsync();
            var actToday = now.AddMinutes(-50);
            if (placedRecent.Count > 0) acts.Add(await ComposeActAsync(placedRecent.Where(p => p.Cell.ExpiryAt < actToday).ToList(), actToday, signed: false));
        }
        else
        {
            // щоденне списання: прострочене понад добу (крім DueKept найсвіжіших) — підписаний акт
            var stale = await _db.Cells.Include(c => c.Sample).Where(c => c.RackId == FridgeRackId && c.SampleId != null && !c.IsDisposed && c.ExpiryAt < now.AddDays(-1))
                .OrderBy(c => c.ExpiryAt).ToListAsync();
            var dueNow = await _db.Cells.AsNoTracking().CountAsync(c => c.RackId == FridgeRackId && c.SampleId != null && !c.IsDisposed && c.ExpiryAt < now);
            var dispose = stale.Take(Math.Max(0, dueNow - DueKept)).ToList();
            if (dispose.Count > 0)
            {
                var list = new List<Placed>();
                foreach (var c in dispose)
                {
                    var policy = await retention.ResolveAsync(c.Sample!.LabSectionId, c.Sample.BiomaterialTypeId);
                    list.Add(new Placed(c, c.Sample, FridgeRackCode, c.Sample.LabSectionId != null ? sections.GetValueOrDefault(c.Sample.LabSectionId) : null,
                        policy?.RetentionDays ?? RetentionService.DefaultRetentionDays, policy?.StorageTemperature));
                }
                acts.Add(await ComposeActAsync(list, now.AddMinutes(-40), signed: true));
            }
        }

        // поточні пробірки останніх діб: штатив заповнюється до FridgeCurrentTarget (не прострочених)
        var current = await _db.Cells.AsNoTracking().CountAsync(c => c.RackId == FridgeRackId && c.SampleId != null && !c.IsDisposed && c.ExpiryAt >= now);
        if (current < FridgeCurrentTarget)
        {
            var picked = await PickSamplesAsync(bio, now.AddDays(-5), now.AddHours(-2), FridgeCurrentTarget - current);
            var free = await Free(FridgeRackId, 8, 12);
            for (var i = 0; i < picked.Count && i < free.Count; i++)
                await Place(FridgeRackId, FridgeRackCode, free[i].Row, free[i].Col, picked[i], picked[i].ReceivedAt!.Value.AddHours(2), null, "tech2");
            await _db.SaveChangesAsync();
        }
        _db.ChangeTracker.Clear();
        return acts.Where(a => a != "").ToList();
    }

    private async Task EnsureRackAsync(string id, string code, string name, string freezer, string shelf, double temperature)
    {
        if (await _db.Racks.AnyAsync(r => r.Id == id || (r.Code == code && r.RecordState != RecordStates.Deleted))) return;
        _db.Racks.Add(new LabArchiveRack { Id = id, Code = code, Name = name, FreezerName = freezer, ShelfNumber = shelf, RoomNumber = freezer.Split("каб. ").Last(), TemperatureCelsius = temperature, RowsCount = 8, ColsCount = 12, IsActive = true });
        await _db.SaveChangesAsync();
    }

    /// <summary>Прийняті пробірки сироватки/плазми виданих замовлень за період, ще не розміщені в архіві; рівномірно за часом.</summary>
    private async Task<List<LabOrderSample>> PickSamplesAsync(List<int> bio, DateTime from, DateTime to, int n)
    {
        if (n <= 0) return new();
        var temp = await MassCasualtyService.TemporaryPatientIdsAsync(_db); // тимчасові картки масового надходження підготовка видаляє
        var pool = await _db.Samples.AsNoTracking()
            .Where(s => !temp.Contains(s.Order!.PatientId) && s.Status == SampleStatuses.Received && s.ReceivedAt >= from && s.ReceivedAt < to && bio.Contains(s.BiomaterialTypeId) && s.LabSectionId != null
                        && s.Order!.Status == OrderStatuses.Released && !s.Order.IsAnonymous && s.Order.PathologyKind == null && !_db.Cells.Any(c => c.SampleId == s.Id))
            .OrderBy(s => s.ReceivedAt).Take(600).ToListAsync();
        if (pool.Count <= n) return pool;
        var step = (double)pool.Count / n;
        return Enumerable.Range(0, n).Select(i => pool[(int)(i * step)]).ToList();
    }

    /// <summary>
    /// Акт утилізації так, як його складає «Зберігання й утилізація» (RetentionService.CreateActAsync): номер АУ-ррмм-##### за місяцем акта,
    /// знімок рядків, списані комірки й пробірки (DISPOSED), комісія (голова — завідувач). signed — усі члени комісії підписали.
    /// </summary>
    private async Task<string> ComposeActAsync(List<Placed> items, DateTime actDate, bool signed)
    {
        if (items.Count == 0) return "";
        var month = actDate.ToLab(LabClock.Zone(null)).ToString("yyMM");
        var number = $"АУ-{month}-{await _numerators.NextCounterAsync("lab_disposal_act:" + month):00000}";
        foreach (var p in items)
        {
            p.Cell.IsDisposed = true; p.Cell.DisposedAt = actDate; p.Cell.DisposalReason = $"Строк зберігання минув (акт {number})";
            var s = await _db.Samples.FirstAsync(x => x.Id == p.Sample.Id);
            if (s.Status == SampleStatuses.Stored) s.Status = SampleStatuses.Disposed;
        }
        var keys = new[] { "head", "doctor1", "tech2" };
        var empIds = keys.Select(Emp).ToList();
        var names = await _db.Employees.AsNoTracking().Where(e => empIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption);
        var commission = keys.Where(k => names.ContainsKey(Emp(k))).Select((k, i) => new CommissionMember
        {
            EmployeeId = Emp(k), Name = names[Emp(k)], Role = i == 0 ? "CHAIR" : "MEMBER", SignedAt = signed ? actDate.AddMinutes(25 + 40 * i) : null
        }).ToList();
        var orders = await _db.Orders.AsNoTracking().Where(o => items.Select(p => p.Sample.OrderId).Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.OrderNumber);
        var act = new LabSampleDisposalAct
        {
            Number = number, ActDate = actDate, ComposedById = Emp("tech2"), ItemsCount = items.Count, Method = "Автоклавування з подальшою передачею спеціалізованому підприємству",
            Note = "Сироватки й плазма з минулим строком зберігання", Status = signed && commission.Count >= 2 ? "SIGNED" : "COMPOSED", SignedAt = signed ? commission.Max(m => m.SignedAt) : null,
            CommissionJson = commission.Count == 0 ? null : JsonSerializer.Serialize(commission, JsonDefaults.Options),
            ItemsJson = JsonSerializer.Serialize(items.Select(p => new
            {
                barcode = p.Cell.Barcode, rackCode = p.RackCode, coordinate = p.Cell.Coordinate, orderNumber = orders.GetValueOrDefault(p.Sample.OrderId), sectionName = p.SectionName,
                retentionDays = p.RetentionDays, storageTemperature = p.Temperature, storedAt = p.Cell.StoredAt, expiryAt = p.Cell.ExpiryAt
            }).ToList(), new JsonSerializerOptions(JsonSerializerDefaults.Web))
        };
        _db.DisposalActs.Add(act);
        _services.GetRequiredService<IAuditService>().Log("DISPOSAL_ACT", "lab_sample_disposal_act", act.Id, null, new { number, count = items.Count });
        await _db.SaveChangesAsync();
        return number;
    }

    // ------------------------------------------------------------------ схожа картка пацієнта

    /// <summary>
    /// Повторна реєстрація того самого пацієнта в приймальному відділенні (той самий ПІБ і дата народження, інший телефон): у реєстрі пацієнтів
    /// обидві картки стоять поруч, і вкладка «Дублікати» показує «збіг ПІБ і дати народження». Злиття сценарій не виконує.
    /// </summary>
    private async Task<string?> EnsureDuplicatePatientAsync()
    {
        var twin = await _db.Patients.FirstOrDefaultAsync(p => p.Id == DuplicateTwinId);
        if (twin != null && twin.RecordState != RecordStates.Deleted) return twin.Caption;
        var q = _db.Patients.AsNoTracking().Where(p => p.Id != DuplicateTwinId && p.RecordState != RecordStates.Deleted && p.Birthday != null && p.Name != null && p.MiddleName != null && p.Sex != "unknown");
        var original = await q.Where(p => p.LastName == DuplicateLastName).OrderBy(p => p.Caption).FirstOrDefaultAsync()
                       ?? await q.Where(p => p.LastName != null && !p.LastName.StartsWith("Невідом") && p.Email == null).OrderBy(p => p.Caption).FirstOrDefaultAsync();
        if (original == null) return null;
        if (twin == null) { twin = new OrdPatient { Id = DuplicateTwinId }; _db.Patients.Add(twin); }
        twin.LastName = original.LastName; twin.Name = original.Name; twin.MiddleName = original.MiddleName; twin.Birthday = original.Birthday; twin.Sex = original.Sex;
        twin.Phone = "+380 67 412-58-03"; twin.Location = "м. Харків"; twin.Email = null; twin.Ipn = null; twin.RecordState = RecordStates.Active;
        twin.Caption = CmnPerson.BuildCaption(twin.LastName, twin.Name, twin.MiddleName);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return twin.Caption;
    }

    // ------------------------------------------------------------------ прилад без зв'язку

    /// <summary>
    /// Газоаналізатор ВАІТ хірургічної «втратив зв'язок» півтори години тому і має чергу: на плитці «Робота за направленнями» — «Немає зв'язку»
    /// і кнопка «Переназначити чергу» (на газоаналізатор ургентної лабораторії). Прилад не має параметрів з'єднання, тож лічильник шлюзу
    /// (S1: лише прилади з налаштованим з'єднанням) не змінюється. Якщо черга порожня — на прилад призначаються відкриті показники газів крові.
    /// </summary>
    private async Task<(string? Name, int Queue)> EnsureOfflineAnalyzerAsync()
    {
        var a = await _db.Analyzers.FirstOrDefaultAsync(x => x.Code == OfflineAnalyzerCode && x.IsActive && x.RecordState != RecordStates.Deleted);
        if (a == null) return (null, 0);
        var now = DateTime.UtcNow;
        if (a.IsOnline || a.OfflineSince == null || (now - a.OfflineSince.Value).TotalMinutes < OfflineMinutes / 2.0 || (now - a.OfflineSince.Value).TotalHours > 12)
        {
            a.IsOnline = false; a.OfflineSince = now.AddMinutes(-OfflineMinutes);
            a.LastError = "Прилад не відповідає: з'єднання з мережею відділення втрачено";
        }
        await _db.SaveChangesAsync();
        var queued = await _db.OrderTests.AsNoTracking().CountAsync(t => t.AssignedAnalyzerId == a.Id && RoutingService.QueueStatuses.Contains(t.Status));
        if (queued == 0)
        {
            var codes = await _db.AnalyzerParameters.AsNoTracking().Where(p => p.AnalyzerId == a.Id && p.IsEnabled).Select(p => p.TestCode).ToListAsync();
            var ids = await _db.OrderTests.AsNoTracking()
                .Where(t => t.Status == OrderTestStatuses.Pending && t.Result == null && codes.Contains(t.TestCode) && t.Order!.ReleasedAt == null && t.Order.Status != OrderStatuses.Cancelled
                            && t.Sample != null && t.Sample.ReceivedAt != null)
                .OrderByDescending(t => t.Order!.OrderDatetime).Select(t => t.Id).Take(8).ToListAsync();
            if (ids.Count > 0) await _db.OrderTests.Where(t => ids.Contains(t.Id)).ExecuteUpdateAsync(s => s.SetProperty(t => t.AssignedAnalyzerId, a.Id));
            queued = ids.Count;
        }
        _db.ChangeTracker.Clear();
        return (a.Name, queued);
    }

    // ------------------------------------------------------------------ перевірка відновлення

    /// <summary>
    /// Свіжа (до BackupCheckDays діб) копія з пройденою перевіркою відновлення є — нічого. Інакше у фоні (окрема область, від імені адміністратора)
    /// служба обслуговування БД створює копію організації і перевіряє її відновленням у тимчасові таблиці, як кнопки «Створити копію» і
    /// «Перевірити відновлення». Попередні копії перевірки стенду видаляються (на диску лишається одна). Спроба не частіше разу на 6 год.
    /// </summary>
    private async Task<string> StartBackupCheckAsync()
    {
        var now = DateTime.UtcNow;
        if (await _db.DbBackups.AsNoTracking().AnyAsync(b => b.Status == "OK" && b.VerifyStatus == "OK" && b.VerifiedAt > now.AddDays(-BackupCheckDays))) return "OK";
        if (await _db.DbBackups.AsNoTracking().AnyAsync(b => b.Note == BackupCheckNote && b.CreatedOn > now.AddHours(-6))) return "RECENT";
        lock (BackupGate)
        {
            if (BackupCheckTask is { IsCompleted: false }) return "RUNNING";
            var tenant = _db.CurrentTenantId ?? throw new InvalidOperationException("Організацію не визначено");
            var scopes = _services.GetRequiredService<IServiceScopeFactory>();
            var log = _log;
            BackupCheckTask = Task.Run(() => RunBackupCheckAsync(scopes, tenant, log));
        }
        return "STARTED";
    }

    /// <summary>Копія й перевірка відновлення в окремій області від імені адміністратора організації. Помилка лише журналюється.</summary>
    public static async Task RunBackupCheckAsync(IServiceScopeFactory scopes, string tenantId, ILogger log)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            await db.RunAsTenantAsync(tenantId, async () =>
            {
                var admin = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == Emp("admin"));
                if (admin != null) { scope.ServiceProvider.GetRequiredService<ICurrentEmployee>().Set(admin, admin.Id, "seed"); db.CurrentUserId = admin.Id; }
                var maintenance = scope.ServiceProvider.GetRequiredService<DbMaintenanceService>();
                var previous = await db.DbBackups.AsNoTracking().Where(b => b.Note == BackupCheckNote).Select(b => b.Id).ToListAsync();
                var backup = await maintenance.CreateBackupAsync(DbBackupKinds.Manual, BackupCheckNote);
                if (backup.Status != "OK") { log.LogWarning("ХОКЛ S2: резервну копію не створено: {Error}", backup.Error); return; }
                var verify = await maintenance.VerifyBackupAsync(backup.Id);
                foreach (var id in previous) await maintenance.DeleteBackupAsync(id);
                log.LogInformation("ХОКЛ S2: копія {File} створена й перевірена відновленням: {Result}", backup.FileName, JsonSerializer.Serialize(verify, JsonDefaults.Options));
            });
        }
        catch (Exception ex) { log.LogError(ex, "ХОКЛ S2: перевірку відновлення не виконано"); }
    }
}
