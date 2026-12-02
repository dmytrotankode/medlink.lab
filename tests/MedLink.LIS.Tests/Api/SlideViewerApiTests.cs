// Переглядач скелець (патоморфологія): піраміда тайлів DZI з завантаженого зображення, тайли, метадані (мкм/піксель, збільшення),
// анотації лікаря з вимірюванням у мкм, знімки поля зору для висновку, права, відновлення піраміди, демо-скельця.
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services.Wsi;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VipsImage = NetVips.Image;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class SlideViewerApiTests
{
    private const string B = "/api/v1/lab/pathology";
    private readonly LisApiFactory _f;
    public SlideViewerApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Pathologist => _f.As(DemoDataSeeder.Pathologist);
    private HttpClient Histotech => _f.As(DemoDataSeeder.Histotechnician);
    private HttpClient Courier => _f.As(DemoDataSeeder.Courier);

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private async Task<T> Db<T>(Func<LisDbContext, Task<T>> f)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(_f.TenantId, () => f(db));
    }

    private async Task<string> NewSlide()
    {
        var patient = S((await Json(await Admin.PostAsJsonAsync("/api/v1/lab/patients", new { lastName = "Скельце", firstName = "Ірина " + Guid.NewGuid().ToString("N")[..6], birthDate = "1968-03-02", gender = "F" })))["id"]);
        var id = S((await Json(await Pathologist.PostAsJsonAsync($"{B}/referrals", new
        {
            patientId = patient, kind = PathKinds.Biopsy, clinicalDiagnosis = "C50.4 Злоякісне новоутворення молочної залози",
            objects = new[] { new { mark = "1", description = "Тканина молочної залози", fixative = "10% нейтральний формалін", fixationStartAt = DateTime.UtcNow.AddHours(-12), labeled = true } }
        })))["id"]);
        var incoming = (await Json(await Histotech.GetAsync($"{B}/incoming"))).AsArray().Single(x => S(x!["id"]) == id)!;
        var c = await Json(await Histotech.PostAsJsonAsync($"{B}/incoming/{id}/accept", new { scannedBarcodes = incoming["objects"]!.AsArray().Select(o => S(o!["barcode"])).ToList() }));
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new
        {
            finish = true, macro = "Вузол 2 см", pathologistId = DemoDataSeeder.Pathologist, assistantId = DemoDataSeeder.Histotechnician,
            objects = new[] { new { objectId = S(c["objects"]!.AsArray()[0]!["id"]), blocks = new[] { new { pieces = 1 } } } }
        }));
        foreach (var stage in new[] { "PROC", "EMB", "SECT", "STAIN" })
            await Json(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage }));
        var cs = await Json(await Pathologist.GetAsync($"{B}/cases/{id}"));
        return S(cs["objects"]![0]!["blocks"]![0]!["slides"]![0]!["id"]);
    }

    private static MultipartFormDataContent Form(byte[] bytes, string type, string name)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(type);
        return new MultipartFormDataContent { { file, "file", name } };
    }

    /// <summary>Синтетичне «скельце»: кольоровий градієнт заданого розміру.</summary>
    private static VipsImage Synthetic(int w, int h)
    {
        using var xyz = VipsImage.Xyz(w, h);
        using var x = xyz[0];
        using var y = xyz[1];
        using var r = x * (255.0 / w);
        using var g = y * (255.0 / h);
        using var b = (x + y) * (127.0 / (w + h)) + 100;
        using var rgb = r.Bandjoin(g, b);
        return rgb.Cast(NetVips.Enums.BandFormat.Uchar).Copy(interpretation: NetVips.Enums.Interpretation.Srgb);
    }

    private static byte[] Jpeg(int w, int h) { using var img = Synthetic(w, h); return img.JpegsaveBuffer(q: 90); }

    private async Task<JsonNode> Upload(string slideId, byte[] bytes, string type, string name)
    {
        var r = await Histotech.PostAsync($"{B}/slides/{slideId}/wsi/image", Form(bytes, type, name));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return await Json(r);
    }

    /// <summary>Дескриптор після завершення фонової побудови піраміди (перебудова після втрати тайлів чекає недовго).</summary>
    private async Task<JsonNode> ReadyDzi(string slideId)
    {
        for (var i = 0; ; i++)
        {
            var d = await Json(await Pathologist.GetAsync($"{B}/slides/{slideId}/dzi"));
            if (S(d["image"]!["status"]) != SlideImageStatuses.Processing || i >= 600) return d;
            await Task.Delay(1000);
        }
    }

    [Fact]
    public async Task Uploaded_image_gets_a_dzi_pyramid_and_tiles_are_served_with_pathology_rights()
    {
        var sid = await NewSlide();
        var up = await Upload(sid, Jpeg(1000, 700), "image/jpeg", "scan-1000.jpg");
        Assert.Equal(SlideImageStatuses.Ready, S(up["viewer"]!["status"]));
        Assert.Equal(1000, up["viewer"]!["width"]!.GetValue<int>());

        var d = await Json(await Pathologist.GetAsync($"{B}/slides/{sid}/dzi"));
        var img = d["image"]!;
        Assert.Equal("READY", S(img["status"]));
        Assert.Equal(700, img["height"]!.GetValue<int>());
        Assert.Equal(254, img["tileSize"]!.GetValue<int>());
        Assert.Equal(1, img["overlap"]!.GetValue<int>());
        Assert.Equal(11, img["levels"]!.GetValue<int>()); // ceil(log2(1000)) + 1
        Assert.Equal("Гематоксилін-еозин (Г-Е)", S(d["stainMethod"]));
        Assert.Equal("A1", S(d["blockCode"]));

        var xml = await (await Pathologist.GetAsync($"{B}/slides/{sid}/dzi?format=xml")).Content.ReadAsStringAsync();
        Assert.Contains("TileSize=\"254\"", xml);
        Assert.Contains("Width=\"1000\"", xml);
        Assert.Contains("Format=\"jpg\"", xml);

        // найдетальніший рівень 10: 4×3 тайли по 254 px; рівень 0 — 1×1 піксель
        foreach (var url in new[] { "10/0_0.jpg", "10/3_2.jpg", "0/0_0.jpg", "5/0_0.jpg" })
        {
            var t = await Pathologist.GetAsync($"{B}/slides/{sid}/tiles/{url}");
            Assert.Equal(HttpStatusCode.OK, t.StatusCode);
            Assert.Equal("image/jpeg", t.Content.Headers.ContentType!.MediaType);
            var bytes = await t.Content.ReadAsByteArrayAsync();
            Assert.Equal(new byte[] { 0xFF, 0xD8 }, bytes[..2]);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await Pathologist.GetAsync($"{B}/slides/{sid}/tiles/10/4_0.jpg")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Pathologist.GetAsync($"{B}/slides/{sid}/tiles/11/0_0.jpg")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Pathologist.GetAsync($"{B}/slides/{sid}/tiles/10/slide.dzi")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Pathologist.GetAsync($"{B}/slides/{sid}/tiles/10/..%2F..%2Fsource.jpg")).StatusCode);

        // без права перегляду патоморфології
        Assert.Equal(HttpStatusCode.Forbidden, (await Courier.GetAsync($"{B}/slides/{sid}/dzi")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Courier.GetAsync($"{B}/slides/{sid}/tiles/10/0_0.jpg")).StatusCode);

        // заміна файлу: нова піраміда, тайли попередньої більше не віддаються
        var oldImage = S(img["id"]);
        var again = await Upload(sid, Jpeg(300, 200), "image/jpeg", "scan-300.jpg");
        Assert.NotEqual(oldImage, S(again["viewer"]!["id"]));
        Assert.Equal(300, (await Json(await Pathologist.GetAsync($"{B}/slides/{sid}/dzi")))["image"]!["width"]!.GetValue<int>());
        Assert.Equal(HttpStatusCode.NotFound, (await Pathologist.GetAsync($"{B}/slides/{sid}/tiles/10/3_2.jpg")).StatusCode);
        var store = _f.Services.GetRequiredService<SlidePyramidStore>();
        Assert.False(Directory.Exists(store.Dir(oldImage)));

        // видалення файлу: дескриптор без зображення
        await Json(await Histotech.DeleteAsync($"{B}/slides/{sid}/wsi/image"));
        Assert.Null((await Json(await Pathologist.GetAsync($"{B}/slides/{sid}/dzi")))["image"]);
        Assert.Equal(HttpStatusCode.NotFound, (await Pathologist.GetAsync($"{B}/slides/{sid}/tiles/0/0_0.jpg")).StatusCode);
    }

    [Fact]
    public async Task Pyramidal_tiff_and_scanner_description_give_microns_per_pixel_and_magnification()
    {
        var sid = await NewSlide();
        byte[] tiff;
        using (var img = Synthetic(900, 600))
        using (var tagged = img.Mutate(m => m.Set(NetVips.GValue.GStrType, "image-description", "Aperio Image Library v12.0.15 |AppMag = 40|MPP = 0.2520")))
            tiff = tagged.TiffsaveBuffer(tile: true, pyramid: true, compression: NetVips.Enums.ForeignTiffCompression.Jpeg);
        var up = await Upload(sid, tiff, "application/octet-stream", "case-12.svs");
        Assert.Equal("READY", S(up["viewer"]!["status"]));
        Assert.Equal(900, up["viewer"]!["width"]!.GetValue<int>());
        var d = await Json(await Pathologist.GetAsync($"{B}/slides/{sid}/dzi"));
        Assert.Equal(0.252, d["image"]!["mppX"]!.GetValue<double>(), 4);
        Assert.Equal(40, d["magnification"]!.GetValue<int>());
        Assert.Equal("SVS", S(up["format"]));

        // TIFF із мікроскопічною роздільністю: 2000 пікс/мм = 0,5 мкм/піксель
        var sid2 = await NewSlide();
        byte[] tiff2;
        using (var img = Synthetic(500, 400)) tiff2 = img.TiffsaveBuffer(xres: 2000, yres: 2000);
        await Upload(sid2, tiff2, "image/tiff", "scan.tif");
        Assert.Equal(0.5, (await Json(await Pathologist.GetAsync($"{B}/slides/{sid2}/dzi")))["image"]!["mppX"]!.GetValue<double>(), 4);
    }

    [Fact]
    public async Task Unreadable_file_is_kept_as_original_without_pyramid()
    {
        var sid = await NewSlide();
        var fake = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, 0x4A, 0x46, 0x49, 0x46, 0, 1, 1, 0, 0, 1, 0, 1, 0, 0, 0xFF, 0xD9 };
        var up = await Upload(sid, fake, "image/jpeg", "broken.jpg");
        Assert.Equal(SlideImageStatuses.Unsupported, S(up["viewer"]!["status"]));
        var d = await Json(await Pathologist.GetAsync($"{B}/slides/{sid}/dzi"));
        Assert.Equal("UNSUPPORTED", S(d["image"]!["status"]));
        Assert.Equal(HttpStatusCode.NotFound, (await Pathologist.GetAsync($"{B}/slides/{sid}/tiles/0/0_0.jpg")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Pathologist.GetAsync($"{B}/slides/{sid}/dzi?format=xml")).StatusCode);
        Assert.Equal(fake, await (await Pathologist.GetAsync($"{B}/slides/{sid}/wsi/image")).Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Lost_tiles_are_rebuilt_from_the_original_and_old_uploads_get_a_pyramid()
    {
        var sid = await NewSlide();
        var up = await Upload(sid, Jpeg(600, 400), "image/jpeg", "scan.jpg");
        var store = _f.Services.GetRequiredService<SlidePyramidStore>();
        var imageId = S(up["viewer"]!["id"]);
        Directory.Delete(store.Dir(imageId), true);
        Assert.Equal(HttpStatusCode.NotFound, (await Pathologist.GetAsync($"{B}/slides/{sid}/tiles/10/0_0.jpg")).StatusCode);
        var d = await ReadyDzi(sid);
        Assert.Equal("READY", S(d["image"]!["status"]));
        Assert.Equal(HttpStatusCode.OK, (await Pathologist.GetAsync($"{B}/slides/{sid}/tiles/10/0_0.jpg")).StatusCode);

        // файл, завантажений до появи переглядача (без запису піраміди), отримує піраміду під час першого перегляду
        await Db(async db =>
        {
            foreach (var i in await db.PathSlideImages.Where(i => i.SlideId == sid).ToListAsync()) db.PathSlideImages.Remove(i);
            await db.SaveChangesAsync();
            return 0;
        });
        var legacy = await ReadyDzi(sid);
        Assert.Equal("READY", S(legacy["image"]!["status"]));
        Assert.NotEqual(imageId, S(legacy["image"]!["id"]));
        Assert.Equal(HttpStatusCode.OK, (await Pathologist.GetAsync($"{B}/slides/{sid}/tiles/9/0_0.jpg")).StatusCode);
    }

    [Fact]
    public async Task Annotations_are_stored_measured_in_microns_and_editable_only_by_author()
    {
        var sid = await NewSlide();
        await Upload(sid, Jpeg(1200, 900), "image/jpeg", "scan.jpg");
        Assert.Equal(HttpStatusCode.Forbidden, (await Courier.PutAsJsonAsync($"{B}/slides/{sid}/wsi/meta", new { magnification = 20, mppX = 0.5 })).StatusCode);
        var meta = await Json(await Histotech.PutAsJsonAsync($"{B}/slides/{sid}/wsi/meta", new { magnification = 20, mppX = 0.5 }));
        Assert.Equal(0.5, meta["image"]!["mppY"]!.GetValue<double>());
        Assert.Equal(20, meta["magnification"]!.GetValue<int>());
        Assert.Equal(HttpStatusCode.BadRequest, (await Histotech.PutAsJsonAsync($"{B}/slides/{sid}/wsi/meta", new { mppX = -1 })).StatusCode);

        async Task<HttpResponseMessage> Add(HttpClient c, object body) => await c.PostAsJsonAsync($"{B}/slides/{sid}/annotations", body);
        var ruler = await Json(await Add(Pathologist, new { kind = "RULER", points = new[] { new[] { 0.0, 0.0 }, new[] { 300.0, 400.0 } }, label = "Діаметр", color = "#1E88E5" }));
        Assert.Equal(250.0, ruler["lengthUm"]!.GetValue<double>(), 2); // 500 px × 0,5 мкм
        Assert.Equal("#1e88e5", S(ruler["color"]));
        var rect = await Json(await Add(Pathologist, new { kind = "RECT", points = new[] { new[] { 100.0, 100.0 }, new[] { 300.0, 200.0 } } }));
        Assert.Equal(5000.0, rect["areaUm2"]!.GetValue<double>(), 2); // 100×50 мкм
        Assert.Equal(300.0, rect["lengthUm"]!.GetValue<double>(), 2);
        var poly = await Json(await Add(Pathologist, new { kind = "POLYGON", points = new[] { new[] { 0.0, 0.0 }, new[] { 200.0, 0.0 }, new[] { 0.0, 200.0 } }, label = "Вогнище" }));
        Assert.Equal(5000.0, poly["areaUm2"]!.GetValue<double>(), 2); // ½ × 100 × 100 мкм
        var point = await Json(await Add(Pathologist, new { kind = "POINT", points = new[] { new[] { 600.0, 450.0 } } }));
        var text = await Json(await Add(Pathologist, new { kind = "TEXT", points = new[] { new[] { 50.0, 60.0 } }, label = "Мітози" }));
        Assert.Null(point["lengthUm"]);

        Assert.Equal(HttpStatusCode.BadRequest, (await Add(Pathologist, new { kind = "TEXT", points = new[] { new[] { 1.0, 1.0 } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Add(Pathologist, new { kind = "POLYGON", points = new[] { new[] { 1.0, 1.0 }, new[] { 2.0, 2.0 } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Add(Pathologist, new { kind = "POINT", points = new[] { new[] { 5000.0, 1.0 } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Add(Pathologist, new { kind = "CIRCLE", points = new[] { new[] { 1.0, 1.0 } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Add(Pathologist, new { kind = "POINT", points = new[] { new[] { 1.0, 1.0 } }, color = "red" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Add(Courier, new { kind = "POINT", points = new[] { new[] { 1.0, 1.0 } } })).StatusCode);

        var list = (await Json(await Pathologist.GetAsync($"{B}/slides/{sid}/annotations"))).AsArray();
        Assert.Equal(new[] { "RULER", "RECT", "POLYGON", "POINT", "TEXT" }, list.Select(a => S(a!["kind"])).ToArray());
        Assert.Equal(600.0, list[3]!["points"]![0]![0]!.GetValue<double>());

        // нове калібрування перераховує виміри
        await Json(await Histotech.PutAsJsonAsync($"{B}/slides/{sid}/wsi/meta", new { magnification = 40, mppX = 0.25 }));
        Assert.Equal(125.0, (await Json(await Pathologist.GetAsync($"{B}/slides/{sid}/annotations"))).AsArray()[0]!["lengthUm"]!.GetValue<double>(), 2);

        var edited = await Json(await Pathologist.PutAsJsonAsync($"{B}/slide-annotations/{S(text["id"])}", new { label = "Фігури мітозу" }));
        Assert.Equal("Фігури мітозу", S(edited["label"]));
        Assert.Equal("TEXT", S(edited["kind"]));
        var other = await Admin.PutAsJsonAsync($"{B}/slide-annotations/{S(text["id"])}", new { label = "Чуже" });
        Assert.Equal(HttpStatusCode.Conflict, other.StatusCode);

        await Json(await Pathologist.DeleteAsync($"{B}/slide-annotations/{S(point["id"])}"));
        Assert.Equal(4, (await Json(await Pathologist.GetAsync($"{B}/slides/{sid}/annotations"))).AsArray().Count);
        Assert.Equal(HttpStatusCode.NotFound, (await Pathologist.DeleteAsync($"{B}/slide-annotations/{S(point["id"])}")).StatusCode);
        Assert.Contains("PATH_WSI_ANNOTATION_ADD", await Db(db => db.AuditLog.AsNoTracking().Where(a => a.EntityId == S(ruler["id"])).Select(a => a.Action).ToListAsync()));
    }

    [Fact]
    public async Task Annotations_need_a_ready_image()
    {
        var sid = await NewSlide();
        var r = await Pathologist.PostAsJsonAsync($"{B}/slides/{sid}/annotations", new { kind = "POINT", points = new[] { new[] { 1.0, 1.0 } } });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
    }

    [Fact]
    public async Task Field_snapshot_is_saved_for_the_case_listed_downloaded_and_removed()
    {
        var sid = await NewSlide();
        await Upload(sid, Jpeg(400, 300), "image/jpeg", "scan.jpg");
        byte[] png;
        using (var img = Synthetic(320, 200)) png = img.PngsaveBuffer();
        Assert.Equal(HttpStatusCode.Forbidden, (await Courier.PostAsync($"{B}/slides/{sid}/snapshots", Form(png, "image/png", "f.png"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Pathologist.PostAsync($"{B}/slides/{sid}/snapshots", Form(png, "image/gif", "f.gif"))).StatusCode);
        var snap = await Json(await Pathologist.PostAsync($"{B}/slides/{sid}/snapshots", Form(png, "image/png", "f.png")));
        Assert.EndsWith(".png", S(snap["fileName"]));
        Assert.Equal(sid, S(snap["slideId"]));

        var caseId = await Db(db => db.PathSlides.Where(s => s.Id == sid).Select(s => s.OrderId).FirstAsync());
        Assert.Single((await Json(await Pathologist.GetAsync($"{B}/slides/{sid}/snapshots"))).AsArray());
        Assert.Single((await Json(await Pathologist.GetAsync($"{B}/cases/{caseId}/snapshots"))).AsArray());
        Assert.Equal(png, await (await Pathologist.GetAsync($"{B}/snapshots/{S(snap["id"])}")).Content.ReadAsByteArrayAsync());
        Assert.False(await Db(db => db.Attachments.Where(a => a.Id == S(snap["id"])).Select(a => a.VisibleToPatient).FirstAsync()));

        await Json(await Pathologist.DeleteAsync($"{B}/snapshots/{S(snap["id"])}"));
        Assert.Empty((await Json(await Pathologist.GetAsync($"{B}/slides/{sid}/snapshots"))).AsArray());
        Assert.Equal(HttpStatusCode.NotFound, (await Pathologist.GetAsync($"{B}/snapshots/{S(snap["id"])}")).StatusCode);
    }

    [Fact]
    public async Task Demo_cases_have_ready_slide_images_with_annotations()
    {
        var demo = await Db(db => db.PathSlideImages.AsNoTracking().Where(i => i.RecordState != RecordStates.Deleted && i.FileName == "breast-ductal-hyperplasia.jpg").ToListAsync());
        var img = Assert.Single(demo);
        Assert.Equal(SlideImageStatuses.Ready, img.Status);
        Assert.Equal(4713, img.Width);
        Assert.Equal(0.5, img.MppX);
        var d = await Json(await Pathologist.GetAsync($"{B}/slides/{img.SlideId}/dzi"));
        Assert.Equal("ПГД-26-0418", S(d["caseNo"]));
        Assert.Equal(20, d["magnification"]!.GetValue<int>());
        var ann = (await Json(await Pathologist.GetAsync($"{B}/slides/{img.SlideId}/annotations"))).AsArray();
        Assert.Contains(ann, a => S(a!["kind"]) == "RULER" && a["lengthUm"] != null);
        Assert.Equal(4, await Db(db => db.PathSlideImages.CountAsync(i => i.RecordState != RecordStates.Deleted && i.Status == SlideImageStatuses.Ready
            && new[] { "breast-ductal-hyperplasia.jpg", "breast-phyllodes-tumor.jpg", "colon-ulcerative-colitis.jpg", "cervix-cervicitis.jpg" }.Contains(i.FileName))));
        Assert.Equal(HttpStatusCode.OK, (await Pathologist.GetAsync($"{B}/slides/{img.SlideId}/tiles/13/0_0.jpg")).StatusCode);
    }
}

public class SlidePyramidStoreTests
{
    [Fact]
    public async Task Builds_dzi_pyramid_flattens_transparency_and_rejects_non_images()
    {
        var root = Path.Combine(Path.GetTempPath(), "lis-wsi-test-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var cfg = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Lab:Wsi:StorageDir"] = root }).Build();
            var env = new TestEnv(root);
            var store = new SlidePyramidStore(cfg, env, Microsoft.Extensions.Logging.Abstractions.NullLogger<SlidePyramidStore>.Instance);
            Assert.Null(SlidePyramidStore.EngineError);

            var id = Guid.NewGuid().ToString();
            byte[] png;
            using (var rgb = VipsImage.Black(600, 400, 3) + new double[] { 180, 90, 140 })
            using (var alpha = VipsImage.Black(600, 400) + 128)
            using (var rgba = rgb.Bandjoin(alpha))
            using (var u = rgba.Cast(NetVips.Enums.BandFormat.Uchar))
                png = u.PngsaveBuffer();
            using (var ms = new MemoryStream(png)) await store.SaveSourceAsync(id, ms, "png");
            var r = await store.BuildAsync(id);
            Assert.True(r.Ok, r.Error);
            Assert.Equal(11, r.Levels); // ceil(log2(600)) + 1 = 10 + 1
            Assert.True(store.IsReady(id));
            Assert.True(File.Exists(store.TilePath(id, 10, 2, 1)));
            Assert.False(File.Exists(store.TilePath(id, 10, 3, 0)));
            using (var tile = VipsImage.NewFromFile(store.TilePath(id, 10, 0, 0))) Assert.Equal(3, tile.Bands);
            Assert.Empty(Directory.GetDirectories(store.Dir(id), "build-*"));

            var bad = Guid.NewGuid().ToString();
            using (var ms = new MemoryStream(new byte[] { 1, 2, 3, 4, 5 })) await store.SaveSourceAsync(bad, ms, "svs");
            var b = await store.BuildAsync(bad);
            Assert.False(b.Ok);
            Assert.True(b.Unsupported);
            Assert.False(store.IsReady(bad));
            Assert.NotNull(store.LastError(bad));
            Assert.Throws<ArgumentException>(() => store.Dir("../etc"));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private sealed class TestEnv : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public TestEnv(string root) { ContentRootPath = root; WebRootPath = root; }
        public string WebRootPath { get; set; }
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
        public string ApplicationName { get; set; } = "test";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
        public string ContentRootPath { get; set; }
        public string EnvironmentName { get; set; } = "Testing";
    }
}
