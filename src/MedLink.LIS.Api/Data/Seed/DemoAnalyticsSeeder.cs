// =============================================================================
// Демо-історія для BI-аналітики: 90 діб роботи багатопрофільної лікарні, щоб дашборд «Показники лабораторії», антибіотикограма закладу,
// епідмоніторинг і економіка тесту мали правдоподібні дані. Один блок з маркером demo.analytics (ідемпотентно, у власній точці збереження).
//  • ~2 700 замовлень з відділень і районних лікарень: етапи TAT, CITO, брак проб, повтори, автоверифікація, критичні значення з часом повідомлення;
//  • ВКЯ за 90 діб (попередження й відбраковки), калібрування;
//  • ~600 клінічно значущих ізолятів з антибіотикограмами (ВАІТ — вища резистентність), повторні посіви тих самих пацієнтів, кластери CRE і MRSA;
//  • склад: реагенти, контролі й калібратори з нормами витрат на 30 показників, надходження, щотижневі списання з перевитратою 3–8 %.
// Записи вставляються напряму (без конвеєра результатів), бо це історія. Запускається з TenantSeeder лише за Lab:DemoExtended=true.
// =============================================================================
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Bi;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

public sealed class DemoAnalyticsSeeder
{
    public const string Marker = "demo.analytics";
    public const int Days = 90;
    private static readonly TimeZoneInfo Kyiv = LabClock.Zone(null);
    private readonly LisDbContext _db;
    private readonly ILogger<DemoAnalyticsSeeder> _log;
    private readonly Random _rnd = new(20261201);
    private int _seq;

    private readonly ICurrentEmployee _current;

    public DemoAnalyticsSeeder(LisDbContext db, ICurrentEmployee current, ILogger<DemoAnalyticsSeeder> log) { _db = db; _current = current; _log = log; }

    private static readonly (string Name, int Weight, double Cito, double Reject)[] Wards =
    {
        ("Відділення анестезіології та інтенсивної терапії", 14, 0.55, 0.020), ("Приймальне відділення (ЕМД)", 12, 0.60, 0.045),
        ("Хірургічне відділення", 12, 0.15, 0.035), ("Травматологічне відділення", 9, 0.15, 0.030), ("Терапевтичне відділення", 12, 0.05, 0.015),
        ("Кардіологічне відділення", 10, 0.20, 0.015), ("Неврологічне (інсультне) відділення", 9, 0.35, 0.020), ("Опікове відділення", 5, 0.20, 0.040),
        ("Урологічне відділення", 6, 0.05, 0.020), ("Гінекологічне відділення", 5, 0.05, 0.015)
    };

    private static readonly string[] Districts =
    {
        "КНП «Чугуївська ЦРЛ»", "КНП «Ізюмська ЦМЛ»", "КНП «Богодухівська ЦРЛ»", "КНП «Красноградська ЦРЛ»", "КНП «Лозівська ЦРЛ»", "КНП «Валківська ЦРЛ»", "КНП «Золочівська ЦРЛ»"
    };

    private static readonly string[][] Panels =
    {
        new[] { "WBC", "HGB", "RBC", "PLT", "HCT" }, new[] { "GLU", "CREAT", "UREA", "ALT", "AST", "K", "NA" }, new[] { "PT", "INR", "APTT", "FIBRINOGEN" },
        new[] { "CRP" }, new[] { "TROP_I" }, new[] { "LACTATE" }, new[] { "BIL_TOT", "PROT_TOT", "ALB" }, new[] { "CL", "CA" }, new[] { "AMYL" }, new[] { "TSH", "FT4" }
    };

    private static readonly Dictionary<string, (double Mean, double Sd, double Lo, double Hi, double? CritLo, double? CritHi)> Values = new()
    {
        ["WBC"] = (7.5, 2.5, 4, 9, 1.5, 30), ["HGB"] = (128, 18, 120, 160, 70, null), ["RBC"] = (4.4, 0.5, 3.9, 5.1, null, null), ["PLT"] = (240, 70, 150, 400, 30, 1000), ["HCT"] = (39, 5, 36, 48, null, null),
        ["GLU"] = (5.8, 1.6, 3.9, 6.1, 2.5, 25), ["CREAT"] = (92, 35, 62, 115, null, 700), ["UREA"] = (6.5, 2.8, 2.5, 8.3, null, 35), ["ALT"] = (28, 18, 0, 41, null, null), ["AST"] = (27, 15, 0, 40, null, null),
        ["K"] = (4.3, 0.55, 3.5, 5.1, 2.8, 6.2), ["NA"] = (139, 3.5, 136, 145, 120, 160), ["PT"] = (13, 1.6, 11, 15, null, null), ["INR"] = (1.15, 0.35, 0.8, 1.2, null, 4.5), ["APTT"] = (32, 5, 25, 37, null, 100),
        ["FIBRINOGEN"] = (3.3, 0.9, 2, 4, 1.0, null), ["CRP"] = (18, 25, 0, 5, null, null), ["TROP_I"] = (0.03, 0.08, 0, 0.04, null, null), ["LACTATE"] = (1.6, 0.9, 0.5, 2.2, null, 4),
        ["BIL_TOT"] = (14, 7, 3.4, 20.5, null, null), ["PROT_TOT"] = (68, 6, 64, 83, null, null), ["ALB"] = (38, 5, 35, 52, null, null), ["CL"] = (102, 3, 98, 107, null, null), ["CA"] = (2.3, 0.15, 2.15, 2.55, 1.6, 3.4),
        ["AMYL"] = (70, 40, 28, 100, null, null), ["TSH"] = (2.1, 1.2, 0.4, 4, null, null), ["FT4"] = (15, 3, 12, 22, null, null)
    };

    private static readonly string[] RejectReasons = { "Гемоліз", "Гемоліз", "Згусток", "Недостатній об'єм", "Неправильне маркування", "Невідповідна пробірка" };

    private static readonly string[] LastNames = { "Шевченко", "Коваленко", "Бондаренко", "Ткаченко", "Кравченко", "Олійник", "Мельник", "Литвиненко", "Савченко", "Руденко", "Мороз", "Лисенко", "Марченко", "Гончаренко", "Поліщук", "Клименко", "Павленко", "Кузьменко", "Сидоренко", "Левченко", "Харченко", "Петренко", "Ковальчук", "Пономаренко", "Білоус", "Гриценко", "Дяченко", "Захарченко", "Остапенко", "Яковенко" };
    private static readonly string[] MaleNames = { "Олександр", "Сергій", "Андрій", "Володимир", "Микола", "Іван", "Віктор", "Юрій", "Петро", "Василь", "Дмитро", "Олег" };
    private static readonly string[] FemaleNames = { "Олена", "Наталія", "Тетяна", "Ірина", "Світлана", "Людмила", "Оксана", "Галина", "Валентина", "Марія", "Юлія", "Ганна" };
    private static readonly string[] MalePatr = { "Олександрович", "Сергійович", "Іванович", "Миколайович", "Петрович", "Васильович", "Володимирович" };
    private static readonly string[] FemalePatr = { "Олександрівна", "Сергіївна", "Іванівна", "Миколаївна", "Петрівна", "Василівна", "Володимирівна" };

    private static DateTime Local(int daysAgo, double hour)
    {
        var l = DateTime.SpecifyKind(DateTime.UtcNow.ToLab(Kyiv).Date.AddDays(-daysAgo).AddHours(hour), DateTimeKind.Unspecified);
        if (Kyiv.IsInvalidTime(l)) l = l.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(l, Kyiv);
    }

    private double Normal(double mean, double sd)
    {
        var u1 = 1.0 - _rnd.NextDouble(); var u2 = _rnd.NextDouble();
        return mean + sd * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
    }

    private double LogNormal(double median, double spread) => median * Math.Exp(Normal(0, spread));

    private T Pick<T>(IReadOnlyList<T> list) => list[_rnd.Next(list.Count)];

    private (string Name, int Weight, double Cito, double Reject) PickWard()
    {
        var total = Wards.Sum(w => w.Weight);
        var x = _rnd.Next(total);
        foreach (var w in Wards) { if (x < w.Weight) return w; x -= w.Weight; }
        return Wards[0];
    }

    public async Task SeedAsync()
    {
        if (await _db.SeedMarkers.AnyAsync(m => m.Code == SeedService.MarkerCode(Marker))) { await RepairAutoVerifiedDeviationsAsync(); return; }
        var admin = await _db.Employees.FirstOrDefaultAsync(e => e.Id == DemoDataSeeder.Admin);
        if (admin == null) return;
        _current.Set(admin, admin.Id, "seed");
        await using var tx = await _db.BeginNestedAsync();
        var detect = _db.ChangeTracker.AutoDetectChangesEnabled;
        try
        {
            _db.CurrentUserId = DemoDataSeeder.Admin;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var patients = await SeedPatientsAsync(420);
            await SeedOrdersAsync(patients);
            await SeedQcAsync();
            await SeedMicrobiologyAsync(patients);
            await SeedStockAsync();
            _db.ChangeTracker.AutoDetectChangesEnabled = detect;
            await new EpiSignalService(_db, _current).ScanAsync();
            _db.SeedMarkers.Add(new LabSeedMarker { Code = SeedService.MarkerCode(Marker), Note = "Демо-історія BI-аналітики за 90 діб", AppliedOn = DateTime.UtcNow });
            _db.SeedMarkers.Add(new LabSeedMarker { Code = SeedService.MarkerCode(DemoAutoVerifyRepair.AnalyticsMarker), Note = "Без автоверифікованих відхилень", AppliedOn = DateTime.UtcNow });
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            _log.LogInformation("Демо-історію BI створено за {Ms} мс", sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _db.ChangeTracker.Clear();
            _log.LogError(ex, "Демо-історію BI не створено");
        }
        finally { _db.ChangeTracker.AutoDetectChangesEnabled = detect; }
    }

    /// <summary>A5: стенд, засіяний до 05.12.2026, мав автоверифіковані відхилення — один раз переводимо їх у верифіковані лікарем.</summary>
    private async Task RepairAutoVerifiedDeviationsAsync()
    {
        var code = SeedService.MarkerCode(DemoAutoVerifyRepair.AnalyticsMarker);
        if (await _db.SeedMarkers.AnyAsync(m => m.Code == code)) return;
        await DemoAutoVerifyRepair.RunAsync(_db, DemoDataSeeder.Doctor, _log);
        _db.SeedMarkers.Add(new LabSeedMarker { Code = code, Note = "Без автоверифікованих відхилень", AppliedOn = DateTime.UtcNow });
        await _db.SaveChangesAsync();
    }

    private async Task<List<string>> SeedPatientsAsync(int count)
    {
        var ids = new List<string>();
        for (var i = 0; i < count; i++)
        {
            var id = DeterministicGuid.For($"demo.analytics.patient.{i}");
            ids.Add(id);
            if (await _db.Patients.AnyAsync(p => p.Id == id)) continue;
            var male = i % 2 == 0;
            var last = LastNames[i % LastNames.Length];
            var first = male ? MaleNames[(i / 2) % MaleNames.Length] : FemaleNames[(i / 2) % FemaleNames.Length];
            var patr = male ? MalePatr[(i / 7) % MalePatr.Length] : FemalePatr[(i / 7) % FemalePatr.Length];
            if (!male && last.EndsWith("ук") == false && last.EndsWith("о") == false && last.EndsWith("ус") == false && last.EndsWith("з") == false) last += "";
            _db.Patients.Add(new OrdPatient
            {
                Id = id, LastName = last, Name = first, MiddleName = patr, Caption = $"{last} {first} {patr}", Sex = male ? "male" : "female",
                Birthday = new DateTime(1940 + _rnd.Next(0, 66), 1 + _rnd.Next(12), 1 + _rnd.Next(28), 0, 0, 0, DateTimeKind.Utc), Location = "Харківська обл."
            });
        }
        await _db.SaveChangesAsync();
        return ids;
    }

    private sealed record TestDef(string Id, string Code, string Name, string Category, int TubeTypeId, int BiomaterialTypeId);

    private async Task<Dictionary<string, TestDef>> TestsAsync()
    {
        var fallbackTube = await _db.Set<LabTubeType>().AsNoTracking().OrderBy(t => t.Id).Select(t => t.Id).FirstOrDefaultAsync();
        return (await _db.Tests.AsNoTracking().Select(t => new { t.Id, t.Code, t.Name, t.Category, t.TubeTypeId, t.BiomaterialTypeId }).ToListAsync())
            .GroupBy(t => t.Code).ToDictionary(g => g.Key, g => { var t = g.First(); return new TestDef(t.Id, t.Code, t.Name, t.Category, t.TubeTypeId ?? fallbackTube, t.BiomaterialTypeId); });
    }

    private string NextOrderNumber(DateTime at) => $"{at:yyMM}-9{++_seq:00000}";
    private string NextBarcode() => $"97{_seq:00000000}{_rnd.Next(10)}{_rnd.Next(10)}";

    private async Task SeedOrdersAsync(List<string> patients)
    {
        var tests = await TestsAsync();
        var dept = await _db.Divisions.AsNoTracking().Where(d => d.Code == DemoDataSeeder.DeptCode).Select(d => d.Id).FirstOrDefaultAsync();
        var analyzers = await _db.Analyzers.AsNoTracking().Select(a => new { a.Id, a.Code, a.Name }).ToListAsync();
        string? AnalyzerFor(string category)
        {
            string? Find(params string[] keys) => analyzers.FirstOrDefault(a => keys.Any(k => a.Code.Contains(k, StringComparison.OrdinalIgnoreCase) || a.Name.Contains(k, StringComparison.OrdinalIgnoreCase)))?.Id;
            return category switch
            {
                "HEMATOLOGY" => Find(DemoDataSeeder.SysmexCode, "Sysmex", "XN"),
                "BIOCHEM" => Find(DemoDataSeeder.MindrayCode, "Mindray", "BS", "cobas"),
                "COAG" => Find("CA", "Coag", "ACL", "STA"),
                "IMMUNO" => Find("IMMULITE", "Maglumi", "Access", "e411", "Immuno"),
                _ => null
            } ?? analyzers.FirstOrDefault()?.Id;
        }
        var doctors = new[] { DemoDataSeeder.Doctor, DemoDataSeeder.LabHead };
        for (var day = Days; day >= 1; day--)
        {
            var weekday = (int)DateTime.UtcNow.AddDays(-day).ToLab(Kyiv).DayOfWeek;
            var count = weekday is 0 or 6 ? 14 + _rnd.Next(6) : 30 + _rnd.Next(10);
            for (var n = 0; n < count; n++)
            {
                var district = _rnd.NextDouble() < 0.16;
                var ward = PickWard();
                var cito = !district && _rnd.NextDouble() < ward.Cito * 0.45;
                var hour = cito ? _rnd.NextDouble() * 24 : district ? 9 + _rnd.NextDouble() * 4 : Math.Clamp(Normal(10, 2.5), 6.5, 21);
                var t0 = Local(day, hour);
                var order = new LabOrder
                {
                    OrderNumber = NextOrderNumber(t0.ToLab(Kyiv)), PatientId = Pick(patients), DoctorId = Pick(doctors), DepartmentId = dept, OrderDatetime = t0, IsUrgentCito = cito,
                    Status = OrderStatuses.Released, ReferralType = district ? ReferralTypes.ExternalClinic : ReferralTypes.Internal, ReferralContext = district ? ReferralContexts.Ambulatory : ReferralContexts.Inpatient,
                    RequestingDepartmentName = district ? null : ward.Name, ReferrerOrganizationName = district ? Pick(Districts) : null, CreatedById = DemoDataSeeder.Registrar
                };
                var panelCount = cito ? 2 + _rnd.Next(2) : 1 + _rnd.Next(3);
                var codes = new List<string>();
                if (cito && ward.Name.Contains("інсульт")) codes.AddRange(new[] { "GLU", "INR", "PLT" });
                if (cito && ward.Name.Contains("Кардіо")) codes.Add("TROP_I");
                for (var k = 0; k < panelCount; k++) codes.AddRange(Panels[k == 0 ? _rnd.Next(3) : _rnd.Next(Panels.Length)]);
                codes = codes.Distinct().Where(tests.ContainsKey).ToList();
                if (codes.Count == 0) continue;

                var collected = t0.AddMinutes(cito ? 3 + _rnd.Next(8) : 8 + _rnd.Next(25));
                var received = collected.AddMinutes(district ? 120 + _rnd.Next(180) : cito ? 5 + _rnd.Next(12) : 15 + _rnd.Next(45));
                var samples = new Dictionary<int, LabOrderSample>();
                var rejectedSample = !cito && _rnd.NextDouble() < (district ? 0.05 : ward.Reject) * 1.2;
                foreach (var code in codes)
                {
                    var def = tests[code];
                    if (samples.ContainsKey(def.TubeTypeId)) continue;
                    samples[def.TubeTypeId] = new LabOrderSample
                    {
                        OrderId = order.Id, Barcode = NextBarcode() + samples.Count, TubeTypeId = def.TubeTypeId, BiomaterialTypeId = def.BiomaterialTypeId, Status = SampleStatuses.Received,
                        CollectedAt = collected, CollectedById = DemoDataSeeder.Nurse, ReceivedAt = received, ReceivedById = DemoDataSeeder.Technician
                    };
                }
                LabOrderSample? rejected = null;
                if (rejectedSample)
                {
                    rejected = samples.Values.ElementAt(_rnd.Next(samples.Count));
                    rejected.Status = SampleStatuses.Rejected;
                    rejected.RejectReason = Pick(RejectReasons);
                    rejected.IsHemolyzed = rejected.RejectReason == "Гемоліз"; rejected.IsClotted = rejected.RejectReason == "Згусток"; rejected.IsInsufficientVolume = rejected.RejectReason == "Недостатній об'єм";
                }
                order.Samples.AddRange(samples.Values);
                var analytic = cito ? 8 + _rnd.Next(18) : 20 + _rnd.Next(70);
                if (!cito && _rnd.NextDouble() < 0.08) analytic += 90 + _rnd.Next(180);
                if (cito && _rnd.NextDouble() < 0.12) analytic += 20 + _rnd.Next(40);
                var resulted = received.AddMinutes(analytic);
                DateTime? lastVerified = null;
                var i = 0;
                foreach (var code in codes)
                {
                    var def = tests[code];
                    var sample = samples[def.TubeTypeId];
                    var test = new LabOrderTest { OrderId = order.Id, SampleId = sample.Id, TestId = def.Id, TestCode = code, TestName = def.Name, DisplayOrder = i++ };
                    order.Tests.Add(test);
                    if (sample == rejected) { test.Status = OrderTestStatuses.Rejected; test.RejectReason = rejected.RejectReason; continue; }
                    var rerun = _rnd.NextDouble() < 0.022;
                    if (rerun) test.RerunCount = 1;
                    var (mean, sd, lo, hi, critLo, critHi) = Values.TryGetValue(code, out var v) ? v : (1, 0.2, 0.5, 1.5, null, null);
                    var value = Math.Max(0, Normal(mean, sd));
                    var critical = _rnd.NextDouble() < (ward.Name.Contains("інтенсивної") || ward.Name.Contains("ЕМД") ? 0.018 : 0.005) && (critLo != null || critHi != null);
                    if (critical) value = critHi != null ? critHi.Value * (1.02 + _rnd.NextDouble() * 0.2) : critLo!.Value * (0.7 + _rnd.NextDouble() * 0.25);
                    var flag = critHi != null && value >= critHi ? ResultFlags.CritHigh : critLo != null && value <= critLo ? ResultFlags.CritLow : value > hi ? ResultFlags.High : value < lo ? ResultFlags.Low : ResultFlags.Normal;
                    var entered = resulted.AddMinutes(_rnd.Next(4) + (rerun ? 25 : 0));
                    // Відхилення (L/H) ніколи не автоверифікуються — їх верифікує лікар; виклик генератора лишено, щоб не зсувати послідовність демо-даних
                    var auto = flag == ResultFlags.Normal ? _rnd.NextDouble() < 0.86 : flag is ResultFlags.High or ResultFlags.Low && _rnd.NextDouble() < 0.0;
                    var verifiedAt = auto ? entered.AddSeconds(20 + _rnd.Next(60)) : entered.AddMinutes(cito ? 2 + _rnd.Next(10) : 6 + LogNormal(15, 0.7));
                    lastVerified = lastVerified == null || verifiedAt > lastVerified ? verifiedAt : lastVerified;
                    test.Status = auto ? OrderTestStatuses.AutoVerified : OrderTestStatuses.Verified;
                    test.AnalysisStartedAt = received.AddMinutes(Math.Max(2, analytic - 10));
                    var result = new LabTestResult
                    {
                        OrderTestId = test.Id, NumericValue = Math.Round(value, code is "INR" or "TROP_I" or "CA" or "RBC" ? 2 : 1), Flag = flag, NormLow = lo, NormHigh = hi, CritLow = critLo, CritHigh = critHi,
                        ReferenceDisplay = $"{lo}–{hi}", AnalyzerId = AnalyzerFor(def.Category), IsAutoVerified = auto, EnteredAt = entered, MeasuredAt = entered, EnteredById = DemoDataSeeder.Technician,
                        VerifiedAt = verifiedAt, VerifiedById = auto ? null : DemoDataSeeder.Doctor,
                        AutoVerifyBlockReason = auto ? null : flag is ResultFlags.CritHigh or ResultFlags.CritLow ? "Критичне значення" : flag != ResultFlags.Normal ? "Значення поза референтним інтервалом" : _rnd.NextDouble() < 0.5 ? "Delta-check" : "Прапорці приладу"
                    };
                    test.Result = result;
                    if (critical)
                    {
                        var notifyMin = Math.Min(180, LogNormal(cito ? 7 : 13, 0.75));
                        _db.CriticalAlerts.Add(new LabCriticalAlert
                        {
                            ResultId = result.Id, OrderTestId = test.Id, OrderId = order.Id, PatientId = order.PatientId, TestCode = code, Flag = flag, Status = CriticalAlertStatuses.Closed,
                            DetectedAt = entered, DoctorNotifiedAt = entered.AddMinutes(1), DoctorName = "Черговий лікар відділення", EscalateAt = entered.AddMinutes(30),
                            AcknowledgedAt = entered.AddMinutes(notifyMin), EscalatedAt = notifyMin > 30 ? entered.AddMinutes(30) : null, EscalationLevel = notifyMin > 30 ? 1 : 0
                        });
                    }
                }
                order.CompletedAt = lastVerified;
                order.ReleasedAt = lastVerified?.AddMinutes(cito ? 1 + _rnd.Next(5) : 5 + _rnd.Next(40));
                _db.Orders.Add(order);
            }
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
        }
    }

    private async Task SeedQcAsync()
    {
        var targets = await _db.Set<LabQcTarget>().AsNoTracking().Include(t => t.Material).Where(t => t.Material!.IsActive).ToListAsync();
        foreach (var day in Enumerable.Range(1, Days))
        {
            foreach (var t in targets)
            {
                if (t.TargetSd <= 0) continue;
                var runs = 1 + (day % 3 == 0 ? 1 : 0);
                for (var r = 0; r < runs; r++)
                {
                    var z = Normal(0.1, 1.0);
                    if (_rnd.NextDouble() < 0.012) z = (_rnd.Next(2) == 0 ? -1 : 1) * (3.1 + _rnd.NextDouble());
                    var rules = Math.Abs(z) > 3 ? new List<string> { "1_3s" } : Math.Abs(z) > 2 ? new List<string> { "1_2s" } : new List<string>();
                    var at = Local(day, 7.5 + r * 6 + _rnd.NextDouble() * 0.5);
                    var res = new LabQcResult
                    {
                        QcMaterialId = t.QcMaterialId, AnalyzerId = t.Material!.AnalyzerId, TestCode = t.TestCode, MeasuredValue = Math.Round(t.TargetMean + z * t.TargetSd, 3), TargetMean = t.TargetMean, TargetSd = t.TargetSd,
                        ZScore = Math.Round(z, 2), ViolatedRules = rules, IsWarning = rules.Contains("1_2s"), IsRejection = rules.Contains("1_3s"), RunAt = at, OperatorId = DemoDataSeeder.Technician,
                        ResolvedAt = rules.Contains("1_3s") ? at.AddMinutes(40 + _rnd.Next(90)) : null, ResolvedById = rules.Contains("1_3s") ? DemoDataSeeder.Doctor : null,
                        ResolutionAction = rules.Contains("1_3s") ? "Повторний контроль після калібрування" : null
                    };
                    _db.QcResults.Add(res);
                    if (res.IsRejection)
                        _db.Lockouts.Add(new LabAnalyzerLockout { AnalyzerId = res.AnalyzerId, TestCode = res.TestCode, Reason = "Правило 1-3s", QcResultId = res.Id, StartedAt = at, ResolvedAt = res.ResolvedAt, ResolvedById = DemoDataSeeder.Doctor, Cause = "Дрейф калібрування", Action = "Калібрування, повторний контроль" });
                }
            }
            if (day % 14 == 0)
                foreach (var t in targets.GroupBy(x => (x.Material!.AnalyzerId, x.TestCode)).Select(g => g.Key))
                    _db.Calibrations.Add(new LabCalibration
                    {
                        AnalyzerId = t.AnalyzerId, TestCode = t.TestCode, CalibratorName = "Калібратор виробника", CalibratorLot = $"CAL-{day:000}", PerformedAt = Local(day, 7), ValidUntil = Local(day - 14, 7), NextDueAt = Local(day - 14, 7),
                        PerformedById = DemoDataSeeder.Technician, Accepted = true
                    });
        }
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
    }

    // ----------------------------------------------------------------- мікробіологія

    private static readonly (string Code, double Weight)[] OrganismMix =
        { ("ECOL", 24), ("KPNE", 19), ("SAUR", 14), ("PAER", 11), ("ABAU", 10), ("ENFA", 8), ("PMIR", 6), ("SEPI", 4), ("SPNE", 4) };

    private static readonly Dictionary<string, (string Ab, double S)[]> Panel = new()
    {
        ["ECOL"] = new[] { ("AMP", 0.42), ("AMC", 0.62), ("TZP", 0.84), ("CTX", 0.74), ("CRO", 0.74), ("CAZ", 0.77), ("MEM", 0.985), ("IPM", 0.98), ("GEN", 0.86), ("AMK", 0.95), ("CIP", 0.66), ("SXT", 0.64), ("NIT", 0.94), ("FOS", 0.95) },
        ["KPNE"] = new[] { ("AMC", 0.48), ("TZP", 0.58), ("CTX", 0.44), ("CRO", 0.44), ("CAZ", 0.47), ("MEM", 0.80), ("IPM", 0.79), ("GEN", 0.58), ("AMK", 0.78), ("CIP", 0.46), ("SXT", 0.50), ("FOS", 0.70) },
        ["PMIR"] = new[] { ("AMP", 0.60), ("AMC", 0.80), ("CTX", 0.86), ("CAZ", 0.88), ("MEM", 0.99), ("GEN", 0.82), ("AMK", 0.93), ("CIP", 0.70), ("SXT", 0.62) },
        ["PAER"] = new[] { ("TZP", 0.70), ("CAZ", 0.72), ("MEM", 0.68), ("IPM", 0.64), ("AMK", 0.82), ("CIP", 0.62), ("LVX", 0.58) },
        ["ABAU"] = new[] { ("MEM", 0.30), ("IPM", 0.28), ("AMK", 0.40), ("GEN", 0.34), ("CIP", 0.18), ("LVX", 0.20), ("SXT", 0.36) },
        ["SAUR"] = new[] { ("FOX", 0.76), ("GEN", 0.88), ("CIP", 0.80), ("LVX", 0.82), ("SXT", 0.94), ("VAN", 1.0), ("LZD", 1.0) },
        ["SEPI"] = new[] { ("FOX", 0.40), ("GEN", 0.62), ("CIP", 0.55), ("SXT", 0.70), ("VAN", 1.0), ("LZD", 1.0) },
        ["ENFA"] = new[] { ("AMP", 0.90), ("VAN", 0.93), ("LZD", 0.99), ("NIT", 0.95) },
        ["SPNE"] = new[] { ("LVX", 0.97), ("SXT", 0.70), ("VAN", 1.0), ("LZD", 1.0) }
    };

    private static readonly (string Ward, double Weight, double ResistanceShift, string[] Loci)[] MicroWards =
    {
        ("Відділення анестезіології та інтенсивної терапії", 30, -0.22, new[] { "Кров", "Мокротиння / БАЛ", "Сеча (катетер)" }),
        ("Хірургічне відділення", 20, -0.06, new[] { "Рановий вміст", "Кров", "Сеча (середня порція)" }),
        ("Опікове відділення", 10, -0.15, new[] { "Рановий вміст", "Кров" }),
        ("Травматологічне відділення", 10, -0.08, new[] { "Рановий вміст", "Кров" }),
        ("Терапевтичне відділення", 12, 0.02, new[] { "Сеча (середня порція)", "Мокротиння / БАЛ", "Кров" }),
        ("Урологічне відділення", 12, 0.0, new[] { "Сеча (середня порція)", "Сеча (катетер)" }),
        ("Гінекологічне відділення", 6, 0.05, new[] { "Сеча (середня порція)", "Виділення з цервікального каналу" })
    };

    private async Task SeedMicrobiologyAsync(List<string> patients)
    {
        var tests = await TestsAsync();
        var micro = tests.Values.FirstOrDefault(t => t.Code == "URINE_CULTURE") ?? tests.Values.FirstOrDefault(t => t.Category == "MICRO");
        if (micro == null) return;
        var organisms = await _db.Organisms.AsNoTracking().ToDictionaryAsync(o => o.Code);
        var antibiotics = await _db.Antibiotics.AsNoTracking().ToDictionaryAsync(a => a.Code);
        var dept = await _db.Divisions.AsNoTracking().Where(d => d.Code == DemoDataSeeder.DeptCode).Select(d => d.Id).FirstOrDefaultAsync();
        var microPatients = patients.Take(300).ToList();
        var total = MicroWards.Sum(w => w.Weight);
        (string Ward, double Weight, double ResistanceShift, string[] Loci) PickMicroWard()
        {
            var x = _rnd.NextDouble() * total;
            foreach (var w in MicroWards) { if (x < w.Weight) return w; x -= w.Weight; }
            return MicroWards[0];
        }
        string PickOrganism()
        {
            var sum = OrganismMix.Sum(o => o.Weight); var x = _rnd.NextDouble() * sum;
            foreach (var o in OrganismMix) { if (x < o.Weight) return o.Code; x -= o.Weight; }
            return "ECOL";
        }
        var plan = new List<(int Day, string Patient, string Ward, double Shift, string Locus, string Org, string? Force)>();
        for (var i = 0; i < 520; i++)
        {
            var w = PickMicroWard();
            plan.Add((1 + _rnd.Next(Days), Pick(microPatients), w.Ward, w.ResistanceShift, Pick(w.Loci), PickOrganism(), null));
        }
        // повторні посіви тих самих пацієнтів (не мають подвоювати антибіотикограму)
        foreach (var p in plan.Take(70).ToList()) plan.Add((Math.Max(1, p.Day - 2 - _rnd.Next(10)), p.Patient, p.Ward, p.Shift, Pick(MicroWards.First(m => m.Ward == p.Ward).Loci), p.Org, null));
        // кластери: CRE K. pneumoniae у ВАІТ (16–25 діб тому), MRSA у хірургії (3–11 діб тому)
        var icu = MicroWards[0]; var surgery = MicroWards[1];
        foreach (var (d, k) in new[] { (25, 0), (22, 1), (19, 2), (16, 3) }) plan.Add((d, patients[330 + k], icu.Ward, icu.ResistanceShift, "Кров", "KPNE", "CRE"));
        foreach (var (d, k) in new[] { (11, 0), (7, 1), (3, 2) }) plan.Add((d, patients[340 + k], surgery.Ward, surgery.ResistanceShift, "Рановий вміст", "SAUR", "MRSA"));

        foreach (var g in plan.Where(p => organisms.ContainsKey(p.Org)).GroupBy(p => p.Day).OrderByDescending(g => g.Key))
        {
            foreach (var p in g)
            {
                var org = organisms[p.Org];
                var taken = Local(p.Day, 7 + _rnd.NextDouble() * 10);
                var order = new LabOrder
                {
                    OrderNumber = NextOrderNumber(taken.ToLab(Kyiv)), PatientId = p.Patient, DoctorId = DemoDataSeeder.Doctor, DepartmentId = dept, OrderDatetime = taken.AddMinutes(-20), Status = OrderStatuses.Released,
                    ReferralType = ReferralTypes.Internal, ReferralContext = ReferralContexts.Inpatient, RequestingDepartmentName = p.Ward, CreatedById = DemoDataSeeder.Registrar,
                    CompletedAt = taken.AddHours(52), ReleasedAt = taken.AddHours(53)
                };
                var sample = new LabOrderSample
                {
                    OrderId = order.Id, Barcode = NextBarcode() + "M", TubeTypeId = micro.TubeTypeId, BiomaterialTypeId = micro.BiomaterialTypeId, Status = SampleStatuses.Received,
                    CollectedAt = taken, CollectedById = DemoDataSeeder.Nurse, ReceivedAt = taken.AddMinutes(30 + _rnd.Next(60)), ReceivedById = DemoDataSeeder.Technician
                };
                order.Samples.Add(sample);
                var test = new LabOrderTest { OrderId = order.Id, SampleId = sample.Id, TestId = micro.Id, TestCode = micro.Code, TestName = micro.Name, Status = OrderTestStatuses.Verified };
                order.Tests.Add(test);
                _db.Orders.Add(order);
                var admission = taken.AddDays(-(p.Ward == icu.Ward ? 3 + _rnd.Next(10) : _rnd.Next(6)));
                var culture = new LabCultureOrder
                {
                    OrderTestId = test.Id, OrderId = order.Id, SpecimenLocus = p.Locus, IncubationStart = taken.AddHours(1), CultureMedium = "Кров'яний агар / МакКонкі", GrowthDetected = true, GrowthIntensity = "MODERATE_2+",
                    CfuPerMl = p.Locus.StartsWith("Сеча") ? "10^5 КУО/мл" : null, Status = "COMPLETED", AdmissionAt = admission, SpecimenTakenAt = taken,
                    HospitalAcquired = (taken - admission).TotalHours > 48, HospitalAcquiredAuto = true
                };
                var isolate = new LabIsolate { CultureOrderId = culture.Id, OrganismId = org.Id, QuantitativeCount = culture.CfuPerMl, IsClinicallySignificant = true };
                var obs = new List<SusceptibilityObservation>();
                foreach (var (ab, s0) in Panel.GetValueOrDefault(p.Org) ?? Array.Empty<(string, double)>())
                {
                    if (!antibiotics.TryGetValue(ab, out var a)) continue;
                    var sProb = Math.Clamp(s0 + (s0 >= 0.99 ? 0 : p.Shift), 0.02, 1.0);
                    if (p.Force == "CRE" && ab is "MEM" or "IPM") sProb = 0;
                    if (p.Force == "CRE" && ab is "CTX" or "CRO" or "CAZ" or "TZP" or "AMC") sProb = 0;
                    if (p.Force == "MRSA" && ab == "FOX") sProb = 0;
                    var x = _rnd.NextDouble();
                    var interp = x < sProb ? "S" : x < sProb + (1 - sProb) * 0.12 ? "I" : "R";
                    isolate.Susceptibilities.Add(new LabSusceptibilityResult { IsolateId = isolate.Id, AntibioticId = a.Id, Method = "DISK_DIFFUSION", Interpretation = interp, RawInterpretation = interp });
                    obs.Add(new SusceptibilityObservation { AntibioticCode = ab, Interpretation = interp });
                }
                var ph = EucastInterpreter.DetectPhenotypes(org.Code, org.LatinName, obs).Select(x => x.Code).ToList();
                isolate.ResistancePhenotypes = ph.Count == 0 ? null : string.Join(",", ph);
                culture.Isolates.Add(isolate);
                _db.Cultures.Add(culture);
            }
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
        }
    }

    // ----------------------------------------------------------------- склад і норми витрат

    private static readonly (string Test, string Name, int TestsPerPack, decimal PackPrice)[] Reagents =
    {
        ("GLU", "Глюкоза ГОД-ПАП, 4×50 мл", 800, 2650), ("CREAT", "Креатинін (Яффе), 4×40 мл", 640, 3120), ("UREA", "Сечовина УФ, 4×40 мл", 640, 2980), ("ALT", "АЛТ IFCC, 4×40 мл", 640, 3460),
        ("AST", "АСТ IFCC, 4×40 мл", 640, 3460), ("K", "Калій ISE, рідина-реагент", 1000, 5400), ("NA", "Натрій ISE, рідина-реагент", 1000, 5400), ("CL", "Хлориди ISE", 1000, 4100),
        ("CA", "Кальцій арсеназо III, 4×25 мл", 500, 2240), ("BIL_TOT", "Білірубін загальний DPD, 4×40 мл", 640, 3010), ("PROT_TOT", "Загальний білок біуретовий, 4×50 мл", 800, 1980),
        ("ALB", "Альбумін БКЗ, 4×50 мл", 800, 1720), ("AMYL", "Альфа-амілаза CNPG3, 4×20 мл", 320, 4380), ("CRP", "С-реактивний білок турбідиметричний, 2×40 мл", 400, 6820),
        ("LACTATE", "Лактат, 4×20 мл", 300, 5960), ("TROP_I", "Тропонін I хемілюмінесцентний, 100 тестів", 100, 14300), ("TSH", "ТТГ хемілюмінесцентний, 100 тестів", 100, 6480),
        ("FT4", "Вільний Т4 хемілюмінесцентний, 100 тестів", 100, 6650), ("PT", "Тромбопластин (ПЧ/МНВ), 10×4 мл", 400, 5200), ("INR", "Тромбопластин для МНВ (той самий набір)", 400, 0),
        ("APTT", "АЧТЧ-реагент, 10×4 мл", 400, 4360), ("FIBRINOGEN", "Фібриноген за Клауссом, 6×2 мл", 240, 5780),
        ("WBC", "Лізуючий реагент WBC/DIFF, 500 мл", 1000, 9800), ("HGB", "Лізуючий реагент HGB, 500 мл", 1000, 4100), ("RBC", "Розчинник (дилюент), 20 л", 1600, 3900),
        ("PLT", "Розчинник PLT (той самий дилюент)", 1600, 0), ("HCT", "Розчинник HCT (той самий дилюент)", 1600, 0), ("URIC", "Сечова кислота, 4×40 мл", 640, 2890), ("GGT", "ГГТ, 4×20 мл", 320, 3240),
        ("ALP", "Лужна фосфатаза, 4×20 мл", 320, 3120)
    };

    private async Task SeedStockAsync()
    {
        var known = (await _db.Tests.AsNoTracking().Select(t => t.Code).ToListAsync()).ToHashSet();
        var codes = Reagents.Where(r => known.Contains(r.Test)).ToList();
        if (codes.Count == 0) return;
        var start = Local(Days + 5, 9);
        var items = new Dictionary<string, LabStockItem>();
        // позиції, які вже є в організації (напр. CAL-BIO з DemoReferenceSeeder на тому ж старті), беремо наявні — інакше
        // унікальний індекс (tenant_id, code) відкочує всю транзакцію BI-історії
        var tenantId = _db.CurrentTenantId;
        var present = (await _db.StockItems.ToListAsync()).ToDictionary(x => x.Code, StringComparer.Ordinal);
        foreach (var local in _db.StockItems.Local.Where(x => string.IsNullOrEmpty(x.TenantId) || x.TenantId == tenantId))
            present.TryAdd(local.Code, local);
        LabStockItem Item(string code, string name, string category, string unit, int pack, decimal price)
        {
            if (items.TryGetValue(code, out var it)) return it;
            if (present.TryGetValue(code, out it)) { items[code] = it; return it; }
            it = new LabStockItem { Code = code, Name = name, Category = category, Unit = unit, PackSize = pack, PackPrice = price, Supplier = "За договором Prozorro" };
            _db.StockItems.Add(it); items[code] = it; return it;
        }
        var existing = (await _db.CostNorms.AsNoTracking().Select(n => n.TestCode).ToListAsync()).ToHashSet();
        var controlBio = Item("QC-BIO-2L", "Контроль біохімічний, 2 рівні, 10×5 мл", StockCategories.Control, "мл", 50, 7400);
        var controlHem = Item("QC-HEM-3L", "Контроль гематологічний, 3 рівні, 3×3 мл", StockCategories.Control, "мл", 9, 6900);
        var controlImm = Item("QC-IMM-3L", "Контроль імунохімічний, 3 рівні, 6×5 мл", StockCategories.Control, "мл", 30, 9100);
        var controlCoag = Item("QC-COAG-2L", "Контроль коагулологічний, 2 рівні, 10×1 мл", StockCategories.Control, "мл", 10, 3600);
        var calBio = Item("CAL-BIO", "Калібратор мультибіохімічний, 10×3 мл", StockCategories.Calibrator, "мл", 30, 5200);
        var calImm = Item("CAL-IMM", "Калібратор імунохімічний, 2×2 мл", StockCategories.Calibrator, "мл", 4, 4300);
        var hem = new[] { "WBC", "HGB", "RBC", "PLT", "HCT" }; var imm = new[] { "TROP_I", "TSH", "FT4" }; var coag = new[] { "PT", "INR", "APTT", "FIBRINOGEN" };
        var norms = new List<LabCostNorm>();
        foreach (var r in codes)
        {
            if (existing.Contains(r.Test)) continue;
            var reagentCode = r.PackPrice == 0 ? (r.Test is "INR" ? "R-PT" : "R-RBC") : $"R-{r.Test}";
            var reagent = Item(reagentCode, r.PackPrice == 0 ? Reagents.First(x => $"R-{x.Test}" == reagentCode).Name : r.Name, StockCategories.Reagent, "тест", r.TestsPerPack, r.PackPrice == 0 ? Reagents.First(x => $"R-{x.Test}" == reagentCode).PackPrice : r.PackPrice);
            norms.Add(new LabCostNorm { TestCode = r.Test, ItemId = reagent.Id, QtyPerTest = 1 });
            var (control, controlQty) = hem.Contains(r.Test) ? (controlHem, 0.1m) : imm.Contains(r.Test) ? (controlImm, 0.15m) : coag.Contains(r.Test) ? (controlCoag, 0.1m) : (controlBio, 0.02m);
            norms.Add(new LabCostNorm { TestCode = r.Test, ItemId = control.Id, QtyPerTest = controlQty, Note = "На постановку контролю" });
            if (!hem.Contains(r.Test) && !coag.Contains(r.Test))
                norms.Add(new LabCostNorm { TestCode = r.Test, ItemId = (imm.Contains(r.Test) ? calImm : calBio).Id, QtyPerTest = imm.Contains(r.Test) ? 0.1m : 0.03m, Note = "На калібрування" });
        }
        _db.CostNorms.AddRange(norms);
        await _db.SaveChangesAsync();

        // нормативна витрата за тижнями → щотижневе списання з перевитратою 3–8 % і поодинокими списаннями (прострочення, брак)
        var from = Local(Days, 0);
        var end = DateTime.UtcNow;
        var testCodes = norms.Select(n => n.TestCode).Distinct().ToList();
        var resultRows = await _db.Results.AsNoTracking().Where(r => r.EnteredAt >= from && r.EnteredAt < end && testCodes.Contains(r.OrderTest!.TestCode)).Select(r => new { r.EnteredAt, r.OrderTest!.TestCode, r.OrderTest.RerunCount }).ToListAsync();
        var qcRows = await _db.QcResults.AsNoTracking().Where(q => q.RunAt >= from && q.RunAt < end && testCodes.Contains(q.TestCode)).Select(q => new { q.RunAt, q.TestCode }).ToListAsync();
        var calRows = await _db.Calibrations.AsNoTracking().Where(c => c.PerformedAt >= from && c.PerformedAt < end && c.TestCode != null && testCodes.Contains(c.TestCode)).Select(c => new { c.PerformedAt, TestCode = c.TestCode! }).ToListAsync();
        var itemById = items.Values.ToDictionary(i => i.Id);
        var receipts = new Dictionary<string, decimal>();
        for (var w = 0; w * 7 < Days; w++)
        {
            var ws = from.AddDays(w * 7); var we = ws.AddDays(7);
            var weekly = new Dictionary<string, decimal>();
            foreach (var n in norms)
            {
                var v = new TestVolume(resultRows.Count(r => r.TestCode == n.TestCode && r.EnteredAt >= ws && r.EnteredAt < we), resultRows.Where(r => r.TestCode == n.TestCode && r.EnteredAt >= ws && r.EnteredAt < we).Sum(r => r.RerunCount),
                    qcRows.Count(q => q.TestCode == n.TestCode && q.RunAt >= ws && q.RunAt < we), calRows.Count(c => c.TestCode == n.TestCode && c.PerformedAt >= ws && c.PerformedAt < we));
                var qty = TestCostCalculator.NormativeQty(new CostNormLine(n.ItemId, itemById[n.ItemId].Category, n.QtyPerTest, 0), v);
                weekly[n.ItemId] = weekly.GetValueOrDefault(n.ItemId) + qty;
            }
            foreach (var (itemId, normQty) in weekly.Where(x => x.Value > 0))
            {
                var item = itemById[itemId];
                var factor = 1.0m + (decimal)(0.02 + _rnd.NextDouble() * 0.06);
                var qty = Math.Round(normQty * factor, item.Unit == "тест" ? 0 : 2);
                receipts[itemId] = receipts.GetValueOrDefault(itemId) + qty;
                _db.StockMovements.Add(new LabStockMovement
                {
                    ItemId = itemId, Kind = StockMovementKinds.WriteOff, Qty = -qty, UnitValue = item.PackSize > 0 ? Math.Round(item.PackPrice / item.PackSize, 6) : item.PackPrice,
                    DocumentNumber = $"АКТ-{ws.ToLab(Kyiv):yyMMdd}", Reason = "TEST", At = we.AddHours(-6) > end ? end.AddMinutes(-5) : we.AddHours(-6), ActorId = DemoDataSeeder.Technician
                });
            }
        }
        foreach (var it in items.Values.Where(i => i.Category == StockCategories.Reagent).Take(3))
        {
            var lost = Math.Max(10, it.PackSize / 10);
            receipts[it.Id] = receipts.GetValueOrDefault(it.Id) + lost;
            _db.StockMovements.Add(new LabStockMovement { ItemId = it.Id, Kind = StockMovementKinds.WriteOff, Qty = -lost, UnitValue = Math.Round(it.PackPrice / Math.Max(1, it.PackSize), 6), DocumentNumber = "АКТ-СПИС-01", Reason = "EXPIRED", At = Local(30 + _rnd.Next(30), 12), ActorId = DemoDataSeeder.LabHead });
        }
        foreach (var it in items.Values)
        {
            var need = receipts.GetValueOrDefault(it.Id);
            var packs = Math.Max(1, (int)Math.Ceiling((need * 1.25m) / Math.Max(1, it.PackSize)));
            _db.StockMovements.Add(new LabStockMovement
            {
                ItemId = it.Id, Kind = StockMovementKinds.Receipt, Qty = packs * Math.Max(1, it.PackSize), UnitValue = Math.Round(it.PackPrice / Math.Max(1, it.PackSize), 6), LotNumber = $"L{_rnd.Next(10000, 99999)}",
                ExpiryDate = DateTime.UtcNow.Date.AddMonths(10), DocumentNumber = $"ПН-{_rnd.Next(1000, 9999)}", At = start, ActorId = DemoDataSeeder.Technician
            });
        }
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
    }
}
