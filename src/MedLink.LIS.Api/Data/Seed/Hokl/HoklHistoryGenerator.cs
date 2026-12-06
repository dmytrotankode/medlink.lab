// =============================================================================
// Генератор історії ХОКЛ: пацієнти (вигадані), замовлення за N діб з добовим профілем (пік 08–11, вихідні менше),
// розподіл за відділеннями й районними лікарнями, CITO переважно з приймального й реанімацій, проби з браком і порушенням
// температури, результати з нормами/відхиленнями/критичними, автоверифікація, критичні дзвінки з read-back, нарахування районам,
// посіви з ізолятами й антибіотикограмою. Записи пишуться пакетами напряму (ті самі сутності, що створюють сервіси ЛІС).
// =============================================================================
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public sealed class HoklHistoryGenerator
{
    private static readonly double[] HourWeights = { 2, 1.5, 1.2, 1, 1, 1.5, 4, 9, 14, 15, 13, 10, 8, 7, 7, 6, 5, 4, 4, 3.5, 3, 3, 2.5, 2.2 };

    /// <summary>Погодинний профіль направлень (за місцевим часом) — для розрахунку очікуваного обсягу доби під час прокрутки стенду.</summary>
    public static IReadOnlyList<double> HourProfile => HourWeights;

    private readonly LisDbContext _db;
    private readonly int _days, _perDay;
    private readonly Random _r;
    private readonly DateTime _now;
    private readonly TimeZoneInfo _tz = LabClock.Zone(null);

    private Dictionary<string, LabTestDefinition> _tests = new();
    private Dictionary<string, string> _profiles = new(), _analyzers = new(), _divisions = new();
    private Dictionary<string, HoklPanel> _panels = new();
    private List<OrdPatient> _patients = new();
    private List<LabPayer> _districts = new();
    private Dictionary<string, int> _organisms = new(), _antibiotics = new();
    private string? _doctor, _tech, _admin, _bact;
    private readonly HashSet<string> _barcodes = new();
    private readonly Dictionary<string, int> _monthSeq = new();
    private int _orders;

    public HoklHistoryGenerator(LisDbContext db, int days, int perDay, int seed, DateTime now)
    {
        _db = db; _days = days; _perDay = perDay; _r = new Random(seed); _now = now;
    }

    private double U(double a, double b) => a + _r.NextDouble() * (b - a);
    private bool Chance(double p) => _r.NextDouble() < p;
    private double Gauss() { var u1 = 1 - _r.NextDouble(); var u2 = _r.NextDouble(); return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2); }

    private T Pick<T>(IReadOnlyList<T> items, Func<T, double> weight)
    {
        var sum = 0.0; foreach (var x in items) sum += weight(x);
        var t = _r.NextDouble() * sum;
        foreach (var x in items) { t -= weight(x); if (t <= 0) return x; }
        return items[^1];
    }

    public async Task<int> RunAsync()
    {
        var detect = _db.ChangeTracker.AutoDetectChangesEnabled;
        _db.ChangeTracker.AutoDetectChangesEnabled = false;
        try
        {
            await LoadAsync();
            await MakePatientsAsync(Math.Max(200, _days * _perDay / 4));
            await GenerateAsync();
            return _orders;
        }
        finally { _db.ChangeTracker.AutoDetectChangesEnabled = detect; _db.ChangeTracker.Clear(); }
    }

    /// <summary>
    /// «Жива» зміна для запису роликів: свіжі направлення за останні години (частина ще в роботі), серед них задана кількість термінових (CITO)
    /// зі свіжими термінами. Додається до наявної історії: пацієнти й нумерація продовжуються, штрихкоди не повторюються.
    /// </summary>
    public async Task<int> AddLiveAsync(int routine, int cito, int withinMinutes)
    {
        var detect = _db.ChangeTracker.AutoDetectChangesEnabled;
        _db.ChangeTracker.AutoDetectChangesEnabled = false;
        try
        {
            await LoadAsync();
            _patients = await _db.Patients.AsNoTracking().Where(p => p.Caption != null && !p.Caption.StartsWith("Невідом")).OrderBy(p => p.Id).Take(800).ToListAsync();
            if (_patients.Count == 0) return 0;
            foreach (var at in new[] { _now, _now.AddMinutes(-withinMinutes) })
            {
                var ym = at.ToLab(_tz).ToString("yyMM");
                if (_monthSeq.ContainsKey(ym)) continue;
                var last = await _db.Orders.AsNoTracking().Where(o => o.OrderNumber.StartsWith("K" + ym + "-")).Select(o => o.OrderNumber).OrderByDescending(n => n).FirstOrDefaultAsync();
                _monthSeq[ym] = last != null && int.TryParse(last[(last.IndexOf('-') + 1)..], out var n) ? n : 0;
            }
            var batch = new List<LabOrder>(); var panics = new List<LabPanicCall>(); var cultures = new List<LabCultureOrder>();
            for (var i = 0; i < cito; i++) { var o = BuildOrder(_now.AddMinutes(-U(3, 22)), panics, cultures, true); if (o != null) batch.Add(o); }
            for (var i = 0; i < routine; i++) { var o = BuildOrder(_now.AddMinutes(-U(12, withinMinutes)), panics, cultures, false); if (o != null) batch.Add(o); }
            await FlushAsync(batch, panics, cultures);
            return _orders;
        }
        finally { _db.ChangeTracker.AutoDetectChangesEnabled = detect; _db.ChangeTracker.Clear(); }
    }

    /// <summary>
    /// Прокрутка стенду вперед: дозаповнення місцевої доби dayLocal (пропущений день історії або сьогоднішня доба до моменту untilUtc) на count
    /// направлень з добовим профілем. Стан кожного направлення рахується відносно моменту генератора (_now): давні — видані, свіжі — в роботі.
    /// Пацієнти — наявні картки організації і newPatients нових; нумерація місяця продовжується, штрихкоди не повторюються.
    /// </summary>
    public async Task<int> AddDayAsync(DateTime dayLocal, int count, DateTime untilUtc, int newPatients)
    {
        if (count <= 0) return 0;
        var detect = _db.ChangeTracker.AutoDetectChangesEnabled;
        _db.ChangeTracker.AutoDetectChangesEnabled = false;
        try
        {
            await LoadAsync();
            var existing = await _db.Patients.AsNoTracking().Where(p => p.Caption != null && !p.Caption.StartsWith("Невідом")).OrderBy(p => p.Id).Take(800).ToListAsync();
            if (newPatients > 0) await MakePatientsAsync(newPatients); else _patients = new();
            _patients.AddRange(existing);
            if (_patients.Count == 0) return 0;
            var day = dayLocal.Date;
            var ym = day.ToString("yyMM");
            var last = await _db.Orders.AsNoTracking().Where(o => o.OrderNumber.StartsWith("K" + ym + "-")).Select(o => o.OrderNumber).OrderByDescending(n => n).FirstOrDefaultAsync();
            _monthSeq[ym] = last != null && int.TryParse(last[(last.IndexOf('-') + 1)..], out var n) ? n : 0;
            var limit = untilUtc < _now ? untilUtc : _now;
            var hours = Enumerable.Range(0, 24).Where(h => LocalToUtc(day.AddHours(h)) < limit.AddMinutes(-2)).ToList();
            if (hours.Count == 0) return 0;
            var batch = new List<LabOrder>(); var panics = new List<LabPanicCall>(); var cultures = new List<LabCultureOrder>();
            for (var i = 0; i < count; i++)
            {
                DateTime t0 = default;
                for (var attempt = 0; attempt < 20; attempt++)
                {
                    var hour = Pick(hours, h => HourWeights[h]);
                    t0 = LocalToUtc(day.AddHours(hour).AddMinutes(_r.Next(60)).AddSeconds(_r.Next(60)));
                    if (t0 <= limit.AddMinutes(-2)) break;
                }
                if (t0 > limit.AddMinutes(-2)) continue;
                var order = BuildOrder(t0, panics, cultures);
                if (order != null) batch.Add(order);
                if (batch.Count >= 250) await FlushAsync(batch, panics, cultures);
            }
            await FlushAsync(batch, panics, cultures);
            return _orders;
        }
        finally { _db.ChangeTracker.AutoDetectChangesEnabled = detect; _db.ChangeTracker.Clear(); }
    }

    private async Task LoadAsync()
    {
        _tests = (await _db.Tests.AsNoTracking().ToListAsync()).ToDictionary(t => t.Code, StringComparer.OrdinalIgnoreCase);
        _profiles = await _db.Profiles.AsNoTracking().ToDictionaryAsync(p => p.Code, p => p.Id);
        _analyzers = await _db.Analyzers.AsNoTracking().ToDictionaryAsync(a => a.Code, a => a.Id);
        _divisions = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Code, d => d.Id);
        _districts = await _db.Payers.AsNoTracking().Where(p => p.Kind == PayerKinds.Clinic && (p.Code.StartsWith("RL-") || p.Code.StartsWith("CK-"))).OrderBy(p => p.Code).ToListAsync();
        _organisms = await _db.Organisms.AsNoTracking().ToDictionaryAsync(o => o.Code, o => o.Id);
        _antibiotics = await _db.Antibiotics.AsNoTracking().ToDictionaryAsync(a => a.Code, a => a.Id);
        _panels = HoklData.Panels.Where(p => p.Tests.Any(_tests.ContainsKey)).ToDictionary(p => p.Code);
        _doctor = HoklDemoSeeder.EmployeeId("doctor1"); _tech = HoklDemoSeeder.EmployeeId("tech2"); _admin = HoklDemoSeeder.EmployeeId("admin"); _bact = HoklDemoSeeder.EmployeeId("bact");
        _barcodes.UnionWith(await _db.Samples.AsNoTracking().Select(s => s.Barcode).ToListAsync());
    }

    private async Task MakePatientsAsync(int n)
    {
        var made = new List<OrdPatient>();
        for (var i = 0; i < n; i++)
        {
            var female = Chance(0.52);
            var last = HoklData.MaleLast[_r.Next(HoklData.MaleLast.Length)];
            if (female) last = last.EndsWith("ий") ? last[..^2] + "а" : last.EndsWith("ов") || last.EndsWith("ев") || last.EndsWith("ін") || last.EndsWith("ин") ? last + "а" : last;
            var first = female ? HoklData.FemaleFirst[_r.Next(HoklData.FemaleFirst.Length)] : HoklData.MaleFirst[_r.Next(HoklData.MaleFirst.Length)];
            var pat = HoklData.Patronymic[_r.Next(HoklData.Patronymic.Length)];
            var middle = female ? pat + (pat.EndsWith("і") ? "ївна" : "івна") : pat + (pat.EndsWith("і") ? "йович" : "ович");
            var age = Math.Clamp((int)(55 + 18 * Gauss()), 0, 95);
            var p = new OrdPatient
            {
                LastName = last, Name = first, MiddleName = middle, Sex = female ? "female" : "male",
                Birthday = new DateTime(_now.Year - age, 1 + _r.Next(12), 1 + _r.Next(28), 0, 0, 0, DateTimeKind.Utc)
            };
            p.Caption = CmnPerson.BuildCaption(p.LastName, p.Name, p.MiddleName);
            made.Add(p);
        }
        foreach (var chunk in made.Chunk(500)) { _db.Patients.AddRange(chunk); await SaveAsync(); }
        _patients = made;
    }

    private async Task SaveAsync()
    {
        _db.ChangeTracker.DetectChanges();
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
    }

    private string NextBarcode()
    {
        while (true)
        {
            var code = "9" + _r.Next(100_000_000, 999_999_999).ToString();
            if (_barcodes.Add(code)) return code;
        }
    }

    private DateTime LocalToUtc(DateTime local)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (_tz.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, _tz);
    }

    private async Task GenerateAsync()
    {
        var todayLocal = _now.ToLab(_tz).Date;
        var batch = new List<LabOrder>();
        var panics = new List<LabPanicCall>();
        var cultures = new List<LabCultureOrder>();
        for (var d = _days - 1; d >= 0; d--)
        {
            var day = todayLocal.AddDays(-d);
            var weekend = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            var count = (int)Math.Round(_perDay * (weekend ? 0.55 : 1.08) * U(0.92, 1.08));
            for (var i = 0; i < count; i++)
            {
                var hour = Pick(Enumerable.Range(0, 24).ToList(), h => HourWeights[h]);
                var t0 = LocalToUtc(day.AddHours(hour).AddMinutes(_r.Next(60)).AddSeconds(_r.Next(60)));
                if (t0 > _now.AddMinutes(-2)) continue;
                var order = BuildOrder(t0, panics, cultures);
                if (order != null) batch.Add(order);
                if (batch.Count >= 250) await FlushAsync(batch, panics, cultures);
            }
        }
        await FlushAsync(batch, panics, cultures);
    }

    private async Task FlushAsync(List<LabOrder> orders, List<LabPanicCall> panics, List<LabCultureOrder> cultures)
    {
        if (orders.Count > 0)
        {
            _db.Orders.AddRange(orders);
            await SaveAsync();
        }
        if (panics.Count > 0) { _db.PanicCalls.AddRange(panics); await SaveAsync(); }
        if (cultures.Count > 0) { _db.Cultures.AddRange(cultures); await SaveAsync(); }
        orders.Clear(); panics.Clear(); cultures.Clear();
    }

    private LabOrder? BuildOrder(DateTime t0, List<LabPanicCall> panics, List<LabCultureOrder> cultures, bool? forceCito = null)
    {
        var district = forceCito != true && _districts.Count > 0 && t0.ToLab(_tz).Hour is >= 7 and <= 16 && Chance(HoklData.DistrictShare * 2) ? Pick(HoklData.AllClients, x => x.Weight) : null;
        var payer = district == null ? null : _districts.FirstOrDefault(p => p.Code == district.Code);
        var dept = district != null ? null : forceCito == true ? Pick(HoklData.Departments.Where(d => d.CitoShare >= 0.15).ToList(), x => x.Weight) : Pick(HoklData.Departments, x => x.Weight);
        var deptCode = dept?.Code ?? HoklData.Reception;
        var cito = forceCito ?? (dept != null ? Chance(dept.CitoShare) : Chance(0.03));
        var severity = dept?.Severity ?? 1.0;
        var urgentDept = dept != null && HoklData.UrgentDepartments.Contains(dept.Code);

        var panelCodes = dept?.Panels ?? new[] { "CBC", "BIO", "COAG", "LIPID", "THYR", "URINE", "CRP" };
        var k = cito ? 2 + _r.Next(3) : 1 + _r.Next(3);
        var chosen = new List<HoklPanel>();
        for (var i = 0; i < k * 3 && chosen.Count < k; i++)
        {
            var code = panelCodes[Math.Min(panelCodes.Length - 1, (int)(Math.Abs(Gauss()) * panelCodes.Length / 2.2))];
            if (_panels.TryGetValue(code, out var p) && !chosen.Contains(p)) chosen.Add(p);
        }
        if (chosen.Count == 0) return null;

        var patient = _patients[_r.Next(_patients.Count)];
        var ym = t0.ToLab(_tz).ToString("yyMM"); _monthSeq[ym] = _monthSeq.GetValueOrDefault(ym) + 1;
        var order = new LabOrder
        {
            OrderNumber = $"K{ym}-{_monthSeq[ym]:D6}", PatientId = patient.Id, OrderDatetime = t0, IsUrgentCito = cito, CreatedById = _admin, CreatedOn = t0,
            DepartmentId = _divisions.GetValueOrDefault(deptCode), RequestingDepartmentName = dept?.Name, ReferralType = district != null ? ReferralTypes.ExternalClinic : ReferralTypes.Internal,
            ReferralContext = dept is { Inpatient: true } ? ReferralContexts.Inpatient : ReferralContexts.Ambulatory, EhealthStatus = "NOT_SENT",
            PayerId = payer?.Id, ReferrerOrganizationName = payer?.OrganizationName, ReferrerNumber = district == null ? null : $"{district.Code[3..]}-{_r.Next(1000, 9999)}",
            ReferrerDoctorName = district != null ? (HoklData.IsCommercial(district.Code) ? "Лікар клініки-замовника" : "Лікар районної лікарні") : null
        };
        _orders++;

        // хронологія
        DateTime collected, received;
        if (district != null) { collected = t0.AddMinutes(U(10, 40)); received = collected.AddMinutes(U(district.DeliveryMinMinutes, district.DeliveryMaxMinutes)); }
        else if (cito) { collected = t0.AddMinutes(U(2, 9)); received = collected.AddMinutes(urgentDept ? U(2, 8) : U(6, 18)); }
        else if (dept is { Inpatient: false }) { collected = t0.AddMinutes(U(5, 30)); received = collected.AddMinutes(U(15, 60)); }
        else { collected = t0.AddMinutes(U(15, 120)); received = collected.AddMinutes(U(20, 70)); }

        var samples = new Dictionary<int, LabOrderSample>();
        var display = 0;
        var tatHours = 1;
        var cancelled = Chance(0.008);
        foreach (var panel in chosen)
        {
            var profileId = panel.ProfileCode == null ? null : _profiles.GetValueOrDefault(panel.ProfileCode);
            var analyzerCode = panel.Analyzer == "URGENT" ? (urgentDept ? (dept!.Code is "ICU-S" or "ICU-N" ? "OKL-ABL800-ICU" : "OKL-ABL800-URG") : "OKL-COBAS-C303") : panel.Analyzer;
            var analyzerId = string.IsNullOrEmpty(analyzerCode) ? null : _analyzers.GetValueOrDefault(analyzerCode);
            foreach (var code in panel.Tests)
            {
                if (!_tests.TryGetValue(code, out var def)) continue;
                var tube = def.TubeTypeId ?? 0;
                if (!samples.TryGetValue(tube, out var sample))
                {
                    sample = new LabOrderSample
                    {
                        OrderId = order.Id, Barcode = NextBarcode(), TubeTypeId = tube, BiomaterialTypeId = def.BiomaterialTypeId, GroupNumb = samples.Count + 1, LabSectionId = def.LabSectionId,
                        Status = SampleStatuses.Pending, VolumeMl = Math.Round(U(1.5, 4.5), 1), CreatedOn = t0
                    };
                    if (!cancelled && collected <= _now)
                    {
                        sample.Status = SampleStatuses.Collected; sample.CollectedAt = collected; sample.CollectedById = HoklDemoSeeder.EmployeeId("nurse");
                        if (received <= _now)
                        {
                            sample.Status = SampleStatuses.Received; sample.ReceivedAt = received; sample.ReceivedById = _tech;
                            if (district != null && Chance(0.025)) { sample.IsColdChainViolated = true; sample.ReceiptTemperatureC = Math.Round(U(9, 14), 1); sample.ColdChainNote = "Температура в контейнері вище норми"; }
                            if (Chance(district != null ? 0.03 : 0.015) || sample.IsColdChainViolated && Chance(0.5))
                            {
                                var rc = sample.IsColdChainViolated ? "COLD_CHAIN" : Pick(HoklData.RejectCodes, c => HoklData.RejectWeights[Array.IndexOf(HoklData.RejectCodes, c)]);
                                sample.Status = SampleStatuses.Rejected; sample.RejectReasonCode = rc;
                                sample.RejectReason = rc == "COLD_CHAIN" ? "Порушення температурного режиму транспортування" : HoklData.RejectText[rc];
                                sample.IsHemolyzed = rc == "HEMOLYSIS"; sample.IsClotted = rc == "CLOT"; sample.IsLipemic = rc == "LIPEMIA"; sample.IsInsufficientVolume = rc == "INSUFFICIENT_VOLUME";
                            }
                        }
                    }
                    samples[tube] = sample;
                }
                var test = new LabOrderTest
                {
                    OrderId = order.Id, SampleId = sample.Id, ProfileId = profileId, TestId = def.Id, TestCode = def.Code, TestName = def.Name, Status = OrderTestStatuses.Pending,
                    AssignedAnalyzerId = analyzerId, RoutingStatus = analyzerId == null ? "MANUAL" : "ROUTED", RoutedBy = "AUTO", EnqueuedOn = t0, DisplayOrder = ++display, CreatedOn = t0
                };
                order.Tests.Add(test);
                if (cancelled || sample.ReceivedAt == null) continue;
                if (sample.Status == SampleStatuses.Rejected) { test.Status = OrderTestStatuses.Rejected; test.RejectReason = sample.RejectReason; continue; }
                var slow = panel.Code is "LIPID" or "THYR";
                var resAt = received.AddMinutes(analyzerCode.StartsWith("OKL-ABL800") ? U(2, 8) : cito ? U(12, 40) : slow ? U(120, 420) : U(40, 200));
                tatHours = Math.Max(tatHours, slow ? 8 : 4);
                if (resAt > _now) { test.Status = OrderTestStatuses.InAnalysis; test.AnalysisStartedAt = received.AddMinutes(2); continue; }
                var res = MakeResult(test, def, analyzerId, resAt, severity);
                test.Result = res; test.AnalysisStartedAt = resAt.AddMinutes(-U(2, 10));
                var verifyAt = resAt.AddMinutes(cito ? U(2, 10) : U(8, 75));
                var critical = ResultFlags.IsCritical(res.Flag);
                var review = critical ? Chance(0.08) : Chance(0.01);
                if (verifyAt > _now || review) { test.Status = review ? OrderTestStatuses.NeedsReview : OrderTestStatuses.Resulted; continue; }
                var auto = analyzerId != null && !critical && res.Flag is ResultFlags.Normal && Chance(0.82);
                res.IsAutoVerified = auto; res.VerifiedAt = auto ? resAt.AddMinutes(1) : verifyAt; res.VerifiedById = auto ? null : _doctor;
                test.Status = auto ? OrderTestStatuses.AutoVerified : OrderTestStatuses.Verified;
                if (critical)
                    panics.Add(new LabPanicCall
                    {
                        ResultId = res.Id, OrderId = order.Id, PatientName = patient.Caption ?? "", TestCode = def.Code, Value = Fmt(res.NumericValue),
                        DoctorNotifiedName = dept != null ? "Черговий лікар: " + dept.Name : "Лікар районної лікарні", Phone = "внутр. " + _r.Next(200, 699), Department = dept?.Name ?? payer?.Name,
                        ReadbackConfirmed = Chance(0.95), NotifiedById = _doctor ?? "", NotifiedAt = res.VerifiedAt.Value.AddMinutes(U(1, cito ? 8 : 20)), CreatedOn = res.VerifiedAt.Value,
                        Comments = "Повідомлено телефоном, значення продиктовано і повторено"
                    });
            }
        }
        foreach (var s in samples.Values) order.Samples.Add(s);

        // посів з антибіотикограмою (реанімації, хірургія, травма, район)
        if (!cancelled && (dept?.Severity >= 1.2 || district != null) && Chance(0.05 * (dept?.Severity ?? 1)) && received <= _now) AddCulture(order, dept?.Code, received, cultures);

        var live = order.Tests.Where(t => t.Status != OrderTestStatuses.Rejected).ToList();
        if (cancelled) { order.Status = OrderStatuses.Cancelled; order.CancelReason = "Направлення скасовано лікарем"; order.CancelReasonCode = "DOCTOR_CANCELLED"; }
        else if (live.Count == 0) order.Status = OrderStatuses.Rejected;
        else if (live.All(t => OrderTestStatuses.VerifiedAny.Contains(t.Status)))
        {
            var last = live.Max(t => t.Result!.VerifiedAt!.Value);
            order.Status = OrderStatuses.Completed; order.CompletedAt = last;
            var rel = last.AddMinutes(cito ? U(1, 6) : U(5, 90));
            if (rel <= _now) { order.Status = OrderStatuses.Released; order.ReleasedAt = rel; order.ReleasedById = _doctor; foreach (var t in live) t.ReleasedAt = rel; }
        }
        else if (live.Any(t => t.Result != null)) order.Status = live.Any(t => OrderTestStatuses.VerifiedAny.Contains(t.Status)) ? OrderStatuses.PartiallyCompleted : OrderStatuses.InProgress;
        else if (order.Samples.Any(s => s.Status == SampleStatuses.Received)) order.Status = OrderStatuses.Received;
        else if (order.Samples.Any(s => s.Status == SampleStatuses.Collected)) order.Status = OrderStatuses.Collected;
        else order.Status = OrderStatuses.New;
        order.SlaDueAt = t0.AddMinutes(cito ? 45 : tatHours * 60);

        var price = chosen.Sum(p => HoklData.ClientPrice(p.Price, payer?.Code));
        order.TotalPrice = price;
        if (payer != null && order.Status != OrderStatuses.Cancelled)
        {
            order.PayerAmount = price;
            foreach (var p in chosen)
                order.Charges.Add(new LabOrderCharge
                {
                    OrderId = order.Id, ProfileId = p.ProfileCode == null ? null : _profiles.GetValueOrDefault(p.ProfileCode), TestId = p.ProfileCode == null && _tests.TryGetValue(p.Tests[0], out var td) ? td.Id : null,
                    Code = p.ProfileCode ?? p.Tests[0], Name = p.Name, PayerId = payer.Id, PayerKind = PayerKinds.Clinic, PriceListId = payer.PriceListId, Amount = HoklData.ClientPrice(p.Price, payer.Code), PayerAmount = HoklData.ClientPrice(p.Price, payer.Code), CreatedOn = t0
                });
        }
        return order;
    }

    private static string Fmt(double? v) => v?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";

    private LabTestResult MakeResult(LabOrderTest test, LabTestDefinition def, string? analyzerId, DateTime at, double severity)
    {
        var res = new LabTestResult
        {
            OrderTestId = test.Id, Unit = def.Unit, AnalyzerId = analyzerId, EnteredAt = at, MeasuredAt = at.AddMinutes(-1), EnteredById = analyzerId == null ? _tech : null,
            Flag = ResultFlags.None, CreatedOn = at, ReferenceDisplay = ""
        };
        if (def.ResultType != "NUMERIC" || !HoklData.Norms.TryGetValue(def.Code, out var n))
        {
            var opts = def.DropdownOptions;
            res.StringValue = def.Code switch
            {
                "BLOOD_ABO" => Pick(new[] { "0 (I)", "A (II)", "B (III)", "AB (IV)" }, x => x switch { "0 (I)" => 33, "A (II)" => 38, "B (III)" => 21, _ => 8 }),
                "RH_FACTOR" => Chance(0.85) ? "Rh+ (позитивний)" : "Rh- (негативний)",
                _ => opts.Count > 0 ? (Chance(0.85) ? opts[0] : opts[_r.Next(opts.Count)]) : "не виявлено"
            };
            return res;
        }
        res.NormLow = n.Low; res.NormHigh = n.High; res.CritLow = n.CritLow; res.CritHigh = n.CritHigh;
        res.ReferenceDisplay = $"{n.Low.ToString(System.Globalization.CultureInfo.InvariantCulture)}–{n.High.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        var range = Math.Max(n.High - n.Low, Math.Abs(n.High) * 0.05 + 0.01);
        var u = _r.NextDouble();
        var pNormal = Math.Clamp(0.78 - 0.12 * (severity - 1), 0.5, 0.85);
        var pCrit = 0.004 * severity * severity;
        double v;
        if (u < pNormal) v = n.Low + range * Math.Clamp(0.5 + 0.2 * Gauss(), 0.03, 0.97);
        else if (u < pNormal + pCrit && (n.CritHigh.HasValue || n.CritLow.HasValue))
            v = n.CritHigh.HasValue && (!n.CritLow.HasValue || Chance(0.6)) ? n.CritHigh.Value + range * U(0.02, 0.4) : n.CritLow!.Value - range * U(0.01, 0.15);
        else if (Chance(0.6)) v = n.High + range * U(0.02, 0.6);
        else v = n.Low - range * U(0.02, 0.35);
        if (v < 0 && n.Low >= 0) v = Math.Abs(v) * 0.1;
        v = Math.Round(v, n.Decimals);
        res.NumericValue = v;
        res.Flag = n.CritHigh.HasValue && v >= n.CritHigh.Value ? ResultFlags.CritHigh : n.CritLow.HasValue && v <= n.CritLow.Value ? ResultFlags.CritLow
            : v > n.High ? ResultFlags.High : v < n.Low ? ResultFlags.Low : ResultFlags.Normal;
        return res;
    }

    private void AddCulture(LabOrder order, string? deptCode, DateTime received, List<LabCultureOrder> cultures)
    {
        if (!_tests.TryGetValue(HoklDemoSeeder.CultureTestCode, out var def) || _organisms.Count == 0) return;
        var tube = def.TubeTypeId ?? 0;
        var sample = new LabOrderSample
        {
            OrderId = order.Id, Barcode = NextBarcode(), TubeTypeId = tube, BiomaterialTypeId = def.BiomaterialTypeId, GroupNumb = order.Samples.Count + 1, LabSectionId = def.LabSectionId,
            Status = SampleStatuses.Received, CollectedAt = received.AddMinutes(-15), CollectedById = HoklDemoSeeder.EmployeeId("nurse"), ReceivedAt = received, ReceivedById = _tech, CreatedOn = received
        };
        order.Samples.Add(sample);
        var org = Pick(HoklData.Organisms.Where(o => _organisms.ContainsKey(o.Organism)).ToList(), o => o.Weight);
        var locus = Pick(HoklData.Loci, l => l.Weight).Locus;
        var finalAt = received.AddHours(U(40, 72));
        var test = new LabOrderTest
        {
            OrderId = order.Id, SampleId = sample.Id, TestId = def.Id, TestCode = def.Code, TestName = def.Name, Status = OrderTestStatuses.InAnalysis,
            AssignedAnalyzerId = _analyzers.GetValueOrDefault("OKL-VITEK2"), RoutingStatus = "ROUTED", RoutedBy = "AUTO", EnqueuedOn = received, DisplayOrder = order.Tests.Count + 1, CreatedOn = received
        };
        order.Tests.Add(test);
        var culture = new LabCultureOrder
        {
            OrderTestId = test.Id, OrderId = order.Id, SpecimenLocus = locus, IncubationStart = received.AddMinutes(30), IncubationHoursRecommended = 48,
            CultureMedium = locus == "Кров" ? "Флакон BACTEC" : "Кров'яний агар / MacConkey", Status = "INCUBATING", SpecimenTakenAt = received.AddMinutes(-15),
            HospitalAcquired = deptCode is "ICU-S" or "ICU-N" or "SURG" ? Chance(0.6) : Chance(0.15)
        };
        if (finalAt <= _now)
        {
            culture.Status = "COMPLETED"; culture.GrowthDetected = true; culture.GrowthIntensity = "MODERATE_2+"; culture.CfuPerMl = "10^5 КУО/мл";
            var isolate = new LabIsolate { CultureOrderId = culture.Id, IsolateNumber = 1, OrganismId = _organisms[org.Organism], QuantitativeCount = "10^5 КУО/мл", IsClinicallySignificant = true };
            foreach (var (ab, pr) in org.R)
            {
                if (!_antibiotics.TryGetValue(ab, out var abId)) continue;
                var rnd = _r.NextDouble();
                var interp = rnd < pr ? "R" : rnd < pr + 0.04 ? "I" : "S";
                isolate.Susceptibilities.Add(new LabSusceptibilityResult
                {
                    IsolateId = isolate.Id, AntibioticId = abId, Method = "MIC", Interpretation = interp, RawInterpretation = interp,
                    MicValueMgL = interp == "R" ? Math.Pow(2, _r.Next(3, 7)) : Math.Pow(2, _r.Next(-3, 1)), CreatedOn = finalAt
                });
            }
            var r = isolate.Susceptibilities.Where(s => s.Interpretation == "R").Select(s => s.AntibioticId).ToHashSet();
            var phen = new List<string>();
            if (org.Organism is "KPNE" or "ECOL" && _antibiotics.TryGetValue("CTX", out var ctx) && r.Contains(ctx)) phen.Add("ESBL");
            if (org.Organism is "KPNE" or "ECOL" && _antibiotics.TryGetValue("MEM", out var mem) && r.Contains(mem)) phen.Add("CRE");
            if (org.Organism == "ABAU" && _antibiotics.TryGetValue("MEM", out var mem2) && r.Contains(mem2)) phen.Add("CRAB");
            if (org.Organism == "SAUR" && _antibiotics.TryGetValue("FOX", out var fox) && r.Contains(fox)) phen.Add("MRSA");
            isolate.ResistancePhenotypes = phen.Count == 0 ? null : string.Join(",", phen);
            culture.Isolates.Add(isolate);
            var name = _db.Organisms.Local.FirstOrDefault(o => o.Code == org.Organism)?.LatinName ?? org.Organism;
            test.Status = OrderTestStatuses.Verified;
            test.Result = new LabTestResult
            {
                OrderTestId = test.Id, StringValue = $"Виявлено ріст 10^5 КУО/мл ({locus.ToLowerInvariant()})", Flag = ResultFlags.Abnormal, Unit = "", ReferenceDisplay = "",
                EnteredAt = finalAt, MeasuredAt = finalAt, EnteredById = _bact, VerifiedAt = finalAt.AddMinutes(U(10, 60)), VerifiedById = _bact, CreatedOn = finalAt,
                AnalyzerId = _analyzers.GetValueOrDefault("OKL-VITEK2")
            };
            if (test.Result.VerifiedAt > _now) { test.Result.VerifiedAt = null; test.Result.VerifiedById = null; test.Status = OrderTestStatuses.Resulted; }
        }
        cultures.Add(culture);
    }
}
