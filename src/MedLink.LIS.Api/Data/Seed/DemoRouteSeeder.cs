// =============================================================================
// Демо-дані ресурсної моделі послуги й технологічних карт (ТЗ розд. 40). Окремий ідемпотентний сидер (маркер demo.route.v1): не змінює типові
// налаштування, на які спираються тести, і не чіпає наявні маршрути/ставки за тими самими кодами. Усі дані вигадані.
//  • ставки посад, приладів і приміщень; ресурси кількох показників (персонал, обладнання, приміщення з умовами);
//  • маршрути R-BIOCHEM-STD (біохімія), R-HEM-EXPRESS (гематологія), R-GENERAL (загальний) з нормами, чек-листами й реакціями;
//  • історичні події етапів для наявних демо-проб (завантаження вузького місця «аналіз на приладі») і журнал порушень з причинами.
// Запускається з TenantSeeder для демо-організації лише за Lab:SeedDemoData=true і Lab:DemoExtended=true. У бойовій конфігурації не виконується.
// =============================================================================
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

public sealed class DemoRouteSeeder
{
    public const string Marker = "demo.route.v1";
    private readonly LisDbContext _db;
    private readonly ILogger<DemoRouteSeeder> _log;

    public DemoRouteSeeder(LisDbContext db, ILogger<DemoRouteSeeder> log) { _db = db; _log = log; }

    public async Task SeedAsync()
    {
        if (!await _db.Employees.AnyAsync(e => e.Id == DemoDataSeeder.Admin)) return;
        if (await _db.SeedMarkers.AnyAsync(m => m.Code == SeedService.MarkerCode(Marker))) return;
        await using var tx = await _db.BeginNestedAsync();
        try
        {
            await SeedRatesAsync();
            await SeedResourcesAsync();
            await SeedRoutesAsync();
            await _db.SaveChangesAsync();
            await SeedHistoryAsync();
            _db.SeedMarkers.Add(new LabSeedMarker { Code = SeedService.MarkerCode(Marker), Note = "Демо-дані: ресурси послуг і технологічні карти", AppliedOn = DateTime.UtcNow });
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _db.ChangeTracker.Clear();
            _log.LogError(ex, "Демо-дані маршрутів і ресурсів не створено");
        }
    }

    private async Task SeedRatesAsync()
    {
        var rates = new (string Kind, string Code, string Name, decimal Rate)[]
        {
            (RateKinds.Position, "LAB_DOCTOR", "Лікар-лаборант", 320m), (RateKinds.Position, "LAB_TECH", "Лаборант", 190m), (RateKinds.Position, "NURSE", "Медична сестра (забір)", 150m),
            (RateKinds.Equipment, "ANALYZER_BIOCHEM", "Біохімічний аналізатор", 420m), (RateKinds.Equipment, "ANALYZER_HEM", "Гематологічний аналізатор", 380m), (RateKinds.Equipment, "CENTRIFUGE", "Центрифуга", 40m),
            (RateKinds.Room, "BOX", "Процедурний бокс", 60m), (RateKinds.Room, "LAMINAR", "Ламінарний бокс", 140m)
        };
        foreach (var r in rates)
            if (!await _db.ResourceRates.AnyAsync(x => x.Kind == r.Kind && x.Code == r.Code))
                _db.ResourceRates.Add(new LabResourceRate { Kind = r.Kind, Code = r.Code, Name = r.Name, HourlyRate = r.Rate });
    }

    private async Task SeedResourcesAsync()
    {
        var analyzer = await _db.Analyzers.AsNoTracking().OrderBy(a => a.Code).Select(a => a.Id).FirstOrDefaultAsync();
        var codes = new[] { "GLU", "ALT", "AST", "CREA", "HGB", "WBC" };
        var tests = await _db.Tests.AsNoTracking().Where(t => codes.Contains(t.Code)).Select(t => t.Code).ToListAsync();
        foreach (var code in tests)
        {
            if (await _db.ServiceResources.AnyAsync(r => r.TestCode == code)) continue;
            var hem = code is "HGB" or "WBC";
            LabServiceResource R(string kind, string stage, string res, decimal min, int positions = 1, string? an = null, string? ck = null, string? cc = null, string? cond = null) =>
                new() { TestCode = code, Kind = kind, Stage = stage, ResourceCode = res, Minutes = min, PositionsPerSeries = positions, AnalyzerId = an, CompetencyKind = ck, CompetencyCode = cc, Conditions = cond };
            _db.ServiceResources.AddRange(
                R(ResourceKinds.Personnel, ResourceStages.Collection, "NURSE", 4),
                R(ResourceKinds.Personnel, ResourceStages.Preparation, "LAB_TECH", 3),
                R(ResourceKinds.Personnel, ResourceStages.Analysis, "LAB_TECH", 2, ck: "TEST", cc: code),
                R(ResourceKinds.Personnel, ResourceStages.Verification, "LAB_DOCTOR", 1.5m, ck: "TEST", cc: code),
                R(ResourceKinds.Equipment, ResourceStages.Preparation, "CENTRIFUGE", 10, 20),
                R(ResourceKinds.Equipment, ResourceStages.Analysis, hem ? "ANALYZER_HEM" : "ANALYZER_BIOCHEM", 30, 40, an: analyzer),
                R(ResourceKinds.Room, ResourceStages.Collection, "BOX", 6, cond: "Процедурний кабінет, 18–25 °C"));
        }
    }

    private async Task SeedRoutesAsync()
    {
        var analyzers = await _db.Analyzers.AsNoTracking().OrderBy(a => a.Code).Select(a => a.Id).Take(2).ToListAsync();
        var main = analyzers.FirstOrDefault();
        var alt = analyzers.Skip(1).FirstOrDefault();
        var sectionCodes = await _db.Sections.AsNoTracking().Select(s => s.Code).ToListAsync();

        async Task Add(string code, string name, string? section, bool isDefault, int escalation, List<LabRouteStep> steps)
        {
            if (await _db.RouteMaps.AnyAsync(r => r.Code == code)) return;
            if (section != null && !sectionCodes.Contains(section)) return;
            var r = new LabRouteMap { Code = code, Name = name, SectionCode = section, IsDefault = isDefault, EscalationMinutes = escalation };
            _db.RouteMaps.Add(r);
            var seq = 0;
            foreach (var s in steps) { s.RouteId = r.Id; s.Seq = ++seq; _db.RouteSteps.Add(s); }
        }

        LabRouteStep Step(string code, string name, int norm, int wait, int tol, bool required = true, string? role = null, string? analyzer = null, string? altAnalyzers = null,
            string[]? checklist = null, params RouteReaction[] reactions)
        {
            var st = new LabRouteStep { StageCode = code, Name = name, NormMinutes = norm, NormWaitMinutes = wait, ToleranceMinutes = tol, IsRequired = required, RoleCode = role, AnalyzerId = analyzer, AltAnalyzerIds = altAnalyzers };
            st.Checklist = (checklist ?? Array.Empty<string>()).Select(c => new RouteChecklistItem { Text = c }).ToList();
            st.Reactions = reactions.ToList();
            return st;
        }

        await Add("R-BIOCHEM-STD", "Біохімія: стандартний маршрут", "BIOCHEM", true, 30, new()
        {
            Step("REGISTERED", "Реєстрація", 5, 5, 5, role: "REGISTRAR", checklist: new[] { "Перевірено ПІБ і дату народження", "Підтверджено перелік досліджень" }),
            Step("COLLECTED", "Забір", 10, 20, 10, role: "NURSE", checklist: new[] { "Ідентифікацію пацієнта підтверджено", "Пробірку марковано біля пацієнта", "Дотримано правильної пробірки й порядку забору" },
                reactions: new RouteReaction { Trigger = RouteReactionTriggers.Cito, Action = RouteReactionActions.Priority, Note = "Термінове: забір поза чергою" }),
            Step("IN_TRANSIT", "Транспортування", 15, 15, 10, required: false, role: "LOGISTICS_COURIER", checklist: new[] { "Температурний режим збережено" }),
            Step("RECEIVED", "Приймання в лабораторії", 5, 10, 5, role: "LAB_TECH", checklist: new[] { "Перевірено цілісність і об'єм", "Відсутні ознаки гемолізу" },
                reactions: new[] { new RouteReaction { Trigger = RouteReactionTriggers.Hemolysis, Action = RouteReactionActions.Recollect, Note = "Гемоліз: повторний забір" } }),
            Step("CENTRIFUGED", "Центрифугування", 10, 5, 5, role: "LAB_TECH"),
            Step("ALIQUOTED", "Аліквотування", 5, 5, 5, required: false, role: "LAB_TECH"),
            Step("ON_ANALYZER", "Аналіз на приладі", 30, 30, 15, role: "LAB_TECH", analyzer: main, altAnalyzers: alt,
                checklist: new[] { "Контроль якості сьогодні в нормі", "Реагенти в наявності" },
                reactions: new[]
                {
                    new RouteReaction { Trigger = RouteReactionTriggers.AnalyzerDown, Action = RouteReactionActions.AltAnalyzer, AltAnalyzerId = alt, Note = "Прилад на ТО: інший прилад" },
                    new RouteReaction { Trigger = RouteReactionTriggers.AnalyzerDown, Action = RouteReactionActions.SendOut, Note = "Немає альтернативи: зовнішня лабораторія" },
                    new RouteReaction { Trigger = RouteReactionTriggers.Overdue, Action = RouteReactionActions.Escalate, Note = "Повідомити старшого зміни" }
                }),
            Step("RESULTED", "Результат введено", 10, 10, 10, role: "LAB_TECH"),
            Step("VERIFIED", "Верифікація", 15, 10, 10, role: "LAB_DOCTOR", checklist: new[] { "Перевірено критичні значення", "Перевірено дельта-контроль" }),
            Step("RELEASED", "Видача результату", 0, 0, 0, role: "LAB_DOCTOR")
        });

        await Add("R-HEM-EXPRESS", "Гематологія: експрес-маршрут", "HEMA", true, 20, new()
        {
            Step("REGISTERED", "Реєстрація", 3, 3, 3),
            Step("COLLECTED", "Забір", 8, 10, 7, role: "NURSE"),
            Step("RECEIVED", "Приймання в лабораторії", 3, 5, 5, role: "LAB_TECH"),
            Step("ON_ANALYZER", "Аналіз на приладі", 15, 10, 10, role: "LAB_TECH", analyzer: main, altAnalyzers: alt),
            Step("RESULTED", "Результат введено", 5, 5, 5),
            Step("VERIFIED", "Верифікація", 10, 5, 5, role: "LAB_DOCTOR"),
            Step("RELEASED", "Видача результату", 0, 0, 0)
        });

        await Add("R-GENERAL", "Загальний маршрут", null, true, 45, new()
        {
            Step("REGISTERED", "Реєстрація", 5, 5, 5),
            Step("COLLECTED", "Забір", 10, 20, 10),
            Step("RECEIVED", "Приймання в лабораторії", 5, 10, 5),
            Step("VERIFIED", "Верифікація", 30, 30, 15),
            Step("RELEASED", "Видача результату", 0, 0, 0)
        });
    }

    /// <summary>Історія етапів для наявних демо-проб біохімії: детерміновані тривалості, вузьке місце — очікування аналізу на приладі.</summary>
    private async Task SeedHistoryAsync()
    {
        var route = await _db.RouteMaps.AsNoTracking().FirstOrDefaultAsync(r => r.Code == "R-BIOCHEM-STD");
        if (route == null) return;
        var biochem = await _db.Sections.AsNoTracking().Where(s => s.Code == "BIOCHEM").Select(s => s.Id).FirstOrDefaultAsync();
        if (biochem == null) return;
        var testIds = await _db.Tests.AsNoTracking().Where(t => t.LabSectionId == biochem).Select(t => t.Id).ToListAsync();
        var sampleIds = await _db.OrderTests.AsNoTracking().Where(t => t.SampleId != null && testIds.Contains(t.TestId)).Select(t => t.SampleId!).Distinct().ToListAsync();
        var samples = await _db.Samples.AsNoTracking().Where(s => sampleIds.Contains(s.Id) && s.ReceivedAt != null && s.Status != SampleStatuses.Rejected).OrderBy(s => s.Barcode).Take(40).ToListAsync();
        var have = (await _db.StageEvents.AsNoTracking().Where(e => sampleIds.Contains(e.SampleId)).Select(e => e.SampleId).Distinct().ToListAsync()).ToHashSet();
        var analyzer = await _db.Analyzers.AsNoTracking().OrderBy(a => a.Code).Select(a => a.Id).FirstOrDefaultAsync();
        var now = DateTime.UtcNow;
        var i = 0;
        foreach (var s in samples.Where(s => !have.Contains(s.Id)))
        {
            i++;
            var at = s.ReceivedAt!.Value;
            var cent = at.AddMinutes(8 + i % 9);
            var onAn = cent.AddMinutes(12 + (i * 7) % 20);
            var resulted = onAn.AddMinutes(20 + (i * 11) % 75);
            if (resulted > now.AddMinutes(-1)) continue;
            _db.StageEvents.Add(new LabSampleStageEvent { SampleId = s.Id, StageCode = "CENTRIFUGED", At = cent, ById = DemoDataSeeder.Technician });
            _db.StageEvents.Add(new LabSampleStageEvent { SampleId = s.Id, StageCode = "ON_ANALYZER", At = onAn, ById = DemoDataSeeder.Technician, InstrumentId = analyzer });
            _db.StageEvents.Add(new LabSampleStageEvent { SampleId = s.Id, StageCode = "RESULTED", At = resulted, ById = DemoDataSeeder.Technician, InstrumentId = analyzer });
            // тривале очікування на приладі (понад норму 30 + очікування 30 + допуск 15) — журнал порушень із причиною
            if ((resulted - onAn).TotalMinutes > 75)
                _db.RouteDeviations.Add(new LabRouteDeviation
                {
                    SampleId = s.Id, Barcode = s.Barcode, OrderId = s.OrderId, RouteId = route.Id, StageCode = "ON_ANALYZER", Kind = RouteDeviationKinds.Overdue, DetectedAt = resulted,
                    MinutesOver = (int)Math.Round((resulted - onAn).TotalMinutes - 75), Reason = i % 2 == 0 ? "Черга на аналізаторі" : "Повторний прогін контролю якості", ExecutorId = DemoDataSeeder.Technician,
                    AnalyzerId = analyzer, EscalationLevel = 1, EscalatedAt = onAn.AddMinutes(75), EscalatedToRole = RouteEscalationRoles.ShiftSenior, ResolvedAt = resulted, ResolutionNote = "Етап завершено з простроченням"
                });
        }
    }
}
