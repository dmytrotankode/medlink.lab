using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;

namespace MedLink.LIS.Tests.Api;

/// <summary>T-542: завідувач лабораторії бачить «Аналізатори та коннектори» і «Налаштування лабораторії», але нічого там не змінює.
/// Перегляд — окремі операції AnalyzersRead і LabSettingsRead, зміни лишаються під старими операціями.</summary>
[Collection("api")]
public class LabHeadReadRightsTests
{
    private const string Lab = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public LabHeadReadRightsTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task Refused(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == HttpStatusCode.Forbidden, $"Очікувано 403, отримано {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
    }

    private static async Task NotRefused(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode != HttpStatusCode.Forbidden, $"Не очікувано 403: {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
    }

    private static string Root() =>
        typeof(LabHeadReadRightsTests).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "LabRoot").Value!;

    [Fact]
    public void Seed_gives_the_view_rights_to_the_head_and_keeps_the_change_rights_with_the_admin()
    {
        var security = RightsSeedHelper.Security;
        Assert.Equal(new[] { LabRoles.Admin, LabRoles.Doctor, LabRoles.LabHead }.OrderBy(r => r), security.OperationRoles[nameof(ApplicationOperations.AnalyzersRead)].OrderBy(r => r));
        Assert.Equal(new[] { LabRoles.Admin, LabRoles.LabHead }.OrderBy(r => r), security.OperationRoles[nameof(ApplicationOperations.LabSettingsRead)].OrderBy(r => r));

        var head = security.OperationsOf(LabRoles.LabHead).ToHashSet();
        foreach (var change in new[]
        {
            nameof(ApplicationOperations.AnalyzerCreate), nameof(ApplicationOperations.AnalyzerUpdate), nameof(ApplicationOperations.AnalyzerDelete),
            nameof(ApplicationOperations.ConnectorCreate), nameof(ApplicationOperations.ConnectorEdit), nameof(ApplicationOperations.ConnectorDisable),
            nameof(ApplicationOperations.ConnectorDelete), nameof(ApplicationOperations.ConnectorRotateKey),
            nameof(ApplicationOperations.LabSettingsUpdate), nameof(ApplicationOperations.NumeratorUpdate), nameof(ApplicationOperations.ClinicProfileApply)
        })
            Assert.DoesNotContain(change, head);
        Assert.DoesNotContain(nameof(ApplicationOperations.LabSettingsRead), security.OperationsOf(LabRoles.Doctor));
        Assert.Equal("analyzers.read", PermissionCatalog.CodeByOperation[nameof(ApplicationOperations.AnalyzersRead)]);
        Assert.Equal("tenant.settings.read", PermissionCatalog.CodeByOperation[nameof(ApplicationOperations.LabSettingsRead)]);
    }

    [Fact]
    public async Task The_head_reads_analyzers_connectors_and_settings_but_every_change_is_refused()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var connector = await Json(await admin.PostAsJsonAsync($"{Lab}/connectors", new { name = "Перегляд завідувача-" + Guid.NewGuid().ToString("N")[..5] }));
        var connectorId = connector["id"]!.GetValue<string>();
        try
        {
            var analyzer = (await Json(await admin.GetAsync($"{Lab}/analyzers"))).AsArray().First()!;
            var analyzerId = analyzer["id"]!.GetValue<string>();
            var head = await _f.AsNewEmployeeAsync(LabRoles.LabHead);

            await Json(await head.GetAsync($"{Lab}/analyzers"));
            await Json(await head.GetAsync($"{Lab}/connectors"));
            var card = await Json(await head.GetAsync($"{Lab}/connectors/{connectorId}"));
            Assert.Null(card["installKey"]);
            Assert.Null(card["setupCommand"]);
            await Json(await head.GetAsync($"{Lab}/connectors/{connectorId}/logs"));
            await NotRefused(await head.PostAsJsonAsync($"{Lab}/analyzers/{analyzerId}/simulate", new { rawMessage = "H|\\^&|||X\rL|1|N\r" }));
            await NotRefused(await head.GetAsync($"{Lab}/analyzers/{analyzerId}/order-preview/00000000"));
            await Json(await head.GetAsync($"{Lab}/settings/lab"));
            await Json(await head.GetAsync($"{Lab}/settings/numerators"));
            await Json(await head.GetAsync($"{Lab}/settings/lab/profiles"));

            await Refused(await head.PostAsJsonAsync($"{Lab}/analyzers", new { }));
            await Refused(await head.PutAsJsonAsync($"{Lab}/analyzers/{analyzerId}", new { }));
            await Refused(await head.DeleteAsync($"{Lab}/analyzers/{analyzerId}"));
            await Refused(await head.PostAsJsonAsync($"{Lab}/connectors", new { name = "Без права" }));
            await Refused(await head.PutAsJsonAsync($"{Lab}/connectors/{connectorId}", new { name = "Без права" }));
            await Refused(await head.PostAsync($"{Lab}/connectors/{connectorId}/disable", null));
            await Refused(await head.DeleteAsync($"{Lab}/connectors/{connectorId}"));
            await Refused(await head.GetAsync($"{Lab}/connectors/{connectorId}/download")); // архів містить ключ інсталяції
            await Refused(await head.GetAsync($"{Lab}/connector-installers"));
            await Refused(await head.PutAsJsonAsync($"{Lab}/settings/lab", new { }));
            await Refused(await head.PutAsJsonAsync($"{Lab}/settings/numerators/lab_batch_code", new { mask = "X-{000}" }));
            await Refused(await head.PostAsync($"{Lab}/settings/lab/profiles/STANDARD/apply", null));

            var doctor = _f.As(DemoDataSeeder.Doctor);
            await Json(await doctor.GetAsync($"{Lab}/connectors/{connectorId}"));
            await Refused(await doctor.GetAsync($"{Lab}/settings/numerators"));
            await Refused(await doctor.PutAsJsonAsync($"{Lab}/analyzers/{analyzerId}", new { }));

            var technician = _f.As(DemoDataSeeder.Technician);
            await Json(await technician.GetAsync($"{Lab}/analyzers"));
            await Json(await technician.GetAsync($"{Lab}/connectors"));
            await Json(await technician.GetAsync($"{Lab}/settings/lab"));
            await Refused(await technician.GetAsync($"{Lab}/connectors/{connectorId}"));
            await Refused(await technician.GetAsync($"{Lab}/connectors/{connectorId}/logs"));
            await Refused(await technician.GetAsync($"{Lab}/connectors/{connectorId}/download"));
            await Refused(await technician.PostAsJsonAsync($"{Lab}/analyzers/{analyzerId}/simulate", new { rawMessage = "H|\\^&|||X\rL|1|N\r" }));
            await Refused(await technician.GetAsync($"{Lab}/settings/numerators"));
            await Refused(await technician.GetAsync($"{Lab}/settings/lab/profiles"));

            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"{Lab}/connectors/{connectorId}/download")).StatusCode);
        }
        finally
        {
            await admin.DeleteAsync($"{Lab}/connectors/{connectorId}");
        }
    }

    [Fact]
    public void Menu_opens_both_pages_by_the_view_right_and_the_pages_hide_change_buttons()
    {
        var web = Path.Combine(Root(), "src", "MedLink.LIS.Web", "src");
        var access = File.ReadAllText(Path.Combine(web, "utils", "menuAccess.js"));
        Assert.Contains("'lab-analyzers': ['AnalyzersRead',", access);
        Assert.Contains("'lab-admin-settings': ['LabSettingsRead', 'LabSettingsUpdate']", access);

        var analyzers = File.ReadAllText(Path.Combine(web, "pages", "laboratory", "analyzers", "AnalyzersPage.vue"));
        foreach (var testId in new[] { "installersOpen", "connectorCreate", "analyzerCreate" })
            Assert.Matches($"<q-btn v-if=\"can\\.\\w+\"[^>]*data-testid=\"{testId}\"", analyzers);
        Assert.DoesNotContain("noRightHint", analyzers);
        Assert.DoesNotContain(":disable=\"!can.", analyzers);

        var settings = File.ReadAllText(Path.Combine(web, "pages", "admin", "LabSettings.vue"));
        Assert.Matches("<q-btn v-if=\"can\\.edit\"[^>]*data-testid=\"settingsSave\"", settings);
        Assert.Contains(":inert=\"!can.edit\"", settings);
        Assert.Contains("v-if=\"can.numerators\"", settings);
        Assert.Contains("v-if=\"can.applyProfile\"", settings);
    }
}
