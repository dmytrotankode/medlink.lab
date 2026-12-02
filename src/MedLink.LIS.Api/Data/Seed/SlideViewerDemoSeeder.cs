using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Wsi;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

/// <summary>Демо-дані переглядача скелець: гістологічні мікрофотографії вільної ліцензії (DemoAssets/wsi, див. ATTRIBUTION.md)
/// прикріплюються до скелець демо-справ, будується піраміда тайлів, додаються анотації патологоанатома.
/// Ідемпотентно: повторний запуск нічого не змінює; працює і на базі, де справи патоморфології вже засіяні раніше.</summary>
public sealed class SlideViewerDemoSeeder
{
    private sealed record DemoSlide(string CaseNo, int SlideIndex, string File, int Magnification, double Mpp);

    /// <summary>Калібрування демо-знімків задане за збільшенням об'єктива (типово 0,5 мкм/піксель для 20×).</summary>
    private static readonly DemoSlide[] Slides =
    {
        new("ПГД-26-0418", 0, "breast-ductal-hyperplasia.jpg", 20, 0.5),
        new("ПГД-26-0418", 1, "breast-phyllodes-tumor.jpg", 10, 1.0),
        new("ПГД-26-0405", 0, "colon-ulcerative-colitis.jpg", 10, 1.0),
        new("ПГД-26-0398", 0, "cervix-cervicitis.jpg", 20, 0.5)
    };

    private readonly LisDbContext _db;
    private readonly SlideViewerService _viewer;
    private readonly ICurrentEmployee _current;
    private readonly IConfiguration _config;

    public SlideViewerDemoSeeder(LisDbContext db, SlideViewerService viewer, ICurrentEmployee current, IConfiguration config)
    {
        _db = db; _viewer = viewer; _current = current; _config = config;
    }

    public static string AssetsDir => Path.Combine(AppContext.BaseDirectory, "DemoAssets", "wsi");

    public async Task SeedAsync()
    {
        if (!(_config.GetValue<bool?>("Lab:Wsi:SeedDemo") ?? true) || !Directory.Exists(AssetsDir)) return;
        var names = Slides.Select(s => s.File).ToArray();
        if (await _db.Attachments.AnyAsync(a => a.Kind == "WSI_IMAGE" && names.Contains(a.FileName))) return;
        var pathologist = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == DemoDataSeeder.Pathologist);
        if (pathologist == null) return;
        _current.Set(pathologist, pathologist.Id, "seed");
        _db.CurrentUserId = pathologist.Id;

        foreach (var d in Slides)
        {
            var order = await _db.Orders.FirstOrDefaultAsync(o => o.CaseNo == d.CaseNo && o.LabDepartment == LabDepartments.Pathology);
            if (order == null) continue;
            await AttachAsync(order, d, pathologist);
        }
    }

    /// <summary>Знімок для справи іншої демо-організації (ХОКЛ): той самий файл з DemoAssets/wsi, калібрування й анотації.</summary>
    public async Task<bool> AttachDemoImageAsync(LabOrder order, int slideIndex, string file, OrgEmployee pathologist)
    {
        if (!(_config.GetValue<bool?>("Lab:Wsi:SeedDemo") ?? true) || !Directory.Exists(AssetsDir)) return false;
        var template = Slides.FirstOrDefault(s => s.File == file) ?? new DemoSlide("", slideIndex, file, 20, 0.5);
        _current.Set(pathologist, pathologist.Id, "seed");
        _db.CurrentUserId = pathologist.Id;
        return await AttachAsync(order, template with { SlideIndex = slideIndex }, pathologist);
    }

    private async Task<bool> AttachAsync(LabOrder order, DemoSlide d, OrgEmployee pathologist)
    {
        var path = Path.Combine(AssetsDir, d.File);
        if (!File.Exists(path)) return false;
        var slide = (await _db.PathSlides.Where(s => s.OrderId == order.Id && s.Status != "DISPOSED").ToListAsync())
            .OrderBy(s => s.Code, StringComparer.Ordinal).ElementAtOrDefault(d.SlideIndex);
        if (slide == null || slide.WsiImageId != null) return false;

        await using var f = File.OpenRead(path);
        var (a, img) = await _viewer.StoreUploadAsync(slide, order, f, d.File, "image/jpeg");
        img.MppX = img.MppY = d.Mpp;
        _db.Attachments.Add(a);
        _db.PathSlideImages.Add(img);
        slide.WsiImageId = a.Id;
        slide.WsiMagnification = d.Magnification;
        slide.WsiAttachedAt = DateTime.UtcNow; slide.WsiAttachedById = pathologist.Id;
        _db.PathStageLog.Add(new LabPathStageLog { OrderId = order.Id, BlockId = slide.BlockId, SlideId = slide.Id, Stage = "WSI", PerformedBy = pathologist.Id, PerformedByName = pathologist.Caption, Comment = $"Завантажено зображення скельця: {d.File}" });
        if (img.Status == SlideImageStatuses.Ready && img.Width is int w && img.Height is int h)
            foreach (var ann in DemoAnnotations(d, w, h))
            {
                var x = new LabPathSlideAnnotation { SlideId = slide.Id, OrderId = order.Id, ImageId = img.Id, Kind = ann.Kind, Points = System.Text.Json.JsonSerializer.Serialize(ann.Points), Label = ann.Label, Color = ann.Color, AuthorId = pathologist.Id, AuthorName = pathologist.Caption };
                SlideViewerService.Measure(x, ann.Points, img);
                _db.PathSlideAnnotations.Add(x);
            }
        await _db.SaveChangesAsync();
        return true;
    }

    private sealed record Ann(string Kind, List<double[]> Points, string? Label, string Color);

    private static IEnumerable<Ann> DemoAnnotations(DemoSlide d, int w, int h)
    {
        List<double[]> P(params (double X, double Y)[] p) => p.Select(q => new[] { Math.Round(q.X * w), Math.Round(q.Y * h) }).ToList();
        switch (d.File)
        {
            case "breast-ductal-hyperplasia.jpg":
                yield return new Ann(SlideAnnotationKinds.Polygon, P((0.18, 0.22), (0.38, 0.18), (0.44, 0.36), (0.30, 0.46), (0.16, 0.38)), "Протока з проліферацією епітелію", "#e53935");
                yield return new Ann(SlideAnnotationKinds.Ruler, P((0.18, 0.52), (0.42, 0.52)), "Діаметр протоки", "#1e88e5");
                yield return new Ann(SlideAnnotationKinds.Text, P((0.62, 0.30)), "Щілиноподібні просвіти", "#43a047");
                break;
            case "colon-ulcerative-colitis.jpg":
                yield return new Ann(SlideAnnotationKinds.Rect, P((0.10, 0.10), (0.45, 0.40)), "Виразка з грануляційною тканиною", "#e53935");
                yield return new Ann(SlideAnnotationKinds.Point, P((0.70, 0.60)), "Крипт-абсцес", "#fb8c00");
                break;
            case "cervix-cervicitis.jpg":
                yield return new Ann(SlideAnnotationKinds.Point, P((0.78, 0.48)), "Нейтрофільна інфільтрація", "#fb8c00");
                break;
        }
    }
}
