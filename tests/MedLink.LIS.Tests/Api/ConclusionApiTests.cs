using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.EhealthKit;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ConclusionApiTests
{
    private readonly LisApiFactory _f;
    public ConclusionApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);

    private async Task<(string OrderId, HttpClient Doc, JsonNode Cert)> ReadyAsync()
    {
        var number = "C-" + Guid.NewGuid().ToString("N")[..8];
        await _f.NewMirrorReferralAsync(number);
        var id = await _f.ReleasedOrderAsync(new { ehealthReferralNumber = number });
        var doc = Doctor;
        return (id, doc, await LoginAsync(doc));
    }

    private static async Task<string> Detail(HttpResponseMessage r) => (JsonNode.Parse(await r.Content.ReadAsStringAsync())!["detail"]?.GetValue<string>()) ?? "";

    private static string Url(string orderId, string tail = "") => $"/api/v1/lab/orders/{orderId}/ehealth/conclusion{tail}";

    private static async Task<JsonNode> PreparedDr(HttpClient doc, string orderId)
        => (await Json(await doc.PostAsync($"/api/v1/lab/orders/{orderId}/ehealth/prepare", null)))["submission"]!["package"]!["diagnostic_report"]!;

    private static string RefValue(JsonNode? n) => S(n!["identifier"]!["value"]);

    private string EhEmployee(string local)
    {
        using var scope = _f.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<EhealthIdentity>().EmployeeId(local)!;
    }

    private async Task<string> NewTemplate(string name, string text, object? extra = null)
    {
        var body = new JsonObject { ["name"] = name, ["text"] = text };
        if (extra != null) foreach (var kv in JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(extra))!.AsObject()) body[kv.Key] = kv.Value?.DeepClone();
        var r = await Admin.PostAsJsonAsync("/api/v1/lab/conclusion-templates", body);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return S((await Json(r))["id"]);
    }

    [Fact]
    public async Task Template_dictionary_crud_search_binding_and_roles()
    {
        var tag = Guid.NewGuid().ToString("N")[..6];
        var profileId = await _f.Db(db => db.Profiles.Where(p => p.Code == "PROF_BIOCHEM_BASE").Select(p => p.Id).FirstAsync());

        var id = await NewTemplate($"Біохімія норма {tag}", "Показники в межах норми.", new { profileId });
        var other = await NewTemplate($"Загальний {tag}", "Висновок без прив'язки.");
        var found = await Json(await Doctor.GetAsync($"/api/v1/lab/conclusion-templates?search={tag}"));
        Assert.Equal(2, found.AsArray().Count);
        var byName = await Json(await Doctor.GetAsync($"/api/v1/lab/conclusion-templates?search=Біохімія норма {tag}"));
        Assert.Single(byName.AsArray());
        Assert.Equal(profileId, S(byName[0]!["profileId"]));
        var ordered = await Json(await Doctor.GetAsync($"/api/v1/lab/conclusion-templates?search={tag}&profileId={profileId}"));
        Assert.Equal(id, S(ordered[0]!["id"]));
        var upd = await Json(await Admin.PutAsJsonAsync($"/api/v1/lab/conclusion-templates/{id}", new { text = "Нове значення", profileId = "" }));
        Assert.Equal("Нове значення", S(upd["text"]));
        Assert.Null(upd["profileId"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PostAsJsonAsync("/api/v1/lab/conclusion-templates", new { name = "", text = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PostAsJsonAsync("/api/v1/lab/conclusion-templates", new { name = "n", text = new string('я', 4001) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PostAsJsonAsync("/api/v1/lab/conclusion-templates", new { name = "n", text = "t", profileId = "no-such" })).StatusCode);
        var code = S((await Json(await Admin.GetAsync($"/api/v1/lab/conclusion-templates/{other}")))["code"]);
        Assert.StartsWith("CT-", code);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PostAsJsonAsync("/api/v1/lab/conclusion-templates", new { code, name = "дубль", text = "t" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync("/api/v1/lab/conclusion-templates", new { name = "n", text = "t" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).PutAsJsonAsync($"/api/v1/lab/conclusion-templates/{id}", new { name = "n" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).DeleteAsync($"/api/v1/lab/conclusion-templates/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Courier).GetAsync("/api/v1/lab/conclusion-templates")).StatusCode);
        foreach (var reader in new[] { DemoDataSeeder.Technician, DemoDataSeeder.Nurse, DemoDataSeeder.Registrar })
            Assert.Equal(2, (await Json(await _f.As(reader).GetAsync($"/api/v1/lab/conclusion-templates?search={tag}"))).AsArray().Count);
        await Json(await Admin.PutAsJsonAsync($"/api/v1/lab/conclusion-templates/{other}", new { isActive = false }));
        Assert.DoesNotContain((await Json(await Doctor.GetAsync($"/api/v1/lab/conclusion-templates?search={tag}"))).AsArray(), t => S(t!["id"]) == other);
        Assert.Contains((await Json(await Admin.GetAsync($"/api/v1/lab/conclusion-templates?search={tag}&includeInactive=true"))).AsArray(), t => S(t!["id"]) == other);
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"/api/v1/lab/conclusion-templates/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"/api/v1/lab/conclusion-templates/{id}")).StatusCode);
    }

    [Fact]
    public async Task Auto_conclusion_is_default_and_manual_text_overrides_it_in_the_report_package()
    {
        var (orderId, doc, _) = await ReadyAsync();
        var state = await Json(await doc.GetAsync(Url(orderId)));
        Assert.True(state["enabled"]!.GetValue<bool>());
        Assert.Equal("AUTO", S(state["source"]));
        Assert.Contains("Лабораторне дослідження", S(state["effectiveText"]));
        var dr0 = await PreparedDr(doc, orderId);
        Assert.Equal(S(state["autoText"]), S(dr0["conclusion"]));

        var saved = await Json(await doc.PutAsJsonAsync(Url(orderId), new { source = "MANUAL", text = "  Ознак патології не виявлено.  " }));
        Assert.Equal("MANUAL", S(saved["source"]));
        Assert.Equal("Ознак патології не виявлено.", S(saved["effectiveText"]));
        Assert.Equal("Ознак патології не виявлено.", S((await PreparedDr(doc, orderId))["conclusion"]));

        Assert.Equal(HttpStatusCode.BadRequest, (await doc.PutAsJsonAsync(Url(orderId), new { source = "MANUAL", text = "  " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await doc.PutAsJsonAsync(Url(orderId), new { source = "MANUAL", text = new string('я', 4001) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await doc.PutAsJsonAsync(Url(orderId), new { source = "WHATEVER", text = "x" })).StatusCode);

        var back = await Json(await doc.PutAsJsonAsync(Url(orderId), new { source = "AUTO" }));
        Assert.Equal("AUTO", S(back["source"]));
        Assert.Equal(S(state["autoText"]), S((await PreparedDr(doc, orderId))["conclusion"]));
        var orderNumber = await _f.Db(db => db.Orders.Where(o => o.Id == orderId).Select(o => o.OrderNumber).SingleAsync());
        Assert.True(await _f.Db(db => db.AuditLog.AsNoTracking().AnyAsync(a => a.Action == "CONCLUSION_SAVE" && a.Entity == "lab_report_conclusion" && a.Comment == orderNumber)));
    }

    [Fact]
    public async Task Template_text_goes_to_the_report_and_can_be_edited_after_insertion()
    {
        var (orderId, doc, _) = await ReadyAsync();
        var tag = Guid.NewGuid().ToString("N")[..6];
        var tpl = await NewTemplate($"Шаблон {tag}", "Біохімічні показники без відхилень.");
        var offered = await Json(await doc.GetAsync(Url(orderId)));
        Assert.Contains(offered["templates"]!.AsArray(), t => S(t!["id"]) == tpl);

        var saved = await Json(await doc.PutAsJsonAsync(Url(orderId), new { source = "TEMPLATE", templateId = tpl }));
        Assert.Equal("TEMPLATE", S(saved["source"]));
        Assert.Equal(tpl, S(saved["templateId"]));
        Assert.Equal("Біохімічні показники без відхилень.", S((await PreparedDr(doc, orderId))["conclusion"]));
        await Json(await doc.PutAsJsonAsync(Url(orderId), new { source = "TEMPLATE", templateId = tpl, text = "Біохімічні показники без відхилень. Контроль через 3 міс." }));
        Assert.EndsWith("Контроль через 3 міс.", S((await PreparedDr(doc, orderId))["conclusion"]));

        Assert.Equal(HttpStatusCode.BadRequest, (await doc.PutAsJsonAsync(Url(orderId), new { source = "TEMPLATE" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await doc.PutAsJsonAsync(Url(orderId), new { source = "TEMPLATE", templateId = "no-such" })).StatusCode);
        await Json(await Admin.PutAsJsonAsync($"/api/v1/lab/conclusion-templates/{tpl}", new { isActive = false }));
        Assert.Equal(HttpStatusCode.BadRequest, (await doc.PutAsJsonAsync(Url(orderId), new { source = "TEMPLATE", templateId = tpl })).StatusCode);
    }

    [Fact]
    public async Task Selected_indicators_are_inserted_as_name_value_unit_norm_lines()
    {
        var (orderId, doc, _) = await ReadyAsync();
        var state = await Json(await doc.GetAsync(Url(orderId)));
        var ind = state["indicators"]!.AsArray().First(i => i!["hasResult"]!.GetValue<bool>())!;
        var code = S(ind["code"]);
        Assert.StartsWith(S(ind["name"]) + ": 5", S(ind["line"]));

        var preview = await Json(await doc.PostAsJsonAsync(Url(orderId, "/indicators-text"), new { codes = new[] { code } }));
        Assert.Equal(S(ind["line"]), S(preview["text"]));
        Assert.Matches(@"\(.+\)$", S(preview["text"]));

        var saved = await Json(await doc.PutAsJsonAsync(Url(orderId), new { source = "INDICATORS", indicatorCodes = new[] { code } }));
        Assert.Equal("INDICATORS", S(saved["source"]));
        Assert.Equal(code, S(saved["indicatorCodes"]![0]));
        Assert.Equal(S(preview["text"]), S((await PreparedDr(doc, orderId))["conclusion"]));

        Assert.Equal(HttpStatusCode.BadRequest, (await doc.PutAsJsonAsync(Url(orderId), new { source = "INDICATORS", indicatorCodes = Array.Empty<string>() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await doc.PutAsJsonAsync(Url(orderId), new { source = "INDICATORS", indicatorCodes = new[] { "NO_SUCH" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await doc.PostAsJsonAsync(Url(orderId, "/indicators-text"), new { codes = new[] { "NO_SUCH" } })).StatusCode);
    }

    [Fact]
    public void Indicator_line_format_is_name_value_unit_and_norm()
    {
        LabOrderTest T(double? n, string? s, string unit, string display, double? lo = null, double? hi = null) => new()
        {
            TestName = "Глюкоза", Result = new LabTestResult { NumericValue = n, StringValue = s, Unit = unit, ReferenceDisplay = display, NormLow = lo, NormHigh = hi }
        };
        Assert.Equal("Глюкоза: 5.2 ммоль/л (3.9 - 6.1)", ConclusionService.IndicatorLine(T(5.2, null, "ммоль/л", "3.9 - 6.1")));
        Assert.Equal("Глюкоза: 5.2 ммоль/л (3.9–6.1)", ConclusionService.IndicatorLine(T(5.2, null, "ммоль/л", "", 3.9, 6.1)));
        Assert.Equal("Глюкоза: 5.2 ммоль/л (≤ 6.1)", ConclusionService.IndicatorLine(T(5.2, null, "ммоль/л", "", null, 6.1)));
        Assert.Equal("Глюкоза: позитивний", ConclusionService.IndicatorLine(T(null, "позитивний", "", "")));
    }

    [Fact]
    public async Task Performer_and_interpreter_default_to_the_signer_and_can_be_replaced_from_the_employee_directory()
    {
        var (orderId, doc, _) = await ReadyAsync();
        var signer = EhEmployee(DemoDataSeeder.Doctor);
        var tech = EhEmployee(DemoDataSeeder.Technician);
        var nurse = EhEmployee(DemoDataSeeder.Nurse);
        var admin = EhEmployee(DemoDataSeeder.Admin);
        var dr0 = await PreparedDr(doc, orderId);
        Assert.Equal(signer, RefValue(dr0["results_interpreter"]!["reference"]));
        Assert.Equal(tech, RefValue(dr0["performer"]!["reference"]));

        var state = await Json(await doc.PutAsJsonAsync(Url(orderId), new { performerEmployeeId = DemoDataSeeder.Nurse, interpreterEmployeeId = DemoDataSeeder.Admin }));
        Assert.Equal(DemoDataSeeder.Nurse, S(state["performer"]!["id"]));
        Assert.False(state["performer"]!["auto"]!.GetValue<bool>());
        Assert.Equal(DemoDataSeeder.Doctor, S(state["defaultInterpreter"]!["id"]));
        Assert.Equal("AUTO", S(state["source"]));
        var dr1 = await PreparedDr(doc, orderId);
        Assert.Equal(nurse, RefValue(dr1["performer"]!["reference"]));
        Assert.Equal(admin, RefValue(dr1["results_interpreter"]!["reference"]));
        Assert.Equal(signer, RefValue(dr1["recorded_by"]));

        await Json(await doc.PutAsJsonAsync(Url(orderId), new { performerEmployeeId = "", interpreterEmployeeId = "" }));
        var dr2 = await PreparedDr(doc, orderId);
        Assert.Equal(tech, RefValue(dr2["performer"]!["reference"]));
        Assert.Equal(signer, RefValue(dr2["results_interpreter"]!["reference"]));

        Assert.Equal(HttpStatusCode.BadRequest, (await doc.PutAsJsonAsync(Url(orderId), new { performerEmployeeId = "no-such-employee" })).StatusCode);
    }

    [Fact]
    public async Task Clinic_setting_off_leaves_only_auto_conclusion_and_profiles_keep_it_on()
    {
        var (orderId, doc, _) = await ReadyAsync();
        var initial = (await Json(await Admin.GetAsync("/api/v1/lab/settings/lab")))["conclusionTemplatesEnabled"]!.GetValue<bool>();
        try
        {
            Assert.True(initial);
            await Json(await doc.PutAsJsonAsync(Url(orderId), new { source = "MANUAL", text = "Ручний висновок." }));
            await Json(await Admin.PutAsJsonAsync("/api/v1/lab/settings/lab", new { conclusionTemplatesEnabled = false }));

            var state = await Json(await doc.GetAsync(Url(orderId)));
            Assert.False(state["enabled"]!.GetValue<bool>());
            Assert.Equal("AUTO", S(state["source"]));
            Assert.Empty(state["templates"]!.AsArray());
            var rejected = await doc.PutAsJsonAsync(Url(orderId), new { source = "MANUAL", text = "Ще один." });
            Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
            Assert.Contains("вимкнено в налаштуваннях клініки", await Detail(rejected));
            Assert.Equal(S(state["autoText"]), S((await PreparedDr(doc, orderId))["conclusion"]));
            await Json(await doc.PutAsJsonAsync(Url(orderId), new { source = "AUTO", interpreterEmployeeId = DemoDataSeeder.Admin }));

            var profiles = await Json(await Admin.GetAsync("/api/v1/lab/settings/lab/profiles"));
            foreach (var code in new[] { "HOCO", "STANDARD" })
                Assert.True(profiles.AsArray().First(p => S(p!["code"]) == code)!["rules"]!["conclusionTemplatesEnabled"]!.GetValue<bool>(), code);
        }
        finally
        {
            await Json(await Admin.PutAsJsonAsync("/api/v1/lab/settings/lab", new { conclusionTemplatesEnabled = initial }));
        }
    }

    [Fact]
    public async Task Conclusion_cannot_be_changed_after_the_report_is_sent_and_roles_are_enforced()
    {
        var (orderId, doc, cert) = await ReadyAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Registrar).PutAsJsonAsync(Url(orderId), new { source = "MANUAL", text = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).PutAsJsonAsync(Url(orderId), new { source = "MANUAL", text = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).GetAsync(Url(orderId))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync(Url(orderId, "/indicators-text"), new { codes = new[] { "GLU" } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Admin.GetAsync(Url(orderId))).StatusCode);
        await Json(await doc.PutAsJsonAsync(Url(orderId), new { source = "MANUAL", text = "Остаточний висновок." }));
        await _f.SignAndSubmitAsync(doc, orderId, cert);
        var locked = await doc.PutAsJsonAsync(Url(orderId), new { source = "MANUAL", text = "Запізніла правка." });
        Assert.Equal(HttpStatusCode.Conflict, locked.StatusCode);
        Assert.Contains("висновок змінити не можна", await Detail(locked));
        var after = await Json(await doc.GetAsync(Url(orderId)));
        Assert.True(after["locked"]!.GetValue<bool>());
        Assert.Equal("Остаточний висновок.", S(after["effectiveText"]));
    }

    [Fact]
    public async Task Templates_and_order_conclusions_stay_in_their_tenant()
    {
        var (orderId, doc, _) = await ReadyAsync();
        var tag = Guid.NewGuid().ToString("N")[..6];
        var tplA = await NewTemplate($"Тенант А {tag}", "Текст тенанта А.");
        await Json(await doc.PutAsJsonAsync(Url(orderId), new { source = "TEMPLATE", templateId = tplA }));

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        Assert.Empty((await Json(await adminB.GetAsync($"/api/v1/lab/conclusion-templates?search={tag}&includeInactive=true"))).AsArray());
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.GetAsync($"/api/v1/lab/conclusion-templates/{tplA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.PutAsJsonAsync($"/api/v1/lab/conclusion-templates/{tplA}", new { name = "чужий" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.DeleteAsync($"/api/v1/lab/conclusion-templates/{tplA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.GetAsync(Url(orderId))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.PutAsJsonAsync(Url(orderId), new { source = "MANUAL", text = "чужий" })).StatusCode);

        var tplB = await Json(await adminB.PostAsJsonAsync("/api/v1/lab/conclusion-templates", new { code = "SAME-" + tag, name = $"Тенант Б {tag}", text = "Текст тенанта Б." }));
        Assert.Equal(HttpStatusCode.Created, (await Admin.PostAsJsonAsync("/api/v1/lab/conclusion-templates", new { code = "SAME-" + tag, name = $"Тенант А2 {tag}", text = "Той самий код в іншому тенанті." })).StatusCode);
        Assert.DoesNotContain((await Json(await Doctor.GetAsync($"/api/v1/lab/conclusion-templates?search={tag}"))).AsArray(), t => S(t!["id"]) == S(tplB["id"]));
        var sameCode = "SAME-" + tag.ToUpperInvariant();
        Assert.Equal(new[] { _f.TenantId }, await _f.Db(db => db.ConclusionTemplates.AsNoTracking().Where(t => t.Code == sameCode).Select(t => t.TenantId).ToListAsync()));
        Assert.Equal(new[] { tenantB.TenantId }, await _f.Db(db => db.ConclusionTemplates.AsNoTracking().Where(t => t.Code == sameCode).Select(t => t.TenantId).ToListAsync(), tenantB.TenantId));
        var conclusionTenant = await _f.Db(db => db.ReportConclusions.AsNoTracking().Where(c => c.OrderId == orderId).Select(c => c.TenantId).SingleAsync());
        Assert.Equal(_f.TenantId, conclusionTenant);
    }
}
