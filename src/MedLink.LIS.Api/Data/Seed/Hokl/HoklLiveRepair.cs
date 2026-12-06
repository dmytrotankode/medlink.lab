// =============================================================================
// Живий зріз демо-організації ХОКЛ (F3). Історія, згенерована під час розгортання, лишає «хвіст» незавершених направлень (результати на
// перегляді, проби в дорозі), які з часом стають прострочені на сотні діб: на екранах CITO, диспетчерського посту, дашборду і паніки це
// виглядає як зламана лабораторія. Тут:
//  • RepairHistoryAsync (маркер hokl.f3.history, один раз): старі незавершені направлення доводяться до видачі з реалістичним часом; історичні CITO
//    підганяються до норми 45 хв (≈ 89 % у нормі, решта — помірні порушення); для підтверджених критичних значень записуються дзвінки
//    (без дзвінка лишається кілька свіжих — для сцени «паніка»); добові агрегати показників сирого вікна перебудовуються;
//  • PrepareLiveAsync (без маркера, повторюваний, перед записом роликів): ще раз закриває все, що встигло застаріти, і додає «живу зміну» —
//    свіжі направлення за останні години та 6–12 відкритих CITO зі свіжими термінами.
// Агрегати давніх періодів (HoklKpiHistory) і дані якості (HoklQualitySeeder) не чіпаються.
// =============================================================================
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Bi;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public sealed record HoklLiveReport(int Closed, int CitoRetimed, int PanicCalls, int GeneratedOrders, int OpenCito, int OpenOrders);

public sealed class HoklLiveRepair
{
    public const string Marker = "hokl.f3.history", TatMarker = "hokl.g1.tat";
    public const double CitoInNormShare = 0.89, RoutineInNormShare = 0.93;
    public const int FreshCitoMin = 6, FreshCitoTarget = 9;
    public const int UncalledCriticalKept = 5;

    private static readonly string[] OpenStatuses =
    {
        OrderStatuses.New, OrderStatuses.Collected, OrderStatuses.InTransit, OrderStatuses.Received, OrderStatuses.InProgress, OrderStatuses.PartiallyCompleted, OrderStatuses.Completed
    };

    private readonly LisDbContext _db;
    private readonly IConfiguration _cfg;
    private readonly ILogger<HoklLiveRepair> _log;
    private Dictionary<string, LabTestDefinition> _tests = new();

    public HoklLiveRepair(LisDbContext db, IConfiguration cfg, ILogger<HoklLiveRepair> log) { _db = db; _cfg = cfg; _log = log; }

    // ------------------------------------------------------------------ детермінована випадковість

    private static uint Stable(string s)
    {
        var h = 2166136261u;
        foreach (var c in s) { h ^= c; h *= 16777619u; }
        return h;
    }

    private static double Stable01(string s) => Stable(s) / (double)uint.MaxValue;
    private static double U(Random r, double a, double b) => a + r.NextDouble() * (b - a);

    // ------------------------------------------------------------------ історія (один раз)

    public async Task<HoklLiveReport> RepairHistoryAsync()
    {
        var now = DateTime.UtcNow;
        var (closed, citoClosed, calls, from, to) = await CloseOldAsync(now);
        var (retimed, f2, t2) = await RetimeAsync(null, now.AddHours(-3), from, to); from = f2; to = t2;
        await RebuildKpiAsync(from, to);
        _log.LogInformation("ХОКЛ F3: закрито {Closed} застарілих направлень, CITO підігнано {Cito}, дзвінків {Calls}", closed, retimed, calls);
        return new HoklLiveReport(closed, retimed, calls, 0, await OpenCitoAsync(now), await OpenOrdersAsync());
    }

    // ------------------------------------------------------------------ живий зріз (повторюваний)

    public async Task<HoklLiveReport> PrepareLiveAsync(int routineTarget = 45)
    {
        var now = DateTime.UtcNow;
        await FreshenMisCitoAsync(now);
        var (closed, closedIds, calls, from, to) = await CloseOldAsync(now);
        var retimed = 0;
        if (closedIds.Count > 0) { var rr = await RetimeAsync(closedIds, now.AddHours(-3), from, to); retimed = rr.Count; from = rr.From; to = rr.To; }
        // U3: видані замовлення подій пульта й сцен роликів (забір, прийом і результат за секунди) — до реалістичних хвилин етапів
        var spread = await SpreadCompressedTimelinesAsync(now);
        if (spread.From.HasValue && (from == null || spread.From < from)) from = spread.From;
        if (spread.To.HasValue && (to == null || spread.To > to)) to = spread.To;
        if (from.HasValue) await RebuildKpiAsync(from, to);

        var generated = 0;
        var seed = (_cfg.GetValue<int?>("Lab:Hokl:Seed") ?? 20261201) ^ (int)(now.Ticks / TimeSpan.TicksPerMinute);
        var recent = await _db.Orders.AsNoTracking().CountAsync(o => o.PathologyKind == null && o.LabDepartment == null && o.OrderDatetime >= now.AddHours(-3));
        var openCito = await OpenFreshCitoAsync(now);
        for (var round = 0; round < 4 && (openCito < FreshCitoMin || recent < routineTarget); round++)
        {
            var addCito = openCito < FreshCitoMin ? FreshCitoTarget - openCito + round * 2 : 0;
            var addRoutine = Math.Max(0, routineTarget - recent);
            var gen = new HoklHistoryGenerator(_db, 1, 1, seed + round * 7919, DateTime.UtcNow);
            generated += await gen.AddLiveAsync(addRoutine, addCito, 180);
            recent = await _db.Orders.AsNoTracking().CountAsync(o => o.PathologyKind == null && o.LabDepartment == null && o.OrderDatetime >= now.AddHours(-3));
            openCito = await OpenFreshCitoAsync(now);
        }
        _log.LogInformation("ХОКЛ F3: живий зріз — закрито {Closed}, додано {Gen} направлень, відкритих CITO {Cito}", closed, generated, openCito);
        return new HoklLiveReport(closed, retimed, calls, generated, await OpenCitoAsync(now), await OpenOrdersAsync());
    }

    /// <summary>
    /// Прокрутка стенду вперед («закрити вчора»): ті самі кроки, що й на початку PrepareLiveAsync, але без «живої зміни» — застарілі направлення
    /// доводяться до видачі з реалістичним часом, «стиснуті» хронології розводяться, добові агрегати перебудовуються. Повертає кількість закритих.
    /// </summary>
    public async Task<int> CloseStaleAsync(DateTime now)
    {
        await FreshenMisCitoAsync(now);
        var (closed, closedIds, _, from, to) = await CloseOldAsync(now);
        if (closedIds.Count > 0) { var rr = await RetimeAsync(closedIds, now.AddHours(-3), from, to); from = rr.From; to = rr.To; }
        var spread = await SpreadCompressedTimelinesAsync(now);
        if (spread.From.HasValue && (from == null || spread.From < from)) from = spread.From;
        if (spread.To.HasValue && (to == null || spread.To > to)) to = spread.To;
        if (from.HasValue) await RebuildKpiAsync(from, to);
        return closed;
    }

    /// <summary>Відкриті CITO не старші за 45 хв (свіжі для екранів) — для перевірки інваріанта стенду.</summary>
    public Task<int> FreshOpenCitoAsync(DateTime now) => OpenFreshCitoAsync(now);

    // ------------------------------------------------------------------ «стиснуті» хронології (U3)

    /// <summary>За скільки днів видані замовлення перевіряються на «стиснуту» хронологію (ковзний віджет TAT за 24 год, аналітика за тиждень).</summary>
    public const int CompressedLookbackDays = 7;

    /// <summary>Етап, коротший за хвилину (замовлення → забір → прийом → перший результат), — подія пульта або сцена ролика, виконана за секунди.</summary>
    public static readonly TimeSpan MinRealisticStage = TimeSpan.FromMinutes(1);

    private static bool Compressed(DateTime from, DateTime to) => to >= from && to - from < MinRealisticStage;

    /// <summary>
    /// Видані замовлення останніх днів, у яких забір, прийом і перший результат поставлено в ту саму мить (подія пульта «Результат з аналізатора»,
    /// сцени роликів), отримують реалістичні хвилини етапів, як в історії (CITO: забір 2–9 хв, доставка 3–12, аналіз 6–15; планові — 10–45, 15–55, 20–60).
    /// Час замовлення і видачі не змінюється (загальний TAT і ціль G1 ті самі, замовлення лишається в своїй добі): етапи розподіляються між ними
    /// пропорційно — «стиснуті» отримують реалістичну тривалість, верифікація й видача зберігають свою частку. Усі мітки замовлення (пробірки,
    /// результати, сповіщення про критичні, дзвінки) переносяться монотонним кусково-лінійним відображенням, тож їхній порядок не порушується.
    /// Замовлення, де в загальний час етапи по хвилині не вміщуються, і внесені заднім числом (забір раніше за замовлення) не змінюються.
    /// Повторний запуск нічого не змінює (кожен етап до результату ≥ 1 хв); кількість записів не змінюється.
    /// </summary>
    public async Task<(int Count, DateTime? From, DateTime? To)> SpreadCompressedTimelinesAsync(DateTime now)
    {
        var since = now.AddDays(-CompressedLookbackDays);
        var rows = await _db.Orders.AsNoTracking()
            .Where(o => o.PathologyKind == null && o.LabDepartment == null && o.ReleasedAt != null && o.OrderDatetime >= since && o.Status != OrderStatuses.Cancelled)
            .Select(o => new
            {
                o.Id, o.IsUrgentCito, o.OrderDatetime, o.ReleasedAt,
                Collected = o.Samples.Min(s => s.CollectedAt), Received = o.Samples.Min(s => s.ReceivedAt),
                Resulted = o.Tests.Where(t => t.Result != null).Min(t => (DateTime?)t.Result!.EnteredAt),
                Verified = o.Tests.Where(t => t.Result != null).Max(t => t.Result!.VerifiedAt)
            }).ToListAsync();

        // опорні мітки: замовлення, забір, прийом, перший результат, верифікація, видача
        var anchors = new Dictionary<string, (DateTime[] Old, DateTime[] New, double StartShare)>();
        foreach (var r in rows)
        {
            if (r.Collected is not { } col || r.Received is not { } rec || r.Resulted is not { } res || r.Verified is not { } ver || r.ReleasedAt is not { } rel) continue;
            var t0 = r.OrderDatetime;
            var old = new[] { t0, col, rec, res, ver, rel };
            if (old.Zip(old.Skip(1)).Any(p => p.Second < p.First)) continue; // заднім числом або неповна хронологія
            if (!Compressed(t0, col) && !Compressed(col, rec) && !Compressed(rec, res)) continue;
            var rnd = new Random((int)Stable(r.Id + ":u3"));
            var cito = r.IsUrgentCito;
            var realistic = cito ? new[] { U(rnd, 2, 9), U(rnd, 3, 12), U(rnd, 6, 15) } : new[] { U(rnd, 10, 45), U(rnd, 15, 55), U(rnd, 20, 60) };
            var w = new double[5];
            for (var i = 0; i < 5; i++) w[i] = (old[i + 1] - old[i]).TotalMinutes;
            for (var i = 0; i < 3; i++) if (Compressed(old[i], old[i + 1])) w[i] = realistic[i];
            var total = (rel - t0).TotalMinutes;
            var sum = w.Sum();
            if (sum <= total) w[4] += total - sum; else for (var i = 0; i < 5; i++) w[i] *= total / sum;
            if (w.Take(3).Any(m => m < MinRealisticStage.TotalMinutes)) continue; // за кілька хвилин від замовлення до видачі етапи не розвести
            var nw = new DateTime[6];
            nw[0] = t0;
            for (var i = 0; i < 4; i++) nw[i + 1] = nw[i].AddMinutes(w[i]);
            nw[5] = rel;
            anchors[r.Id] = (old, nw, U(rnd, 0.4, 0.7));
        }
        if (anchors.Count == 0) return (0, null, null);

        DateTime? from = null, to = null;
        foreach (var chunk in anchors.Keys.Chunk(150))
        {
            var orders = await _db.Orders.Include(o => o.Samples).Include(o => o.Tests).ThenInclude(t => t.Result).Where(o => chunk.Contains(o.Id)).ToListAsync();
            var alerts = await _db.CriticalAlerts.Where(a => chunk.Contains(a.OrderId)).ToListAsync();
            var calls = await _db.PanicCalls.Where(p => chunk.Contains(p.OrderId)).ToListAsync();
            foreach (var o in orders)
            {
                var (old, nw, share) = anchors[o.Id];
                DateTime M(DateTime x) => MapTimeline(x, old, nw);
                DateTime? Mn(DateTime? x) => x.HasValue ? M(x.Value) : null;
                foreach (var s in o.Samples) { s.CollectedAt = Mn(s.CollectedAt); s.ReceivedAt = Mn(s.ReceivedAt); }
                foreach (var t in o.Tests)
                {
                    if (t.Result is { } res) { res.EnteredAt = M(res.EnteredAt); res.MeasuredAt = Mn(res.MeasuredAt); res.VerifiedAt = Mn(res.VerifiedAt); }
                    if (t.AnalysisStartedAt is not { } started) continue;
                    started = M(started);
                    // початок аналізу — між прийомом і результатом (етап «аналітика» не нульовий)
                    if (started < nw[2] || nw[3] - started < MinRealisticStage) started = nw[3] - (nw[3] - nw[2]) * share;
                    t.AnalysisStartedAt = started;
                }
                o.CompletedAt = Mn(o.CompletedAt);
                foreach (var a in alerts.Where(x => x.OrderId == o.Id))
                {
                    a.DetectedAt = M(a.DetectedAt); a.EscalateAt = M(a.EscalateAt); a.EscalatedAt = Mn(a.EscalatedAt);
                    a.AcknowledgedAt = Mn(a.AcknowledgedAt); a.DoctorNotifiedAt = Mn(a.DoctorNotifiedAt); a.ResultAt = Mn(a.ResultAt);
                }
                foreach (var c in calls.Where(x => x.OrderId == o.Id)) { c.NotifiedAt = M(c.NotifiedAt); c.CallStartedAt = Mn(c.CallStartedAt); }
                var d = o.OrderDatetime.Date;
                if (from == null || d < from) from = d;
                if (to == null || d > to) to = d;
            }
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
        }
        _log.LogInformation("ХОКЛ U3: етапи розведено в {Count} виданих замовленнях", anchors.Count);
        return (anchors.Count, from, to);
    }

    /// <summary>
    /// Монотонне кусково-лінійне відображення часу між опорними мітками (old → nw, обидва неспадні). Раніше за першу мітку й від останньої — без змін.
    /// Мітка, що збігається з кількома опорними (етап нульової тривалості), відображається на найпізнішу з них — так забір, прийом і результат,
    /// поставлені в одну мить, отримують кожен свою нову мітку.
    /// </summary>
    public static DateTime MapTimeline(DateTime x, IReadOnlyList<DateTime> old, IReadOnlyList<DateTime> nw)
    {
        if (x < old[0] || x >= old[^1]) return x;
        var i = old.Count - 1;
        while (i > 0 && old[i] > x) i--;
        var span = (old[i + 1] - old[i]).Ticks;
        if (span <= 0) return nw[i];
        return nw[i] + TimeSpan.FromTicks((long)((nw[i + 1] - nw[i]).Ticks * ((x - old[i]).Ticks / (double)span)));
    }

    /// <summary>Невиконане CITO-направлення з МІС лишається відкритим (воно потрібне екрану направлень), тож його строк не повинен минати на стенді: ті, що чекають понад 30 хв, перепризначаються як щойно отримані.</summary>
    private async Task FreshenMisCitoAsync(DateTime now)
    {
        var stale = await _db.Orders.Where(o => o.IsUrgentCito && o.MisReferralId != null && o.PathologyKind == null && o.ReleasedAt == null
            && !OrderStatuses.Terminal.Contains(o.Status) && o.OrderDatetime < now.AddMinutes(-30)).ToListAsync();
        if (stale.Count == 0) return;
        foreach (var o in stale)
        {
            o.OrderDatetime = now.AddMinutes(-3);
            o.SlaDueAt = o.OrderDatetime.AddMinutes(o.SlaMinutes ?? 45);
            o.SlaBreachedAt = null;
        }
        await _db.SaveChangesAsync();
    }

    private Task<int> OpenFreshCitoAsync(DateTime now) =>
        _db.Orders.AsNoTracking().CountAsync(o => o.IsUrgentCito && o.PathologyKind == null && o.LabDepartment == null && o.ReleasedAt == null && !OrderStatuses.Terminal.Contains(o.Status) && o.OrderDatetime >= now.AddHours(-3));

    private Task<int> OpenCitoAsync(DateTime now) =>
        _db.Orders.AsNoTracking().CountAsync(o => o.IsUrgentCito && o.PathologyKind == null && o.ReleasedAt == null && o.Status != OrderStatuses.Released && !OrderStatuses.Terminal.Contains(o.Status));

    private Task<int> OpenOrdersAsync() =>
        _db.Orders.AsNoTracking().CountAsync(o => o.PathologyKind == null && o.LabDepartment == null && OpenStatuses.Contains(o.Status));

    // ------------------------------------------------------------------ закриття застарілих

    /// <summary>Доводить до видачі незавершені направлення, старші за 12 год (CITO — за 46 хв, тобто після строку). Повертає: кількість, ідентифікатори CITO, дзвінки, межі дат.</summary>
    /// <summary>
    /// Замовлення масового надходження на тимчасовій картці, ще не ідентифікованій, лишаються відкритими (чекають ідентифікації; прибирає їх підготовка сцени).
    /// Той самий фільтр — у закритті застарілих і в інваріанті стенду ORD-STALE, інакше інваріант червоний, а ремонт нічого не змінює.
    /// </summary>
    public static System.Linq.Expressions.Expression<Func<LabOrder, bool>> NotAwaitingIdentification(LisDbContext db) =>
        o => o.ClinicalNotes == null || !o.ClinicalNotes.StartsWith("Масове надходження")
             || !db.PatientIdentifiers.Any(i => i.PatientId == o.PatientId && i.System == MedLink.LIS.Api.Services.MassCasualtyService.TemporarySystem);

    private async Task<(int Closed, List<string> CitoClosed, int Calls, DateTime? From, DateTime? To)> CloseOldAsync(DateTime now)
    {
        _tests = await _db.Tests.AsNoTracking().ToDictionaryAsync(t => t.Code, StringComparer.OrdinalIgnoreCase);
        var routineCutoff = now.AddHours(-12);
        var citoCutoff = now.AddMinutes(-46);
        var ids = await _db.Orders.AsNoTracking()
            .Where(o => o.PathologyKind == null && o.LabDepartment == null && OpenStatuses.Contains(o.Status) && o.ReleasedAt == null
                        && (o.OrderDatetime < routineCutoff || (o.IsUrgentCito && o.OrderDatetime < citoCutoff))
                        && o.MisReferralId == null)
            .Where(NotAwaitingIdentification(_db))
            .Select(o => o.Id).ToListAsync();
        if (ids.Count == 0) return (0, new List<string>(), 0, null, null);

        var doctor = HoklDemoSeeder.EmployeeId("doctor1");
        var tech = HoklDemoSeeder.EmployeeId("tech2");
        var citoIds = new List<string>();
        var pending = new List<CriticalSnapshot>(); // знімок полів, а не сутності: граф замовлень не утримується в пам'яті між пакетами
        DateTime? from = null, to = null;
        var closed = 0;
        foreach (var chunk in ids.Chunk(150))
        {
            var orders = await _db.Orders.Include(o => o.Samples).Include(o => o.Tests).ThenInclude(t => t.Result).Where(o => chunk.Contains(o.Id)).ToListAsync();
            foreach (var o in orders)
            {
                CloseOrder(o, now, doctor, tech, pending);
                closed++;
                citoIds.Add(o.Id);
                var d = o.OrderDatetime.Date;
                if (from == null || d < from) from = d;
                if (to == null || d > to) to = d;
            }
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
        }

        // дзвінки за підтвердженими критичними значеннями; кілька найсвіжіших лишаються без дзвінка (сцена «паніка»)
        var calls = await AddPanicCallsAsync(pending, now);
        return (closed, citoIds, calls, from, to);
    }

    private void CloseOrder(LabOrder o, DateTime now, string doctor, string tech, List<CriticalSnapshot> pending)
    {
        var rnd = new Random((int)Stable(o.Id));
        var t0 = o.OrderDatetime;
        var cito = o.IsUrgentCito;
        foreach (var s in o.Samples.Where(s => s.Status is SampleStatuses.Pending or SampleStatuses.Collected))
        {
            s.CollectedAt ??= t0.AddMinutes(cito ? U(rnd, 2, 9) : U(rnd, 10, 45));
            s.ReceivedAt = s.CollectedAt.Value.AddMinutes(cito ? U(rnd, 3, 12) : U(rnd, 15, 55));
            s.CollectedById ??= HoklDemoSeeder.EmployeeId("nurse"); s.ReceivedById = tech;
            s.Status = SampleStatuses.Received;
        }
        var received = o.Samples.Where(s => s.ReceivedAt != null).Select(s => s.ReceivedAt!.Value).DefaultIfEmpty(t0.AddMinutes(30)).Min();
        var live = o.Tests.Where(t => t.Status != OrderTestStatuses.Rejected && t.Status != OrderTestStatuses.SentOut).ToList();
        foreach (var t in live)
        {
            var res = t.Result;
            if (res == null)
            {
                var at = received.AddMinutes(cito ? U(rnd, 10, 30) : U(rnd, 35, 170));
                res = NormalResult(t, at, rnd);
                t.Result = res;
                t.AnalysisStartedAt ??= at.AddMinutes(-U(rnd, 3, 12));
            }
            if (t.Status is not (OrderTestStatuses.Verified or OrderTestStatuses.AutoVerified))
            {
                var vAt = res.EnteredAt.AddMinutes(cito ? U(rnd, 2, 9) : U(rnd, 8, 70));
                res.IsAutoVerified = false; res.VerifiedAt = vAt; res.VerifiedById = doctor; res.AutoVerifyBlockReason = null;
                t.Status = OrderTestStatuses.Verified;
            }
            if (ResultFlags.IsCritical(res.Flag)) pending.Add(new CriticalSnapshot(res.Id, res.EnteredAt, res.VerifiedAt, res.NumericValue, res.StringValue, o.Id, o.IsUrgentCito, t.TestCode, o.RequestingDepartmentName));
        }
        if (live.Count == 0) return;
        var last = live.Max(t => t.Result!.VerifiedAt ?? t.Result.EnteredAt);
        var rel = last.AddMinutes(cito ? U(rnd, 1, 6) : U(rnd, 5, 90));
        o.CompletedAt = last; o.ReleasedAt = rel; o.ReleasedById = doctor; o.Status = OrderStatuses.Released;
        foreach (var t in live) t.ReleasedAt = rel;
    }

    private LabTestResult NormalResult(LabOrderTest t, DateTime at, Random r)
    {
        var res = new LabTestResult
        {
            OrderTestId = t.Id, EnteredAt = at, MeasuredAt = at.AddMinutes(-1), AnalyzerId = t.AssignedAnalyzerId, EnteredById = t.AssignedAnalyzerId == null ? HoklDemoSeeder.EmployeeId("tech2") : null,
            Flag = ResultFlags.Normal, CreatedOn = at, ReferenceDisplay = ""
        };
        _tests.TryGetValue(t.TestCode, out var def);
        res.Unit = def?.Unit;
        if (def != null && def.ResultType == "NUMERIC" && HoklData.Norms.TryGetValue(def.Code, out var n))
        {
            var v = Math.Round(n.Low + (n.High - n.Low) * U(r, 0.25, 0.75), n.Decimals);
            res.NumericValue = v; res.NormLow = n.Low; res.NormHigh = n.High; res.CritLow = n.CritLow; res.CritHigh = n.CritHigh;
            res.ReferenceDisplay = $"{n.Low.ToString(System.Globalization.CultureInfo.InvariantCulture)}–{n.High.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        }
        else res.StringValue = def?.DropdownOptions is { Count: > 0 } opts ? opts[0] : "не виявлено";
        return res;
    }

    private sealed record CriticalSnapshot(string ResultId, DateTime EnteredAt, DateTime? VerifiedAt, double? NumericValue, string? StringValue, string OrderId, bool Cito, string TestCode, string? Department);

    private async Task<int> AddPanicCallsAsync(List<CriticalSnapshot> pending, DateTime now)
    {
        if (pending.Count == 0) return 0;
        var pendingIds = pending.Select(x => x.ResultId).ToList();
        var have = (await _db.PanicCalls.AsNoTracking().Where(p => pendingIds.Contains(p.ResultId)).Select(p => p.ResultId).ToListAsync()).ToHashSet();
        var candidates = pending.Where(x => !have.Contains(x.ResultId)).OrderByDescending(x => x.VerifiedAt).ToList();
        var recentLimit = now.AddHours(-48);
        var skip = candidates.Where(x => x.VerifiedAt >= recentLimit).Take(UncalledCriticalKept).Select(x => x.ResultId).ToHashSet();
        var doctor = HoklDemoSeeder.EmployeeId("doctor1");
        var candidateOrders = candidates.Select(c => c.OrderId).Distinct().ToList();
        var names = await _db.Orders.AsNoTracking().Where(o => candidateOrders.Contains(o.Id)).Select(o => new { o.Id, Name = o.Patient != null ? o.Patient.Caption : "" }).ToDictionaryAsync(x => x.Id, x => x.Name ?? "");
        var rnd = new Random(20261203);
        var added = 0;
        foreach (var x in candidates.Where(x => !skip.Contains(x.ResultId)))
        {
            var v = x.VerifiedAt ?? x.EnteredAt;
            _db.PanicCalls.Add(new LabPanicCall
            {
                ResultId = x.ResultId, OrderId = x.OrderId, PatientName = names.GetValueOrDefault(x.OrderId, ""), TestCode = x.TestCode,
                Value = x.NumericValue?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? x.StringValue ?? "",
                DoctorNotifiedName = x.Department != null ? "Черговий лікар: " + x.Department : "Черговий лікар відділення", Phone = "внутр. " + rnd.Next(200, 699), Department = x.Department,
                ReadbackConfirmed = true, NotifiedById = doctor, NotifiedAt = v.AddMinutes(U(rnd, 1, x.Cito ? 8 : 20)), CreatedOn = v,
                Comments = "Повідомлено телефоном, значення продиктовано і повторено"
            });
            if (++added % 500 == 0) { await _db.SaveChangesAsync(); _db.ChangeTracker.Clear(); }
        }
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return added;
    }

    /// <summary>
    /// S1 (сухий прогін 03.12, «Паніка 41»): межа критичних без дзвінка на всю організацію, а не на один прохід. AddPanicCallsAsync лишає без дзвінка
    /// кілька найсвіжіших критичних лише з тих замовлень, які закрив поточний прохід, тож кожна підготовка додавала ще п'ять, а критичні пульта
    /// у відкритих замовленнях не потрапляли під неї взагалі; за 72 год вікна лічильника їх ставало десятки. Тут: з усіх критичних результатів
    /// вікна лічильника (WorklistService.PanicWindowHours) без дзвінка лишаються UncalledCriticalKept найсвіжіших, для решти записується дзвінок
    /// черговому лікарю відділення, а їхні відкриті сповіщення й ескалації (lab_critical_alert) підтверджуються цим дзвінком — нові вікна
    /// ескалацій за старими значеннями більше не з'являються. Повторний запуск нічого не змінює.
    /// </summary>
    public async Task<int> CapUncalledCriticalAsync(DateTime now)
    {
        var since = now.AddHours(-WorklistService.PanicWindowHours);
        var rows = await _db.Results.AsNoTracking()
            .Where(r => (r.Flag == ResultFlags.CritHigh || r.Flag == ResultFlags.CritLow) && r.OrderTest!.Status != OrderTestStatuses.Rejected && r.EnteredAt >= since
                        && !_db.PanicCalls.Any(p => p.ResultId == r.Id))
            .OrderByDescending(r => r.EnteredAt)
            .Select(r => new
            {
                r.Id, r.EnteredAt, r.VerifiedAt, r.NumericValue, r.StringValue, r.Unit, r.OrderTest!.TestCode, r.OrderTest.OrderId, r.OrderTest.Order!.IsUrgentCito,
                Department = r.OrderTest.Order.RequestingDepartmentName ?? (r.OrderTest.Order.Department != null ? r.OrderTest.Order.Department.Name : null),
                Patient = r.OrderTest.Order.Patient != null ? r.OrderTest.Order.Patient.Caption : null
            })
            .ToListAsync();
        var stale = rows.Skip(UncalledCriticalKept).ToList();
        var calls = new Dictionary<string, LabPanicCall>();
        var doctor = HoklDemoSeeder.EmployeeId("doctor1");
        foreach (var x in stale)
        {
            var at = x.VerifiedAt ?? x.EnteredAt;
            var rnd = new Random((int)Stable("call" + x.Id));
            var notified = at.AddMinutes(U(rnd, 2, x.IsUrgentCito ? 8 : 15));
            if (notified > now) notified = now;
            var call = new LabPanicCall
            {
                ResultId = x.Id, OrderId = x.OrderId, PatientName = x.Patient ?? "", TestCode = x.TestCode,
                Value = ((x.NumericValue?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? x.StringValue ?? "") + (string.IsNullOrEmpty(x.Unit) ? "" : " " + x.Unit)).Trim(),
                DoctorNotifiedName = x.Department != null ? "Черговий лікар: " + x.Department : "Черговий лікар відділення", Phone = "внутр. " + rnd.Next(200, 699), Department = x.Department,
                ReadbackConfirmed = true, NotifiedById = doctor, NotifiedAt = notified, CreatedOn = notified, Comments = "Повідомлено телефоном, значення продиктовано і повторено"
            };
            _db.PanicCalls.Add(call);
            calls[x.Id] = call;
        }
        if (calls.Count > 0) await _db.SaveChangesAsync();

        // відкриті сповіщення за результатами, для яких уже є дзвінок (щойно записаний або раніший), підтверджуються, як це зробив би прохід CriticalAlertEngine
        var open = await _db.CriticalAlerts.Where(a => (a.Status == CriticalAlertStatuses.Open || a.Status == CriticalAlertStatuses.Escalated)
                                                       && _db.PanicCalls.Any(p => p.ResultId == a.ResultId && p.RecordState != RecordStates.Deleted)).ToListAsync();
        if (open.Count > 0)
        {
            var ids = open.Select(a => a.ResultId).Distinct().ToList();
            var first = (await _db.PanicCalls.AsNoTracking().Where(p => ids.Contains(p.ResultId) && p.RecordState != RecordStates.Deleted).Select(p => new { p.Id, p.ResultId, p.NotifiedAt }).ToListAsync())
                .GroupBy(p => p.ResultId).ToDictionary(g => g.Key, g => g.OrderBy(p => p.NotifiedAt).First());
            foreach (var a in open)
            {
                var c = first[a.ResultId];
                a.Status = CriticalAlertStatuses.Acknowledged; a.AcknowledgedAt = c.NotifiedAt; a.PanicCallId = c.Id; a.AckSource = CriticalAckSources.Call; a.ModifiedOn = now;
                a.Note = string.IsNullOrEmpty(a.Note) ? "Дзвінок лікарю зафіксовано" : a.Note;
            }
            await _db.SaveChangesAsync();
        }
        _db.ChangeTracker.Clear();
        if (calls.Count + open.Count > 0) _log.LogInformation("ХОКЛ S1: дзвінків за давніми критичними {Calls}, підтверджено сповіщень {Alerts}", calls.Count, open.Count);
        return calls.Count;
    }

    // ------------------------------------------------------------------ підгонка часу виконання до норми

    /// <summary>Мінімальна норма профілю планового замовлення, год: коротші строки (1–3 год від реєстрації) для демо-лабораторії нереалістичні.</summary>
    public const int MinProfileNormHours = 4;

    /// <summary>
    /// Цільовий час від замовлення до видачі, хв. Детермінований за ідентифікатором: CITO — ≈ 89 % у нормі 45 хв (22–43 хв, медіана ≈ 32), решта 50–90 хв;
    /// планові — ≈ 93 % у нормі (1–4 год, медіана 2–3 год, не вище 92 % норми), решта — 108–153 % норми.
    /// </summary>
    public static double TargetMinutes(string orderId, bool cito, double normMin) => TargetMinutes(orderId, cito, normMin, null);

    /// <summary>
    /// citoSequence — порядковий номер CITO-замовлення організації (за часом створення): ознака «у нормі» береться з рівномірної послідовності
    /// ⌊s·(k+1)⌋ − ⌊s·k⌋, тож у будь-якому відрізку з n закритих CITO у нормі рівно ≈ s·n (±1), а не випадкова біноміальна частка за хешем ідентифікатора
    /// (на малих обсягах вона виходила за 75–97 %). Без номера — як раніше, за хешем.
    /// </summary>
    public static double TargetMinutes(string orderId, bool cito, double normMin, int? citoSequence)
    {
        var inNorm = cito && citoSequence is { } k
            ? Math.Floor(CitoInNormShare * (k + 1)) > Math.Floor(CitoInNormShare * k)
            : Stable01("g1" + orderId) < (cito ? CitoInNormShare : RoutineInNormShare);
        var u = Stable01("u" + orderId);
        if (cito) return inNorm ? 22 + 21 * u : 50 + 40 * u;
        if (!inNorm) return normMin * (1.08 + 0.45 * u);
        var hi = Math.Min(240, normMin * 0.92);
        var lo = Math.Min(70, hi * 0.4);
        return lo + (hi - lo) * u;
    }

    /// <summary>
    /// Стискає або розтягує хронологію виданих замовлень (CITO і планових) до цільового часу (TargetMinutes). Норма планового — найменша з норми профілів
    /// замовлення і SlaDueAt. onlyIds — лише ці направлення; інакше всі видані, старші за olderThan. Повторний запуск нічого не змінює.
    /// </summary>
    private async Task<(int Count, DateTime? From, DateTime? To)> RetimeAsync(List<string>? onlyIds, DateTime olderThan, DateTime? from, DateTime? to)
    {
        var q = _db.Orders.AsNoTracking().Where(o => o.PathologyKind == null && o.LabDepartment == null && o.ReleasedAt != null && o.Status != OrderStatuses.Cancelled && o.OrderDatetime < olderThan);
        if (onlyIds != null) q = q.Where(o => onlyIds.Contains(o.Id));
        // у пам'ять — лише проекції замовлень і пари (замовлення, профіль); зміна часу — пакетними UPDATE … FROM unnest(...) у SQL
        // (на повному обсязі ХОКЛ ≈ 40 тис. замовлень: замість ≈ 675 тис. окремих UPDATE через трекер — по 5 команд на пакет)
        var orders = await q.Select(o => new { o.Id, o.OrderDatetime, o.ReleasedAt, o.IsUrgentCito, o.SlaDueAt }).ToListAsync();
        var profileHours = await _db.Profiles.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.TurnaroundHours);
        // порядкові номери всіх CITO організації за часом створення (а не замовлення: його змінює підготовка стенду) — стабільні між запусками,
        // нові CITO додаються в кінець, тож повторний запуск дає ті самі цілі
        var citoSequence = (await _db.Orders.AsNoTracking().Where(o => o.IsUrgentCito && o.PathologyKind == null && o.LabDepartment == null)
                .OrderBy(o => o.CreatedOn).ThenBy(o => o.Id).Select(o => o.Id).ToListAsync())
            .Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        var count = 0;
        foreach (var chunk in orders.Chunk(2000))
        {
            var chunkIds = chunk.Select(o => o.Id).ToList();
            var profilesOf = (await _db.OrderTests.AsNoTracking().Where(t => chunkIds.Contains(t.OrderId) && t.ProfileId != null)
                    .Select(t => new { t.OrderId, t.ProfileId }).Distinct().ToListAsync())
                .ToLookup(x => x.OrderId, x => x.ProfileId!);
            var ids = new List<string>();
            var factors = new List<double>();
            foreach (var o in chunk)
            {
                var total = (o.ReleasedAt!.Value - o.OrderDatetime).TotalMinutes;
                if (total <= 0) continue;
                double norm = 24 * 60;
                var fromProfiles = profilesOf[o.Id].Where(profileHours.ContainsKey).Select(p => Math.Max(MinProfileNormHours, profileHours[p]) * 60.0).ToList();
                if (fromProfiles.Count > 0) norm = fromProfiles.Min();
                if (o.SlaDueAt.HasValue) norm = Math.Min(norm, Math.Max(30, (o.SlaDueAt.Value - o.OrderDatetime).TotalMinutes));
                var target = TargetMinutes(o.Id, o.IsUrgentCito, norm, citoSequence.TryGetValue(o.Id, out var k) ? k : (int?)null);
                if (Math.Abs(target - total) < 0.5) continue;
                ids.Add(o.Id);
                factors.Add(target / total);
                count++;
                var d = o.OrderDatetime.Date;
                if (from == null || d < from) from = d;
                if (to == null || d > to) to = d;
            }
            if (ids.Count > 0) await ScaleTimelineAsync(ids, factors);
        }
        return (count, from, to);
    }

    /// <summary>
    /// Масштабує хронологію замовлень відносно часу замовлення (t0 + (x − t0) · f): пробірки, тести, результати, дзвінки, саме замовлення.
    /// Ті самі поля, що й раніше змінювались через трекер; NULL лишається NULL.
    /// </summary>
    private async Task ScaleTimelineAsync(List<string> ids, List<double> factors)
    {
        if (!_db.Database.IsNpgsql()) { await ScaleTimelineTrackedAsync(ids, factors); return; }
        // ідентифікатори — рядки (стовпці id — varchar), тож масив text[]
        const string src = "FROM unnest(@ids, @fs) AS r(id, f) JOIN lab_order o ON o.id = r.id";
        static string S(string col) => $"{col} = o.order_datetime + (x.{col} - o.order_datetime) * r.f";
        var sql = new[]
        {
            $"UPDATE lab_order_sample x SET {S("collected_at")}, {S("received_at")} {src} WHERE x.order_id = r.id",
            $"UPDATE lab_order_test x SET {S("analysis_started_at")}, {S("released_at")} {src} WHERE x.order_id = r.id",
            $"UPDATE lab_test_result x SET {S("entered_at")}, {S("measured_at")}, {S("verified_at")} {src} JOIN lab_order_test t ON t.order_id = r.id WHERE x.order_test_id = t.id",
            $"UPDATE lab_panic_call x SET {S("notified_at")}, {S("created_on")} {src} WHERE x.order_id = r.id",
            // саме замовлення — останнім: попередні команди беруть t0 з lab_order (order_datetime не змінюється)
            "UPDATE lab_order x SET completed_at = x.order_datetime + (x.completed_at - x.order_datetime) * r.f, released_at = x.order_datetime + (x.released_at - x.order_datetime) * r.f FROM unnest(@ids, @fs) AS r(id, f) WHERE x.id = r.id"
        };
        foreach (var command in sql)
            await _db.Database.ExecuteSqlRawAsync(command,
                new Npgsql.NpgsqlParameter("ids", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = ids.ToArray() },
                new Npgsql.NpgsqlParameter("fs", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Double) { Value = factors.ToArray() });
    }

    /// <summary>Те саме масштабування через трекер сутностей — для провайдерів без масивів (SQLite у розробці й тестах).</summary>
    private async Task ScaleTimelineTrackedAsync(List<string> ids, List<double> factors)
    {
        var factorOf = ids.Zip(factors).ToDictionary(x => x.First, x => x.Second);
        foreach (var chunk in ids.Chunk(150))
        {
            var orders = await _db.Orders.Include(o => o.Samples).Include(o => o.Tests).ThenInclude(t => t.Result).Where(o => chunk.Contains(o.Id)).ToListAsync();
            var calls = await _db.PanicCalls.Where(p => chunk.Contains(p.OrderId)).ToListAsync();
            foreach (var o in orders)
            {
                var f = factorOf[o.Id];
                var t0 = o.OrderDatetime;
                DateTime S(DateTime x) => t0.AddMinutes((x - t0).TotalMinutes * f);
                DateTime? Sn(DateTime? x) => x.HasValue ? S(x.Value) : null;
                foreach (var s in o.Samples) { s.CollectedAt = Sn(s.CollectedAt); s.ReceivedAt = Sn(s.ReceivedAt); }
                foreach (var t in o.Tests)
                {
                    t.AnalysisStartedAt = Sn(t.AnalysisStartedAt); t.ReleasedAt = Sn(t.ReleasedAt);
                    if (t.Result is { } r) { r.EnteredAt = S(r.EnteredAt); r.MeasuredAt = Sn(r.MeasuredAt); r.VerifiedAt = Sn(r.VerifiedAt); }
                }
                o.CompletedAt = Sn(o.CompletedAt); o.ReleasedAt = Sn(o.ReleasedAt);
                foreach (var c in calls.Where(c => c.OrderId == o.Id)) { c.NotifiedAt = S(c.NotifiedAt); c.CreatedOn = S(c.CreatedOn); }
            }
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// A5: демо-дані не містять автоверифікованих відхилень — раніше засіяні результати поза нормою позначаються верифікованими лікарем
    /// (за правилом лабораторії відхилення верифікує людина). Нормальні результати не змінюються.
    /// </summary>
    public Task<int> FixAutoVerifiedDeviationsAsync() => DemoAutoVerifyRepair.RunAsync(_db, HoklDemoSeeder.EmployeeId("doctor1"), _log);

    /// <summary>G1 (маркер hokl.g1.tat): норма профілів не менша за 4 год, час усіх виданих замовлень — до реалістичних значень, добові агрегати перебудовуються. Замовлення не видаляються.</summary>
    public async Task<int> RetimeTatAsync()
    {
        var now = DateTime.UtcNow;
        await _db.Profiles.Where(p => p.TurnaroundHours < MinProfileNormHours).ExecuteUpdateAsync(u => u.SetProperty(p => p.TurnaroundHours, MinProfileNormHours));
        var (count, from, to) = await RetimeAsync(null, now.AddHours(-3), null, null);
        await RebuildKpiAsync(from, to);
        _log.LogInformation("ХОКЛ G1: час виконання підігнано в {Count} направленнях", count);
        return count;
    }

    // ------------------------------------------------------------------ агрегати показників сирого вікна

    private async Task RebuildKpiAsync(DateTime? from, DateTime? to)
    {
        if (from == null || to == null) return;
        if (!await _db.SeedMarkers.AnyAsync(m => m.Code == SeedService.MarkerCode(HoklDemoSeeder.KpiMarker))) return;
        var zone = LabClock.Zone(null);
        await new KpiDailyService(_db).RebuildAsync(from.Value.ToLab(zone).Date.AddDays(-1), to.Value.ToLab(zone).Date.AddDays(1));
    }
}
