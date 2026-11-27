// Права за групами (ролями): підрозділи лабораторії, окремі звіти, дії з даними довідників і групи функцій (FR-TND-014).
// Права операцій (ApplicationOperations) і ролі співробітника залишаються в профілях безпеки MedLink (lab_employee_settings.lab_role,
// кілька ролей на співробітника); тут — лише звуження «до чого саме» поверх них.
//  * Підрозділ (lab_section): «білий список» суб'єкта. Суб'єкт без правил бачить усі підрозділи; правила співробітника перекривають правила ролей.
//  * Звіт і довідник: «білий список» ролей для ресурсу. Немає правил — діє звичайна політика; є правила — лише вказані ролі (довідник — за прапорцями дій).
//  * Адміністратор лабораторії (одна з ролей співробітника) обмежень не має: себе заблокувати неможливо.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

/// <summary>Дія з даними довідника, що перевіряється правилами доступу.</summary>
public enum DictionaryAction { Read, Create, Update, Delete }

/// <summary>
/// Групи функцій для прав доступу (FR-TND-014): код групи - префікси маршрутів API (після api/v1/lab/), що їй належать.
/// </summary>
public static class RightsGroups
{
    public sealed record Group(string Code, string Title, string[] Prefixes);

    public static readonly Group[] All =
    {
        // лише маршрути, що є в цій версії ЛІС (обладнання — калібрування, склад — реагенти)
        new("batches", "Партії (робочий стіл)", new[] { "worklist/batches" }),
        new("microbiology", "Мікробіологія", new[] { "microbiology" }),
        new("pathology", "Патоморфологія", new[] { "pathology" }),
        new("equipment", "Обладнання й калібрування", new[] { "calibrations" }),
        new("qc", "Внутрішньолабораторний контроль якості (ВКЯ)", new[] { "qc" }),
        new("warehouse", "Реагенти", new[] { "reagents" })
    };

    public static Group? Find(string? code) => All.FirstOrDefault(g => g.Code == code);

    /// <summary>Група за шаблоном маршруту (з префіксом api/v1/lab/); null - маршрут не належить жодній групі.</summary>
    public static Group? ForRoute(string? template)
    {
        if (string.IsNullOrWhiteSpace(template)) return null;
        var t = template.Trim('/').ToLowerInvariant();
        const string prefix = "api/v1/lab/";
        if (!t.StartsWith(prefix, StringComparison.Ordinal)) return null;
        t = t[prefix.Length..];
        return All.FirstOrDefault(g => g.Prefixes.Any(p => t == p || t.StartsWith(p + "/", StringComparison.Ordinal)));
    }
}

public sealed class EmployeeAccessRequest
{
    /// <summary>Підрозділи (id lab_section), які бачить співробітник (повна заміна); порожній список — без обмежень; null — без змін.</summary>
    public List<string>? SectionIds { get; set; }
}

public sealed class AccessRuleItem
{
    public string SubjectType { get; set; } = AccessSubjectTypes.Role;
    public string SubjectId { get; set; } = "";
    public bool CanRead { get; set; } = true;
    public bool CanCreate { get; set; }
    public bool CanUpdate { get; set; }
    public bool CanDelete { get; set; }
}

public sealed class ResourceRulesRequest
{
    public string ResourceType { get; set; } = "";
    public string ResourceCode { get; set; } = "";
    /// <summary>Повний набір правил ресурсу; порожній — обмежень немає.</summary>
    public List<AccessRuleItem> Rules { get; set; } = new();
}

/// <summary>Співробітник для екрана «Права доступу»: ролі (з картки співробітника, лише для перегляду) і підрозділи, які він бачить.</summary>
public sealed record EmployeeAccessDto(string Id, string? FullName, List<string> LabRoles, bool IsActive, List<string> SectionIds);

public sealed class AccessControlService
{
    private const string AuditEntity = "lab_access_rule";
    private readonly LisDbContext _db;
    private readonly ICurrentEmployee _current;
    private readonly IAuditService _audit;
    private List<LabAccessRule>? _rules;
    private bool _sectionsLoaded;
    private HashSet<string>? _sections;

    public AccessControlService(LisDbContext db, ICurrentEmployee current, IAuditService audit)
    {
        _db = db; _current = current; _audit = audit;
    }

    private bool IsAdmin => _current.LabRoles.Contains(LabRoles.Admin);

    private async Task<List<LabAccessRule>> LoadRulesAsync() =>
        _rules ??= await _db.AccessRules.AsNoTracking().Where(r => r.RecordState != RecordStates.Deleted).ToListAsync();

    private void Invalidate() { _rules = null; _sectionsLoaded = false; _sections = null; }

    // ------------------------------------------------------------------ підрозділи

    /// <summary>Підрозділи, доступні поточному співробітнику; null — усі (адміністратор, системний контекст, немає правил).</summary>
    public async Task<IReadOnlySet<string>?> AllowedSectionIdsAsync()
    {
        if (_sectionsLoaded) return _sections;
        _sectionsLoaded = true;
        if (!_current.IsResolved || IsAdmin) return _sections = null;
        var rules = (await LoadRulesAsync()).Where(r => r.ResourceType == AccessResourceTypes.Section).ToList();
        var own = rules.Where(r => r.SubjectType == AccessSubjectTypes.Employee && r.SubjectId == _current.EmployeeId).ToList();
        if (own.Count == 0)
        {
            var roles = _current.LabRoles;
            own = rules.Where(r => r.SubjectType == AccessSubjectTypes.Role && roles.Contains(r.SubjectId)).ToList();
        }
        return _sections = own.Count == 0 ? null : own.Where(r => r.CanRead).Select(r => r.ResourceCode).ToHashSet();
    }

    /// <summary>Звужує вибірку тестів до підрозділів співробітника (тести без підрозділу обмеженому співробітнику не показуються).</summary>
    public async Task<IQueryable<LabOrderTest>> ScopeSectionsAsync(IQueryable<LabOrderTest> query)
    {
        var allowed = await AllowedSectionIdsAsync();
        if (allowed == null) return query;
        var ids = allowed.ToList();
        return query.Where(t => t.Test != null && t.Test.LabSectionId != null && ids.Contains(t.Test.LabSectionId));
    }

    /// <summary>403, якщо тест належить підрозділу, до якого співробітник не має доступу. Неіснуючий тест пропускається (404 дасть сервіс).</summary>
    public async Task AssertOrderTestAsync(string orderTestId)
    {
        var allowed = await AllowedSectionIdsAsync();
        if (allowed == null) return;
        var row = await _db.OrderTests.AsNoTracking().Where(t => t.Id == orderTestId)
            .Select(t => new { SectionId = t.Test != null ? t.Test.LabSectionId : null, SectionName = t.Test != null && t.Test.LabSection != null ? t.Test.LabSection.Name : null }).FirstOrDefaultAsync();
        if (row == null) return;
        if (row.SectionId == null || !allowed.Contains(row.SectionId))
            throw new ForbiddenException($"Дослідження належить підрозділу «{row.SectionName ?? "без підрозділу"}», до якого у вас немає доступу");
    }

    // ------------------------------------------------------------------ звіти

    /// <summary>Чи може поточний співробітник відкрити звіт (немає правил для звіту — так).</summary>
    public async Task<bool> CanReportAsync(string reportType)
    {
        if (!_current.IsResolved || IsAdmin) return true;
        var rules = (await LoadRulesAsync()).Where(r => r.ResourceType == AccessResourceTypes.Report && r.ResourceCode == reportType).ToList();
        if (rules.Count == 0) return true;
        var roles = _current.LabRoles;
        return rules.Any(r => r.SubjectType == AccessSubjectTypes.Role && r.CanRead && roles.Contains(r.SubjectId));
    }

    public async Task AssertReportAsync(string reportType)
    {
        if (await CanReportAsync(reportType)) return;
        var title = WorkReportsService.Catalog.FirstOrDefault(c => c.Type == reportType).Title ?? reportType;
        throw new ForbiddenException($"Звіт «{title}» недоступний для вашої ролі: доступ налаштовано в розділі «Права доступу»");
    }

    // ------------------------------------------------------------------ групи функцій

    /// <summary>Чи може поточний співробітник працювати з групою функцій (немає правил групи - так; адміністратор - завжди). write: зміна даних.</summary>
    public async Task<bool> CanGroupAsync(string groupCode, bool write)
    {
        if (!_current.IsResolved || IsAdmin) return true;
        var rules = (await LoadRulesAsync()).Where(r => r.ResourceType == AccessResourceTypes.Group && r.ResourceCode == groupCode).ToList();
        if (rules.Count == 0) return true;
        var roles = _current.LabRoles;
        var mine = rules.Where(r => r.SubjectType == AccessSubjectTypes.Role && roles.Contains(r.SubjectId)).ToList();
        return write ? mine.Any(r => r.CanCreate || r.CanUpdate || r.CanDelete) : mine.Any(r => r.CanRead || r.CanCreate || r.CanUpdate || r.CanDelete);
    }

    public async Task AssertGroupAsync(RightsGroups.Group group, bool write)
    {
        if (await CanGroupAsync(group.Code, write)) return;
        throw new ForbiddenException($"Група «{group.Title}»: для вашої ролі не дозволено {(write ? "зміну даних" : "перегляд")}. Доступ налаштовано в розділі «Права доступу»");
    }

    // ------------------------------------------------------------------ довідники

    /// <summary>Перевірка дії з даними довідника: якщо для довідника задано правила — потрібен прапорець дії в одній з ролей співробітника.</summary>
    public async Task AssertDictionaryAsync(string name, DictionaryAction action)
    {
        if (!_current.IsResolved || IsAdmin) return;
        var rules = (await LoadRulesAsync()).Where(r => r.ResourceType == AccessResourceTypes.Dictionary && r.ResourceCode == name).ToList();
        if (rules.Count == 0) return;
        var roles = _current.LabRoles;
        var mine = rules.Where(r => r.SubjectType == AccessSubjectTypes.Role && roles.Contains(r.SubjectId)).ToList();
        var allowed = action switch
        {
            DictionaryAction.Read => mine.Any(r => r.CanRead || r.CanCreate || r.CanUpdate || r.CanDelete),
            DictionaryAction.Create => mine.Any(r => r.CanCreate),
            DictionaryAction.Update => mine.Any(r => r.CanUpdate),
            _ => mine.Any(r => r.CanDelete)
        };
        if (allowed) return;
        var verb = action switch { DictionaryAction.Read => "перегляд", DictionaryAction.Create => "створення записів", DictionaryAction.Update => "зміну записів", _ => "видалення записів" };
        throw new ForbiddenException($"Довідник «{name}»: для вашої ролі не дозволено {verb}");
    }

    // ------------------------------------------------------------------ що доступно мені

    public async Task<object> MeAsync()
    {
        var allowed = await AllowedSectionIdsAsync();
        var rules = await LoadRulesAsync();
        var roles = _current.LabRoles;
        var restrictedDictionaries = new Dictionary<string, object>();
        foreach (var g in rules.Where(r => r.ResourceType == AccessResourceTypes.Dictionary).GroupBy(r => r.ResourceCode))
        {
            var mine = g.Where(r => r.SubjectType == AccessSubjectTypes.Role && roles.Contains(r.SubjectId)).ToList();
            var admin = IsAdmin;
            restrictedDictionaries[g.Key] = new
            {
                read = admin || mine.Any(r => r.CanRead || r.CanCreate || r.CanUpdate || r.CanDelete),
                create = admin || mine.Any(r => r.CanCreate),
                update = admin || mine.Any(r => r.CanUpdate),
                delete = admin || mine.Any(r => r.CanDelete)
            };
        }
        var hiddenReports = new List<string>();
        foreach (var type in rules.Where(r => r.ResourceType == AccessResourceTypes.Report).Select(r => r.ResourceCode).Distinct())
            if (!await CanReportAsync(type)) hiddenReports.Add(type);
        var groups = new Dictionary<string, object>();
        foreach (var g in RightsGroups.All.Where(g => rules.Any(r => r.ResourceType == AccessResourceTypes.Group && r.ResourceCode == g.Code)))
            groups[g.Code] = new { read = await CanGroupAsync(g.Code, false), write = await CanGroupAsync(g.Code, true) };
        return new { employeeId = _current.EmployeeId, roles, isAdmin = IsAdmin, allowedSectionIds = allowed?.OrderBy(x => x).ToList(), hiddenReports, dictionaries = restrictedDictionaries, groups };
    }

    // ------------------------------------------------------------------ адміністрування

    /// <summary>Співробітники лабораторії з ролями й підрозділами.</summary>
    public async Task<List<EmployeeAccessDto>> EmployeesAsync()
    {
        var employees = (await _db.Employees.AsNoTracking().Include(e => e.LabSettings).Where(e => e.RecordState != RecordStates.Deleted && e.LabSettings != null).OrderBy(e => e.Caption).ToListAsync())
            .Select(e => new { e.Id, e.Caption, Roles = LabRoles.Ordered(e.LabSettings!.LabRoles), Active = e.LabSettings!.IsActive }).ToList();
        var sections = (await LoadRulesAsync()).Where(r => r.ResourceType == AccessResourceTypes.Section && r.SubjectType == AccessSubjectTypes.Employee)
            .GroupBy(r => r.SubjectId).ToDictionary(g => g.Key, g => g.Where(r => r.CanRead).Select(r => r.ResourceCode).OrderBy(r => r).ToList());
        return employees.Select(e => new EmployeeAccessDto(e.Id, e.Caption, e.Roles, e.Active, sections.GetValueOrDefault(e.Id) ?? new List<string>())).ToList();
    }

    public async Task<EmployeeAccessDto> SaveEmployeeAsync(string employeeId, EmployeeAccessRequest req)
    {
        if (!await _db.Employees.AnyAsync(e => e.Id == employeeId && e.RecordState != RecordStates.Deleted))
            throw NotFoundException.For("Співробітник", employeeId);
        if (req.SectionIds != null)
        {
            var wanted = req.SectionIds.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct().ToList();
            var known = await _db.Sections.AsNoTracking().Where(s => wanted.Contains(s.Id) && s.RecordState != RecordStates.Deleted).Select(s => s.Id).ToListAsync();
            var unknown = wanted.Except(known).ToList();
            if (unknown.Count > 0) throw ValidationException.Field("sectionIds", $"Підрозділи не знайдено: {string.Join(", ", unknown)}");
            var existing = await _db.AccessRules.Where(r => r.ResourceType == AccessResourceTypes.Section && r.SubjectType == AccessSubjectTypes.Employee && r.SubjectId == employeeId).ToListAsync();
            _db.AccessRules.RemoveRange(existing.Where(r => !wanted.Contains(r.ResourceCode)));
            foreach (var id in wanted.Where(w => existing.All(e => e.ResourceCode != w)))
                _db.AccessRules.Add(new LabAccessRule { ResourceType = AccessResourceTypes.Section, ResourceCode = id, SubjectType = AccessSubjectTypes.Employee, SubjectId = employeeId, CanRead = true });
            _audit.Log("EMPLOYEE_SECTIONS", AuditEntity, employeeId, new { sections = existing.Select(r => r.ResourceCode).OrderBy(r => r) }, new { sections = wanted.OrderBy(r => r) });
        }
        await _db.SaveChangesAsync();
        Invalidate();
        return (await EmployeesAsync()).First(e => e.Id == employeeId);
    }

    public async Task<object> RulesAsync(string? resourceType)
    {
        var type = string.IsNullOrWhiteSpace(resourceType) ? null : resourceType.Trim().ToUpperInvariant();
        var rules = (await LoadRulesAsync()).Where(r => type == null || r.ResourceType == type)
            .OrderBy(r => r.ResourceType).ThenBy(r => r.ResourceCode).ThenBy(r => r.SubjectType).ThenBy(r => r.SubjectId)
            .Select(r => new { r.Id, r.ResourceType, r.ResourceCode, r.SubjectType, r.SubjectId, r.CanRead, r.CanCreate, r.CanUpdate, r.CanDelete }).ToList();
        var sections = await _db.Sections.AsNoTracking().Where(s => s.RecordState != RecordStates.Deleted).OrderBy(s => s.Code).Select(s => new { s.Id, s.Code, s.Name, s.SectionType }).ToListAsync();
        return new
        {
            rules,
            catalog = new
            {
                roles = LabRoles.All.Select(r => new { code = r, name = RightsSeedHelper.Security.ForRole(r)?.Caption ?? r }),
                sections,
                reports = WorkReportsService.Catalog.Select(c => new { type = c.Type, title = c.Title }),
                dictionaries = DictionaryService.Names,
                groups = RightsGroups.All.Select(g => new { code = g.Code, title = g.Title })
            }
        };
    }

    /// <summary>Повна заміна правил одного ресурсу (підрозділу, звіту, довідника або групи функцій).</summary>
    public async Task<object> SaveResourceRulesAsync(ResourceRulesRequest req)
    {
        var type = (req.ResourceType ?? "").Trim().ToUpperInvariant();
        var code = (req.ResourceCode ?? "").Trim();
        if (!AccessResourceTypes.All.Contains(type)) throw ValidationException.Field("resourceType", $"Тип ресурсу має бути одним з: {string.Join(", ", AccessResourceTypes.All)}");
        if (code.Length == 0) throw ValidationException.Field("resourceCode", "Вкажіть ресурс (код звіту, ім'я довідника, код групи або id підрозділу)");
        switch (type)
        {
            case AccessResourceTypes.Report when WorkReportsService.Catalog.All(c => c.Type != code):
                throw ValidationException.Field("resourceCode", $"Невідомий звіт «{code}»");
            case AccessResourceTypes.Group when RightsGroups.Find(code) == null:
                throw ValidationException.Field("resourceCode", $"Невідома група «{code}». Доступні: {string.Join(", ", RightsGroups.All.Select(g => g.Code))}");
            case AccessResourceTypes.Dictionary when !DictionaryService.Names.Contains(code):
                throw ValidationException.Field("resourceCode", $"Невідомий довідник «{code}»");
            case AccessResourceTypes.Section when !await _db.Sections.AnyAsync(s => s.Id == code && s.RecordState != RecordStates.Deleted):
                throw ValidationException.Field("resourceCode", $"Підрозділ «{code}» не знайдено");
        }
        var items = new List<AccessRuleItem>();
        foreach (var item in req.Rules ?? new())
        {
            var st = (item.SubjectType ?? "").Trim().ToUpperInvariant();
            var sid = (item.SubjectId ?? "").Trim();
            if (st == AccessSubjectTypes.Role)
            {
                if (!LabRoles.All.Contains(sid)) throw ValidationException.Field("rules", $"Невідома роль «{sid}»");
            }
            else if (st == AccessSubjectTypes.Employee && type == AccessResourceTypes.Section)
            {
                if (!await _db.Employees.AnyAsync(e => e.Id == sid && e.RecordState != RecordStates.Deleted)) throw ValidationException.Field("rules", $"Співробітника «{sid}» не знайдено");
            }
            else throw ValidationException.Field("rules", "Суб'єкт: ROLE (для співробітника — EMPLOYEE, лише для підрозділів)");
            if (items.Any(i => i.SubjectType == st && i.SubjectId == sid)) continue;
            items.Add(new AccessRuleItem { SubjectType = st, SubjectId = sid, CanRead = item.CanRead, CanCreate = item.CanCreate, CanUpdate = item.CanUpdate, CanDelete = item.CanDelete });
        }
        var existing = await _db.AccessRules.Where(r => r.ResourceType == type && r.ResourceCode == code).ToListAsync();
        var before = existing.Select(r => new { r.SubjectType, r.SubjectId, r.CanRead, r.CanCreate, r.CanUpdate, r.CanDelete }).ToList();
        _db.AccessRules.RemoveRange(existing);
        await _db.SaveChangesAsync(); // видалення до вставки: унікальний індекс ресурс + суб'єкт
        foreach (var i in items)
            _db.AccessRules.Add(new LabAccessRule { ResourceType = type, ResourceCode = code, SubjectType = i.SubjectType, SubjectId = i.SubjectId, CanRead = i.CanRead, CanCreate = i.CanCreate, CanUpdate = i.CanUpdate, CanDelete = i.CanDelete });
        _audit.Log("ACCESS_RULES", AuditEntity, $"{type}:{code}", before, items);
        await _db.SaveChangesAsync();
        Invalidate();
        return new { resourceType = type, resourceCode = code, rules = items };
    }
}
