using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;

namespace MedLink.LIS.Api.Domain;

public static class LabModules
{
    public const string Qc = "qc", Reagents = "reagents", Biobank = "biobank", Microbiology = "microbiology", Preanalytics = "preanalytics", PathologyExt = "pathology_ext", Finance = "finance", BloodGroupJournal = "blood_group_journal";
    public const string Queue = "queue", DoctorPortal = "doctorPortal", ClinicPortal = "clinicPortal";
    public static readonly string[] All = { Qc, Reagents, Biobank, Microbiology, Preanalytics, PathologyExt, Finance, BloodGroupJournal };
    public static readonly string[] Optional = { Queue, DoctorPortal, ClinicPortal };
    public static readonly string[] Known = All.Concat(Optional).ToArray();

    public static string Label(string code) => code switch
    {
        Qc => "Контроль якості (ВКЯ)",
        Reagents => "Реагенти",
        Biobank => "Біобанк",
        Microbiology => "Мікробіологія",
        Preanalytics => "Розширена преаналітика (рулонні штрихкоди, маршрут кур'єра)",
        PathologyExt => "Патоморфологія: розширення",
        Queue => "Електронна черга",
        DoctorPortal => "Портал лікаря-замовника",
        ClinicPortal => "Портал клініки-клієнта",
        Finance => "Фінанси і взаєморозрахунки",
        BloodGroupJournal => "Журнал групи крові і резус",
        _ => code
    };

    public static bool IsEnabled(LabSettings s, string code) => code switch
    {
        Qc => s.ModuleQc,
        Reagents => s.ModuleReagents,
        Biobank => s.ModuleBiobank,
        Microbiology => s.ModuleMicrobiology,
        Preanalytics => s.ModulePreanalytics,
        PathologyExt => s.ModulePathologyExt,
        Queue => s.ModuleQueue,
        DoctorPortal => s.ModuleDoctorPortal,
        ClinicPortal => s.ModuleClinicPortal,
        Finance => s.ModuleFinance,
        BloodGroupJournal => s.ModuleBloodGroupJournal,
        _ => true
    };

    public static LisException DisabledError(string module) =>
        new(404, "Модуль вимкнено", $"Модуль «{Label(module)}» вимкнено в налаштуваннях клініки. Увімкнути його може адміністратор лабораторії: «Налаштування лабораторії» → «Модулі».") { Code = "MODULE_DISABLED" };

    public static string? Normalize(string? code) => Known.FirstOrDefault(c => string.Equals(c, code?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static Dictionary<string, bool> Map(LabSettings s) => Known.ToDictionary(c => c, c => IsEnabled(s, c));
}

public interface IClinicSettings
{
    Task<LabSettings> CurrentAsync();
    Task<bool> ModuleEnabledAsync(string module);
}

public sealed class ClinicSettings : IClinicSettings
{
    private readonly LisDbContext _db;
    private LabSettings? _current;
    public ClinicSettings(LisDbContext db) => _db = db;

    public async Task<LabSettings> CurrentAsync() => _current ??= await _db.LabSettingsAsync() ?? new LabSettings();

    public async Task<bool> ModuleEnabledAsync(string module) => LabModules.IsEnabled(await CurrentAsync(), module);
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class LabModuleAttribute : Attribute
{
    public string Module { get; }
    public LabModuleAttribute(string module)
    {
        if (!LabModules.Known.Contains(module)) throw new ArgumentException($"Невідомий модуль '{module}'");
        Module = module;
    }
}

public sealed record ClinicProfile(string Code, string Caption, string Description, Action<LabSettings> Apply);

public static class ClinicProfiles
{
    public const string Hoco = "HOCO", Standard = "STANDARD";

    public static readonly ClinicProfile HocoProfile = new(Hoco, "ХОЦО",
        "Спрощений процес без забору й приймання; вікно прийому результатів приладу 30 діб; заборона запису в закриті замовлення; без окремого підтвердження лікарем; ВКЯ, реагенти, біобанк, мікробіологія, фінанси (каса/РРО, погодження страхової, взаєморозрахунки), розширена преаналітика й розширення патоморфології вимкнені; списання реагентів вимкнене; результат відкривається пацієнту при «Виконано»; чек-лист забору необов'язковий; поступова видача тестів пацієнту вимкнена; ручний висновок звіту (текст, шаблон, показники) ввімкнений; автоматичні сповіщення лікарю про критичне й ескалація вимкнені.",
        s =>
        {
            s.SimplifiedProcess = true;
            s.ResultAcceptWindowDays = 30;
            s.LockClosedOrders = true;
            s.RequireDoctorVerification = false;
            s.ModuleQc = false; s.ModuleReagents = false; s.ModuleBiobank = false; s.ModuleMicrobiology = false; s.ModulePreanalytics = false; s.ModulePathologyExt = false; s.ModuleFinance = false; s.ModuleBloodGroupJournal = true;
            s.IdentificationScheme = IdentificationSchemes.TubeUnique;
            s.PreprintedBarcodes = false;
            s.ReagentWriteOff = false;
            s.ResultPublishOn = "RELEASED";
            s.RequireCollectChecklist = false;
            s.ProgressiveRelease = false;
            s.ConclusionTemplatesEnabled = true;
            s.CriticalNotifyEnabled = false;
            s.ModuleQueue = false; s.ModuleDoctorPortal = false; s.ModuleClinicPortal = false;
        });

    public static readonly ClinicProfile StandardProfile = new(Standard, "Повний процес",
        "Забір, транспортування й приймання проб; окремий крок підтвердження лікарем; усі модулі ввімкнені; вікно прийому результатів без обмеження; видане замовлення можна повернути в роботу; лікарю-направнику надсилається сповіщення про критичний результат, без дзвінка — ескалація завідувачу; чек-лист забору обов'язковий; тести відкриваються пацієнту поступово після верифікації; висновок діагностичного звіту можна вводити текстом, шаблоном або вибором показників.",
        s =>
        {
            s.SimplifiedProcess = false;
            s.ResultAcceptWindowDays = 0;
            s.LockClosedOrders = false;
            s.RequireDoctorVerification = true;
            s.ModuleQc = true; s.ModuleReagents = true; s.ModuleBiobank = true; s.ModuleMicrobiology = true; s.ModulePreanalytics = true; s.ModulePathologyExt = true; s.ModuleFinance = true; s.ModuleBloodGroupJournal = true;
            s.RequireCollectChecklist = true;
            s.ProgressiveRelease = true;
            s.ConclusionTemplatesEnabled = true;
            s.CriticalNotifyEnabled = true;
        });

    public static readonly ClinicProfile[] All = { HocoProfile, StandardProfile };

    public static ClinicProfile? Find(string? code) => All.FirstOrDefault(p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase));
}
