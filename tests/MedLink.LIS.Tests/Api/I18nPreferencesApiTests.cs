// Двомовний інтерфейс і персональні налаштування (потік i18n, ТЗ розд. 29): мова повідомлень API (FR-TND-011),
// налаштування ui.* користувача (FR-TND-012), однаковість ключів словників uk/en веб-клієнта.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Infrastructure;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class I18nPreferencesApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public I18nPreferencesApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);

    private static async Task<JsonNode> Send(HttpClient c, HttpMethod m, string url, string? lang, object? body = null)
    {
        var req = new HttpRequestMessage(m, url);
        if (lang != null) req.Headers.TryAddWithoutValidation("Accept-Language", lang);
        if (body != null) req.Content = JsonContent.Create(body);
        var r = await c.SendAsync(req);
        return JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
    }

    // ------------------------------------------------------------------ FR-TND-011: мова повідомлень API
    [Theory, Trait("TZ", "FR-TND-011")]
    [InlineData(null, "uk")]
    [InlineData("", "uk")]
    [InlineData("uk", "uk")]
    [InlineData("uk-UA,uk;q=0.9", "uk")]
    [InlineData("en", "en")]
    [InlineData("en-US,en;q=0.9,uk;q=0.8", "en")]
    [InlineData("uk;q=0.4,en;q=0.9", "en")]
    [InlineData("de,fr", "uk")]
    public void Accept_language_is_resolved_to_uk_or_en(string? header, string expected)
        => Assert.Equal(expected, ApiMessages.ResolveLanguage(header));

    [Fact, Trait("TZ", "FR-TND-011")]
    public async Task Error_text_follows_accept_language_and_keeps_ukrainian_original()
    {
        var missing = $"{Base}/orders/{Guid.NewGuid()}";

        var uk = await Send(Admin, HttpMethod.Get, missing, null);
        Assert.Equal("Не знайдено", (string)uk["title"]!);
        Assert.Contains("не знайдено", (string)uk["detail"]!);
        Assert.Equal("uk", (string)uk["lang"]!);
        Assert.Null(uk["detailUk"]);

        var en = await Send(Admin, HttpMethod.Get, missing, "en");
        Assert.Equal("Not found", (string)en["title"]!);
        Assert.StartsWith("Order with id", (string)en["detail"]!);
        Assert.EndsWith("not found", (string)en["detail"]!);
        Assert.Equal("en", (string)en["lang"]!);
        Assert.Equal("Не знайдено", (string)en["titleUk"]!);          // український оригінал для техперсоналу
        Assert.Contains("не знайдено", (string)en["detailUk"]!);
    }

    [Fact, Trait("TZ", "FR-TND-011")]
    public async Task Validation_errors_are_translated_including_field_errors()
    {
        var uk = await Send(Admin, HttpMethod.Put, $"{Base}/me/preferences/Bad Key!", "uk", new { });
        Assert.Equal("Помилка валідації", (string)uk["title"]!);
        Assert.Contains("Ключ налаштування", (string)uk["errors"]!["key"]![0]!);

        var en = await Send(Admin, HttpMethod.Put, $"{Base}/me/preferences/Bad Key!", "en-US,en;q=0.9", new { });
        Assert.Equal("Validation error", (string)en["title"]!);
        Assert.StartsWith("Preference key", (string)en["detail"]!);
        Assert.StartsWith("Preference key", (string)en["errors"]!["key"]![0]!);
        Assert.StartsWith("Ключ налаштування", (string)en["detailUk"]!);
    }

    [Fact, Trait("TZ", "FR-TND-011")]
    public void Untranslated_messages_stay_ukrainian_and_known_ones_translate()
    {
        Assert.Null(ApiMessages.TranslateEn("Якесь повідомлення без перекладу"));
        Assert.Equal("Analyzer not found", ApiMessages.TranslateEn("Аналізатор не знайдено"));
        Assert.Equal("Patient with id 'x1' not found", ApiMessages.TranslateEn("Пацієнт з ідентифікатором 'x1' не знайдено"));
        Assert.Equal("Required field \"name\" is empty", ApiMessages.TranslateEn("Обов'язкове поле «name» не заповнено"));
    }

    // ------------------------------------------------------------------ FR-TND-012: налаштування ui.*
    [Fact, Trait("TZ", "FR-TND-012")]
    public async Task Ui_preferences_roundtrip_per_user_with_validation()
    {
        var sets = new (string key, string value)[]
        {
            ("ui.locale", "en"), ("ui.reportlang", "both"), ("ui.theme", "dark"),
            ("ui.fontsize", "large"), ("ui.density", "compact"), ("ui.startpage", "lab-orders"),
        };
        foreach (var (key, value) in sets)
        {
            var put = await Json(await Tech.PutAsJsonAsync($"{Base}/me/preferences/{key}", value));
            Assert.Equal(value, (string)put["value"]!);
        }

        var mine = (await Json(await Tech.GetAsync($"{Base}/me/preferences?prefix=ui."))).AsObject();
        foreach (var (key, value) in sets) Assert.Equal(value, (string)mine[key]!);

        // інший користувач не бачить чужих налаштувань («з іншого ПК» = той самий співробітник бачить ті самі)
        Assert.Null((await Json(await Doctor.GetAsync($"{Base}/me/preferences/ui.locale")))["value"]);
        Assert.Equal("en", (string)(await Json(await _f.As(DemoDataSeeder.Technician).GetAsync($"{Base}/me/preferences/ui.locale")))["value"]!);

        // недопустимі значення відхиляються
        await Problem(await Tech.PutAsJsonAsync($"{Base}/me/preferences/ui.locale", "de"), HttpStatusCode.BadRequest);
        await Problem(await Tech.PutAsJsonAsync($"{Base}/me/preferences/ui.theme", "neon"), HttpStatusCode.BadRequest);
        await Problem(await Tech.PutAsJsonAsync($"{Base}/me/preferences/ui.density", new { x = 1 }), HttpStatusCode.BadRequest);
        await Problem(await Tech.PutAsJsonAsync($"{Base}/me/preferences/ui.startpage", "bad page!"), HttpStatusCode.BadRequest);
        Assert.Equal("en", (string)(await Json(await Tech.GetAsync($"{Base}/me/preferences/ui.locale")))["value"]!);

        foreach (var (key, _) in sets) await Tech.DeleteAsync($"{Base}/me/preferences/{key}");
        Assert.Null((await Json(await Tech.GetAsync($"{Base}/me/preferences/ui.locale")))["value"]);
    }

    [Fact, Trait("TZ", "FR-TND-012")]
    public async Task Screen_preferences_such_as_columns_and_saved_filters_are_stored_per_user()
    {
        const string key = "table.workstation.columns";
        var cols = new { visible = new[] { "patient", "test", "flag" }, order = new[] { "flag", "patient", "test" }, widths = new { patient = 180 } };
        await Json(await Tech.PutAsJsonAsync($"{Base}/me/preferences/{key}", cols));
        var got = await Json(await Tech.GetAsync($"{Base}/me/preferences/{key}"));
        Assert.Equal("flag", (string)got["value"]!["order"]![0]!);
        Assert.Equal(180, (int)got["value"]!["widths"]!["patient"]!);
        Assert.Null((await Json(await Doctor.GetAsync($"{Base}/me/preferences/{key}")))["value"]);
        await Tech.DeleteAsync($"{Base}/me/preferences/{key}");
    }

    // ------------------------------------------------------------------ словники веб-клієнта uk/en
    private static string DictDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "src", "MedLink.LIS.Web", "src", "i18n");
            if (Directory.Exists(p)) return p;
        }
        throw new DirectoryNotFoundException("Не знайдено src/MedLink.LIS.Web/src/i18n");
    }

    private static Dictionary<string, string> Dict(string lang) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(DictDir(), lang + ".json")))!.AsObject().ToDictionary(kv => kv.Key, kv => (string)kv.Value!);

    /// <summary>Каталог ключів $t (locales/{lang}.json, модель ML-7441).</summary>
    private static Dictionary<string, string> Keys(string lang) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(DictDir(), "locales", lang + ".json")))!.AsObject().ToDictionary(kv => kv.Key, kv => (string)kv.Value!);

    /// <summary>Усе, що бачить інтерфейс: словник перекладу за текстом і каталог ключів.</summary>
    private static Dictionary<string, string> AllTexts(string lang)
    {
        var all = Dict(lang);
        foreach (var (k, v) in Keys(lang)) all[k] = v;
        return all;
    }

    [Fact, Trait("TZ", "FR-TND-011")]
    public void Key_catalogs_have_identical_keys_and_placeholders()
    {
        var uk = Keys("uk"); var en = Keys("en");
        Assert.Empty(uk.Keys.Except(en.Keys));
        Assert.Empty(en.Keys.Except(uk.Keys));
        foreach (var (k, u) in uk)
        {
            Assert.False(string.IsNullOrWhiteSpace(en[k]), $"порожній англійський текст {k}");
            var ph = new Func<string, string[]>(s => Regex.Matches(s, @"\{\w+\}").Select(m => m.Value).OrderBy(x => x).ToArray());
            Assert.Equal(ph(u), ph(en[k]));
        }
        // ключ живе в одному каталозі: або locales (виклик $t), або словник перекладу за текстом
        Assert.Empty(uk.Keys.Intersect(Dict("uk").Keys));
    }

    [Fact, Trait("TZ", "FR-TND-011")]
    public void Web_dictionaries_have_identical_keys_and_placeholders()
    {
        var uk = Dict("uk"); var en = Dict("en");
        Assert.Empty(uk.Keys.Except(en.Keys));
        Assert.Empty(en.Keys.Except(uk.Keys));
        Assert.True(uk.Count >= 200, "словник має покривати меню, шапку, статуси і налаштування");
        foreach (var (k, u) in uk)
        {
            Assert.False(string.IsNullOrWhiteSpace(u), $"порожній український текст {k}");
            Assert.False(string.IsNullOrWhiteSpace(en[k]), $"порожній англійський текст {k}");
            var ph = new Func<string, string[]>(s => Regex.Matches(s, @"\{\w+\}").Select(m => m.Value).OrderBy(x => x).ToArray());
            Assert.Equal(ph(u), ph(en[k]));
        }
        // українські тексти унікальні — зворотний пошук $tr(текст) однозначний
        Assert.Equal(uk.Count, uk.Values.Distinct().Count());
    }

    [Fact, Trait("TZ", "FR-TND-011")]
    public void Web_dictionaries_cover_every_menu_item_and_ui_enum()
    {
        var uk = AllTexts("uk");
        var drawer = File.ReadAllText(Path.Combine(DictDir(), "..", "components", "baseElements", "menuDrawer.vue"));
        var labels = Regex.Matches(drawer, @"\{ name: '[\w-]+', label: (?:_tr\()?""?'?([^'""]+?)['""]?\)?, icon:").Select(m => m.Groups[1].Value).ToList();
        Assert.True(labels.Count >= 75, $"знайдено лише {labels.Count} пунктів меню");
        var values = uk.Values.ToHashSet();
        Assert.Empty(labels.Where(l => !values.Contains(l.Replace("\\'", "'"))));
        foreach (var title in new[] { "Процеси", "Патоморфологія", "Цитологія", "Довідники", "Інтеграції", "Адміністрування", "Допомога" })
            Assert.Contains(title, values);
        // усі значення переліків налаштувань інтерфейсу мають підписи
        foreach (var v in new[] { "settings.themeLight", "settings.themeDark", "settings.themeContrast", "settings.fontSmall", "settings.fontMedium", "settings.fontLarge", "settings.densityCompact", "settings.densityNormal", "settings.densityComfortable", "settings.reportBoth", "settings.reportEn" })
            Assert.True(uk.ContainsKey(v), v);
    }
}
