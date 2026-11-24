using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.Guide;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class GuideApiTests
{
    public const string Base = "/api/v1/guide";
    private readonly LisApiFactory _f;
    public GuideApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);

    public static async Task<JsonNode> Json(HttpResponseMessage r, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == expected, $"{(int)r.StatusCode} {r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return string.IsNullOrEmpty(text) ? new JsonObject() : JsonNode.Parse(text)!;
    }

    public static Task<HttpResponseMessage> Post(HttpClient c, string url, object? body = null) =>
        body == null ? c.PostAsync(Base + url, null) : c.PostAsJsonAsync(Base + url, body, GuideJson.Options);
    public static Task<HttpResponseMessage> Put(HttpClient c, string url, object body) => c.PutAsJsonAsync(Base + url, body, GuideJson.Options);
    public static Task<HttpResponseMessage> Get(HttpClient c, string url) => c.GetAsync(Base + url);
    public static Task<HttpResponseMessage> Delete(HttpClient c, string url) => c.DeleteAsync(Base + url);

    public static string NewAppCode() => "t" + Guid.NewGuid().ToString("N")[..10];

    public static async Task<string> CreateApp(HttpClient c, string? code = null)
    {
        code ??= NewAppCode();
        await Json(await Post(c, "/apps", new { code, caption = code }));
        return code;
    }

    public static async Task<string> CreateFolder(HttpClient c, string app, string caption, string? parentId = null) =>
        (await Json(await Post(c, "/folders", new { appCode = app, caption, parentId }), HttpStatusCode.Created))["id"]!.GetValue<string>();

    public static object Step(string title, string? anchorCaption = null, string? anchorCode = null, string? anchorId = null, string route = "/laboratory/orders") => new
    {
        stepType = "info", title, body = "Текст " + title, route,
        anchorId,
        anchor = anchorCaption == null ? null : new
        {
            code = anchorCode, caption = anchorCaption, routePattern = route,
            strategies = new[] { new { type = "css", value = "[data-testid=\"x\"]", weight = 100 } },
            fingerprint = new { tag = "div" }
        }
    };

    public static async Task<string> CreateScenario(HttpClient c, string app, string caption, string? folderId = null, string[]? roles = null, string? code = null, string? module = null, string? startRoute = null) =>
        (await Json(await Post(c, "/scenarios", new { appCode = app, caption, folderId, requiredRoles = roles ?? Array.Empty<string>(), code, requiredModule = module, startRoute }), HttpStatusCode.Created))["id"]!.GetValue<string>();

    public static async Task<string> Published(HttpClient c, string app, string caption, string? folderId = null, string[]? roles = null, string? code = null, string? module = null, string route = "/laboratory/orders")
    {
        var id = await CreateScenario(c, app, caption, folderId, roles, code, module);
        await Json(await Put(c, $"/scenarios/{id}/steps", new[] { Step("s1", "a-" + id[..6], route: route) }));
        await Json(await Post(c, $"/scenarios/{id}/publish", new { note = "v1" }));
        return id;
    }

    private static string[] Captions(JsonNode? arr) => arr!.AsArray().Select(x => x!["caption"]!.GetValue<string>()).ToArray();

    [Fact]
    public async Task Catalog_filters_by_status_role_and_hides_empty_folders_and_admin_sees_every_role()
    {
        var app = await CreateApp(Admin);
        var f1 = await CreateFolder(Admin, app, "Загальне");
        await CreateFolder(Admin, app, "Порожнє");
        var sub = await CreateFolder(Admin, app, "Вкладене", f1);
        await Published(Admin, app, "Для всіх", sub);
        await Published(Admin, app, "Лише лікар", f1, new[] { "LAB_DOCTOR" });
        await CreateScenario(Admin, app, "Чернетка", f1);

        var tech = await Json(await Get(_f.As(DemoDataSeeder.Technician), $"/apps/{app}/catalog"));
        Assert.Equal(new[] { "Для всіх" }, Captions(tech["scenarios"]));
        Assert.Equal(new[] { "Вкладене", "Загальне" }, Captions(tech["folders"]).OrderBy(x => x).ToArray());

        var doctor = await Json(await Get(_f.As(DemoDataSeeder.Doctor), $"/apps/{app}/catalog"));
        Assert.Equal(new[] { "Для всіх", "Лише лікар" }, Captions(doctor["scenarios"]).OrderBy(x => x).ToArray());
        var admin = await Json(await Get(Admin, $"/apps/{app}/catalog"));
        Assert.Equal(new[] { "Для всіх", "Лише лікар" }, Captions(admin["scenarios"]).OrderBy(x => x).ToArray());

        var tree = await Json(await Get(Admin, $"/apps/{app}/tree"));
        Assert.Equal(1, tree["counts"]!["draft"]!.GetValue<int>());
        Assert.Equal(2, tree["counts"]!["published"]!.GetValue<int>());
        Assert.Equal(3, tree["folders"]!.AsArray().Count);
    }

    [Fact]
    public async Task Catalog_marks_relevant_scenarios_for_route()
    {
        var app = await CreateApp(Admin);
        await Published(Admin, app, "На сторінці");
        var cat = await Json(await Get(Admin, $"/apps/{app}/catalog?route={Uri.EscapeDataString("/laboratory/orders?x=1")}"));
        Assert.True(cat["scenarios"]![0]!["relevantHere"]!.GetValue<bool>());
        var other = await Json(await Get(Admin, $"/apps/{app}/catalog?route=/laboratory/qc"));
        Assert.False(other["scenarios"]![0]!["relevantHere"]!.GetValue<bool>());
    }

    [Fact]
    public async Task ReplaceSteps_upserts_anchors_keeps_ids_and_removes_missing()
    {
        var app = await CreateApp(Admin);
        var sid = await CreateScenario(Admin, app, "Кроки", code: "t1");
        var r1 = await Json(await Put(Admin, $"/scenarios/{sid}/steps", new[]
        {
            Step("Один", "Якір A", "anc.a"),
            Step("Два", "Якір A (повторно)", "anc.a"),
            Step("Три", "Якір B", "anc.b")
        }));
        var steps = r1["steps"]!.AsArray();
        Assert.Equal(3, steps.Count);
        Assert.Equal(steps[0]!["anchorId"]!.GetValue<string>(), steps[1]!["anchorId"]!.GetValue<string>());
        Assert.NotEqual(steps[0]!["anchorId"]!.GetValue<string>(), steps[2]!["anchorId"]!.GetValue<string>());
        var firstId = steps[0]!["id"]!.GetValue<string>();
        var anchorA = steps[0]!["anchorId"]!.GetValue<string>();

        var r2 = await Json(await Put(Admin, $"/scenarios/{sid}/steps", new object[]
        {
            Step("Три (новий порядок)", anchorId: steps[2]!["anchorId"]!.GetValue<string>()),
            new { id = firstId, stepType = "click", title = "Один (змінено)", anchorId = anchorA, expect = "click" },
            Step("Новий", "Якір C", "anc.c")
        }));
        var s2 = r2["steps"]!.AsArray();
        Assert.Equal(3, s2.Count);
        Assert.Equal("Три (новий порядок)", s2[0]!["title"]!.GetValue<string>());
        Assert.Equal(firstId, s2[1]!["id"]!.GetValue<string>());
        Assert.Equal("click", s2[1]!["stepType"]!.GetValue<string>());
        Assert.Equal(anchorA, s2[1]!["anchor"]!["id"]!.GetValue<string>());
        Assert.Equal(new[] { 0, 1, 2 }, s2.Select(x => x!["sortOrder"]!.GetValue<int>()).ToArray());

        var anchors = await Json(await Get(Admin, $"/apps/{app}/anchors"));
        Assert.Equal(3, anchors.AsArray().Count);

        var bad = await Put(Admin, $"/scenarios/{sid}/steps", new[] { Step("x", anchorId: Guid.NewGuid().ToString()) });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    [Fact]
    public async Task Published_instruction_is_found_and_completed_by_another_user_and_play_serves_the_published_version()
    {
        var app = await CreateApp(Admin);
        var sid = await CreateScenario(Admin, app, "Версії");
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(Admin, $"/scenarios/{sid}/publish")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(Admin, $"/scenarios/{sid}/play")).StatusCode);

        await Json(await Put(Admin, $"/scenarios/{sid}/variables", new[] { new { name = "num", kind = "random_number", defaultValue = "1" } }));
        var st = await Json(await Put(Admin, $"/scenarios/{sid}/steps", new[] { Step("v1-крок", "Якір", "anc.v") }));
        var pub1 = await Json(await Post(Admin, $"/scenarios/{sid}/publish", new { note = "перша" }));
        Assert.Equal(1, pub1["publishedVersion"]!.GetValue<int>());
        Assert.Equal("published", pub1["status"]!.GetValue<string>());

        await Json(await Put(Admin, $"/scenarios/{sid}/steps", new[]
        {
            Step("v2-крок A", anchorId: st["steps"]![0]!["anchorId"]!.GetValue<string>()),
            Step("v2-крок B", "Якір 2", "anc.v2")
        }));
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var found = await Json(await Get(nurse, $"/apps/{app}/catalog"));
        Assert.Equal(new[] { "Версії" }, Captions(found["scenarios"]));
        var play1 = await Json(await Get(nurse, $"/scenarios/{sid}/play"));
        Assert.Equal(1, play1["versionNo"]!.GetValue<int>());
        Assert.Equal("v1-крок", play1["steps"]![0]!["title"]!.GetValue<string>());
        Assert.Single(play1["steps"]!.AsArray());
        Assert.Equal("num", play1["variables"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("random_number", play1["variables"]![0]!["kind"]!.GetValue<string>());

        await Json(await Post(nurse, "/progress", new { scenarioId = sid, versionNo = 1, status = "started", lastStep = 0, mode = "guided" }));
        var done = await Json(await Post(nurse, "/progress", new { scenarioId = sid, versionNo = 1, status = "completed", lastStep = 1, mode = "guided" }));
        Assert.NotNull(done["completedOn"]);
        var mine = await Json(await Get(nurse, "/progress/me"));
        Assert.Contains(mine.AsArray(), p => p!["scenarioId"]!.GetValue<string>() == sid && p["status"]!.GetValue<string>() == "completed");
        var adminProgress = await Json(await Get(Admin, "/progress/me"));
        Assert.DoesNotContain(adminProgress.AsArray(), p => p!["scenarioId"]!.GetValue<string>() == sid);

        var pub2 = await Json(await Post(Admin, $"/scenarios/{sid}/publish"));
        Assert.Equal(2, pub2["publishedVersion"]!.GetValue<int>());
        var play2 = await Json(await Get(nurse, $"/scenarios/{sid}/play"));
        Assert.Equal(2, play2["versionNo"]!.GetValue<int>());
        Assert.Equal(2, play2["steps"]!.AsArray().Count);

        await Json(await Post(Admin, $"/scenarios/{sid}/unpublish"));
        Assert.Equal(HttpStatusCode.NotFound, (await Get(nurse, $"/scenarios/{sid}/play")).StatusCode);
        Assert.Empty((await Json(await Get(nurse, $"/apps/{app}/catalog")))["scenarios"]!.AsArray());
    }

    [Fact]
    public async Task AnchorReport_healed_then_accept_updates_anchor_and_play_uses_live_anchor()
    {
        var app = await CreateApp(Admin);
        var sid = await CreateScenario(Admin, app, "Здоров'я");
        var st = await Json(await Put(Admin, $"/scenarios/{sid}/steps", new[] { Step("крок", "Кнопка", "anc.btn") }));
        await Json(await Post(Admin, $"/scenarios/{sid}/publish"));
        var anchorId = st["steps"]![0]!["anchorId"]!.GetValue<string>();
        var tech = _f.As(DemoDataSeeder.Technician);

        var ok = await Json(await Post(tech, "/anchor-reports", new { anchorId, outcome = "ok", how = "testid" }));
        Assert.Equal("ok", ok["healthStatus"]!.GetValue<string>());
        Assert.Null(ok["reportId"]);

        var healed = await Json(await Post(tech, "/anchor-reports", new
        {
            anchorId, scenarioId = sid, outcome = "healed", how = "fuzzy", confidence = 0.82m, route = "/laboratory/orders",
            newStrategies = new[] { new { type = "css", value = "[data-testid=\"x-new\"]", weight = 100 } },
            newFingerprint = new { tag = "button", text = "Нова кнопка" }
        }));
        Assert.Equal("healed", healed["healthStatus"]!.GetValue<string>());
        var reportId = healed["reportId"]!.GetValue<string>();

        var health = await Json(await Get(Admin, $"/apps/{app}/anchors/health"));
        Assert.Single(health.AsArray());
        Assert.Equal(reportId, health[0]!["reports"]![0]!["id"]!.GetValue<string>());
        Assert.Contains(sid, health[0]!["scenarioIds"]!.AsArray().Select(x => x!.GetValue<string>()));

        Assert.Equal(HttpStatusCode.Forbidden, (await Post(tech, $"/anchor-reports/{reportId}/accept")).StatusCode);
        var accepted = await Json(await Post(Admin, $"/anchor-reports/{reportId}/accept"));
        Assert.Equal("ok", accepted["healthStatus"]!.GetValue<string>());
        Assert.Contains("x-new", accepted["strategies"]![0]!["value"]!.GetValue<string>());
        Assert.Empty((await Json(await Get(Admin, $"/apps/{app}/anchors/health"))).AsArray());

        var play = await Json(await Get(tech, $"/scenarios/{sid}/play"));
        Assert.Contains("x-new", play["steps"]![0]!["anchor"]!["strategies"]![0]!["value"]!.GetValue<string>());

        var updated = await Json(await Put(Admin, $"/anchors/{anchorId}", new { caption = "Кнопка (змінено)", strategies = new[] { new { type = "guide", value = "[data-guide-id=\"x\"]", weight = 100 } } }));
        Assert.Equal("Кнопка (змінено)", updated["caption"]!.GetValue<string>());
        Assert.Equal("unknown", updated["healthStatus"]!.GetValue<string>());

        var miss = await Json(await Post(tech, "/anchor-reports", new { anchorId, outcome = "missing" }));
        Assert.Equal("broken", miss["healthStatus"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(tech, "/anchor-reports", new { anchorId, outcome = "zzz" })).StatusCode);
    }

    [Fact]
    public async Task Export_import_roundtrip_is_idempotent()
    {
        var app = await CreateApp(Admin);
        var folder = await CreateFolder(Admin, app, "Розділ");
        var code = "exp." + app;
        var sid = await CreateScenario(Admin, app, "Експорт", folder, code: code);
        await Json(await Put(Admin, $"/scenarios/{sid}/variables", new[] { new { name = "v", kind = "fixed", defaultValue = "42" } }));
        await Json(await Put(Admin, $"/scenarios/{sid}/steps", new[] { Step("A", "Якір 1", "anc.1"), Step("B", "Якір 2") }));
        await Json(await Post(Admin, $"/scenarios/{sid}/publish"));

        var bundle = await Json(await Get(Admin, $"/scenarios/{sid}/export"));
        Assert.Equal(app, bundle["app"]!["code"]!.GetValue<string>());
        Assert.Equal(code, bundle["scenarios"]![0]!["code"]!.GetValue<string>());
        Assert.True(bundle["scenarios"]![0]!["publish"]!.GetValue<bool>());

        var target = NewAppCode();
        var r1 = await Json(await Post(Admin, $"/apps/{target}/import", bundle));
        Assert.Equal(1, r1["scenariosCreated"]!.GetValue<int>());
        Assert.Equal(1, r1["foldersCreated"]!.GetValue<int>());
        Assert.Equal(1, r1["scenariosPublished"]!.GetValue<int>());

        var r2 = await Json(await Post(Admin, $"/apps/{target}/import", bundle));
        Assert.Equal(0, r2["scenariosCreated"]!.GetValue<int>());
        Assert.Equal(1, r2["scenariosUpdated"]!.GetValue<int>());
        Assert.Equal(0, r2["scenariosPublished"]!.GetValue<int>());
        Assert.Equal(0, r2["foldersCreated"]!.GetValue<int>());

        var tree = await Json(await Get(Admin, $"/apps/{target}/tree"));
        Assert.Single(tree["scenarios"]!.AsArray());
        Assert.Equal(2, tree["scenarios"]![0]!["stepCount"]!.GetValue<int>());
        Assert.Equal(2, (await Json(await Get(Admin, $"/apps/{target}/anchors"))).AsArray().Count);

        var imported = tree["scenarios"]![0]!["id"]!.GetValue<string>();
        var play = await Json(await Get(Admin, $"/scenarios/{imported}/play"));
        Assert.Equal("A", play["steps"]![0]!["title"]!.GetValue<string>());
        Assert.Equal("42", play["variables"]![0]!["defaultValue"]!.GetValue<string>());

        bundle["scenarios"]![0]!["steps"]![0]!["title"] = "A (оновлено)";
        var r3 = await Json(await Post(Admin, $"/apps/{target}/import", bundle));
        Assert.Equal(1, r3["scenariosPublished"]!.GetValue<int>());
        var play3 = await Json(await Get(Admin, $"/scenarios/{imported}/play"));
        Assert.Equal(2, play3["versionNo"]!.GetValue<int>());
        Assert.Equal("A (оновлено)", play3["steps"]![0]!["title"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(_f.As(DemoDataSeeder.Doctor), $"/apps/{target}/import", bundle)).StatusCode);
    }

    [Fact]
    public async Task SoftDelete_hides_folders_and_scenarios_and_protects_non_empty_folders()
    {
        var app = await CreateApp(Admin);
        var f = await CreateFolder(Admin, app, "Папка");
        var child = await CreateFolder(Admin, app, "Дочірня", f);
        var sid = await CreateScenario(Admin, app, "У папці", child);

        Assert.Equal(HttpStatusCode.Conflict, (await Delete(Admin, $"/folders/{f}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Delete(Admin, $"/folders/{f}?cascade=true")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(Admin, $"/scenarios/{sid}")).StatusCode);
        Assert.Empty((await Json(await Get(Admin, $"/apps/{app}/tree")))["folders"]!.AsArray());

        await using var owner = new NpgsqlConnection(_f.OwnerConnectionString);
        await owner.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"SELECT count(*) FROM guide.gd_folder WHERE record_state = 4 AND id IN ('{f}', '{child}')", owner))
            Assert.Equal(2L, (long)(await cmd.ExecuteScalarAsync())!);
        await using (var cmd = new NpgsqlCommand($"SELECT record_state FROM guide.gd_scenario WHERE id = '{sid}'", owner))
            Assert.Equal(4, (int)(await cmd.ExecuteScalarAsync())!);

        var s2 = await CreateScenario(Admin, app, "Окрема");
        Assert.Equal(HttpStatusCode.NoContent, (await Delete(Admin, $"/scenarios/{s2}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(Admin, $"/scenarios/{s2}")).StatusCode);
    }

    [Fact]
    public async Task Folder_move_prevents_cycles_and_folder_update_saves()
    {
        var app = await CreateApp(Admin);
        var a = await CreateFolder(Admin, app, "A");
        var b = await CreateFolder(Admin, app, "B", a);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(Admin, $"/folders/{a}/move", new { parentId = b })).StatusCode);
        var moved = await Json(await Post(Admin, $"/folders/{b}/move", new { parentId = (string?)null, sortOrder = 5 }));
        Assert.Null(moved["parentId"]);
        Assert.Equal(5, moved["sortOrder"]!.GetValue<int>());
        var upd = await Json(await Put(Admin, $"/folders/{a}", new { caption = "A2", icon = "📁", sortOrder = 2 }));
        Assert.Equal("A2", upd["caption"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, (await Put(Admin, $"/folders/{a}", new { caption = "" })).StatusCode);
    }

    [Fact]
    public async Task Duplicate_copies_steps_and_variables_as_draft()
    {
        var app = await CreateApp(Admin);
        var sid = await CreateScenario(Admin, app, "Оригінал", code: "orig." + app);
        await Json(await Put(Admin, $"/scenarios/{sid}/steps", new[] { Step("S", "Якір", "anc.d") }));
        await Json(await Put(Admin, $"/scenarios/{sid}/variables", new[] { new { name = "x", kind = "fixed", defaultValue = "1" } }));
        await Json(await Post(Admin, $"/scenarios/{sid}/publish"));
        var copy = await Json(await Post(Admin, $"/scenarios/{sid}/duplicate"), HttpStatusCode.Created);
        Assert.Equal("Оригінал (копія)", copy["caption"]!.GetValue<string>());
        Assert.Equal("draft", copy["status"]!.GetValue<string>());
        Assert.Single(copy["steps"]!.AsArray());
        Assert.Single(copy["variables"]!.AsArray());
        Assert.NotEqual(sid, copy["id"]!.GetValue<string>());
        var upd = await Json(await Put(Admin, $"/scenarios/{copy["id"]!.GetValue<string>()}", new { caption = "Копія", status = "archived" }));
        Assert.Equal("archived", upd["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Only_lab_admin_edits_instructions_and_every_role_reads_and_plays()
    {
        var app = await CreateApp(Admin);
        var sid = await Published(Admin, app, "Для всіх");
        foreach (var id in new[] { DemoDataSeeder.Doctor, DemoDataSeeder.Technician, DemoDataSeeder.Registrar, DemoDataSeeder.Courier, DemoDataSeeder.Nurse })
        {
            var c = _f.As(id);
            Assert.Equal(HttpStatusCode.Forbidden, (await Get(c, $"/apps/{app}/tree")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Post(c, "/apps", new { code = app })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Post(c, "/scenarios", new { appCode = app, caption = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Put(c, $"/scenarios/{sid}/steps", Array.Empty<object>())).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Post(c, $"/scenarios/{sid}/publish")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Post(c, "/sets", new { appCode = app, caption = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Post(c, "/media", new { kind = "image", mime = "image/png", base64 = "AQID" })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Get(c, "/progress/me")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Get(c, $"/apps/{app}/catalog")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Get(c, $"/scenarios/{sid}/play")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Get(c, "/presentations")).StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await Get(Admin, $"/apps/{app}/tree")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _f.CreateClient().GetAsync(Base + $"/apps/{app}/catalog")).StatusCode);
    }

    [Fact]
    public async Task Role_is_taken_from_the_server_not_from_client_headers_or_query()
    {
        var app = await CreateApp(Admin);
        await Published(Admin, app, "Лише адмін", roles: new[] { "LAB_ADMIN" });
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var req = new HttpRequestMessage(HttpMethod.Get, Base + $"/apps/{app}/catalog?role=LAB_ADMIN");
        req.Headers.Add("X-MedLink-Roles", "LAB_ADMIN");
        Assert.Empty((await Json(await nurse.SendAsync(req)))["scenarios"]!.AsArray());
        var post = new HttpRequestMessage(HttpMethod.Post, Base + "/apps") { Content = JsonContent.Create(new { code = app }) };
        post.Headers.Add("X-MedLink-Roles", "LAB_ADMIN");
        Assert.Equal(HttpStatusCode.Forbidden, (await nurse.SendAsync(post)).StatusCode);
        Assert.Single((await Json(await Get(Admin, $"/apps/{app}/catalog")))["scenarios"]!.AsArray());
    }

    [Theory]
    [InlineData("/scenarios/mine")]
    [InlineData("/scenarios/mine/play")]
    [InlineData("/media/not-a-guid")]
    public async Task Malformed_id_gives_400_not_500(string url)
    {
        var res = await Get(Admin, url);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("GUID", await res.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await Get(Admin, $"/scenarios/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(Admin, "/folders/x/move", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(Admin, "/progress", new { scenarioId = "x", status = "started" })).StatusCode);
    }

    [Fact]
    public async Task Media_upload_and_safe_download()
    {
        var bytes = new byte[] { 1, 2, 3, 4 };
        var media = await Json(await Post(Admin, "/media", new { kind = "audio", mime = "audio/webm", fileName = "a.webm", base64 = Convert.ToBase64String(bytes), transcript = "привіт", durationMs = 1200 }), HttpStatusCode.Created);
        var resp = await Get(_f.As(DemoDataSeeder.Courier), "/media/" + media["id"]!.GetValue<string>());
        Assert.Equal("audio/webm", resp.Content.Headers.ContentType!.MediaType);
        Assert.Equal(bytes, await resp.Content.ReadAsByteArrayAsync());
        Assert.Equal("nosniff", resp.Headers.GetValues("X-Content-Type-Options").Single());
        var svg = await Json(await Post(Admin, "/media", new { kind = "image", mime = "image/svg+xml", fileName = "x.svg", base64 = Convert.ToBase64String(bytes) }), HttpStatusCode.Created);
        var svgResp = await Get(Admin, "/media/" + svg["id"]!.GetValue<string>());
        Assert.Equal("application/octet-stream", svgResp.Content.Headers.ContentType!.MediaType);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(Admin, "/media", new { kind = "audio", mime = "x", base64 = "***" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(Admin, "/media", new { kind = "pdf", mime = "x", base64 = "AQID" })).StatusCode);
    }

    [Fact]
    public async Task Instruction_of_a_switched_off_module_is_not_in_the_catalog_even_for_the_admin()
    {
        var app = await CreateApp(Admin);
        await Published(Admin, app, "Вестгард", module: "qc", route: "/laboratory/quality-control");
        await Published(Admin, app, "Модулі", route: "/laboratory/settings");
        await SetModule("qc", true);
        Assert.Equal(new[] { "Вестгард", "Модулі" }, Captions((await Json(await Get(Admin, $"/apps/{app}/catalog")))["scenarios"]).OrderBy(x => x).ToArray());
        try
        {
            await SetModule("qc", false);
            Assert.Equal(new[] { "Модулі" }, Captions((await Json(await Get(Admin, $"/apps/{app}/catalog")))["scenarios"]));
            Assert.Equal(new[] { "Модулі" }, Captions((await Json(await Get(_f.As(DemoDataSeeder.Doctor), $"/apps/{app}/catalog")))["scenarios"]));
        }
        finally { await SetModule("qc", true); }
        Assert.Equal(2, (await Json(await Get(Admin, $"/apps/{app}/catalog")))["scenarios"]!.AsArray().Count);
    }

    private async Task SetModule(string module, bool on) =>
        await Json(await Admin.PutAsJsonAsync("/api/v1/lab/settings/lab", new { modules = new Dictionary<string, bool> { [module] = on } }));

    [Fact]
    public async Task Tenants_see_and_change_only_their_own_instructions()
    {
        var pair = await _f.CreateTenantPairAsync(TenantValues(1), TenantValues(2));
        var a = pair.FirstClient;
        var b = pair.SecondClient;
        var app = NewAppCode();
        await CreateApp(a, app);
        await CreateApp(b, app);
        var folderA = await CreateFolder(a, app, "Розділ А");
        var sa = await Published(a, app, "Інструкція А", folderA);
        var sb = await Published(b, app, "Інструкція Б");
        var setA = (await Json(await Post(a, "/sets", new { appCode = app, caption = "Набір А", code = "set-a", items = new object[] { new { scenarioId = sa } } }), HttpStatusCode.Created))["id"]!.GetValue<string>();

        Assert.Equal(new[] { "Інструкція А" }, Captions((await Json(await Get(a, $"/apps/{app}/catalog")))["scenarios"]));
        Assert.Equal(new[] { "Інструкція Б" }, Captions((await Json(await Get(b, $"/apps/{app}/catalog")))["scenarios"]));
        Assert.Single((await Json(await Get(a, $"/apps/{app}/catalog")))["sets"]!.AsArray());
        Assert.Empty((await Json(await Get(b, $"/apps/{app}/catalog")))["sets"]!.AsArray());
        Assert.Empty((await Json(await Get(b, $"/apps/{app}/sets"))).AsArray());
        Assert.Equal(new[] { "Інструкція Б" }, Captions((await Json(await Get(b, $"/apps/{app}/tree")))["scenarios"]));
        Assert.Empty((await Json(await Get(b, $"/apps/{app}/tree")))["folders"]!.AsArray());
        Assert.Single((await Json(await Get(b, $"/apps/{app}/anchors"))).AsArray());
        Assert.Equal(HttpStatusCode.NotFound, (await Get(b, $"/apps/{NewAppCode()}/catalog")).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await Get(b, $"/scenarios/{sa}/play")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(b, $"/scenarios/{sa}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Put(b, $"/scenarios/{sa}", new { caption = "Чуже" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Delete(b, $"/scenarios/{sa}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Put(b, $"/folders/{folderA}", new { caption = "Чуже" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Put(b, $"/sets/{setA}", new { caption = "Чуже" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(b, "/progress", new { scenarioId = sa, status = "started" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(a, $"/scenarios/{sb}/play")).StatusCode);

        Assert.Equal("Інструкція А", (await Json(await Get(a, $"/scenarios/{sa}")))["caption"]!.GetValue<string>());
        Assert.Equal(pair.First.TenantId, (await Json(await Get(a, $"/scenarios/{sa}")))["tenantId"]!.GetValue<string>());

        await using var owner = new NpgsqlConnection(_f.OwnerConnectionString);
        await owner.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM guide.gd_step WHERE scenario_id = '{sb}' AND tenant_id = '{pair.Second.TenantId}'", owner);
        Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task Instruction_with_no_tenant_is_read_and_played_by_every_tenant_and_a_tenant_admin_cannot_change_it()
    {
        var pair = await _f.CreateTenantPairAsync(TenantValues(3), TenantValues(4));
        const string app = "shared-guide";
        const string appId = "0c6e3100-0000-4000-8000-000000000001", folder = "0c6e3100-0000-4000-8000-000000000002", scenario = "0c6e3100-0000-4000-8000-000000000003",
            anchorId = "0c6e3100-0000-4000-8000-000000000004", step = "0c6e3100-0000-4000-8000-000000000005", version = "0c6e3100-0000-4000-8000-000000000006",
            author = "0e6e3100-0000-4000-8000-000000000001";
        var snapshot = new JsonObject
        {
            ["id"] = scenario, ["caption"] = "Спільна інструкція", ["status"] = "published", ["versionNo"] = 1, ["publishedVersion"] = 1, ["startRoute"] = "/laboratory/orders",
            ["steps"] = new JsonArray(new JsonObject { ["id"] = step, ["anchorId"] = anchorId, ["stepType"] = "info", ["title"] = "Спільний крок", ["route"] = "/laboratory/orders" }),
            ["variables"] = new JsonArray()
        }.ToJsonString();
        await using (var owner = new NpgsqlConnection(_f.OwnerConnectionString))
        {
            await owner.OpenAsync();
            await using var insert = new NpgsqlCommand($$"""
                INSERT INTO guide.gd_app (id, code, caption, default_locale, created_by, created_on, modified_by, record_state, tenant_id)
                VALUES ('{{appId}}', '{{app}}', 'Спільна система', 'uk', '{{author}}', '2026-11-24 09:00:00', '{{author}}', 2, NULL);
                INSERT INTO guide.gd_folder (id, app_id, caption, sort_order, created_by, created_on, modified_by, record_state, tenant_id)
                VALUES ('{{folder}}', '{{appId}}', 'Спільний розділ', 0, '{{author}}', '2026-11-24 09:00:00', '{{author}}', 2, NULL);
                INSERT INTO guide.gd_anchor (id, app_id, code, caption, route_pattern, strategies, fingerprint, created_by, created_on, modified_by, record_state, tenant_id)
                VALUES ('{{anchorId}}', '{{appId}}', 'shared.anchor', 'Спільний якір', '/laboratory/orders', '[{"type":"css","value":"#shared","weight":100}]', '{"tag":"div"}', '{{author}}', '2026-11-24 09:00:00', '{{author}}', 2, NULL);
                INSERT INTO guide.gd_scenario (id, app_id, folder_id, code, caption, status, start_route, required_roles, tags, locale, sort_order, draft_version, published_version, published_on, published_by, created_by, created_on, modified_by, record_state, tenant_id)
                VALUES ('{{scenario}}', '{{appId}}', '{{folder}}', 'shared.scenario', 'Спільна інструкція', 'published', '/laboratory/orders', '[]', '[]', 'uk', 0, 1, 1, '2026-11-24 09:00:00', '{{author}}', '{{author}}', '2026-11-24 09:00:00', '{{author}}', 2, NULL);
                INSERT INTO guide.gd_step (id, scenario_id, anchor_id, sort_order, step_type, title, route, created_by, created_on, modified_by, record_state, tenant_id)
                VALUES ('{{step}}', '{{scenario}}', '{{anchorId}}', 0, 'info', 'Спільний крок', '/laboratory/orders', '{{author}}', '2026-11-24 09:00:00', '{{author}}', 2, NULL);
                INSERT INTO guide.gd_scenario_version (id, scenario_id, version_no, snapshot, published_by, published_on, tenant_id)
                VALUES ('{{version}}', '{{scenario}}', 1, @snapshot::jsonb, '{{author}}', '2026-11-24 09:00:00', NULL);
                """, owner);
            insert.Parameters.AddWithValue("snapshot", snapshot);
            await insert.ExecuteNonQueryAsync();
        }
        try
        {
            await CheckSharedInstruction(pair, app, scenario, folder, anchorId);
        }
        finally
        {
            await using var owner = new NpgsqlConnection(_f.OwnerConnectionString);
            await owner.OpenAsync();
            await using var remove = new NpgsqlCommand($"""
                DELETE FROM guide.gd_scenario WHERE id = '{scenario}';
                DELETE FROM guide.gd_anchor WHERE id = '{anchorId}';
                DELETE FROM guide.gd_folder WHERE id = '{folder}';
                DELETE FROM guide.gd_app WHERE id = '{appId}';
                """, owner);
            await remove.ExecuteNonQueryAsync();
        }
    }

    private async Task CheckSharedInstruction(TenantPair pair, string app, string scenario, string folder, string anchorId)
    {
        foreach (var (client, tenant) in new[] { (pair.FirstClient, pair.First.TenantId), (pair.SecondClient, pair.Second.TenantId) })
        {
            Assert.Equal(new[] { "Спільна інструкція" }, Captions((await Json(await Get(client, $"/apps/{app}/catalog")))["scenarios"]));
            Assert.Equal(new[] { "Спільна інструкція" }, Captions((await Json(await Get(client, $"/apps/{app}/tree")))["scenarios"]));
            var play = await Json(await Get(client, $"/scenarios/{scenario}/play"));
            Assert.Equal("Спільний крок", play["steps"]![0]!["title"]!.GetValue<string>());
            Assert.Equal("Спільний якір", play["steps"]![0]!["anchor"]!["caption"]!.GetValue<string>());
            await Json(await Post(client, "/progress", new { scenarioId = scenario, versionNo = 1, status = "completed", lastStep = 1 }));

            Assert.Equal(HttpStatusCode.NotFound, (await Put(client, $"/scenarios/{scenario}", new { caption = "Змінено тенантом" })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Post(client, $"/scenarios/{scenario}/publish")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Post(client, $"/scenarios/{scenario}/unpublish")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Delete(client, $"/scenarios/{scenario}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Put(client, $"/scenarios/{scenario}/steps", new[] { Step("Чужий крок") })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Put(client, $"/folders/{folder}", new { caption = "Змінено тенантом" })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Delete(client, $"/folders/{folder}?cascade=true")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Put(client, $"/anchors/{anchorId}", new { caption = "Змінено тенантом" })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Post(client, "/anchor-reports", new { anchorId, outcome = "ok" })).StatusCode);
            Assert.Equal("Спільна інструкція", (await Json(await Get(client, $"/scenarios/{scenario}")))["caption"]!.GetValue<string>());
        }

        await using var check = new NpgsqlConnection(_f.OwnerConnectionString);
        await check.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"SELECT string_agg(tenant_id::text, ',' ORDER BY tenant_id::text) FROM guide.gd_progress WHERE scenario_id = '{scenario}'", check))
            Assert.Equal(string.Join(',', new[] { pair.First.TenantId, pair.Second.TenantId }.OrderBy(x => x, StringComparer.Ordinal)), (string)(await cmd.ExecuteScalarAsync())!);
        await using (var cmd = new NpgsqlCommand($"SELECT caption || '|' || status || '|' || record_state || '|' || coalesce(tenant_id::text, 'null') FROM guide.gd_scenario WHERE id = '{scenario}'", check))
            Assert.Equal("Спільна інструкція|published|2|null", (string)(await cmd.ExecuteScalarAsync())!);
        await using (var cmd = new NpgsqlCommand($"SELECT count(*) FROM guide.gd_scenario_version WHERE scenario_id = '{scenario}'", check))
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
    }

    private static TestTenantValues TenantValues(int n) => new(
        $"0a6e3000-0000-4000-8000-00000000000{n}", $"Лабораторія інструкцій {n}", $"0d6e3000-0000-4000-8000-00000000000{n}", $"м. Київ, вул. Інструкцій, {n}", $"+38044300000{n}",
        $"0e6e3000-0000-4000-8000-00000000000{n}", $"test-user-guide-api-{n}", $"0f6e3000-0000-4000-8000-00000000000{n}", "Інструкційна", "Олена", "Іванівна",
        new DateTime(1990, 1, n, 0, 0, 0, DateTimeKind.Utc), "F", $"310000300{n}", $"+38050300000{n}", $"guide-api-{n}@example.com", "м. Київ", "Адміністраторка інструкцій",
        new DateTime(2021, 3, n, 0, 0, 0, DateTimeKind.Utc), "Завідувачка лабораторії", $"CERT-GUIDE-API-{n}", new Guid($"0c6e3000-0000-4000-8000-00000000000{n}"));

    [Theory]
    [InlineData("/laboratory/orders/:id", "/laboratory/orders/123", true)]
    [InlineData("/laboratory/orders", "/laboratory/orders/", true)]
    [InlineData("/laboratory/orders", "/laboratory/orders/123", false)]
    [InlineData("*", "/anything/here", true)]
    [InlineData("/a/*", "/a/b/c?x=1#h", true)]
    [InlineData(null, "/a", false)]
    public void RouteMatches_supports_params_wildcards_and_trailing_slash(string? pattern, string route, bool expected) =>
        Assert.Equal(expected, GuideService.RouteMatches(pattern, route));

    public static GuideOptions Options(LisApiFactory f) => f.Services.GetRequiredService<GuideOptions>();
}
