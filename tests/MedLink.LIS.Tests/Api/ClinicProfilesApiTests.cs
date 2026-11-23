using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ClinicProfilesApiTests
{
    private const string SettingsUrl = "/api/v1/lab/settings/lab";
    private const string ProfilesUrl = "/api/v1/lab/settings/lab/profiles";
    private const string ApplyAuditUrl = "/api/v1/lab/audit?entity=lab_settings&action=APPLY_PROFILE";
    private static readonly string[] ModulesOffInHoco = { "qc", "reagents", "biobank", "microbiology", "preanalytics", "pathology_ext", "finance", "queue", "doctorPortal", "clinicPortal" };
    private readonly LisApiFactory _f;
    public ClinicProfilesApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Problem(HttpResponseMessage r, HttpStatusCode status)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();

    [Fact]
    public async Task Hoco_profile_is_applied_in_one_action_by_the_lab_admin_only_and_stays_in_its_tenant()
    {
        var seededAdmin = _f.As(DemoDataSeeder.Admin);
        var tech = _f.As(DemoDataSeeder.Technician);
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var admin = await _f.AsAsync(await _f.CreateTenantAsync());
        var seededBefore = await Json(await seededAdmin.GetAsync(SettingsUrl));

        var profiles = (await Json(await admin.GetAsync(ProfilesUrl))).AsArray();
        var hoco = Assert.Single(profiles, p => S(p!["code"]) == "HOCO")!;
        Assert.Equal("ХОЦО", S(hoco["caption"]));
        Assert.Equal(30, hoco["rules"]!["resultAcceptWindowDays"]!.GetValue<int>());
        Assert.False(hoco["rules"]!["preprintedBarcodes"]!.GetValue<bool>());
        Assert.Equal("Повний процес", S(Assert.Single(profiles, p => S(p!["code"]) == "STANDARD")!["caption"]));
        await Problem(await tech.GetAsync(ProfilesUrl), HttpStatusCode.Forbidden);
        await Problem(await doctor.PostAsync($"{ProfilesUrl}/HOCO/apply", null), HttpStatusCode.Forbidden);
        await Problem(await admin.PostAsync($"{ProfilesUrl}/NOPE/apply", null), HttpStatusCode.NotFound);

        var applied = await Json(await admin.PostAsync($"{ProfilesUrl}/hoco/apply", null));
        Assert.Equal("HOCO", S(applied["clinicProfile"]));
        Assert.Equal(30, applied["resultAcceptWindowDays"]!.GetValue<int>());
        Assert.True(applied["lockClosedOrders"]!.GetValue<bool>());
        Assert.False(applied["requireDoctorVerification"]!.GetValue<bool>());
        Assert.False(applied["moduleQc"]!.GetValue<bool>());
        Assert.False(applied["reagentWriteOff"]!.GetValue<bool>());
        Assert.False(applied["progressiveRelease"]!.GetValue<bool>());
        Assert.Equal("TUBE_UNIQUE", S(applied["identificationScheme"]));
        Assert.False(applied["preprintedBarcodes"]!.GetValue<bool>());
        Assert.False(string.IsNullOrWhiteSpace(S(applied["name"])));

        var clinic = (await Json(await admin.GetAsync("/api/v1/lab/context/me")))["clinic"]!;
        Assert.False(clinic["requireDoctorVerification"]!.GetValue<bool>());
        Assert.True(clinic["lockClosedOrders"]!.GetValue<bool>());
        Assert.Equal(30, clinic["resultAcceptWindowDays"]!.GetValue<int>());
        Assert.Equal("HOCO", S(clinic["clinicProfile"]));
        var modules = clinic["modules"]!;
        Assert.All(ModulesOffInHoco, m => Assert.False(modules[m]!.GetValue<bool>(), m));
        Assert.True(modules["blood_group_journal"]!.GetValue<bool>());
        Assert.Contains((await Json(await admin.GetAsync(ApplyAuditUrl)))["items"]!.AsArray(), a => (a!["comment"]?.GetValue<string>() ?? "").Contains("ХОЦО"));

        var standard = await Json(await admin.PostAsync($"{ProfilesUrl}/STANDARD/apply", null));
        Assert.Equal("STANDARD", S(standard["clinicProfile"]));
        Assert.Equal(0, standard["resultAcceptWindowDays"]!.GetValue<int>());
        Assert.False(standard["lockClosedOrders"]!.GetValue<bool>());
        Assert.True(standard["requireDoctorVerification"]!.GetValue<bool>());
        Assert.True(standard["moduleFinance"]!.GetValue<bool>());

        var seededAfter = await Json(await seededAdmin.GetAsync(SettingsUrl));
        Assert.Equal(seededBefore["clinicProfile"]?.ToJsonString(), seededAfter["clinicProfile"]?.ToJsonString());
        Assert.Equal(seededBefore["resultAcceptWindowDays"]!.GetValue<int>(), seededAfter["resultAcceptWindowDays"]!.GetValue<int>());
        Assert.Equal(seededBefore["requireDoctorVerification"]!.GetValue<bool>(), seededAfter["requireDoctorVerification"]!.GetValue<bool>());
        Assert.Equal(seededBefore["moduleQc"]!.GetValue<bool>(), seededAfter["moduleQc"]!.GetValue<bool>());
        Assert.Empty((await Json(await seededAdmin.GetAsync(ApplyAuditUrl)))["items"]!.AsArray());
    }
}
