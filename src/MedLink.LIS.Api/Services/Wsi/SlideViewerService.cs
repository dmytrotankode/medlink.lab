using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Wsi;

public sealed class SlideMetaRequest
{
    public int? Magnification { get; set; }
    public double? MppX { get; set; }
    public double? MppY { get; set; }
}

public sealed class SlideAnnotationRequest
{
    public string? Kind { get; set; }
    public List<double[]>? Points { get; set; }
    public string? Label { get; set; }
    public string? Color { get; set; }
}

/// <summary>Переглядач скелець: піраміда тайлів (DZI), метадані, анотації лікаря, знімки поля зору для висновку.</summary>
public sealed class SlideViewerService
{
    /// <summary>Оригінали до цього розміру зберігаються також у БД (lab_order_attachment), більші — лише у файловому сховищі.</summary>
    public const long DbCopyMaxBytes = 20_000_000;
    public const long MaxSnapshotBytes = 10_000_000;
    public const string SnapshotKind = "WSI_SNAPSHOT";
    private const int MaxPoints = 500;
    private static readonly Regex TileName = new(@"^(\d{1,6})_(\d{1,6})\.jpg$", RegexOptions.Compiled);
    private static readonly Regex ColorRx = new("^#[0-9a-fA-F]{6}$", RegexOptions.Compiled);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly LisDbContext _db;
    private readonly SlidePyramidStore _store;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;

    public SlideViewerService(LisDbContext db, SlidePyramidStore store, IAuditService audit, ICurrentEmployee current)
    {
        _db = db; _store = store; _audit = audit; _current = current;
    }

    public long MaxUploadBytes => _store.MaxUploadBytes;

    private async Task<LabPathSlide> SlideAsync(string id) =>
        await _db.PathSlides.FirstOrDefaultAsync(x => x.Id == id || x.Barcode == id) ?? throw NotFoundException.For("Скельце", id);

    private Task<LabPathSlideImage?> CurrentImageAsync(LabPathSlide s) => s.WsiImageId == null
        ? Task.FromResult<LabPathSlideImage?>(null)
        : _db.PathSlideImages.Where(i => i.SlideId == s.Id && i.AttachmentId == s.WsiImageId && i.RecordState != RecordStates.Deleted).OrderByDescending(i => i.CreatedOn).FirstOrDefaultAsync();

    // ------------------------------------------------------------------ завантаження оригіналу
    /// <summary>Зберігає оригінал (файлове сховище; до 20 МБ — також у БД), читає метадані й будує піраміду тайлів.
    /// Якщо побудова довша за Lab:Wsi:WaitSeconds, вона завершується у фоні, а стан видно в дескрипторі.</summary>
    public async Task<(LabOrderAttachment Attachment, LabPathSlideImage Image)> StoreUploadAsync(LabPathSlide s, LabOrder o, Stream content, string fileName, string contentType)
    {
        var imageId = Guid.NewGuid().ToString();
        var ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        string path;
        try { path = await _store.SaveSourceAsync(imageId, new LimitedStream(content, _store.MaxUploadBytes), ext); }
        catch (FileTooLargeException) { _store.Delete(imageId); throw ValidationException.Field("file", $"Файл більший за {_store.MaxUploadBytes / 1024 / 1024} МБ"); }
        var size = new FileInfo(path).Length;
        if (size == 0) { _store.Delete(imageId); throw ValidationException.Field("file", "Файл порожній"); }
        string sha;
        await using (var f = File.OpenRead(path)) sha = Convert.ToHexString(await SHA256.HashDataAsync(f)).ToLowerInvariant();

        var a = new LabOrderAttachment
        {
            OrderId = o.Id, SlideId = s.Id, Kind = "WSI_IMAGE", FileName = fileName, ContentType = contentType, SizeBytes = size, Sha256 = sha,
            Content = size <= DbCopyMaxBytes ? await File.ReadAllBytesAsync(path) : Array.Empty<byte>(), VisibleToPatient = false
        };
        var img = new LabPathSlideImage
        {
            Id = imageId, SlideId = s.Id, OrderId = o.Id, AttachmentId = a.Id, FileName = fileName, SizeBytes = size, Sha256 = sha, SourceOnDisk = size > DbCopyMaxBytes,
            TileSize = SlidePyramidStore.TileSize, Overlap = SlidePyramidStore.Overlap
        };
        var info = SlidePyramidStore.Probe(path, out var probeError);
        if (info == null)
        {
            img.Status = SlidePyramidStore.EngineError == null ? SlideImageStatuses.Unsupported : SlideImageStatuses.Failed;
            img.ErrorText = Trim(probeError, 512);
            if (!img.SourceOnDisk) _store.Delete(imageId);
        }
        else
        {
            ApplyInfo(img, info);
            var build = _store.BuildAsync(imageId);
            if (await Task.WhenAny(build, Task.Delay(_store.WaitForBuild)) == build) Apply(img, await build);
        }
        return (a, img);
    }

    private static void ApplyInfo(LabPathSlideImage img, SlideImageInfo info)
    {
        img.Width = info.Width; img.Height = info.Height;
        img.MppX ??= info.MppX; img.MppY ??= info.MppY ?? info.MppX;
        img.ObjectivePower ??= info.ObjectivePower;
    }

    private static void Apply(LabPathSlideImage img, SlidePyramidResult r)
    {
        if (r.Ok)
        {
            ApplyInfo(img, r.Info!);
            img.Levels = r.Levels; img.Status = SlideImageStatuses.Ready; img.ReadyAt = DateTime.UtcNow; img.ErrorText = null;
        }
        else { img.Status = r.Unsupported ? SlideImageStatuses.Unsupported : SlideImageStatuses.Failed; img.ErrorText = Trim(r.Error, 512); }
    }

    /// <summary>Видаляє піраміду попереднього зображення скельця (оригінал у сховищі лишається, якщо його немає в БД).</summary>
    public async Task RetireAsync(string slideId)
    {
        foreach (var old in await _db.PathSlideImages.Where(i => i.SlideId == slideId && i.RecordState != RecordStates.Deleted).ToListAsync())
        {
            old.RecordState = RecordStates.Deleted;
            if (!old.SourceOnDisk) _store.Delete(old.Id);
        }
    }

    /// <summary>Стан піраміди для зображення: дозбирає завершену фонову побудову, перезапускає перервану,
    /// відновлює втрачені тайли з оригіналу та створює піраміду для файлів, завантажених до появи переглядача.</summary>
    private async Task<LabPathSlideImage?> EnsureAsync(LabPathSlide s)
    {
        if (s.WsiImageId == null) return null;
        var img = await CurrentImageAsync(s);
        if (img == null)
        {
            var a = await _db.Attachments.FirstOrDefaultAsync(x => x.Id == s.WsiImageId && x.RecordState != RecordStates.Deleted);
            if (a == null || a.Content.Length == 0) return null;
            using var ms = new MemoryStream(a.Content);
            var stored = await StoreUploadAsync(s, await _db.Orders.FirstAsync(x => x.Id == s.OrderId), ms, a.FileName, a.ContentType);
            img = stored.Image; img.AttachmentId = a.Id;
            _db.PathSlideImages.Add(img);
            await _db.SaveChangesAsync();
            return img;
        }
        if (img.Status is SlideImageStatuses.Unsupported) return img;
        var ready = _store.IsReady(img.Id);
        if (img.Status == SlideImageStatuses.Ready && ready) return img;
        if (img.Status == SlideImageStatuses.Processing && ready)
        {
            img.Status = SlideImageStatuses.Ready; img.ReadyAt = DateTime.UtcNow;
            img.Levels ??= img.Width is int w && img.Height is int h ? (int)Math.Ceiling(Math.Log2(Math.Max(w, h))) + 1 : null;
            await _db.SaveChangesAsync();
            return img;
        }
        if (_store.IsBuilding(img.Id)) return img;
        if (img.Status == SlideImageStatuses.Processing && _store.LastError(img.Id) is { } err)
        {
            img.Status = SlideImageStatuses.Failed; img.ErrorText = Trim(err, 512);
            await _db.SaveChangesAsync();
            return img;
        }
        if (img.Status == SlideImageStatuses.Failed && SlidePyramidStore.EngineError != null) return img;
        // тайли втрачено або побудову перервано (перезапуск сервера): будуємо заново з оригіналу
        if (_store.SourcePath(img.Id) == null)
        {
            var a = await _db.Attachments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == img.AttachmentId);
            if (a == null || a.Content.Length == 0)
            {
                img.Status = SlideImageStatuses.Failed; img.ErrorText = "Оригінал зображення відсутній у файловому сховищі";
                await _db.SaveChangesAsync();
                return img;
            }
            using var ms = new MemoryStream(a.Content);
            await _store.SaveSourceAsync(img.Id, ms, Path.GetExtension(a.FileName).TrimStart('.').ToLowerInvariant());
        }
        img.Status = SlideImageStatuses.Processing; img.ErrorText = null;
        var build = _store.BuildAsync(img.Id);
        if (await Task.WhenAny(build, Task.Delay(TimeSpan.FromSeconds(2))) == build) Apply(img, await build);
        await _db.SaveChangesAsync();
        return img;
    }

    // ------------------------------------------------------------------ дескриптор і тайли
    public async Task<object> DescriptorAsync(string slideId)
    {
        var s = await SlideAsync(slideId);
        var img = await EnsureAsync(s);
        var block = await _db.PathBlocks.AsNoTracking().Where(b => b.Id == s.BlockId).Select(b => b.Code).FirstOrDefaultAsync();
        var caseNo = await _db.Orders.AsNoTracking().Where(o => o.Id == s.OrderId).Select(o => o.CaseNo ?? o.OrderNumber).FirstOrDefaultAsync();
        return new
        {
            slideId = s.Id, caseId = s.OrderId, caseNo, s.Code, blockCode = block, s.StainMethod, s.IsIhc, s.Marker, s.Status,
            magnification = s.WsiMagnification ?? img?.ObjectivePower, scanner = s.WsiScanner, externalUrl = s.WsiUrl,
            image = img == null ? null : new
            {
                id = img.Id, img.Status, img.FileName, img.SizeBytes, img.Width, img.Height, img.TileSize, img.Overlap, img.Levels, format = SlidePyramidStore.TileFormat,
                mppX = img.MppX, mppY = img.MppY, objectivePower = img.ObjectivePower, error = img.Status is SlideImageStatuses.Ready or SlideImageStatuses.Processing ? null : img.ErrorText
            }
        };
    }

    /// <summary>Дескриптор DZI (XML) готової піраміди.</summary>
    public async Task<string> DziXmlAsync(string slideId)
    {
        var s = await SlideAsync(slideId);
        var img = await EnsureAsync(s) ?? throw NotFoundException.For("Цифрове зображення скельця", s.Code);
        if (img.Status != SlideImageStatuses.Ready) throw new ConflictException($"Зображення скельця {s.Code} ще не готове до перегляду");
        return await File.ReadAllTextAsync(_store.DziPath(img.Id));
    }

    /// <summary>Шлях до файлу тайла готової піраміди.</summary>
    public async Task<(string Path, string ImageId)> TileAsync(string slideId, int level, string tile)
    {
        var m = TileName.Match(tile ?? "");
        if (!m.Success || level < 0 || level > 40) throw NotFoundException.For("Тайл", tile ?? "");
        var imageId = await (from s in _db.PathSlides.AsNoTracking()
                             where s.Id == slideId && s.WsiImageId != null
                             join i in _db.PathSlideImages.AsNoTracking() on s.WsiImageId equals i.AttachmentId
                             where i.SlideId == s.Id && i.RecordState != RecordStates.Deleted && i.Status == SlideImageStatuses.Ready
                             orderby i.CreatedOn descending
                             select i.Id).FirstOrDefaultAsync() ?? throw NotFoundException.For("Цифрове зображення скельця", slideId);
        var path = _store.TilePath(imageId, level, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
        if (!File.Exists(path)) throw NotFoundException.For("Тайл", $"{level}/{tile}");
        return (path, imageId);
    }

    /// <summary>Оригінал великого файлу, що зберігається лише у файловому сховищі.</summary>
    public async Task<string?> SourceFileAsync(string attachmentId)
    {
        var img = await _db.PathSlideImages.AsNoTracking().Where(i => i.AttachmentId == attachmentId).OrderByDescending(i => i.CreatedOn).FirstOrDefaultAsync();
        return img == null ? null : _store.SourcePath(img.Id);
    }

    // ------------------------------------------------------------------ метадані
    public async Task<object> SetMetaAsync(string slideId, SlideMetaRequest req)
    {
        var s = await SlideAsync(slideId);
        if (req.Magnification is < 1 or > 200) throw ValidationException.Field("magnification", "Збільшення: від 1 до 200");
        if (req.MppX is <= 0 or > 100 || req.MppY is <= 0 or > 100) throw ValidationException.Field("mppX", "Мкм на піксель: більше 0 і не більше 100");
        var before = new { s.WsiMagnification };
        s.WsiMagnification = req.Magnification;
        var img = await CurrentImageAsync(s);
        if (img != null)
        {
            img.MppX = req.MppX; img.MppY = req.MppY ?? req.MppX;
            foreach (var a in await _db.PathSlideAnnotations.Where(x => x.SlideId == s.Id && x.RecordState != RecordStates.Deleted).ToListAsync())
                Measure(a, Points(a.Points), img);
        }
        else if (req.MppX != null) throw new ConflictException($"До скельця {s.Code} зображення не завантажено");
        _audit.Log("PATH_WSI_META", "lab_path_slide", s.Id, before, new { s.WsiMagnification, mppX = img?.MppX, mppY = img?.MppY });
        await _db.SaveChangesAsync();
        return await DescriptorAsync(s.Id);
    }

    // ------------------------------------------------------------------ анотації
    private static object View(LabPathSlideAnnotation a) => new
    {
        a.Id, a.SlideId, a.Kind, points = Points(a.Points), a.Label, a.Color, a.LengthUm, a.AreaUm2, a.AuthorId, a.AuthorName, a.CreatedOn, a.ModifiedOn
    };

    private static List<double[]> Points(string json) => JsonSerializer.Deserialize<List<double[]>>(json, Json) ?? new();

    public async Task<List<object>> AnnotationsAsync(string slideId)
    {
        var s = await SlideAsync(slideId);
        return (await _db.PathSlideAnnotations.AsNoTracking().Where(a => a.SlideId == s.Id && a.RecordState != RecordStates.Deleted).OrderBy(a => a.CreatedOn).ToListAsync()).Select(View).ToList();
    }

    public async Task<object> AddAnnotationAsync(string slideId, SlideAnnotationRequest req)
    {
        var s = await SlideAsync(slideId);
        var img = await CurrentImageAsync(s);
        if (img == null || img.Status != SlideImageStatuses.Ready) throw new ConflictException($"Зображення скельця {s.Code} не готове до перегляду");
        var a = new LabPathSlideAnnotation { SlideId = s.Id, OrderId = s.OrderId, ImageId = img.Id, AuthorId = _current.EmployeeId, AuthorName = _current.FullName ?? _current.EmployeeId };
        Fill(a, req, img, creating: true);
        _db.PathSlideAnnotations.Add(a);
        _audit.Log("PATH_WSI_ANNOTATION_ADD", "lab_path_slide_annotation", a.Id, null, new { s.Code, a.Kind, a.Label });
        await _db.SaveChangesAsync();
        return View(a);
    }

    private async Task<(LabPathSlideAnnotation A, LabPathSlideImage? Img)> OwnAnnotationAsync(string id)
    {
        var a = await _db.PathSlideAnnotations.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Анотація", id);
        if (!string.Equals(a.AuthorId, _current.EmployeeId, StringComparison.OrdinalIgnoreCase)) throw new ConflictException("Анотацію може змінити лише її автор");
        var img = a.ImageId == null ? null : await _db.PathSlideImages.FirstOrDefaultAsync(i => i.Id == a.ImageId);
        return (a, img);
    }

    public async Task<object> UpdateAnnotationAsync(string id, SlideAnnotationRequest req)
    {
        var (a, img) = await OwnAnnotationAsync(id);
        var before = new { a.Kind, a.Points, a.Label, a.Color };
        Fill(a, req, img, creating: false);
        _audit.Log("PATH_WSI_ANNOTATION_EDIT", "lab_path_slide_annotation", a.Id, before, new { a.Kind, a.Points, a.Label, a.Color });
        await _db.SaveChangesAsync();
        return View(a);
    }

    public async Task<object> DeleteAnnotationAsync(string id)
    {
        var (a, _) = await OwnAnnotationAsync(id);
        a.RecordState = RecordStates.Deleted;
        _audit.Log("PATH_WSI_ANNOTATION_DELETE", "lab_path_slide_annotation", a.Id, new { a.Kind, a.Label }, null);
        await _db.SaveChangesAsync();
        return new { id = a.Id, removed = true };
    }

    private static void Fill(LabPathSlideAnnotation a, SlideAnnotationRequest req, LabPathSlideImage? img, bool creating)
    {
        var kind = (req.Kind ?? (creating ? "" : a.Kind)).Trim().ToUpperInvariant();
        if (!SlideAnnotationKinds.All.Contains(kind)) throw ValidationException.Field("kind", "Тип анотації: POINT, RECT, POLYGON, RULER або TEXT");
        var points = req.Points ?? (creating ? null : Points(a.Points)) ?? new List<double[]>();
        var need = kind switch { SlideAnnotationKinds.Point or SlideAnnotationKinds.Text => (1, 1), SlideAnnotationKinds.Rect or SlideAnnotationKinds.Ruler => (2, 2), _ => (3, MaxPoints) };
        if (points.Count < need.Item1 || points.Count > need.Item2)
            throw ValidationException.Field("points", need.Item1 == need.Item2 ? $"Для цього типу анотації потрібно точок: {need.Item1}" : $"Полігон: від 3 до {MaxPoints} точок");
        var w = img?.Width ?? int.MaxValue; var h = img?.Height ?? int.MaxValue;
        foreach (var p in points)
            if (p == null || p.Length != 2 || !double.IsFinite(p[0]) || !double.IsFinite(p[1]) || p[0] < -1 || p[1] < -1 || p[0] > w + 1d || p[1] > h + 1d)
                throw ValidationException.Field("points", "Точки анотації мають бути в межах зображення");
        var label = req.Label != null ? req.Label.Trim() : creating ? null : a.Label;
        if (kind == SlideAnnotationKinds.Text && string.IsNullOrWhiteSpace(label)) throw ValidationException.Field("label", "Введіть текст позначки");
        if (label is { Length: > 512 }) throw ValidationException.Field("label", "Текст позначки: до 512 символів");
        var color = req.Color != null ? req.Color.Trim() : creating ? null : a.Color;
        if (!string.IsNullOrEmpty(color) && !ColorRx.IsMatch(color)) throw ValidationException.Field("color", "Колір у форматі #RRGGBB");
        a.Kind = kind;
        a.Points = JsonSerializer.Serialize(points.Select(p => new[] { Math.Round(p[0], 2), Math.Round(p[1], 2) }), Json);
        a.Label = string.IsNullOrWhiteSpace(label) ? null : label;
        a.Color = string.IsNullOrEmpty(color) ? null : color.ToLowerInvariant();
        Measure(a, points, img);
    }

    /// <summary>Довжина й площа в мікрометрах за калібруванням зображення (мкм/піксель).</summary>
    internal static void Measure(LabPathSlideAnnotation a, List<double[]> pts, LabPathSlideImage? img)
    {
        a.LengthUm = null; a.AreaUm2 = null;
        if (img?.MppX is not double mx) return;
        var my = img.MppY ?? mx;
        double Dist(double[] p, double[] q) => Math.Sqrt(Math.Pow((q[0] - p[0]) * mx, 2) + Math.Pow((q[1] - p[1]) * my, 2));
        switch (a.Kind)
        {
            case SlideAnnotationKinds.Ruler:
                a.LengthUm = Math.Round(Dist(pts[0], pts[1]), 2);
                break;
            case SlideAnnotationKinds.Rect:
                var dx = Math.Abs(pts[1][0] - pts[0][0]) * mx; var dy = Math.Abs(pts[1][1] - pts[0][1]) * my;
                a.LengthUm = Math.Round(2 * (dx + dy), 2); a.AreaUm2 = Math.Round(dx * dy, 2);
                break;
            case SlideAnnotationKinds.Polygon:
                double per = 0, area = 0;
                for (var i = 0; i < pts.Count; i++)
                {
                    var p = pts[i]; var q = pts[(i + 1) % pts.Count];
                    per += Dist(p, q);
                    area += p[0] * mx * q[1] * my - q[0] * mx * p[1] * my;
                }
                a.LengthUm = Math.Round(per, 2); a.AreaUm2 = Math.Round(Math.Abs(area) / 2, 2);
                break;
        }
    }

    // ------------------------------------------------------------------ знімки поля зору
    public async Task<object> AddSnapshotAsync(string slideId, Stream content, string? contentType)
    {
        var s = await SlideAsync(slideId);
        var type = (contentType ?? "").Trim().ToLowerInvariant();
        if (type is not ("image/png" or "image/jpeg")) throw ValidationException.Field("file", "Знімок: PNG або JPEG");
        using var ms = new MemoryStream();
        await content.CopyToAsync(ms);
        if (ms.Length == 0) throw ValidationException.Field("file", "Файл порожній");
        if (ms.Length > MaxSnapshotBytes) throw ValidationException.Field("file", $"Знімок більший за {MaxSnapshotBytes / 1_000_000} МБ");
        var bytes = ms.ToArray();
        var a = new LabOrderAttachment
        {
            OrderId = s.OrderId, Kind = SnapshotKind, FileName = $"{s.Code}-{DateTime.Now:yyyyMMdd-HHmmss}.{(type == "image/png" ? "png" : "jpg")}", ContentType = type,
            SizeBytes = bytes.Length, Sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), Content = bytes, VisibleToPatient = false, SlideId = s.Id
        };
        _db.Attachments.Add(a);
        _audit.Log("PATH_WSI_SNAPSHOT", "lab_order_attachment", a.Id, null, new { s.Code, a.FileName, a.SizeBytes });
        await _db.SaveChangesAsync();
        return SnapshotView(a, s.Code);
    }

    private static object SnapshotView(LabOrderAttachment a, string slideCode) => new { a.Id, slideId = a.SlideId, slideCode, a.FileName, a.ContentType, a.SizeBytes, a.CreatedOn, createdBy = a.CreatedBy };

    /// <summary>Знімки скельця (slideId) або всієї справи (caseId).</summary>
    public async Task<List<object>> SnapshotsAsync(string? slideId, string? caseId)
    {
        LabPathSlide? s = slideId == null ? null : await SlideAsync(slideId);
        var orderId = s?.OrderId ?? caseId ?? throw ValidationException.Field("slideId", "Вкажіть скельце або справу");
        var codes = await _db.PathSlides.AsNoTracking().Where(x => x.OrderId == orderId).ToDictionaryAsync(x => x.Id, x => x.Code);
        var q = _db.Attachments.AsNoTracking().Where(a => a.OrderId == orderId && a.Kind == SnapshotKind && a.RecordState != RecordStates.Deleted);
        if (s != null) q = q.Where(a => a.SlideId == s.Id);
        var list = await q.OrderBy(a => a.CreatedOn).Select(a => new LabOrderAttachment { Id = a.Id, OrderId = a.OrderId, SlideId = a.SlideId, FileName = a.FileName, ContentType = a.ContentType, SizeBytes = a.SizeBytes, CreatedOn = a.CreatedOn, CreatedBy = a.CreatedBy }).ToListAsync();
        return list.Select(a => SnapshotView(a, a.SlideId != null && codes.TryGetValue(a.SlideId, out var c) ? c : "")).ToList();
    }

    public async Task<LabOrderAttachment> SnapshotAsync(string id) =>
        await _db.Attachments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id && a.Kind == SnapshotKind && a.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Знімок", id);

    public async Task<object> DeleteSnapshotAsync(string id)
    {
        var a = await _db.Attachments.FirstOrDefaultAsync(x => x.Id == id && x.Kind == SnapshotKind && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Знімок", id);
        a.RecordState = RecordStates.Deleted;
        _audit.Log("PATH_WSI_SNAPSHOT_DELETE", "lab_order_attachment", a.Id, new { a.FileName }, null);
        await _db.SaveChangesAsync();
        return new { id = a.Id, removed = true };
    }

    private static string? Trim(string? s, int max) => s == null ? null : s.Length > max ? s[..max] : s;
}

/// <summary>Потік-обгортка, що перериває копіювання, коли прочитано більше дозволеного.</summary>
internal sealed class FileTooLargeException : IOException { }

internal sealed class LimitedStream : Stream
{
    private readonly Stream _inner; private readonly long _max; private long _read;
    public LimitedStream(Stream inner, long max) { _inner = inner; _max = max; }
    public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => _read; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => Count(_inner.Read(buffer, offset, count));
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => Count(await _inner.ReadAsync(buffer, ct));
    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => Count(await _inner.ReadAsync(buffer.AsMemory(offset, count), ct));
    private int Count(int n) { _read += n; if (_read > _max) throw new FileTooLargeException(); return n; }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
