// U3 (запис ролика ХОКЛ 04.12.2026): на сторінці «Простій ЛІС» навмисно вимикається мережа, а загальний банер
// «API лабораторії недоступне … дії не виконуються» суперечив офлайн-черзі сторінки. На сторінках з офлайн-чергою (meta.offlineQueue)
// без зв'язку показується стан «Офлайн-режим: дії записуються в чергу…»; на решті сторінок — як і раніше, помилка недоступності API.
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace MedLink.LIS.Tests.Ui;

public class OfflineModeBannerSpaTests
{
    private static string Src() => Path.Combine(
        typeof(OfflineModeBannerSpaTests).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "LabRoot").Value!,
        "src", "MedLink.LIS.Web", "src");

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine(new[] { Src() }.Concat(parts).ToArray()));

    [Fact]
    public void Pages_with_an_offline_queue_are_marked_in_routes()
    {
        var routes = Read("router", "laboratoryRoutes.js");
        foreach (var name in new[] { "lab-downtime", "lab-courier-scan" })
        {
            var line = routes.Split('\n').Single(l => l.Contains($"'{name}'"));
            Assert.Contains("offlineQueue: true", line);
        }
        // звичайні робочі сторінки — без офлайн-черги
        Assert.DoesNotContain("offlineQueue", routes.Split('\n').Single(l => l.Contains("'lab-dashboard'")));
    }

    [Fact]
    public void Layout_passes_the_offline_queue_flag_of_the_current_route_to_the_global_banner()
    {
        var layout = Read("layouts", "baseLayout", "BaseLayout.vue");
        Assert.Contains("<api-error-banner v-if=\"apiOffline\" offline-only :offline-queue=\"offlineQueueRoute\"", layout);
        Assert.Matches(new Regex(@"offlineQueueRoute \(\) \{[^\n]*\$route\.matched\.some\([^\n]*meta\.offlineQueue"), layout);
    }

    [Fact]
    public void Banner_shows_offline_mode_instead_of_api_unavailable_on_offline_queue_pages_and_keeps_the_outage_error_elsewhere()
    {
        var vue = Read("components", "common", "ApiErrorBanner.vue");
        Assert.Contains("offlineMode () { return this.offline && this.offlineQueue; }", vue);
        // заголовок: спочатку офлайн-режим, лише потім «API недоступне»
        Assert.Contains("offlineMode ? $t('Errors.OfflineMode.Title') : offline ? $t('Errors.ApiUnavailable.Title')", vue);
        // текст: гілка офлайн-режиму перед гілкою справжньої недоступності
        var mode = vue.IndexOf("<template v-if=\"offlineMode\">{{ $t('Errors.OfflineMode.Body') }}</template>", StringComparison.Ordinal);
        var outage = vue.IndexOf("<template v-else-if=\"offline\">", StringComparison.Ordinal);
        Assert.True(mode > 0 && outage > mode, "гілка офлайн-режиму має бути перед гілкою «API недоступне»");
        Assert.Contains("$t('Errors.Offline.Body')", vue);
        // окремий клас: рушій відео ховав саме .api-error-banner--offline
        Assert.Contains("'api-error-banner--offline-mode'", vue);
        Assert.Contains(": this.offline ? 'api-error-banner--offline'", vue);
    }

    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public void Offline_mode_texts_exist_and_do_not_say_that_actions_are_not_performed(string locale)
    {
        var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(Read("i18n", "locales", locale + ".json"))!;
        Assert.False(string.IsNullOrWhiteSpace(dict["Errors.OfflineMode.Title"]));
        var body = dict["Errors.OfflineMode.Body"];
        Assert.False(string.IsNullOrWhiteSpace(body));
        foreach (var bad in new[] { "недоступне", "не виконуються", "unavailable", "no actions" })
            Assert.DoesNotContain(bad, body, StringComparison.OrdinalIgnoreCase);
        // справжня недоступність API лишається з власним текстом
        Assert.False(string.IsNullOrWhiteSpace(dict["Errors.ApiUnavailable.Title"]));
        Assert.False(string.IsNullOrWhiteSpace(dict["Errors.Offline.Body"]));
    }

    [Fact]
    public void Dashboard_tat_widget_uses_a_rolling_24_hour_window()
    {
        var vue = Read("pages", "laboratory", "LabDashboard.vue");
        Assert.Contains("$tr('TAT за 24 год')", vue);
        Assert.DoesNotContain("$tr('TAT сьогодні')", vue);
        Assert.Contains("this.$api.tat(tatWindow())", vue);
        Assert.Contains("new Date(now - TAT_WINDOW_HOURS * 3600000).toISOString()", vue);
        Assert.Contains("const TAT_WINDOW_HOURS = 24;", vue);
        // без завершених замовлень — порожній стан, а не плитки з «—»
        Assert.Contains("v-if=\"tat && tat.completed\"", vue);
    }
}
