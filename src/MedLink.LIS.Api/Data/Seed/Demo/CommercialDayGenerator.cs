// =============================================================================
// Генератор доби комерційної КДЛ для прокрутки стенду вперед (профіль COMMERCIAL_LAB, напр. «МедЛінк КДЛ»).
// Кожне замовлення проходить справжніми сервісами ЛІС від імені «Робота стенду»: реєстрація (OrderService), забір і прийом (SampleService),
// результати й верифікація лікарем організації (ResultPipelineService), видача (OrderService), оплата в касі (FinanceCashService).
// Після кожного етапу мітки часу ставляться на реалістичний момент доби: нічні онлайн-замовлення чекають забору з 07:30,
// доставка з пункту забору 20–90 хв, аналіз 0,5–3 год, верифікація й видача — хвилини. Етап, час якого ще не настав, не виконується.
// Пацієнти: наявні картки організації і нові (вигадані імена). Частина — від клінік-партнерів організації (платник-клініка).
// =============================================================================
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Stand;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed.Demo;

public sealed record CommercialDayReport(int Orders, int Released, int Paid, int Failed, IReadOnlyList<string> Errors);

public sealed class CommercialDayGenerator
{
    /// <summary>Позначка в клінічних примітках не потрібна: замовлення робота розпізнаються за created_by_id (Робот стенду).</summary>
    private static readonly (string Code, double Weight)[] ProfileWeights =
    {
        ("PROF_CBC", 30), ("PROF_BIOCHEM_BASE", 18), ("PROF_URINE", 12), ("PROF_THYROID", 10), ("PROF_LIPID", 10), ("PROF_COAG", 6), ("PROF_ELECTROLYTES", 5), ("PROF_LIVER", 5), ("PROF_KIDNEY", 5)
    };

    private static readonly (string Code, double Weight)[] SingleTests =
    {
        ("GLU", 10), ("CRP", 8), ("HBA1C", 6), ("FERRITIN", 4), ("VITD", 4), ("PSA", 3), ("TSH", 5), ("HGB", 3)
    };

    private static readonly string[] Notes =
    {
        "Профілактичний огляд", "Контроль після лікування", "Скарги на слабкість", "Перед плановою операцією", "Контроль терапії", "Медогляд для роботи",
        "Підготовка до вакцинації", "Скринінг", "Контроль показників через місяць", "За направленням сімейного лікаря"
    };

    private readonly LisDbContext _db;
    private readonly OrderService _orders;
    private readonly SampleService _samples;
    private readonly ResultPipelineService _pipeline;
    private readonly FinanceCashService _cash;
    private readonly ICurrentEmployee _current;
    private readonly ILogger<CommercialDayGenerator> _log;
    private readonly TimeZoneInfo _tz = LabClock.Zone(null);

    private Random _r = new(1);
    private List<string> _profiles = new();
    private List<double> _profileW = new();
    private List<string> _tests = new();
    private List<double> _testW = new();
    private List<OrdPatient> _patients = new();
    private List<LabPayer> _clinics = new();
    private Dictionary<string, (double Low, double High, double? CritLow, double? CritHigh, int Decimals)> _norms = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, LabTestDefinition> _defs = new(StringComparer.OrdinalIgnoreCase);
    private string? _department;
    private OrgEmployee? _doctor;
    private OrgEmployee? _robot;

    public CommercialDayGenerator(LisDbContext db, OrderService orders, SampleService samples, ResultPipelineService pipeline, FinanceCashService cash, ICurrentEmployee current,
        ILogger<CommercialDayGenerator> log)
    {
        _db = db; _orders = orders; _samples = samples; _pipeline = pipeline; _cash = cash; _current = current; _log = log;
    }

    private double U(double a, double b) => a + _r.NextDouble() * (b - a);
    private bool Chance(double p) => _r.NextDouble() < p;

    private T Pick<T>(IReadOnlyList<T> items, IReadOnlyList<double> weights)
    {
        var t = _r.NextDouble() * weights.Sum();
        for (var i = 0; i < items.Count; i++) { t -= weights[i]; if (t <= 0) return items[i]; }
        return items[^1];
    }

    private DateTime ToUtc(DateTime local)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (_tz.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, _tz);
    }

    private async Task LoadAsync(string robotId)
    {
        var profiles = await _db.Profiles.AsNoTracking().Where(p => p.RecordState != RecordStates.Deleted).Select(p => p.Code).ToListAsync();
        var known = ProfileWeights.Where(p => profiles.Contains(p.Code)).ToList();
        if (known.Count == 0) known = profiles.OrderBy(c => c).Take(8).Select(c => (c, 5.0)).ToList();
        _profiles = known.Select(p => p.Code).ToList(); _profileW = known.Select(p => p.Item2).ToList();
        _defs = (await _db.Tests.AsNoTracking().Where(t => t.IsActive && t.RecordState != RecordStates.Deleted).ToListAsync()).ToDictionary(t => t.Code, StringComparer.OrdinalIgnoreCase);
        var singles = SingleTests.Where(t => _defs.ContainsKey(t.Code)).ToList();
        _tests = singles.Select(t => t.Code).ToList(); _testW = singles.Select(t => t.Weight).ToList();
        _norms = new(StringComparer.OrdinalIgnoreCase);
        foreach (var l in await _db.ReferenceLayers.AsNoTracking().Where(l => l.NormLow != null && l.NormHigh != null).OrderBy(l => l.PriorityOrder).ToListAsync())
            if (!_norms.ContainsKey(l.TestCode) && l.NormHigh > l.NormLow)
                _norms[l.TestCode] = (l.NormLow!.Value, l.NormHigh!.Value, l.CritLow, l.CritHigh, _defs.TryGetValue(l.TestCode, out var d) ? d.DecimalPlaces : 1);
        foreach (var (code, n) in HoklData.Norms)
            if (!_norms.ContainsKey(code)) _norms[code] = (n.Low, n.High, n.CritLow, n.CritHigh, n.Decimals);
        var temp = await MassCasualtyService.TemporaryPatientIdsAsync(_db);
        _patients = await _db.Patients.AsNoTracking().Where(p => p.Caption != null && !temp.Contains(p.Id)).OrderBy(p => p.Id).Take(600).ToListAsync();
        _clinics = await _db.Payers.AsNoTracking().Where(p => p.Kind == PayerKinds.Clinic && p.IsActive && p.RecordState != RecordStates.Deleted).OrderBy(p => p.Code).ToListAsync();
        _department = await _db.Divisions.AsNoTracking().Where(d => d.Type == DivisionTypes.CollectionPoint).OrderBy(d => d.Code).Select(d => d.Id).FirstOrDefaultAsync()
                      ?? await _db.Divisions.AsNoTracking().Where(d => d.Type == DivisionTypes.Laboratory).OrderBy(d => d.Code).Select(d => d.Id).FirstOrDefaultAsync();
        _doctor = await StandRobot.DoctorAsync(_db);
        _robot = await _db.Employees.AsNoTracking().FirstAsync(e => e.Id == robotId);
    }

    private void Act(OrgEmployee? e)
    {
        e ??= _robot;
        if (e == null) return;
        _current.SetServiceActor(e, StandRobot.ActorIp);
        _db.CurrentUserId = e.Id;
    }

    /// <summary>
    /// Додає count замовлень місцевої доби dayLocal (до моменту now). shiftId — відкрита зміна каси цієї доби: частка пацієнта сплачується
    /// (готівка або картка). Помилка одного замовлення не зупиняє інші (рахується у Failed).
    /// </summary>
    public async Task<CommercialDayReport> AddDayAsync(DateTime dayLocal, int count, DateTime now, int seed, string robotId, string? shiftId, string? registerId)
    {
        _r = new Random(seed);
        await LoadAsync(robotId);
        var errors = new List<string>();
        int made = 0, released = 0, paid = 0, failed = 0;
        if (count <= 0 || (_profiles.Count == 0 && _tests.Count == 0)) return new CommercialDayReport(0, 0, 0, 0, errors);
        var day = dayLocal.Date;
        var limit = now.AddMinutes(-2);
        var hours = Enumerable.Range(0, 24).Where(h => ToUtc(day.AddHours(h)) < limit).ToList();
        if (hours.Count == 0) return new CommercialDayReport(0, 0, 0, 0, errors);
        var weights = hours.Select(h => StandProfiles.CommercialHourWeights[h]).ToList();
        var times = new List<DateTime>();
        for (var i = 0; i < count; i++)
        {
            for (var attempt = 0; attempt < 20; attempt++)
            {
                var h = Pick(hours, weights);
                var t = ToUtc(day.AddHours(h).AddMinutes(_r.Next(60)).AddSeconds(_r.Next(60)));
                if (t <= limit) { times.Add(t); break; }
            }
        }
        var k = 0;
        foreach (var t0 in times.OrderBy(t => t))
        {
            try
            {
                var r = await AddOrderAsync(t0, now, cito: false, shiftId, registerId, k++);
                made++;
                if (r.Released) released++;
                if (r.Paid) paid++;
            }
            catch (Exception ex) when (ex is LisException or InvalidOperationException or DbUpdateException)
            {
                failed++;
                if (errors.Count < 5) errors.Add(ex.Message);
                _db.ChangeTracker.Clear();
                _log.LogWarning(ex, "Стенд: замовлення комерційної КДЛ не створено");
            }
        }
        Act(_robot);
        return new CommercialDayReport(made, released, paid, failed, errors);
    }

    /// <summary>Свіжі CITO (забрано й прийнято, результатів ще немає) — для екранів термінових.</summary>
    public async Task<int> AddCitoAsync(int count, DateTime now, int seed, string robotId)
    {
        _r = new Random(seed);
        await LoadAsync(robotId);
        var added = 0;
        for (var i = 0; i < count; i++)
        {
            try
            {
                await AddOrderAsync(now.AddMinutes(-U(8, 30)), now, cito: true, null, null, i);
                added++;
            }
            catch (Exception ex) when (ex is LisException or InvalidOperationException or DbUpdateException)
            {
                _db.ChangeTracker.Clear();
                _log.LogWarning(ex, "Стенд: CITO комерційної КДЛ не створено");
            }
        }
        Act(_robot);
        return added;
    }

    private sealed record OrderOutcome(bool Released, bool Paid);

    private async Task<OrderOutcome> AddOrderAsync(DateTime t0, DateTime now, bool cito, string? shiftId, string? registerId, int k)
    {
        Act(_robot);
        var req = new CreateOrderRequest { OrderDatetime = t0, IsUrgentCito = cito, DepartmentId = _department, ClinicalNotes = cito ? "CITO: гострий стан, звернення без запису" : Notes[_r.Next(Notes.Length)] };
        // профіль(і) і окремі показники
        var nProfiles = _profiles.Count == 0 ? 0 : Chance(0.25) ? 2 : 1;
        for (var i = 0; i < nProfiles; i++) { var p = Pick(_profiles, _profileW); if (!req.ProfileIds.Contains(p)) req.ProfileIds.Add(p); }
        if (_tests.Count > 0 && (req.ProfileIds.Count == 0 || Chance(0.35))) req.TestIds.Add(Pick(_tests, _testW));
        // пацієнт: новий (≈ 25 %) або наявна картка
        if (_patients.Count == 0 || Chance(0.25)) req.NewPatient = NewPatient();
        else req.PatientId = _patients[_r.Next(_patients.Count)].Id;
        // клініка-партнер (≈ 20 % вдень)
        var local = TimeZoneInfo.ConvertTimeFromUtc(t0, _tz);
        if (!cito && _clinics.Count > 0 && local.Hour is >= 8 and <= 16 && Chance(0.2))
        {
            var c = _clinics[_r.Next(_clinics.Count)];
            req.PayerId = c.Id; req.ReferralType = ReferralTypes.ExternalClinic; req.ReferrerOrganizationName = c.OrganizationName ?? c.Name;
            req.ReferrerDoctorName = "Лікар клініки-партнера"; req.ReferrerNumber = $"{c.Code}-{_r.Next(1000, 9999)}";
        }
        else req.ReferralType = ReferralTypes.Self;

        var order = await _orders.CreateAsync(req);
        _db.ChangeTracker.Clear();

        // хронологія: нічні онлайн-замовлення чекають відкриття пункту забору (07:30)
        var open = ToUtc(local.Date.AddHours(7).AddMinutes(30));
        var collected = (cito ? t0.AddMinutes(U(2, 8)) : (t0 < open ? open : t0).AddMinutes(U(3, 25)));
        var received = collected.AddMinutes(cito ? U(4, 12) : U(20, 90));
        var resulted = received.AddMinutes(cito ? U(10, 30) : U(30, 180));
        var verified = resulted.AddMinutes(cito ? U(3, 10) : U(5, 60));
        var releasedAt = verified.AddMinutes(cito ? U(1, 5) : U(2, 30));
        if (cito) resulted = releasedAt = verified = DateTime.MaxValue; // CITO лишаються в роботі для екранів

        var patient = await _db.Patients.AsNoTracking().FirstAsync(p => p.Id == order.PatientId);
        if (collected > now) return new OrderOutcome(false, await PayAsync(order.Id, shiftId, registerId, t0.AddMinutes(U(1, 5)), now, k));
        foreach (var s in order.Samples)
            await _samples.CollectAsync(s.Barcode, new CollectSampleRequest
            {
                Checklist = patient.Birthday == null ? new CollectChecklist() : new CollectChecklist { IdMethod = "NAME_DOB", BirthDate = patient.Birthday }, VolumeMl = Math.Round(U(2, 5), 1),
                CollectedAt = collected
            });
        var isPaid = await PayAsync(order.Id, shiftId, registerId, (t0 < open ? collected.AddMinutes(-2) : t0.AddMinutes(U(1, 5))), now, k);
        if (received <= now)
            foreach (var s in order.Samples) await _samples.ReceiveAsync(s.Barcode, new ReceiveSampleRequest());
        _db.ChangeTracker.Clear();

        var done = false;
        if (resulted <= now)
        {
            var loaded = await _orders.LoadAsync(order.Id);
            foreach (var t in loaded.Tests.Where(t => t.Status == OrderTestStatuses.Pending || t.Status == OrderTestStatuses.InAnalysis).ToList())
            {
                if (!_defs.TryGetValue(t.TestCode, out var def) || def.ResultType == "CALCULATED") continue;
                await _pipeline.ApplyAsync(Value(t.Id, def));
            }
            _db.ChangeTracker.Clear();
            if (verified <= now)
            {
                Act(_doctor);
                var toVerify = await _db.OrderTests.AsNoTracking().Where(t => t.OrderId == order.Id && (t.Status == OrderTestStatuses.Resulted || t.Status == OrderTestStatuses.NeedsReview))
                    .Select(t => t.Id).ToListAsync();
                foreach (var id in toVerify) await _pipeline.VerifyAsync(id, new VerifyRequest());
                Act(_robot);
                _db.ChangeTracker.Clear();
                if (releasedAt <= now)
                {
                    try { await _orders.ReleaseAsync(order.Id); done = true; }
                    catch (ConflictException ex) { _log.LogInformation("Стенд: замовлення {Order} не видано — {Reason}", order.OrderNumber, ex.Message); }
                    _db.ChangeTracker.Clear();
                }
            }
        }
        await RetimeAsync(order.Id, t0, collected, received, resulted, verified, releasedAt, now);
        return new OrderOutcome(done, isPaid);
    }

    private NewPatientRequest NewPatient()
    {
        var female = Chance(0.58);
        var last = HoklData.MaleLast[_r.Next(HoklData.MaleLast.Length)];
        if (female) last = last.EndsWith("ий") ? last[..^2] + "а" : last.EndsWith("ов") || last.EndsWith("ев") || last.EndsWith("ін") || last.EndsWith("ин") ? last + "а" : last;
        var first = female ? HoklData.FemaleFirst[_r.Next(HoklData.FemaleFirst.Length)] : HoklData.MaleFirst[_r.Next(HoklData.MaleFirst.Length)];
        var pat = HoklData.Patronymic[_r.Next(HoklData.Patronymic.Length)];
        var middle = female ? pat + (pat.EndsWith("і") ? "ївна" : "івна") : pat + (pat.EndsWith("і") ? "йович" : "ович");
        var age = 18 + _r.Next(62);
        return new NewPatientRequest
        {
            LastName = last, FirstName = first, SecondName = middle, Gender = female ? "F" : "M",
            BirthDate = new DateTime(DateTime.UtcNow.Year - age, 1 + _r.Next(12), 1 + _r.Next(28), 0, 0, 0, DateTimeKind.Utc),
            Phone = $"+38067{_r.Next(1000000, 9999999)}"
        };
    }

    /// <summary>Значення показника: здебільшого в межах норми, ≈ 15 % — помірне відхилення (без критичних: їх показує окремий інваріант).</summary>
    private ResultEntry Value(string orderTestId, LabTestDefinition def)
    {
        if (def.ResultType != "NUMERIC")
        {
            var opts = def.DropdownOptions;
            return new ResultEntry { OrderTestId = orderTestId, StringValue = opts.Count > 0 ? (Chance(0.85) ? opts[0] : opts[_r.Next(opts.Count)]) : "не виявлено" };
        }
        if (!_norms.TryGetValue(def.Code, out var n)) return new ResultEntry { OrderTestId = orderTestId, NumericValue = Math.Round(U(1, 10), 1) };
        var range = n.High - n.Low;
        double v;
        if (Chance(0.85)) v = n.Low + range * U(0.1, 0.9);
        else if (Chance(0.6)) v = n.High + range * U(0.02, 0.25);
        else v = Math.Max(0, n.Low - range * U(0.02, 0.15));
        if (n.CritHigh is { } ch && v >= ch) v = n.High;
        if (n.CritLow is { } cl && v <= cl) v = n.Low;
        return new ResultEntry { OrderTestId = orderTestId, NumericValue = Math.Round(v, Math.Clamp(n.Decimals, 0, 4)) };
    }

    private async Task<bool> PayAsync(string orderId, string? shiftId, string? registerId, DateTime at, DateTime now, int k)
    {
        if (shiftId == null || registerId == null || at > now) return false;
        var due = await _db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.PatientAmount - o.PaidAmount).FirstAsync();
        if (due <= 0) return false;
        var card = k % 3 != 0;
        var req = card
            ? new PaymentRequest { Amount = due, Method = "CARD", RegisterId = registerId, TerminalAuthCode = (482300 + k * 37 % 9999).ToString(), TerminalRrn = $"6331{_r.Next(10_000_000, 99_999_999)}", CardMask = $"**** {_r.Next(1000, 9999)}" }
            : new PaymentRequest { Amount = due, Method = "CASH", RegisterId = registerId, CashReceived = Math.Ceiling(due / 100m) * 100m };
        await _cash.PayAsync(orderId, req);
        _db.ChangeTracker.Clear();
        foreach (var p in await _db.Payments.Where(p => p.OrderId == orderId && p.ShiftId == shiftId).ToListAsync()) p.PaidAt = at;
        foreach (var rcp in await _db.FiscalReceipts.Where(r => r.ShiftId == shiftId && r.FiscalAt != null && _db.Payments.Any(p => p.Id == r.PaymentId && p.OrderId == orderId)).ToListAsync())
            rcp.FiscalAt = at.AddSeconds(30);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return true;
    }

    /// <summary>Мітки етапів — на реалістичний момент доби (сервіси ставлять поточний час виконання).</summary>
    private async Task RetimeAsync(string orderId, DateTime t0, DateTime collected, DateTime received, DateTime resulted, DateTime verified, DateTime released, DateTime now)
    {
        var o = await _db.Orders.Include(x => x.Samples).Include(x => x.Tests).ThenInclude(t => t.Result).FirstAsync(x => x.Id == orderId);
        o.OrderDatetime = t0; o.CreatedOn = t0;
        if (o.SlaMinutes is { } sla) o.SlaDueAt = t0.AddMinutes(sla);
        foreach (var s in o.Samples)
        {
            s.CreatedOn = t0;
            if (s.CollectedAt != null) s.CollectedAt = collected;
            if (s.ReceivedAt != null) s.ReceivedAt = received;
        }
        var i = 0;
        foreach (var t in o.Tests)
        {
            t.CreatedOn = t0; t.EnqueuedOn = t0;
            if (t.Result is { } res)
            {
                var at = resulted <= now ? resulted.AddSeconds(20 * i++) : res.EnteredAt;
                res.EnteredAt = at; res.MeasuredAt = at.AddMinutes(-1); res.CreatedOn = at;
                if (res.VerifiedAt != null && verified <= now) res.VerifiedAt = verified.AddSeconds(10 * i);
                t.AnalysisStartedAt = at.AddMinutes(-Math.Max(2, (at - received).TotalMinutes * 0.5));
            }
            if (t.ReleasedAt != null && released <= now) t.ReleasedAt = released;
        }
        if (o.CompletedAt != null && verified <= now) o.CompletedAt = verified.AddMinutes(1);
        if (o.ReleasedAt != null && released <= now) o.ReleasedAt = released;
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
    }

    /// <summary>
    /// «Закрити вчора»: замовлення робота, старші за 36 год (CITO — 6 год), що лишились незавершеними. Не забрані — скасовуються
    /// («пацієнт не з'явився»), решта — доводяться до видачі сервісами з реалістичним часом. Повертає кількість змінених.
    /// </summary>
    public async Task<int> CloseStaleAsync(DateTime now, string robotId)
    {
        await LoadAsync(robotId);
        var ids = await StaleQuery(_db, now, robotId).Select(o => o.Id).ToListAsync();
        var n = 0;
        foreach (var id in ids)
        {
            try
            {
                Act(_robot);
                var o = await _db.Orders.AsNoTracking().Include(x => x.Samples).FirstAsync(x => x.Id == id);
                if (o.Samples.All(s => s.CollectedAt == null))
                {
                    await _orders.CancelAsync(id, "Пацієнт не з'явився на забір");
                    n++;
                    continue;
                }
                var patient = await _db.Patients.AsNoTracking().FirstAsync(p => p.Id == o.PatientId);
                foreach (var s in o.Samples.Where(s => s.Status == SampleStatuses.Pending))
                    await _samples.CollectAsync(s.Barcode, new CollectSampleRequest { Checklist = patient.Birthday == null ? new CollectChecklist() : new CollectChecklist { IdMethod = "NAME_DOB", BirthDate = patient.Birthday } });
                foreach (var s in o.Samples.Where(s => s.Status is SampleStatuses.Pending or SampleStatuses.Collected or SampleStatuses.InTransit))
                    await _samples.ReceiveAsync(s.Barcode, new ReceiveSampleRequest());
                _db.ChangeTracker.Clear();
                var loaded = await _orders.LoadAsync(id);
                foreach (var t in loaded.Tests.Where(t => t.Status == OrderTestStatuses.Pending || t.Status == OrderTestStatuses.InAnalysis).ToList())
                    if (_defs.TryGetValue(t.TestCode, out var def) && def.ResultType != "CALCULATED") await _pipeline.ApplyAsync(Value(t.Id, def));
                _db.ChangeTracker.Clear();
                Act(_doctor);
                foreach (var tid in await _db.OrderTests.AsNoTracking().Where(t => t.OrderId == id && (t.Status == OrderTestStatuses.Resulted || t.Status == OrderTestStatuses.NeedsReview)).Select(t => t.Id).ToListAsync())
                    await _pipeline.VerifyAsync(tid, new VerifyRequest { Comment = "Верифіковано під час закриття доби" });
                Act(_robot);
                _db.ChangeTracker.Clear();
                try { await _orders.ReleaseAsync(id); } catch (ConflictException) { }
                _db.ChangeTracker.Clear();
                var t0 = o.OrderDatetime;
                var collected = o.Samples.Min(s => s.CollectedAt) ?? t0.AddMinutes(20);
                var received = collected.AddMinutes(o.IsUrgentCito ? 8 : 45);
                var resulted = received.AddMinutes(o.IsUrgentCito ? 20 : 120);
                await RetimeAsync(id, t0, collected, received, resulted, resulted.AddMinutes(25), resulted.AddMinutes(40), now);
                n++;
            }
            catch (Exception ex) when (ex is LisException or InvalidOperationException or DbUpdateException)
            {
                _db.ChangeTracker.Clear();
                _log.LogWarning(ex, "Стенд: застаріле замовлення {Id} не закрито", id);
            }
        }
        Act(_robot);
        return n;
    }

    private static readonly string[] OpenStatuses =
    {
        OrderStatuses.New, OrderStatuses.Collected, OrderStatuses.InTransit, OrderStatuses.Received, OrderStatuses.InProgress, OrderStatuses.PartiallyCompleted, OrderStatuses.Completed
    };

    /// <summary>Незавершені замовлення робота, старші за 36 год (CITO — за 6 год).</summary>
    public static IQueryable<LabOrder> StaleQuery(LisDbContext db, DateTime now, string robotId)
    {
        var routine = now.AddHours(-36);
        var cito = now.AddHours(-6);
        return db.Orders.AsNoTracking().Where(o => o.CreatedById == robotId && o.PathologyKind == null && OpenStatuses.Contains(o.Status)
                                                   && (o.OrderDatetime < routine || (o.IsUrgentCito && o.OrderDatetime < cito)));
    }
}
