using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SecurityProfile = Core.Security.Models.Profile;
using SecurityUserProfile = Core.Security.Models.UserProfile;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ReferenceDictionariesApiTests
{
    private const string Dict = "/api/v1/lab/dictionaries";
    private const string Lab = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public ReferenceDictionariesApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Technician => _f.As(DemoDataSeeder.Technician);

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static readonly System.Text.Json.JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static async Task<string> Problem(HttpResponseMessage r, HttpStatusCode expected)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == expected, $"Очікувано {(int)expected}, отримано {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return string.IsNullOrWhiteSpace(text) ? "" : JsonNode.Parse(text)!.ToJsonString(Relaxed);
    }

    private static async Task Denied(HttpResponseMessage r, string operationName)
    {
        await Problem(r, HttpStatusCode.Forbidden);
        var detail = (await r.Content.ReadFromJsonAsync<JsonNode>())!["detail"]!.GetValue<string>();
        Assert.Contains("«" + ApplicationOperations.GetDeclaredOperations().Single(o => o.OperationName == operationName).OperationCaption + "»", detail);
    }

    private static string Text(JsonNode node) => node.ToJsonString(Relaxed);

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static List<JsonNode> Items(JsonNode page) => page["items"]!.AsArray().Select(x => x!).ToList();

    private async Task<HttpClient> SecondTenantAsync()
    {
        var admin = await _f.AsAsync(await _f.CreateTenantAsync());
        await Json(await admin.PostAsJsonAsync($"{Lab}/payers", new { code = "PATIENT", name = "Пацієнт, тенант довідників", kind = "PATIENT", isActive = true }));
        return admin;
    }

    private static async Task<int> BiomaterialIdAsync(HttpClient admin) =>
        (await Json(await admin.GetAsync($"{Dict}/biomaterials?pageSize=1")))["items"]![0]!["id"]!.GetValue<int>();

    private static async Task<JsonNode> CreateTestAsync(HttpClient admin, string code, object extra)
    {
        var body = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(extra))!.AsObject();
        body["code"] = code;
        body["name"] ??= "Показник " + code;
        body["biomaterialTypeId"] = await BiomaterialIdAsync(admin);
        body["tubeTypeId"] = (await Json(await admin.GetAsync($"{Dict}/tube-types?pageSize=1")))["items"]![0]!["id"]!.GetValue<int>();
        body["category"] = "BIOCHEM";
        body["price"] = 100.0;
        body["labSectionId"] ??= await LabFlow.SectionIdAsync(admin); // FR-SEC-002
        return await Json(await admin.PostAsJsonAsync($"{Dict}/tests", body));
    }

    private static async Task<JsonNode> OrderAsync(HttpClient client, string testCode, string lastName)
    {
        var patient = await Json(await client.PostAsJsonAsync($"{Lab}/patients", new { lastName, firstName = "Довідник", birthDate = "1981-04-12", gender = "F" }));
        return await Json(await client.PostAsJsonAsync($"{Lab}/orders", new { patientId = S(patient["id"]), testIds = new[] { testCode } }));
    }

    private static async Task<string> CollectedBarcodeAsync(HttpClient client, string testCode, string lastName)
    {
        var order = await OrderAsync(client, testCode, lastName);
        var barcode = S(order["samples"]![0]!["barcode"]);
        await Json(await client.PostAsJsonAsync($"{Lab}/samples/{barcode}/collect", new { checklist = new { idVerified = true, fasting = true, orderOfDraw = true, mixing = true }, volumeMl = 4.0 }));
        return barcode;
    }

    private async Task<T> InTenantAsync<T>(string tenantId, Func<LisDbContext, Task<T>> read)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, () => read(db));
    }

    private async Task<(HttpClient Client, string Caption)> ProfileWithoutRightsAsync()
    {
        var identity = "test-user-" + Guid.NewGuid().ToString("N");
        var employeeId = Guid.NewGuid().ToString();
        var caption = "Без прав довідників " + Guid.NewGuid().ToString("N")[..6];
        var profileId = Guid.NewGuid();
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            using var tenantScope = TestTenantScope.Enter(db, _f.TenantId);
            var template = await db.Employees.AsNoTracking().FirstAsync(e => e.Id == DemoDataSeeder.Registrar);
            var person = new MedLink.LIS.Api.Data.Entities.CmnPerson { Id = Guid.NewGuid().ToString(), LastName = "Безправний", Name = "Тест", UserId = identity };
            db.Persons.Add(person);
            db.Employees.Add(new MedLink.LIS.Api.Data.Entities.OrgEmployee
            {
                Id = employeeId, PersonId = person.Id, Caption = "Безправний Тест", TenantId = template.TenantId, DepartmentId = template.DepartmentId, PositionTypeIds = template.PositionTypeIds.ToList(),
                Membership = new MedLink.LIS.Api.Data.Entities.IdMembership { Id = employeeId, TenantId = template.TenantId, UserId = person.Id, RoleIds = new List<Guid> { Guid.Parse("00000000-0000-4000-8000-00000000d001") } }
            });
            db.SecurityProfiles!.Add(new SecurityProfile { Id = profileId, Caption = caption, IsActive = true });
            db.UserProfiles!.Add(new SecurityUserProfile { Id = Guid.NewGuid(), UserId = Guid.Parse(employeeId), ProfileId = profileId });
            await db.SaveChangesAsync();
        }
        var c = _f.AsIdentity(identity);
        await Json(await c.PostAsJsonAsync("/api/account/authenticate/", new { profileId, userId = employeeId }));
        return (c, caption);
    }

    [Fact]
    public async Task Units_link_tests_and_layers_convert_values_and_stay_in_their_tenant()
    {
        var second = await SecondTenantAsync();

        var mmol = await Json(await Admin.PostAsJsonAsync($"{Dict}/units", new { code = "u21_mmol", name = "u21-ммоль/л", fullName = "Мілімоль на літр", dimension = "CONC_SUBSTANCE", systemKind = "SI" }));
        Assert.Equal("U21_MMOL", S(mmol["code"]));
        var mmolId = mmol["id"]!.GetValue<int>();
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/units", new { code = "U21_MMOL", name = "u21-інша" }), HttpStatusCode.Conflict);
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/units", new { code = "U21_OTHER", name = "u21-ммоль/л" }), HttpStatusCode.Conflict);
        var mgdl = await Json(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Dict}/units", new { code = "U21_MGDL", name = "u21-мг/дл", dimension = "CONC_MASS", systemKind = "TRADITIONAL" }));
        var mgdlId = mgdl["id"]!.GetValue<int>();
        await Denied(await Technician.PostAsJsonAsync($"{Dict}/units", new { code = "U21_DENIED", name = "u21-заборонена" }), nameof(ApplicationOperations.DictionaryEntryCreate));

        var test = await CreateTestAsync(Admin, "U21GLU", new { unitId = mmolId });
        Assert.Equal("u21-ммоль/л", S(test["unit"]));
        Assert.Equal(mmolId, test["unitId"]!.GetValue<int>());

        var renamed = await Json(await Admin.PutAsJsonAsync($"{Dict}/tests/U21GLU", new { unit = "u21-умовн.од." }));
        Assert.Equal("u21-умовн.од.", S(renamed["unit"]));
        var customId = renamed["unitId"]!.GetValue<int>();
        Assert.NotEqual(mmolId, customId);
        var custom = Items(await Json(await Admin.GetAsync($"{Dict}/units?pageSize=500"))).Single(u => S(u["name"]) == "u21-умовн.од.");
        Assert.StartsWith("CUSTOM_", S(custom["code"]));
        Assert.Equal(customId, custom["id"]!.GetValue<int>());
        var back = await Json(await Admin.PutAsJsonAsync($"{Dict}/tests/U21GLU", new { unitId = mmolId }));
        Assert.Equal("u21-ммоль/л", S(back["unit"]));

        var inherited = await Json(await Admin.PostAsJsonAsync($"{Lab}/norms/combinations", new { testCode = "U21GLU", layerType = "BASELINE", normLow = 3.3, normHigh = 5.5 }));
        Assert.Equal(mmolId, inherited["unitId"]!.GetValue<int>());
        Assert.Equal("u21-ммоль/л", S(inherited["unit"]));
        var own = await Json(await Admin.PostAsJsonAsync($"{Lab}/norms/combinations", new { testCode = "U21GLU", layerType = "DEMOGRAPHIC", gender = "F", isGender = true, normLow = 60, normHigh = 100, unit = "u21-мг/дл" }));
        Assert.Equal(mgdlId, own["unitId"]!.GetValue<int>());

        var rule = await Json(await Admin.PostAsJsonAsync($"{Dict}/unit-conversions", new { testCode = "U21GLU", fromUnitId = mgdlId, toUnitId = mmolId, factor = 0.0555, note = "u21 глюкоза" }));
        Assert.NotNull(rule["id"]);
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/unit-conversions", new { testCode = "U21GLU", fromUnitId = mgdlId, toUnitId = mmolId, factor = 0.0555 }), HttpStatusCode.Conflict);
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/unit-conversions", new { testCode = "U21GLU", fromUnitId = mgdlId, toUnitId = mgdlId, factor = 1.0 }), HttpStatusCode.BadRequest);
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/unit-conversions", new { testCode = "U21GLU", fromUnitId = mmolId, toUnitId = customId, factor = 0 }), HttpStatusCode.BadRequest);
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/unit-conversions", new { testCode = "U21_NO_TEST", fromUnitId = mgdlId, toUnitId = customId, factor = 1.0 }), HttpStatusCode.BadRequest);

        var forward = await Json(await Technician.GetAsync($"{Dict}/units/convert?testCode=U21GLU&value=100&from=U21_MGDL&to=U21_MMOL"));
        Assert.Equal(5.55, forward["result"]!.GetValue<double>(), 3);
        Assert.True(forward["direct"]!.GetValue<bool>());
        var reverse = await Json(await _f.As(DemoDataSeeder.Courier).GetAsync($"{Dict}/units/convert?testCode=U21GLU&value=5.55&from=U21_MMOL&to={mgdlId}"));
        Assert.Equal(100.0, reverse["result"]!.GetValue<double>(), 3);
        Assert.False(reverse["direct"]!.GetValue<bool>());
        await Problem(await Admin.GetAsync($"{Dict}/units/convert?testCode=U21GLU&value=1&from=U21_MMOL&to={customId}"), HttpStatusCode.BadRequest);
        await Problem(await Admin.GetAsync($"{Dict}/units/convert?testCode=U21_NO_TEST&value=1&from=U21_MGDL&to=U21_MMOL"), HttpStatusCode.NotFound);
        var rules = (await Json(await Admin.GetAsync($"{Dict}/units/conversions?testCode=U21GLU"))).AsArray();
        Assert.Contains(rules, c => S(c!["from"]) == "U21_MGDL" && S(c["to"]) == "U21_MMOL");
        var (none, _) = await ProfileWithoutRightsAsync();
        await Denied(await none.GetAsync($"{Dict}/units/convert?testCode=U21GLU&value=100&from=U21_MGDL&to=U21_MMOL"), nameof(ApplicationOperations.DictionariesRead));
        await Denied(await none.GetAsync($"{Dict}/units/conversions?testCode=U21GLU"), nameof(ApplicationOperations.DictionariesRead));

        Assert.True((await Json(await Admin.DeleteAsync($"{Dict}/units/{mmolId}")))["deactivated"]!.GetValue<bool>());

        Assert.Empty((await Json(await second.GetAsync($"{Dict}/units/conversions?testCode=U21GLU"))).AsArray());
        await Problem(await second.GetAsync($"{Dict}/units/convert?testCode=U21GLU&value=100&from=U21_MGDL&to=U21_MMOL"), HttpStatusCode.NotFound);
        Assert.DoesNotContain(Items(await Json(await second.GetAsync($"{Dict}/units?pageSize=500"))), u => S(u["code"]).StartsWith("U21_"));
        await Problem(await second.GetAsync($"{Dict}/units/{mmolId}"), HttpStatusCode.NotFound);
        var secondMmol = await Json(await second.PostAsJsonAsync($"{Dict}/units", new { code = "U21_MMOL", name = "u21-ммоль/л" }));
        Assert.NotEqual(mmolId, secondMmol["id"]!.GetValue<int>());
        Assert.True((await Json(await Admin.GetAsync($"{Dict}/units/{mmolId}")))["code"]!.GetValue<string>() == "U21_MMOL");
    }

    [Fact]
    public async Task Startup_linking_gives_free_text_units_of_tests_and_layers_a_dictionary_unit_without_loss()
    {
        var glu = await Json(await Admin.GetAsync($"{Dict}/tests/GLU"));
        var gluUnit = await Json(await Admin.GetAsync($"{Dict}/units/{glu["unitId"]!.GetValue<int>()}"));
        Assert.Equal(S(glu["unit"]), S(gluUnit["name"]));

        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        await CreateTestAsync(admin, "U21LINKA", new { unit = "u21-ммоль/л" });
        await CreateTestAsync(admin, "U21LINKB", new { unit = "u21-унікальна/одиниця" });
        await Json(await admin.PostAsJsonAsync($"{Lab}/norms/combinations", new { testCode = "U21LINKA", layerType = "BASELINE", normLow = 1, normHigh = 2 }));
        var known = Items(await Json(await admin.GetAsync($"{Dict}/units?pageSize=500"))).Single(u => S(u["name"]) == "u21-ммоль/л")["id"]!.GetValue<int>();

        await InTenantAsync(tenant.TenantId, async db =>
        {
            foreach (var t in await db.Tests.Where(t => t.Code == "U21LINKA" || t.Code == "U21LINKB").ToListAsync()) t.UnitId = null;
            (await db.Tests.SingleAsync(t => t.Code == "U21LINKB")).Unit = "u21-стара/одиниця";
            foreach (var l in await db.ReferenceLayers.Where(l => l.TestCode == "U21LINKA").ToListAsync()) l.UnitId = null;
            await db.SaveChangesAsync();
            return 0;
        });

        var changed = await InTenantAsync(tenant.TenantId, db => UnitCatalog.LinkAllAsync(db));
        Assert.Equal(3, changed);

        var (a, b, layers, oldUnit) = await InTenantAsync(tenant.TenantId, async db =>
        {
            var ta = await db.Tests.AsNoTracking().SingleAsync(t => t.Code == "U21LINKA");
            var tb = await db.Tests.AsNoTracking().SingleAsync(t => t.Code == "U21LINKB");
            var ls = await db.ReferenceLayers.AsNoTracking().Where(l => l.TestCode == "U21LINKA").ToListAsync();
            var u = await db.Units.AsNoTracking().SingleAsync(x => x.Id == tb.UnitId);
            return (ta, tb, ls, u);
        });
        Assert.Equal(known, a.UnitId);
        Assert.Equal("u21-стара/одиниця", oldUnit.Name);
        Assert.Equal("u21-стара/одиниця", b.Unit);
        Assert.StartsWith("CUSTOM_", oldUnit.Code);
        Assert.All(layers, l => Assert.Equal(known, l.UnitId));
        Assert.Equal(0, await InTenantAsync(tenant.TenantId, db => UnitCatalog.LinkAllAsync(db)));

        Assert.DoesNotContain(Items(await Json(await Admin.GetAsync($"{Dict}/units?pageSize=500"))), u => S(u["name"]) == "u21-стара/одиниця");
    }

    [Fact]
    public async Task Age_groups_validate_their_range_and_stay_in_their_tenant()
    {
        var second = await SecondTenantAsync();
        var created = await Json(await Admin.PostAsJsonAsync($"{Dict}/age-groups", new { code = "a21_child", name = "Діти 2-5 років", ageFrom = 2, ageTo = 5, ageUnit = "YEARS" }));
        Assert.Equal("A21_CHILD", S(created["code"]));
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/age-groups", new { code = "A21_CHILD", name = "Дубль", ageFrom = 1, ageTo = 2, ageUnit = "YEARS" }), HttpStatusCode.Conflict);
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/age-groups", new { code = "A21_BAD", name = "Погана", ageFrom = 9, ageTo = 2, ageUnit = "YEARS" }), HttpStatusCode.BadRequest);
        Assert.Contains("від'ємним", await Problem(await Admin.PostAsJsonAsync($"{Dict}/age-groups", new { code = "A21_NEG", name = "Від'ємна", ageFrom = -5, ageTo = 2, ageUnit = "YEARS" }), HttpStatusCode.BadRequest));
        Assert.Contains("дні, місяці або роки", await Problem(await Admin.PostAsJsonAsync($"{Dict}/age-groups", new { code = "A21_WEEK", name = "Тижні", ageFrom = 1, ageTo = 2, ageUnit = "WEEKS" }), HttpStatusCode.BadRequest));
        await Denied(await Technician.PostAsJsonAsync($"{Dict}/age-groups", new { code = "A21_TECH", name = "Лаборант", ageFrom = 1, ageTo = 2, ageUnit = "YEARS" }), nameof(ApplicationOperations.DictionaryEntryCreate));

        Assert.DoesNotContain(Items(await Json(await second.GetAsync($"{Dict}/age-groups?pageSize=500"))), g => S(g["code"]) == "A21_CHILD");
        await Problem(await second.DeleteAsync($"{Dict}/age-groups/{created["id"]}"), HttpStatusCode.NotFound);
        await Denied(await _f.As(DemoDataSeeder.Doctor).DeleteAsync($"{Dict}/age-groups/{created["id"]}"), nameof(ApplicationOperations.DictionaryEntryDelete));
        Assert.True((await Json(await Admin.DeleteAsync($"{Dict}/age-groups/{created["id"]}")))["deleted"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Reasons_resolve_by_code_or_name_on_sample_reject_order_cancel_and_result_reject_only_in_their_tenant()
    {
        var second = await SecondTenantAsync();
        var reason = await Json(await Admin.PostAsJsonAsync($"{Dict}/rejection-reasons", new { code = "r21_hemo", name = "Гемоліз двадцять один", category = "SAMPLE_QUALITY" }));
        Assert.Equal("R21_HEMO", S(reason["code"]));
        Assert.True(reason["requiresRecollection"]!.GetValue<bool>());
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/rejection-reasons", new { code = "R21_HEMO", name = "Дубль" }), HttpStatusCode.Conflict);
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/rejection-reasons", new { code = "R21_FOO", name = "Невідома категорія", category = "FOO" }), HttpStatusCode.BadRequest);
        await Denied(await Technician.PostAsJsonAsync($"{Dict}/rejection-reasons", new { code = "R21_TECH", name = "Лаборант", category = "OTHER" }), nameof(ApplicationOperations.DictionaryEntryCreate));
        var cancel = await Json(await Admin.PostAsJsonAsync($"{Dict}/cancel-reasons", new { code = "c21_refused", name = "Відмова пацієнта двадцять один", category = "PATIENT" }));
        Assert.Equal("C21_REFUSED", S(cancel["code"]));
        await Denied(await Technician.PostAsJsonAsync($"{Dict}/cancel-reasons", new { code = "C21_TECH", name = "Лаборант" }), nameof(ApplicationOperations.DictionaryEntryCreate));

        await CreateTestAsync(Admin, "R21TEST", new { unit = "ммоль/л" });
        await CreateTestAsync(second, "R21TEST", new { unit = "ммоль/л" });

        var byCode = await CollectedBarcodeAsync(Admin, "R21TEST", "Кодова");
        await Json(await Admin.PostAsJsonAsync($"{Lab}/samples/{byCode}/reject", new { reason = "R21_HEMO", createRepeatOrder = false }));
        var byName = await CollectedBarcodeAsync(Admin, "R21TEST", "Назвова");
        await Json(await Admin.PostAsJsonAsync($"{Lab}/samples/{byName}/reject", new { reason = "гемоліз двадцять один", createRepeatOrder = false }));
        var byText = await CollectedBarcodeAsync(Admin, "R21TEST", "Текстова");
        await Json(await Admin.PostAsJsonAsync($"{Lab}/samples/{byText}/reject", new { reason = "Особлива причина двадцять один", createRepeatOrder = false }));
        var otherTenant = await CollectedBarcodeAsync(second, "R21TEST", "Чужа");
        await Json(await second.PostAsJsonAsync($"{Lab}/samples/{otherTenant}/reject", new { reason = "R21_HEMO", createRepeatOrder = false }));

        var samples = await InTenantAsync(_f.TenantId, db => db.Samples.AsNoTracking().Where(s => s.Barcode == byCode || s.Barcode == byName || s.Barcode == byText).ToDictionaryAsync(s => s.Barcode, s => (s.RejectReason, s.RejectReasonCode)));
        Assert.Equal(("Гемоліз двадцять один", "R21_HEMO"), samples[byCode]);
        Assert.Equal(("Гемоліз двадцять один", "R21_HEMO"), samples[byName]);
        Assert.Equal(("Особлива причина двадцять один", (string?)null), samples[byText]);
        var foreign = await InTenantAsync((await TenantOfAsync(second)), db => db.Samples.AsNoTracking().SingleAsync(s => s.Barcode == otherTenant));
        Assert.Equal(("R21_HEMO", (string?)null), (foreign.RejectReason, foreign.RejectReasonCode));

        var deactivated = await Json(await Admin.DeleteAsync($"{Dict}/rejection-reasons/{reason["id"]}"));
        Assert.True(deactivated["deactivated"]!.GetValue<bool>());
        var afterArchive = await CollectedBarcodeAsync(Admin, "R21TEST", "Архівна");
        await Json(await Admin.PostAsJsonAsync($"{Lab}/samples/{afterArchive}/reject", new { reason = "R21_HEMO", createRepeatOrder = false }));
        var archived = await InTenantAsync(_f.TenantId, db => db.Samples.AsNoTracking().SingleAsync(s => s.Barcode == afterArchive));
        Assert.Equal(("R21_HEMO", (string?)null), (archived.RejectReason, archived.RejectReasonCode));

        var cancelByCode = await OrderAsync(Admin, "R21TEST", "Скасована");
        await Json(await Admin.PostAsJsonAsync($"{Lab}/orders/{S(cancelByCode["id"])}/cancel", new { reason = "C21_REFUSED" }));
        var cancelByText = await OrderAsync(Admin, "R21TEST", "Передумала");
        await Json(await Admin.PostAsJsonAsync($"{Lab}/orders/{S(cancelByText["id"])}/cancel", new { reason = "Пацієнтка передумала" }));
        var orders = await InTenantAsync(_f.TenantId, db => db.Orders.AsNoTracking().Where(o => o.Id == S(cancelByCode["id"]) || o.Id == S(cancelByText["id"])).ToDictionaryAsync(o => o.Id, o => (o.CancelReason, o.CancelReasonCode)));
        Assert.Equal(("Відмова пацієнта двадцять один", "C21_REFUSED"), orders[S(cancelByCode["id"])]);
        Assert.Equal(("Пацієнтка передумала", (string?)null), orders[S(cancelByText["id"])]);
        await Problem(await Admin.PostAsJsonAsync($"{Lab}/orders/{S(cancelByCode["id"])}/cancel", new { reason = "" }), HttpStatusCode.BadRequest);
        var secondCancel = await OrderAsync(second, "R21TEST", "Чужа скасована");
        await Json(await second.PostAsJsonAsync($"{Lab}/orders/{S(secondCancel["id"])}/cancel", new { reason = "C21_REFUSED" }));
        var secondOrder = await InTenantAsync(await TenantOfAsync(second), db => db.Orders.AsNoTracking().SingleAsync(o => o.Id == S(secondCancel["id"])));
        Assert.Equal(("C21_REFUSED", (string?)null), (secondOrder.CancelReason, secondOrder.CancelReasonCode));

        var resultReason = await Json(await Admin.PostAsJsonAsync($"{Dict}/rejection-reasons", new { code = "R21_ANALYTIC", name = "Аналітична помилка двадцять один", category = "ANALYTIC" }));
        var forResult = await OrderAsync(Admin, "R21TEST", "Результатна");
        var orderTestId = S(forResult["tests"]![0]!["id"]);
        await Json(await Technician.PostAsJsonAsync($"{Lab}/results/{orderTestId}/reject", new { reason = "r21_analytic" }));
        var rejectedTest = await InTenantAsync(_f.TenantId, db => db.OrderTests.AsNoTracking().SingleAsync(t => t.Id == orderTestId));
        Assert.Equal("Аналітична помилка двадцять один", rejectedTest.RejectReason);
        await Denied(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync($"{Lab}/results/{S((await OrderAsync(Admin, "R21TEST", "Кур'єрська"))["tests"]![0]!["id"])}/reject", new { reason = "R21_ANALYTIC" }), nameof(ApplicationOperations.OrderTestReject));

        var unusedCancel = await Json(await Admin.PostAsJsonAsync($"{Dict}/cancel-reasons", new { code = "C21_UNUSED", name = "Не використана", category = "ADMIN" }));
        Assert.True((await Json(await Admin.DeleteAsync($"{Dict}/cancel-reasons/{unusedCancel["id"]}")))["deleted"]!.GetValue<bool>());
        Assert.True((await Json(await Admin.DeleteAsync($"{Dict}/cancel-reasons/{cancel["id"]}")))["deactivated"]!.GetValue<bool>());
        Assert.NotNull(resultReason["id"]);
        var activeRejections = Items(await Json(await Technician.GetAsync($"{Dict}/rejection-reasons?isActive=true&pageSize=200")));
        Assert.DoesNotContain(activeRejections, r => S(r["code"]) == "R21_HEMO");
        Assert.Contains(activeRejections, r => S(r["code"]) == "R21_ANALYTIC");
        await Json(await Admin.PostAsJsonAsync($"{Dict}/cancel-reasons", new { code = "C21_ACTIVE", name = "Активна причина двадцять один", category = "LABORATORY" }));
        var activeCancels = Items(await Json(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Dict}/cancel-reasons?isActive=true&pageSize=200")));
        Assert.DoesNotContain(activeCancels, r => S(r["code"]) == "C21_REFUSED");
        Assert.Contains(activeCancels, r => S(r["code"]) == "C21_ACTIVE");
        Assert.DoesNotContain(Items(await Json(await second.GetAsync($"{Dict}/rejection-reasons?pageSize=500"))), r => S(r["code"]).StartsWith("R21_"));
        Assert.DoesNotContain(Items(await Json(await second.GetAsync($"{Dict}/cancel-reasons?pageSize=500"))), r => S(r["code"]).StartsWith("C21_"));
    }

    private static async Task<string> TenantOfAsync(HttpClient client) =>
        S((await Json(await client.GetAsync($"{Lab}/context/me")))["organization"]!["id"]);

    [Fact]
    public async Task Test_synonyms_find_tests_in_the_list_and_the_order_matrix_only_in_their_tenant()
    {
        var second = await SecondTenantAsync();
        await CreateTestAsync(Admin, "S21HBA", new { name = "Глікований гемоглобін 21", unit = "%" });
        await CreateTestAsync(second, "S21HBA", new { name = "Глікований гемоглобін 21", unit = "%" });

        Assert.Contains("Показник не знайдено", await Problem(await Admin.PostAsJsonAsync($"{Dict}/test-synonyms", new { testCode = "S21_NOPE", synonym = "щось" }), HttpStatusCode.BadRequest));
        Assert.Contains("синонім", await Problem(await Admin.PostAsJsonAsync($"{Dict}/test-synonyms", new { testCode = "S21HBA", synonym = " " }), HttpStatusCode.BadRequest));
        var syn = await Json(await Admin.PostAsJsonAsync($"{Dict}/test-synonyms", new { testCode = "s21hba", synonym = "Цукровий білок двадцять один", language = "uk" }));
        Assert.Equal("S21HBA", S(syn["testCode"]));
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/test-synonyms", new { testCode = "S21HBA", synonym = "цукровий білок двадцять один" }), HttpStatusCode.Conflict);
        await Denied(await Technician.PostAsJsonAsync($"{Dict}/test-synonyms", new { testCode = "S21HBA", synonym = "лаборантський" }), nameof(ApplicationOperations.DictionaryEntryCreate));

        var found = Items(await Json(await Admin.GetAsync($"{Dict}/tests?search=цукровий білок двадцять один&pageSize=50")));
        Assert.Contains(found, t => S(t["code"]) == "S21HBA");
        var matrix = await Json(await Admin.GetAsync($"{Dict}/order-matrix"));
        Assert.Contains("Цукровий білок двадцять один", Text(matrix));

        Assert.Empty(Items(await Json(await second.GetAsync($"{Dict}/tests?search=цукровий білок двадцять один&pageSize=50"))));
        Assert.DoesNotContain("Цукровий білок двадцять один", Text(await Json(await second.GetAsync($"{Dict}/order-matrix"))));
        await Problem(await second.DeleteAsync($"{Dict}/test-synonyms/{syn["id"]}"), HttpStatusCode.NotFound);

        var archived = await Json(await Admin.DeleteAsync($"{Dict}/test-synonyms/{syn["id"]}"));
        Assert.True(archived["deactivated"]!.GetValue<bool>());
        Assert.Empty(Items(await Json(await Admin.GetAsync($"{Dict}/tests?search=цукровий білок двадцять один&pageSize=50"))));
    }

    [Fact]
    public async Task Work_calendar_moves_workdays_by_holidays_and_working_weekends_only_in_its_tenant()
    {
        var secondTenant = await _f.CreateTenantAsync();
        var second = await _f.AsAsync(secondTenant);
        var wednesday = new DateTime(2036, 6, 4, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(DayOfWeek.Wednesday, wednesday.DayOfWeek);

        Assert.Contains("Субота й неділя", await Problem(await Admin.PostAsJsonAsync($"{Dict}/work-calendar", new { day = "2036-06-07", kind = "HOLIDAY", name = "Субота" }), HttpStatusCode.BadRequest));
        Assert.Contains("суботу або неділю", await Problem(await Admin.PostAsJsonAsync($"{Dict}/work-calendar", new { day = "2036-06-05", kind = "WORKDAY", name = "Четвер" }), HttpStatusCode.BadRequest));
        Assert.Contains("дату", await Problem(await Admin.PostAsJsonAsync($"{Dict}/work-calendar", new { name = "Без дати" }), HttpStatusCode.BadRequest));
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/work-calendar", new { day = "2036-06-04", kind = "OTHER", name = "Невідомий вид" }), HttpStatusCode.BadRequest);
        var holiday = await Json(await Admin.PostAsJsonAsync($"{Dict}/work-calendar", new { day = "2036-06-04", kind = "HOLIDAY", name = "Тестове свято" }));
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/work-calendar", new { day = "2036-06-04", kind = "HOLIDAY", name = "Дубль" }), HttpStatusCode.Conflict);
        var workday = await Json(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Dict}/work-calendar", new { day = "2036-06-07", kind = "WORKDAY", name = "Робоча субота" }));
        await Denied(await Technician.PostAsJsonAsync($"{Dict}/work-calendar", new { day = "2036-06-11", kind = "HOLIDAY", name = "Лаборантське" }), nameof(ApplicationOperations.DictionaryEntryCreate));

        var first = await InTenantAsync(_f.TenantId, db => WorkCalendar.LoadAsync(db));
        Assert.False(first.IsWorkday(wednesday));
        Assert.True(first.IsWorkday(new DateTime(2036, 6, 7)));
        Assert.Equal(DayOfWeek.Thursday, first.AddWorkdays(wednesday.AddDays(-1), 1).DayOfWeek);
        Assert.Equal(DayOfWeek.Saturday, first.AddWorkdays(new DateTime(2036, 6, 6), 1).DayOfWeek);
        Assert.Equal(3, first.WorkdaysBetween(new DateTime(2036, 6, 2), new DateTime(2036, 6, 6)));
        Assert.Equal(4, first.WorkdaysBetween(new DateTime(2036, 6, 2), new DateTime(2036, 6, 7)));

        var other = await InTenantAsync(secondTenant.TenantId, db => WorkCalendar.LoadAsync(db));
        Assert.True(other.IsWorkday(wednesday));
        Assert.False(other.IsWorkday(new DateTime(2036, 6, 7)));
        Assert.Equal(4, other.WorkdaysBetween(new DateTime(2036, 6, 2), new DateTime(2036, 6, 6)));
        Assert.Equal(4, other.WorkdaysBetween(new DateTime(2036, 6, 2), new DateTime(2036, 6, 7)));
        Assert.DoesNotContain(Items(await Json(await second.GetAsync($"{Dict}/work-calendar?pageSize=500"))), d => S(d["name"]) == "Тестове свято");
        await Problem(await second.DeleteAsync($"{Dict}/work-calendar/{holiday["id"]}"), HttpStatusCode.NotFound);

        Assert.True((await Json(await Admin.DeleteAsync($"{Dict}/work-calendar/{holiday["id"]}")))["deleted"]!.GetValue<bool>());
        Assert.True((await Json(await Admin.DeleteAsync($"{Dict}/work-calendar/{workday["id"]}")))["deleted"]!.GetValue<bool>());
        var cleared = await InTenantAsync(_f.TenantId, db => WorkCalendar.LoadAsync(db));
        Assert.True(cleared.IsWorkday(wednesday));
        Assert.False(cleared.IsWorkday(new DateTime(2036, 6, 7)));
    }

    [Fact]
    public async Task Reagent_items_fill_new_lots_and_are_archived_when_used_only_in_their_tenant()
    {
        var second = await SecondTenantAsync();
        var item = await Json(await Admin.PostAsJsonAsync($"{Dict}/reagent-items", new { code = "G21_RGT", name = "Реагент глюкози двадцять один", manufacturer = "Виробник 21", catalogNumber = "CAT-21", testCode = "GLU", unit = "тест", storage = "+2…+8 °C", minimumTests = 30 }));
        var itemId = S(item["id"]);
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/reagent-items", new { code = "G21_RGT", name = "Дубль" }), HttpStatusCode.Conflict);
        await Problem(await Admin.PostAsJsonAsync($"{Dict}/reagent-items", new { code = "G21_NEG", name = "Від'ємний запас", minimumTests = -1 }), HttpStatusCode.BadRequest);
        await Denied(await Technician.PostAsJsonAsync($"{Dict}/reagent-items", new { code = "G21_TECH", name = "Лаборантський" }), nameof(ApplicationOperations.DictionaryEntryCreate));

        var lot = await Json(await Technician.PostAsJsonAsync($"{Lab}/reagents/lots", new { reagentItemId = itemId, lotNumber = "LOT-21-1", testsInitial = 100, expiryDate = DateTime.UtcNow.AddYears(1) }));
        Assert.Equal("Реагент глюкози двадцять один", S(lot["reagentName"]));
        Assert.Equal("Виробник 21", S(lot["manufacturer"]));
        Assert.Equal("GLU", S(lot["testCode"]));
        Assert.Equal(itemId, S(lot["reagentItemId"]));
        var byCode = await Json(await Admin.PostAsJsonAsync($"{Lab}/reagents/lots", new { reagentItemId = "G21_RGT", reagentName = "Власна назва", lotNumber = "LOT-21-2", testsInitial = 50, expiryDate = DateTime.UtcNow.AddYears(1) }));
        Assert.Equal("Власна назва", S(byCode["reagentName"]));
        Assert.Equal(itemId, S(byCode["reagentItemId"]));
        Assert.Contains("номенклатури", await Problem(await Technician.PostAsJsonAsync($"{Lab}/reagents/lots", new { reagentItemId = "G21_NO_SUCH", lotNumber = "L", testsInitial = 1, expiryDate = DateTime.UtcNow.AddYears(1) }), HttpStatusCode.BadRequest));
        Assert.Contains("номенклатури", await Problem(await second.PostAsJsonAsync($"{Lab}/reagents/lots", new { reagentItemId = itemId, lotNumber = "LOT-21-X", testsInitial = 10, expiryDate = DateTime.UtcNow.AddYears(1) }), HttpStatusCode.BadRequest));
        await Denied(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync($"{Lab}/reagents/lots", new { reagentItemId = itemId, lotNumber = "LOT-21-C", testsInitial = 10, expiryDate = DateTime.UtcNow.AddYears(1) }), nameof(ApplicationOperations.ReagentLotCreate));

        var unused = await Json(await Admin.PostAsJsonAsync($"{Dict}/reagent-items", new { code = "G21_FREE", name = "Не використаний" }));
        var relinked = await Json(await Admin.PutAsJsonAsync($"{Lab}/reagents/lots/{S(byCode["id"])}", new { reagentItemId = S(unused["id"]), lotNumber = "LOT-21-2", testsInitial = 50, expiryDate = DateTime.UtcNow.AddYears(1) }));
        Assert.Equal(S(unused["id"]), S(relinked["reagentItemId"]));
        Assert.Equal("Не використаний", S(relinked["reagentName"]));
        Assert.True((await Json(await Admin.DeleteAsync($"{Dict}/reagent-items/{itemId}")))["deactivated"]!.GetValue<bool>());
        var free = await Json(await Admin.PostAsJsonAsync($"{Dict}/reagent-items", new { code = "G21_GONE", name = "Видалюваний" }));
        Assert.True((await Json(await Admin.DeleteAsync($"{Dict}/reagent-items/{free["id"]}")))["deleted"]!.GetValue<bool>());
        Assert.DoesNotContain(Items(await Json(await second.GetAsync($"{Dict}/reagent-items?pageSize=500"))), r => S(r["code"]).StartsWith("G21_"));
    }

    [Fact]
    public async Task English_names_of_tests_and_profiles_are_saved_and_stay_in_their_tenant()
    {
        var second = await SecondTenantAsync();
        var test = await CreateTestAsync(Admin, "E21GLU", new { name = "Глюкоза англ 21", nameEn = "Glucose 21", unit = "ммоль/л" });
        Assert.Equal("Glucose 21", S(test["nameEn"]));
        var updated = await Json(await Admin.PutAsJsonAsync($"{Dict}/tests/E21GLU", new { nameEn = "Blood glucose 21" }));
        Assert.Equal("Blood glucose 21", S(updated["nameEn"]));
        var profile = await Json(await Admin.PostAsJsonAsync($"{Dict}/profiles", new { code = "E21PROF", name = "Профіль англ 21", nameEn = "Profile 21", items = new[] { new { testCode = "E21GLU" } } }));
        Assert.Equal("Profile 21", S(profile["nameEn"]));
        await Denied(await Technician.PutAsJsonAsync($"{Dict}/tests/E21GLU", new { nameEn = "Technician 21" }), nameof(ApplicationOperations.DictionaryEntryUpdate));
        Assert.Equal("Blood glucose 21", S((await Json(await Admin.GetAsync($"{Dict}/tests/E21GLU")))["nameEn"]));
        await Problem(await second.GetAsync($"{Dict}/tests/E21GLU"), HttpStatusCode.NotFound);
    }
    private static async Task<JsonNode> Import(HttpClient client, string name, string csv, bool dryRun) =>
        await Json(await client.PostAsync($"{Dict}/import?name={name}&dryRun={dryRun.ToString().ToLowerInvariant()}", new StringContent(csv, Encoding.UTF8, "text/csv")));

    private static int N(JsonNode node, string key) => node[key]!.GetValue<int>();

    [Fact]
    public async Task Import_dry_run_reports_create_update_skip_and_error_writes_nothing_and_stays_in_its_tenant()
    {
        var second = await SecondTenantAsync();
        await Json(await Admin.PostAsJsonAsync($"{Dict}/cancel-reasons", new { code = "I21_OLD", name = "Стара назва", category = "OTHER" }));
        var csv = "code;name;category\r\nI21_OLD;Нова назва;ADMIN\r\nI21_NEW;Створювана;PATIENT\r\nI21_NEW;Дубль у файлі;PATIENT\r\n;Без коду;OTHER\r\nI21_NONAME;;OTHER\r\n";
        var dry = await Import(Admin, "cancel-reasons", csv, true);
        Assert.True(dry["dryRun"]!.GetValue<bool>());
        Assert.Equal(5000, N(dry, "limit"));
        Assert.Equal((1, 1, 2, 1), (N(dry, "create"), N(dry, "update"), N(dry, "skip"), N(dry, "error")));
        Assert.Equal((0, 0), (N(dry, "created"), N(dry, "updated")));
        Assert.All(dry["rows"]!.AsArray().Where(r => S(r!["action"]) is "SKIP" or "ERROR"), r => Assert.False(string.IsNullOrWhiteSpace(S(r!["reason"]))));
        Assert.Equal("Стара назва", S((await Json(await Admin.GetAsync($"{Dict}/cancel-reasons/I21_OLD")))["name"]));
        await Problem(await Admin.GetAsync($"{Dict}/cancel-reasons/I21_NEW"), HttpStatusCode.NotFound);

        var real = await Import(Admin, "cancel-reasons", csv, false);
        Assert.Equal((1, 1, 1), (N(real, "created"), N(real, "updated"), N(real, "errors")));
        Assert.Equal("Нова назва", S((await Json(await Admin.GetAsync($"{Dict}/cancel-reasons/I21_OLD")))["name"]));
        Assert.Equal("Створювана", S((await Json(await Admin.GetAsync($"{Dict}/cancel-reasons/I21_NEW")))["name"]));
        await Problem(await Admin.GetAsync($"{Dict}/cancel-reasons/I21_NONAME"), HttpStatusCode.NotFound);
        var again = await Import(Admin, "cancel-reasons", "code;name\r\nI21_OLD;Нова назва\r\nI21_NEW;Створювана\r\n", false);
        Assert.Equal((0, 0, 2), (N(again, "create"), N(again, "update"), N(again, "skip")));

        await Problem(await second.GetAsync($"{Dict}/cancel-reasons/I21_NEW"), HttpStatusCode.NotFound);
        var secondImport = await Import(second, "cancel-reasons", "code;name\r\nI21_NEW;Інший тенант\r\n", false);
        Assert.Equal(1, N(secondImport, "created"));
        Assert.Equal("Створювана", S((await Json(await Admin.GetAsync($"{Dict}/cancel-reasons/I21_NEW")))["name"]));

        var fresh = await _f.AsAsync(await _f.CreateTenantAsync());
        var noName = await Import(fresh, "units", "code;name\r\nI21_UNIT;\r\n", false);
        Assert.Equal((0, 1), (N(noName, "create"), N(noName, "error")));
        Assert.Contains("Назва", S(noName["rows"]![0]!["reason"]));
    }

    [Fact]
    public async Task Import_reads_quoted_csv_json_and_an_uploaded_file_limits_rows_and_is_for_the_import_right_only()
    {
        var quoted = "code;name;category\r\nQ21_1;\"Назва; з крапкою з комою і \"\"лапками\"\"\";OTHER\r\n";
        await Import(Admin, "cancel-reasons", quoted, false);
        Assert.Equal("Назва; з крапкою з комою і \"лапками\"", S((await Json(await Admin.GetAsync($"{Dict}/cancel-reasons/Q21_1")))["name"]));

        var json = await Json(await Admin.PostAsync($"{Dict}/import?name=age-groups&dryRun=false", new StringContent("[{\"code\":\"Q21_AGE\",\"name\":\"Група з JSON\",\"ageFrom\":1,\"ageTo\":3,\"ageUnit\":\"YEARS\"}]", Encoding.UTF8, "application/json")));
        Assert.Equal(1, N(json, "created"));

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("age-groups"), "dictionary");
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("\uFEFFcode,name,ageFrom,ageTo,ageUnit\nQ21_FILE,Група з файлу,4,6,YEARS\n")), "file", "groups.csv");
        var uploaded = await Json(await Admin.PostAsync($"{Dict}/import?dryRun=false", form));
        Assert.Equal(1, N(uploaded, "created"));
        Assert.Equal("Група з файлу", S((await Json(await Admin.GetAsync($"{Dict}/age-groups/Q21_FILE")))["name"]));

        var many = new StringBuilder("code;name\r\n");
        for (var i = 0; i < 5001; i++) many.Append($"Q21X{i};Рядок {i}\r\n");
        Assert.Contains("5000", await Problem(await Admin.PostAsync($"{Dict}/import?name=cancel-reasons&dryRun=true", new StringContent(many.ToString(), Encoding.UTF8, "text/csv")), HttpStatusCode.BadRequest));
        Assert.Contains("name", await Problem(await Admin.PostAsync($"{Dict}/import?dryRun=true", new StringContent(quoted, Encoding.UTF8, "text/csv")), HttpStatusCode.BadRequest));

        await Denied(await _f.As(DemoDataSeeder.Doctor).PostAsync($"{Dict}/import?name=cancel-reasons&dryRun=true", new StringContent(quoted, Encoding.UTF8, "text/csv")), nameof(ApplicationOperations.DictionaryImport));
        await Denied(await Technician.PostAsync($"{Dict}/import?name=cancel-reasons&dryRun=true", new StringContent(quoted, Encoding.UTF8, "text/csv")), nameof(ApplicationOperations.DictionaryImport));
    }

    [Fact]
    public async Task Import_finds_reflex_rules_and_employees_by_their_keys_without_duplicates()
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        await CreateTestAsync(admin, "X21GLU", new { unit = "ммоль/л" });
        await CreateTestAsync(admin, "X21HBA", new { unit = "%" });
        var csv = "triggerTestCode;conditionOperator;thresholdValue;reflexTestCode;description\r\nx21glu;>;11;X21HBA;Імпорт перший\r\n";
        Assert.Equal(1, N(await Import(admin, "reflex-rules", csv, false), "created"));
        var again = await Import(admin, "reflex-rules", csv.Replace("Імпорт перший", "Імпорт оновлений"), false);
        Assert.Equal((0, 1), (N(again, "create"), N(again, "update")));
        var rules = Items(await Json(await admin.GetAsync($"{Dict}/reflex-rules?pageSize=500")));
        var rule = Assert.Single(rules);
        Assert.Equal("Імпорт оновлений", S(rule["description"]));

        var department = await InTenantAsync(tenant.TenantId, db => db.Divisions.AsNoTracking().Select(d => d.Id).FirstAsync());
        var employees = $"fullName;labRoles;email;position;departmentId\r\nІмпортов Іван Петрович;LAB_TECHNICIAN;import.ivan21@example.test;Лаборант;{department}\r\n";
        Assert.Equal(1, N(await Import(admin, "employees", employees, false), "created"));
        var twice = await Import(admin, "employees", employees.Replace(";Лаборант;", ";Старший лаборант;"), false);
        Assert.Equal((0, 1), (N(twice, "create"), N(twice, "update")));
        var imported = Assert.Single(Items(await Json(await admin.GetAsync($"{Dict}/employees?search=import.ivan21&pageSize=500"))));
        Assert.Equal(new[] { "LAB_TECHNICIAN" }, imported["labRoles"]!.AsArray().Select(r => r!.GetValue<string>()));
        Assert.Empty(Items(await Json(await Admin.GetAsync($"{Dict}/employees?search=import.ivan21&pageSize=500"))));
    }

    [Fact]
    public async Task Export_gives_csv_with_bom_and_json_to_every_role_round_trips_and_shows_only_its_tenant()
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        await CreateTestAsync(admin, "X21EXP", new { name = "Експорт; показник", unit = "ммоль/л", dropdownOptions = new[] { "так", "ні" } });
        await Json(await admin.PostAsJsonAsync($"{Dict}/cancel-reasons", new { code = "X21_FORMULA", name = "=1+2", category = "OTHER" }));

        foreach (var client in new[] { Technician, _f.As(DemoDataSeeder.Courier) })
        {
            var csv = await client.GetAsync($"{Dict}/tests/export?format=csv");
            Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
            Assert.Contains("csv", csv.Content.Headers.ContentType!.MediaType);
            var bytes = await csv.Content.ReadAsByteArrayAsync();
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
            Assert.True(Encoding.UTF8.GetString(bytes).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length >= 2);
        }
        var own = Encoding.UTF8.GetString(await (await admin.GetAsync($"{Dict}/tests/export?format=csv")).Content.ReadAsByteArrayAsync());
        Assert.Contains("\"Експорт; показник\"", own);
        Assert.Contains("так | ні", own);
        Assert.DoesNotContain("GLU;", own);
        Assert.DoesNotContain("X21EXP", Encoding.UTF8.GetString(await (await Admin.GetAsync($"{Dict}/tests/export?format=csv")).Content.ReadAsByteArrayAsync()));
        Assert.Contains("'=1+2", Encoding.UTF8.GetString(await (await admin.GetAsync($"{Dict}/cancel-reasons/export?format=csv")).Content.ReadAsByteArrayAsync()));
        var json = JsonNode.Parse(await (await admin.GetAsync($"{Dict}/tests/export?format=json&search=x21exp")).Content.ReadAsStringAsync())!.AsArray();
        Assert.Equal("X21EXP", S(Assert.Single(json)!["code"]));
        Assert.Contains("format", await Problem(await admin.GetAsync($"{Dict}/tests/export?format=xml"), HttpStatusCode.BadRequest));
        await Problem(await admin.GetAsync($"{Dict}/nothing/export?format=csv"), HttpStatusCode.NotFound);

        var roundTrip = await Import(admin, "tests", own.TrimStart('\uFEFF'), true);
        Assert.Equal((0, 0, 0), (N(roundTrip, "create"), N(roundTrip, "update"), N(roundTrip, "error")));

        var (none, _) = await ProfileWithoutRightsAsync();
        await Denied(await none.GetAsync($"{Dict}/tests/export?format=csv"), nameof(ApplicationOperations.DictionariesRead));
    }

    [Fact]
    public async Task Reflex_rules_refuse_unknown_operators_missing_thresholds_self_reference_duplicates_and_cycles()
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        foreach (var code in new[] { "X21NA", "X21K", "X21CL" }) await CreateTestAsync(admin, code, new { unit = "ммоль/л" });
        string Url() => $"{Dict}/reflex-rules";

        Assert.Contains("сам себе", await Problem(await admin.PostAsJsonAsync(Url(), new { triggerTestCode = "X21K", conditionOperator = ">", thresholdValue = 5.5, reflexTestCode = "x21k" }), HttpStatusCode.BadRequest));
        Assert.Contains("поріг", await Problem(await admin.PostAsJsonAsync(Url(), new { triggerTestCode = "X21K", conditionOperator = ">", reflexTestCode = "X21CL" }), HttpStatusCode.BadRequest));
        Assert.Contains("Умова", await Problem(await admin.PostAsJsonAsync(Url(), new { triggerTestCode = "X21K", conditionOperator = "~", thresholdValue = 1.0, reflexTestCode = "X21CL" }), HttpStatusCode.BadRequest));
        await Problem(await admin.PostAsJsonAsync(Url(), new { triggerTestCode = "X21K", conditionOperator = ">", thresholdValue = 1.0, reflexTestCode = "X21_NONE" }), HttpStatusCode.BadRequest);
        var critical = await Json(await admin.PostAsJsonAsync(Url(), new { triggerTestCode = "x21cl", conditionOperator = "CRITICAL", reflexTestCode = "x21na" }));
        Assert.Equal(("X21CL", "X21NA"), (S(critical["triggerTestCode"]), S(critical["reflexTestCode"])));
        var a = await Json(await admin.PostAsJsonAsync(Url(), new { triggerTestCode = "X21NA", conditionOperator = ">", thresholdValue = 150.0, reflexTestCode = "X21K", description = "NA → K" }));
        Assert.Contains("вже існує", await Problem(await admin.PostAsJsonAsync(Url(), new { triggerTestCode = "X21NA", conditionOperator = ">", thresholdValue = 150.0, reflexTestCode = "X21K" }), HttpStatusCode.Conflict));
        Assert.Contains("цикл", await Problem(await admin.PostAsJsonAsync(Url(), new { triggerTestCode = "X21K", conditionOperator = ">", thresholdValue = 6.0, reflexTestCode = "X21CL" }), HttpStatusCode.Conflict));
        var inactive = await Json(await admin.PostAsJsonAsync(Url(), new { triggerTestCode = "X21K", conditionOperator = ">", thresholdValue = 7.0, reflexTestCode = "X21NA", isActive = false }));
        Assert.Contains("цикл", await Problem(await admin.PutAsJsonAsync($"{Url()}/{S(inactive["id"])}", new { isActive = true }), HttpStatusCode.Conflict));
        Assert.Contains("сам себе", await Problem(await admin.PutAsJsonAsync($"{Url()}/{S(a["id"])}", new { reflexTestCode = "X21NA" }), HttpStatusCode.BadRequest));
        await Denied(await Technician.PostAsJsonAsync(Url(), new { triggerTestCode = "GLU", conditionOperator = ">", thresholdValue = 1.0, reflexTestCode = "K" }), nameof(ApplicationOperations.DictionaryEntryCreate));
        Assert.Empty(Items(await Json(await (await _f.AsAsync(await _f.CreateTenantAsync())).GetAsync($"{Url()}?pageSize=500"))));
    }

    [Fact]
    public async Task Employee_phone_and_email_are_shown_only_to_the_lab_admin_of_the_tenant()
    {
        var second = await SecondTenantAsync();
        var created = await Json(await Admin.PostAsJsonAsync($"{Dict}/employees", new { fullName = "Контактна Олена Іванівна", labRole = "LAB_TECHNICIAN", departmentId = _f.DivisionId(DemoDataSeeder.DeptCode), phone = "+380501212121", email = "contact21@example.test" }));
        var id = S(created["id"]);
        var adminRow = Items(await Json(await Admin.GetAsync($"{Dict}/employees?pageSize=500"))).Single(e => S(e["id"]) == id);
        Assert.Equal(("+380501212121", "contact21@example.test"), (S(adminRow["phone"]), S(adminRow["email"])));
        Assert.Equal("contact21@example.test", S((await Json(await Admin.GetAsync($"{Dict}/employees/{id}")))["email"]));
        Assert.Single(Items(await Json(await Admin.GetAsync($"{Dict}/employees?search=contact21@example&pageSize=500"))));

        foreach (var employee in new[] { DemoDataSeeder.Doctor, DemoDataSeeder.Technician, DemoDataSeeder.Nurse, DemoDataSeeder.Registrar, DemoDataSeeder.Courier })
        {
            var client = _f.As(employee);
            var list = await Json(await client.GetAsync($"{Dict}/employees?pageSize=500"));
            Assert.All(Items(list), e => { Assert.Null(e["phone"]); Assert.Null(e["email"]); });
            Assert.Contains(Items(list), e => S(e["id"]) == id);
            var one = await Json(await client.GetAsync($"{Dict}/employees/{id}"));
            Assert.Null(one["phone"]);
            Assert.Null(one["email"]);
            Assert.DoesNotContain("contact21@example.test", Encoding.UTF8.GetString(await (await client.GetAsync($"{Dict}/employees/export?format=csv")).Content.ReadAsByteArrayAsync()));
        }
        Assert.Contains("contact21@example.test", Encoding.UTF8.GetString(await (await Admin.GetAsync($"{Dict}/employees/export?format=csv")).Content.ReadAsByteArrayAsync()));
        Assert.DoesNotContain(Items(await Json(await second.GetAsync($"{Dict}/employees?pageSize=500"))), e => S(e["id"]) == id);
        await Problem(await second.GetAsync($"{Dict}/employees/{id}"), HttpStatusCode.NotFound);
    }
}
