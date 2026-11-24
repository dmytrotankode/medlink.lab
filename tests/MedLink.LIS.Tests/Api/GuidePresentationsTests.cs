using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using MedLink.Guide;
using MedLink.LIS.Api.Data.Seed;
using static MedLink.LIS.Tests.Api.GuideApiTests;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class GuidePresentationsTests
{
    private readonly LisApiFactory _f;
    public GuidePresentationsTests(LisApiFactory f) => _f = f;

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MedLink.LIS.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Не знайдено корінь репозиторію");
    }

    [Fact]
    public void RepoManifest_IsValid()
    {
        var dir = Path.Combine(RepoRoot(), "presentations");
        var items = new PresentationCatalog(dir).LoadManifest().Items;
        Assert.True(items.Count >= 2, "У маніфесті має бути щонайменше дві презентації: " + dir);
        Assert.Equal(items.Count, items.Select(i => i.Code.ToLowerInvariant()).Distinct().Count());
        foreach (var i in items)
        {
            Assert.Matches("^[a-z0-9-]+$", i.Code);
            Assert.False(string.IsNullOrWhiteSpace(i.Title), i.Code + ": немає назви");
            Assert.False(string.IsNullOrWhiteSpace(i.Description), i.Code + ": немає опису");
            Assert.True(i.DurationSec >= 60 && i.DurationSec <= 900, i.Code + ": тривалість поза межами 1–15 хв");
            Assert.True(PresentationCatalog.IsSafeName(i.File, ".mp4"), i.Code + ": небезпечне ім'я відео");
            Assert.True(PresentationCatalog.IsSafeName(i.Poster, ".jpg"), i.Code + ": немає постера");
            Assert.True(PresentationCatalog.IsSafeName(i.Subtitles, ".vtt"), i.Code + ": немає субтитрів");
            Assert.True(File.Exists(Path.Combine(dir, i.Poster!)), i.Code + ": файл постера відсутній");
            Assert.True(new FileInfo(Path.Combine(dir, i.Poster!)).Length <= 300 * 1024, i.Code + ": постер більший за 300 КБ");
            Assert.StartsWith("WEBVTT", File.ReadAllText(Path.Combine(dir, i.Subtitles!)));
        }
    }

    [Theory]
    [InlineData("a.mp4", true)]
    [InlineData("../a.mp4", false)]
    [InlineData("sub/a.mp4", false)]
    [InlineData("a.exe", false)]
    [InlineData("", false)]
    public void SafeName_RejectsPaths(string name, bool ok) => Assert.Equal(ok, PresentationCatalog.IsSafeName(name, ".mp4"));

    private static string TempDir(bool withVideo)
    {
        var d = Path.Combine(Path.GetTempPath(), "pres-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(d, "presentations.json"),
            "{\"items\":[{\"code\":\"demo\",\"title\":\"Демо\",\"description\":\"Опис\",\"file\":\"demo.mp4\",\"poster\":\"demo.jpg\",\"subtitles\":\"demo.vtt\",\"durationSec\":120,\"sortOrder\":2}," +
            "{\"code\":\"evil\",\"title\":\"X\",\"file\":\"../secret.mp4\",\"durationSec\":60,\"sortOrder\":1}]}");
        if (withVideo)
        {
            File.WriteAllBytes(Path.Combine(d, "demo.mp4"), Enumerable.Range(0, 1000).Select(i => (byte)(i % 251)).ToArray());
            File.WriteAllText(Path.Combine(d, "demo.vtt"), "WEBVTT\n\n1\n00:00:00.000 --> 00:00:01.000\nТест\n");
        }
        return d;
    }

    [Fact]
    public void Catalog_ListsAvailabilityAndOrder()
    {
        var d = TempDir(true);
        try
        {
            var list = new PresentationCatalog(d).List("/api/v1/guide");
            Assert.Equal(new[] { "evil", "demo" }, list.Select(i => i.Code).ToArray());
            Assert.False(list[0].Available);
            Assert.True(list[1].Available);
            Assert.Equal("/api/v1/guide/presentations/demo/video", list[1].VideoUrl);
            Assert.NotNull(list[1].SubtitlesUrl);
            Assert.Null(list[1].PosterUrl);
            Assert.Null(new PresentationCatalog(d).Resolve("evil", "video"));
        }
        finally { Directory.Delete(d, true); }
    }

    [Fact]
    public void Catalog_EmptyWhenNoDirectory() =>
        Assert.Empty(new PresentationCatalog(Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid().ToString("N"))).List("/api/v1/guide"));

    [Fact]
    public async Task Api_ServesCatalogAndRange_ForAnyRole_AndNotWithoutSignIn()
    {
        var d = TempDir(true);
        var options = Options(_f);
        var previous = options.PresentationsPath;
        options.PresentationsPath = d;
        try
        {
            var courier = _f.As(DemoDataSeeder.Courier);
            var arr = (await Json(await Get(courier, "/presentations"))).AsArray();
            Assert.Equal(2, arr.Count);
            Assert.Equal("demo", arr[1]!["code"]!.GetValue<string>());
            Assert.True(arr[1]!["available"]!.GetValue<bool>());

            var req = new HttpRequestMessage(HttpMethod.Get, Base + "/presentations/demo/video");
            req.Headers.Range = new RangeHeaderValue(10, 19);
            var part = await courier.SendAsync(req);
            Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
            Assert.Equal("video/mp4", part.Content.Headers.ContentType!.MediaType);
            Assert.Equal(10, (await part.Content.ReadAsByteArrayAsync()).Length);

            Assert.Equal(HttpStatusCode.OK, (await Get(courier, "/presentations/demo/subtitles")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Get(courier, "/presentations/demo/poster")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Get(courier, "/presentations/evil/video")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Get(courier, "/presentations/nope/video")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await _f.CreateClient().GetAsync(Base + "/presentations/demo/video")).StatusCode);
        }
        finally
        {
            options.PresentationsPath = previous;
            Directory.Delete(d, true);
        }
    }
}
