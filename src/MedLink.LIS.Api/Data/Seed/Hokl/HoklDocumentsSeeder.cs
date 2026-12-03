// =============================================================================
// Документи демо-організації ХОКЛ (маркер hokl.documents): реквізити лабораторії з нейтральним вигаданим логотипом, шаблони висновку
// (сім), висновки на готових направленнях, акти передачі бланків результатів клінікам-замовникам. Ідемпотентний: кожен блок має
// власну перевірку наявності, тож на існуючій базі стенду дозаповнюється без видалення історії.
// =============================================================================
using System.Text;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public sealed class HoklDocumentsSeeder
{
    public const string Marker = "hokl.documents";

    /// <summary>Нейтральний знак лабораторії (колба на синьому полі), вигаданий.</summary>
    public const string LogoSvg =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 120 120\"><rect width=\"120\" height=\"120\" rx=\"24\" fill=\"#2f6f9f\"/>" +
        "<path d=\"M49 24h22v6h-4v22l21 36a6 6 0 0 1-5 9H37a6 6 0 0 1-5-9l21-36V30h-4z\" fill=\"#ffffff\"/>" +
        "<path d=\"M44 76h32l8 14a2 2 0 0 1-2 3H38a2 2 0 0 1-2-3z\" fill=\"#8fc1e3\"/><circle cx=\"60\" cy=\"70\" r=\"3\" fill=\"#2f6f9f\"/></svg>";

    public static string LogoDataUri => "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(LogoSvg));

    public sealed record Template(string Code, string Name, string Profile, string Text);

    public static readonly Template[] Templates =
    {
        new("CBC-NORM", "Загальний аналіз крові: без відхилень", "PROF_CBC", "Показники загального аналізу крові в межах референсних інтервалів. Ознак анемії, лейкоцитозу чи тромбоцитопенії не виявлено."),
        new("CBC-ANEM", "Загальний аналіз крові: ознаки анемії", "PROF_CBC", "Зниження гемоглобіну та еритроцитів, що відповідає анемічному синдрому. Рекомендовано визначення феритину, заліза сироватки, вітаміну B12 та консультацію терапевта або гематолога."),
        new("BIO-NORM", "Біохімія: показники в нормі", "PROF_BIOCHEM_BASE", "Показники основного біохімічного профілю (глюкоза, креатинін, сечовина, АЛТ, АСТ, білірубін) в межах референсних інтервалів."),
        new("BIO-LIVER", "Біохімія: підвищення печінкових проб", "PROF_BIOCHEM_BASE", "Підвищення активності АЛТ та АСТ, що може свідчити про ураження гепатоцитів. Рекомендовано повторне дослідження через 7–14 діб, УЗД органів черевної порожнини, консультацію гастроентеролога."),
        new("COAG-HYPO", "Коагулограма: гіпокоагуляція", "PROF_COAG", "Подовження протромбінового часу та АЧТЧ, підвищення МНВ, що відповідає гіпокоагуляції. У разі прийому антикоагулянтів оцінювати за цільовим діапазоном МНВ; рекомендовано консультацію гематолога."),
        new("LIPID-RISK", "Ліпідограма: дисліпідемія", "PROF_LIPID", "Підвищення загального холестерину та холестерину ЛПНЩ, що свідчить про дисліпідемію й підвищений серцево-судинний ризик. Рекомендовано консультацію кардіолога та оцінку ризику за шкалою SCORE2."),
        new("THYR-HYPO", "Щитоподібна залоза: гіпотиреоз", "PROF_THYROID", "Підвищення ТТГ зі зниженням вільного Т4, що відповідає первинному гіпотиреозу. Рекомендовано консультацію ендокринолога та УЗД щитоподібної залози."),
        new("CRP-INFL", "С-реактивний білок: запальний процес", "", "Підвищення С-реактивного білка вказує на активний запальний процес. Інтерпретувати разом із клінічною картиною та лейкоцитарною формулою; контроль у динаміці через 48–72 години.")
    };

    private readonly LisDbContext _db;
    private readonly IServiceProvider _services;
    private readonly ILogger<HoklDocumentsSeeder> _log;

    public HoklDocumentsSeeder(LisDbContext db, IServiceProvider services, ILogger<HoklDocumentsSeeder> log) { _db = db; _services = services; _log = log; }

    public async Task<int> SeedAsync()
    {
        var n = 0;
        n += await SeedRequisitesAsync();
        n += await SeedTemplatesAsync();
        n += await SeedConclusionsAsync();
        n += await SeedHandoverActsAsync();
        return n;
    }

    // ------------------------------------------------------------------ реквізити й логотип

    private async Task<int> SeedRequisitesAsync()
    {
        var req = await _db.Requisites.FirstOrDefaultAsync();
        if (req == null) _db.Requisites.Add(req = new TnRequisites { TenantId = _db.CurrentTenantId, LegalName = HoklData.LegalName });
        var settings = await _db.Settings.FirstOrDefaultAsync();
        var fresh = string.IsNullOrEmpty(req.LogoUrl);
        if (!fresh && req.Edrpou != HoklData.OldEdrpou) return 0;
        req.LegalName = HoklData.LegalName; req.Edrpou = HoklData.Edrpou; req.Address = HoklData.Address; req.Phone = HoklData.Phone; req.Email = HoklData.Email;
        req.LicenseNumber = HoklData.License; req.LogoUrl = LogoDataUri;
        if (settings != null)
        {
            settings.Name = HoklData.LabName; settings.Edrpou = HoklData.Edrpou; settings.Address = HoklData.Address;
            settings.DirectorName = HoklData.Director; settings.WorkingHours = HoklData.WorkingHours; settings.PanicPhone = HoklData.PanicPhone;
            settings.ReportFooter = "Результати лабораторних досліджень не є діагнозом. Інтерпретацію виконує лікар з урахуванням клінічної картини.";
        }
        await _db.SaveChangesAsync();
        return 1;
    }

    // ------------------------------------------------------------------ шаблони висновку

    private async Task<int> SeedTemplatesAsync()
    {
        var have = (await _db.ConclusionTemplates.AsNoTracking().Select(t => t.Code).ToListAsync()).ToHashSet();
        var profiles = await _db.Profiles.AsNoTracking().ToDictionaryAsync(p => p.Code, p => p.Id);
        var added = 0;
        foreach (var t in Templates)
        {
            if (!have.Add(t.Code)) continue;
            _db.ConclusionTemplates.Add(new LabConclusionTemplate
            {
                Id = DeterministicGuid.For("hokl:conclusion-template:" + t.Code), Code = t.Code, Name = t.Name, Text = t.Text,
                ProfileId = t.Profile.Length > 0 ? profiles.GetValueOrDefault(t.Profile) : null, IsActive = true
            });
            added++;
        }
        if (added > 0) await _db.SaveChangesAsync();
        return added;
    }

    /// <summary>Висновки лікаря за шаблонами на кількох нещодавно виданих направленнях із відповідним профілем.</summary>
    private async Task<int> SeedConclusionsAsync()
    {
        if (await _db.ReportConclusions.AnyAsync(c => c.Source == ConclusionSources.Template)) return 0;
        var templates = await _db.ConclusionTemplates.AsNoTracking().Where(t => t.ProfileId != null).ToListAsync();
        var doctor = HoklDemoSeeder.EmployeeId("doctor1");
        var added = 0;
        var used = new HashSet<string>();
        foreach (var t in templates)
        {
            var orders = await _db.Orders.AsNoTracking().Where(o => o.Status == OrderStatuses.Released && o.Tests.Any(x => x.ProfileId == t.ProfileId)).OrderByDescending(o => o.ReleasedAt).Take(1).Select(o => o.Id).ToListAsync();
            foreach (var orderId in orders)
            {
                if (!used.Add(orderId) || await _db.ReportConclusions.AnyAsync(c => c.OrderId == orderId)) continue;
                _db.ReportConclusions.Add(new LabReportConclusion
                {
                    OrderId = orderId, Source = ConclusionSources.Template, TemplateId = t.Id, Text = t.Text, PerformerEmployeeId = doctor, InterpreterEmployeeId = doctor
                });
                added++;
            }
        }
        if (added > 0) await _db.SaveChangesAsync();
        return added;
    }

    // ------------------------------------------------------------------ акти передачі результатів

    private async Task<int> SeedHandoverActsAsync()
    {
        if (await _db.ReportHandoverActs.AnyAsync()) return 0;
        var batch = _services.GetRequiredService<ReportBatchService>();
        var recipients = new (string Code, string Name, int Days)[]
        {
            ("CK-1", "Кур'єр клініки Петренко В. І.", 1), ("CK-2", "Кур'єр клініки Ковальчук О. М.", 3), ("RL-KHARK", "Водій лікарні Харківського району Гриценко А. П.", 5),
            ("RL-CHUH", "Представник лікарні Чугуївського району Мельник Т. С.", 8), ("CK-PMC", "Адміністратор центру Савченко Н. О.", 12)
        };
        var added = 0;
        foreach (var r in recipients)
        {
            var payer = await _db.Payers.AsNoTracking().FirstOrDefaultAsync(p => p.Code == r.Code);
            if (payer == null) continue;
            var ids = await _db.Orders.AsNoTracking().Where(o => o.PayerId == payer.Id && o.Status == OrderStatuses.Released).OrderByDescending(o => o.ReleasedAt).Take(6).Select(o => o.Id).ToListAsync();
            if (ids.Count == 0) continue;
            try
            {
                var act = await batch.CreateHandoverAsync(new HandoverRequest { OrderIds = ids, PayerId = payer.Id, RecipientName = r.Name }, null);
                var tracked = await _db.ReportHandoverActs.FirstAsync(a => a.Id == act.Id);
                tracked.ActDate = DateTime.UtcNow.AddDays(-r.Days).Date.AddHours(11 + added);
                added++;
            }
            catch (Exception ex) when (ex is LisException or InvalidOperationException) { _log.LogWarning(ex, "Акт передачі для {Code} не створено", r.Code); }
        }
        if (added > 0) await _db.SaveChangesAsync();
        return added;
    }
}
