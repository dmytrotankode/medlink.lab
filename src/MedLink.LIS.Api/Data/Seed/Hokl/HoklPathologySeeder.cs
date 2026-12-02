// =============================================================================
// Патоморфологія демо-організації ХОКЛ (маркер hokl.pathology): кілька справ патологоанатомічного відділення на пацієнтах історії ХОКЛ,
// проведених через ті самі сервіси, що й у роботі (направлення → приймання → вирізка → проводка … → висновок). Одна операційна справа
// доходить до скелець зі знімками з DemoAssets/wsi та анотаціями патологоанатома — переглядач скелець видно в ХОКЛ.
// =============================================================================
using System.Text.Json;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public sealed class HoklPathologySeeder
{
    public const string Marker = "hokl.pathology";

    private readonly LisDbContext _db;
    private readonly PathologyService _path;
    private readonly EhealthSignService _sign;
    private readonly SlideViewerDemoSeeder _slides;
    private readonly ICurrentEmployee _current;
    private readonly ILogger<HoklPathologySeeder> _log;

    public HoklPathologySeeder(LisDbContext db, PathologyService path, EhealthSignService sign, SlideViewerDemoSeeder slides, ICurrentEmployee current, ILogger<HoklPathologySeeder> log)
    {
        _db = db; _path = path; _sign = sign; _slides = slides; _current = current; _log = log;
    }

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static JsonElement Form(DateTime at) => JsonSerializer.SerializeToElement(new
    {
        parent = "Департамент охорони здоров'я Харківської обласної державної адміністрації", facility = HoklData.LegalName + ", " + HoklData.Address,
        edrpou = HoklData.Edrpou, date = at.ToString("dd.MM.yyyy"), time = at.ToString("HH:mm")
    });

    private static PathObjectRequest Obj(string mark, string what, double fixHoursAgo, string fix = "10% нейтральний формалін") =>
        new() { Mark = mark, Description = what, Fixative = fix, FixationStartAt = DateTime.UtcNow.AddHours(-fixHoursAgo), TakenAt = DateTime.UtcNow.AddHours(-fixHoursAgo - 0.2), Labeled = true };

    /// <summary>Засіює справи, якщо їх ще немає. Повертає кількість створених справ.</summary>
    public async Task<int> SeedAsync()
    {
        if (!await _db.PathMaterialTypes.AnyAsync()) return 0;
        var admin = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == HoklDemoSeeder.EmployeeId("admin"));
        var registrar = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == HoklDemoSeeder.EmployeeId("path-registrar"));
        var pathologist = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == HoklDemoSeeder.EmployeeId("pathologist"));
        var histotech = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == HoklDemoSeeder.EmployeeId("histotech"));
        if (admin == null || registrar == null || pathologist == null || histotech == null) return 0;
        var women = await _db.Patients.AsNoTracking().Where(p => p.Sex == "female").OrderBy(p => p.Id).Select(p => p.Id).Take(3).ToListAsync();
        var men = await _db.Patients.AsNoTracking().Where(p => p.Sex == "male").OrderBy(p => p.Id).Select(p => p.Id).Take(2).ToListAsync();
        if (women.Count < 3 || men.Count < 2) return 0;

        void As(OrgEmployee e) { _current.Set(e, e.Id, "seed"); _db.CurrentUserId = e.Id; }
        async Task<string> Create(PathologyReferralRequest req)
        {
            As(registrar);
            var created = JsonSerializer.SerializeToElement(await _path.CreateReferralAsync(req), WebJson);
            return created.GetProperty("id").GetString()!;
        }
        async Task<string> Accept(string id)
        {
            As(registrar);
            var codes = await _db.PathObjects.Where(o => o.OrderId == id).Select(o => o.Barcode).ToListAsync();
            await _path.AcceptAsync(id, new PathAcceptRequest { ScannedBarcodes = codes });
            return id;
        }
        async Task Gross(string id, string macro, string template, params int[][] blocksPerObject)
        {
            As(pathologist);
            var objects = await _db.PathObjects.Where(o => o.OrderId == id).OrderBy(o => o.DisplayOrder).Select(o => o.Id).ToListAsync();
            await _path.SaveGrossAsync(id, new PathGrossRequest
            {
                Macro = macro, TemplateName = template, Finish = true, PathologistId = pathologist.Id, AssistantId = histotech.Id,
                Objects = objects.Select((oid, i) => new PathGrossObject { ObjectId = oid, Blocks = blocksPerObject[i].Select(p => new PathGrossBlock { Pieces = p }).ToList() }).ToList()
            });
        }
        async Task Advance(string id, params string[] stages)
        {
            As(histotech);
            foreach (var s in stages) await _path.AdvanceAsync(id, new PathScanRequest { Stage = s, Device = "Гістопроцесор Leica TP1020" });
        }
        string[] all = { PathStages.Processing, PathStages.Embedding, PathStages.Sectioning, PathStages.Staining };
        var now = DateTime.UtcNow;

        // 1. Операційний матеріал — до скелець зі знімками й анотаціями (переглядач скелець)
        var breast = await Accept(await Create(new PathologyReferralRequest
        {
            PatientId = women[0], Source = ReferralSources.Inpatient, Kind = PathKinds.Operative, Department = "Загальна хірургія", MedicalCardNo = "ст-2026-4417", DoctorName = "Шевчук О. В.",
            OperationText = "Секторальна резекція правої молочної залози", MarkingText = "2 контейнери: №1 — сектор правої молочної залози (нитка — верхній край); №2 — пухлиноподібне утворення",
            ClinicalData = "Вузлове утворення правої молочної залози 1,8 см за даними УЗД. Мамографія: BI-RADS 4.", ClinicalDiagnosis = "D24 Доброякісне новоутворення молочної залози",
            TemplateName = "Молочна залоза · секторальна резекція", Form014 = Form(now.AddDays(-3)),
            Objects = { Obj("1", "Сектор правої молочної залози", 30), Obj("2", "Пухлиноподібне утворення", 30) }
        }));
        await Gross(breast, "Сектор молочної залози 6,0×4,5×2,8 см. На розрізі — ділянка ущільнення 1,7×1,5 см, сірувато-біла, з дрібними кістами. Утворення 2,0×1,6 см, на розрізі листоподібне, щілиноподібні порожнини.",
            "Молочна залоза · секторальна резекція", new[] { 2, 2 }, new[] { 2 });
        await Advance(breast, all);
        As(pathologist);
        await _path.SaveReportAsync(breast, new PathReportRequest
        {
            Micro = "Протокова гіперплазія звичайного типу з щілиноподібними просвітами. В утворенні — листоподібна пухлина з помірною клітинністю строми, без атипії й мітозів. Краї резекції інтактні",
            Icd10 = "D24", IcdoTopo = "C50.9", IcdoMorph = "9020/0"
        });
        var breastOrder = await _db.Orders.FirstAsync(o => o.Id == breast);
        var attached = 0;
        if (await _slides.AttachDemoImageAsync(breastOrder, 0, "breast-ductal-hyperplasia.jpg", pathologist)) attached++;
        if (await _slides.AttachDemoImageAsync(breastOrder, 1, "breast-phyllodes-tumor.jpg", pathologist)) attached++;

        // 2. Біопсія товстої кишки — проведена повністю, висновок підписано
        var colon = await Accept(await Create(new PathologyReferralRequest
        {
            PatientId = men[0], Source = ReferralSources.Inpatient, Kind = PathKinds.Biopsy, Department = "Гастроентерологія", MedicalCardNo = "ст-2026-4389", DoctorName = "Коваленко С. А.",
            OperationText = "Колоноскопія з біопсією", MarkingText = "1 контейнер: №1 — біоптати сигмоподібної кишки (4 фрагменти)",
            ClinicalData = "Діарея з домішками крові 3 тижні. Колоноскопія: дифузне ураження слизової від прямої до сигмоподібної кишки.", ClinicalDiagnosis = "K51.3 Виразковий (хронічний) ректосигмоїдит",
            TemplateName = "Шлунок · резекція", Form014 = Form(now.AddDays(-9)), Objects = { Obj("1", "Біоптати сигмоподібної кишки", 30) }
        }));
        await Gross(colon, "4 фрагменти слизової 0,2–0,4 см, сірувато-рожеві. Весь матеріал взято на дослідження.", "Шлунок · резекція", new[] { 4 });
        await Advance(colon, all);
        As(pathologist);
        await _path.SaveReportAsync(colon, new PathReportRequest
        {
            // підпис КЕП можливий лише з МКХ-О (FR-PAT-04x, 422 icdo-required) — без топографії й морфології справа лишалась непідписаною
            Micro = "Деформація крипт, крипт-абсцеси, дифузна лімфоплазмоцитарна інфільтрація власної пластинки, ерозії. В одному фрагменті — вогнище залозистої дисплазії низького ступеня",
            ConclusionText = "Морфологічна картина виразкового коліту в активній фазі з вогнищем залозистої інтраепітеліальної неоплазії (дисплазії) низького ступеня.",
            Icd10 = "K51.3", IcdoTopo = "C18.7", IcdoMorph = "8148/0"
        });
        try { await _path.SignAsync(colon, new PathSignRequest { Signer = await _sign.TestCertificateAsync() }); }
        catch (Exception ex) { _log.LogWarning(ex, "ХОКЛ: висновок справи патоморфології не підписано"); }
        var colonOrder = await _db.Orders.FirstAsync(o => o.Id == colon);
        if (await _slides.AttachDemoImageAsync(colonOrder, 0, "colon-ulcerative-colitis.jpg", pathologist)) attached++;

        // 3. Біопсія шийки матки — на етапі мікротомії
        var cervix = await Accept(await Create(new PathologyReferralRequest
        {
            PatientId = women[1], Source = ReferralSources.Polyclinic, Kind = PathKinds.Biopsy, Department = "Консультативна поліклініка", MedicalCardNo = "амб-77120", DoctorName = "Мельник Н. І.",
            OperationText = "Прицільна біопсія шийки матки", MarkingText = "1 контейнер: №1 — біоптат шийки матки (12 год.)",
            ClinicalData = "Кольпоскопія: ацетобіле поле на 12 год. Цитологія: LSIL.", ClinicalDiagnosis = "N87.0 Слабко виражена дисплазія шийки матки",
            TemplateName = "Ендометрій · зіскрібок", Form014 = Form(now.AddDays(-2)), Objects = { Obj("1", "Біоптат шийки матки", 20) }
        }));
        await Gross(cervix, "2 фрагменти тканини 0,3 і 0,4 см.", "Ендометрій · зіскрібок", new[] { 2 });
        await Advance(cervix, PathStages.Processing, PathStages.Embedding, PathStages.Sectioning);

        // 4. Термінове інтраопераційне дослідження — прийнято, чекає вирізки
        await Accept(await Create(new PathologyReferralRequest
        {
            PatientId = men[1], Source = ReferralSources.Inpatient, Kind = PathKinds.Cito, Department = "Торакальна хірургія", MedicalCardNo = "ст-2026-4452", DoctorName = "Гончаренко Д. П.",
            OperationText = "Торакоскопія; термінове дослідження вузла легені", MarkingText = "1 контейнер без фіксатора: №1 — периферичний вузол верхньої частки правої легені",
            ClinicalData = "Периферичне утворення правої легені 2,2 см за КТ. Питання: злоякісне?", ClinicalDiagnosis = "D38.1 Новоутворення трахеї, бронхів і легені невизначеного характеру",
            TemplateName = "Лімфатичний вузол · сторожовий", Form014 = Form(now.AddMinutes(-25)),
            Objects = { Obj("1", "Вузол легені (нативний, без фіксатора)", 0.2, fix: "Без фіксатора (нативний)") }
        }));

        // 5. Нове направлення — чекає приймання реєстратором патоморфології
        await Create(new PathologyReferralRequest
        {
            PatientId = women[2], Source = ReferralSources.Inpatient, Kind = PathKinds.Operative, Department = "Гінекологія", MedicalCardNo = "ст-2026-4460", DoctorName = "Ткаченко І. В.",
            OperationText = "Лапароскопічна гістеректомія", MarkingText = "1 контейнер: №1 — матка з придатками",
            ClinicalData = "Міома матки, менорагії, анемія.", ClinicalDiagnosis = "D25.1 Інтрамуральна лейоміома матки",
            TemplateName = "Ендометрій · зіскрібок", Form014 = Form(now.AddHours(-1)), Objects = { Obj("1", "Матка з придатками", 1.5) }
        });

        _log.LogInformation("ХОКЛ: патоморфологія — 5 справ, знімків скелець: {Slides}", attached);
        return 5;
    }
}
