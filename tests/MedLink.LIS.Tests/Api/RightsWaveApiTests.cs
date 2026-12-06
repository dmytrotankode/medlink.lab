// Права поверх моделі профілів безпеки (FR-TND-014): підрозділи лабораторії, окремі звіти, дії з даними довідників і групи функцій;
// диспетчерський пост (FR-TND-015). Ролі співробітника (кілька на одного) — з картки співробітника (lab_employee_settings.lab_role);
// правила лише звужують доступ поверх прав операцій і діють за всіма ролями співробітника. Перевіряється, що саме бачить і може
// співробітник до і після налаштування, а не лише код відповіді. Тести, що змінюють правила, повертають їх у finally.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class RightsWaveApiTests
{
    private const string Lab = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public RightsWaveApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private static Task<JsonNode> Json(HttpResponseMessage r) => LabFlow.Json(r);
    private static string S(JsonNode? n) => n!.ToString();
    private static string U() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private static async Task Status(HttpResponseMessage r, HttpStatusCode expected, string? contains = null)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == expected, $"очікувано {(int)expected}, отримано {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        if (contains != null) Assert.Contains(contains, System.Text.RegularExpressions.Regex.Unescape(text));
    }

    private async Task<T> Db<T>(Func<LisDbContext, Task<T>> action)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(_f.TenantId, () => action(db));
    }

    /// <summary>Новий співробітник із заданими ролями (картка співробітника); повертає клієнт і id співробітника з access/me.</summary>
    private async Task<(HttpClient Client, string EmployeeId)> NewEmployeeAsync(params string[] roles)
    {
        var client = await _f.AsNewEmployeeAsync(roles);
        var me = await Json(await client.GetAsync($"{Lab}/access/me"));
        return (client, S(me["employeeId"]));
    }

    private Task<HttpResponseMessage> PutRules(string type, string code, params object[] rules) =>
        Admin.PutAsJsonAsync($"{Lab}/access/rules", new { resourceType = type, resourceCode = code, rules });

    private async Task<(string Id, string Test)> SectionWithTestAsync(string prefix)
    {
        var sec = await Json(await Admin.PostAsJsonAsync($"{Lab}/sections", new { code = prefix + U(), name = "Підрозділ прав " + U(), sectionType = "CLINICAL_BIOCHEM", journalMask = "{yyyy}-{seq6}", journalResetPeriod = "YEAR", workflowTemplateCode = "CLINICAL" }));
        var code = await LabFlow.NewCustomTest(_f);
        await Db(async db => { (await db.Tests.FirstAsync(t => t.Code == code)).LabSectionId = S(sec["id"]); return await db.SaveChangesAsync(); });
        return (S(sec["id"]), code);
    }

    // ================================================================== ролі співробітника і налаштування

    [Fact, Trait("TZ", "FR-TND-014")]
    public async Task Access_me_and_employee_list_show_all_roles_from_the_employee_card()
    {
        var (multi, id) = await NewEmployeeAsync(LabRoles.Technician, LabRoles.Doctor);
        var me = await Json(await multi.GetAsync($"{Lab}/access/me"));
        Assert.Equal(new[] { LabRoles.Doctor, LabRoles.Technician }, me["roles"]!.AsArray().Select(r => S(r)).OrderBy(r => r));
        Assert.False(me["isAdmin"]!.GetValue<bool>());
        Assert.Null(me["allowedSectionIds"]);

        var listed = (await Json(await Admin.GetAsync($"{Lab}/access/employees"))).AsArray().Single(e => S(e!["id"]) == id)!;
        Assert.Equal(new[] { LabRoles.Doctor, LabRoles.Technician }, listed["labRoles"]!.AsArray().Select(r => S(r)));
        Assert.Empty(listed["sectionIds"]!.AsArray());
        Assert.True((await Json(await Admin.GetAsync($"{Lab}/access/me")))["isAdmin"]!.GetValue<bool>());
    }

    [Fact, Trait("TZ", "FR-TND-014")]
    public async Task Access_settings_are_admin_only_and_validate_input()
    {
        var (tech, id) = await NewEmployeeAsync(LabRoles.Technician);
        await Status(await tech.PutAsJsonAsync($"{Lab}/access/employees/{id}", new { sectionIds = Array.Empty<string>() }), HttpStatusCode.Forbidden);
        await Status(await tech.PutAsJsonAsync($"{Lab}/access/rules", new { resourceType = "REPORT", resourceCode = "tat", rules = Array.Empty<object>() }), HttpStatusCode.Forbidden);
        await Status(await tech.GetAsync($"{Lab}/access/rules"), HttpStatusCode.Forbidden);
        await Status(await tech.GetAsync($"{Lab}/access/employees"), HttpStatusCode.Forbidden);

        await Status(await Admin.PutAsJsonAsync($"{Lab}/access/employees/{id}", new { sectionIds = new[] { Guid.NewGuid().ToString() } }), HttpStatusCode.BadRequest, "sectionIds");
        await Status(await Admin.PutAsJsonAsync($"{Lab}/access/employees/{Guid.NewGuid()}", new { sectionIds = Array.Empty<string>() }), HttpStatusCode.NotFound);
        await Status(await PutRules("REPORT", "no-such-report", new { subjectType = "ROLE", subjectId = LabRoles.Doctor }), HttpStatusCode.BadRequest, "resourceCode");
        await Status(await PutRules("DICTIONARY", "no-such-dictionary"), HttpStatusCode.BadRequest, "resourceCode");
        await Status(await PutRules("REPORT", "tat", new { subjectType = "ROLE", subjectId = "BAD" }), HttpStatusCode.BadRequest, "rules");
        await Status(await PutRules("REPORT", "tat", new { subjectType = "EMPLOYEE", subjectId = id }), HttpStatusCode.BadRequest, "rules"); // співробітник — лише для підрозділів
        await Status(await PutRules("WHATEVER", "x"), HttpStatusCode.BadRequest, "resourceType");
    }

    // ================================================================== підрозділи лабораторії

    [Fact, Trait("TZ", "FR-TND-014")]
    public async Task Employee_limited_to_one_section_sees_only_its_tests_and_cannot_touch_the_other_section()
    {
        var (bioId, bioTest) = await SectionWithTestAsync("AC");
        var (_, hemTest) = await SectionWithTestAsync("AC");
        var order = await LabFlow.ReceivedOrder(_f, new[] { bioTest, hemTest });
        var (tech, id) = await NewEmployeeAsync(LabRoles.Technician);

        List<string> RowTests(JsonNode page) => page["items"]!.AsArray().Where(r => S(r!["orderId"]) == order.OrderId).Select(r => S(r!["testCode"])).OrderBy(c => c).ToList();
        async Task<List<string>> Worklist() => RowTests(await Json(await tech.GetAsync($"{Lab}/worklist?orderId={order.OrderId}&pageSize=200")));
        // без правил підрозділів лаборант бачить обидва дослідження
        Assert.Equal(new[] { bioTest, hemTest }.OrderBy(c => c), await Worklist());

        // обмеження: лише один підрозділ
        var saved = await Json(await Admin.PutAsJsonAsync($"{Lab}/access/employees/{id}", new { sectionIds = new[] { bioId } }));
        Assert.Equal(new[] { bioId }, saved["sectionIds"]!.AsArray().Select(s => S(s)));
        Assert.Equal(new[] { bioTest }, await Worklist());
        Assert.Equal(new[] { bioId }, (await Json(await tech.GetAsync($"{Lab}/access/me")))["allowedSectionIds"]!.AsArray().Select(s => S(s)));

        // чужий підрозділ: введення й читання заборонені, свій — дозволені
        await Status(await tech.PutAsJsonAsync($"{Lab}/results/{order.Test(hemTest)}", new { numericValue = 5.0 }), HttpStatusCode.Forbidden, "підрозділ");
        await Status(await tech.GetAsync($"{Lab}/results/{order.Test(hemTest)}"), HttpStatusCode.Forbidden, "підрозділ");
        await Status(await tech.PutAsJsonAsync($"{Lab}/results/{order.Test(bioTest)}", new { numericValue = 5.0 }), HttpStatusCode.OK);
        // «Робота за направленнями» теж не показує чужий підрозділ
        Assert.DoesNotContain(hemTest, (await Json(await tech.GetAsync($"{Lab}/work/by-service?status=all"))).ToJsonString());
        // адміністратор обмежень не має
        await Status(await Admin.GetAsync($"{Lab}/results/{order.Test(hemTest)}"), HttpStatusCode.OK);

        // знімаємо обмеження — бачить усе
        await Json(await Admin.PutAsJsonAsync($"{Lab}/access/employees/{id}", new { sectionIds = Array.Empty<string>() }));
        Assert.Equal(new[] { bioTest, hemTest }.OrderBy(c => c), await Worklist());
        await Status(await tech.GetAsync($"{Lab}/results/{order.Test(hemTest)}"), HttpStatusCode.OK);
    }

    // ================================================================== звіти

    [Fact, Trait("TZ", "FR-TND-014")]
    public async Task Report_with_rules_is_hidden_from_the_catalog_and_returns_403_for_other_roles_while_any_employee_role_counts()
    {
        async Task<List<string>> Catalog(HttpClient c) => (await Json(await c.GetAsync($"{Lab}/reports"))).AsArray().Select(r => S(r!["type"])).ToList();
        Assert.Contains("unperformed", await Catalog(Doctor));
        await Status(await Doctor.GetAsync($"{Lab}/reports/unperformed"), HttpStatusCode.OK);
        var (multi, _) = await NewEmployeeAsync(LabRoles.Technician, LabRoles.Doctor); // обраний профіль — лікаря, друга роль — лаборант
        try
        {
            await Json(await PutRules("REPORT", "unperformed", new { subjectType = "ROLE", subjectId = LabRoles.Technician, canRead = true }));
            // лікар: звіту немає в каталозі, відкрити не може; інші звіти не зачеплено
            Assert.DoesNotContain("unperformed", await Catalog(Doctor));
            Assert.Contains("load", await Catalog(Doctor));
            await Status(await Doctor.GetAsync($"{Lab}/reports/unperformed"), HttpStatusCode.Forbidden, "недоступний");
            await Status(await Doctor.GetAsync($"{Lab}/reports/load"), HttpStatusCode.OK);
            Assert.Contains("unperformed", (await Json(await Doctor.GetAsync($"{Lab}/access/me")))["hiddenReports"]!.AsArray().Select(r => S(r)));
            // лаборант і адміністратор — можуть
            Assert.Contains("unperformed", await Catalog(Tech));
            await Status(await Tech.GetAsync($"{Lab}/reports/unperformed"), HttpStatusCode.OK);
            Assert.Contains("unperformed", await Catalog(Admin));
            // співробітник з ролями «лікар» і «лаборант» отримує звіт за другою роллю
            Assert.Contains("unperformed", await Catalog(multi));
            await Status(await multi.GetAsync($"{Lab}/reports/unperformed"), HttpStatusCode.OK);
        }
        finally
        {
            await Json(await PutRules("REPORT", "unperformed"));
        }
        Assert.Contains("unperformed", await Catalog(Doctor));
        await Status(await Doctor.GetAsync($"{Lab}/reports/unperformed"), HttpStatusCode.OK);
    }

    // ================================================================== довідники

    [Fact, Trait("TZ", "FR-TND-014")]
    public async Task Dictionary_actions_follow_role_flags_on_top_of_operation_rights()
    {
        var registrar = _f.As(DemoDataSeeder.Registrar);
        var code = "ACR" + U();
        var created = await Json(await Doctor.PostAsJsonAsync($"{Lab}/dictionaries/rejection-reasons", new { code, name = "Причина прав", category = "OTHER" }));
        var rid = S(created["id"]);
        object Body(string name) => new { code, name, category = "OTHER" };
        await Status(await registrar.GetAsync($"{Lab}/dictionaries/rejection-reasons"), HttpStatusCode.OK);
        try
        {
            // лікар: перегляд і створення, без зміни й видалення; лаборант: лише перегляд; реєстратора в правилах немає
            await Json(await PutRules("DICTIONARY", "rejection-reasons",
                new { subjectType = "ROLE", subjectId = LabRoles.Doctor, canRead = true, canCreate = true, canUpdate = false, canDelete = false },
                new { subjectType = "ROLE", subjectId = LabRoles.Technician, canRead = true }));
            await Status(await Doctor.PostAsJsonAsync($"{Lab}/dictionaries/rejection-reasons", new { code = "ACS" + U(), name = "Ще причина", category = "OTHER" }), HttpStatusCode.Created);
            await Status(await Doctor.PutAsJsonAsync($"{Lab}/dictionaries/rejection-reasons/{rid}", Body("Змінено")), HttpStatusCode.Forbidden, "зміну записів");
            await Status(await Doctor.DeleteAsync($"{Lab}/dictionaries/rejection-reasons/{rid}"), HttpStatusCode.Forbidden);
            await Status(await Tech.GetAsync($"{Lab}/dictionaries/rejection-reasons"), HttpStatusCode.OK);
            await Status(await Tech.GetAsync($"{Lab}/dictionaries/rejection-reasons/{rid}"), HttpStatusCode.OK);
            await Status(await registrar.GetAsync($"{Lab}/dictionaries/rejection-reasons"), HttpStatusCode.Forbidden, "перегляд");
            await Status(await registrar.GetAsync($"{Lab}/dictionaries/rejection-reasons/export"), HttpStatusCode.Forbidden);
            // інші довідники не зачеплено
            await Status(await registrar.GetAsync($"{Lab}/dictionaries/cancel-reasons"), HttpStatusCode.OK);
            var mine = (await Json(await Doctor.GetAsync($"{Lab}/access/me")))["dictionaries"]!["rejection-reasons"]!;
            Assert.True(mine["create"]!.GetValue<bool>());
            Assert.False(mine["update"]!.GetValue<bool>());
            // адміністратор обмежень не має
            await Status(await Admin.PutAsJsonAsync($"{Lab}/dictionaries/rejection-reasons/{rid}", Body("Змінено адміном")), HttpStatusCode.OK);

            // дозволяємо лікарю зміну — працює
            await Json(await PutRules("DICTIONARY", "rejection-reasons", new { subjectType = "ROLE", subjectId = LabRoles.Doctor, canRead = true, canCreate = true, canUpdate = true }));
            await Status(await Doctor.PutAsJsonAsync($"{Lab}/dictionaries/rejection-reasons/{rid}", Body("Змінено лікарем")), HttpStatusCode.OK);
        }
        finally
        {
            await Json(await PutRules("DICTIONARY", "rejection-reasons"));
        }
        await Status(await registrar.GetAsync($"{Lab}/dictionaries/rejection-reasons"), HttpStatusCode.OK);
    }

    [Fact, Trait("TZ", "FR-TND-014")]
    public async Task Rules_are_listed_with_the_catalog_of_the_twelve_roles_and_changes_are_audited()
    {
        try
        {
            await Json(await PutRules("REPORT", "cito", new { subjectType = "ROLE", subjectId = LabRoles.Doctor }));
            var all = await Json(await Admin.GetAsync($"{Lab}/access/rules?resourceType=REPORT"));
            Assert.Contains(all["rules"]!.AsArray(), r => S(r!["resourceCode"]) == "cito" && S(r["subjectId"]) == LabRoles.Doctor);
            Assert.Contains(all["catalog"]!["reports"]!.AsArray(), r => S(r!["type"]) == "cito");
            Assert.Contains(all["catalog"]!["dictionaries"]!.AsArray(), d => S(d) == "tests");
            var roles = all["catalog"]!["roles"]!.AsArray();
            Assert.Equal(LabRoles.All, roles.Select(r => S(r!["code"])));
            Assert.All(roles, r => Assert.False(string.IsNullOrWhiteSpace(S(r!["name"]))));
            var audit = await Json(await Admin.GetAsync($"{Lab}/audit?entity=lab_access_rule&pageSize=20"));
            Assert.Contains(audit["items"]!.AsArray(), a => S(a!["action"]) == "ACCESS_RULES" && S(a["entityId"]) == "REPORT:cito");
        }
        finally
        {
            await Json(await PutRules("REPORT", "cito"));
        }
    }

    // ================================================================== групи функцій

    private static async Task<bool> GroupDenied(HttpResponseMessage r) =>
        r.StatusCode == HttpStatusCode.Forbidden && System.Text.RegularExpressions.Regex.Unescape(await r.Content.ReadAsStringAsync()).Contains("Група «");

    private Task<HttpResponseMessage> PutGroup(string code, params object[] rules) =>
        Admin.PutAsJsonAsync($"{Lab}/access/rules", new { resourceType = "GROUP", resourceCode = code, rules });

    /// <summary>Група, маршрут, співробітник, якого правило обмежує, і роль/співробітник, яким правило дозволяє (обидва мають право операції маршруту).</summary>
    public static IEnumerable<object[]> GroupRoutes => new[]
    {
        new object[] { "batches", "worklist/batches", DemoDataSeeder.Technician, LabRoles.Doctor, DemoDataSeeder.Doctor },
        new object[] { "microbiology", "microbiology/cultures", DemoDataSeeder.Technician, LabRoles.Doctor, DemoDataSeeder.Doctor },
        new object[] { "pathology", "pathology/summary", DemoDataSeeder.Histotechnician, LabRoles.Pathologist, DemoDataSeeder.Pathologist },
        new object[] { "equipment", "calibrations", DemoDataSeeder.Technician, LabRoles.Doctor, DemoDataSeeder.Doctor },
        new object[] { "qc", "qc/materials", DemoDataSeeder.Technician, LabRoles.Doctor, DemoDataSeeder.Doctor },
        new object[] { "warehouse", "reagents/lots", DemoDataSeeder.Technician, LabRoles.Doctor, DemoDataSeeder.Doctor }
    };

    [Fact, Trait("TZ", "FR-TND-014")]
    public async Task Access_catalog_lists_the_rights_groups_and_rejects_an_unknown_group()
    {
        var rules = await Json(await Admin.GetAsync($"{Lab}/access/rules"));
        var codes = rules["catalog"]!["groups"]!.AsArray().Select(g => S(g!["code"])).ToList();
        Assert.Equal(GroupRoutes.Select(g => (string)g[0]), codes);
        Assert.All(rules["catalog"]!["groups"]!.AsArray(), g => Assert.False(string.IsNullOrWhiteSpace(S(g!["title"]))));
        await Status(await PutGroup("no-such-group", new { subjectType = "ROLE", subjectId = LabRoles.Doctor }), HttpStatusCode.BadRequest, "resourceCode");
        await Status(await Tech.PutAsJsonAsync($"{Lab}/access/rules", new { resourceType = "GROUP", resourceCode = "qc", rules = Array.Empty<object>() }), HttpStatusCode.Forbidden);
    }

    [Theory, Trait("TZ", "FR-TND-014")]
    [MemberData(nameof(GroupRoutes))]
    public async Task Group_rules_limit_the_route_group_to_listed_roles_and_can_be_cleared(string group, string route, string deniedEmployee, string allowedRole, string allowedEmployee)
    {
        var denied = _f.As(deniedEmployee);
        var allowed = _f.As(allowedEmployee);
        try
        {
            // без правил групи — ніхто не обмежений
            await Status(await denied.GetAsync($"{Lab}/{route}"), HttpStatusCode.OK);
            Assert.Null((await Json(await denied.GetAsync($"{Lab}/access/me")))["groups"]![group]);

            // правило «лише одна роль»: інший співробітник втрачає групу, роль із правила й адміністратор — ні
            await Json(await PutGroup(group, new { subjectType = "ROLE", subjectId = allowedRole, canRead = true, canCreate = true, canUpdate = true, canDelete = true }));
            var r = await denied.GetAsync($"{Lab}/{route}");
            Assert.True(await GroupDenied(r), $"мав бути 403 групи для {route}: {(int)r.StatusCode}");
            await Status(await allowed.GetAsync($"{Lab}/{route}"), HttpStatusCode.OK);
            await Status(await Admin.GetAsync($"{Lab}/{route}"), HttpStatusCode.OK); // адміністратор себе не блокує
            var me = await Json(await denied.GetAsync($"{Lab}/access/me"));
            Assert.False(me["groups"]![group]!["read"]!.GetValue<bool>());
            Assert.False(me["groups"]![group]!["write"]!.GetValue<bool>());
            Assert.Contains((await Json(await Admin.GetAsync($"{Lab}/access/rules?resourceType=GROUP")))["rules"]!.AsArray(), x => S(x!["resourceCode"]) == group);
        }
        finally
        {
            await PutGroup(group);
        }
        await Status(await denied.GetAsync($"{Lab}/{route}"), HttpStatusCode.OK); // після очищення правил доступ відновлено
    }

    [Fact, Trait("TZ", "FR-TND-014")]
    public async Task Group_rule_counts_any_role_of_a_multi_role_employee()
    {
        var (multi, _) = await NewEmployeeAsync(LabRoles.Technician, LabRoles.Doctor); // обраний профіль — лікаря
        try
        {
            await Json(await PutGroup("qc", new { subjectType = "ROLE", subjectId = LabRoles.Technician, canRead = true }));
            Assert.True(await GroupDenied(await Doctor.GetAsync($"{Lab}/qc/materials")));
            await Status(await multi.GetAsync($"{Lab}/qc/materials"), HttpStatusCode.OK);
        }
        finally { await PutGroup("qc"); }
    }

    [Fact, Trait("TZ", "FR-TND-014")]
    public async Task Group_read_only_rule_allows_viewing_but_blocks_changes_until_a_write_flag_is_given()
    {
        try
        {
            await Json(await PutGroup("batches", new { subjectType = "ROLE", subjectId = LabRoles.Technician, canRead = true }));
            await Status(await Tech.GetAsync($"{Lab}/worklist/batches"), HttpStatusCode.OK);
            var del = await Tech.DeleteAsync($"{Lab}/worklist/batches/{Guid.NewGuid()}");
            Assert.True(await GroupDenied(del), $"запис без прапорця має блокуватися групою: {(int)del.StatusCode}");
            Assert.Contains("зміну даних", System.Text.RegularExpressions.Regex.Unescape(await del.Content.ReadAsStringAsync()));
            var me = await Json(await Tech.GetAsync($"{Lab}/access/me"));
            Assert.True(me["groups"]!["batches"]!["read"]!.GetValue<bool>());
            Assert.False(me["groups"]!["batches"]!["write"]!.GetValue<bool>());

            await Json(await PutGroup("batches", new { subjectType = "ROLE", subjectId = LabRoles.Technician, canRead = true, canDelete = true }));
            Assert.False(await GroupDenied(await Tech.DeleteAsync($"{Lab}/worklist/batches/{Guid.NewGuid()}")));
        }
        finally { await PutGroup("batches"); }
    }

    // ================================================================== FR-TND-015: диспетчерський пост

    private async Task<JsonNode> BoardAsync(HttpClient? c = null) => await Json(await (c ?? Admin).GetAsync($"{Lab}/dispatch/board"));
    private static JsonNode? Panel(JsonNode board, string code) => board["panels"]!.AsArray().FirstOrDefault(p => S(p!["code"]) == code);
    private static List<string> OrderIds(JsonNode? panel) => panel!["items"]!.AsArray().Select(i => S(i!["orderId"])).ToList();

    /// <summary>Строк направлення для табло — найпізніша планова готовність його тестів (планувальник дат: календар, 17:00, CITO 45 хв).</summary>
    private async Task<DateTime> PlannedReadyAsync(string orderId)
    {
        var detail = await Json(await Admin.GetAsync($"{Lab}/orders/{orderId}"));
        return detail["tests"]!.AsArray().Where(t => t!["plannedReadyAt"] != null).Max(t => DateTimeOffset.Parse(S(t!["plannedReadyAt"])).UtcDateTime);
    }

    private static int MinutesLate(DateTime due) => (int)(DateTime.UtcNow - due).TotalMinutes;

    /// <summary>Типові налаштування: усі панелі, пороги й інтервал за замовчуванням (тести не лишають змін у спільній базі).</summary>
    private async Task ResetDispatchAsync()
    {
        var panels = DispatchPanels.All.Select((code, i) =>
        {
            var (warn, crit) = DispatchPanels.DefaultThresholds(code);
            return new { code, title = "", isEnabled = true, displayOrder = i * 10, warnMinutes = warn, critMinutes = crit, maxRows = 200 };
        }).ToArray();
        await Json(await Admin.PutAsJsonAsync($"{Lab}/dispatch/config", new { refreshSeconds = 30, defaultSlaHours = 24, citoSlaHours = 2, panels }));
    }

    [Fact, Trait("TZ", "FR-TND-015")]
    public async Task Dispatch_overdue_and_cito_panels_list_the_right_orders_with_overdue_minutes_and_severity()
    {
        await ResetDispatchAsync();
        var fresh = await LabFlow.ReceivedOrder(_f, new[] { "K" });
        // строк — планова готовність (17:00 дня постановки з урахуванням календаря): 5 діб тому — гарантовано прострочено
        var overdue = await LabFlow.ReceivedOrder(_f, new[] { "K" }, orderedAt: DateTime.UtcNow.AddDays(-5));
        var citoFresh = await LabFlow.ReceivedOrder(_f, new[] { "K" }, cito: true);
        var citoLate = await LabFlow.ReceivedOrder(_f, new[] { "K" }, cito: true, orderedAt: DateTime.UtcNow.AddHours(-3)); // CITO: реєстрація + 45 хв → прострочено
        var overdueDue = await PlannedReadyAsync(overdue.OrderId);
        var citoLateDue = await PlannedReadyAsync(citoLate.OrderId);

        var board = await BoardAsync();
        Assert.Equal(30, board["refreshSeconds"]!.GetValue<int>());
        Assert.Equal(DispatchPanels.All.Length, board["panels"]!.AsArray().Count);

        var overduePanel = Panel(board, "OVERDUE")!;
        var ids = OrderIds(overduePanel);
        Assert.Contains(overdue.OrderId, ids);
        Assert.Contains(citoLate.OrderId, ids);
        Assert.DoesNotContain(fresh.OrderId, ids);
        Assert.DoesNotContain(citoFresh.OrderId, ids);
        var late = overduePanel["items"]!.AsArray().Single(i => S(i!["orderId"]) == overdue.OrderId)!;
        Assert.InRange(late["overdueMinutes"]!.GetValue<int>(), MinutesLate(overdueDue) - 3, MinutesLate(overdueDue) + 1);
        Assert.True(late["overdueMinutes"]!.GetValue<int>() > 120);
        Assert.Equal("crit", S(late["severity"]));
        var citoLateItem = overduePanel["items"]!.AsArray().Single(i => S(i!["orderId"]) == citoLate.OrderId)!;
        Assert.InRange(citoLateItem["overdueMinutes"]!.GetValue<int>(), MinutesLate(citoLateDue) - 3, MinutesLate(citoLateDue) + 1);
        Assert.True(citoLateItem["isCito"]!.GetValue<bool>());
        Assert.Equal("crit", S(overduePanel["severity"]));
        var minutes = overduePanel["items"]!.AsArray().Select(i => i!["overdueMinutes"]!.GetValue<int>()).ToList();
        Assert.Equal(minutes.OrderByDescending(m => m), minutes); // від найбільшого запізнення

        var citoPanel = Panel(board, "CITO")!;
        var citoIds = OrderIds(citoPanel);
        Assert.Contains(citoFresh.OrderId, citoIds);
        Assert.Contains(citoLate.OrderId, citoIds);
        Assert.DoesNotContain(fresh.OrderId, citoIds);
        Assert.True(citoPanel["items"]!.AsArray().Single(i => S(i!["orderId"]) == citoLate.OrderId)!["overdue"]!.GetValue<bool>());
        Assert.False(citoPanel["items"]!.AsArray().Single(i => S(i!["orderId"]) == citoFresh.OrderId)!["overdue"]!.GetValue<bool>());

        var stages = Panel(board, "STAGES")!;
        Assert.True(stages["stages"]!.AsArray().Sum(s => s!["orders"]!.GetValue<int>()) >= 4);
        Assert.NotEmpty(stages["samples"]!.AsArray());

        // скасоване направлення зникає з прострочених
        await Json(await Admin.PostAsJsonAsync($"{Lab}/orders/{overdue.OrderId}/cancel", new { reason = "Диспетчерський пост: перевірка" }));
        Assert.DoesNotContain(overdue.OrderId, OrderIds(Panel(await BoardAsync(), "OVERDUE")));
    }

    [Fact, Trait("TZ", "FR-TND-015")]
    public async Task Dispatch_panels_thresholds_order_titles_and_refresh_are_configured_by_admin_and_applied_to_the_board()
    {
        try
        {
            await ResetDispatchAsync();
            // 6 діб тому: прострочення гарантоване, але менше 9000 хв (6,25 доби) за будь-якого дня тижня
            var overdue = await LabFlow.ReceivedOrder(_f, new[] { "K" }, orderedAt: DateTime.UtcNow.AddDays(-6));
            var lateBy = MinutesLate(await PlannedReadyAsync(overdue.OrderId));
            Assert.InRange(lateBy, 200, 8900);

            // налаштування читає персонал, змінює лише адміністратор (DispatchConfigure)
            var cfg = await Json(await Tech.GetAsync($"{Lab}/dispatch/config"));
            Assert.Equal(30, cfg["refreshSeconds"]!.GetValue<int>());
            Assert.Equal(DispatchPanels.All.Length, cfg["panels"]!.AsArray().Count);
            await Status(await Tech.PutAsJsonAsync($"{Lab}/dispatch/config", new { refreshSeconds = 20 }), HttpStatusCode.Forbidden);

            // перевірки: інтервал 10…60 с, пороги, невідома панель
            await Status(await Admin.PutAsJsonAsync($"{Lab}/dispatch/config", new { refreshSeconds = 5 }), HttpStatusCode.BadRequest, "refreshSeconds");
            await Status(await Admin.PutAsJsonAsync($"{Lab}/dispatch/config", new { refreshSeconds = 120 }), HttpStatusCode.BadRequest, "refreshSeconds");
            await Status(await Admin.PutAsJsonAsync($"{Lab}/dispatch/config", new { panels = new[] { new { code = "OVERDUE", warnMinutes = 90, critMinutes = 30 } } }), HttpStatusCode.BadRequest, "panels");
            await Status(await Admin.PutAsJsonAsync($"{Lab}/dispatch/config", new { panels = new[] { new { code = "NOPE", warnMinutes = 1 } } }), HttpStatusCode.BadRequest, "panels");

            // високий поріг: запізнення менше 9000 хв не показується
            await Json(await Admin.PutAsJsonAsync($"{Lab}/dispatch/config", new { refreshSeconds = 20, panels = new[] { new { code = "OVERDUE", warnMinutes = 9000, critMinutes = 10000 } } }));
            var board = await BoardAsync(Tech);
            Assert.Equal(20, board["refreshSeconds"]!.GetValue<int>());
            Assert.DoesNotContain(overdue.OrderId, OrderIds(Panel(board, "OVERDUE")));
            // нижчий поріг: з'являється з рівнем «увага»
            await Json(await Admin.PutAsJsonAsync($"{Lab}/dispatch/config", new { panels = new[] { new { code = "OVERDUE", warnMinutes = lateBy - 100, critMinutes = lateBy + 600 } } }));
            Assert.Equal("warn", S(Panel(await BoardAsync(), "OVERDUE")!["items"]!.AsArray().Single(i => S(i!["orderId"]) == overdue.OrderId)!["severity"]));

            // вимкнена панель зникає, порядок і назву задає адміністратор
            await Json(await Admin.PutAsJsonAsync($"{Lab}/dispatch/config", new
            {
                panels = new object[] { new { code = "CITO", isEnabled = false }, new { code = "ANALYZERS", displayOrder = -5, title = "Прилади лабораторії" } }
            }));
            var arranged = await BoardAsync();
            Assert.Null(Panel(arranged, "CITO"));
            Assert.Equal("ANALYZERS", S(arranged["panels"]![0]!["code"]));
            Assert.Equal("Прилади лабораторії", S(arranged["panels"]![0]!["title"]));
            Assert.Equal(DispatchPanels.All.Length - 1, arranged["panels"]!.AsArray().Count);

            // строк виконання за замовчуванням зберігається, але планова готовність тестів має перевагу (контракт: строк — PlannedReadyAt)
            var sla = await Json(await Admin.PutAsJsonAsync($"{Lab}/dispatch/config", new { defaultSlaHours = 48, panels = new[] { new { code = "OVERDUE", warnMinutes = 0, critMinutes = 60 } } }));
            Assert.Equal(48, sla["defaultSlaHours"]!.GetValue<int>());
            Assert.Equal("crit", S(Panel(await BoardAsync(), "OVERDUE")!["items"]!.AsArray().Single(i => S(i!["orderId"]) == overdue.OrderId)!["severity"]));

            var audit = await Json(await Admin.GetAsync($"{Lab}/audit?entity=lab_dispatch_panel&pageSize=20"));
            Assert.Contains(audit["items"]!.AsArray(), a => S(a!["action"]) == "DISPATCH_CONFIG");
        }
        finally
        {
            await ResetDispatchAsync();
        }
    }

    [Fact, Trait("TZ", "FR-TND-015")]
    public async Task Dispatch_analyzers_panel_shows_connector_heartbeat_and_analyzer_state()
    {
        await ResetDispatchAsync();
        var connector = await LabFlow.NewConnector(_f, "Диспетчер-коннектор " + U());
        var analyzerId = await LabFlow.NewAnalyzer(_f, connector.Id);
        JsonNode Conn(JsonNode board) => Panel(board, "ANALYZERS")!["connectors"]!.AsArray().Single(c => S(c!["id"]) == connector.Id)!;

        Assert.True(Conn(await BoardAsync())["isOnline"]!.GetValue<bool>());
        // тиша 10 хв (поріг «увага» 5, «критично» 30) → warn; 45 хв → crit
        await Db(async db => { (await db.Connectors.FirstAsync(c => c.Id == connector.Id)).LastHeartbeatAt = DateTime.UtcNow.AddMinutes(-10); return await db.SaveChangesAsync(); });
        var warn = Conn(await BoardAsync());
        Assert.False(warn["isOnline"]!.GetValue<bool>());
        Assert.Equal("warn", S(warn["severity"]));
        await Db(async db => { (await db.Connectors.FirstAsync(c => c.Id == connector.Id)).LastHeartbeatAt = DateTime.UtcNow.AddMinutes(-45); return await db.SaveChangesAsync(); });
        Assert.Equal("crit", S(Conn(await BoardAsync())["severity"]));

        // прилад офлайн понад 30 хв — crit; на обслуговуванні — «увага»
        await Db(async db => { var a = await db.Analyzers.FirstAsync(x => x.Id == analyzerId); a.IsOnline = false; a.OfflineSince = DateTime.UtcNow.AddMinutes(-50); return await db.SaveChangesAsync(); });
        var row = Panel(await BoardAsync(), "ANALYZERS")!["analyzers"]!.AsArray().Single(a => S(a!["id"]) == analyzerId)!;
        Assert.False(row["isOnline"]!.GetValue<bool>());
        Assert.InRange(row["offlineMinutes"]!.GetValue<int>(), 49, 52);
        Assert.Equal("crit", S(row["severity"]));
        await Db(async db => { var a = await db.Analyzers.FirstAsync(x => x.Id == analyzerId); a.IsOnline = true; a.OfflineSince = null; a.ServiceStatus = AnalyzerServiceStatuses.Maintenance; return await db.SaveChangesAsync(); });
        Assert.Equal("warn", S(Panel(await BoardAsync(), "ANALYZERS")!["analyzers"]!.AsArray().Single(a => S(a!["id"]) == analyzerId)!["severity"]));
    }

    [Fact, Trait("TZ", "FR-TND-015")]
    public async Task Dispatch_criticals_and_queue_panels_show_open_critical_values_and_waiting_tickets()
    {
        await ResetDispatchAsync();
        var order = await LabFlow.ReceivedOrder(_f, new[] { "K" });
        var alertId = Guid.NewGuid().ToString();
        var closedId = Guid.NewGuid().ToString();
        var serviceId = Guid.NewGuid().ToString();
        var day = DateTime.UtcNow.ToString("yyyy-MM-dd");
        await Db(async db =>
        {
            db.CriticalAlerts.Add(new LabCriticalAlert { Id = alertId, ResultId = Guid.NewGuid().ToString(), OrderTestId = order.Test("K"), OrderId = order.OrderId, PatientId = order.PatientId, TestCode = "K", Flag = "CRIT_HIGH", Status = CriticalAlertStatuses.Open, DetectedAt = DateTime.UtcNow.AddMinutes(-40), EscalateAt = DateTime.UtcNow.AddMinutes(10) });
            db.CriticalAlerts.Add(new LabCriticalAlert { Id = closedId, ResultId = Guid.NewGuid().ToString(), OrderTestId = order.Test("K"), OrderId = order.OrderId, PatientId = order.PatientId, TestCode = "K", Flag = "CRIT_LOW", Status = CriticalAlertStatuses.Acknowledged, DetectedAt = DateTime.UtcNow.AddMinutes(-40), EscalateAt = DateTime.UtcNow });
            db.QueueServices.Add(new LabQueueService { Id = serviceId, Code = "D" + U()[..5], Name = "Диспетчерська послуга", SlaMinutes = 15 });
            for (var i = 0; i < 3; i++)
                db.QueueTickets.Add(new LabQueueTicket { ServiceId = serviceId, ServiceCode = "D", QueueDay = day, Number = "D-" + (100 + i), Seq = 100 + i, AccessCode = "DSP" + Guid.NewGuid().ToString("N")[..10].ToUpper(), Status = QueueTicketStatuses.Waiting, IssuedAt = DateTime.UtcNow.AddMinutes(-40 + i), WaitingSince = DateTime.UtcNow.AddMinutes(-40 + i) });
            return await db.SaveChangesAsync();
        });

        var board = await BoardAsync();
        var crit = Panel(board, "CRITICALS")!;
        var alert = crit["items"]!.AsArray().Single(a => S(a!["alertId"]) == alertId)!;
        Assert.Equal(order.OrderId, S(alert["orderId"]));
        Assert.InRange(alert["ageMinutes"]!.GetValue<int>(), 39, 42);
        Assert.Equal("crit", S(alert["severity"])); // 40 хв без дзвінка при порозі 30
        Assert.DoesNotContain(crit["items"]!.AsArray(), a => S(a!["alertId"]) == closedId);

        var queue = Panel(board, "QUEUE")!["items"]!.AsArray().Single(i => S(i!["serviceId"]) == serviceId)!;
        Assert.Equal(3, queue["waiting"]!.GetValue<int>());
        Assert.InRange(queue["oldestWaitMinutes"]!.GetValue<int>(), 39, 42);
        Assert.Equal("crit", S(queue["severity"]));

        await Db(async db => { (await db.CriticalAlerts.FirstAsync(a => a.Id == alertId)).Status = CriticalAlertStatuses.Acknowledged; return await db.SaveChangesAsync(); });
        Assert.DoesNotContain(Panel(await BoardAsync(), "CRITICALS")!["items"]!.AsArray(), a => S(a!["alertId"]) == alertId);
    }

    [Fact, Trait("TZ", "FR-TND-015")]
    public async Task Dispatch_sections_panel_counts_waiting_tests_per_section_and_respects_the_employee_section_access()
    {
        await ResetDispatchAsync();
        var (aId, aTest) = await SectionWithTestAsync("DP");
        var (bId, bTest) = await SectionWithTestAsync("DP");
        // строк — планова готовність за робочим календарем (вихідні не рахуються): «−30 год» у неділю чи понеділок ще не прострочене,
        // тож направлення шестиденної давнини — прострочені в будь-який день тижня
        var late = await LabFlow.ReceivedOrder(_f, new[] { aTest, bTest }, orderedAt: DateTime.UtcNow.AddDays(-6));
        var lateA = await LabFlow.ReceivedOrder(_f, new[] { aTest }, orderedAt: DateTime.UtcNow.AddDays(-6).AddHours(-1)); // лише підрозділ A

        var sections = Panel(await BoardAsync(), "SECTIONS")!["items"]!.AsArray();
        var a = sections.Single(s => S(s!["sectionId"]) == aId)!;
        var b = sections.Single(s => S(s!["sectionId"]) == bId)!;
        Assert.Equal(2, a["tests"]!.GetValue<int>());
        Assert.Equal(1, b["tests"]!.GetValue<int>());
        Assert.Equal(2, a["overdueOrders"]!.GetValue<int>());
        Assert.Equal(1, b["overdueOrders"]!.GetValue<int>());

        // співробітник з доступом лише до підрозділу B бачить лише B і направлення з тестами B
        var (restricted, employeeId) = await NewEmployeeAsync(LabRoles.Technician);
        await Json(await Admin.PutAsJsonAsync($"{Lab}/access/employees/{employeeId}", new { sectionIds = new[] { bId } }));
        var mine = await BoardAsync(restricted);
        var mySections = Panel(mine, "SECTIONS")!["items"]!.AsArray();
        Assert.Equal(new[] { bId }, mySections.Select(s => S(s!["sectionId"])));
        var myOverdue = OrderIds(Panel(mine, "OVERDUE"));
        Assert.Contains(late.OrderId, myOverdue);
        Assert.DoesNotContain(lateA.OrderId, myOverdue);
        Assert.Contains(lateA.OrderId, OrderIds(Panel(await BoardAsync(), "OVERDUE")));
    }

    [Fact, Trait("TZ", "FR-TND-015")]
    public async Task Dispatch_board_follows_the_dispatch_read_right()
    {
        await Status(await Tech.GetAsync($"{Lab}/dispatch/board"), HttpStatusCode.OK);
        await Status(await Doctor.GetAsync($"{Lab}/dispatch/board"), HttpStatusCode.OK);
        await Status(await _f.As(DemoDataSeeder.LabHead).GetAsync($"{Lab}/dispatch/board"), HttpStatusCode.OK);
        await Status(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Lab}/dispatch/board"), HttpStatusCode.Forbidden); // реєстратор без DispatchRead
        await Status(await _f.As(DemoDataSeeder.Nurse).GetAsync($"{Lab}/dispatch/board"), HttpStatusCode.Forbidden); // ReportsRead у медсестри є, DispatchRead немає
        await Status(await _f.As(DemoDataSeeder.Courier).GetAsync($"{Lab}/dispatch/board"), HttpStatusCode.Forbidden);
        await Status(await _f.CreateClient().GetAsync($"{Lab}/dispatch/board"), HttpStatusCode.Unauthorized);
    }
}
