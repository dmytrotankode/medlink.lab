using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ReportTemplateRequest
{
    public string? Variant { get; set; }
    public string? Name { get; set; }
    public string? Title { get; set; }
    public string? HeaderNote { get; set; }
    public string? FooterText { get; set; }
    public string? Languages { get; set; }
    public string? Note { get; set; }
    public string? CopyFromId { get; set; }
    public bool Activate { get; set; }
}

public sealed class ReportTemplateService
{
    public static readonly string[] Variants = { "final", "preliminary", "cito" };
    private static readonly string[] Langs = { "uk", "en" };
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;

    public ReportTemplateService(LisDbContext db, IAuditService audit) { _db = db; _audit = audit; }

    private static string VariantLabel(string v) => v switch { "final" => "Основний бланк", "preliminary" => "Попередній бланк", "cito" => "Бланк CITO", _ => v };

    private static object Dto(LabReportTemplate t) => new { t.Id, t.Variant, variantName = VariantLabel(t.Variant), t.Version, t.Name, t.Title, t.HeaderNote, t.FooterText, t.Languages, t.Note, t.IsActive, t.CreatedOn, t.ModifiedOn };

    public async Task<List<object>> ListAsync(string? variant)
    {
        var q = _db.ReportTemplates.AsNoTracking().Where(t => t.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(variant)) q = q.Where(t => t.Variant == variant);
        return (await q.ToListAsync()).OrderBy(t => Array.IndexOf(Variants, t.Variant)).ThenByDescending(t => t.Version).Select(Dto).ToList();
    }

    public async Task<object> GetAsync(string id) => Dto(await FindAsync(id));

    /// <summary>FR-TL-020: версія, за якою вже випущено бланки (архів зберігає TemplateId/TemplateVersion), незмінна — зміни роблять новою версією.</summary>
    private async Task EnsureNotUsedAsync(LabReportTemplate t)
    {
        var used = await _db.ReportArchive.AsNoTracking().CountAsync(a => a.TemplateId == t.Id);
        if (used > 0) throw new ConflictException($"За версією {t.Version} уже випущено {used} бланк(ів): вона незмінна. Створіть нову версію й активуйте її.") { Code = "TEMPLATE_IN_USE" };
    }

    /// <summary>Журнал версії шаблону (FR-TL-020): скільки бланків випущено за цією версією й коли, історія змін з аудиту.</summary>
    public async Task<object> HistoryAsync(string id)
    {
        var t = await FindAsync(id);
        var used = await _db.ReportArchive.AsNoTracking().Where(a => a.TemplateId == t.Id).Select(a => a.CreatedOn).ToListAsync();
        var audit = await _db.AuditLog.AsNoTracking().Where(a => a.EntityId == t.Id && a.Entity == "lab_report_template").OrderByDescending(a => a.At).Take(50)
            .Select(a => new { a.Action, a.At, a.UserName }).ToListAsync();
        return new { t.Id, t.Variant, t.Version, t.IsActive, issued = used.Count, firstIssuedAt = used.Count == 0 ? (DateTime?)null : used.Min(), lastIssuedAt = used.Count == 0 ? (DateTime?)null : used.Max(), editable = used.Count == 0, audit };
    }

    private async Task<LabReportTemplate> FindAsync(string id) =>
        await _db.ReportTemplates.FirstOrDefaultAsync(t => t.Id == id && t.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Шаблон бланка", id);

    private static string NormalizeLanguages(string? languages)
    {
        var list = (languages ?? "uk").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.ToLowerInvariant()).Distinct().ToList();
        if (list.Count == 0) list.Add("uk");
        if (list.Any(l => !Langs.Contains(l))) throw ValidationException.Field("languages", "Мови бланка: uk, en");
        return string.Join(",", list);
    }

    private static void Validate(LabReportTemplate t)
    {
        if (string.IsNullOrWhiteSpace(t.Name)) throw ValidationException.Field("name", "Вкажіть назву версії");
        if ((t.Title?.Length ?? 0) > 256) throw ValidationException.Field("title", "Заголовок — до 256 символів");
        if ((t.HeaderNote?.Length ?? 0) > 512) throw ValidationException.Field("headerNote", "Рядок під шапкою — до 512 символів");
        if ((t.FooterText?.Length ?? 0) > 4000) throw ValidationException.Field("footerText", "Підвал — до 4000 символів");
    }

    public async Task<object> CreateAsync(ReportTemplateRequest req)
    {
        var variant = (req.Variant ?? "").Trim().ToLowerInvariant();
        if (!Variants.Contains(variant)) throw ValidationException.Field("variant", "Варіант бланка: final, preliminary або cito");
        var siblings = await _db.ReportTemplates.Where(t => t.Variant == variant).ToListAsync();
        var source = req.CopyFromId != null ? siblings.FirstOrDefault(t => t.Id == req.CopyFromId) ?? throw ValidationException.Field("copyFromId", "Версію-джерело не знайдено") : siblings.FirstOrDefault(t => t.IsActive);
        var t = new LabReportTemplate
        {
            Variant = variant, Version = (siblings.Count == 0 ? 0 : siblings.Max(x => x.Version)) + 1,
            Name = req.Name ?? (source != null ? source.Name : VariantLabel(variant)),
            Title = req.Title ?? source?.Title, HeaderNote = req.HeaderNote ?? source?.HeaderNote, FooterText = req.FooterText ?? source?.FooterText,
            Languages = NormalizeLanguages(req.Languages ?? source?.Languages), Note = req.Note, IsActive = false
        };
        Validate(t);
        _db.ReportTemplates.Add(t);
        if (req.Activate) { foreach (var s in siblings) s.IsActive = false; t.IsActive = true; }
        _audit.Log("CREATE", "lab_report_template", t.Id, null, new { t.Variant, t.Version, t.Name, t.IsActive });
        await _db.SaveChangesAsync();
        return Dto(t);
    }

    public async Task<object> UpdateAsync(string id, ReportTemplateRequest req)
    {
        var t = await FindAsync(id);
        await EnsureNotUsedAsync(t);
        var before = Dto(t);
        if (req.Name != null) t.Name = req.Name.Trim();
        if (req.Title != null) t.Title = string.IsNullOrWhiteSpace(req.Title) ? null : req.Title.Trim();
        if (req.HeaderNote != null) t.HeaderNote = string.IsNullOrWhiteSpace(req.HeaderNote) ? null : req.HeaderNote.Trim();
        if (req.FooterText != null) t.FooterText = string.IsNullOrWhiteSpace(req.FooterText) ? null : req.FooterText.Trim();
        if (req.Languages != null) t.Languages = NormalizeLanguages(req.Languages);
        if (req.Note != null) t.Note = req.Note;
        Validate(t);
        _audit.Log("UPDATE", "lab_report_template", t.Id, before, Dto(t));
        await _db.SaveChangesAsync();
        return Dto(t);
    }

    public async Task<object> ActivateAsync(string id)
    {
        var t = await FindAsync(id);
        foreach (var s in await _db.ReportTemplates.Where(x => x.Variant == t.Variant && x.Id != t.Id && x.IsActive).ToListAsync()) s.IsActive = false;
        t.IsActive = true;
        _audit.Log("ACTIVATE", "lab_report_template", t.Id, null, new { t.Variant, t.Version });
        await _db.SaveChangesAsync();
        return Dto(t);
    }

    public async Task<object> DeleteAsync(string id)
    {
        var t = await FindAsync(id);
        if (t.IsActive) throw new ConflictException("Активну версію видалити не можна: спершу активуйте іншу");
        await EnsureNotUsedAsync(t);
        _db.ReportTemplates.Remove(t);
        _audit.Log("DELETE", "lab_report_template", t.Id, new { t.Variant, t.Version }, null);
        await _db.SaveChangesAsync();
        return new { id = t.Id, deleted = true };
    }
}
