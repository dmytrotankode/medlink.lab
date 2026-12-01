using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Wsi;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class PathWsiRequest
{
    public string Url { get; set; } = "";
    public string? Format { get; set; }
    public string? Scanner { get; set; }
    public int? Magnification { get; set; }
    public DateTime? ScannedAt { get; set; }
    public string? Note { get; set; }
}

public sealed class PathSendOutRequest
{
    public string PerformerId { get; set; } = "";
    public string Purpose { get; set; } = "";
    public DateTime? DueAt { get; set; }
    public string? ExternalNumber { get; set; }
    public string? Note { get; set; }
}

public sealed class PathSendOutReturnRequest
{
    public string ResultText { get; set; } = "";
    public bool ChangesDiagnosis { get; set; }
    public string? Reason { get; set; }
    public MedLink.LIS.Api.Services.Ehealth.SignerInfo? Signer { get; set; }
}

public sealed class PathControlRequest { public string Result { get; set; } = ""; }
public sealed class PathDiscrepancyRequest { public string Level { get; set; } = ""; public string? Note { get; set; } }
public sealed class PathDeviceRequest
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "OTHER";
    public bool? IsActive { get; set; }
}

public sealed class PathologyExtService
{
    public static readonly string[] WsiFormats = { "SVS", "NDPI", "MRXS", "TIFF", "DICOM", "OTHER" };
    private static readonly string[] DiscrepancyLevels = { "NONE", "MINOR", "MAJOR" };

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly PathologyService _path;
    private readonly SlideViewerService _viewer;

    public PathologyExtService(LisDbContext db, IAuditService audit, ICurrentEmployee current, PathologyService path, SlideViewerService viewer)
    {
        _db = db; _audit = audit; _current = current; _path = path; _viewer = viewer;
    }

    private async Task<(LabPathSlide Slide, LabOrder Order)> SlideAsync(string id)
    {
        var s = await _db.PathSlides.FirstOrDefaultAsync(x => x.Id == id || x.Barcode == id) ?? throw NotFoundException.For("Скельце", id);
        var o = await _db.Orders.FirstAsync(x => x.Id == s.OrderId);
        return (s, o);
    }

    private static object WsiView(LabPathSlide s) => new
    {
        slideId = s.Id, s.Code, url = s.WsiUrl, format = s.WsiFormat, scanner = s.WsiScanner, magnification = s.WsiMagnification,
        scannedAt = s.WsiScannedAt, attachedAt = s.WsiAttachedAt, note = s.WsiNote, imageId = s.WsiImageId
    };

    public async Task<object> AttachWsiAsync(string slideId, PathWsiRequest req)
    {
        var (s, o) = await SlideAsync(slideId);
        if (s.Status == "DISPOSED") throw new ConflictException($"Скельце {s.Code} утилізовано");
        var url = (req.Url ?? "").Trim();
        if (url.Length == 0) throw ValidationException.Field("url", "Вкажіть посилання на цифрове скельце");
        if (url.Length > 512) throw ValidationException.Field("url", "Посилання задовге (до 512 символів)");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) || string.IsNullOrEmpty(uri.Host))
            throw ValidationException.Field("url", "Посилання має починатися з http:// або https://");
        var format = string.IsNullOrWhiteSpace(req.Format) ? null : req.Format.Trim().ToUpperInvariant();
        if (format != null && !WsiFormats.Contains(format)) throw ValidationException.Field("format", $"Формат: {string.Join(", ", WsiFormats)}");
        if (req.Magnification is < 5 or > 100) throw ValidationException.Field("magnification", "Збільшення сканування: від 5 до 100");
        s.WsiUrl = url; s.WsiFormat = format; s.WsiScanner = string.IsNullOrWhiteSpace(req.Scanner) ? null : req.Scanner.Trim();
        s.WsiMagnification = req.Magnification; s.WsiScannedAt = req.ScannedAt; s.WsiNote = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
        s.WsiAttachedAt = DateTime.UtcNow; s.WsiAttachedById = _current.EmployeeId;
        _db.PathStageLog.Add(new LabPathStageLog { OrderId = o.Id, BlockId = s.BlockId, SlideId = s.Id, Stage = "WSI", PerformedBy = _current.EmployeeId, PerformedByName = _current.FullName ?? _current.EmployeeId, Device = s.WsiScanner, Comment = "Цифрове скельце прикріплено" });
        _audit.Log("PATH_WSI_ATTACH", "lab_path_slide", s.Id, null, new { s.Code, url = uri.GetLeftPart(UriPartial.Path), format });
        await _db.SaveChangesAsync();
        return WsiView(s);
    }

    public async Task<object> DetachWsiAsync(string slideId)
    {
        var (s, o) = await SlideAsync(slideId);
        if (s.WsiUrl == null) throw new ConflictException($"До скельця {s.Code} цифрове зображення не прикріплено");
        s.WsiUrl = null; s.WsiFormat = null; s.WsiScanner = null; s.WsiMagnification = null; s.WsiScannedAt = null; s.WsiAttachedAt = null; s.WsiAttachedById = null; s.WsiNote = null;
        _audit.Log("PATH_WSI_DETACH", "lab_path_slide", s.Id, null, new { s.Code });
        await _db.SaveChangesAsync();
        return new { slideId = s.Id, s.Code, removed = true };
    }

    public async Task<object> CaseWsiAsync(string caseId)
    {
        var o = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == caseId || x.CaseNo == caseId) ?? throw NotFoundException.For("Справа ПГД", caseId);
        var list = await _db.PathSlides.AsNoTracking().Where(s => s.OrderId == o.Id && (s.WsiUrl != null || s.WsiImageId != null)).OrderBy(s => s.Code).ToListAsync();
        return list.Select(WsiView).ToList();
    }

    // ------------------------------------------------------------------ файл зображення скельця (FR-PAT-028) і переглядач скелець
    private static readonly string[] ImageTypes = { "image/jpeg", "image/png", "image/tiff", "image/webp", "application/dicom", "application/octet-stream" };

    /// <summary>Завантажує файл зображення скельця (lab_order_attachment, kind=WSI_IMAGE, SHA-256) і будує піраміду тайлів для переглядача скелець;
    /// попередній файл скельця позначається видаленим.</summary>
    public async Task<object> UploadImageAsync(string slideId, Stream content, string fileName, string? contentType)
    {
        var (s, o) = await SlideAsync(slideId);
        if (s.Status == "DISPOSED") throw new ConflictException($"Скельце {s.Code} утилізовано");
        var type = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType.Trim().ToLowerInvariant();
        if (!ImageTypes.Contains(type)) throw ValidationException.Field("file", "Допустимі файли зображень: JPEG, PNG, TIFF, WebP, DICOM або файл сканера (SVS, NDPI, MRXS)");
        var name = Path.GetFileName(fileName);
        var (a, img) = await _viewer.StoreUploadAsync(s, o, content, name, type);
        if (s.WsiImageId != null)
            foreach (var old in await _db.Attachments.Where(x => x.Id == s.WsiImageId).ToListAsync()) old.RecordState = RecordStates.Deleted;
        await _viewer.RetireAsync(s.Id);
        _db.Attachments.Add(a);
        _db.PathSlideImages.Add(img);
        s.WsiImageId = a.Id;
        var ext = Path.GetExtension(name).TrimStart('.').ToUpperInvariant();
        if (s.WsiFormat == null && WsiFormats.Contains(ext)) s.WsiFormat = ext;
        else if (s.WsiFormat == null && ext is "TIF") s.WsiFormat = "TIFF";
        s.WsiMagnification ??= img.ObjectivePower;
        s.WsiAttachedAt ??= DateTime.UtcNow; s.WsiAttachedById ??= _current.EmployeeId;
        _db.PathStageLog.Add(new LabPathStageLog { OrderId = o.Id, BlockId = s.BlockId, SlideId = s.Id, Stage = "WSI", PerformedBy = _current.EmployeeId, PerformedByName = _current.FullName ?? _current.EmployeeId, Comment = $"Завантажено зображення скельця: {name} ({a.SizeBytes / 1024} КБ)" });
        _audit.Log("PATH_WSI_IMAGE", "lab_order_attachment", a.Id, null, new { s.Code, a.FileName, a.SizeBytes, a.Sha256, viewer = img.Status });
        await _db.SaveChangesAsync();
        return new
        {
            slideId = s.Id, s.Code, imageId = a.Id, a.FileName, a.ContentType, a.SizeBytes, a.Sha256, format = s.WsiFormat,
            viewer = new { id = img.Id, img.Status, img.Width, img.Height, img.Levels, img.MppX, img.MppY, error = img.Status == SlideImageStatuses.Ready ? null : img.ErrorText }
        };
    }

    /// <summary>Файл зображення скельця для перегляду/завантаження: вміст із БД або шлях до оригіналу у файловому сховищі (великі файли).</summary>
    public async Task<(LabOrderAttachment Attachment, string? FilePath)> ImageAsync(string slideId)
    {
        var (s, _) = await SlideAsync(slideId);
        if (s.WsiImageId == null) throw NotFoundException.For("Зображення скельця", s.Code);
        var a = await _db.Attachments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == s.WsiImageId && a.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Зображення скельця", s.Code);
        if (a.Content.Length > 0) return (a, null);
        return (a, await _viewer.SourceFileAsync(a.Id) ?? throw NotFoundException.For("Зображення скельця", s.Code));
    }

    public async Task<object> DeleteImageAsync(string slideId)
    {
        var (s, _) = await SlideAsync(slideId);
        if (s.WsiImageId == null) throw new ConflictException($"До скельця {s.Code} зображення не завантажено");
        foreach (var a in await _db.Attachments.Where(a => a.Id == s.WsiImageId).ToListAsync()) a.RecordState = RecordStates.Deleted;
        await _viewer.RetireAsync(s.Id);
        _audit.Log("PATH_WSI_IMAGE_DELETE", "lab_path_slide", s.Id, null, new { s.Code, imageId = s.WsiImageId });
        s.WsiImageId = null;
        await _db.SaveChangesAsync();
        return new { slideId = s.Id, s.Code, removed = true };
    }

    public async Task<object> SetControlAsync(string slideId, PathControlRequest req)
    {
        var (s, _) = await SlideAsync(slideId);
        if (!s.IsIhc) throw new ConflictException("Контрольне скельце визначається лише для ІГХ-скелець");
        var result = (req.Result ?? "").Trim().ToUpperInvariant();
        if (result is not ("PASS" or "FAIL" or "")) throw ValidationException.Field("result", "Результат контролю: PASS (пройдено) або FAIL (не пройдено); порожньо — зняти позначку");
        s.ControlResult = result == "" ? null : result; s.ControlAt = result == "" ? null : DateTime.UtcNow;
        _audit.Log("PATH_IHC_CONTROL", "lab_path_slide", s.Id, null, new { s.Code, s.Marker, result });
        await _db.SaveChangesAsync();
        return new { slideId = s.Id, s.Code, s.Marker, s.ControlResult, s.ControlAt };
    }

    public async Task<object> SetDiscrepancyAsync(string caseId, PathDiscrepancyRequest req)
    {
        var r = await _db.PathReferrals.Include(x => x.Order).FirstOrDefaultAsync(x => x.OrderId == caseId || x.Order!.CaseNo == caseId) ?? throw NotFoundException.For("Справа ПГД", caseId);
        if (r.Order!.PathologyKind != PathKinds.Cito) throw new ConflictException("Розбіжність терміновий/плановий фіксується лише для термінових інтраопераційних справ");
        var level = (req.Level ?? "").Trim().ToUpperInvariant();
        if (!DiscrepancyLevels.Contains(level)) throw ValidationException.Field("level", "Рівень розбіжності: NONE (немає), MINOR (незначна), MAJOR (значна)");
        if (level != "NONE" && string.IsNullOrWhiteSpace(req.Note)) throw ValidationException.Field("note", "Опишіть розбіжність між терміновим і плановим висновком");
        if (r.Stage != PathStages.Signed) throw new ConflictException("Розбіжність фіксується після підпису планового висновку");
        r.CitoDiscrepancy = level; r.CitoDiscrepancyNote = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
        _audit.Log("PATH_CITO_DISCREPANCY", "lab_order", r.OrderId, null, new { level });
        await _db.SaveChangesAsync();
        return new { caseId = r.OrderId, level, note = r.CitoDiscrepancyNote };
    }

    public async Task<object> DevicesAsync(bool all)
    {
        var list = await _db.PathDevices.AsNoTracking().Where(d => all || d.IsActive).OrderBy(d => d.Kind).ThenBy(d => d.Name).ToListAsync();
        return list.Select(d => new { d.Id, d.Code, d.Name, d.Kind, kindLabel = PathDeviceKinds.Label(d.Kind), d.IsActive }).ToList();
    }

    public async Task<object> SaveDeviceAsync(string? id, PathDeviceRequest req)
    {
        var code = (req.Code ?? "").Trim().ToUpperInvariant(); var name = (req.Name ?? "").Trim(); var kind = (req.Kind ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0 || code.Length > 32) throw ValidationException.Field("code", "Код пристрою: від 1 до 32 символів");
        if (name.Length == 0) throw ValidationException.Field("name", "Вкажіть назву пристрою");
        if (!PathDeviceKinds.All.Contains(kind)) throw ValidationException.Field("kind", "Вид пристрою: гістопроцесор, станція заливки, мікротом, автомат фарбування або інший");
        var d = id == null ? null : await _db.PathDevices.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Пристрій", id);
        if (await _db.PathDevices.AnyAsync(x => x.Code == code && (d == null || x.Id != d.Id))) throw new ConflictException($"Пристрій з кодом «{code}» уже є");
        if (d == null) { d = new LabPathDevice(); _db.PathDevices.Add(d); }
        d.Code = code; d.Name = name; d.Kind = kind; if (req.IsActive.HasValue) d.IsActive = req.IsActive.Value;
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_path_device", d.Id, null, new { code, name, kind, d.IsActive });
        await _db.SaveChangesAsync();
        return new { d.Id, d.Code, d.Name, d.Kind, kindLabel = PathDeviceKinds.Label(d.Kind), d.IsActive };
    }

    public async Task<object> BlockHistoryAsync(string blockId)
    {
        var b = await _db.PathBlocks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == blockId || x.Barcode == blockId) ?? throw NotFoundException.For("Блок", blockId);
        var slideIds = await _db.PathSlides.AsNoTracking().Where(s => s.BlockId == b.Id).Select(s => s.Id).ToListAsync();
        var log = await _db.PathStageLog.AsNoTracking().Where(l => l.OrderId == b.OrderId && (l.BlockId == b.Id || (l.SlideId != null && slideIds.Contains(l.SlideId)))).OrderBy(l => l.PerformedAt).ToListAsync();
        return new
        {
            blockId = b.Id, b.Code, b.Barcode, b.Status,
            history = log.Select(l => new { l.Stage, stageLabel = l.Stage == "WSI" ? "Цифрове скельце" : PathStages.Label(l.Stage), l.SlideId, l.PerformedAt, executor = l.PerformedByName, device = l.Device, l.Comment })
        };
    }

    private static object SendOutView(LabPathSendOut x, string? blockCode, string? caseNo, string? performer) => new
    {
        x.Id, x.OrderId, caseNo, x.BlockId, blockCode, x.PerformerId, performer, x.Purpose, x.Status, statusLabel = StatusLabel(x.Status), x.SentAt, x.DueAt, x.ExternalNumber, x.ReturnedAt, x.ResultText, x.AddendumVersion, x.Note,
        overdue = x.Status == "SENT" && x.DueAt.HasValue && x.DueAt < DateTime.UtcNow
    };
    private static string StatusLabel(string s) => s switch { "SENT" => "Відправлено", "RETURNED" => "Результат повернуто", "CANCELLED" => "Скасовано", _ => s };

    public async Task<object> SendOutAsync(string blockId, PathSendOutRequest req)
    {
        var b = await _db.PathBlocks.FirstOrDefaultAsync(x => x.Id == blockId || x.Barcode == blockId) ?? throw NotFoundException.For("Блок", blockId);
        if (b.IsExternal) throw new ConflictException("Зовнішній блок консультації не направляється повторно");
        if (b.Status == "ISSUED") throw new ConflictException($"Блок {b.Code} видано з архіву — спершу прийміть його назад");
        var purpose = (req.Purpose ?? "").Trim();
        if (purpose.Length == 0) throw ValidationException.Field("purpose", "Вкажіть мету направлення (наприклад, молекулярне дослідження)");
        var perf = await _db.Performers.AsNoTracking().FirstOrDefaultAsync(p => p.Id == req.PerformerId) ?? throw ValidationException.Field("performerId", "Оберіть зовнішню лабораторію зі списку виконавців");
        if (!perf.IsActive || perf.Kind != PerformerKinds.External) throw ValidationException.Field("performerId", "Виконавець має бути активною зовнішньою лабораторією");
        if (await _db.PathSendOuts.AnyAsync(x => x.BlockId == b.Id && x.Status == "SENT")) throw new ConflictException($"Блок {b.Code} уже направлено — дочекайтеся результату або скасуйте направлення");
        var o = await _db.Orders.AsNoTracking().FirstAsync(x => x.Id == b.OrderId);
        var x = new LabPathSendOut
        {
            OrderId = b.OrderId, BlockId = b.Id, PerformerId = perf.Id, Purpose = purpose, DueAt = req.DueAt ?? DateTime.UtcNow.AddHours(perf.DefaultTatHours),
            SentById = _current.EmployeeId, ExternalNumber = string.IsNullOrWhiteSpace(req.ExternalNumber) ? null : req.ExternalNumber.Trim(), Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim()
        };
        _db.PathSendOuts.Add(x);
        _db.PathStageLog.Add(new LabPathStageLog { OrderId = b.OrderId, BlockId = b.Id, Stage = "SENDOUT", PerformedBy = _current.EmployeeId, PerformedByName = _current.FullName ?? _current.EmployeeId, Comment = $"Направлено в «{perf.Name}»: {purpose}" });
        _audit.Log("PATH_SENDOUT", "lab_path_block", b.Id, null, new { performer = perf.Name, purpose });
        await _db.SaveChangesAsync();
        return SendOutView(x, b.Code, o.CaseNo, perf.Name);
    }

    public async Task<object> SendOutsAsync(string? status, string? caseId)
    {
        var q = _db.PathSendOuts.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) { var st = status.Trim().ToUpperInvariant(); q = q.Where(x => x.Status == st); }
        if (!string.IsNullOrWhiteSpace(caseId))
        {
            var oid = await _db.Orders.AsNoTracking().Where(o => o.Id == caseId || o.CaseNo == caseId).Select(o => o.Id).FirstOrDefaultAsync();
            q = q.Where(x => x.OrderId == oid);
        }
        var list = await q.OrderByDescending(x => x.SentAt).Take(500).ToListAsync();
        var blocks = (await _db.PathBlocks.AsNoTracking().Where(b => list.Select(l => l.BlockId).Contains(b.Id)).Select(b => new { b.Id, b.Code }).ToListAsync()).ToDictionary(b => b.Id, b => b.Code);
        var orders = (await _db.Orders.AsNoTracking().Where(o => list.Select(l => l.OrderId).Contains(o.Id)).Select(o => new { o.Id, o.CaseNo }).ToListAsync()).ToDictionary(o => o.Id, o => o.CaseNo);
        var perfs = (await _db.Performers.AsNoTracking().Select(p => new { p.Id, p.Name }).ToListAsync()).ToDictionary(p => p.Id, p => p.Name);
        return list.Select(x => SendOutView(x, blocks.GetValueOrDefault(x.BlockId), orders.GetValueOrDefault(x.OrderId), perfs.GetValueOrDefault(x.PerformerId))).ToList();
    }

    public async Task<object> ReturnAsync(string id, PathSendOutReturnRequest req)
    {
        var x = await _db.PathSendOuts.FirstOrDefaultAsync(s => s.Id == id) ?? throw NotFoundException.For("Направлення блока", id);
        if (x.Status != "SENT") throw new ConflictException($"Направлення в стані «{StatusLabel(x.Status)}» — повернути результат не можна");
        if (string.IsNullOrWhiteSpace(req.ResultText)) throw ValidationException.Field("resultText", "Внесіть результат зовнішньої лабораторії");
        var r = await _db.PathReferrals.AsNoTracking().FirstAsync(p => p.OrderId == x.OrderId);
        var perf = await _db.Performers.AsNoTracking().FirstAsync(p => p.Id == x.PerformerId);
        var b = await _db.PathBlocks.AsNoTracking().FirstAsync(p => p.Id == x.BlockId);
        var text = req.ResultText.Trim();
        if (r.Stage == PathStages.Signed)
        {
            await _path.AddendumAsync(x.OrderId, new PathAddendumRequest
            {
                Type = "MOLECULAR", Text = $"Зовнішня лабораторія «{perf.Name}», блок {b.Code} ({x.Purpose}): {text}", ChangesDiagnosis = req.ChangesDiagnosis, Reason = req.Reason, Signer = req.Signer
            });
            x.AddendumVersion = await _db.PathReports.AsNoTracking().Where(p => p.OrderId == x.OrderId && p.Kind == PathReportKinds.Addendum).MaxAsync(p => (int?)p.Version);
        }
        x.Status = "RETURNED"; x.ReturnedAt = DateTime.UtcNow; x.ResultText = text;
        _db.PathStageLog.Add(new LabPathStageLog { OrderId = x.OrderId, BlockId = x.BlockId, Stage = "SENDOUT", PerformedBy = _current.EmployeeId, PerformedByName = _current.FullName ?? _current.EmployeeId, Comment = $"Результат від «{perf.Name}» повернуто" + (x.AddendumVersion.HasValue ? $", доповнення v{x.AddendumVersion}" : " (справу ще не підписано)") });
        _audit.Log("PATH_SENDOUT_RETURN", "lab_path_sendout", x.Id, null, new { x.AddendumVersion });
        await _db.SaveChangesAsync();
        var o = await _db.Orders.AsNoTracking().FirstAsync(p => p.Id == x.OrderId);
        return SendOutView(x, b.Code, o.CaseNo, perf.Name);
    }

    public async Task<object> CancelSendOutAsync(string id)
    {
        var x = await _db.PathSendOuts.FirstOrDefaultAsync(s => s.Id == id) ?? throw NotFoundException.For("Направлення блока", id);
        if (x.Status != "SENT") throw new ConflictException($"Направлення в стані «{StatusLabel(x.Status)}» — скасувати не можна");
        x.Status = "CANCELLED";
        _audit.Log("PATH_SENDOUT_CANCEL", "lab_path_sendout", x.Id, null, null);
        await _db.SaveChangesAsync();
        var b = await _db.PathBlocks.AsNoTracking().FirstAsync(p => p.Id == x.BlockId);
        var o = await _db.Orders.AsNoTracking().FirstAsync(p => p.Id == x.OrderId);
        var perf = await _db.Performers.AsNoTracking().FirstAsync(p => p.Id == x.PerformerId);
        return SendOutView(x, b.Code, o.CaseNo, perf.Name);
    }

    private static double? Median(List<double> v) => v.Count == 0 ? null : Math.Round(PercentileOf(v, 50), 1);
    private static double? P90(List<double> v) => v.Count == 0 ? null : Math.Round(PercentileOf(v, 90), 1);
    public static double PercentileOf(List<double> values, double p)
    {
        var s = values.OrderBy(x => x).ToList();
        if (p == 50) return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
        var rank = (int)Math.Ceiling(p / 100.0 * s.Count);
        return s[Math.Clamp(rank, 1, s.Count) - 1];
    }
    private static double Hours(DateTime from, DateTime to) => (to - from).TotalHours;
    private static double Share(int part, int whole) => whole == 0 ? 0 : Math.Round(100.0 * part / whole, 1);

    public async Task<object> AnalyticsAsync(DateTime? from, DateTime? to, string? kind)
    {
        var end = (to ?? DateTime.UtcNow).Date.AddDays(1);
        var start = (from ?? end.AddDays(-91)).Date;
        if (start >= end) throw ValidationException.Field("from", "Початок періоду має бути раніше за кінець");
        var k = string.IsNullOrWhiteSpace(kind) ? null : kind.Trim().ToUpperInvariant();
        if (k != null && !PathKinds.All.Contains(k)) throw ValidationException.Field("kind", "Невідомий тип матеріалу");

        var refs = await _db.PathReferrals.AsNoTracking().Include(r => r.Order).Where(r => r.CreatedOn >= start && r.CreatedOn < end && (k == null || r.Order!.PathologyKind == k)).ToListAsync();
        var ids = refs.Select(r => r.OrderId).ToList();
        var accepted = refs.Where(r => r.IntakeStatus == PathIntake.Accepted).ToList();
        var reports = await _db.PathReports.AsNoTracking().Where(p => ids.Contains(p.OrderId)).ToListAsync();
        var main = reports.Where(p => p.Kind == PathReportKinds.Main && p.SignedAt != null).GroupBy(p => p.OrderId).ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Version).First());
        var staining = (await _db.PathStageLog.AsNoTracking().Where(l => ids.Contains(l.OrderId) && l.Stage == PathStages.Staining).Select(l => new { l.OrderId, l.PerformedAt }).ToListAsync())
            .GroupBy(l => l.OrderId).ToDictionary(g => g.Key, g => g.Max(l => l.PerformedAt));
        var dispatch = (await _db.PathDispatches.AsNoTracking().Where(d => ids.Contains(d.OrderId)).Select(d => new { d.OrderId, d.CreatedOn }).ToListAsync())
            .GroupBy(d => d.OrderId).ToDictionary(g => g.Key, g => g.Min(d => d.CreatedOn));

        var tat = accepted.GroupBy(r => r.Order!.PathologyKind ?? "—").OrderBy(g => g.Key).Select(g =>
        {
            var seg = new Dictionary<string, List<double>> { ["receiptToGross"] = new(), ["grossToSlides"] = new(), ["slidesToConclusion"] = new(), ["conclusionToIssue"] = new(), ["total"] = new() };
            foreach (var r in g)
            {
                var t0 = r.AcceptedAt ?? r.Order!.OrderDatetime;
                DateTime? gross = r.GrossFinishedAt, slides = staining.TryGetValue(r.OrderId, out var st) ? st : null;
                DateTime? concl = main.TryGetValue(r.OrderId, out var rep) ? rep.SignedAt : null;
                DateTime? issue = dispatch.TryGetValue(r.OrderId, out var di) ? di : null;
                if (gross.HasValue && gross >= t0) seg["receiptToGross"].Add(Hours(t0, gross.Value));
                if (gross.HasValue && slides.HasValue && slides >= gross) seg["grossToSlides"].Add(Hours(gross.Value, slides.Value));
                if (slides.HasValue && concl.HasValue && concl >= slides) seg["slidesToConclusion"].Add(Hours(slides.Value, concl.Value));
                if (concl.HasValue && issue.HasValue && issue >= concl) seg["conclusionToIssue"].Add(Hours(concl.Value, issue.Value));
                if (concl.HasValue && concl >= t0) seg["total"].Add(Hours(t0, concl.Value));
            }
            object Seg(string key) => new { count = seg[key].Count, medianHours = Median(seg[key]), p90Hours = P90(seg[key]) };
            return new
            {
                kind = g.Key, kindLabel = PathKinds.Label(g.Key), cases = g.Count(),
                receiptToGross = Seg("receiptToGross"), grossToSlides = Seg("grossToSlides"), slidesToConclusion = Seg("slidesToConclusion"), conclusionToIssue = Seg("conclusionToIssue"), receiptToConclusion = Seg("total")
            };
        }).ToList();

        var rejected = refs.Where(r => r.IntakeStatus == PathIntake.Rejected).ToList();
        var decided = refs.Count(r => r.IntakeStatus != PathIntake.Incoming);
        var citoSigned = refs.Where(r => r.Order!.PathologyKind == PathKinds.Cito && main.ContainsKey(r.OrderId)).ToList();
        var citoMarked = citoSigned.Where(r => r.CitoDiscrepancy != null).ToList();
        var addenda = reports.Where(p => p.Kind == PathReportKinds.Addendum && p.SignedAt != null).ToList();
        var slides = await _db.PathSlides.AsNoTracking().Where(s => ids.Contains(s.OrderId)).ToListAsync();
        var activeSlides = slides.Where(s => s.Status != "DISPOSED").ToList();
        var recuts = slides.Where(s => s.ReplacesSlideId != null).ToList();
        var controls = slides.Where(s => s.ControlResult != null).ToList();

        var blocks = await _db.PathBlocks.AsNoTracking().Where(b => ids.Contains(b.OrderId) && !b.IsExternal).Select(b => new { b.Id, b.OrderId }).ToListAsync();
        var blocksByCase = blocks.GroupBy(b => b.OrderId).ToDictionary(g => g.Key, g => g.Count());
        var slidesByCase = activeSlides.GroupBy(s => s.OrderId).ToDictionary(g => g.Key, g => g.Count());
        var doctors = accepted.Where(r => r.PathologistId != null).GroupBy(r => new { Id = r.PathologistId!, Name = r.PathologistName ?? r.PathologistId! }).Select(g => new
        {
            id = g.Key.Id, name = g.Key.Name, cases = g.Count(), blocks = g.Sum(r => blocksByCase.GetValueOrDefault(r.OrderId)), slides = g.Sum(r => slidesByCase.GetValueOrDefault(r.OrderId)),
            signed = g.Count(r => main.ContainsKey(r.OrderId))
        }).OrderByDescending(x => x.cases).ToList();
        var logs = await _db.PathStageLog.AsNoTracking().Where(l => ids.Contains(l.OrderId) && l.PerformedBy != null && (l.Stage == PathStages.Processing || l.Stage == PathStages.Embedding || l.Stage == PathStages.Sectioning || l.Stage == PathStages.Staining || l.Stage == PathStages.Coverslip || l.Stage == PathStages.Decalcification)).ToListAsync();
        var techs = logs.GroupBy(l => new { Id = l.PerformedBy!, Name = l.PerformedByName ?? l.PerformedBy! }).Select(g => new
        {
            id = g.Key.Id, name = g.Key.Name, cases = g.Select(l => l.OrderId).Distinct().Count(), blocks = g.Where(l => l.BlockId != null).Select(l => l.BlockId).Distinct().Count(),
            slides = g.Where(l => l.SlideId != null).Select(l => l.SlideId).Distinct().Count(), operations = g.Count()
        }).OrderByDescending(x => x.operations).ToList();

        return new
        {
            from = start, to = end.AddDays(-1), kind = k,
            totals = new { referrals = refs.Count, accepted = accepted.Count, signed = refs.Count(r => main.ContainsKey(r.OrderId)), blocks = blocks.Count, slides = activeSlides.Count },
            tat,
            quality = new
            {
                rejected = new
                {
                    count = rejected.Count, decided, sharePercent = Share(rejected.Count, decided),
                    byReason = rejected.GroupBy(r => r.RejectReason ?? "—").Select(g => new { reason = g.Key, count = g.Count(), sharePercent = Share(g.Count(), rejected.Count) }).OrderByDescending(x => x.count).ToList()
                },
                citoDiscrepancy = new
                {
                    cases = citoSigned.Count, marked = citoMarked.Count,
                    minor = citoMarked.Count(r => r.CitoDiscrepancy == "MINOR"), major = citoMarked.Count(r => r.CitoDiscrepancy == "MAJOR"),
                    sharePercent = Share(citoMarked.Count(r => r.CitoDiscrepancy is "MINOR" or "MAJOR"), citoMarked.Count)
                },
                addenda = new
                {
                    signedCases = main.Count, addenda = addenda.Count, changedDiagnosis = addenda.Count(a => a.ChangesDiagnosis),
                    changedDiagnosisSharePercent = Share(addenda.Count(a => a.ChangesDiagnosis), addenda.Count)
                },
                recuts = new { slides = activeSlides.Count, recut = recuts.Count, sharePercent = Share(recuts.Count, slides.Count) },
                ihcControl = new { controls = controls.Count, passed = controls.Count(s => s.ControlResult == "PASS"), failed = controls.Count(s => s.ControlResult == "FAIL"), failSharePercent = Share(controls.Count(s => s.ControlResult == "FAIL"), controls.Count) }
            },
            workload = new { pathologists = doctors, technicians = techs }
        };
    }
}
