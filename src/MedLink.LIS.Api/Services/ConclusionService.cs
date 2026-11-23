using System.Globalization;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ConclusionTemplateRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Text { get; set; }
    public string? ProfileId { get; set; }
    public string? ServiceCatalogServiceId { get; set; }
    public bool? IsActive { get; set; }
}

public sealed class OrderConclusionRequest
{
    public string? Source { get; set; }
    public string? Text { get; set; }
    public string? TemplateId { get; set; }
    public List<string>? IndicatorCodes { get; set; }
    public string? PerformerEmployeeId { get; set; }
    public string? InterpreterEmployeeId { get; set; }
}

public sealed class IndicatorsTextRequest
{
    public List<string> Codes { get; set; } = new();
}

public sealed class ConclusionService
{
    public const int MaxLength = 4000;
    private static readonly string[] LockedStatuses = { EhealthSubmitStatuses.Processing, EhealthSubmitStatuses.Registered, EhealthSubmitStatuses.Completed };

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly IClinicSettings _settings;

    public ConclusionService(LisDbContext db, IAuditService audit, ICurrentEmployee current, IClinicSettings settings)
    { _db = db; _audit = audit; _current = current; _settings = settings; }

    public async Task<bool> EnabledAsync() => (await _settings.CurrentAsync()).ConclusionTemplatesEnabled;

    private static object Dto(LabConclusionTemplate t, string? profileName = null, string? serviceName = null) =>
        new { t.Id, t.Code, t.Name, t.Text, t.ProfileId, profileName, t.ServiceCatalogServiceId, serviceName, t.IsActive, t.CreatedOn, t.ModifiedOn };

    public async Task<List<object>> TemplatesAsync(string? search, string? profileId, string? serviceId, bool includeInactive)
    {
        var q = _db.ConclusionTemplates.AsNoTracking().Where(t => t.RecordState != RecordStates.Deleted);
        if (!includeInactive) q = q.Where(t => t.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(t => t.Name.Contains(s) || t.Code.Contains(s) || t.Text.Contains(s));
        }
        var rows = await q.ToListAsync();
        var profiles = await _db.Profiles.AsNoTracking().Select(p => new { p.Id, p.Name }).ToDictionaryAsync(p => p.Id, p => p.Name);
        var services = await _db.ServiceCatalog.AsNoTracking().Select(p => new { p.Id, p.Name }).ToDictionaryAsync(p => p.Id, p => p.Name);
        int Rank(LabConclusionTemplate t) =>
            (!string.IsNullOrEmpty(profileId) && t.ProfileId == profileId) || (!string.IsNullOrEmpty(serviceId) && t.ServiceCatalogServiceId == serviceId) ? 0
            : t.ProfileId == null && t.ServiceCatalogServiceId == null ? 1 : 2;
        var filtered = (!string.IsNullOrEmpty(profileId) || !string.IsNullOrEmpty(serviceId)) ? rows.Where(t => Rank(t) < 2) : rows;
        return filtered.OrderBy(Rank).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(t => Dto(t, t.ProfileId != null ? profiles.GetValueOrDefault(t.ProfileId) : null, t.ServiceCatalogServiceId != null ? services.GetValueOrDefault(t.ServiceCatalogServiceId) : null)).ToList();
    }

    public async Task<object> TemplateAsync(string id) => Dto(await FindTemplateAsync(id, track: false));

    private async Task<LabConclusionTemplate> FindTemplateAsync(string id, bool track = true)
    {
        var q = track ? _db.ConclusionTemplates : _db.ConclusionTemplates.AsNoTracking();
        return await q.FirstOrDefaultAsync(t => t.Id == id && t.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Шаблон висновку", id);
    }

    public async Task<object> SaveTemplateAsync(string? id, ConclusionTemplateRequest req)
    {
        var t = id == null ? new LabConclusionTemplate() : await FindTemplateAsync(id);
        if (req.Code != null) t.Code = req.Code.Trim().ToUpperInvariant();
        if (req.Name != null) t.Name = req.Name.Trim();
        if (req.Text != null) t.Text = req.Text.Trim();
        if (string.IsNullOrWhiteSpace(t.Name)) throw ValidationException.Field("name", "Вкажіть назву шаблону висновку");
        if (string.IsNullOrWhiteSpace(t.Text)) throw ValidationException.Field("text", "Вкажіть текст шаблону висновку");
        if (t.Text.Length > MaxLength) throw ValidationException.Field("text", $"Текст шаблону — не більше {MaxLength} символів");
        if (t.Name.Length > 256) throw ValidationException.Field("name", "Назва шаблону — не більше 256 символів");
        if (string.IsNullOrWhiteSpace(t.Code)) t.Code = "CT-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        if (t.Code.Length > 32) throw ValidationException.Field("code", "Код шаблону — не більше 32 символів");
        if (await _db.ConclusionTemplates.AnyAsync(x => x.Code == t.Code && x.Id != t.Id && x.RecordState != RecordStates.Deleted))
            throw ValidationException.Field("code", $"Код «{t.Code}» уже використовує інший шаблон висновку");
        if (req.ProfileId != null)
        {
            t.ProfileId = string.IsNullOrWhiteSpace(req.ProfileId) ? null : req.ProfileId.Trim();
            if (t.ProfileId != null && !await _db.Profiles.AnyAsync(p => p.Id == t.ProfileId)) throw ValidationException.Field("profileId", "Профіль не знайдено");
        }
        if (req.ServiceCatalogServiceId != null)
        {
            t.ServiceCatalogServiceId = string.IsNullOrWhiteSpace(req.ServiceCatalogServiceId) ? null : req.ServiceCatalogServiceId.Trim();
            if (t.ServiceCatalogServiceId != null && !await _db.ServiceCatalog.AnyAsync(p => p.Id == t.ServiceCatalogServiceId)) throw ValidationException.Field("serviceCatalogServiceId", "Послугу каталогу не знайдено");
        }
        if (req.IsActive.HasValue) t.IsActive = req.IsActive.Value;
        if (id == null) { t.CreatedBy = _current.EmployeeId; _db.ConclusionTemplates.Add(t); }
        else { t.ModifiedOn = DateTime.UtcNow; t.ModifiedBy = _current.EmployeeId; }
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_conclusion_template", t.Id, null, new { t.Code, t.Name, t.ProfileId, t.ServiceCatalogServiceId, t.IsActive });
        await _db.SaveChangesAsync();
        return Dto(t);
    }

    public async Task DeleteTemplateAsync(string id)
    {
        var t = await FindTemplateAsync(id);
        t.RecordState = RecordStates.Deleted; t.IsActive = false; t.ModifiedOn = DateTime.UtcNow; t.ModifiedBy = _current.EmployeeId;
        _audit.Log("DELETE", "lab_conclusion_template", t.Id, null, new { t.Code, t.Name });
        await _db.SaveChangesAsync();
    }

    private async Task<LabOrder> LoadOrderAsync(string orderId) =>
        await _db.Orders.Include(o => o.Tests).ThenInclude(t => t.Result)
            .FirstOrDefaultAsync(o => o.Id == orderId) ?? throw NotFoundException.For("Замовлення", orderId);

    private static string Format(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);

    public static string IndicatorLine(LabOrderTest t)
    {
        var r = t.Result;
        var value = r == null ? "—" : r.NumericValue.HasValue ? Format(r.NumericValue.Value) : string.IsNullOrWhiteSpace(r.StringValue) ? "—" : r.StringValue!.Trim();
        var unit = string.IsNullOrWhiteSpace(r?.Unit) ? "" : " " + r!.Unit!.Trim();
        string? norm = null;
        if (r != null)
        {
            if (!string.IsNullOrWhiteSpace(r.ReferenceDisplay)) norm = r.ReferenceDisplay.Trim();
            else if (r.NormLow.HasValue && r.NormHigh.HasValue) norm = $"{Format(r.NormLow.Value)}–{Format(r.NormHigh.Value)}";
            else if (r.NormLow.HasValue) norm = $"≥ {Format(r.NormLow.Value)}";
            else if (r.NormHigh.HasValue) norm = $"≤ {Format(r.NormHigh.Value)}";
        }
        return $"{t.TestName}: {value}{unit}{(norm != null ? $" ({norm})" : "")}";
    }

    private static bool HasResult(LabOrderTest t) => t.Result != null && (t.Result.NumericValue.HasValue || !string.IsNullOrWhiteSpace(t.Result.StringValue));

    private static string Compose(LabOrder o, IEnumerable<string> codes)
    {
        var set = codes.Select(c => c.Trim().ToUpperInvariant()).Where(c => c != "").ToHashSet();
        if (set.Count == 0) throw ValidationException.Field("indicatorCodes", "Оберіть хоча б один показник");
        var tests = o.Tests.Where(t => set.Contains(t.TestCode.ToUpperInvariant())).OrderBy(t => t.DisplayOrder).ToList();
        var unknown = set.Where(c => !tests.Any(t => t.TestCode.ToUpperInvariant() == c)).ToList();
        if (unknown.Count > 0) throw ValidationException.Field("indicatorCodes", $"Показники {string.Join(", ", unknown)} не входять до замовлення");
        var empty = tests.Where(t => !HasResult(t)).Select(t => t.TestCode).ToList();
        if (empty.Count > 0) throw ValidationException.Field("indicatorCodes", $"Показники {string.Join(", ", empty)} ще без результату");
        return string.Join("\n", tests.Select(IndicatorLine));
    }

    public async Task<object> IndicatorsTextAsync(string orderId, IndicatorsTextRequest req)
    {
        var o = await LoadOrderAsync(orderId);
        return new { text = Compose(o, req.Codes ?? new()) };
    }

    private async Task<string?> EmployeeNameAsync(string? id) =>
        string.IsNullOrEmpty(id) ? null : (await _db.Employees.AsNoTracking().Where(e => e.Id == id).Select(e => e.Caption).FirstOrDefaultAsync());

    public async Task<object> GetOrderAsync(string orderId)
    {
        var o = await LoadOrderAsync(orderId);
        var row = await _db.ReportConclusions.AsNoTracking().FirstOrDefaultAsync(c => c.OrderId == orderId);
        var report = o.DiagnosticReportId == null ? null : await _db.DiagnosticReports.AsNoTracking().FirstOrDefaultAsync(r => r.Id == o.DiagnosticReportId);
        var enabled = await EnabledAsync();
        var manual = enabled && !string.IsNullOrWhiteSpace(row?.Text);
        var auto = report?.Description;
        var profileId = o.Tests.Select(t => t.ProfileId).FirstOrDefault(x => x != null);
        var serviceId = report?.EhealthServiceCatalogServiceId;
        var source = manual ? row!.Source : ConclusionSources.Auto;
        return new
        {
            orderId, enabled, locked = LockedStatuses.Contains(o.EhealthStatus), ehealthStatus = o.EhealthStatus,
            source, sourceName = ConclusionSources.Label(source),
            text = manual ? row!.Text : null, autoText = auto, effectiveText = manual ? row!.Text : auto,
            templateId = row?.TemplateId, indicatorCodes = (row?.IndicatorCodes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries),
            performer = new { id = row?.PerformerEmployeeId, name = await EmployeeNameAsync(row?.PerformerEmployeeId), auto = string.IsNullOrEmpty(row?.PerformerEmployeeId) },
            interpreter = new { id = row?.InterpreterEmployeeId, name = await EmployeeNameAsync(row?.InterpreterEmployeeId), auto = string.IsNullOrEmpty(row?.InterpreterEmployeeId) },
            defaultInterpreter = new { id = _current.EmployeeId, name = _current.FullName },
            indicators = o.Tests.OrderBy(t => t.DisplayOrder).Select(t => new { code = t.TestCode, name = t.TestName, hasResult = HasResult(t), line = HasResult(t) ? IndicatorLine(t) : null }).ToList(),
            templates = enabled ? await TemplatesAsync(null, profileId, serviceId, false) : new List<object>()
        };
    }

    public async Task<object> SaveOrderAsync(string orderId, OrderConclusionRequest req)
    {
        var o = await LoadOrderAsync(orderId);
        if (LockedStatuses.Contains(o.EhealthStatus)) throw new ConflictException("Звіт уже відправлено в ЄСОЗ: висновок змінити не можна (для виправлення анулюйте звіт)");
        var row = await _db.ReportConclusions.FirstOrDefaultAsync(c => c.OrderId == orderId);
        var before = row == null ? null : new { row.Source, row.Text, row.TemplateId, row.PerformerEmployeeId, row.InterpreterEmployeeId };
        var isNew = row == null;
        row ??= new LabReportConclusion { OrderId = orderId, CreatedBy = _current.EmployeeId };

        if (req.PerformerEmployeeId != null) row.PerformerEmployeeId = await CheckEmployeeAsync(req.PerformerEmployeeId, "performerEmployeeId");
        if (req.InterpreterEmployeeId != null) row.InterpreterEmployeeId = await CheckEmployeeAsync(req.InterpreterEmployeeId, "interpreterEmployeeId");

        if (!string.IsNullOrWhiteSpace(req.Source))
        {
            var source = req.Source.Trim().ToUpperInvariant();
            if (!ConclusionSources.All.Contains(source)) throw ValidationException.Field("source", "Спосіб: AUTO, MANUAL, TEMPLATE або INDICATORS");
            if (source == ConclusionSources.Auto) { row.Source = source; row.Text = null; row.TemplateId = null; row.IndicatorCodes = null; }
            else
            {
                if (!await EnabledAsync()) throw new ConflictException("Ручне формування висновку вимкнено в налаштуваннях клініки: діє автоформування");
                string text;
                row.TemplateId = null; row.IndicatorCodes = null;
                switch (source)
                {
                    case ConclusionSources.Template:
                    {
                        if (string.IsNullOrWhiteSpace(req.TemplateId)) throw ValidationException.Field("templateId", "Оберіть шаблон висновку");
                        var tpl = await _db.ConclusionTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.TemplateId && t.RecordState != RecordStates.Deleted)
                                  ?? throw ValidationException.Field("templateId", "Шаблон висновку не знайдено");
                        if (!tpl.IsActive) throw ValidationException.Field("templateId", "Шаблон висновку вимкнено");
                        row.TemplateId = tpl.Id;
                        text = string.IsNullOrWhiteSpace(req.Text) ? tpl.Text : req.Text!.Trim();
                        break;
                    }
                    case ConclusionSources.Indicators:
                    {
                        var codes = req.IndicatorCodes ?? new();
                        var composed = Compose(o, codes);
                        row.IndicatorCodes = string.Join(",", codes.Select(c => c.Trim().ToUpperInvariant()).Where(c => c != "").Distinct());
                        text = string.IsNullOrWhiteSpace(req.Text) ? composed : req.Text!.Trim();
                        break;
                    }
                    default:
                        text = req.Text?.Trim() ?? "";
                        break;
                }
                if (string.IsNullOrWhiteSpace(text)) throw ValidationException.Field("text", "Висновок не може бути порожнім");
                if (text.Length > MaxLength) throw ValidationException.Field("text", $"Висновок — не більше {MaxLength} символів");
                row.Source = source; row.Text = text;
            }
        }
        if (isNew) _db.ReportConclusions.Add(row); else { row.ModifiedOn = DateTime.UtcNow; row.ModifiedBy = _current.EmployeeId; }
        _audit.Log("CONCLUSION_SAVE", "lab_report_conclusion", row.Id, before, new { row.Source, length = row.Text?.Length, row.TemplateId, row.PerformerEmployeeId, row.InterpreterEmployeeId }, o.OrderNumber);
        await _db.SaveChangesAsync();
        return await GetOrderAsync(orderId);
    }

    private async Task<string?> CheckEmployeeAsync(string id, string field)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        id = id.Trim();
        var emp = await _db.Employees.AsNoTracking().Where(e => e.Id == id && e.RecordState != RecordStates.Deleted).Select(e => new { e.Id, active = e.LabSettings == null || e.LabSettings.IsActive }).FirstOrDefaultAsync()
                  ?? throw ValidationException.Field(field, "Співробітника не знайдено у довіднику");
        if (!emp.active) throw ValidationException.Field(field, "Співробітник неактивний");
        return emp.Id;
    }

    public async Task<(string? Text, string? PerformerId, string? InterpreterId)> OverridesAsync(string orderId)
    {
        var row = await _db.ReportConclusions.AsNoTracking().FirstOrDefaultAsync(c => c.OrderId == orderId);
        if (row == null) return (null, null, null);
        var text = await EnabledAsync() && !string.IsNullOrWhiteSpace(row.Text) ? row.Text : null;
        return (text, row.PerformerEmployeeId, row.InterpreterEmployeeId);
    }
}
