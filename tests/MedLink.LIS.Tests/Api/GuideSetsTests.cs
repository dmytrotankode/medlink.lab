using System.Net;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using Npgsql;
using static MedLink.LIS.Tests.Api.GuideApiTests;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class GuideSetsTests
{
    private readonly LisApiFactory _f;
    public GuideSetsTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    private static async Task<string> PublishedEst(HttpClient c, string app, string caption, string? folderId = null, int? est = null, string[]? roles = null)
    {
        var id = await CreateScenario(c, app, caption, folderId, roles);
        if (est != null) await Json(await Put(c, $"/scenarios/{id}", new { caption, folderId, estMinutes = est, requiredRoles = roles ?? Array.Empty<string>() }));
        await Json(await Put(c, $"/scenarios/{id}/steps", new[] { Step("s1", "a-" + id[..6]) }));
        await Json(await Post(c, $"/scenarios/{id}/publish"));
        return id;
    }

    private static async Task<string> NewSet(HttpClient c, string app, string caption, object[] items, string? code = null, string? color = "#2e7d32") =>
        (await Json(await Post(c, "/sets", new { appCode = app, caption, code, color, items }), HttpStatusCode.Created))["id"]!.GetValue<string>();

    private static string[] Captions(JsonNode? arr) => arr!.AsArray().Select(x => x!["caption"]!.GetValue<string>()).ToArray();

    [Fact]
    public async Task Create_set_returns_items_and_validates_input()
    {
        var app = await CreateApp(Admin);
        var f = await CreateFolder(Admin, app, "Розділ");
        var s1 = await PublishedEst(Admin, app, "Одна");

        var created = await Json(await Post(Admin, "/sets", new { appCode = app, caption = "Старт", code = "start", color = "#1565c0", items = new object[] { new { scenarioId = s1 }, new { folderId = f } } }), HttpStatusCode.Created);
        Assert.Equal("#1565c0", created["color"]!.GetValue<string>());
        Assert.Equal(2, created["items"]!.AsArray().Count);

        Assert.Equal(HttpStatusCode.BadRequest, (await Post(Admin, "/sets", new { appCode = app, caption = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(Admin, "/sets", new { appCode = app, caption = "X", color = "red" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(Admin, "/sets", new { appCode = app, caption = "Дубль", code = "start" })).StatusCode);
        var id = created["id"]!.GetValue<string>();
        Assert.Equal(HttpStatusCode.BadRequest, (await Put(Admin, $"/sets/{id}/items", new object[] { new { scenarioId = s1, folderId = f } })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Put(Admin, $"/sets/{id}/items", new object[] { new { scenarioId = Guid.NewGuid().ToString() } })).StatusCode);

        var upd = await Json(await Put(Admin, $"/sets/{id}", new { caption = "Старт 2", code = "start", color = "#000", sortOrder = 3 }));
        Assert.Equal("Старт 2", upd["caption"]!.GetValue<string>());
        Assert.Single((await Json(await Get(Admin, $"/apps/{app}/sets"))).AsArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await Put(_f.As(DemoDataSeeder.Doctor), $"/sets/{id}/items", new object[] { new { scenarioId = s1 } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(_f.As(DemoDataSeeder.Doctor), $"/apps/{app}/sets")).StatusCode);
    }

    [Fact]
    public async Task Folder_item_expands_into_published_scenarios_with_subfolders_and_keeps_order()
    {
        var app = await CreateApp(Admin);
        var f = await CreateFolder(Admin, app, "Корінь");
        var sub = await CreateFolder(Admin, app, "Під", f);
        await PublishedEst(Admin, app, "A у корені", f, 3);
        await PublishedEst(Admin, app, "B у підрозділі", sub, 4);
        var outside = await PublishedEst(Admin, app, "Окрема", est: 5);
        await CreateScenario(Admin, app, "Чернетка у корені", f);

        var set = await NewSet(Admin, app, "Презентація", new object[] { new { scenarioId = outside }, new { folderId = f } }, code: "pres");
        var sets = (await Json(await Get(Admin, $"/apps/{app}/catalog")))["sets"]!.AsArray();
        Assert.Single(sets);
        Assert.Equal(new[] { "Окрема", "A у корені", "B у підрозділі" }, Captions(sets[0]!["scenarios"]));
        Assert.Equal(12, sets[0]!["estMinutes"]!.GetValue<int>());
        Assert.Equal("Корінь", sets[0]!["scenarios"]![1]!["folder"]!.GetValue<string>());

        await Json(await Put(Admin, $"/sets/{set}/items", new object[] { new { folderId = f }, new { scenarioId = outside } }));
        var cat2 = await Json(await Get(Admin, $"/apps/{app}/catalog"));
        Assert.Equal(new[] { "A у корені", "B у підрозділі", "Окрема" }, Captions(cat2["sets"]![0]!["scenarios"]));
    }

    [Fact]
    public async Task Catalog_set_counts_available_and_unavailable_by_role_including_folder_items()
    {
        var app = await CreateApp(Admin);
        var f = await CreateFolder(Admin, app, "Розділ");
        await Published(Admin, app, "Для всіх", f);
        await Published(Admin, app, "Лише лікар", f, new[] { "LAB_DOCTOR" });
        await Published(Admin, app, "Лише адмін", f, new[] { "LAB_ADMIN" });
        await NewSet(Admin, app, "Огляд", new object[] { new { folderId = f } }, code: "overview");

        var tech = (await Json(await Get(_f.As(DemoDataSeeder.Technician), $"/apps/{app}/catalog")))["sets"]![0]!;
        Assert.Equal(1, tech["scenarioCount"]!.GetValue<int>());
        Assert.Equal(3, tech["totalCount"]!.GetValue<int>());
        Assert.Equal(2, tech["unavailableCount"]!.GetValue<int>());

        var admin = (await Json(await Get(Admin, $"/apps/{app}/catalog")))["sets"]![0]!;
        Assert.Equal(3, admin["scenarioCount"]!.GetValue<int>());
        Assert.Equal(0, admin["unavailableCount"]!.GetValue<int>());
    }

    [Fact]
    public async Task Catalog_marks_folders_and_scenarios_with_set_codes_and_colors()
    {
        var app = await CreateApp(Admin);
        var f = await CreateFolder(Admin, app, "Папка");
        var sub = await CreateFolder(Admin, app, "Підпапка", f);
        var a = await Published(Admin, app, "У підпапці", sub);
        var lone = await Published(Admin, app, "Без набору");
        await NewSet(Admin, app, "Синій", new object[] { new { folderId = f } }, code: "blue", color: "#1565c0");
        await NewSet(Admin, app, "Зелений", new object[] { new { scenarioId = a } }, code: "green", color: "#2e7d32");

        var cat = await Json(await Get(Admin, $"/apps/{app}/catalog"));
        var sc = cat["scenarios"]!.AsArray().First(x => x!["id"]!.GetValue<string>() == a)!;
        Assert.Equal(new[] { "blue", "green" }, sc["setCodes"]!.AsArray().Select(x => x!.GetValue<string>()).OrderBy(x => x).ToArray());
        Assert.Contains(sc["sets"]!.AsArray(), x => x!["color"]!.GetValue<string>() == "#1565c0");
        Assert.Empty(cat["scenarios"]!.AsArray().First(x => x!["id"]!.GetValue<string>() == lone)!["setCodes"]!.AsArray());
        var fol = cat["folders"]!.AsArray().First(x => x!["id"]!.GetValue<string>() == sub)!;
        Assert.Equal(new[] { "blue" }, fol["setCodes"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray());
    }

    [Fact]
    public async Task Set_without_published_scenarios_is_hidden()
    {
        var app = await CreateApp(Admin);
        var draft = await CreateScenario(Admin, app, "Чернетка");
        await NewSet(Admin, app, "Порожній", new object[] { new { scenarioId = draft } }, code: "empty");
        Assert.Empty((await Json(await Get(Admin, $"/apps/{app}/catalog")))["sets"]!.AsArray());
    }

    [Fact]
    public async Task Import_sets_is_idempotent_and_updates_by_code()
    {
        var app = NewAppCode();
        JsonObject Bundle(string caption, string[] scenarioCodes) => new()
        {
            ["app"] = new JsonObject { ["code"] = app, ["caption"] = "ЛІС" },
            ["folders"] = new JsonArray(new JsonObject { ["code"] = "fo", ["caption"] = "Розділ" }),
            ["scenarios"] = new JsonArray(
                new JsonObject { ["code"] = "i.one", ["caption"] = "Перша", ["folderCode"] = "fo", ["publish"] = true, ["steps"] = new JsonArray(new JsonObject { ["title"] = "s", ["anchor"] = new JsonObject { ["code"] = "an1", ["caption"] = "A", ["strategies"] = new JsonArray(new JsonObject { ["type"] = "css", ["value"] = "#a", ["weight"] = 100 }) } }) },
                new JsonObject { ["code"] = "i.two", ["caption"] = "Друга", ["publish"] = true, ["steps"] = new JsonArray(new JsonObject { ["title"] = "s", ["anchor"] = new JsonObject { ["code"] = "an2", ["caption"] = "B", ["strategies"] = new JsonArray(new JsonObject { ["type"] = "css", ["value"] = "#b", ["weight"] = 100 }) } }) }),
            ["sets"] = new JsonArray(new JsonObject
            {
                ["code"] = "demo", ["caption"] = caption, ["color"] = "#ef6c00", ["sortOrder"] = 1,
                ["items"] = new JsonArray(new[] { new JsonObject { ["folderCode"] = "fo" } }.Concat(scenarioCodes.Select(c => new JsonObject { ["scenarioCode"] = c })).Concat(new[] { new JsonObject { ["scenarioCode"] = "unknown" } }).ToArray())
            })
        };

        var r1 = await Json(await Post(Admin, $"/apps/{app}/import", Bundle("Демо", new[] { "i.two" })));
        Assert.Equal(1, r1["setsCreated"]!.GetValue<int>());
        var r2 = await Json(await Post(Admin, $"/apps/{app}/import", Bundle("Демо", new[] { "i.two" })));
        Assert.Equal(0, r2["setsCreated"]!.GetValue<int>());
        Assert.Equal(1, r2["setsUpdated"]!.GetValue<int>());

        var sets = await Json(await Get(Admin, $"/apps/{app}/sets"));
        Assert.Single(sets.AsArray());
        Assert.Equal(2, sets[0]!["items"]!.AsArray().Count);

        await Json(await Post(Admin, $"/apps/{app}/import", Bundle("Демо 2", Array.Empty<string>())));
        var sets2 = await Json(await Get(Admin, $"/apps/{app}/sets"));
        Assert.Single(sets2.AsArray());
        Assert.Equal("Демо 2", sets2[0]!["caption"]!.GetValue<string>());
        Assert.Single(sets2[0]!["items"]!.AsArray());
        Assert.Equal(sets[0]!["id"]!.GetValue<string>(), sets2[0]!["id"]!.GetValue<string>());
        Assert.Equal(new[] { "Перша" }, Captions((await Json(await Get(Admin, $"/apps/{app}/catalog")))["sets"]![0]!["scenarios"]));
    }

    [Fact]
    public async Task Soft_deleted_set_disappears_from_catalog_and_list_but_stays_in_db()
    {
        var app = await CreateApp(Admin);
        var s = await Published(Admin, app, "Одна");
        var set = await NewSet(Admin, app, "На видалення", new object[] { new { scenarioId = s } });
        Assert.Single((await Json(await Get(Admin, $"/apps/{app}/catalog")))["sets"]!.AsArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await Delete(_f.As(DemoDataSeeder.Technician), $"/sets/{set}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await Delete(Admin, $"/sets/{set}")).StatusCode);
        Assert.Empty((await Json(await Get(Admin, $"/apps/{app}/catalog")))["sets"]!.AsArray());
        Assert.Empty((await Json(await Get(Admin, $"/apps/{app}/sets"))).AsArray());
        Assert.Equal(HttpStatusCode.NotFound, (await Delete(Admin, $"/sets/{set}")).StatusCode);

        await using (var owner = new NpgsqlConnection(_f.OwnerConnectionString))
        {
            await owner.OpenAsync();
            await using var cmd = new NpgsqlCommand($"SELECT record_state FROM guide.gd_set WHERE id = '{set}'", owner);
            Assert.Equal(4, (int)(await cmd.ExecuteScalarAsync())!);
        }

        var s2 = await Published(Admin, app, "Друга");
        await NewSet(Admin, app, "Два", new object[] { new { scenarioId = s }, new { scenarioId = s2 } });
        await Delete(Admin, $"/scenarios/{s}");
        Assert.Equal(new[] { "Друга" }, Captions((await Json(await Get(Admin, $"/apps/{app}/catalog")))["sets"]![0]!["scenarios"]));
    }
}
