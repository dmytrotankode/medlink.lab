using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using NetVips;
using VipsImage = NetVips.Image;

namespace MedLink.LIS.Api.Services.Wsi;

/// <summary>Метадані зображення, прочитані з файлу перед побудовою піраміди.</summary>
public sealed record SlideImageInfo(int Width, int Height, double? MppX, double? MppY, int? ObjectivePower);

/// <summary>Результат побудови піраміди тайлів.</summary>
public sealed record SlidePyramidResult(bool Ok, SlideImageInfo? Info, int Levels, string? Error, bool Unsupported);

/// <summary>Файлове сховище цифрових скелець: оригінал і піраміда тайлів у форматі DZI для deep-zoom переглядача.
/// Каталог одного зображення: {root}/{imageId}/source.*, slide.dzi, slide_files/{level}/{col}_{row}.jpg.
/// Побудова виконується графічним рушієм у фоновому потоці; повторний запит на те саме зображення приєднується до наявної задачі.</summary>
public sealed class SlidePyramidStore
{
    public const int TileSize = 254;
    public const int Overlap = 1;
    public const string TileFormat = "jpg";
    private const string PyramidName = "slide";

    private readonly ILogger<SlidePyramidStore> _log;
    private readonly ConcurrentDictionary<string, Task<SlidePyramidResult>> _running = new();
    private readonly SemaphoreSlim _gate;
    private static readonly Lazy<string?> VipsInit = new(InitVips);

    public SlidePyramidStore(IConfiguration config, IWebHostEnvironment env, ILogger<SlidePyramidStore> log)
    {
        _log = log;
        var dir = config["Lab:Wsi:StorageDir"];
        Root = string.IsNullOrWhiteSpace(dir) ? Path.Combine(env.ContentRootPath, "App_Data", "wsi") : Path.IsPathRooted(dir) ? dir : Path.Combine(env.ContentRootPath, dir);
        MaxUploadBytes = (config.GetValue<long?>("Lab:Wsi:MaxUploadMb") ?? 4096) * 1024L * 1024L;
        WaitForBuild = TimeSpan.FromSeconds(config.GetValue<int?>("Lab:Wsi:WaitSeconds") ?? 60);
        _gate = new SemaphoreSlim(Math.Max(1, config.GetValue<int?>("Lab:Wsi:Parallel") ?? 2));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }
    public long MaxUploadBytes { get; }
    /// <summary>Скільки чекати на побудову піраміди в запиті завантаження; довші побудови завершуються у фоні.</summary>
    public TimeSpan WaitForBuild { get; }

    private static string? InitVips()
    {
        try
        {
            if (!NetVips.NetVips.Init()) return "Модуль обробки зображень не ініціалізовано";
            NetVips.NetVips.BlockUntrusted = true;
            Cache.MaxFiles = 0;
            return null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or TypeInitializationException or EntryPointNotFoundException or BadImageFormatException)
        {
            return "Модуль обробки зображень недоступний на сервері";
        }
    }

    /// <summary>Чи доступна обробка зображень на цьому сервері (null — так, інакше причина).</summary>
    public static string? EngineError => VipsInit.Value;

    public string Dir(string imageId)
    {
        if (!Guid.TryParse(imageId, out var g)) throw new ArgumentException("Некоректний ідентифікатор зображення", nameof(imageId));
        return Path.Combine(Root, g.ToString("D"));
    }

    public string DziPath(string imageId) => Path.Combine(Dir(imageId), PyramidName + ".dzi");
    private string ErrorPath(string imageId) => Path.Combine(Dir(imageId), "error.txt");

    public string? SourcePath(string imageId)
    {
        var dir = Dir(imageId);
        return Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "source.*").FirstOrDefault() : null;
    }

    public string TilePath(string imageId, int level, int col, int row) =>
        Path.Combine(Dir(imageId), PyramidName + "_files", level.ToString(CultureInfo.InvariantCulture), $"{col}_{row}.{TileFormat}");

    public bool IsReady(string imageId) => File.Exists(DziPath(imageId));
    public bool IsBuilding(string imageId) => _running.TryGetValue(imageId, out var t) && !t.IsCompleted;
    public string? LastError(string imageId) => File.Exists(ErrorPath(imageId)) ? File.ReadAllText(ErrorPath(imageId)) : null;

    /// <summary>Зберігає оригінал у сховищі (каталог зображення створюється заново).</summary>
    public async Task<string> SaveSourceAsync(string imageId, Stream content, string extension, CancellationToken ct = default)
    {
        var dir = Dir(imageId);
        Directory.CreateDirectory(dir);
        var ext = Regex.IsMatch(extension, "^[a-z0-9]{1,8}$") ? extension : "bin";
        var path = Path.Combine(dir, "source." + ext);
        await using var f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
        await content.CopyToAsync(f, ct);
        return path;
    }

    /// <summary>Видаляє оригінал і піраміду зображення.</summary>
    public void Delete(string imageId)
    {
        var dir = Dir(imageId);
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        catch (Exception ex) { _log.LogWarning(ex, "Не вдалося видалити каталог цифрового скельця {Dir}", dir); }
    }

    /// <summary>Будує піраміду (або приєднується до побудови, що вже йде).</summary>
    public Task<SlidePyramidResult> BuildAsync(string imageId)
    {
        var sourcePath = SourcePath(imageId) ?? throw new FileNotFoundException("Оригінал зображення відсутній у сховищі");
        return _running.GetOrAdd(imageId, id => Task.Run(async () =>
        {
            await _gate.WaitAsync();
            try { return Build(id, sourcePath); }
            finally { _gate.Release(); _running.TryRemove(id, out _); }
        }));
    }

    /// <summary>Тільки читає розміри й метадані (швидко, без декодування пікселів).</summary>
    public static SlideImageInfo? Probe(string path, out string? error)
    {
        error = EngineError;
        if (error != null) return null;
        try
        {
            using var img = VipsImage.NewFromFile(path, access: Enums.Access.Sequential);
            return Info(img);
        }
        catch (VipsException ex) { error = Short(ex.Message); return null; }
    }

    private SlidePyramidResult Build(string imageId, string sourcePath)
    {
        var engine = EngineError;
        if (engine != null) return new SlidePyramidResult(false, null, 0, engine, false);
        var dir = Dir(imageId);
        var work = Path.Combine(dir, "build-" + Guid.NewGuid().ToString("N")[..8]);
        File.Delete(ErrorPath(imageId));
        try
        {
            Directory.CreateDirectory(work);
            SlideImageInfo info;
            using (var raw = VipsImage.NewFromFile(sourcePath, access: Enums.Access.Sequential, failOn: Enums.FailOn.Error))
            {
                info = Info(raw);
                VipsImage img = raw;
                var owned = new List<VipsImage>();
                try
                {
                    // орієнтація EXIF, прозорість і 16-бітні канали: тайли — 8-бітний sRGB JPEG
                    if (img.GetTypeOf("orientation") != IntPtr.Zero) { img = img.Autorot(); owned.Add(img); }
                    if (img.HasAlpha()) { img = img.Flatten(new double[] { 255, 255, 255 }); owned.Add(img); }
                    var plain = img.Format == Enums.BandFormat.Uchar && img.Bands is 1 or 3;
                    if (!plain && img.Interpretation is Enums.Interpretation.Cmyk or Enums.Interpretation.Rgb16 or Enums.Interpretation.Grey16 or Enums.Interpretation.Lab or Enums.Interpretation.Scrgb)
                    { img = img.Colourspace(Enums.Interpretation.Srgb); owned.Add(img); }
                    if (img.Format != Enums.BandFormat.Uchar) { img = img.Cast(Enums.BandFormat.Uchar); owned.Add(img); }
                    info = info with { Width = img.Width, Height = img.Height };
                    img.Dzsave(Path.Combine(work, PyramidName), layout: Enums.ForeignDzLayout.Dz, suffix: "." + TileFormat, overlap: Overlap, tileSize: TileSize,
                        depth: Enums.ForeignDzDepth.Onepixel, q: 85, keep: Enums.ForeignKeep.None);
                }
                finally { foreach (var o in owned) o.Dispose(); }
            }
            // атомарна заміна: переглядач бачить або стару, або повну нову піраміду
            var files = Path.Combine(dir, PyramidName + "_files");
            if (Directory.Exists(files)) Directory.Delete(files, true);
            if (File.Exists(DziPath(imageId))) File.Delete(DziPath(imageId));
            Directory.Move(Path.Combine(work, PyramidName + "_files"), files);
            File.Move(Path.Combine(work, PyramidName + ".dzi"), DziPath(imageId));
            var levels = (int)Math.Ceiling(Math.Log2(Math.Max(info.Width, info.Height))) + 1;
            return new SlidePyramidResult(true, info, levels, null, false);
        }
        catch (VipsException ex)
        {
            var msg = Short(ex.Message);
            _log.LogWarning("Піраміду цифрового скельця {Id} не побудовано: {Error}", imageId, msg);
            TryWrite(ErrorPath(imageId), msg);
            return new SlidePyramidResult(false, null, 0, msg, true);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Помилка побудови піраміди цифрового скельця {Id}", imageId);
            TryWrite(ErrorPath(imageId), ex.Message);
            return new SlidePyramidResult(false, null, 0, ex.Message, false);
        }
        finally
        {
            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { /* тимчасовий каталог приберемо наступного разу */ }
        }
    }

    private static void TryWrite(string path, string text) { try { File.WriteAllText(path, text); } catch { } }

    private static string Short(string message)
    {
        var line = message.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? message;
        return line.Length > 400 ? line[..400] : line;
    }

    /// <summary>Мкм/піксель: з опису сканера (Aperio «MPP = …», «AppMag = …») або з роздільності файлу, якщо вона мікроскопічна.</summary>
    private static SlideImageInfo Info(VipsImage img)
    {
        double? mppX = null, mppY = null;
        int? power = null;
        if (img.GetTypeOf("image-description") != IntPtr.Zero && img.Get("image-description") is string desc)
        {
            var m = Regex.Match(desc, @"\bMPP\s*=\s*([0-9]*\.?[0-9]+)", RegexOptions.IgnoreCase);
            if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0) mppX = mppY = v;
            var p = Regex.Match(desc, @"\bAppMag\s*=\s*([0-9]+)", RegexOptions.IgnoreCase);
            if (p.Success && int.TryParse(p.Groups[1].Value, out var pw)) power = pw;
        }
        // роздільність рушія — пікселів на мм; ≥ 100 пікс/мм (≤ 10 мкм/пікс) означає мікроскопічне калібрування, а не DPI фотографії
        if (mppX == null && img.Xres >= 100 && img.Yres >= 100) { mppX = Math.Round(1000.0 / img.Xres, 5); mppY = Math.Round(1000.0 / img.Yres, 5); }
        return new SlideImageInfo(img.Width, img.Height, mppX, mppY, power);
    }
}
