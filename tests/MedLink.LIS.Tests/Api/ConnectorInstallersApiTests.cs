using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using MedLink.LIS.Api.Data.Seed;

namespace MedLink.LIS.Tests.Api;

public sealed class InstallerDirApiFactory : LisApiFactory
{
    public static readonly string Dir = Path.Combine(Path.GetTempPath(), "lis-installers-" + Guid.NewGuid().ToString("N"));
    public static readonly byte[] ExeBytes = Enumerable.Range(0, 3000).Select(i => (byte)(i % 251)).ToArray();

    static InstallerDirApiFactory()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllBytes(Path.Combine(Dir, "Setup_v4.0.0.exe"), ExeBytes);
        File.WriteAllBytes(Path.Combine(Dir, "connector_4.0.0_linux-x64.tar.gz"), new byte[] { 1, 2, 3, 4 });
        File.WriteAllText(Path.Combine(Dir, "catalog.json"), JsonSerializer.Serialize(new object[]
        {
            new { id = "win", title = "Інсталятор для Windows", platform = "Windows", kind = "exe", version = "4.0.0", fileName = "Setup_v4.0.0.exe", sha256 = "", notes = "n" },
            new { id = "lin", title = "Архів для Linux", platform = "Linux", kind = "tar.gz", version = "4.0.0", fileName = "connector_4.0.0_linux-x64.tar.gz", sha256 = "abc", notes = (string?)null },
            new { id = "gone", title = "Немає файла", platform = "Linux", kind = "deb", version = "4.0.0", fileName = "missing.deb", sha256 = "", notes = (string?)null },
            new { id = "evil", title = "Вихід за каталог", platform = "Linux", kind = "deb", version = "4.0.0", fileName = "../catalog.json", sha256 = "", notes = (string?)null }
        }));
    }

    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?> { ["Lab:InstallerDir"] = Dir };
}

public class ConnectorInstallersApiTests : IClassFixture<InstallerDirApiFactory>
{
    private const string Base = "/api/v1/lab/connector-installers";
    private readonly InstallerDirApiFactory _f;
    public ConnectorInstallersApiTests(InstallerDirApiFactory f) => _f = f;

    [Fact]
    public async Task Catalog_lists_existing_files_with_size_and_sha256_and_serves_them()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var resp = await admin.GetAsync(Base);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var items = JsonDocument.Parse(await resp.Content.ReadAsStringAsync()).RootElement.EnumerateArray().ToList();
        Assert.Equal(new[] { "lin", "win" }, items.Select(i => i.GetProperty("id").GetString()!).OrderBy(x => x).ToArray());
        var win = items.Single(i => i.GetProperty("id").GetString() == "win");
        var expectedHash = Convert.ToHexString(SHA256.HashData(InstallerDirApiFactory.ExeBytes)).ToLowerInvariant();
        Assert.Equal(expectedHash, win.GetProperty("sha256").GetString());
        Assert.Equal(InstallerDirApiFactory.ExeBytes.Length, win.GetProperty("sizeBytes").GetInt64());
        Assert.Equal("Windows", win.GetProperty("platform").GetString());

        var file = await admin.GetAsync($"{Base}/win/download");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal(InstallerDirApiFactory.ExeBytes, await file.Content.ReadAsByteArrayAsync());

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Base}/gone/download")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Base}/evil/download")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Base}/nope/download")).StatusCode);
    }

    [Fact]
    public async Task Catalog_and_download_require_the_gateway_right()
    {
        var tech = _f.As(DemoDataSeeder.Technician);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync(Base)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync($"{Base}/win/download")).StatusCode);
    }
}
