// Вбудований редактор документів і файлове сховище ЛІС (FR-TND-009): DOCX / RTF / XLSX відкриваються й зберігаються в браузері без Інтернету,
// зовнішнього ПЗ і ліцензій; кожне збереження — нова версія (попередні лишаються, відновлення — окремою дією); права доступу — за ролями.
// Редагування: DOCX/RTF → HTML (QEditor у браузері) → DOCX/RTF; XLSX → сітка аркушів → XLSX.
// FR-TND-041: старі .doc/.xls завантажуються (імпорт: перетворюються на DOCX/XLSX — текст, таблиці, значення клітинок), а будь-який документ можна
// завантажити як .doc (RTF із розширенням .doc, відкривається Word) або .xls (справжня книга Excel 97–2003): GET documents/{id}/file?format=doc|xls.
// Обмеження: форматування, зображення й формули зі старих файлів не переносяться (лише текст і значення) — див. BinaryOffice.
using System.Security.Cryptography;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class DocumentSaveRequest
{
    /// <summary>HTML для DOCX/RTF.</summary>
    public string? Html { get; set; }
    /// <summary>Аркуші для XLSX.</summary>
    public List<SheetModel>? Sheets { get; set; }
    public string? Comment { get; set; }
    /// <summary>Номер версії, на основі якої редагували: якщо поточна новіша — 409 DOCUMENT_VERSION_CONFLICT (хтось уже зберіг).</summary>
    public int? BaseVersion { get; set; }
}

public sealed class DocumentCreateRequest
{
    public string Name { get; set; } = "";
    /// <summary>DOCX | RTF | XLSX (для порожнього документа).</summary>
    public string? Kind { get; set; }
    public string? Category { get; set; }
    public string? Roles { get; set; }
    public string? Description { get; set; }
}

public sealed class DocumentStoreService
{
    public const int MaxBytes = 10 * 1024 * 1024;
    private static readonly string[] Kinds = { "DOCX", "RTF", "XLSX" };
    private static readonly string[] Categories = { "TEMPLATE", "SOP", "ACT", "OTHER" };
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;

    public DocumentStoreService(LisDbContext db, IRolePolicy policy, IAuditService audit, ICurrentEmployee current) { _db = db; _policy = policy; _audit = audit; _current = current; }

    private bool CanEdit => _policy.Can(nameof(ApplicationOperations.DocumentsEdit));

    private bool Visible(LabDocument d)
    {
        if (CanEdit || d.OwnerId == _current.EmployeeId) return true;
        var roles = (d.Roles ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return roles.Length == 0 || _current.LabRoles.Any(r => roles.Contains(r, StringComparer.OrdinalIgnoreCase));
    }

    public static string KindOfFile(string fileName, string? contentType, byte[] bytes) => ImportFile(fileName, bytes).Kind;

    /// <summary>Імпорт завантаженого файлу: тип документа ЛІС, вміст у внутрішньому форматі (DOCX/RTF/XLSX) і примітка про перетворення (для .doc/.xls).</summary>
    public static (string Kind, byte[] Content, string? Converted) ImportFile(string fileName, byte[] bytes)
    {
        var ext = Path.GetExtension(fileName).TrimStart('.').ToUpperInvariant();
        try
        {
            switch (ext)
            {
                case "DOCX" when BinaryOffice.IsZip(bytes): return ("DOCX", bytes, null);
                case "XLSX" when BinaryOffice.IsZip(bytes): return ("XLSX", bytes, null);
                case "RTF" when BinaryOffice.IsRtf(bytes): return ("RTF", bytes, null);
                case "DOC":
                    if (BinaryOffice.IsRtf(bytes)) return ("RTF", bytes, null);
                    if (BinaryOffice.IsZip(bytes)) return ("DOCX", bytes, null);
                    return ("DOCX", DocumentCodecs.WriteDocx(BinaryOffice.ReadDoc(bytes)), "DOC → DOCX");
                case "XLS":
                    if (BinaryOffice.IsZip(bytes)) return ("XLSX", bytes, null);
                    return ("XLSX", DocumentCodecs.WriteXlsx(BinaryOffice.ReadXls(bytes)), "XLS → XLSX");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw ValidationException.Field("file", "Файл пошкоджено, зашифровано або не відповідає формату " + ext + (ex is InvalidDataException ? ": " + ex.Message : ""));
        }
        throw ValidationException.Field("file", "Підтримуються файли DOCX, DOC, RTF, XLSX, XLS (вміст має відповідати розширенню)");
    }

    private static object Dto(LabDocument d, LabDocumentVersion? v = null) => new
    {
        d.Id, d.Name, d.Kind, d.Category, d.CurrentVersion, d.Roles, d.Description, d.OwnerId, d.ModifiedOn, sizeBytes = v?.SizeBytes
    };

    public async Task<object> ListAsync(string? category)
    {
        var q = _db.Documents.AsNoTracking().Where(d => d.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(category)) q = q.Where(d => d.Category == category.ToUpperInvariant());
        return (await q.OrderBy(d => d.Name).ToListAsync()).Where(Visible).Select(d => Dto(d)).ToList();
    }

    private async Task<LabDocument> LoadAsync(string id)
    {
        var d = await _db.Documents.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Документ", id);
        if (!Visible(d)) throw new ForbiddenException("Цей документ недоступний вашій ролі");
        return d;
    }

    private async Task<LabDocumentVersion> VersionAsync(LabDocument d, int? no) =>
        await _db.DocumentVersions.FirstOrDefaultAsync(v => v.DocumentId == d.Id && v.VersionNo == (no ?? d.CurrentVersion)) ?? throw NotFoundException.For("Версія документа", (no ?? d.CurrentVersion).ToString());

    private static string Category(string? c)
    {
        var x = (c ?? "OTHER").ToUpperInvariant();
        return Categories.Contains(x) ? x : throw ValidationException.Field("category", "Категорія: TEMPLATE, SOP, ACT, OTHER");
    }

    /// <summary>Створення документа: завантаження DOCX/RTF/XLSX або порожній документ заданого типу.</summary>
    public async Task<object> CreateAsync(DocumentCreateRequest r, string? fileName, byte[]? bytes)
    {
        _policy.Require(nameof(ApplicationOperations.DocumentsEdit));
        if (string.IsNullOrWhiteSpace(r.Name)) throw ValidationException.Field("name", "Вкажіть назву документа");
        string kind; byte[] content; string? converted = null;
        if (bytes is { Length: > 0 })
        {
            if (bytes.Length > MaxBytes) throw ValidationException.Field("file", "Файл завеликий (максимум 10 МБ)");
            (kind, content, converted) = ImportFile(fileName ?? "", bytes);
            Validate(kind, content);
        }
        else
        {
            kind = (r.Kind ?? "DOCX").ToUpperInvariant();
            if (!Kinds.Contains(kind)) throw ValidationException.Field("kind", "Тип: DOCX, RTF або XLSX");
            content = kind switch { "RTF" => DocumentCodecs.WriteRtf(new DocModel { Blocks = { new DocBlock { Kind = "p" } } }), "XLSX" => DocumentCodecs.WriteXlsx(new[] { new SheetModel() }), _ => DocumentCodecs.WriteDocx(new DocModel { Blocks = { new DocBlock { Kind = "p" } } }) };
        }
        var d = new LabDocument { Name = r.Name.Trim(), Kind = kind, Category = Category(r.Category), Roles = string.IsNullOrWhiteSpace(r.Roles) ? null : r.Roles.Trim().ToUpperInvariant(), Description = r.Description, OwnerId = _current.EmployeeId, CurrentVersion = 1 };
        _db.Documents.Add(d);
        var v = NewVersion(d, 1, content, converted == null ? "Створено" : $"Імпортовано з {fileName} ({converted})");
        _db.DocumentVersions.Add(v);
        _audit.Log("CREATE", "lab_document", d.Id, null, new { d.Name, d.Kind, d.Category, converted });
        await _db.SaveChangesAsync();
        if (converted == null) return Dto(d, v);
        return new { d.Id, d.Name, d.Kind, d.Category, d.CurrentVersion, d.Roles, d.Description, d.OwnerId, d.ModifiedOn, sizeBytes = (int?)v.SizeBytes, importedFrom = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant(), converted };
    }

    private static void Validate(string kind, byte[] content)
    {
        try { _ = kind switch { "DOCX" => DocumentCodecs.ReadDocx(content).Blocks.Count, "RTF" => DocumentCodecs.ReadRtf(content).Blocks.Count, _ => DocumentCodecs.ReadXlsx(content).Count }; }
        catch (Exception ex) when (ex is not OperationCanceledException) { throw ValidationException.Field("file", "Файл пошкоджено або не відповідає формату " + kind); }
    }

    private LabDocumentVersion NewVersion(LabDocument d, int no, byte[] content, string? comment) => new()
    {
        DocumentId = d.Id, VersionNo = no, Content = content, Sha256 = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant(), SizeBytes = content.Length, SavedById = _current.EmployeeId,
        Comment = comment
    };

    /// <summary>Вміст для редактора: HTML (DOCX/RTF) або аркуші (XLSX).</summary>
    public async Task<object> EditorAsync(string id, int? version)
    {
        var d = await LoadAsync(id);
        var v = await VersionAsync(d, version);
        object? body = d.Kind switch
        {
            "XLSX" => new { sheets = DocumentCodecs.ReadXlsx(v.Content) },
            "RTF" => new { html = DocumentCodecs.ToHtml(DocumentCodecs.ReadRtf(v.Content)) },
            _ => new { html = DocumentCodecs.ToHtml(DocumentCodecs.ReadDocx(v.Content)) }
        };
        return new { d.Id, d.Name, d.Kind, d.Category, version = v.VersionNo, currentVersion = d.CurrentVersion, canEdit = CanEdit, body };
    }

    /// <summary>Збереження змін → нова версія. Попередня версія лишається доступною.</summary>
    public async Task<object> SaveAsync(string id, DocumentSaveRequest r)
    {
        _policy.Require(nameof(ApplicationOperations.DocumentsEdit));
        var d = await LoadAsync(id);
        if (r.BaseVersion.HasValue && r.BaseVersion.Value != d.CurrentVersion)
            throw new ConflictException($"Документ уже збережено в версії {d.CurrentVersion} (ви редагували версію {r.BaseVersion}). Відкрийте його заново.") { Code = "DOCUMENT_VERSION_CONFLICT" };
        byte[] content = d.Kind switch
        {
            "XLSX" => DocumentCodecs.WriteXlsx(r.Sheets ?? throw ValidationException.Field("sheets", "Передайте аркуші")),
            "RTF" => DocumentCodecs.WriteRtf(DocumentCodecs.FromHtml(r.Html ?? throw ValidationException.Field("html", "Передайте вміст документа"))),
            _ => DocumentCodecs.WriteDocx(DocumentCodecs.FromHtml(r.Html ?? throw ValidationException.Field("html", "Передайте вміст документа")))
        };
        if (content.Length > MaxBytes) throw ValidationException.Field("html", "Документ завеликий (максимум 10 МБ)");
        d.CurrentVersion++;
        var v = NewVersion(d, d.CurrentVersion, content, r.Comment);
        _db.DocumentVersions.Add(v);
        _audit.Log("UPDATE", "lab_document", d.Id, null, new { d.Name, version = d.CurrentVersion });
        await _db.SaveChangesAsync();
        return Dto(d, v);
    }

    /// <summary>Оригінальний файл (будь-яка версія) для завантаження.</summary>
    public async Task<(byte[] Content, string FileName, string ContentType)> DownloadAsync(string id, int? version, string? format = null)
    {
        var d = await LoadAsync(id);
        var v = await VersionAsync(d, version);
        var (ext, mime) = d.Kind switch { "XLSX" => ("xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"), "RTF" => ("rtf", "application/rtf"), _ => ("docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document") };
        var content = v.Content;
        var f = (format ?? ext).Trim().TrimStart('.').ToLowerInvariant();
        if (f != ext)
        {
            // FR-TND-041: збереження як .doc / .xls (і взаємні docx ⇄ rtf)
            try
            {
                switch (d.Kind, f)
                {
                    case ("XLSX", "xls"): content = BinaryOffice.WriteXls(DocumentCodecs.ReadXlsx(v.Content)); (ext, mime) = ("xls", BinaryOffice.XlsContentType); break;
                    case ("DOCX", "doc"): content = BinaryOffice.WriteDoc(DocumentCodecs.ReadDocx(v.Content)); (ext, mime) = ("doc", BinaryOffice.DocContentType); break;
                    case ("DOCX", "rtf"): content = DocumentCodecs.WriteRtf(DocumentCodecs.ReadDocx(v.Content)); (ext, mime) = ("rtf", "application/rtf"); break;
                    case ("RTF", "doc"): (ext, mime) = ("doc", BinaryOffice.DocContentType); break;
                    case ("RTF", "docx"): content = DocumentCodecs.WriteDocx(DocumentCodecs.ReadRtf(v.Content)); (ext, mime) = ("docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document"); break;
                    default: throw ValidationException.Field("format", d.Kind switch { "XLSX" => "Для таблиці: xlsx або xls", "RTF" => "Для тексту RTF: rtf, doc або docx", _ => "Для тексту DOCX: docx, doc або rtf" });
                }
            }
            catch (ConflictException) { throw; }
            catch (ValidationException) { throw; }
            catch (Exception ex) when (ex is not OperationCanceledException) { throw new ConflictException("Не вдалося перетворити документ у формат " + f + ": " + ex.Message); }
        }
        return (content, $"{d.Name}.v{v.VersionNo}.{ext}", mime);
    }

    public async Task<object> VersionsAsync(string id)
    {
        var d = await LoadAsync(id);
        var list = await _db.DocumentVersions.AsNoTracking().Where(v => v.DocumentId == d.Id).OrderByDescending(v => v.VersionNo).Select(v => new { v.VersionNo, v.SavedById, v.Comment, v.SizeBytes, v.Sha256, at = v.CreatedOn }).ToListAsync();
        return new { d.Id, d.Name, d.CurrentVersion, versions = list };
    }

    /// <summary>Відновити стару версію: її вміст стає новою поточною версією (історія не переписується).</summary>
    public async Task<object> RestoreAsync(string id, int version)
    {
        _policy.Require(nameof(ApplicationOperations.DocumentsEdit));
        var d = await LoadAsync(id);
        var old = await VersionAsync(d, version);
        d.CurrentVersion++;
        var v = NewVersion(d, d.CurrentVersion, old.Content, $"Відновлено версію {version}");
        _db.DocumentVersions.Add(v);
        _audit.Log("RESTORE", "lab_document", d.Id, null, new { from = version, to = d.CurrentVersion });
        await _db.SaveChangesAsync();
        return Dto(d, v);
    }

    public async Task DeleteAsync(string id)
    {
        _policy.Require(nameof(ApplicationOperations.DocumentsEdit));
        var d = await LoadAsync(id);
        d.RecordState = RecordStates.Deleted;
        _audit.Log("DELETE", "lab_document", d.Id, null, new { d.Name });
        await _db.SaveChangesAsync();
    }
}
