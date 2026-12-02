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
public class PathologyApiTests
{
    private const string Api = "/api/v1/lab/";
    private const string B = "/api/v1/lab/pathology";
    private readonly LisApiFactory _f;
    public PathologyApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Registrar => _f.As(DemoDataSeeder.Registrar);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Pathologist => _f.As(DemoDataSeeder.Pathologist);
    private HttpClient Histotech => _f.As(DemoDataSeeder.Histotechnician);
    private HttpClient Nurse => _f.As(DemoDataSeeder.Nurse);
    private HttpClient Courier => _f.As(DemoDataSeeder.Courier);

    private static string S(JsonNode? n) => n!.GetValue<string>();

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
        return string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private async Task<T> Db<T>(string tenantId, Func<LisDbContext, Task<T>> f)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, () => f(db));
    }

    private async Task<List<string>> Events(string orderId, string? tenantId = null) =>
        await Db(tenantId ?? _f.TenantId, db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == orderId).OrderBy(e => e.At).Select(e => e.Event).ToListAsync());

    private static async Task<string> NewPatient(HttpClient client, string lastName = "Гістологічна") =>
        S((await Json(await client.PostAsJsonAsync(Api + "patients", new { lastName, firstName = "Олена " + Guid.NewGuid().ToString("N")[..6], birthDate = "1971-05-14", gender = "F" })))["id"]);

    private static object Container(string mark, string what, double fixedHoursAgo = 12, bool labeled = true) =>
        new { mark, description = what, fixative = "10% нейтральний формалін", fixationStartAt = DateTime.UtcNow.AddHours(-fixedHoursAgo), labeled };

    private static object ReferralBody(string patientId, string kind, object[] containers, object? external = null, string? misReferralId = null, string? cytoMaterial = null, int? cycleDay = null) => new
    {
        type = "PATHOLOGY", misReferralId = misReferralId ?? Guid.NewGuid().ToString(), referralNumber = "ПГД-НП-" + Random.Shared.Next(1000, 9999), patientId,
        department = "Онкохірургія", doctorName = "Ткаченко В. Ю.", priority = kind == PathKinds.Cito ? "CITO" : "ROUTINE",
        pathology = new
        {
            kind = kind == PathKinds.Cito ? PathKinds.Biopsy : kind, operationId = Guid.NewGuid().ToString(), clinicalDiagnosis = "C50.4 Злоякісне новоутворення молочної залози", clinicalData = "Пухлина 2 см",
            operationText = "Секторальна резекція", markingText = $"{containers.Length} контейнери", objects = containers, external, cytoMaterial, cycleDay,
            form014 = new { facility = "КНП «Обласний онкологічний центр»" }
        }
    };

    private async Task<JsonNode> Refer(string patientId, string kind, object[] containers, object? external = null, HttpClient? client = null, string? misReferralId = null)
    {
        var r = await (client ?? Doctor).PostAsJsonAsync(Api + "mis/referrals", ReferralBody(patientId, kind, containers, external, misReferralId));
        Assert.True(r.StatusCode == HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return await Json(r);
    }

    private static async Task<JsonNode> Incoming(HttpClient client, string id) =>
        (await Json(await client.GetAsync($"{B}/incoming"))).AsArray().Single(x => S(x!["id"]) == id)!;

    private static async Task<JsonNode> Accept(HttpClient client, JsonNode incoming) =>
        await Json(await client.PostAsJsonAsync($"{B}/incoming/{S(incoming["id"])}/accept", new { scannedBarcodes = incoming["objects"]!.AsArray().Select(o => S(o!["barcode"])).ToList() }));

    [Fact]
    public async Task Referral_with_two_containers_is_in_the_intake_queue_and_acceptance_numbers_the_case_and_tells_the_mis()
    {
        var patient = await NewPatient(Admin);
        var created = await Refer(patient, PathKinds.Biopsy, new[] { Container("1", "Тканина молочної залози"), Container("2", "Лімфатичний вузол") });
        var id = S(created["id"]);
        Assert.Equal(PathIntake.Incoming, S(created["intakeStatus"]));

        var item = await Incoming(Histotech, id);
        Assert.Equal(2, item["containers"]!.GetValue<int>());
        Assert.Equal(2, item["objects"]!.AsArray().Count);
        Assert.Equal(0, item["unlabeled"]!.GetValue<int>());
        Assert.All(item["objects"]!.AsArray(), o => Assert.StartsWith("PO", S(o!["barcode"])));
        Assert.Equal("КНП «Обласний онкологічний центр»", S(item["referral"]!["form014"]!["facility"]));
        Assert.Equal("INPATIENT", S(item["source"]));

        var accepted = await Accept(Histotech, item);
        Assert.Matches(@"^ПГД-\d{2}-\d{4}$", S(accepted["caseNo"]));
        Assert.Equal(PathIntake.Accepted, S(accepted["intakeStatus"]));
        Assert.Equal(OrderStatuses.Received, S(accepted["status"]));
        Assert.True(accepted["slaDueAt"]!.GetValue<DateTime>() > DateTime.UtcNow.AddDays(4));
        Assert.Contains(MisEvents.Received, await Events(id));
        Assert.DoesNotContain((await Json(await Histotech.GetAsync($"{B}/incoming"))).AsArray(), x => S(x!["id"]) == id);
        var log = await Db(_f.TenantId, db => db.PathStageLog.AsNoTracking().Where(l => l.OrderId == id).Select(l => l.Stage).ToListAsync());
        Assert.Equal(new[] { PathStages.Received }, log);
        await Problem(await Histotech.PostAsJsonAsync($"{B}/incoming/{id}/accept", new { scannedBarcodes = new string[0] }), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Over_fixed_and_under_fixed_material_shows_a_fixation_warning()
    {
        var patient = await NewPatient(Admin);
        var created = await Refer(patient, PathKinds.Operative, new[] { Container("1", "Матка", 100), Container("2", "Яєчник", 2), Container("3", "Маткова труба", 12) });
        var objects = (await Incoming(Histotech, S(created["id"])))["objects"]!.AsArray();
        Assert.Contains("більше за максимум 72 год", S(objects.Single(o => S(o!["mark"]) == "1")!["fixationWarning"]));
        Assert.Contains("менше за мінімум 6 год", S(objects.Single(o => S(o!["mark"]) == "2")!["fixationWarning"]));
        Assert.Null(objects.Single(o => S(o!["mark"]) == "3")!["fixationWarning"]);
        Assert.True(objects.Single(o => S(o!["mark"]) == "1")!["fixationHours"]!.GetValue<double>() >= 99.9);
    }

    [Fact]
    public async Task Unlabelled_container_blocks_acceptance_and_the_reject_reason_goes_to_the_mis()
    {
        var patient = await NewPatient(Admin);
        var created = await Refer(patient, PathKinds.Biopsy, new[] { Container("1", "Шийка матки"), Container("?", "Без маркування", labeled: false) });
        var id = S(created["id"]);
        var item = await Incoming(Histotech, id);
        Assert.Equal(1, item["unlabeled"]!.GetValue<int>());
        Assert.Equal("Маркування на контейнері відсутнє", S(item["objects"]!.AsArray().Single(o => !o!["labeled"]!.GetValue<bool>())!["problem"]));

        var refused = await Problem(await Histotech.PostAsJsonAsync($"{B}/incoming/{id}/accept", new { scannedBarcodes = item["objects"]!.AsArray().Select(o => S(o!["barcode"])).ToList() }), HttpStatusCode.UnprocessableEntity);
        Assert.Equal("container-unlabeled", S(refused["code"]));

        await Problem(await Histotech.PostAsJsonAsync($"{B}/incoming/{id}/reject", new { reason = " " }), HttpStatusCode.BadRequest);
        var rejected = await Json(await Histotech.PostAsJsonAsync($"{B}/incoming/{id}/reject", new { reason = "Контейнер без маркування", comment = "Контейнер №2 без підпису" }));
        Assert.Equal(PathIntake.Rejected, S(rejected["intakeStatus"]));
        Assert.Contains(MisEvents.Rejected, await Events(id));
        var payload = await Db(_f.TenantId, db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == id && e.Event == MisEvents.Rejected).Select(e => e.Payload).SingleAsync());
        Assert.Equal("Контейнер без маркування", S(JsonNode.Parse(payload!)!["reason"]));
        Assert.Equal("Контейнер №2 без підпису", S(JsonNode.Parse(payload!)!["comment"]));
        Assert.Equal(OrderStatuses.Rejected, await Db(_f.TenantId, db => db.Orders.AsNoTracking().Where(o => o.Id == id).Select(o => o.Status).SingleAsync()));
        await Problem(await Histotech.PostAsJsonAsync($"{B}/incoming/{id}/reject", new { reason = "Повторно" }), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Acceptance_needs_every_container_scanned_and_refuses_a_switched_off_material_type()
    {
        var patient = await NewPatient(Admin);
        var created = await Refer(patient, PathKinds.Biopsy, new[] { Container("1", "Шлунок"), Container("2", "Дванадцятипала кишка") });
        var item = await Incoming(Histotech, S(created["id"]));
        var first = S(item["objects"]!.AsArray()[0]!["barcode"]);
        var notScanned = await Problem(await Histotech.PostAsJsonAsync($"{B}/incoming/{S(created["id"])}/accept", new { scannedBarcodes = new[] { first } }), HttpStatusCode.UnprocessableEntity);
        Assert.Equal("containers-not-scanned", S(notScanned["code"]));
        Assert.Contains("№2", S(notScanned["detail"]));

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Db(tenantB.TenantId, async db =>
        {
            db.PathMaterialTypes.Add(new LabPathMaterialType { Code = PathKinds.Operative, Name = "Операційний матеріал", SlaDays = 7, BasePrice = 420m, IsActive = false });
            return await db.SaveChangesAsync();
        });
        var patientB = await NewPatient(adminB);
        var createdB = await Refer(patientB, PathKinds.Operative, new[] { Container("1", "Жовчний міхур") }, client: adminB);
        var switchedOff = await Problem(await adminB.PostAsJsonAsync($"{B}/incoming/{S(createdB["id"])}/accept", new { scannedBarcodes = (await Incoming(adminB, S(createdB["id"])))["objects"]!.AsArray().Select(o => S(o!["barcode"])).ToList() }), HttpStatusCode.Conflict);
        Assert.Contains("Операційний матеріал", S(switchedOff["detail"]));
        var item2 = await Incoming(Histotech, S(created["id"]));
        var accepted = await Accept(Histotech, item2);
        var due = accepted["slaDueAt"]!.GetValue<DateTime>();
        Assert.True(due > DateTime.UtcNow.AddDays(4) && due < DateTime.UtcNow.AddDays(10));
    }

    [Fact]
    public async Task Cito_referral_is_first_in_the_queue_due_in_cito_minutes_and_query_and_duplicate_are_handled()
    {
        var patient = await NewPatient(Admin);
        var routine = await Refer(patient, PathKinds.Biopsy, new[] { Container("1", "Шкіра") });
        var misId = Guid.NewGuid().ToString();
        var cito = await Refer(patient, PathKinds.Cito, new[] { Container("1", "Інтраопераційний фрагмент", 0.2) }, misReferralId: misId);
        Assert.True(cito["cito"]!.GetValue<bool>());
        Assert.Equal(PathKinds.Cito, S(cito["kind"]));
        var queue = (await Json(await Histotech.GetAsync($"{B}/incoming"))).AsArray();
        Assert.True(queue.ToList().FindIndex(x => S(x!["id"]) == S(cito["id"])) < queue.ToList().FindIndex(x => S(x!["id"]) == S(routine["id"])));

        var duplicate = await Problem(await Doctor.PostAsJsonAsync(Api + "mis/referrals", ReferralBody(patient, PathKinds.Biopsy, new[] { Container("1", "Шкіра") }, misReferralId: misId)), HttpStatusCode.Conflict);
        Assert.Equal("duplicate-referral", S(duplicate["code"]));

        await Problem(await Pathologist.PostAsJsonAsync($"{B}/incoming/{S(cito["id"])}/query", new { text = "" }), HttpStatusCode.BadRequest);
        Assert.True((await Json(await Pathologist.PostAsJsonAsync($"{B}/incoming/{S(cito["id"])}/query", new { text = "Уточніть час взяття матеріалу" })))["ok"]!.GetValue<bool>());
        Assert.Contains(MisEvents.Query, await Events(S(cito["id"])));

        var before = DateTime.UtcNow;
        var accepted = await Accept(Histotech, await Incoming(Histotech, S(cito["id"])));
        var due = accepted["slaDueAt"]!.GetValue<DateTime>();
        Assert.InRange(due, before.AddMinutes(19), DateTime.UtcNow.AddMinutes(21));
        Assert.Equal(900m, accepted["price"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task Direct_referral_of_a_consultation_accepts_external_slides_and_prices_them_per_slide()
    {
        var patient = await NewPatient(Admin);
        var created = await Json(await Pathologist.PostAsJsonAsync($"{B}/referrals", new
        {
            patientId = patient, kind = PathKinds.Consult, source = "PARTNER", partnerName = "Клініка «Здоров'я»", doctorName = "Мельник О. П.",
            external = new { institution = "ПАВ м. Житомир", number = "1234/26", slides = 6, blocks = 2 }
        }));
        Assert.Equal(HttpStatusCode.Created, (await Pathologist.PostAsJsonAsync($"{B}/referrals", new { patientId = patient, kind = PathKinds.Consult, external = new { slides = 1 } })).StatusCode);
        var item = await Incoming(Histotech, S(created["id"]));
        Assert.Equal("PARTNER", S(item["source"]));
        Assert.True(item["objects"]!.AsArray().Single()!["isExternal"]!.GetValue<bool>());
        Assert.Equal(6, item["referral"]!["external"]!["slides"]!.GetValue<int>());
        var accepted = await Json(await Histotech.PostAsJsonAsync($"{B}/incoming/{S(created["id"])}/accept", new { scannedBarcodes = new string[0] }));
        Assert.Equal(1260m, accepted["price"]!.GetValue<decimal>());
        Assert.Equal(PathStages.Microscopy, S(accepted["stage"]));
        var counts = await Db(_f.TenantId, async db => (await db.PathBlocks.CountAsync(b => b.OrderId == S(created["id"]) && b.IsExternal), await db.PathSlides.CountAsync(s => s.OrderId == S(created["id"]) && s.IsExternal && s.Status == "READY")));
        Assert.Equal((2, 6), counts);
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/referrals", new { patientId = patient, kind = PathKinds.Consult, external = new { slides = 0, blocks = 0 } }), HttpStatusCode.BadRequest);
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/referrals", new { patientId = patient, kind = "SURGERY", objects = new[] { Container("1", "Тканина") } }), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Cytology_referral_needs_a_known_material_and_cycle_data_and_intake_shows_prior_cases()
    {
        var patient = await NewPatient(Admin);
        var gynWithoutCycle = await Problem(await Doctor.PostAsJsonAsync(Api + "mis/referrals", ReferralBody(patient, PathKinds.Cyto, new[] { Container("1", "Мазок з шийки матки") }, cytoMaterial: "GYN")), HttpStatusCode.BadRequest);
        Assert.Contains("cycleDay", gynWithoutCycle["errors"]!.ToJsonString());
        await Problem(await Doctor.PostAsJsonAsync(Api + "mis/referrals", ReferralBody(patient, PathKinds.Cyto, new[] { Container("1", "Мазок") }, cytoMaterial: "BLOOD", cycleDay: 12)), HttpStatusCode.BadRequest);

        var first = await Refer(patient, PathKinds.Biopsy, new[] { Container("1", "Шийка матки") });
        var firstCase = await Accept(Histotech, await Incoming(Histotech, S(first["id"])));
        var r = await Doctor.PostAsJsonAsync(Api + "mis/referrals", ReferralBody(patient, PathKinds.Cyto, new[] { Container("1", "Мазок з шийки матки") }, cytoMaterial: "GYN", cycleDay: 12));
        var cyto = await Json(r);
        var item = await Incoming(Histotech, S(cyto["id"]));
        Assert.Equal("GYN", S(item["material"]));
        Assert.Equal("Гінекологічний мазок", S(item["materialLabel"]));
        Assert.Equal(12, item["referral"]!["gyn"]!["cycleDay"]!.GetValue<int>());
        var prior = item["priorCases"]!.AsArray().Single()!;
        Assert.Equal(S(firstCase["caseNo"]), S(prior["caseNo"]));
        Assert.Equal("Прийнято", S(prior["stageLabel"]));
        var accepted = await Accept(Histotech, item);
        Assert.Matches(@"^ЦИТ-\d{2}-\d{4}$", S(accepted["caseNo"]));
        Assert.Equal("Прийом і приготування", S(accepted["stageLabel"]));
    }

    [Fact]
    public async Task Intake_rights_allow_the_intake_roles_and_refuse_the_others()
    {
        var patient = await NewPatient(Admin);
        var created = await Refer(patient, PathKinds.Biopsy, new[] { Container("1", "Шкіра") });
        var id = S(created["id"]);
        foreach (var allowed in new[] { Admin, Pathologist, Histotech })
            Assert.Equal(HttpStatusCode.OK, (await allowed.GetAsync($"{B}/incoming")).StatusCode);
        foreach (var denied in new[] { Registrar, Nurse, Courier })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.GetAsync($"{B}/incoming")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/incoming/{id}/accept", new { scannedBarcodes = new string[0] })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/incoming/{id}/reject", new { reason = "Тест" })).StatusCode);
        }
        foreach (var denied in new[] { Registrar, Histotech, Nurse, Courier })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/referrals", new { patientId = patient, kind = PathKinds.Biopsy, objects = new[] { Container("1", "Шкіра") } })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/incoming/{id}/query", new { text = "Питання" })).StatusCode);
        }
        Assert.Equal(PathIntake.Accepted, S((await Accept(Histotech, await Incoming(Histotech, id)))["intakeStatus"]));
    }

    [Fact]
    public async Task Each_tenant_has_its_own_pathology_intake_queue_and_cases()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var patientA = await NewPatient(Admin);
        var patientB = await NewPatient(adminB);
        var misId = Guid.NewGuid().ToString();
        var a = await Refer(patientA, PathKinds.Biopsy, new[] { Container("1", "Тканина А") }, misReferralId: misId);
        var b = await Refer(patientB, PathKinds.Biopsy, new[] { Container("1", "Тканина Б") }, client: adminB, misReferralId: misId);

        Assert.DoesNotContain((await Json(await adminB.GetAsync($"{B}/incoming"))).AsArray(), x => S(x!["id"]) == S(a["id"]));
        Assert.DoesNotContain((await Json(await Admin.GetAsync($"{B}/incoming"))).AsArray(), x => S(x!["id"]) == S(b["id"]));
        await Problem(await adminB.PostAsJsonAsync($"{B}/incoming/{S(a["id"])}/accept", new { scannedBarcodes = new string[0] }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/incoming/{S(a["id"])}/reject", new { reason = "Чуже" }), HttpStatusCode.NotFound);
        await Json(await adminB.PostAsJsonAsync($"{B}/incoming/{misId}/query", new { text = "Чиє?" }));
        Assert.DoesNotContain(MisEvents.Query, await Events(S(a["id"]), _f.TenantId));
        Assert.Contains(MisEvents.Query, await Events(S(b["id"]), tenantB.TenantId));
        await Problem(await adminB.PostAsJsonAsync($"{B}/referrals", new { patientId = patientA, kind = PathKinds.Biopsy, objects = new[] { Container("1", "Тканина") } }), HttpStatusCode.NotFound);

        var acceptedB = await Accept(adminB, await Incoming(adminB, S(b["id"])));
        Assert.Matches(@"^ПГД-\d{2}-\d{4}$", S(acceptedB["caseNo"]));
        Assert.Equal(S(a["id"]), S((await Incoming(Histotech, S(a["id"])))["id"]));
        var rowsA = await Db(_f.TenantId, db => db.PathObjects.AsNoTracking().CountAsync(o => o.OrderId == S(b["id"])));
        Assert.Equal(0, rowsA);
    }

    [Fact]
    public async Task Reject_reasons_and_service_groups_come_from_the_tenant_dictionaries_and_referral_fields_are_validated()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Db(tenantB.TenantId, async db =>
        {
            db.PathRejectReasons.Add(new LabPathRejectReason { Code = "NO_LABEL", Name = "Контейнер без маркування", IsActive = true });
            db.PathRejectReasons.Add(new LabPathRejectReason { Code = "OLD", Name = "Застаріла причина", IsActive = false });
            db.PathMaterialTypes.Add(new LabPathMaterialType { Code = PathKinds.Biopsy, Name = "Біопсія діагностична", SlaDays = 5, ServiceGroup = "21729", BasePrice = 420m, IsActive = true });
            return await db.SaveChangesAsync();
        });
        var patientB = await NewPatient(adminB);
        var biopsy = await Refer(patientB, PathKinds.Biopsy, new[] { Container("1", "Шкіра") }, client: adminB);
        var operative = await Refer(patientB, PathKinds.Operative, new[] { Container("1", "Апендикс") }, client: adminB);
        Assert.Equal("21729", S((await Incoming(adminB, S(biopsy["id"])))["serviceGroup"]));
        Assert.Null((await Incoming(adminB, S(operative["id"])))["serviceGroup"]);

        await Problem(await adminB.PostAsJsonAsync($"{B}/incoming/{S(operative["id"])}/reject", new { reason = "OLD" }), HttpStatusCode.BadRequest);
        var rejected = await Json(await adminB.PostAsJsonAsync($"{B}/incoming/{S(operative["id"])}/reject", new { reason = "NO_LABEL" }));
        Assert.Equal("Контейнер без маркування", S(rejected["rejectReason"]));
        var payload = JsonNode.Parse((await Db(tenantB.TenantId, db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == S(operative["id"]) && e.Event == MisEvents.Rejected).Select(e => e.Payload).SingleAsync()))!)!;
        Assert.Equal("NO_LABEL", S(payload["reasonCode"]));
        Assert.Equal("Контейнер без маркування", S(payload["reason"]));

        var patient = await NewPatient(Admin);
        object Body(object extra) => System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(System.Text.Json.JsonSerializer.Serialize(new { patientId = patient, kind = PathKinds.Biopsy, objects = new[] { Container("1", "Шкіра") } }))!
            .Concat(System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(System.Text.Json.JsonSerializer.Serialize(extra))!).ToDictionary(k => k.Key, k => k.Value);
        foreach (var (field, extra) in new (string, object)[]
                 {
                     ("resultEmail", new { resultEmail = "не-адреса" }), ("menopauseState", new { menopauseState = "SOMETIMES" }), ("cycleDay", new { cycleDay = 0 }), ("cycleDay", new { cycleDay = 61 }),
                     ("misReferralId", new { misReferralId = "abc" }), ("operationId", new { operationId = "abc" })
                 })
        {
            var refused = await Problem(await Pathologist.PostAsJsonAsync($"{B}/referrals", Body(extra)), HttpStatusCode.BadRequest);
            Assert.Contains(field, refused["errors"]!.ToJsonString());
        }
        var noBlock = await Problem(await Doctor.PostAsJsonAsync(Api + "mis/referrals", new { type = "PATHOLOGY", patientId = patient }), HttpStatusCode.BadRequest);
        Assert.Contains("pathology", noBlock["errors"]!.ToJsonString());
    }

    private async Task<JsonNode> AcceptedConsultation(HttpClient client, string patient)
    {
        var created = await Json(await client.PostAsJsonAsync($"{B}/referrals", new
        {
            patientId = patient, kind = PathKinds.Consult, source = "PARTNER", partnerName = "Клініка «Здоров'я»", external = new { institution = "ПАВ м. Житомир", number = "77/26", slides = 3, blocks = 1 }
        }));
        return await Json(await client.PostAsJsonAsync($"{B}/incoming/{S(created["id"])}/accept", new { scannedBarcodes = new string[0] }));
    }

    private static List<JsonNode> Items(JsonNode cases) => cases["items"]!.AsArray().Select(x => x!).ToList();

    [Fact]
    public async Task Journal_search_by_slide_barcode_finds_its_case_and_filters_and_tiles_count_cases()
    {
        var patient = await NewPatient(Admin, "Журнальна");
        var consult = await AcceptedConsultation(Pathologist, patient);
        var slide = consult["objects"]!.AsArray().SelectMany(o => o!["blocks"]!.AsArray()).SelectMany(b => b!["slides"]!.AsArray()).First()!;
        var block = consult["objects"]!.AsArray().SelectMany(o => o!["blocks"]!.AsArray()).First()!;

        var bySlide = Items(await Json(await Histotech.GetAsync($"{B}/cases?q={Uri.EscapeDataString(S(slide["barcode"]))}")));
        Assert.Equal(S(consult["id"]), S(bySlide.Single()["id"]));
        Assert.Equal(S(consult["id"]), S(Items(await Json(await Histotech.GetAsync($"{B}/cases?q={S(block["barcode"])}"))).Single()["id"]));
        Assert.Equal(S(consult["id"]), S(Items(await Json(await Histotech.GetAsync($"{B}/cases?q={Uri.EscapeDataString(S(consult["caseNo"]))}"))).Single()["id"]));
        Assert.Contains(Items(await Json(await Histotech.GetAsync($"{B}/cases?q=Журнальна"))), x => S(x["id"]) == S(consult["id"]));
        Assert.Empty(Items(await Json(await Histotech.GetAsync($"{B}/cases?q=PS99999999"))));
        Assert.Equal(3, bySlide.Single()["slides"]!.GetValue<int>());
        Assert.Equal(1, bySlide.Single()["blocks"]!.GetValue<int>());
        Assert.Equal("PARTNER", S(bySlide.Single()["source"]));

        var cito = await Refer(patient, PathKinds.Cito, new[] { Container("1", "Інтраопераційний фрагмент") });
        var citoCase = await Accept(Histotech, await Incoming(Histotech, S(cito["id"])));
        var all = await Json(await Pathologist.GetAsync($"{B}/cases"));
        var citoRow = Items(all).Single(x => S(x["id"]) == S(citoCase["id"]));
        Assert.True(citoRow["cito"]!.GetValue<bool>());
        Assert.InRange(citoRow["citoMinutes"]!.GetValue<int>(), 0, 2);
        // CITO-справи йдуть першими; інші тести колекції можуть мати власні відкриті CITO-справи
        var leadingCito = Items(all).TakeWhile(x => x!["cito"]!.GetValue<bool>()).Select(x => S(x!["id"])).ToList();
        Assert.Contains(S(citoCase["id"]), leadingCito);
        Assert.True(all["tiles"]![PathStages.Microscopy]!.GetValue<int>() >= 1);
        Assert.True(all["tiles"]![PathStages.Received]!.GetValue<int>() >= 1);
        Assert.Contains(Items(await Json(await Pathologist.GetAsync($"{B}/cases?stage=cito"))), x => S(x["id"]) == S(citoCase["id"]));
        Assert.DoesNotContain(Items(await Json(await Pathologist.GetAsync($"{B}/cases?stage=cito"))), x => S(x["id"]) == S(consult["id"]));
        Assert.Contains(Items(await Json(await Pathologist.GetAsync($"{B}/cases?stage=MICRO"))), x => S(x["id"]) == S(consult["id"]));
        Assert.Contains(Items(await Json(await Pathologist.GetAsync($"{B}/cases?stage=work&src=PARTNER"))), x => S(x["id"]) == S(consult["id"]));
        Assert.DoesNotContain(Items(await Json(await Pathologist.GetAsync($"{B}/cases?src=INPATIENT"))), x => S(x["id"]) == S(consult["id"]));
        Assert.DoesNotContain(Items(await Json(await Pathologist.GetAsync($"{B}/cases?group=cyto"))), x => S(x["id"]) == S(consult["id"]));
        Assert.Contains(Items(await Json(await Pathologist.GetAsync($"{B}/cases?group=hist"))), x => S(x["id"]) == S(consult["id"]));

        var summary = await Json(await Histotech.GetAsync($"{B}/summary"));
        Assert.True(summary["inWork"]!.GetValue<int>() >= 2);
        Assert.True(summary["cito"]!.GetValue<int>() >= 1);
        await Refer(patient, PathKinds.Biopsy, new[] { Container("1", "Шкіра") });
        Assert.Equal(summary["incoming"]!.GetValue<int>() + 1, (await Json(await Histotech.GetAsync($"{B}/summary")))["incoming"]!.GetValue<int>());
    }

    [Fact]
    public async Task Case_card_shows_stage_progress_cito_timer_referral_stage_log_and_mis_events()
    {
        var patient = await NewPatient(Admin);
        var cito = await Refer(patient, PathKinds.Cito, new[] { Container("1", "Фрагмент щитоподібної залози"), Container("2", "Лімфовузол") });
        Assert.Equal(PathIntake.Incoming, S(cito["intakeStatus"]));
        Assert.Equal(2, cito["objects"]!.AsArray().Count);
        var accepted = await Accept(Histotech, await Incoming(Histotech, S(cito["id"])));
        var card = await Json(await Histotech.GetAsync($"{B}/cases/{Uri.EscapeDataString(S(accepted["caseNo"]))}"));
        Assert.Equal(S(accepted["id"]), S(card["id"]));
        Assert.Equal(S(card["id"]), S((await Json(await Histotech.GetAsync($"{B}/cases/{S(card["misReferralId"])}")))["id"]));
        Assert.Equal(PathStages.Received, S(card["stage"]));
        var stages = card["stages"]!.AsArray();
        Assert.DoesNotContain(stages, s => S(s!["code"]) == PathStages.Decalcification);
        Assert.True(stages.Single(s => S(s!["code"]) == PathStages.Received)!["current"]!.GetValue<bool>());
        Assert.Equal(20, card["citoTimer"]!["targetMinutes"]!.GetValue<int>());
        Assert.Null(card["citoTimer"]!["notifiedAt"]);
        Assert.Equal("КНП «Обласний онкологічний центр»", S(card["referral"]!["form014"]!["facility"]));
        Assert.Equal("Пухлина 2 см", S(card["referral"]!["clinicalData"]));
        Assert.Equal(new[] { PathStages.Received }, card["stageLog"]!.AsArray().Select(l => S(l!["stage"])).ToArray());
        Assert.Equal(new[] { MisEvents.Received }, card["events"]!.AsArray().Select(e => S(e!["event"])).ToArray());
        Assert.Equal(0, card["totals"]!["blocks"]!.GetValue<int>());
        Assert.False(card["doubleSign"]!["awaitingSecondSignature"]!.GetValue<bool>());
        Assert.Empty(card["versions"]!.AsArray());
        Assert.Empty(card["priorSignedCases"]!.AsArray());

        var cyto = await Json(await Doctor.PostAsJsonAsync(Api + "mis/referrals", ReferralBody(patient, PathKinds.Cyto, new[] { Container("1", "Мазок") }, cytoMaterial: "GYN", cycleDay: 9)));
        var cytoCase = await Accept(Histotech, await Incoming(Histotech, S(cyto["id"])));
        Assert.Equal(new[] { PathStages.Received, PathStages.Staining, PathStages.Microscopy, PathStages.Signed }, cytoCase["stages"]!.AsArray().Select(s => S(s!["code"])).ToArray());
        Assert.Equal("Гінекологічний мазок", S(cytoCase["cyto"]!["materialLabel"]));
        Assert.Null(cytoCase["citoTimer"]);
        await Problem(await Histotech.GetAsync($"{B}/cases/{Guid.NewGuid()}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Journal_overdue_lab_and_cito_rules_and_the_primary_but_prior_signed_warning()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var patient = await NewPatient(adminB);
        async Task<string> Case(string kind, string biopsyKind = "PRIMARY", string? primaryCaseNo = null)
        {
            var created = await Json(await adminB.PostAsJsonAsync($"{B}/referrals", new { patientId = patient, kind, biopsyKind, primaryCaseNo, objects = new[] { Container("1", "Тканина") } }));
            return S((await Accept(adminB, await Incoming(adminB, S(created["id"]))))["id"]);
        }
        var late = await Case(PathKinds.Biopsy);
        var inLab = await Case(PathKinds.Biopsy);
        var citoInTime = await Case(PathKinds.Cito);
        var citoLate = await Case(PathKinds.Cito);
        var signed = await Case(PathKinds.Biopsy);
        var past = DateTime.UtcNow.AddHours(-2);
        var signedNo = await Db(tenantB.TenantId, async db =>
        {
            var orders = await db.Orders.Where(o => new[] { late, citoInTime, citoLate }.Contains(o.Id)).ToListAsync();
            foreach (var o in orders) o.SlaDueAt = past;
            var refs = await db.PathReferrals.Where(r => new[] { inLab, citoInTime, citoLate, signed }.Contains(r.OrderId)).ToListAsync();
            refs.Single(r => r.OrderId == inLab).Stage = PathStages.Processing;
            refs.Single(r => r.OrderId == citoInTime).CitoNotifiedAt = past.AddMinutes(-5);
            refs.Single(r => r.OrderId == citoLate).CitoNotifiedAt = past.AddMinutes(5);
            refs.Single(r => r.OrderId == signed).Stage = PathStages.Signed;
            await db.SaveChangesAsync();
            return await db.Orders.Where(o => o.Id == signed).Select(o => o.CaseNo!).SingleAsync();
        });

        var overdue = Items(await Json(await adminB.GetAsync($"{B}/cases?stage=overdue"))).Select(x => S(x["id"])).OrderBy(x => x).ToList();
        Assert.Equal(new[] { late, citoLate }.OrderBy(x => x).ToList(), overdue);
        var all = await Json(await adminB.GetAsync($"{B}/cases"));
        Assert.True(Items(all).Single(x => S(x["id"]) == late)["overdue"]!.GetValue<bool>());
        Assert.False(Items(all).Single(x => S(x["id"]) == citoInTime)["overdue"]!.GetValue<bool>());
        Assert.True(Items(all).Single(x => S(x["id"]) == citoLate)["overdue"]!.GetValue<bool>());
        Assert.Equal(2, all["overdue"]!.GetValue<int>());
        Assert.Equal(1, all["lab"]!.GetValue<int>());
        Assert.Equal(1, all["tiles"]![PathStages.Processing]!.GetValue<int>());
        Assert.Equal(inLab, S(Items(await Json(await adminB.GetAsync($"{B}/cases?stage=lab"))).Single()["id"]));
        Assert.False((await Json(await adminB.GetAsync($"{B}/cases/{citoInTime}")))["overdue"]!.GetValue<bool>());
        Assert.True((await Json(await adminB.GetAsync($"{B}/cases/{citoLate}")))["overdue"]!.GetValue<bool>());
        Assert.True((await Json(await adminB.GetAsync($"{B}/cases/{late}")))["overdue"]!.GetValue<bool>());
        var summary = await Json(await adminB.GetAsync($"{B}/summary"));
        Assert.Equal(2, summary["overdue"]!.GetValue<int>());
        Assert.Equal(4, summary["inWork"]!.GetValue<int>());

        var primary = await Json(await adminB.GetAsync($"{B}/cases/{await Case(PathKinds.Biopsy)}"));
        Assert.Equal(new[] { signedNo }, primary["priorSignedCases"]!.AsArray().Select(x => S(x)).ToArray());
        Assert.Null(primary["primaryCaseId"]);
        var secondary = await Json(await adminB.GetAsync($"{B}/cases/{await Case(PathKinds.Biopsy, "SECONDARY", signedNo)}"));
        Assert.Empty(secondary["priorSignedCases"]!.AsArray());
        Assert.Equal(signed, S(secondary["primaryCaseId"]));
        Assert.Equal("вторинна", S(secondary["referral"]!["biopsyKindLabel"]));
    }

    [Fact]
    public async Task Journal_and_case_card_rights_and_tenants()
    {
        var patient = await NewPatient(Admin);
        var consult = await AcceptedConsultation(Pathologist, patient);
        var slideBarcode = S(consult["objects"]!.AsArray()[0]!["blocks"]!.AsArray()[0]!["slides"]!.AsArray()[0]!["barcode"]);
        foreach (var denied in new[] { Registrar, Nurse, Courier })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.GetAsync($"{B}/cases")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.GetAsync($"{B}/summary")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.GetAsync($"{B}/cases/{S(consult["id"])}")).StatusCode);
        }
        foreach (var allowed in new[] { Admin, Pathologist, Histotech })
            Assert.Equal(S(consult["id"]), S((await Json(await allowed.GetAsync($"{B}/cases/{S(consult["id"])}")))["id"]));

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Problem(await adminB.GetAsync($"{B}/cases/{S(consult["id"])}"), HttpStatusCode.NotFound);
        await Problem(await adminB.GetAsync($"{B}/cases/{Uri.EscapeDataString(S(consult["caseNo"]))}"), HttpStatusCode.NotFound);
        Assert.Empty(Items(await Json(await adminB.GetAsync($"{B}/cases?q={slideBarcode}"))));
        Assert.Empty(Items(await Json(await adminB.GetAsync($"{B}/cases"))));
        var summaryB = await Json(await adminB.GetAsync($"{B}/summary"));
        Assert.Equal(0, summaryB["inWork"]!.GetValue<int>());
        Assert.Equal(0, summaryB["incoming"]!.GetValue<int>());

        var patientB = await NewPatient(adminB);
        var consultB = await AcceptedConsultation(adminB, patientB);
        Assert.EndsWith("-0001", S(consultB["caseNo"]));
        Assert.Equal(S(consultB["id"]), S(Items(await Json(await adminB.GetAsync($"{B}/cases"))).Single()["id"]));
        Assert.DoesNotContain(Items(await Json(await Admin.GetAsync($"{B}/cases"))), x => S(x["id"]) == S(consultB["id"]));
    }

    private async Task EnsureMethods(string tenantId)
    {
        await Db(tenantId, async db =>
        {
            var have = await db.StainMethods.Select(m => m.Code).ToListAsync();
            foreach (var m in new[]
                     {
                         new LabStainMethod { Code = "HE", Name = "Гематоксилін-еозин (Г-Е)", Price = 0m }, new LabStainMethod { Code = "PAS", Name = "ШИК-реакція (PAS)", Price = 180m },
                         new LabStainMethod { Code = "VG", Name = "Ван Гізон", Price = 150m }, new LabStainMethod { Code = "ER", Name = "Рецептори естрогену", IsIhc = true, Price = 0m },
                         new LabStainMethod { Code = "HER2", Name = "HER2/neu", IsIhc = true, Price = 700m }, new LabStainMethod { Code = "PR", Name = "Рецептори прогестерону", IsIhc = true, Price = 650m },
                         new LabStainMethod { Code = "KI67", Name = "Ki-67", IsIhc = true, Price = 650m }, new LabStainMethod { Code = "OLDST", Name = "Застаріла методика", Price = 90m, IsActive = false }
                     }.Where(m => !have.Contains(m.Code)))
                db.StainMethods.Add(m);
            return await db.SaveChangesAsync();
        });
    }

    private async Task<JsonNode> AcceptedCase(HttpClient client, string patient, string kind, object[] containers)
    {
        var created = await Json(await client.PostAsJsonAsync($"{B}/referrals", new { patientId = patient, kind, objects = containers }));
        return await Accept(client, await Incoming(client, S(created["id"])));
    }

    private static List<JsonNode> Blocks(JsonNode c) => c["objects"]!.AsArray().SelectMany(o => o!["blocks"]!.AsArray()).Select(b => b!).ToList();
    private static List<JsonNode> Slides(JsonNode c) => Blocks(c).SelectMany(b => b["slides"]!.AsArray()).Select(x => x!).ToList();

    [Fact]
    public async Task Gross_with_six_methods_is_refused_and_finishing_creates_slides_price_and_the_first_stage()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "Вирізка");
        var c = await AcceptedCase(Pathologist, patient, PathKinds.Biopsy, new[] { Container("1", "Молочна залоза"), Container("2", "Ребро") });
        var id = S(c["id"]);
        var o1 = S(c["objects"]!.AsArray()[0]!["id"]);
        var o2 = S(c["objects"]!.AsArray()[1]!["id"]);

        var six = await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new { objects = new[] { new { objectId = o1, blocks = new[] { new { pieces = 1, methods = new[] { "HE", "PAS", "VG", "ER", "HER2", "PR" } } } } } }), HttpStatusCode.BadRequest);
        Assert.Contains("не більше 5", S(six["errors"]!["methods"]!.AsArray()[0]));
        Assert.Equal(PathStages.Received, S((await Json(await Pathologist.GetAsync($"{B}/cases/{id}")))["stage"]));
        await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new { objects = new[] { new { objectId = o1, blocks = new[] { new { pieces = 1, methods = new[] { "OLDST" } } } } } }), HttpStatusCode.BadRequest);
        await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new { objects = new[] { new { objectId = o1, blocks = new[] { new { pieces = 0, methods = new string[0] } } } } }), HttpStatusCode.BadRequest);
        await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new { assistantId = DemoDataSeeder.Nurse }), HttpStatusCode.BadRequest);

        var draft = await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new
        {
            macro = "Фрагмент тканини {g} см",
            objects = new object[]
            {
                new { objectId = o1, blocks = new object[] { new { pieces = 2, methods = new[] { "HE", "PAS" } }, new { pieces = 1 } }, remainderState = "KEPT", remainderNote = "Шафа 1" },
                new { objectId = "2", blocks = new object[] { new { pieces = 1, track = "DECALC", methods = new[] { "ER" } } } }
            }
        }));
        Assert.Equal(PathStages.Gross, S(draft["stage"]));
        Assert.Equal(3, Blocks(draft).Count);
        Assert.Empty(Slides(draft));
        Assert.Equal("KEPT", S(draft["objects"]!.AsArray()[0]!["remainderState"]));
        var placeholders = await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new { finish = true, pathologistId = DemoDataSeeder.Pathologist, assistantId = DemoDataSeeder.Histotechnician }), HttpStatusCode.BadRequest);
        Assert.Contains("{g}", placeholders["errors"]!["macro"]!.ToJsonString());
        await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new { finish = true, macro = "Фрагмент тканини 2 см" }), HttpStatusCode.BadRequest);

        var done = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/blocks", new
        {
            finish = true, macro = "Фрагмент тканини 2 см", pathologistId = DemoDataSeeder.Pathologist, assistantId = DemoDataSeeder.Histotechnician,
            objects = new object[]
            {
                new { objectId = o1, blocks = new object[] { new { pieces = 2, methods = new[] { "HE", "PAS" } }, new { pieces = 1 } } },
                new { objectId = o2, blocks = new object[] { new { pieces = 1, track = "DECALC", methods = new[] { "ER" } } } }
            }
        }));
        var slides = Slides(done).ToDictionary(x => S(x["code"]));
        Assert.Equal(new[] { "A1-1", "A1-2", "A2-1", "B1-1" }, slides.Keys.OrderBy(k => k).ToArray());
        Assert.Equal("ШИК-реакція", S(slides["A1-2"]["stainMethod"]));
        Assert.Equal("Гематоксилін-еозин (Г-Е)", S(slides["A2-1"]["stainMethod"]));
        Assert.Equal("ІГХ ER", S(slides["B1-1"]["stainMethod"]));
        Assert.Equal("IHC_IN_WORK", S(slides["B1-1"]["status"]));
        Assert.All(slides.Values, x => Assert.StartsWith("PS", S(x["barcode"])));
        Assert.Equal(420m + 140m * 2 + 190m + 650m, done["price"]!.GetValue<decimal>());
        Assert.Equal(PathStages.Decalcification, S(done["stage"]));
        Assert.Equal(DemoDataSeeder.Pathologist, S(done["pathologist"]!["id"]));
        Assert.Equal(DemoDataSeeder.Histotechnician, S(done["assistant"]!["id"]));
        Assert.Contains(done["stages"]!.AsArray(), st => S(st!["code"]) == PathStages.Decalcification);
        Assert.Contains(MisEvents.StageChanged, await Events(id));
        Assert.Contains(done["stageLog"]!.AsArray(), l => S(l!["stage"]) == PathStages.Gross && S(l["comment"]).Contains("Блоків: 3"));
        await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new { macro = "Інше" }), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Processing_stages_by_scan_and_done_for_all_and_coverslip_before_staining_is_refused()
    {
        await EnsureMethods(_f.TenantId);
        await Db(_f.TenantId, async db =>
        {
            if (!await db.PathDevices.AnyAsync(d => d.Code == "MT-29"))
            {
                db.PathDevices.Add(new LabPathDevice { Code = "MT-29", Name = "Мікротом ротаційний 29", Kind = "MICROTOME" });
                db.PathDevices.Add(new LabPathDevice { Code = "ST-29-OLD", Name = "Автомат фарбування старий", Kind = "STAINER", IsActive = false });
            }
            return await db.SaveChangesAsync();
        });
        var patient = await NewPatient(Admin, "Обробка");
        var c = await AcceptedCase(Pathologist, patient, PathKinds.Biopsy, new[] { Container("1", "Шлунок"), Container("2", "Кістка") });
        var id = S(c["id"]);
        var o1 = S(c["objects"]!.AsArray()[0]!["id"]);
        var o2 = S(c["objects"]!.AsArray()[1]!["id"]);
        await Problem(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage = "PROC" }), HttpStatusCode.Conflict);
        var g = await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new
        {
            finish = true, macro = "Слизова оболонка", pathologistId = DemoDataSeeder.Pathologist, assistantId = DemoDataSeeder.Histotechnician,
            objects = new object[]
            {
                new { objectId = o1, blocks = new object[] { new { pieces = 1, methods = new[] { "HE", "KI67" } } } },
                new { objectId = o2, blocks = new object[] { new { pieces = 1, track = "DECALC" } } }
            }
        }));
        var a1 = Blocks(g).Single(b => S(b["code"]) == "A1");
        var b1 = Blocks(g).Single(b => S(b["code"]) == "B1");
        await Problem(await Histotech.PostAsJsonAsync($"{B}/scan", new { barcode = S(a1["barcode"]), stage = "DECALC" }), HttpStatusCode.Conflict);
        await Problem(await Histotech.PostAsJsonAsync($"{B}/scan", new { barcode = S(b1["barcode"]), stage = "PROC" }), HttpStatusCode.Conflict);
        await Problem(await Histotech.PostAsJsonAsync($"{B}/scan", new { barcode = S(a1["barcode"]), performerId = DemoDataSeeder.Nurse }), HttpStatusCode.BadRequest);
        var scanned = await Json(await Histotech.PostAsJsonAsync($"{B}/scan", new { barcode = S(a1["barcode"]), performerId = DemoDataSeeder.Histotechnician }));
        Assert.Equal(PathStages.Processing, S(scanned["stage"]));
        Assert.Equal(PathStages.Decalcification, S(scanned["caseStage"]));

        await Json(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage = "DECALC" }));
        var proc = await Json(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage = "PROC" }));
        Assert.Equal(PathStages.Embedding, S(proc["stage"]));
        await Json(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage = "EMB" }));
        var sect = await Json(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage = "SECT", count = 4, device = "MT-29" }));
        Assert.Contains(sect["stageLog"]!.AsArray(), l => S(l!["stage"]) == PathStages.Sectioning && S(l["comment"]) == "Зрізів: 4" && S(l["device"]) == "Мікротом ротаційний 29");
        var heSlide = Slides(sect).Single(x => S(x["code"]) == "A1-1");
        var ihcSlide = Slides(sect).Single(x => S(x["code"]) == "A1-2");
        await Problem(await Histotech.PostAsJsonAsync($"{B}/scan", new { barcode = S(heSlide["barcode"]), stage = "COVER" }), HttpStatusCode.Conflict);
        var mismatch = await Problem(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage = "STAIN", device = "MT-29" }), HttpStatusCode.UnprocessableEntity);
        Assert.Equal("device-stage-mismatch", S(mismatch["code"]));
        var inactive = await Problem(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage = "STAIN", device = "ST-29-OLD" }), HttpStatusCode.Conflict);
        Assert.Equal("device-inactive", S(inactive["code"]));
        var stained = await Json(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage = "STAIN", device = "Фарбувальник без довідника" }));
        Assert.Equal(PathStages.Microscopy, S(stained["stage"]));
        Assert.Equal("READY", S(Slides(stained).Single(x => S(x["code"]) == "A1-1")["status"]));
        Assert.Equal("IHC_IN_WORK", S(Slides(stained).Single(x => S(x["code"]) == "A1-2")["status"]));
        await Problem(await Histotech.PostAsJsonAsync($"{B}/scan", new { barcode = S(a1["barcode"]), stage = "PROC" }), HttpStatusCode.Conflict);

        var notStained = await Problem(await Histotech.PostAsJsonAsync($"{B}/scan", new { barcode = S(ihcSlide["barcode"]), stage = "COVER" }), HttpStatusCode.Conflict);
        Assert.Equal("slide-not-stained", S(notStained["code"]));
        await Problem(await Histotech.PostAsJsonAsync($"{B}/scan", new { barcode = S(a1["barcode"]), stage = "COVER" }), HttpStatusCode.BadRequest);
        var covered = await Json(await Histotech.PostAsJsonAsync($"{B}/scan", new { barcode = S(heSlide["barcode"]), stage = "cover" }));
        Assert.Equal(PathStages.Coverslip, S(covered["stage"]));
        await Problem(await Histotech.PostAsJsonAsync($"{B}/scan", new { barcode = S(heSlide["barcode"]), stage = "COVER" }), HttpStatusCode.Conflict);
        Assert.Equal("READY", S((await Json(await Histotech.PostAsync($"{B}/slides/{S(ihcSlide["barcode"])}/ready", null)))["status"]));
        await Json(await Histotech.PostAsJsonAsync($"{B}/scan", new { barcode = S(ihcSlide["barcode"]), stage = "COVER" }));
        var card = await Json(await Histotech.GetAsync($"{B}/cases/{id}"));
        Assert.All(Slides(card).Where(x => S(x["code"]).StartsWith("A1")), x => Assert.NotNull(x["coveredAt"]));
        await Problem(await Histotech.PostAsJsonAsync($"{B}/scan", new { barcode = "PB99999999" }), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Ihc_ordered_on_a_block_creates_slides_moves_the_deadline_and_tells_the_mis()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "Імуногістохімія");
        var c = await AcceptedCase(Pathologist, patient, PathKinds.Biopsy, new[] { Container("1", "Молочна залоза") });
        var id = S(c["id"]);
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/additional", new { blockId = "A1", methods = new[] { "ER" } }), HttpStatusCode.Conflict);
        var g = await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new
        {
            finish = true, macro = "Вузол 2 см", pathologistId = DemoDataSeeder.Pathologist, assistantId = DemoDataSeeder.Histotechnician,
            objects = new[] { new { objectId = S(c["objects"]!.AsArray()[0]!["id"]), blocks = new[] { new { pieces = 1 } } } }
        }));
        var due = g["slaDueAt"]!.GetValue<DateTime>();
        var price = g["price"]!.GetValue<decimal>();
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/additional", new { blockId = "A1", methods = new string[0] }), HttpStatusCode.BadRequest);
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/additional", new { blockId = "A1", methods = new[] { "ER" }, source = "PHONE" }), HttpStatusCode.BadRequest);
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/additional", new { blockId = "A1", methods = new[] { "NOPE" } }), HttpStatusCode.BadRequest);
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/additional", new { blockId = "Z9", methods = new[] { "ER" } }), HttpStatusCode.NotFound);

        var ordered = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/additional", new { blockId = "A1", methods = new[] { "ER", "HER2" }, source = "MIS" }));
        var newSlides = Slides(ordered).Where(x => S(x["code"]) != "A1-1").ToList();
        Assert.Equal(new[] { "A1-2", "A1-3" }, newSlides.Select(x => S(x["code"])).OrderBy(x => x).ToArray());
        Assert.All(newSlides, x => { Assert.Equal("IHC_IN_WORK", S(x["status"])); Assert.Equal("MIS", S(x["orderedFrom"])); Assert.True(x["isIhc"]!.GetValue<bool>()); });
        Assert.Equal(price + 650m + 650m, ordered["price"]!.GetValue<decimal>());
        var moved = ordered["slaDueAt"]!.GetValue<DateTime>();
        Assert.True(moved >= due.AddDays(3) && moved <= due.AddDays(7));
        Assert.Contains(MisEvents.AdditionalStudyOrdered, await Events(id));
        var payload = JsonNode.Parse((await Db(_f.TenantId, db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == id && e.Event == MisEvents.AdditionalStudyOrdered).Select(e => e.Payload).SingleAsync()))!)!;
        Assert.Equal(new[] { "ER", "HER2" }, payload["methods"]!.AsArray().Select(x => S(x)).ToArray());
        Assert.Equal("MIS", S(payload["source"]));

        var pas = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/additional", new { blockId = "A1", methods = new[] { "PAS" } }));
        Assert.Equal(moved, pas["slaDueAt"]!.GetValue<DateTime>());
        Assert.Equal("IN_WORK", S(Slides(pas).Single(x => S(x["code"]) == "A1-4")["status"]));

        await Db(_f.TenantId, async db => { (await db.PathBlocks.SingleAsync(b => b.OrderId == id)).Status = "ISSUED"; return await db.SaveChangesAsync(); });
        var issued = await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/additional", new { blockId = "A1", methods = new[] { "PR" } }), HttpStatusCode.Conflict);
        Assert.Equal("block-issued", S(issued["code"]));
    }

    [Fact]
    public async Task Grossing_and_processing_rights_and_tenants()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "Права");
        var c = await AcceptedCase(Pathologist, patient, PathKinds.Biopsy, new[] { Container("1", "Шкіра") });
        var id = S(c["id"]);
        var gross = new { finish = true, macro = "Шкіра 1 см", pathologistId = DemoDataSeeder.Pathologist, assistantId = DemoDataSeeder.Histotechnician, objects = new[] { new { objectId = S(c["objects"]!.AsArray()[0]!["id"]), blocks = new[] { new { pieces = 1, methods = new[] { "HE", "ER" } } } } } };
        foreach (var denied in new[] { Registrar, Histotech, Nurse, Courier })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PutAsJsonAsync($"{B}/cases/{id}/gross", gross)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/cases/{id}/blocks", gross)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/cases/{id}/additional", new { blockId = "A1", methods = new[] { "PAS" } })).StatusCode);
        }
        var g = await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", gross));
        var block = Blocks(g).Single();
        var ihc = Slides(g).Single(x => x["isIhc"]!.GetValue<bool>());
        foreach (var denied in new[] { Registrar, Nurse, Courier })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/scan", new { barcode = S(block["barcode"]) })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage = "PROC" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsync($"{B}/slides/{S(ihc["id"])}/ready", null)).StatusCode);
        }

        var tenantB = await _f.CreateTenantAsync(otherRoles: new[] { LabRoles.Pathologist });
        var adminB = await _f.AsAsync(tenantB);
        await Problem(await adminB.PostAsJsonAsync($"{B}/scan", new { barcode = S(block["barcode"]) }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage = "PROC" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PutAsJsonAsync($"{B}/cases/{id}/gross", new { macro = "Чуже" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/additional", new { blockId = "A1", methods = new[] { "ER" } }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsync($"{B}/slides/{S(ihc["id"])}/ready", null), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsync($"{B}/slides/{S(ihc["barcode"])}/ready", null), HttpStatusCode.NotFound);

        var patientB = await NewPatient(adminB);
        var cB = await AcceptedCase(adminB, patientB, PathKinds.Biopsy, new[] { Container("1", "Шкіра Б") });
        var otherTenantStaff = await Problem(await adminB.PutAsJsonAsync($"{B}/cases/{S(cB["id"])}/gross", new { pathologistId = DemoDataSeeder.Pathologist }), HttpStatusCode.BadRequest);
        Assert.Contains("pathologistId", otherTenantStaff["errors"]!.ToJsonString());
        var methodsB = await Problem(await adminB.PutAsJsonAsync($"{B}/cases/{S(cB["id"])}/gross", new { objects = new[] { new { objectId = "1", blocks = new[] { new { pieces = 1, methods = new[] { "PAS" } } } } } }), HttpStatusCode.BadRequest);
        Assert.Contains("PAS", methodsB["errors"]!.ToJsonString());
        var gB = await Json(await adminB.PutAsJsonAsync($"{B}/cases/{S(cB["id"])}/gross", new
        {
            finish = true, macro = "Шкіра", pathologistId = tenantB.EmployeeId, assistantId = tenantB.EmployeeId, objects = new[] { new { objectId = "1", blocks = new[] { new { pieces = 1 } } } }
        }));
        Assert.Equal("Гематоксилін-еозин (Г-Е)", S(Slides(gB).Single()["stainMethod"]));
        Assert.Equal(420m, gB["price"]!.GetValue<decimal>());
        Assert.Equal(PathStages.Processing, S((await Json(await adminB.PostAsJsonAsync($"{B}/scan", new { barcode = S(Blocks(gB).Single()["barcode"]) })))["stage"]));
    }

    [Fact]
    public async Task Grossing_validations_stage_changed_events_and_the_cito_price()
    {
        await EnsureMethods(_f.TenantId);
        await Db(_f.TenantId, async db =>
        {
            if (!await db.PathTemplates.AnyAsync(t => t.Name == "Шаблон вимкнений 29")) db.PathTemplates.Add(new LabPathTemplate { Name = "Шаблон вимкнений 29", Macro = "Макро", IsActive = false });
            return await db.SaveChangesAsync();
        });
        var patient = await NewPatient(Admin, "Валідації");
        var c = await AcceptedCase(Pathologist, patient, PathKinds.Biopsy, new[] { Container("1", "Шлунок") });
        var id = S(c["id"]);
        var o1 = S(c["objects"]!.AsArray()[0]!["id"]);
        await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new { objects = new[] { new { objectId = o1, remainderState = "LOST", blocks = new[] { new { pieces = 1 } } } } }), HttpStatusCode.BadRequest);
        await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new { objects = new[] { new { objectId = o1, blocks = new[] { new { pieces = 1, track = "FAST" } } } } }), HttpStatusCode.BadRequest);
        await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new { objects = new[] { new { objectId = "Z", blocks = new[] { new { pieces = 1 } } } } }), HttpStatusCode.NotFound);
        var template = await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new { templateName = "Шаблон вимкнений 29" }), HttpStatusCode.BadRequest);
        Assert.Contains("templateName", template["errors"]!.ToJsonString());
        var noBlock = await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new { finish = true, macro = "Шлунок", pathologistId = DemoDataSeeder.Pathologist, assistantId = DemoDataSeeder.Histotechnician }), HttpStatusCode.BadRequest);
        Assert.Contains("objects", noBlock["errors"]!.ToJsonString());

        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new
        {
            finish = true, macro = "Шлунок", pathologistId = DemoDataSeeder.Pathologist, assistantId = DemoDataSeeder.Histotechnician,
            objects = new[] { new { objectId = o1, blocks = new[] { new { pieces = 1 }, new { pieces = 1 } } } }
        }));
        async Task<List<string>> StageEvents() => (await Db(_f.TenantId, db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == id && e.Event == MisEvents.StageChanged).OrderBy(e => e.At).Select(e => e.Payload).ToListAsync()))
            .Select(p => S(JsonNode.Parse(p!)!["stage"])).ToList();
        Assert.Equal(new[] { PathStages.Processing }, await StageEvents());
        var card = await Json(await Histotech.GetAsync($"{B}/cases/{id}"));
        await Json(await Histotech.PostAsJsonAsync($"{B}/scan", new { barcode = S(Blocks(card).Single(b => S(b["code"]) == "A1")["barcode"]) }));
        Assert.Equal(new[] { PathStages.Processing }, await StageEvents());
        foreach (var stage in new[] { "PROC", "EMB", "SECT", "STAIN" })
            await Json(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage }));
        Assert.Equal(new[] { PathStages.Processing, PathStages.Embedding, PathStages.Sectioning, PathStages.Staining, PathStages.Microscopy }, await StageEvents());

        var cito = await AcceptedCase(Pathologist, patient, PathKinds.Cito, new[] { Container("1", "Інтраопераційний") });
        Assert.Equal(900m, cito["price"]!.GetValue<decimal>());
        var grossed = await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{S(cito["id"])}/gross", new
        {
            finish = true, macro = "Фрагмент", pathologistId = DemoDataSeeder.Pathologist, assistantId = DemoDataSeeder.Histotechnician,
            objects = new[] { new { objectId = S(cito["objects"]!.AsArray()[0]!["id"]), blocks = new[] { new { pieces = 1 }, new { pieces = 1 } } } }
        }));
        Assert.Equal(900m + 420m + 140m, grossed["price"]!.GetValue<decimal>());
    }

    private async Task<JsonNode> Signer(HttpClient client) => (await Json(await client.GetAsync(Api + "ehealth/session")))["testCertificate"]!;

    private async Task<JsonNode> CaseAtMicroscopy(string patient, string kind, string[] methods, string diagnosis = "C50.4 Злоякісне новоутворення молочної залози")
    {
        var created = await Json(await Pathologist.PostAsJsonAsync($"{B}/referrals", new { patientId = patient, kind, clinicalDiagnosis = diagnosis, objects = new[] { Container("1", "Тканина") } }));
        var c = await Accept(Histotech, await Incoming(Histotech, S(created["id"])));
        var id = S(c["id"]);
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new
        {
            finish = true, macro = "Вузол 2 см", pathologistId = DemoDataSeeder.Pathologist, assistantId = DemoDataSeeder.Histotechnician,
            objects = new[] { new { objectId = S(c["objects"]!.AsArray()[0]!["id"]), blocks = new[] { new { pieces = 1, methods } } } }
        }));
        foreach (var stage in new[] { "PROC", "EMB", "SECT", "STAIN" })
            await Json(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage }));
        return await Json(await Pathologist.GetAsync($"{B}/cases/{id}"));
    }

    [Fact]
    public async Task Structured_conclusion_composes_text_proposes_the_reflex_panel_and_placeholders_block_signing()
    {
        await EnsureMethods(_f.TenantId);
        await Db(_f.TenantId, async db =>
        {
            if (!await db.IhcReflexRules.AnyAsync(r => r.Panel == "ER,PR,HER2,KI67" && r.MorphCodes == "8500/3"))
                db.IhcReflexRules.Add(new LabIhcReflexRule { TopoFrom = "C50", TopoTo = "C50", MorphCodes = "8500/3", Panel = "ER,PR,HER2,KI67", Why = "Рак молочної залози" });
            return await db.SaveChangesAsync();
        });
        var patient = await NewPatient(Admin, "Висновок");
        var c = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE", "ER" });
        var id = S(c["id"]);
        Assert.Equal(PathStages.Microscopy, S(c["stage"]));
        Assert.Null(c["report"]);

        await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { lnTotal = 3, lnPositive = 5 }), HttpStatusCode.BadRequest);
        var saved = await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new
        {
            micro = "Пухлина з {g} ступенем", conclusionText = "Інвазивна протокова карцинома", icd10 = "C50.4", icdoTopo = "C50.4", icdoMorph = "8500/3", grade = "G2", pt = "pT1c", pn = "pN1a",
            lnTotal = 10, lnPositive = 2, margin = "R0, 5 мм", lvi = true, pni = false, ihc = new[] { new { marker = "ER", resultText = "позитивний", score = "8", unit = "/8" } }
        }));
        Assert.Equal("8500/3", S(saved["report"]!["icdoMorph"]));
        var composed = S(saved["composedText"]);
        Assert.Contains("G2 pT1c pN1a, край резекції R0, 5 мм.", composed);
        Assert.Contains("Лімфоваскулярну інвазію виявлено.", composed);
        Assert.Contains("Периневральної інвазії не виявлено.", composed);
        Assert.Contains("Лімфатичні вузли: уражено 2 з 10.", composed);
        Assert.Contains("ІГХ: ER — позитивний (8/8).", composed);
        Assert.Contains("МКХ-О: C50.4, 8500/3.", composed);
        var reflex = saved["reflex"]!.AsArray().Single(r => string.Join(",", r!["panel"]!.AsArray().Select(x => S(x))) == "ER,PR,HER2,KI67")!;
        Assert.Equal(new[] { "PR", "HER2", "KI67" }, reflex["missing"]!.AsArray().Select(x => S(x)).ToArray());
        Assert.Equal("Рак молочної залози", S(reflex["why"]));

        var signer = await Signer(Pathologist);
        var placeholder = await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer }), HttpStatusCode.UnprocessableEntity);
        Assert.Equal("placeholders-left", S(placeholder["code"]));
        Assert.Contains("{g}", S(placeholder["detail"]));
        Assert.Equal(PathStages.Microscopy, S((await Json(await Pathologist.GetAsync($"{B}/cases/{id}")))["stage"]));
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = "Пухлина з помірним ступенем", icdoTopo = "" }));
        var icdo = await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer }), HttpStatusCode.UnprocessableEntity);
        Assert.Equal("icdo-required", S(icdo["code"]));
    }

    [Fact]
    public async Task Signing_needs_ihc_results_and_the_own_kep_archives_blocks_and_tells_the_mis()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "Підпис");
        var c = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE", "ER", "PR" });
        var id = S(c["id"]);
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = "Опис", conclusionText = "Карцинома", icdoTopo = "C50.4", icdoMorph = "8500/3" }));
        var signer = await Signer(Pathologist);
        Assert.Equal("ihc-results-required", S((await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer }), HttpStatusCode.UnprocessableEntity))["code"]));
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { ihc = new[] { new { marker = "ER", resultText = "позитивний" } } }));
        Assert.Equal("ihc-pending", S((await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer }), HttpStatusCode.UnprocessableEntity))["code"]));
        var stranger = new { drfo = "1111111111", name = "Інший лікар", certSerial = "X" };
        Assert.Equal("signer-mismatch", S((await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer = stranger, acknowledgePendingIhc = true }), HttpStatusCode.UnprocessableEntity))["code"]));
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { acknowledgePendingIhc = true }), HttpStatusCode.BadRequest);

        var signed = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer, acknowledgePendingIhc = true }));
        Assert.Contains(signed["warnings"]!.AsArray(), w => S(w).Contains("PR"));
        var card = signed["case"]!;
        Assert.Equal(PathStages.Signed, S(card["stage"]));
        Assert.Equal(OrderStatuses.Released, S(card["status"]));
        Assert.True(card["report"]!["signed"]!.GetValue<bool>());
        Assert.All(Blocks(card), b => { Assert.Equal("ARCHIVED", S(b["status"])); Assert.StartsWith("Шафа 2 · полиця", S(b["storageLocation"])); });
        Assert.Equal(1, card["versions"]!.AsArray().Count);
        var events = await Events(id);
        Assert.Contains(MisEvents.ResultFinal, events);
        Assert.DoesNotContain(MisEvents.CriticalResult, events);
        Assert.Equal("report-signed", S((await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = "Змінено" }), HttpStatusCode.Conflict))["code"]));
        Assert.Equal("report-signed", S((await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer }), HttpStatusCode.Conflict))["code"]));
        Assert.Equal("report-signed", S((await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/preliminary", new { text = "Пізно" }), HttpStatusCode.Conflict))["code"]));
        var audit = await Db(_f.TenantId, db => db.AuditLog.AsNoTracking().Where(a => a.EntityId == id).Select(a => a.Action).ToListAsync());
        Assert.Contains("PATH_SIGN", audit);
        Assert.Contains("PATH_GROSS", audit);
    }

    [Fact]
    public async Task Unexpected_malignancy_is_a_critical_result_and_preliminary_goes_to_the_mis()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "Критична");
        var c = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE" }, "K63.5 Поліп товстої кишки");
        var id = S(c["id"]);
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/preliminary", new { text = " " }), HttpStatusCode.BadRequest);
        var pre = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/preliminary", new { text = "Аденокарцинома, остаточно після ІГХ" }));
        Assert.Equal("Аденокарцинома, остаточно після ІГХ", S(pre["preliminary"]!["conclusionText"]));
        Assert.Contains(MisEvents.ResultPreliminary, await Events(id));
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = "Залози з атипією", conclusionText = "Аденокарцинома", icdoTopo = "C18.7", icdoMorph = "8140/3" }));
        var signed = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer = await Signer(Pathologist) }));
        Assert.Contains(signed["warnings"]!.AsArray(), w => S(w).Contains("K63.5"));
        var critical = JsonNode.Parse((await Db(_f.TenantId, db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == id && e.Event == MisEvents.CriticalResult).Select(e => e.Payload).SingleAsync()))!)!;
        Assert.Equal("unexpected-malignancy", S(critical["reason"]));
        Assert.True(critical["acknowledgeRequired"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Double_signature_needs_a_second_pathologist_and_an_edit_resets_the_first_signature()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "Подвійний");
        var c = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE" });
        var id = S(c["id"]);
        await Db(_f.TenantId, async db => { (await db.Settings.SingleAsync()).PathDoubleSignTypes = "FIRST_MALIGNANT"; return await db.SaveChangesAsync(); });
        try
        {
            await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = "Опис", conclusionText = "Карцинома", icdoTopo = "C50.4", icdoMorph = "8500/3" }));
            var first = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer = await Signer(Pathologist) }));
            Assert.True(first["awaitingSecondSignature"]!.GetValue<bool>());
            Assert.Equal(PathStages.Microscopy, S(first["case"]!["stage"]));
            Assert.Equal("FIRST_MALIGNANT", S(first["case"]!["doubleSign"]!["reason"]));
            Assert.Equal("second-signer-required", S((await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer = await Signer(Pathologist) }), HttpStatusCode.Conflict))["code"]));

            var edited = await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { conclusionText = "Карцинома протокова" }));
            Assert.False(edited["doubleSign"]!["awaitingSecondSignature"]!.GetValue<bool>());
            await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer = await Signer(Pathologist) }));
            var secondPathologist = await _f.AsNewEmployeeAsync(LabRoles.Pathologist);
            var second = await Json(await secondPathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer = await Signer(secondPathologist) }));
            Assert.Equal(PathStages.Signed, S(second["case"]!["stage"]));
            Assert.Equal(DemoDataSeeder.Pathologist, S(second["case"]!["doubleSign"]!["firstSignedById"]));
            Assert.Equal(1, second["case"]!["versions"]!.AsArray().Count);

            var next = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE" });
            await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{S(next["id"])}/report", new { micro = "Опис", conclusionText = "Рецидив карциноми", icdoTopo = "C50.4", icdoMorph = "8500/3" }));
            var notFirst = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{S(next["id"])}/report/sign", new { signer = await Signer(Pathologist) }));
            Assert.Null(notFirst["awaitingSecondSignature"]);
            Assert.Equal(PathStages.Signed, S(notFirst["case"]!["stage"]));
        }
        finally
        {
            await Db(_f.TenantId, async db => { (await db.Settings.SingleAsync()).PathDoubleSignTypes = null; return await db.SaveChangesAsync(); });
        }
    }

    [Fact]
    public async Task Addendum_that_changes_the_diagnosis_creates_a_new_version_and_notifies_the_mdk()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "Доповнення");
        var c = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE", "ER", "HER2" });
        var id = S(c["id"]);
        var signer = await Signer(Pathologist);
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/addendum", new { type = "REVIEW", text = "Рано", signer }), HttpStatusCode.Conflict);
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = "Опис", conclusionText = "Карцинома", icdoTopo = "C50.4", icdoMorph = "8500/3", ihc = new[] { new { marker = "ER", resultText = "позитивний" } } }));
        await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer, acknowledgePendingIhc = true }));
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/addendum", new { type = "OTHER", text = "Текст", signer }), HttpStatusCode.BadRequest);
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/addendum", new { type = "CORRECTION", text = "Текст", signer }), HttpStatusCode.BadRequest);
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/addendum", new { type = "CONSULT", text = "Текст", signer }), HttpStatusCode.BadRequest);
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/addendum", new { type = "REVIEW", text = "Текст {x}", signer }), HttpStatusCode.BadRequest);

        var ihc = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/addendum", new { type = "IHC", text = "HER2 негативний", ihc = new[] { new { marker = "HER2", resultText = "негативний", score = "0" } }, signer }));
        Assert.Equal("READY", S(Slides(ihc).Single(x => S(x["stainMethod"]) == "ІГХ HER2")["status"]));
        var changed = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/addendum", new { type = "CORRECTION", text = "Змінено діагноз: протокова карцинома in situ", reason = "Повторний перегляд", changesDiagnosis = true, icdoMorph = "8500/2", signer }));
        var versions = changed["versions"]!.AsArray();
        Assert.Equal(new[] { 1, 2, 3 }, versions.Select(v => v!["version"]!.GetValue<int>()).ToArray());
        Assert.Equal("Карцинома", S(versions[0]!["conclusionText"]));
        Assert.Equal("8500/3", S(versions[0]!["icdoMorph"]));
        Assert.True(versions[2]!["changesDiagnosis"]!.GetValue<bool>());
        Assert.Equal("8500/2", S(versions[2]!["icdoMorph"]));
        var payloads = (await Db(_f.TenantId, db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == id && e.Event == MisEvents.Addendum).OrderBy(e => e.At).Select(e => e.Payload).ToListAsync())).Select(p => JsonNode.Parse(p!)!).ToList();
        Assert.Equal(2, payloads.Count);
        Assert.False(payloads[0]["notifyMdk"]!.GetValue<bool>());
        Assert.True(payloads[1]["notifyMdk"]!.GetValue<bool>());
        Assert.Equal(3, payloads[1]["payload"]!["version"]!.GetValue<int>());
    }

    [Fact]
    public async Task Cito_notice_needs_read_back_and_a_study_and_records_minutes_and_repeats()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "Операційна");
        var biopsy = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE" });
        var notice = new { text = "Злоякісна пухлина, край вільний", notifiedPerson = "Хірург Петренко", method = "PHONE", readBack = true };
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{S(biopsy["id"])}/cito-notice", notice), HttpStatusCode.Conflict);
        var created = await Json(await Pathologist.PostAsJsonAsync($"{B}/referrals", new { patientId = patient, kind = PathKinds.Cito, objects = new[] { Container("1", "Фрагмент") } }));
        var cito = await Accept(Histotech, await Incoming(Histotech, S(created["id"])));
        var id = S(cito["id"]);
        Assert.Equal("cito-no-study", S((await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/cito-notice", notice), HttpStatusCode.Conflict))["code"]));
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new { finish = true, macro = "Фрагмент", pathologistId = DemoDataSeeder.Pathologist, assistantId = DemoDataSeeder.Histotechnician, objects = new[] { new { objectId = S(cito["objects"]!.AsArray()[0]!["id"]), blocks = new[] { new { pieces = 1 } } } } }));
        var noReadBack = await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/cito-notice", new { notice.text, notice.notifiedPerson, notice.method, readBack = false }), HttpStatusCode.UnprocessableEntity);
        Assert.Equal("read-back-required", S(noReadBack["code"]));
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/cito-notice", new { notice.text, notice.notifiedPerson, method = "FAX", readBack = true }), HttpStatusCode.BadRequest);
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/cito-notice", new { notice.text, notifiedPerson = "", notice.method, readBack = true }), HttpStatusCode.BadRequest);

        var done = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/cito-notice", notice));
        Assert.NotNull(done["citoTimer"]!["notifiedAt"]);
        Assert.InRange(done["citoNotices"]!.AsArray().Single()!["minutesFromReceipt"]!.GetValue<int>(), 0, 2);
        Assert.True(done["citoNotices"]!.AsArray().Single()!["readBack"]!.GetValue<bool>());
        var critical = JsonNode.Parse((await Db(_f.TenantId, db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == id && e.Event == MisEvents.CriticalResult).Select(e => e.Payload).SingleAsync()))!)!;
        Assert.True(critical["cito"]!.GetValue<bool>());
        Assert.Equal("Хірург Петренко", S(critical["notifiedPerson"]));
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/cito-notice", notice), HttpStatusCode.Conflict);
        var repeated = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/cito-notice", new { notice.text, notice.notifiedPerson, method = "IN_PERSON", readBack = true, repeat = true }));
        Assert.Equal(2, repeated["citoNotices"]!.AsArray().Count);
        // PostgreSQL зберігає мікросекунди — порівнюємо момент, а не рядок із 7 знаками
        var firstNotified = DateTimeOffset.Parse(S(done["citoTimer"]!["notifiedAt"])!);
        var keptNotified = DateTimeOffset.Parse(S(repeated["citoTimer"]!["notifiedAt"])!);
        Assert.True(Math.Abs((firstNotified - keptNotified).TotalMilliseconds) < 1, $"{firstNotified:O} ≠ {keptNotified:O}");
    }

    [Fact]
    public async Task Conclusion_rights_and_tenants()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "ПраваВисновку");
        var c = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE" });
        var id = S(c["id"]);
        foreach (var denied in new[] { Histotech, Registrar, Nurse, Courier })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/cases/{id}/report/preliminary", new { text = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/cases/{id}/report/addendum", new { type = "REVIEW", text = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/cases/{id}/cito-notice", new { text = "x", notifiedPerson = "y", readBack = true })).StatusCode);
        }
        var tenantB = await _f.CreateTenantAsync(otherRoles: new[] { LabRoles.Pathologist });
        var adminB = await _f.AsAsync(tenantB);
        await Problem(await adminB.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = "Чуже" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/report/preliminary", new { text = "Чуже" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer = await Signer(adminB) }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/report/addendum", new { type = "REVIEW", text = "Чуже", signer = await Signer(adminB) }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/cito-notice", new { text = "Чуже", notifiedPerson = "Хтось", method = "PHONE", readBack = true }), HttpStatusCode.NotFound);
        Assert.Null((await Json(await Pathologist.GetAsync($"{B}/cases/{id}")))["report"]);
    }

    private async Task<string> CytologyCaseInDatabase(string patient, string stage, bool prepared, string? screen, bool covered)
    {
        var created = await Json(await Doctor.PostAsJsonAsync(Api + "mis/referrals", ReferralBody(patient, PathKinds.Cyto, new[] { Container("1", "Мазок") }, cytoMaterial: "GYN", cycleDay: 10)));
        var c = await Accept(Histotech, await Incoming(Histotech, S(created["id"])));
        var id = S(c["id"]);
        await Db(_f.TenantId, async db =>
        {
            var r = await db.PathReferrals.SingleAsync(x => x.OrderId == id);
            r.Stage = stage; r.PreparedAt = prepared ? DateTime.UtcNow : null; r.ScreenAssessment = screen;
            var obj = await db.PathObjects.SingleAsync(x => x.OrderId == id);
            var block = new LabPathBlock { ObjectId = obj.Id, OrderId = id, Code = "A1", Barcode = "PB" + Random.Shared.Next(10000000, 99999999), Stage = PathStages.Staining };
            db.PathBlocks.Add(block);
            db.PathSlides.Add(new LabPathSlide { BlockId = block.Id, OrderId = id, Code = "A1-1", StainMethod = "Папаніколау", Status = "READY", Barcode = "PS" + Random.Shared.Next(10000000, 99999999), CoveredAt = covered ? DateTime.UtcNow : null });
            return await db.SaveChangesAsync();
        });
        return id;
    }

    [Fact]
    public async Task Cytology_signing_rules_and_the_high_grade_critical_result()
    {
        var patient = await NewPatient(Admin, "Цитологія");
        var signer = await Signer(Pathologist);
        var id = await CytologyCaseInDatabase(patient, PathStages.Staining, true, null, false);
        await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { adequacy = "GOOD" }), HttpStatusCode.BadRequest);
        await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { cytoCategory = "ZZZ" }), HttpStatusCode.BadRequest);
        await Problem(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { cytoCategory = "BENIGN" }), HttpStatusCode.BadRequest);
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = "Клітини плоского епітелію", conclusionText = "Без особливостей" }));
        Assert.Equal("adequacy-required", S((await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer }), HttpStatusCode.UnprocessableEntity))["code"]));
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { adequacy = "SATISFACTORY" }));
        Assert.Equal("category-required", S((await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer }), HttpStatusCode.UnprocessableEntity))["code"]));
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { cytoCategory = "NILM" }));
        Assert.Equal("cyto-stage-required", S((await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer }), HttpStatusCode.Conflict))["code"]));
        await Db(_f.TenantId, async db => { (await db.PathReferrals.SingleAsync(x => x.OrderId == id)).Stage = PathStages.Microscopy; return await db.SaveChangesAsync(); });
        Assert.Equal("screening-required", S((await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer }), HttpStatusCode.Conflict))["code"]));
        await Db(_f.TenantId, async db => { (await db.PathReferrals.SingleAsync(x => x.OrderId == id)).ScreenAssessment = "NORMAL"; return await db.SaveChangesAsync(); });
        Assert.Equal("slides-not-covered", S((await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer }), HttpStatusCode.Conflict))["code"]));
        await Db(_f.TenantId, async db => { (await db.PathSlides.SingleAsync(x => x.OrderId == id)).CoveredAt = DateTime.UtcNow; return await db.SaveChangesAsync(); });
        Assert.Equal(PathStages.Signed, S((await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer })))["case"]!["stage"]));
        Assert.DoesNotContain(MisEvents.CriticalResult, await Events(id));

        var hsil = await CytologyCaseInDatabase(patient, PathStages.Microscopy, true, "SUSPECT", true);
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{hsil}/report", new { micro = "Дискаріоз", conclusionText = "HSIL", adequacy = "SATISFACTORY", cytoCategory = "HSIL" }));
        var signed = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{hsil}/report/sign", new { signer }));
        Assert.Contains(signed["warnings"]!.AsArray(), w => S(w).Contains("критичний результат"));
        var critical = JsonNode.Parse((await Db(_f.TenantId, db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == hsil && e.Event == MisEvents.CriticalResult).Select(e => e.Payload).SingleAsync()))!)!;
        Assert.Equal("cytology-high-grade", S(critical["reason"]));
        Assert.Equal("HSIL", S(critical["category"]));

        var unsatisfactory = await CytologyCaseInDatabase(patient, PathStages.Microscopy, true, null, false);
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{unsatisfactory}/report", new { micro = "Мало клітин", conclusionText = "Непридатний матеріал", adequacy = "UNSATISFACTORY" }));
        Assert.Equal(PathStages.Signed, S((await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{unsatisfactory}/report/sign", new { signer })))["case"]!["stage"]));
    }

    [Fact]
    public async Task Signing_needs_the_description_and_the_conclusion_and_addenda_of_every_type_and_double_signature_rules()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "Типи");
        var signer = await Signer(Pathologist);
        var c = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE" });
        var id = S(c["id"]);
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { icdoTopo = "C50.4", icdoMorph = "8500/3" }));
        Assert.Equal("micro-required", S((await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer }), HttpStatusCode.UnprocessableEntity))["code"]));
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = "Опис" }));
        Assert.Equal("conclusion-required", S((await Problem(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer }), HttpStatusCode.UnprocessableEntity))["code"]));
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { conclusionText = "Карцинома" }));
        await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer }));
        await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/addendum", new { type = "MOLECULAR", text = "BRCA1 мутацію не виявлено", signer }));
        var consult = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/addendum", new { type = "CONSULT", consultantName = "Проф. Коваленко, НІР", text = "Діагноз підтверджено", signer }));
        var versions = consult["versions"]!.AsArray();
        Assert.Equal("MOLECULAR", S(versions[1]!["addendumType"]));
        Assert.Equal("CONSULT", S(versions[2]!["addendumType"]));
        Assert.Equal("Проф. Коваленко, НІР", S(versions[2]!["consultantName"]));

        await Db(_f.TenantId, async db => { (await db.Settings.SingleAsync()).PathDoubleSignTypes = "CONSULT,FIRST_MALIGNANT"; return await db.SaveChangesAsync(); });
        try
        {
            var created = await Json(await Pathologist.PostAsJsonAsync($"{B}/referrals", new { patientId = patient, kind = PathKinds.Consult, external = new { institution = "ПАВ", number = "5/26", slides = 1, blocks = 1 } }));
            var cons = S((await Json(await Histotech.PostAsJsonAsync($"{B}/incoming/{S(created["id"])}/accept", new { scannedBarcodes = new string[0] })))["id"]);
            await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{cons}/report", new { micro = "Препарати переглянуто", conclusionText = "Доброякісні зміни", icdoTopo = "C50.4", icdoMorph = "8010/0" }));
            var first = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{cons}/report/sign", new { signer }));
            Assert.True(first["awaitingSecondSignature"]!.GetValue<bool>());
            Assert.Equal("CONSULT", S(first["case"]!["doubleSign"]!["reason"]));

            await Db(_f.TenantId, async db => { (await db.Settings.SingleAsync()).ModulePathologyExt = false; return await db.SaveChangesAsync(); });
            var other = await NewPatient(Admin, "БезРозширення");
            var off = await CaseAtMicroscopy(other, PathKinds.Biopsy, new[] { "HE" });
            await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{S(off["id"])}/report", new { micro = "Опис", conclusionText = "Карцинома", icdoTopo = "C50.4", icdoMorph = "8500/3" }));
            var once = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{S(off["id"])}/report/sign", new { signer }));
            Assert.Null(once["awaitingSecondSignature"]);
            Assert.Equal(PathStages.Signed, S(once["case"]!["stage"]));
        }
        finally
        {
            await Db(_f.TenantId, async db => { var st = await db.Settings.SingleAsync(); st.PathDoubleSignTypes = null; st.ModulePathologyExt = true; return await db.SaveChangesAsync(); });
        }
    }

    private async Task<JsonNode> SignedCase(string patient, string[] methods)
    {
        var c = await CaseAtMicroscopy(patient, PathKinds.Biopsy, methods);
        var id = S(c["id"]);
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = "Пухлина з помірною атипією", conclusionText = "Інвазивна протокова карцинома", icd10 = "C50.4", icdoTopo = "C50.4", icdoMorph = "8500/3" }));
        return (await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer = await Signer(Pathologist) })))["case"]!;
    }

    private static async Task<byte[]> Pdf(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.RequestUri}: {await r.Content.ReadAsStringAsync()}");
        Assert.Equal("application/pdf", r.Content.Headers.ContentType!.MediaType);
        var bytes = await r.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        return bytes;
    }

    [Fact]
    public async Task Issue_act_is_numbered_return_storage_and_the_archive_filters()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "Архів");
        var open = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE" });
        var openBlock = S(Blocks(open).Single()["id"]);
        Assert.Contains("архіву", S((await Problem(await Histotech.PostAsJsonAsync($"{B}/blocks/{openBlock}/issue", new { recipient = "Клініка", purpose = "Консультація" }), HttpStatusCode.Conflict))["detail"]));

        var card = await SignedCase(patient, new[] { "HE", "PAS" });
        var id = S(card["id"]);
        var block = Blocks(card).Single();
        var blockId = S(block["id"]);
        Assert.Equal("ARCHIVED", S(block["status"]));
        foreach (var (field, body) in new (string, object)[]
                 {
                     ("recipient", new { recipient = " ", purpose = "Консультація" }), ("purpose", new { recipient = "Клініка", purpose = "" }),
                     ("scope", new { recipient = "Клініка", purpose = "Консультація", scope = "ABROAD" }), ("recipientUnit", new { recipient = "Лікар", purpose = "Консультація", scope = "INTERNAL" })
                 })
            Assert.Contains(field, (await Problem(await Histotech.PostAsJsonAsync($"{B}/blocks/{blockId}/issue", body), HttpStatusCode.BadRequest))["errors"]!.ToJsonString());

        var issued = await Json(await Histotech.PostAsJsonAsync($"{B}/blocks/{S(block["barcode"])}/issue", new { recipient = "Онкодиспансер, д-р Петренко", document = "Довіреність 12", purpose = "Друга думка", dueBack = DateTime.UtcNow.AddDays(-1), scope = "internal", recipientUnit = "Хірургія" }));
        Assert.Equal("ISSUED", S(issued["status"]));
        Assert.Matches(@"^АВ-\d{6}-[0-9A-F]{6}$", S(issued["actNo"]));
        Assert.Equal("block-issued", S((await Problem(await Histotech.PostAsJsonAsync($"{B}/blocks/{blockId}/issue", new { recipient = "Ще хтось", purpose = "Консультація" }), HttpStatusCode.Conflict))["code"]));

        var row = (await Json(await Histotech.GetAsync($"{B}/archive?q={Uri.EscapeDataString(S(card["caseNo"]))}"))).AsArray().Single()!;
        Assert.Equal("Видано", S(row["statusLabel"]));
        Assert.Equal(2, row["slides"]!.GetValue<int>());
        Assert.Equal("INTERNAL", S(row["issue"]!["scope"]));
        Assert.Equal("Хірургія", S(row["issue"]!["recipientUnit"]));
        Assert.True(row["issue"]!["overdue"]!.GetValue<bool>());
        Assert.Contains((await Json(await Histotech.GetAsync($"{B}/archive?status=overdue"))).AsArray(), x => S(x!["id"]) == blockId);
        Assert.DoesNotContain((await Json(await Histotech.GetAsync($"{B}/archive?status=ARCHIVED"))).AsArray(), x => S(x!["id"]) == blockId);
        Assert.Single((await Json(await Histotech.GetAsync($"{B}/archive?q={S(block["barcode"])}"))).AsArray());
        Assert.DoesNotContain((await Json(await Histotech.GetAsync($"{B}/archive"))).AsArray(), x => S(x!["id"]) == openBlock);
        Assert.Equal("Онкодиспансер, д-р Петренко", S(Blocks(await Json(await Histotech.GetAsync($"{B}/cases/{id}"))).Single()["issue"]!["recipient"]));

        await Pdf(await Histotech.GetAsync($"{B}/issues/{S(issued["issueId"])}/act.pdf"));
        await Problem(await Histotech.GetAsync($"{B}/issues/{Guid.NewGuid()}/act.pdf"), HttpStatusCode.NotFound);
        var audit = await Db(_f.TenantId, db => db.AuditLog.AsNoTracking().Where(a => a.EntityId == blockId).Select(a => a.Action).ToListAsync());
        Assert.Contains("PATH_BLOCK_ISSUE", audit);
        Assert.Contains("PATH_BLOCK_ISSUE_ACT", audit);

        var returned = await Json(await Histotech.PostAsJsonAsync($"{B}/blocks/{blockId}/return", new { }));
        Assert.Equal("ARCHIVED", S(returned["status"]));
        Assert.NotNull(returned["returnedAt"]);
        await Problem(await Histotech.PostAsJsonAsync($"{B}/blocks/{blockId}/return", new { }), HttpStatusCode.Conflict);
        var back = (await Json(await Histotech.GetAsync($"{B}/archive?q={S(block["barcode"])}"))).AsArray().Single()!;
        Assert.Equal("В архіві", S(back["statusLabel"]));
        Assert.Null(back["issue"]);
        Assert.NotNull(back["returnedAt"]);

        var rooms = (await Json(await Histotech.GetAsync($"{B}/rooms"))).AsArray();
        Assert.NotEmpty(rooms);
        var room = rooms[0]!;
        await Problem(await Histotech.PutAsJsonAsync($"{B}/blocks/{blockId}/storage", new { roomId = Guid.NewGuid().ToString(), location = "Шафа 1" }), HttpStatusCode.BadRequest);
        var placed = await Json(await Histotech.PutAsJsonAsync($"{B}/blocks/{blockId}/storage", new { roomId = S(room["id"]), location = " Шафа 4 · полиця 2 · комірка 0007 " }));
        Assert.Equal("Шафа 4 · полиця 2 · комірка 0007", S(placed["storageLocation"]));
        var placedRow = (await Json(await Histotech.GetAsync($"{B}/archive?q={S(block["barcode"])}"))).AsArray().Single()!;
        Assert.Equal(S(room["name"]), S(placedRow["roomName"]));
        Assert.Contains("PATH_BLOCK_STORAGE", await Db(_f.TenantId, db => db.AuditLog.AsNoTracking().Where(a => a.EntityId == blockId).Select(a => a.Action).ToListAsync()));
    }

    [Fact]
    public async Task Slide_disposal_needs_a_reason_and_recreates_a_slide_of_the_same_method_and_rooms_are_kept_per_tenant()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "Утилізація");
        var c = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE", "PAS" });
        var id = S(c["id"]);
        var pas = Slides(c).Single(s => S(s["stainMethod"]).StartsWith("ШИК"));
        await Problem(await Histotech.PostAsJsonAsync($"{B}/slides/{S(pas["id"])}/dispose", new { reason = " " }), HttpStatusCode.BadRequest);
        var disposed = await Json(await Histotech.PostAsJsonAsync($"{B}/slides/{S(pas["barcode"])}/dispose", new { reason = "Брак зрізу", recreate = true }));
        Assert.Equal("DISPOSED", S(disposed["status"]));
        var created = disposed["created"]!;
        Assert.StartsWith("PS", S(created["barcode"]));
        await Problem(await Histotech.PostAsJsonAsync($"{B}/slides/{S(pas["id"])}/dispose", new { reason = "Ще раз" }), HttpStatusCode.Conflict);
        var card = await Json(await Pathologist.GetAsync($"{B}/cases/{id}"));
        var old = Slides(card).Single(s => S(s["id"]) == S(pas["id"]));
        Assert.Equal("Брак зрізу", S(old["disposeReason"]));
        Assert.NotNull(old["disposedAt"]);
        var fresh = Slides(card).Single(s => S(s["id"]) == S(created["id"]));
        Assert.Equal(S(pas["stainMethod"]), S(fresh["stainMethod"]));
        Assert.Equal(S(pas["id"]), S(fresh["replacesSlideId"]));
        Assert.Equal("IN_WORK", S(fresh["status"]));
        Assert.Equal("A1-3", S(fresh["code"]));
        Assert.Contains(card["stageLog"]!.AsArray(), l => (l!["comment"]?.GetValue<string>() ?? "").Contains("Брак зрізу"));
        var noRecreate = await Json(await Histotech.PostAsJsonAsync($"{B}/slides/{S(fresh["id"])}/dispose", new { reason = "Розбите скло" }));
        Assert.Null(noRecreate["created"]);
        Assert.Equal(3, Slides(await Json(await Pathologist.GetAsync($"{B}/cases/{id}"))).Count);

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var roomsB = (await Json(await adminB.GetAsync($"{B}/rooms"))).AsArray();
        Assert.Equal(new[] { "ARC-1", "ARC-2" }, roomsB.Select(r => S(r!["code"])).ToArray());
        Assert.Equal(new[] { "Архів блоків", "Архів скелець" }, roomsB.Select(r => S(r!["name"])).ToArray());
        await Problem(await adminB.PostAsJsonAsync($"{B}/rooms", new { code = "ARC-3", name = " " }), HttpStatusCode.BadRequest);
        var added = await Json(await adminB.PostAsJsonAsync($"{B}/rooms", new { code = " ARC-3 ", name = "Підвал" }));
        Assert.Equal("ARC-3", S(added["code"]));
        await Problem(await adminB.PostAsJsonAsync($"{B}/rooms", new { code = "ARC-3", name = "Дубль" }), HttpStatusCode.Conflict);
        Assert.Equal(3, (await Json(await adminB.GetAsync($"{B}/rooms"))).AsArray().Count);
        Assert.DoesNotContain((await Json(await Histotech.GetAsync($"{B}/rooms"))).AsArray(), r => S(r!["id"]) == S(added["id"]));
        await Problem(await Pathologist.PutAsJsonAsync($"{B}/blocks/{S(Blocks(c).Single()["id"])}/storage", new { roomId = S(added["id"]) }), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Dispatch_before_signing_is_refused_and_a_signed_report_is_queued_with_its_history()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "Розсилка");
        var open = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE" });
        await Problem(await Histotech.PostAsJsonAsync($"{B}/cases/{S(open["id"])}/dispatch", new { address = "doctor@example.org" }), HttpStatusCode.Conflict);

        var card = await SignedCase(patient, new[] { "HE" });
        var id = S(card["id"]);
        await Problem(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/dispatch", new { }), HttpStatusCode.BadRequest);
        await Problem(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/dispatch", new { address = "не-адреса" }), HttpStatusCode.BadRequest);
        await Db(_f.TenantId, async db => { (await db.PathReferrals.SingleAsync(r => r.OrderId == id)).ResultEmail = "onco@example.org"; return await db.SaveChangesAsync(); });
        var byDefault = await Json(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/dispatch", new { }));
        Assert.Equal("onco@example.org", S(byDefault["address"]));
        Assert.Equal("QUEUED", S(byDefault["status"]));
        Assert.Equal(1, byDefault["version"]!.GetValue<int>());
        await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/addendum", new { type = "REVIEW", text = "Перегляд без змін", signer = await Signer(Pathologist) }));
        var second = await Json(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/dispatch", new { address = " surgeon@example.org " }));
        Assert.Equal(2, second["version"]!.GetValue<int>());
        var history = (await Json(await Histotech.GetAsync($"{B}/cases/{id}/dispatches"))).AsArray();
        Assert.Equal(new[] { "surgeon@example.org", "onco@example.org" }, history.Select(h => S(h!["address"])).ToArray());
        Assert.Contains((await Json(await Histotech.GetAsync($"{B}/cases/{id}")))["stageLog"]!.AsArray(), l => (l!["comment"]?.GetValue<string>() ?? "").Contains("поставлено в розсилку: surgeon@example.org"));
        Assert.Contains("PATH_DISPATCH", await Db(_f.TenantId, db => db.AuditLog.AsNoTracking().Where(a => a.EntityId == id).Select(a => a.Action).ToListAsync()));
    }

    [Fact]
    public async Task Cytology_preparation_repeat_screening_method_price_and_analytics()
    {
        var tenantB = await _f.CreateTenantAsync(otherRoles: new[] { LabRoles.Pathologist });
        var adminB = await _f.AsAsync(tenantB);
        var patient = await NewPatient(adminB, "Цитологічна");
        async Task<JsonNode> CytoCase()
        {
            var created = await Json(await adminB.PostAsJsonAsync(Api + "mis/referrals", ReferralBody(patient, PathKinds.Cyto, new[] { Container("1", "Мазок з шийки"), Container("2", "Мазок з цервікального каналу") }, cytoMaterial: "GYN", cycleDay: 9)));
            return await Accept(adminB, await Incoming(adminB, S(created["id"])));
        }
        var histo = await Refer(patient, PathKinds.Biopsy, new[] { Container("1", "Шкіра") }, client: adminB);
        var histoCase = await Accept(adminB, await Incoming(adminB, S(histo["id"])));
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{S(histoCase["id"])}/prepare", new { objects = new[] { new { objectId = "1", slides = new[] { new { method = "PAP" } } } } }), HttpStatusCode.Conflict);

        var c = await CytoCase();
        var id = S(c["id"]);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/prepare-repeat", new { reason = "Мало клітин" }), HttpStatusCode.Conflict);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/prepare", new { objects = new[] { new { objectId = "1", slides = new object[0] } } }), HttpStatusCode.BadRequest);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/prepare", new { objects = new[] { new { objectId = "1", slides = Enumerable.Range(0, 11).Select(_ => new { method = "PAP" }).ToArray() } } }), HttpStatusCode.BadRequest);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/prepare", new { objects = new[] { new { objectId = "9", slides = new[] { new { method = "PAP" } } } } }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/prepare", new { objects = new[] { new { objectId = "1", slides = new[] { new { method = "NOPE" } } } } }), HttpStatusCode.BadRequest);
        var prepared = await Json(await adminB.PostAsJsonAsync($"{B}/cases/{id}/prepare", new
        {
            note = "Рідинна основа",
            objects = new object[] { new { objectId = "1", slides = new object[] { new { method = (string?)null }, new { method = "MGG" } } }, new { objectId = S(c["objects"]!.AsArray()[1]!["id"]), slides = new[] { new { method = "pap" } } } }
        }));
        Assert.Equal(PathStages.Staining, S(prepared["stage"]));
        Assert.NotNull(prepared["cyto"]!["prepared"]);
        Assert.Equal(480m, prepared["price"]!.GetValue<decimal>());
        var slides = Slides(prepared);
        Assert.Equal(new[] { "Папаніколау", "Май-Грюнвальд-Гімза", "Папаніколау" }, slides.Select(s => S(s["stainMethod"])).ToArray());
        Assert.Equal(Enumerable.Range(1, 3).Select(n => $"{S(prepared["caseNo"])}-{n}").ToArray(), slides.Select(s => S(s["code"])).ToArray());
        Assert.Equal(new[] { "A1", "B1" }, Blocks(prepared).Select(b => S(b["code"])).ToArray());
        Assert.Contains(prepared["stageLog"]!.AsArray(), l => (l!["comment"]?.GetValue<string>() ?? "") == "Приготовано скелець: 3; Рідинна основа");
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/prepare", new { objects = new[] { new { objectId = "1", slides = new[] { new { method = "PAP" } } } } }), HttpStatusCode.Conflict);
        Assert.Contains(MisEvents.StageChanged, await Events(id, tenantB.TenantId));

        await Problem(await adminB.PutAsJsonAsync($"{B}/methods/PAP/price", new { price = -1 }), HttpStatusCode.BadRequest);
        await Problem(await adminB.PutAsJsonAsync($"{B}/methods/ZZZ/price", new { price = 10 }), HttpStatusCode.NotFound);
        var priced = await Json(await adminB.PutAsJsonAsync($"{B}/methods/PAP/price", new { price = 200 }));
        Assert.Equal(200m, priced["price"]!.GetValue<decimal>());
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/prepare-repeat", new { reason = " " }), HttpStatusCode.BadRequest);
        var repeated = await Json(await adminB.PostAsJsonAsync($"{B}/cases/{id}/prepare-repeat", new { reason = "Мало клітин" }));
        Assert.Equal(680m, repeated["price"]!.GetValue<decimal>());
        var added = Slides(repeated).Single(s => S(s["code"]) == $"{S(prepared["caseNo"])}-4");
        Assert.Equal("A1", S(Blocks(repeated).Single(b => b["slides"]!.AsArray().Any(s => S(s!["id"]) == S(added["id"])))["code"]));
        Assert.Equal("Папаніколау", S(added["stainMethod"]));
        Assert.Contains(repeated["stageLog"]!.AsArray(), l => (l!["comment"]?.GetValue<string>() ?? "") == "Повторне приготування: Мало клітин");
        var other = await CytoCase();
        Assert.Equal(200m, (await Json(await adminB.PostAsJsonAsync($"{B}/cases/{S(other["id"])}/prepare", new { objects = new[] { new { objectId = "1", slides = new[] { new { method = "PAP" } } } } })))["price"]!.GetValue<decimal>());

        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/screening", new { assessment = "SUSPECT" }), HttpStatusCode.Conflict);
        await Json(await adminB.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage = "STAIN" }));
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/screening", new { assessment = "MAYBE" }), HttpStatusCode.BadRequest);
        var screened = await Json(await adminB.PostAsJsonAsync($"{B}/cases/{id}/screening", new { assessment = "suspect", note = "Клітини з дискаріозом" }));
        var mark = screened["cyto"]!["screening"]!;
        Assert.Equal("SUSPECT", S(mark["assessment"]));
        Assert.Equal("Клітини з дискаріозом", S(mark["note"]));
        Assert.NotNull(mark["at"]);
        Assert.Contains(screened["stageLog"]!.AsArray(), l => (l!["comment"]?.GetValue<string>() ?? "") == "Скринінг: підозра — Клітини з дискаріозом");
        Assert.Equal("SUSPECT", S((await Json(await adminB.GetAsync($"{B}/cases/{id}")))["cyto"]!["screening"]!["assessment"]));

        foreach (var s in Slides(screened)) await Json(await adminB.PostAsJsonAsync($"{B}/scan", new { barcode = S(s["barcode"]), stage = "COVER" }));
        await Json(await adminB.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = "Клітини плоского епітелію", conclusionText = "Без інтраепітеліальних уражень", adequacy = "SATISFACTORY", cytoCategory = "NILM" }));
        Assert.Equal(PathStages.Signed, S((await Json(await adminB.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer = await Signer(adminB) })))["case"]!["stage"]));
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/prepare-repeat", new { reason = "Пізно" }), HttpStatusCode.Conflict);

        var an = await Json(await adminB.GetAsync($"{B}/cytology/analytics"));
        Assert.Equal(2, an["total"]!.GetValue<int>());
        Assert.Equal(1, an["signed"]!.GetValue<int>());
        Assert.Equal(1, an["inWork"]!.GetValue<int>());
        Assert.Equal(0, an["unsatisfactory"]!.GetValue<int>());
        Assert.Equal(1, an["screened"]!.GetValue<int>());
        Assert.Equal(1, an["mismatches"]!.GetValue<int>());
        Assert.Equal(100.0, an["mismatchShare"]!.GetValue<double>());
        Assert.NotNull(an["tatMedianHours"]);
        Assert.Equal("NILM", S(an["byCategory"]!.AsArray().Single()!["category"]));
        Assert.Equal(1, an["byScreener"]!.AsArray().Single()!["count"]!.GetValue<int>());
        Assert.Equal(1, an["byPathologist"]!.AsArray().Single()!["count"]!.GetValue<int>());
        var audit = await Db(tenantB.TenantId, db => db.AuditLog.AsNoTracking().Where(a => a.EntityId == id).Select(a => a.Action).ToListAsync());
        Assert.Contains("CYTO_PREPARE", audit);
        Assert.Contains("CYTO_SCREEN", audit);
    }

    [Fact]
    public async Task Dictionaries_tariffs_staff_and_the_double_signature_setting()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        const string Dict = "/api/v1/lab/dictionaries";
        var d = await Json(await adminB.GetAsync($"{B}/dictionaries"));
        Assert.Equal(420m, d["prices"]!["firstBlock"]!.GetValue<decimal>());
        Assert.Equal(160m, d["cytology"]!["slidePrice"]!.GetValue<decimal>());
        Assert.Equal(5, d["maxMethodsPerBlock"]!.GetValue<int>());
        Assert.Contains(d["icd10"]!.AsArray(), i => S(i!["code"]) == "C50.4");
        Assert.Equal(PathIcd10Starter.Items.Length, d["icd10"]!.AsArray().Count);
        Assert.Equal(new[] { "ARC-1", "ARC-2" }, d["rooms"]!.AsArray().Select(r => S(r!["code"])).ToArray());
        Assert.Contains(d["stains"]!.AsArray(), s => S(s!["code"]) == "PAP" && s["price"]!.GetValue<decimal>() == 160m);
        Assert.Contains(d["stains"]!.AsArray(), s => S(s!["code"]) == "MGG");
        Assert.Equal(new[] { "STANDARD", "DECALC" }, d["tracks"]!.AsArray().Select(t => S(t!["code"])).ToArray());
        Assert.Contains(d["cytology"]!["categories"]!.AsArray(), c => S(c!["code"]) == "HSIL" && c["high"]!.GetValue<bool>() && c["materials"]!.AsArray().Select(m => S(m)).Contains("GYN"));

        await Problem(await adminB.PostAsJsonAsync($"{Dict}/path-prices", new { code = "ZZZ", name = "Невідомий", amount = 1 }), HttpStatusCode.BadRequest);
        await Problem(await adminB.PostAsJsonAsync($"{Dict}/path-prices", new { code = "FIRST_BLOCK", name = "Вирізка", amount = -1 }), HttpStatusCode.BadRequest);
        await Json(await adminB.PostAsJsonAsync($"{Dict}/path-prices", new { code = "FIRST_BLOCK", name = "Вирізка: перший блок", amount = 500 }));
        await Json(await adminB.PostAsJsonAsync($"{Dict}/path-prices", new { code = "CYTO_SLIDE", name = "Цитологія: скельце", amount = 170 }));
        await Problem(await adminB.PostAsJsonAsync($"{Dict}/path-methods", new { code = "BAD", name = "Метод", price = -5 }), HttpStatusCode.BadRequest);
        await Json(await adminB.PostAsJsonAsync($"{Dict}/path-methods", new { code = "ISO-GIEMSA", name = "Ізоляція, Гімза", price = 120 }));
        await Problem(await adminB.PostAsJsonAsync($"{Dict}/path-material-types", new { code = "BIOPSY", name = "Біопсія", slaDays = 400 }), HttpStatusCode.BadRequest);
        await Json(await adminB.PostAsJsonAsync($"{Dict}/path-material-types", new { code = "BIOPSY", name = "Біопсія", slaDays = 7, serviceGroup = "21730", basePrice = 300 }));
        await Problem(await adminB.PostAsJsonAsync($"{Dict}/path-fixatives", new { name = "Формалін", minHours = 80, maxHours = 72 }), HttpStatusCode.BadRequest);
        await Json(await adminB.PostAsJsonAsync($"{Dict}/path-fixatives", new { name = "Формалін 10%", minHours = 6, maxHours = 72 }));
        await Problem(await adminB.PostAsJsonAsync($"{Dict}/path-reject-reasons", new { code = "R1", name = " " }), HttpStatusCode.BadRequest);
        await Json(await adminB.PostAsJsonAsync($"{Dict}/path-reject-reasons", new { code = "R1", name = "Без направлення" }));
        await Json(await adminB.PostAsJsonAsync($"{Dict}/path-templates", new { name = "Ізоляція, молочна залоза · секторальна резекція", macro = "Фрагмент {a}×{b} см", micro = "Протокова карцинома {g}" }));
        await Problem(await adminB.PostAsJsonAsync($"{Dict}/path-ihc-rules", new { topoFrom = "50", topoTo = "C50.9", panel = "ER" }), HttpStatusCode.BadRequest);
        await Problem(await adminB.PostAsJsonAsync($"{Dict}/path-ihc-rules", new { topoFrom = "C51", topoTo = "C50", panel = "ER" }), HttpStatusCode.BadRequest);
        await Problem(await adminB.PostAsJsonAsync($"{Dict}/path-ihc-rules", new { topoFrom = "C50", topoTo = "C50.9", panel = " " }), HttpStatusCode.BadRequest);
        await Json(await adminB.PostAsJsonAsync($"{Dict}/path-ihc-rules", new { topoFrom = "c50", topoTo = "c50.9", morphCodes = "8500/3", panel = "ER,PR", why = "Молочна залоза" }));
        await Problem(await adminB.PostAsJsonAsync($"{Dict}/path-cytology", new { kind = "OTHER", code = "X", name = "Інше" }), HttpStatusCode.BadRequest);
        await Json(await adminB.PostAsJsonAsync($"{Dict}/path-cytology", new { kind = "MATERIAL", code = "URINE", name = "Сеча", sortOrder = 1 }));
        await Problem(await adminB.PostAsJsonAsync($"{Dict}/path-rooms", new { code = "ARC-9", name = " " }), HttpStatusCode.BadRequest);
        await Problem(await adminB.PostAsJsonAsync($"{Dict}/path-rooms", new { code = "ARC-1", name = "Дубль" }), HttpStatusCode.Conflict);

        var after = await Json(await adminB.GetAsync($"{B}/dictionaries"));
        Assert.Equal(500m, after["prices"]!["firstBlock"]!.GetValue<decimal>());
        Assert.Equal(170m, after["cytology"]!["slidePrice"]!.GetValue<decimal>());
        Assert.Contains(after["stains"]!.AsArray(), s => S(s!["code"]) == "ISO-GIEMSA" && s["price"]!.GetValue<decimal>() == 120m);
        Assert.Equal("21730", S(after["materialTypes"]!.AsArray().Single()!["serviceGroup"]));
        Assert.Equal(72, after["fixatives"]!.AsArray().Single()!["maxHours"]!.GetValue<int>());
        Assert.Equal("Без направлення", S(after["rejectReasons"]!.AsArray().Single()!["name"]));
        Assert.Equal("Фрагмент {a}×{b} см", S(after["templates"]!.AsArray().Single()!["macro"]));
        Assert.Equal("C50.9", S(after["reflex"]!.AsArray().Single()!["topoTo"]));
        Assert.Equal(new[] { "URINE" }, after["cytology"]!["materials"]!.AsArray().Select(m => S(m!["code"])).ToArray());
        var dA = await Json(await Histotech.GetAsync($"{B}/dictionaries"));
        Assert.DoesNotContain(dA["stains"]!.AsArray(), s => S(s!["code"]) == "ISO-GIEMSA");
        Assert.DoesNotContain(dA["templates"]!.AsArray(), t => S(t!["name"]) == "Ізоляція, молочна залоза · секторальна резекція");
        Assert.Equal(1, (await Json(await adminB.GetAsync($"{Dict}/path-prices?pageSize=50")))["items"]!.AsArray().Count(p => S(p!["code"]) == "FIRST_BLOCK"));

        var staff = await Json(await Histotech.GetAsync($"{B}/staff"));
        Assert.Contains(staff["pathologists"]!.AsArray(), e => S(e!["id"]) == DemoDataSeeder.Pathologist && S(e["role"]) == "PATHOLOGIST");
        Assert.Contains(staff["assistants"]!.AsArray(), e => S(e!["id"]) == DemoDataSeeder.Histotechnician);
        Assert.DoesNotContain(staff["pathologists"]!.AsArray(), e => S(e!["id"]) == DemoDataSeeder.Registrar);
        Assert.DoesNotContain(staff["assistants"]!.AsArray(), e => S(e!["id"]) == DemoDataSeeder.Nurse);
        Assert.Equal(DemoDataSeeder.Histotechnician, S(staff["current"]));
        var staffB = await Json(await adminB.GetAsync($"{B}/staff"));
        Assert.DoesNotContain(staffB["pathologists"]!.AsArray(), e => S(e!["id"]) == DemoDataSeeder.Pathologist);

        Assert.Contains("pathDoubleSignTypes", (await Problem(await adminB.PutAsJsonAsync(Api + "settings/lab", new { pathDoubleSignTypes = "FIRST_MALIGNANT,SOMETIMES" }), HttpStatusCode.BadRequest))["errors"]!.ToJsonString());
        Assert.Equal("CONSULT,FIRST_MALIGNANT", S((await Json(await adminB.PutAsJsonAsync(Api + "settings/lab", new { pathDoubleSignTypes = "consult; first_malignant consult" })))["pathDoubleSignTypes"]));
        Assert.Equal("CONSULT,FIRST_MALIGNANT", S((await Json(await adminB.GetAsync(Api + "settings/lab")))["pathDoubleSignTypes"]));
        Assert.Null((await Json(await adminB.PutAsJsonAsync(Api + "settings/lab", new { pathDoubleSignTypes = "" })))["pathDoubleSignTypes"]);
        Assert.Null(await Db(_f.TenantId, db => db.Settings.AsNoTracking().Select(s => s.PathDoubleSignTypes).SingleAsync()));
    }

    [Fact]
    public async Task Fixation_limits_and_the_cito_target_are_tenant_settings_and_a_method_price_change_applies_to_new_grossing_only()
    {
        await EnsureMethods(_f.TenantId);
        var tenantB = await _f.CreateTenantAsync(otherRoles: new[] { LabRoles.Pathologist });
        var adminB = await _f.AsAsync(tenantB);
        await Json(await adminB.PutAsJsonAsync(Api + "settings/lab", new { }));
        await Db(tenantB.TenantId, async db =>
        {
            var s = await db.Settings.SingleAsync();
            s.PathologyFixationMinHours = 10; s.PathologyFixationMaxHours = 24; s.PathologyCitoTargetMinutes = 30;
            return await db.SaveChangesAsync();
        });
        var patientB = await NewPatient(adminB);
        var refB = await Refer(patientB, PathKinds.Operative, new[] { Container("1", "Матка", 30), Container("2", "Яєчник", 8), Container("3", "Труба", 12) }, client: adminB);
        var objectsB = (await Incoming(adminB, S(refB["id"])))["objects"]!.AsArray();
        Assert.Contains("більше за максимум 24 год", S(objectsB.Single(o => S(o!["mark"]) == "1")!["fixationWarning"]));
        Assert.Contains("менше за мінімум 10 год", S(objectsB.Single(o => S(o!["mark"]) == "2")!["fixationWarning"]));
        Assert.Null(objectsB.Single(o => S(o!["mark"]) == "3")!["fixationWarning"]);
        var patientA = await NewPatient(Admin);
        var refA = await Refer(patientA, PathKinds.Operative, new[] { Container("1", "Матка", 30), Container("2", "Яєчник", 8) });
        Assert.All((await Incoming(Histotech, S(refA["id"])))["objects"]!.AsArray(), o => Assert.Null(o!["fixationWarning"]));

        var citoB = await Accept(adminB, await Incoming(adminB, S((await Refer(patientB, PathKinds.Cito, new[] { Container("1", "Вузол", 1) }, client: adminB))["id"])));
        var dueB = citoB["slaDueAt"]!.GetValue<DateTime>() - citoB["receivedAt"]!.GetValue<DateTime>();
        Assert.InRange(dueB.TotalMinutes, 29.9, 30.1);
        Assert.Equal(30, (await Json(await adminB.GetAsync($"{B}/cases/{S(citoB["id"])}")))["citoTimer"]!["targetMinutes"]!.GetValue<int>());
        var citoA = await Accept(Histotech, await Incoming(Histotech, S((await Refer(patientA, PathKinds.Cito, new[] { Container("1", "Вузол", 1) }))["id"])));
        Assert.InRange((citoA["slaDueAt"]!.GetValue<DateTime>() - citoA["receivedAt"]!.GetValue<DateTime>()).TotalMinutes, 19.9, 20.1);

        await EnsureMethods(tenantB.TenantId);
        var pasPriceA = (await Db(_f.TenantId, db => db.StainMethods.AsNoTracking().SingleAsync(m => m.Code == "PAS"))).Price;
        async Task<JsonNode> Grossed()
        {
            var c = await AcceptedCase(adminB, patientB, PathKinds.Biopsy, new[] { Container("1", "Шкіра") });
            return await Json(await adminB.PutAsJsonAsync($"{B}/cases/{S(c["id"])}/gross", new
            {
                finish = true, macro = "Шкіра", pathologistId = tenantB.EmployeeId, assistantId = tenantB.EmployeeId, objects = new[] { new { objectId = "1", blocks = new[] { new { pieces = 1, methods = new[] { "HE", "PAS" } } } } }
            }));
        }
        var before = await Grossed();
        Assert.Equal(420m + 180m, before["price"]!.GetValue<decimal>());
        Assert.Equal(250m, (await Json(await adminB.PutAsJsonAsync($"{B}/methods/PAS/price", new { price = 250 })))["price"]!.GetValue<decimal>());
        Assert.Equal(420m + 250m, (await Grossed())["price"]!.GetValue<decimal>());
        Assert.Equal(420m + 180m, (await Json(await adminB.GetAsync($"{B}/cases/{S(before["id"])}")))["price"]!.GetValue<decimal>());
        var pasRow = await Db(tenantB.TenantId, db => db.StainMethods.AsNoTracking().SingleAsync(m => m.Code == "PAS"));
        await Json(await adminB.PutAsJsonAsync($"{Api}dictionaries/path-methods/{pasRow.Id}", new { code = "PAS", name = pasRow.Name, price = 300, isActive = true }));
        Assert.Equal(420m + 300m, (await Grossed())["price"]!.GetValue<decimal>());
        Assert.Equal(pasPriceA, (await Db(_f.TenantId, db => db.StainMethods.AsNoTracking().SingleAsync(m => m.Code == "PAS"))).Price);
    }

    [Fact]
    public async Task Form_014_prints_both_sides_of_a_signed_case_and_the_cytology_variant()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "Форма");
        var open = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE" });
        var draft = await Json(await Histotech.GetAsync($"{B}/cases/{S(open["id"])}/form014"));
        Assert.False(draft["signed"]!.GetValue<bool>());
        Assert.Equal("", S(draft["side2"]!["18. Патогістологічний висновок"]));
        Assert.Equal("", S(draft["side2"]!["Лікар-патологоанатом"]));

        var card = await SignedCase(patient, new[] { "HE", "PAS" });
        var id = S(card["id"]);
        var f = await Json(await Histotech.GetAsync($"{B}/cases/{S(card["caseNo"])}/form014"));
        Assert.True(f["signed"]!.GetValue<bool>());
        Assert.False(f["isCytology"]!.GetValue<bool>());
        var side1 = f["side1"]!;
        Assert.Contains(S(card["patient"]!["name"]), S(side1["3. Пацієнт (ПІБ, стать, дата народження)"]));
        Assert.Contains("жін.", S(side1["3. Пацієнт (ПІБ, стать, дата народження)"]));
        Assert.Contains("14.05.1971", S(side1["3. Пацієнт (ПІБ, стать, дата народження)"]));
        Assert.Equal("первинна", S(side1["4–5. Біопсія первинна / вторинна"]));
        Assert.Contains("C50.4", S(side1["9. Клінічний діагноз; лікар, що направив"]));
        Assert.Equal("№1 — Тканина", S(side1["7. Маркування матеріалу (кількість об'єктів)"]));
        var side2 = f["side2"]!;
        Assert.Equal(S(card["caseNo"]), S(side2["10. № справи"]));
        Assert.Equal("1 / 1", S(side2["15. Кількість шматочків / блоків"]));
        Assert.Contains("ШИК", S(side2["16. Методики забарвлення"]));
        Assert.Contains("Макроопис: Вузол 2 см", S(side2["17. Макро- і мікроскопічний опис"]));
        Assert.Contains("Мікроопис: Пухлина з помірною атипією", S(side2["17. Макро- і мікроскопічний опис"]));
        Assert.Contains("Інвазивна протокова карцинома", S(side2["18. Патогістологічний висновок"]));
        Assert.Contains("МКХ-10: C50.4; МКХ-О: C50.4, 8500/3", S(side2["18. Патогістологічний висновок"]));
        Assert.EndsWith("(КЕП)", S(side2["Лікар-патологоанатом"]));
        Assert.NotEqual("", S(side2["Лаборант"]));
        Assert.Matches(@"^\d{2}\.\d{2}\.\d{4}$", S(side2["Дата дослідження"]));

        await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/addendum", new { type = "REVIEW", text = "Перегляд підтверджує діагноз", signer = await Signer(Pathologist) }));
        Assert.Contains("Доповнення v2 від", S((await Json(await Histotech.GetAsync($"{B}/cases/{id}/form014")))["side2"]!["18. Патогістологічний висновок"]));
        var both = await Pdf(await Histotech.GetAsync($"{B}/cases/{id}/form014.pdf"));
        var one = await Pdf(await Histotech.GetAsync($"{B}/cases/{id}/form014.pdf?sides=2"));
        Assert.True(both.Length > one.Length);

        var cyto = await CytologyCaseInDatabase(patient, PathStages.Microscopy, true, "NORMAL", true);
        var fc = await Json(await Histotech.GetAsync($"{B}/cases/{cyto}/form014"));
        Assert.True(fc["isCytology"]!.GetValue<bool>());
        Assert.Equal("первинне", S(fc["side1"]!["4–5. Дослідження первинне / повторне"]));
        Assert.Equal("1", S(fc["side2"]!["15. Кількість скелець"]));
        Assert.Equal("", S(fc["side2"]!["Лікар-цитолог"]));
        await Pdf(await Histotech.GetAsync($"{B}/cases/{cyto}/form014.pdf?sides=1"));
    }

    [Fact]
    public async Task Archive_cytology_dispatch_and_print_rights_and_tenants()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "ПраваАрхіву");
        var card = await SignedCase(patient, new[] { "HE" });
        var id = S(card["id"]);
        var block = S(Blocks(card).Single()["id"]);
        var slide = S(Slides(card).Single()["id"]);
        var cyto = await CytologyCaseInDatabase(patient, PathStages.Microscopy, true, null, false);
        var issue = await Json(await Admin.PostAsJsonAsync($"{B}/blocks/{block}/issue", new { recipient = "Клініка", purpose = "Консультація" }));
        await Json(await Admin.PostAsJsonAsync($"{B}/blocks/{block}/return", new { }));

        foreach (var reader in new[] { Admin, Pathologist, Histotech, await _f.AsNewEmployeeAsync(LabRoles.PathologyRegistrar) })
            foreach (var url in new[] { "archive", "rooms", "staff", "dictionaries", $"cases/{id}/dispatches", $"cases/{id}/form014" })
                Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync($"{B}/{url}")).StatusCode);
        foreach (var allowed in new[] { Admin, Pathologist, Histotech })
            Assert.Equal(HttpStatusCode.OK, (await allowed.GetAsync($"{B}/cytology/analytics")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Pathologist.PostAsJsonAsync($"{B}/cases/{cyto}/screening", new { assessment = "NORMAL" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Histotech.PostAsJsonAsync($"{B}/cases/{cyto}/screening", new { assessment = "SUSPECT" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Histotech.PutAsJsonAsync($"{B}/blocks/{block}/storage", new { location = "Шафа 1" })).StatusCode);

        foreach (var denied in new[] { Registrar, Nurse, Courier })
        {
            foreach (var url in new[] { "archive", "rooms", "staff", "dictionaries", $"cases/{id}/dispatches", $"cases/{id}/form014", $"cases/{id}/form014.pdf", $"issues/{S(issue["issueId"])}/act.pdf" })
                Assert.Equal(HttpStatusCode.Forbidden, (await denied.GetAsync($"{B}/{url}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/blocks/{block}/issue", new { recipient = "x", purpose = "y" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/blocks/{block}/return", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PutAsJsonAsync($"{B}/blocks/{block}/storage", new { location = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/cases/{id}/dispatch", new { address = "a@b.ua" })).StatusCode);
        }
        foreach (var denied in new[] { Registrar, Nurse, Courier })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/slides/{slide}/dispose", new { reason = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/cases/{cyto}/screening", new { assessment = "NORMAL" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.GetAsync($"{B}/cytology/analytics")).StatusCode);
        }
        foreach (var denied in new[] { Pathologist, Registrar, Nurse, Courier })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/cases/{cyto}/prepare", new { objects = new[] { new { objectId = "1", slides = new[] { new { method = "PAP" } } } } })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/cases/{cyto}/prepare-repeat", new { reason = "x" })).StatusCode);
        }
        foreach (var denied in new[] { Histotech, Registrar, Nurse, Courier })
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/rooms", new { code = "ARC-X", name = "x" })).StatusCode);
        foreach (var denied in new[] { Pathologist, Histotech, Registrar, Nurse, Courier })
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PutAsJsonAsync($"{B}/methods/HE/price", new { price = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Histotech.PostAsJsonAsync($"{B}/cases/{cyto}/prepare-repeat", new { reason = "Мало клітин", method = "PAP" })).StatusCode);

        var tenantB = await _f.CreateTenantAsync(otherRoles: new[] { LabRoles.Pathologist });
        var adminB = await _f.AsAsync(tenantB);
        await Problem(await adminB.PostAsJsonAsync($"{B}/blocks/{block}/issue", new { recipient = "Чужий", purpose = "Консультація" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/blocks/{block}/return", new { }), HttpStatusCode.NotFound);
        await Problem(await adminB.PutAsJsonAsync($"{B}/blocks/{block}/storage", new { location = "Чуже" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/slides/{slide}/dispose", new { reason = "Чуже" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/dispatch", new { address = "a@b.ua" }), HttpStatusCode.NotFound);
        await Problem(await adminB.GetAsync($"{B}/cases/{id}/dispatches"), HttpStatusCode.NotFound);
        await Problem(await adminB.GetAsync($"{B}/cases/{id}/form014"), HttpStatusCode.NotFound);
        await Problem(await adminB.GetAsync($"{B}/cases/{id}/form014.pdf"), HttpStatusCode.NotFound);
        await Problem(await adminB.GetAsync($"{B}/issues/{S(issue["issueId"])}/act.pdf"), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{cyto}/prepare-repeat", new { reason = "Чуже" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{cyto}/screening", new { assessment = "NORMAL" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{cyto}/prepare", new { objects = new[] { new { objectId = "1", slides = new[] { new { method = "PAP" } } } } }), HttpStatusCode.NotFound);
        await Problem(await adminB.PutAsJsonAsync($"{B}/methods/HE/price", new { price = 1 }), HttpStatusCode.NotFound);
        Assert.Empty((await Json(await adminB.GetAsync($"{B}/archive"))).AsArray());
        Assert.Equal(0, (await Json(await adminB.GetAsync($"{B}/cytology/analytics")))["total"]!.GetValue<int>());
        var stillA = await Json(await Pathologist.GetAsync($"{B}/cases/{id}"));
        Assert.Equal("ARCHIVED", S(Blocks(stillA).Single()["status"]));
        Assert.Equal("Шафа 1", S(Blocks(stillA).Single()["storageLocation"]));
        Assert.NotEqual("DISPOSED", S(Slides(stillA).Single()["status"]));
        Assert.Equal(0m, (await Db(_f.TenantId, db => db.StainMethods.AsNoTracking().SingleAsync(m => m.Code == "HE"))).Price);
        Assert.Empty(await Db(_f.TenantId, db => db.PathDispatches.AsNoTracking().Where(x => x.OrderId == id).ToListAsync()));
    }

    private async Task<(HttpClient Admin, string TenantId, string EmployeeId, JsonNode Case)> ExtCaseB(string[] methods)
    {
        var tenantB = await _f.CreateTenantAsync(otherRoles: new[] { LabRoles.Pathologist });
        var adminB = await _f.AsAsync(tenantB);
        await EnsureMethods(tenantB.TenantId);
        var patientB = await NewPatient(adminB, "Розширення");
        var c = await AcceptedCase(adminB, patientB, PathKinds.Biopsy, new[] { Container("1", "Шкіра") });
        var g = await Json(await adminB.PutAsJsonAsync($"{B}/cases/{S(c["id"])}/gross", new
        {
            finish = true, macro = "Шкіра", pathologistId = tenantB.EmployeeId, assistantId = tenantB.EmployeeId, objects = new[] { new { objectId = "1", blocks = new[] { new { pieces = 1, methods } } } }
        }));
        return (adminB, tenantB.TenantId, tenantB.EmployeeId, g);
    }

    [Fact]
    public async Task Module_off_answers_404_module_disabled_and_module_on_serves_the_extension()
    {
        var (adminB, tenantB, _, c) = await ExtCaseB(new[] { "HE" });
        var slide = S(Slides(c).Single()["id"]);
        var block = S(Blocks(c).Single()["id"]);
        await Json(await adminB.PutAsJsonAsync(Api + "settings/lab", new { modules = new Dictionary<string, bool> { ["pathology_ext"] = false } }));
        foreach (var r in new[]
                 {
                     await adminB.PutAsJsonAsync($"{B}/slides/{slide}/wsi", new { url = "https://wsi.example.org/s/1" }), await adminB.DeleteAsync($"{B}/slides/{slide}/wsi"), await adminB.GetAsync($"{B}/cases/{S(c["id"])}/wsi"),
                     await adminB.PostAsJsonAsync($"{B}/slides/{slide}/control", new { result = "PASS" }), await adminB.PostAsJsonAsync($"{B}/cases/{S(c["id"])}/cito-discrepancy", new { level = "NONE" }),
                     await adminB.PostAsJsonAsync($"{B}/blocks/{block}/send-out", new { purpose = "x" }), await adminB.GetAsync($"{B}/send-outs"), await adminB.GetAsync($"{B}/devices"),
                     await adminB.PostAsJsonAsync($"{B}/devices", new { code = "D1", name = "D", kind = "OTHER" }), await adminB.GetAsync($"{B}/blocks/{block}/history"), await adminB.GetAsync($"{B}/analytics")
                 })
            Assert.Equal("MODULE_DISABLED", S((await Problem(r, HttpStatusCode.NotFound))["code"]));
        Assert.Null(await Db(tenantB, db => db.PathSlides.AsNoTracking().Where(s => s.Id == slide).Select(s => s.WsiUrl).SingleAsync()));
        Assert.Equal(HttpStatusCode.OK, (await adminB.GetAsync($"{B}/cases/{S(c["id"])}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Admin.GetAsync($"{B}/devices")).StatusCode);
        await Json(await adminB.PutAsJsonAsync(Api + "settings/lab", new { modules = new Dictionary<string, bool> { ["pathology_ext"] = true } }));
        Assert.Equal("https://wsi.example.org/s/1", S((await Json(await adminB.PutAsJsonAsync($"{B}/slides/{slide}/wsi", new { url = "https://wsi.example.org/s/1" })))["url"]));
    }

    [Fact]
    public async Task Digital_slides_ihc_control_devices_and_block_history()
    {
        var (adminB, tenantB, employeeB, c) = await ExtCaseB(new[] { "HE", "ER" });
        var id = S(c["id"]);
        var he = Slides(c).Single(s => !s["isIhc"]!.GetValue<bool>());
        var er = Slides(c).Single(s => s["isIhc"]!.GetValue<bool>());
        foreach (var (field, body) in new (string, object)[]
                 {
                     ("url", new { url = " " }), ("url", new { url = "ftp://wsi.example.org/x" }), ("url", new { url = "https://" + new string('a', 510) }),
                     ("format", new { url = "https://wsi.example.org/a", format = "JPEG" }), ("magnification", new { url = "https://wsi.example.org/a", magnification = 4 }), ("magnification", new { url = "https://wsi.example.org/a", magnification = 101 })
                 })
            Assert.Contains(field, (await Problem(await adminB.PutAsJsonAsync($"{B}/slides/{S(he["id"])}/wsi", body), HttpStatusCode.BadRequest))["errors"]!.ToJsonString());
        var wsi = await Json(await adminB.PutAsJsonAsync($"{B}/slides/{S(he["barcode"])}/wsi", new { url = " https://wsi.example.org/view?id=77 ", format = "svs", scanner = "Aperio GT 450", magnification = 40, scannedAt = "2026-11-20T10:00:00Z", note = "Перший скан" }));
        Assert.Equal("https://wsi.example.org/view?id=77", S(wsi["url"]));
        Assert.Equal("SVS", S(wsi["format"]));
        var card = await Json(await adminB.GetAsync($"{B}/cases/{id}"));
        var cardWsi = Slides(card).Single(s => S(s["id"]) == S(he["id"]))["wsi"]!;
        Assert.Equal(40, cardWsi["magnification"]!.GetValue<int>());
        Assert.Equal("Aperio GT 450", S(cardWsi["scanner"]));
        Assert.Equal(S(he["id"]), S((await Json(await adminB.GetAsync($"{B}/cases/{S(card["caseNo"])}/wsi"))).AsArray().Single()!["slideId"]));
        var history = await Json(await adminB.GetAsync($"{B}/blocks/{S(Blocks(c).Single()["barcode"])}/history"));
        var wsiStep = history["history"]!.AsArray().Single(h => S(h!["stage"]) == "WSI")!;
        Assert.Equal("Цифрове скельце", S(wsiStep["stageLabel"]));
        Assert.Equal("Aperio GT 450", S(wsiStep["device"]));
        var detached = await Json(await adminB.DeleteAsync($"{B}/slides/{S(he["id"])}/wsi"));
        Assert.True(detached["removed"]!.GetValue<bool>());
        await Problem(await adminB.DeleteAsync($"{B}/slides/{S(he["id"])}/wsi"), HttpStatusCode.Conflict);
        Assert.Empty((await Json(await adminB.GetAsync($"{B}/cases/{id}/wsi"))).AsArray());

        await Problem(await adminB.PostAsJsonAsync($"{B}/slides/{S(he["id"])}/control", new { result = "PASS" }), HttpStatusCode.Conflict);
        await Problem(await adminB.PostAsJsonAsync($"{B}/slides/{S(er["id"])}/control", new { result = "MAYBE" }), HttpStatusCode.BadRequest);
        Assert.Equal("FAIL", S((await Json(await adminB.PostAsJsonAsync($"{B}/slides/{S(er["id"])}/control", new { result = "fail" })))["controlResult"]));
        Assert.Equal("FAIL", S(Slides(await Json(await adminB.GetAsync($"{B}/cases/{id}"))).Single(s => S(s["id"]) == S(er["id"]))["controlResult"]));
        Assert.Null((await Json(await adminB.PostAsJsonAsync($"{B}/slides/{S(er["id"])}/control", new { result = "" })))["controlResult"]);
        await Json(await adminB.PostAsJsonAsync($"{B}/slides/{S(er["id"])}/control", new { result = "PASS" }));

        await Problem(await adminB.PostAsJsonAsync($"{B}/devices", new { code = " ", name = "Гістопроцесор", kind = "PROCESSOR" }), HttpStatusCode.BadRequest);
        await Problem(await adminB.PostAsJsonAsync($"{B}/devices", new { code = "P1", name = " ", kind = "PROCESSOR" }), HttpStatusCode.BadRequest);
        await Problem(await adminB.PostAsJsonAsync($"{B}/devices", new { code = "P1", name = "Гістопроцесор", kind = "OVEN" }), HttpStatusCode.BadRequest);
        var dev = await Json(await adminB.PostAsJsonAsync($"{B}/devices", new { code = "tp-1", name = "Гістопроцесор Leica", kind = "processor" }));
        Assert.Equal("TP-1", S(dev["code"]));
        Assert.Equal("гістопроцесор", S(dev["kindLabel"]));
        await Problem(await adminB.PostAsJsonAsync($"{B}/devices", new { code = "TP-1", name = "Дубль", kind = "OTHER" }), HttpStatusCode.Conflict);
        await Json(await adminB.PostAsJsonAsync($"{B}/devices", new { code = "MT-1", name = "Мікротом", kind = "MICROTOME" }));
        await Json(await adminB.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage = "PROC", device = "TP-1", performerId = employeeB }));
        var withDevice = await Json(await adminB.GetAsync($"{B}/blocks/{S(Blocks(c).Single()["id"])}/history"));
        Assert.Contains(withDevice["history"]!.AsArray(), h => S(h!["stage"]) == "PROC" && S(h["device"]) == "Гістопроцесор Leica" && h["executor"] != null);
        var off = await Json(await adminB.PutAsJsonAsync($"{B}/devices/{S(dev["id"])}", new { code = "TP-1", name = "Гістопроцесор Leica", kind = "PROCESSOR", isActive = false }));
        Assert.False(off["isActive"]!.GetValue<bool>());
        await Problem(await adminB.PutAsJsonAsync($"{B}/devices/{Guid.NewGuid()}", new { code = "X1", name = "X", kind = "OTHER" }), HttpStatusCode.NotFound);
        Assert.Equal(new[] { "MT-1" }, (await Json(await adminB.GetAsync($"{B}/devices"))).AsArray().Select(d => S(d!["code"])).ToArray());
        Assert.Equal(2, (await Json(await adminB.GetAsync($"{B}/devices?all=true"))).AsArray().Count);
        Assert.Equal("device-inactive", S((await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage = "EMB", device = "TP-1" }), HttpStatusCode.Conflict))["code"]));
        await Problem(await adminB.PutAsJsonAsync($"{B}/devices/{S(dev["id"])}", new { code = "MT-1", name = "Дубль", kind = "OTHER" }), HttpStatusCode.Conflict);

        var actions = await Db(tenantB, db => db.AuditLog.AsNoTracking().Select(a => a.Action).ToListAsync());
        Assert.Contains("PATH_WSI_ATTACH", actions);
        Assert.Contains("PATH_WSI_DETACH", actions);
        Assert.Contains("PATH_IHC_CONTROL", actions);
        Assert.Contains(await Db(tenantB, db => db.AuditLog.AsNoTracking().Where(a => a.Entity == "lab_path_device").Select(a => a.Action).ToListAsync()), a => a == "UPDATE");
    }

    [Fact]
    public async Task Block_send_out_returns_the_result_as_an_addendum_and_can_be_cancelled()
    {
        await EnsureMethods(_f.TenantId);
        var external = await Json(await Admin.PostAsJsonAsync(Api + "performers", new { code = "PATH-EXT-" + Random.Shared.Next(1000, 9999), name = "Молекулярна лабораторія «Геном»", kind = "EXTERNAL", exchangeMode = "MANUAL", isActive = true, defaultTatHours = 48 }));
        var inner = await Json(await Admin.PostAsJsonAsync(Api + "performers", new { code = "PATH-INT-" + Random.Shared.Next(1000, 9999), name = "Власна лабораторія", kind = "INTERNAL", exchangeMode = "MANUAL", isActive = true }));
        var patient = await NewPatient(Admin, "Відправка");
        var open = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE" });
        var openBlock = Blocks(open).Single();
        await Problem(await Histotech.PostAsJsonAsync($"{B}/blocks/{S(openBlock["id"])}/send-out", new { performerId = S(external["id"]), purpose = " " }), HttpStatusCode.BadRequest);
        await Problem(await Histotech.PostAsJsonAsync($"{B}/blocks/{S(openBlock["id"])}/send-out", new { performerId = S(inner["id"]), purpose = "BRCA" }), HttpStatusCode.BadRequest);
        await Problem(await Histotech.PostAsJsonAsync($"{B}/blocks/{S(openBlock["id"])}/send-out", new { performerId = Guid.NewGuid().ToString(), purpose = "BRCA" }), HttpStatusCode.BadRequest);
        var sent = await Json(await Histotech.PostAsJsonAsync($"{B}/blocks/{S(openBlock["barcode"])}/send-out", new { performerId = S(external["id"]), purpose = "Молекулярне дослідження BRCA", externalNumber = " G-77 " }));
        Assert.Equal("SENT", S(sent["status"]));
        Assert.Equal("G-77", S(sent["externalNumber"]));
        Assert.Equal(S(open["caseNo"]), S(sent["caseNo"]));
        Assert.InRange((sent["dueAt"]!.GetValue<DateTime>() - DateTime.UtcNow).TotalHours, 47.5, 48.5);
        await Problem(await Histotech.PostAsJsonAsync($"{B}/blocks/{S(openBlock["id"])}/send-out", new { performerId = S(external["id"]), purpose = "Ще раз" }), HttpStatusCode.Conflict);
        Assert.Equal(S(sent["id"]), S((await Json(await Pathologist.GetAsync($"{B}/send-outs?caseId={S(open["caseNo"])}"))).AsArray().Single()!["id"]));
        Assert.Contains((await Json(await Pathologist.GetAsync($"{B}/send-outs?status=sent"))).AsArray(), x => S(x!["id"]) == S(sent["id"]));
        var cancelled = await Json(await Histotech.PostAsJsonAsync($"{B}/send-outs/{S(sent["id"])}/cancel", new { }));
        Assert.Equal("CANCELLED", S(cancelled["status"]));
        await Problem(await Histotech.PostAsJsonAsync($"{B}/send-outs/{S(sent["id"])}/cancel", new { }), HttpStatusCode.Conflict);
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/send-outs/{S(sent["id"])}/return", new { resultText = "Пізно" }), HttpStatusCode.Conflict);

        var again = await Json(await Histotech.PostAsJsonAsync($"{B}/blocks/{S(openBlock["id"])}/send-out", new { performerId = S(external["id"]), purpose = "BRCA", dueAt = DateTime.UtcNow.AddDays(-1) }));
        Assert.True(again["overdue"]!.GetValue<bool>());
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/send-outs/{S(again["id"])}/return", new { resultText = " " }), HttpStatusCode.BadRequest);
        var early = await Json(await Pathologist.PostAsJsonAsync($"{B}/send-outs/{S(again["id"])}/return", new { resultText = "Мутацій BRCA1/2 не виявлено" }));
        Assert.Equal("RETURNED", S(early["status"]));
        Assert.Null(early["addendumVersion"]);
        Assert.Contains((await Json(await Pathologist.GetAsync($"{B}/cases/{S(open["id"])}")))["stageLog"]!.AsArray(), l => (l!["comment"]?.GetValue<string>() ?? "").Contains("(справу ще не підписано)"));

        var signed = await SignedCase(patient, new[] { "HE" });
        var block = Blocks(signed).Single();
        var toSigned = await Json(await Histotech.PostAsJsonAsync($"{B}/blocks/{S(block["id"])}/send-out", new { performerId = S(external["id"]), purpose = "PD-L1" }));
        await Problem(await Pathologist.PostAsJsonAsync($"{B}/send-outs/{S(toSigned["id"])}/return", new { resultText = "PD-L1 TPS 60%" }), HttpStatusCode.BadRequest);
        Assert.Equal("SENT", S((await Json(await Pathologist.GetAsync($"{B}/send-outs?caseId={S(signed["id"])}"))).AsArray().Single()!["status"]));
        var returned = await Json(await Pathologist.PostAsJsonAsync($"{B}/send-outs/{S(toSigned["id"])}/return", new { resultText = "PD-L1 TPS 60%", changesDiagnosis = true, reason = "Нові дані", signer = await Signer(Pathologist) }));
        Assert.Equal(2, returned["addendumVersion"]!.GetValue<int>());
        var after = await Json(await Pathologist.GetAsync($"{B}/cases/{S(signed["id"])}"));
        var addendum = after["versions"]!.AsArray().Last()!;
        Assert.Equal("MOLECULAR", S(addendum["addendumType"]));
        Assert.Equal("Зовнішня лабораторія «Молекулярна лабораторія «Геном»», блок A1 (PD-L1): PD-L1 TPS 60%", S(addendum["conclusionText"]));
        Assert.True(addendum["changesDiagnosis"]!.GetValue<bool>());
        Assert.Contains(MisEvents.Addendum, await Events(S(signed["id"])));

        await Json(await Admin.PostAsJsonAsync($"{B}/blocks/{S(block["id"])}/issue", new { recipient = "Клініка", purpose = "Консультація" }));
        await Problem(await Histotech.PostAsJsonAsync($"{B}/blocks/{S(block["id"])}/send-out", new { performerId = S(external["id"]), purpose = "Ще" }), HttpStatusCode.Conflict);
        var consult = await AcceptedConsultation(Pathologist, patient);
        await Problem(await Histotech.PostAsJsonAsync($"{B}/blocks/{S(Blocks(consult).First()["id"])}/send-out", new { performerId = S(external["id"]), purpose = "Ще" }), HttpStatusCode.Conflict);
        var audit = await Db(_f.TenantId, db => db.AuditLog.AsNoTracking().Where(a => a.Entity == "lab_path_sendout" && (a.EntityId == S(sent["id"]) || a.EntityId == S(toSigned["id"]))).Select(a => a.Action).ToListAsync());
        Assert.Contains("PATH_SENDOUT_CANCEL", audit);
        Assert.Contains("PATH_SENDOUT_RETURN", audit);
    }

    [Fact]
    public async Task Cito_discrepancy_quality_analytics_menu_counters_and_the_audited_sign()
    {
        var (adminB, tenantB, employeeB, c) = await ExtCaseB(new[] { "HE", "ER" });
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{S(c["id"])}/cito-discrepancy", new { level = "NONE" }), HttpStatusCode.Conflict);
        var patientB = await NewPatient(adminB, "Аналітика");
        await Refer(patientB, PathKinds.Biopsy, new[] { Container("1", "Шкіра") }, client: adminB);
        var rejected = await Refer(patientB, PathKinds.Biopsy, new[] { Container("1", "Шкіра") }, client: adminB);
        await Json(await adminB.PostAsJsonAsync($"{B}/incoming/{S(rejected["id"])}/reject", new { reason = "Без маркування" }));
        var cito = await Accept(adminB, await Incoming(adminB, S((await Refer(patientB, PathKinds.Cito, new[] { Container("1", "Вузол", 1) }, client: adminB))["id"])));
        var citoId = S(cito["id"]);
        await Json(await adminB.PutAsJsonAsync($"{B}/cases/{citoId}/gross", new { finish = true, macro = "Вузол", pathologistId = employeeB, assistantId = employeeB, objects = new[] { new { objectId = "1", blocks = new[] { new { pieces = 1, methods = new[] { "HE" } } } } } }));
        foreach (var stage in new[] { "PROC", "EMB", "SECT", "STAIN" }) await Json(await adminB.PostAsJsonAsync($"{B}/cases/{citoId}/advance", new { stage }));
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{citoId}/cito-discrepancy", new { level = "NONE" }), HttpStatusCode.Conflict);

        await Db(tenantB, async db => { (await db.Orders.SingleAsync(o => o.Id == S(c["id"]))).SlaDueAt = DateTime.UtcNow.AddHours(-1); return await db.SaveChangesAsync(); });
        var summary = await Json(await adminB.GetAsync(Api + "worklist/summary"));
        Assert.Equal(1, summary["pathologyIncoming"]!.GetValue<int>());
        Assert.Equal(1, summary["pathologyCito"]!.GetValue<int>());
        Assert.Equal(1, summary["pathologyOverdue"]!.GetValue<int>());

        await Json(await adminB.PutAsJsonAsync($"{B}/cases/{citoId}/report", new { micro = "Опис", conclusionText = "Аденокарцинома", icdoTopo = "C50.4", icdoMorph = "8500/3" }));
        var signer = await Signer(adminB);
        await Json(await adminB.PostAsJsonAsync($"{B}/cases/{citoId}/report/sign", new { signer }));
        var signAudit = (await Json(await adminB.GetAsync($"{Api}audit?entity=lab_order&entityId={citoId}"))).ToJsonString();
        Assert.Contains("PATH_SIGN", signAudit);
        Assert.Contains(S(signer["drfo"]), signAudit);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{citoId}/cito-discrepancy", new { level = "SEVERE" }), HttpStatusCode.BadRequest);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{citoId}/cito-discrepancy", new { level = "MINOR" }), HttpStatusCode.BadRequest);
        var disc = await Json(await adminB.PostAsJsonAsync($"{B}/cases/{S(cito["caseNo"])}/cito-discrepancy", new { level = "major", note = " Плановий: інвазивна карцинома " }));
        Assert.Equal("MAJOR", S(disc["level"]));
        var card = await Json(await adminB.GetAsync($"{B}/cases/{citoId}"));
        Assert.Equal("Плановий: інвазивна карцинома", S(card["citoDiscrepancy"]!["note"]));
        Assert.Contains("PATH_CITO_DISCREPANCY", (await Json(await adminB.GetAsync($"{Api}audit?entity=lab_order&entityId={citoId}"))).ToJsonString());
        var summaryAfter = await Json(await adminB.GetAsync(Api + "worklist/summary"));
        Assert.Equal(0, summaryAfter["pathologyCito"]!.GetValue<int>());

        var er = Slides(c).Single(s => s["isIhc"]!.GetValue<bool>());
        await Json(await adminB.PostAsJsonAsync($"{B}/slides/{S(er["id"])}/control", new { result = "FAIL" }));
        await Json(await adminB.PostAsJsonAsync($"{B}/slides/{S(Slides(c).Single(s => !s["isIhc"]!.GetValue<bool>())["id"])}/dispose", new { reason = "Брак", recreate = true }));

        await Problem(await adminB.GetAsync($"{B}/analytics?from=2026-11-10&to=2026-11-01"), HttpStatusCode.BadRequest);
        await Problem(await adminB.GetAsync($"{B}/analytics?kind=BONE"), HttpStatusCode.BadRequest);
        var a = await Json(await adminB.GetAsync($"{B}/analytics"));
        Assert.Equal(4, a["totals"]!["referrals"]!.GetValue<int>());
        Assert.Equal(2, a["totals"]!["accepted"]!.GetValue<int>());
        Assert.Equal(1, a["totals"]!["signed"]!.GetValue<int>());
        Assert.Equal(2, a["totals"]!["blocks"]!.GetValue<int>());
        var q = a["quality"]!;
        Assert.Equal(1, q["rejected"]!["count"]!.GetValue<int>());
        Assert.Equal(3, q["rejected"]!["decided"]!.GetValue<int>());
        Assert.Equal("Без маркування", S(q["rejected"]!["byReason"]!.AsArray().Single()!["reason"]));
        Assert.Equal(1, q["citoDiscrepancy"]!["major"]!.GetValue<int>());
        Assert.Equal(100.0, q["citoDiscrepancy"]!["sharePercent"]!.GetValue<double>());
        Assert.Equal(1, q["recuts"]!["recut"]!.GetValue<int>());
        Assert.Equal(1, q["ihcControl"]!["failed"]!.GetValue<int>());
        var citoTat = a["tat"]!.AsArray().Single(t => S(t!["kind"]) == PathKinds.Cito)!;
        Assert.Equal(1, citoTat["receiptToConclusion"]!["count"]!.GetValue<int>());
        Assert.Equal(1, citoTat["receiptToGross"]!["count"]!.GetValue<int>());
        Assert.Equal(2, a["workload"]!["pathologists"]!.AsArray().Single()!["cases"]!.GetValue<int>());
        Assert.NotEmpty(a["workload"]!["technicians"]!.AsArray());
        Assert.Equal(1, (await Json(await adminB.GetAsync($"{B}/analytics?kind=CITO")))["totals"]!["referrals"]!.GetValue<int>());
        Assert.Equal(0, (await Json(await adminB.GetAsync($"{B}/analytics?from=2020-01-01&to=2020-01-31")))["totals"]!["referrals"]!.GetValue<int>());
        Assert.Equal(25.0, MedLink.LIS.Api.Services.PathologyExtService.PercentileOf(new List<double> { 10, 20, 30, 40 }, 50));
        Assert.Equal(90.0, MedLink.LIS.Api.Services.PathologyExtService.PercentileOf(Enumerable.Range(1, 10).Select(x => x * 10.0).ToList(), 90));
    }

    [Fact]
    public async Task Extension_rights_and_tenants()
    {
        await EnsureMethods(_f.TenantId);
        var patient = await NewPatient(Admin, "ПраваРозширення");
        var c = await CaseAtMicroscopy(patient, PathKinds.Biopsy, new[] { "HE", "ER" });
        var id = S(c["id"]);
        var slide = S(Slides(c).Single(s => s["isIhc"]!.GetValue<bool>())["id"]);
        var block = S(Blocks(c).Single()["id"]);
        var external = await Json(await Admin.PostAsJsonAsync(Api + "performers", new { code = "PATH-EXT-R" + Random.Shared.Next(100, 999), name = "Лабораторія прав", kind = "EXTERNAL", exchangeMode = "MANUAL", isActive = true }));
        var sendOut = await Json(await Histotech.PostAsJsonAsync($"{B}/blocks/{block}/send-out", new { performerId = S(external["id"]), purpose = "BRCA" }));
        var device = await Json(await Pathologist.PostAsJsonAsync($"{B}/devices", new { code = "R-DEV-" + Random.Shared.Next(100, 999), name = "Пристрій прав", kind = "OTHER" }));

        foreach (var reader in new[] { Admin, Pathologist, Histotech })
            foreach (var url in new[] { $"cases/{id}/wsi", "send-outs", "devices", $"blocks/{block}/history", "analytics" })
                Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync($"{B}/{url}")).StatusCode);
        foreach (var denied in new[] { Registrar, Nurse, Courier })
        {
            foreach (var url in new[] { $"cases/{id}/wsi", "send-outs", "devices", $"blocks/{block}/history", "analytics" })
                Assert.Equal(HttpStatusCode.Forbidden, (await denied.GetAsync($"{B}/{url}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PutAsJsonAsync($"{B}/slides/{slide}/wsi", new { url = "https://wsi.example.org/1" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.DeleteAsync($"{B}/slides/{slide}/wsi")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/slides/{slide}/control", new { result = "PASS" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/blocks/{block}/send-out", new { performerId = S(external["id"]), purpose = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/send-outs/{S(sendOut["id"])}/cancel", new { })).StatusCode);
        }
        foreach (var denied in new[] { Histotech, Registrar, Nurse, Courier })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/cases/{id}/cito-discrepancy", new { level = "NONE" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/send-outs/{S(sendOut["id"])}/return", new { resultText = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync($"{B}/devices", new { code = "X", name = "X", kind = "OTHER" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.PutAsJsonAsync($"{B}/devices/{S(device["id"])}", new { code = "X", name = "X", kind = "OTHER" })).StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await Histotech.PutAsJsonAsync($"{B}/slides/{slide}/wsi", new { url = "https://wsi.example.org/r" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Histotech.PostAsJsonAsync($"{B}/slides/{slide}/control", new { result = "PASS" })).StatusCode);

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        await Problem(await adminB.PutAsJsonAsync($"{B}/slides/{slide}/wsi", new { url = "https://wsi.example.org/b" }), HttpStatusCode.NotFound);
        await Problem(await adminB.DeleteAsync($"{B}/slides/{slide}/wsi"), HttpStatusCode.NotFound);
        await Problem(await adminB.GetAsync($"{B}/cases/{id}/wsi"), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/slides/{slide}/control", new { result = "FAIL" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/cases/{id}/cito-discrepancy", new { level = "NONE" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/blocks/{block}/send-out", new { performerId = S(external["id"]), purpose = "x" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/send-outs/{S(sendOut["id"])}/return", new { resultText = "x" }), HttpStatusCode.NotFound);
        await Problem(await adminB.PostAsJsonAsync($"{B}/send-outs/{S(sendOut["id"])}/cancel", new { }), HttpStatusCode.NotFound);
        await Problem(await adminB.PutAsJsonAsync($"{B}/devices/{S(device["id"])}", new { code = "B1", name = "Б", kind = "OTHER" }), HttpStatusCode.NotFound);
        await Problem(await adminB.GetAsync($"{B}/blocks/{block}/history"), HttpStatusCode.NotFound);
        Assert.Empty((await Json(await adminB.GetAsync($"{B}/send-outs"))).AsArray());
        Assert.Empty((await Json(await adminB.GetAsync($"{B}/devices?all=true"))).AsArray());
        Assert.Equal(0, (await Json(await adminB.GetAsync($"{B}/analytics")))["totals"]!["referrals"]!.GetValue<int>());
        var stillA = await Json(await Pathologist.GetAsync($"{B}/cases/{id}"));
        var ihc = Slides(stillA).Single(s => S(s["id"]) == slide);
        Assert.Equal("https://wsi.example.org/r", S(ihc["wsi"]!["url"]));
        Assert.Equal("PASS", S(ihc["controlResult"]));
        Assert.Equal("SENT", S((await Json(await Pathologist.GetAsync($"{B}/send-outs?caseId={id}"))).AsArray().Single()!["status"]));
    }
}
