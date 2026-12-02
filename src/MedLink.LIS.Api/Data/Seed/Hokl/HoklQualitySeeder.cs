// =============================================================================
// Контроль якості демо-організації ХОКЛ (маркер hokl.quality): контрольні матеріали двох рівнів на приладах, довідник TEa,
// результати ВКЯ за 30 діб (дві серії на добу) із закладеними порушеннями правил Вестгарда (1_3s, 2_2s, R_4s, 4_1s, 10_x),
// блокування приладів і розблокування лікарем з причиною та коригувальною дією, журнал калібрувань, події на картах,
// програми й раунди зовнішньої оцінки якості (z-score, порівняння з групою). Ідемпотентний: кожен блок має власну перевірку
// наявності, тож його можна повторно запускати на існуючій базі (дозаповнення без видалення історії).
// =============================================================================
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public sealed class HoklQualitySeeder
{
    public const string Marker = "hokl.quality";

    private readonly LisDbContext _db;
    private readonly IServiceProvider _services;
    private readonly ILogger<HoklQualitySeeder> _log;
    private readonly Random _r = new(20261202);

    public HoklQualitySeeder(LisDbContext db, IServiceProvider services, ILogger<HoklQualitySeeder> log)
    {
        _db = db; _services = services; _log = log;
    }

    private static string Id(string key) => DeterministicGuid.For("hokl:quality:" + key);

    public async Task<int> SeedAsync()
    {
        var analyzers = await _db.Analyzers.AsNoTracking().ToDictionaryAsync(a => a.Code, a => a.Id);
        if (!analyzers.ContainsKey("OKL-HEMA")) return 0;
        var n = 0;
        n += await SeedTeaAsync(analyzers);
        n += await SeedMaterialsAsync(analyzers);
        n += await SeedResultsAsync(analyzers);
        n += await SeedCalibrationsAsync(analyzers);
        n += await SeedEventsAsync(analyzers);
        n += await SeedEqaAsync(analyzers);
        return n;
    }

    // ------------------------------------------------------------------ TEa

    private async Task<int> SeedTeaAsync(Dictionary<string, string> analyzers)
    {
        var have = (await _db.QcTea.AsNoTracking().Where(t => t.ValidTo == null).Select(t => t.AnalyzerId + "|" + t.TestCode).ToListAsync()).ToHashSet();
        var added = 0;
        foreach (var a in HoklQualityData.Analyzers)
        {
            if (!analyzers.TryGetValue(a.AnalyzerCode, out var analyzerId)) continue;
            foreach (var t in a.Tests)
            {
                if (!have.Add(analyzerId + "|" + t.Test)) continue;
                _db.QcTea.Add(new LabQcTea
                {
                    Id = Id($"tea:{a.AnalyzerCode}:{t.Test}"), TestCode = t.Test, AnalyzerId = analyzerId, TeaPct = t.TeaPct, Unit = "%", Source = t.TeaPct <= 6 ? TeaSources.EflmDesirable : TeaSources.Clia2024,
                    ValidFrom = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), ApprovedAt = new DateTime(2026, 1, 9, 0, 0, 0, DateTimeKind.Utc),
                    ApprovedById = HoklDemoSeeder.EmployeeId("head"), ApprovedByName = "Савчук І. П.", Comment = "Затверджено наказом по лабораторії"
                });
                added++;
            }
        }
        if (added > 0) await _db.SaveChangesAsync();
        return added;
    }

    // ------------------------------------------------------------------ матеріали

    private static int Decimals(double sd) => Math.Clamp(1 - (int)Math.Floor(Math.Log10(Math.Max(sd, 1e-9))), 0, 5);
    private static (double Mean, double Sd) Target(HoklQcTest t, int level)
    {
        var mean = level == 1 ? t.Mean1 : t.Mean2;
        var cv = level == 1 ? t.CvPct * 1.2 : t.CvPct;
        var sd = mean * cv / 100;
        var d = Decimals(sd);
        return (mean, Math.Round(sd, d));
    }

    private async Task<int> SeedMaterialsAsync(Dictionary<string, string> analyzers)
    {
        var lots = (await _db.QcMaterials.AsNoTracking().Select(m => m.Id).ToListAsync()).ToHashSet();
        var now = DateTime.UtcNow;
        var added = 0;
        foreach (var a in HoklQualityData.Analyzers)
        {
            if (!analyzers.TryGetValue(a.AnalyzerCode, out var analyzerId)) continue;
            foreach (var level in new[] { 1, 2 })
            {
                var id = Id($"material:{a.AnalyzerCode}:{level}");
                if (lots.Contains(id)) continue;
                var m = new LabQcMaterial
                {
                    Id = id, AnalyzerId = analyzerId, Name = $"{a.MaterialName}, рівень {level}", Level = level == 1 ? "LEVEL_1_LOW" : "LEVEL_2_NORMAL", LotNumber = $"{a.LotPrefix}{level}-2611{level}",
                    Manufacturer = a.Manufacturer, ExpiryDate = now.Date.AddMonths(9), OpenedAt = now.Date.AddDays(-26), OpenStabilityDays = 45, IsActive = true
                };
                foreach (var t in a.Tests)
                {
                    var (mean, sd) = Target(t, level);
                    m.Targets.Add(new LabQcTarget { Id = Id($"target:{a.AnalyzerCode}:{level}:{t.Test}"), QcMaterialId = id, TestCode = t.Test, TargetMean = mean, TargetSd = sd, Unit = t.Unit, TeaPct = t.TeaPct });
                }
                _db.QcMaterials.Add(m);
                added++;
            }
        }
        if (added > 0) await _db.SaveChangesAsync();
        return added;
    }

    // ------------------------------------------------------------------ результати й порушення

    private sealed record Series(LabQcMaterial Material, LabQcTarget Target, HoklQcViolation? Violation);

    private static List<DateTime> RunTimes(DateTime now)
    {
        var list = new List<DateTime>();
        for (var d = HoklQualityData.Days - 1; d >= 0; d--)
            foreach (var h in new[] { 5.5, 17.5 })
            {
                var t = now.Date.AddDays(-d).AddHours(h);
                if (t <= now.AddMinutes(-20)) list.Add(t);
            }
        return list;
    }

    private async Task<int> SeedResultsAsync(Dictionary<string, string> analyzers)
    {
        var materialIds = HoklQualityData.Analyzers.SelectMany(a => new[] { 1, 2 }.Select(l => Id($"material:{a.AnalyzerCode}:{l}"))).ToList();
        var seeded = (await _db.QcResults.AsNoTracking().Where(r => materialIds.Contains(r.QcMaterialId)).Select(r => r.QcMaterialId).Distinct().ToListAsync()).ToHashSet();
        var materials = await _db.QcMaterials.Include(m => m.Targets).Where(m => materialIds.Contains(m.Id) && !seeded.Contains(m.Id)).ToListAsync();
        if (materials.Count == 0) return 0;

        var now = DateTime.UtcNow;
        var runs = RunTimes(now);
        var codes = analyzers.ToDictionary(x => x.Value, x => x.Key);
        var techDay = HoklDemoSeeder.EmployeeId("tech2"); var techNight = HoklDemoSeeder.EmployeeId("tech1");
        var doctorKdl = HoklDemoSeeder.EmployeeId("doctor1"); var doctorUrg = HoklDemoSeeder.EmployeeId("doctor2");
        var nonconformities = _services.GetRequiredService<NonconformityService>();
        var count = 0;

        foreach (var material in materials.OrderBy(m => m.AnalyzerId).ThenBy(m => m.Level))
        {
            var analyzerCode = codes[material.AnalyzerId];
            var level = material.Level == "LEVEL_1_LOW" ? 1 : 2;
            var urgent = analyzerCode.StartsWith("OKL-ABL800", StringComparison.Ordinal);
            foreach (var target in material.Targets.OrderBy(t => t.TestCode))
            {
                var violation = HoklQualityData.Violations.FirstOrDefault(v => v.AnalyzerCode == analyzerCode && v.Test == target.TestCode && v.Level == level);
                var window = new List<double>();
                var bias = (_r.NextDouble() - 0.5) * 0.5;
                var decimals = Decimals(target.TargetSd);
                var plan = new Dictionary<int, double>();
                if (violation != null)
                {
                    var start = violation.DaysAgo == 0 ? runs.Count - violation.Z.Length : Math.Min((HoklQualityData.Days - 1 - violation.DaysAgo) * 2 + violation.Run, runs.Count - violation.Z.Length);
                    for (var i = 0; i < violation.Z.Length; i++) plan[start + i] = violation.Z[i];
                }

                var resolvedGroup = new List<LabQcResult>();
                for (var i = 0; i < runs.Count; i++)
                {
                    var t = runs[i].AddMinutes(level == 1 ? 0 : 6);
                    var planned = plan.TryGetValue(i, out var pz);
                    double value;
                    WestgardResult eval;
                    if (planned)
                    {
                        value = Math.Round(target.TargetMean + pz * target.TargetSd, decimals);
                        eval = Evaluate(window, value, target);
                    }
                    else
                    {
                        (value, eval) = Draw(window, target, bias, decimals);
                    }
                    var operatorId = urgent && runs[i].Hour >= 14 ? techNight : techDay;
                    var res = new LabQcResult
                    {
                        Id = Id($"result:{material.Id}:{target.TestCode}:{i}"), QcMaterialId = material.Id, AnalyzerId = material.AnalyzerId, TestCode = target.TestCode, MeasuredValue = value,
                        TargetMean = target.TargetMean, TargetSd = target.TargetSd, ZScore = Math.Round(eval.ZScore, 3), ViolatedRules = eval.ViolatedRules, IsWarning = eval.IsWarning,
                        IsRejection = eval.IsRejection, RunAt = t, OperatorId = operatorId, CreatedOn = t
                    };
                    _db.QcResults.Add(res);
                    window.Add(value); if (window.Count > 11) window.RemoveAt(0);
                    count++;
                    if (!planned) continue;
                    resolvedGroup.Add(res);
                    if (i != plan.Keys.Max()) continue;

                    // закладене порушення: перевірка, що правило справді спрацювало, блокування і (для неактивних) розблокування
                    if (!eval.ViolatedRules.Contains(violation!.Rule)) throw new InvalidOperationException($"Закладене порушення {violation.Rule} ({analyzerCode}/{target.TestCode}) не спрацювало: [{string.Join(",", eval.ViolatedRules)}]");
                    var lockout = new LabAnalyzerLockout
                    {
                        Id = Id($"lockout:{material.Id}:{target.TestCode}"), AnalyzerId = material.AnalyzerId, TestCode = target.TestCode, QcResultId = res.Id, StartedAt = t,
                        Reason = $"ВКЯ {material.Name} (лот {material.LotNumber}): порушено {string.Join(", ", eval.ViolatedRules.Where(WestgardRules.IsRejection))}; z={eval.ZScore:+0.00;-0.00}",
                        CreatedOn = t
                    };
                    lockout.Violations = new List<LockoutViolation> { new() { QcResultId = res.Id, At = t, Value = value, Z = Math.Round(eval.ZScore, 3), Rules = eval.ViolatedRules.Where(WestgardRules.IsRejection).ToList() } };
                    res.LockoutEnforced = true; res.LockoutId = lockout.Id;
                    _db.Lockouts.Add(lockout);
                    await _db.SaveChangesAsync();
                    await nonconformities.RegisterQcLockoutAsync(lockout);
                    if (!violation.Active)
                    {
                        var by = urgent ? doctorUrg : doctorKdl;
                        var at = t.AddHours(3);
                        lockout.ResolvedAt = at; lockout.ResolvedById = by; lockout.Cause = violation.Cause; lockout.Action = violation.Action;
                        foreach (var p in resolvedGroup) { p.ResolvedAt = at; p.ResolvedById = by; p.ResolutionAction = violation.Action; }
                        lockout.ProtocolText = "ПРОТОКОЛ РОЗБЛОКУВАННЯ АНАЛІЗАТОРА\n" +
                            $"Аналізатор: {(await _db.Analyzers.AsNoTracking().Where(a => a.Id == material.AnalyzerId).Select(a => a.Name).FirstAsync())} ({analyzerCode})\nТест: {target.TestCode}\n" +
                            $"Блокування: {t:dd.MM.yyyy HH:mm} UTC — {lockout.Reason}\n" +
                            $"Правила Вестгарда: {string.Join("; ", eval.ViolatedRules.Distinct().Select(WestgardEvaluator.Describe))}\n" +
                            $"Причина (root cause): {violation.Cause}\nКоригувальна дія: {violation.Action}\nПовторних порушень під час блокування: 0\n" +
                            $"Розблоковано: {at:dd.MM.yyyy HH:mm} UTC";
                        await nonconformities.ApplyLockoutResolutionAsync(lockout, violation.Cause, violation.Action);
                        // контрольне вимірювання після коригувальної дії — у нормі
                        var repeat = Math.Round(target.TargetMean + 0.2 * target.TargetSd, decimals);
                        _db.QcResults.Add(new LabQcResult
                        {
                            Id = Id($"result:{material.Id}:{target.TestCode}:repeat"), QcMaterialId = material.Id, AnalyzerId = material.AnalyzerId, TestCode = target.TestCode, MeasuredValue = repeat,
                            TargetMean = target.TargetMean, TargetSd = target.TargetSd, ZScore = Math.Round((repeat - target.TargetMean) / target.TargetSd, 3), RunAt = at.AddMinutes(25), OperatorId = by, CreatedOn = at
                        });
                        count++;
                        window.Clear();
                    }
                    else
                    {
                        lockout.Comment = "Очікує перевірки лікаря: розблокування з причиною та коригувальною дією";
                    }
                    await _db.SaveChangesAsync();
                }
            }
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
        }
        return count;
    }

    private static WestgardResult Evaluate(List<double> window, double value, LabQcTarget t)
    {
        var series = new List<double>(window) { value };
        return WestgardEvaluator.EvaluateActive(series, t.TargetMean, t.TargetSd, WestgardRules.Default);
    }

    private (double Value, WestgardResult Eval) Draw(List<double> window, LabQcTarget target, double bias, int decimals)
    {
        var prevZ = window.Count == 0 ? 0 : (window[^1] - target.TargetMean) / target.TargetSd;
        for (var attempt = 0; attempt < 60; attempt++)
        {
            var z = bias + Gauss() * 0.8;
            if (Math.Abs(prevZ) < 1.5 && _r.NextDouble() < 0.025) z = (_r.NextDouble() < 0.5 ? -1 : 1) * (2.05 + _r.NextDouble() * 0.3); // одиничне попередження 1_2s
            z = Math.Clamp(z, -2.4, 2.4);
            var value = Math.Round(target.TargetMean + z * target.TargetSd, decimals);
            var eval = Evaluate(window, value, target);
            if (!eval.IsRejection) return (value, eval);
        }
        var fallback = Math.Round(target.TargetMean + (window.Count > 0 && window[^1] > target.TargetMean ? -0.3 : 0.3) * target.TargetSd, decimals);
        return (fallback, Evaluate(window, fallback, target));
    }

    private double Gauss() => Math.Sqrt(-2 * Math.Log(1 - _r.NextDouble())) * Math.Cos(2 * Math.PI * _r.NextDouble());

    // ------------------------------------------------------------------ калібрування й події

    private async Task<int> SeedCalibrationsAsync(Dictionary<string, string> analyzers)
    {
        var have = (await _db.Calibrations.AsNoTracking().Select(c => c.Id).ToListAsync()).ToHashSet();
        var lots = await _db.ReagentLots.AsNoTracking().Where(l => l.AnalyzerId != null && l.TestCode != null).Select(l => new { l.Id, l.AnalyzerId, l.TestCode }).ToListAsync();
        var now = DateTime.UtcNow.Date;
        var added = 0;
        var i = 0;
        foreach (var c in HoklQualityData.Calibrations)
        {
            i++;
            var id = Id($"calibration:{i}");
            if (have.Contains(id) || !analyzers.TryGetValue(c.AnalyzerCode, out var analyzerId)) continue;
            var performed = now.AddDays(-c.DaysAgo).AddHours(8).AddMinutes(i % 6 * 7);
            var urgent = c.AnalyzerCode.StartsWith("OKL-ABL800", StringComparison.Ordinal);
            _db.Calibrations.Add(new LabCalibration
            {
                Id = id, AnalyzerId = analyzerId, TestCode = c.Test, ReagentLotId = lots.FirstOrDefault(l => l.AnalyzerId == analyzerId && l.TestCode == c.Test)?.Id,
                CalibratorName = c.Calibrator, CalibratorLot = c.Lot, PerformedAt = performed, Accepted = c.Accepted, RejectReason = c.Accepted ? null : c.RejectReason,
                ValidUntil = performed.AddDays(c.ValidDays), NextDueAt = performed.AddDays(c.ValidDays), PerformedById = HoklDemoSeeder.EmployeeId(urgent ? "tech1" : "tech2"),
                Comment = c.Comment, CreatedOn = performed
            });
            added++;
        }
        if (added > 0) await _db.SaveChangesAsync();
        return added;
    }

    private async Task<int> SeedEventsAsync(Dictionary<string, string> analyzers)
    {
        var have = (await _db.QcEvents.AsNoTracking().Where(e => e.Source == "HOKL").Select(e => e.SourceRef).ToListAsync()).ToHashSet();
        var added = 0;
        var i = 0;
        foreach (var e in HoklQualityData.QcEvents)
        {
            i++;
            var key = "hokl:qcevent:" + i;
            if (have.Contains(key) || !analyzers.TryGetValue(e.Analyzer, out var analyzerId)) continue;
            _db.QcEvents.Add(new LabQcEvent
            {
                Id = Id("event:" + i), AnalyzerId = analyzerId, EventType = e.Type, OccurredAt = DateTime.UtcNow.Date.AddDays(-e.DaysAgo).AddHours(9), Description = e.Text,
                PerformedById = HoklDemoSeeder.EmployeeId("tech2"), PerformedByName = "Мороз Т. М.", Source = "HOKL", SourceRef = key
            });
            added++;
        }
        if (added > 0) await _db.SaveChangesAsync();
        return added;
    }

    // ------------------------------------------------------------------ ЗОЯ

    private async Task<int> SeedEqaAsync(Dictionary<string, string> analyzers)
    {
        var eqa = _services.GetRequiredService<EqaService>();
        var added = 0;
        foreach (var p in HoklQualityData.EqaPrograms)
        {
            var program = await _db.EqaPrograms.AsNoTracking().FirstOrDefaultAsync(x => x.Name == p.Name && x.Provider == p.Provider);
            string programId;
            if (program != null) programId = program.Id;
            else
            {
                await eqa.CreateProgramAsync(new EqaProgramRequest
                {
                    Provider = p.Provider, Name = p.Name, ParticipantId = p.Participant, ContractNumber = "ЗОЯ-2026/" + p.Participant[^3..], PeriodFrom = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    PeriodTo = new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc), RoundsPerYear = 4, ContactPerson = "Лисенко О. В.", CapaOnRepeatedQuestionable = true, IsActive = true,
                    Analytes = p.Analytes.Select(a => new EqaAnalyteRequest
                    {
                        TestCode = a.Test, AnalyzerId = analyzers.GetValueOrDefault(a.AnalyzerCode), ProviderAnalyteCode = a.Test, Method = "Прилад лабораторії", ProviderUnit = a.Unit, ConversionFactor = 1
                    }).ToList()
                });
                programId = await _db.EqaPrograms.AsNoTracking().Where(x => x.Name == p.Name && x.Provider == p.Provider).Select(x => x.Id).FirstAsync();
                added++;
            }
            var analytes = await _db.EqaAnalytes.AsNoTracking().Where(a => a.ProgramId == programId).ToListAsync();
            foreach (var r in HoklQualityData.EqaRounds.Where(x => x.Program == p.Key))
            {
                if (await _db.EqaRounds.AnyAsync(x => x.ProgramId == programId && x.RoundNumber == r.Number)) continue;
                await SeedRoundAsync(eqa, programId, p, analytes, r);
                added++;
            }
        }
        return added;
    }

    private async Task SeedRoundAsync(EqaService eqa, string programId, HoklQualityData.HoklEqaProgram p, List<LabEqaAnalyte> analytes, HoklQualityData.HoklEqaRound r)
    {
        var received = DateTime.UtcNow.Date.AddDays(-r.ReceivedDaysAgo).AddHours(9);
        await eqa.CreateRoundAsync(new EqaRoundRequest { ProgramId = programId, RoundNumber = r.Number, ReceivedAt = received, DueAt = received.AddDays(21), SampleCodes = new List<string> { r.Number + "-A", r.Number + "-B" }, Comment = null });
        var round = await _db.EqaRounds.Include(x => x.Samples).FirstAsync(x => x.ProgramId == programId && x.RoundNumber == r.Number);
        var results = await _db.EqaResults.Where(x => x.RoundId == round.Id).ToListAsync();
        var sampleA = round.Samples.First(s => s.SampleCode.EndsWith("-A")).Id;

        double[] ZOf(LabEqaResult x) => x.SampleId == sampleA ? r.ZA : r.ZB;
        double Assigned(LabEqaResult x, HoklQualityData.HoklEqaAnalyte a) => x.SampleId == sampleA ? a.MeanA : a.MeanB;
        HoklQualityData.HoklEqaAnalyte Plan(LabEqaResult x) => p.Analytes.First(a => a.Test == x.TestCode);
        int Index(LabEqaResult x) => Array.FindIndex(p.Analytes, a => a.Test == x.TestCode);

        foreach (var x in results)
        {
            var a = Plan(x);
            var assigned = Assigned(x, a);
            var sigma = assigned * a.PtCvPct / 100;
            var value = r.Stage == "OPEN" ? assigned * (1 + (_r.NextDouble() - 0.5) * 0.02) : assigned + ZOf(x)[Index(x)] * sigma;
            await eqa.SetResultAsync(x.Id, new EqaResultValueRequest { MeasuredValue = Math.Round(value, Math.Min(5, Decimals(sigma) + 1)) });
            var row = await _db.EqaResults.FirstAsync(e => e.Id == x.Id);
            row.MeasuredAt = received.AddDays(4);
        }
        await _db.SaveChangesAsync();
        if (r.Stage == "OPEN") return;

        await eqa.SubmitAsync(round.Id);
        if (r.Stage != "SUBMITTED")
        {
            var items = results.Select(x =>
            {
                var a = Plan(x);
                var assigned = Assigned(x, a);
                var sigma = assigned * a.PtCvPct / 100;
                var z = ZOf(x)[Index(x)];
                var peerSd = sigma * 0.9;
                return new EqaEvaluationItem
                {
                    ResultId = x.Id, AssignedValue = assigned, SigmaPt = sigma, PeerMean = assigned + (_r.NextDouble() - 0.5) * 0.4 * sigma, PeerSd = peerSd, Participants = 38 + _r.Next(70),
                    ProviderEvaluation = Math.Abs(z) <= 2 ? "SATISFACTORY" : Math.Abs(z) < 3 ? "QUESTIONABLE" : "UNSATISFACTORY"
                };
            }).ToList();
            await eqa.EvaluateAsync(round.Id, new EqaEvaluationRequest { InProviderUnits = false, Items = items });
            if (r.Stage == "CLOSED") await eqa.CloseAsync(round.Id, new EqaCloseRequest());
        }

        // дати подій раунду відповідають його історії
        var rr = await _db.EqaRounds.FirstAsync(x => x.Id == round.Id);
        rr.SubmittedAt = received.AddDays(8);
        if (rr.ClosedAt != null) rr.ClosedAt = received.AddDays(26);
        foreach (var x in await _db.EqaResults.Where(e => e.RoundId == round.Id && e.EvaluatedAt != null).ToListAsync()) x.EvaluatedAt = received.AddDays(20);
        await _db.SaveChangesAsync();
    }
}
