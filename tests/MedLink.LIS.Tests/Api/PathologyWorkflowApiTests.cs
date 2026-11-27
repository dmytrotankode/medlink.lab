// Патоморфологія (ТЗ 22.3–22.10): відповідь направника на запит (FR-PAT-002), етикетки справи (FR-PAT-006), візит у кабінеті SimplexMED
// у перехідний період (FR-PAT-009), черги етапів (FR-PAT-024), списання антитіл і реагентів зі складу (FR-PAT-027), файл зображення скельця
// (FR-PAT-028), задачі завідувачу архіву (FR-PAT-072), «Продовження п. 17/18» і джерела автозаповнення 014/о (FR-PAT-082, 083), довідник МКХ-О (FR-PAT-101).
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class PathologyWorkflowApiTests
{
    private const string Api = "/api/v1/lab/";
    private const string B = "/api/v1/lab/pathology";
    private readonly LisApiFactory _f;
    public PathologyWorkflowApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Registrar => _f.As(DemoDataSeeder.Registrar);
    private HttpClient Pathologist => _f.As(DemoDataSeeder.Pathologist);
    private HttpClient Histotech => _f.As(DemoDataSeeder.Histotechnician);

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<string> Problem(HttpResponseMessage r, HttpStatusCode status)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return string.IsNullOrWhiteSpace(text) ? "" : JsonNode.Parse(text)!["code"]?.GetValue<string>() ?? "";
    }

    private async Task<T> Db<T>(Func<LisDbContext, Task<T>> f)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(_f.TenantId, () => f(db));
    }

    private async Task<List<string>> Events(string orderId) =>
        await Db(db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == orderId).OrderBy(e => e.At).Select(e => e.Event).ToListAsync());

    private async Task<string> NewPatient() =>
        S((await Json(await Admin.PostAsJsonAsync(Api + "patients", new { lastName = "Справа", firstName = "Олена " + Guid.NewGuid().ToString("N")[..6], birthDate = "1971-05-14", gender = "F" })))["id"]);

    private static object Container(string mark) =>
        new { mark, description = "Тканина молочної залози", fixative = "10% нейтральний формалін", fixationStartAt = DateTime.UtcNow.AddHours(-12), labeled = true };

    private async Task<JsonNode> Incoming(string id) =>
        (await Json(await Histotech.GetAsync($"{B}/incoming"))).AsArray().Single(x => S(x!["id"]) == id)!;

    private async Task<JsonNode> Accept(string id)
    {
        var item = await Incoming(id);
        return await Json(await Histotech.PostAsJsonAsync($"{B}/incoming/{id}/accept", new { scannedBarcodes = item["objects"]!.AsArray().Select(o => S(o!["barcode"])).ToList() }));
    }

    private async Task<string> Referral(string patient, string kind = PathKinds.Biopsy) =>
        S((await Json(await Pathologist.PostAsJsonAsync($"{B}/referrals", new { patientId = patient, kind, clinicalDiagnosis = "C50.4 Злоякісне новоутворення молочної залози", objects = new[] { Container("1") } })))["id"]);

    /// <summary>Справа після вирізки й обробки (етап мікроскопії); blocks — кількість блоків по одному шматочку, забарвлення Г-Е.</summary>
    private async Task<string> CaseAtMicroscopy(string patient, int blocks = 1)
    {
        var c = await Accept(await Referral(patient));
        var id = S(c["id"]);
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new
        {
            finish = true, macro = "Вузол 2 см", pathologistId = DemoDataSeeder.Pathologist, assistantId = DemoDataSeeder.Histotechnician,
            objects = new[] { new { objectId = S(c["objects"]!.AsArray()[0]!["id"]), blocks = Enumerable.Range(0, blocks).Select(_ => new { pieces = 1 }).ToArray() } }
        }));
        foreach (var stage in new[] { "PROC", "EMB", "SECT", "STAIN" })
            await Json(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage }));
        return id;
    }

    private async Task<JsonNode> Signer() => (await Json(await Pathologist.GetAsync(Api + "ehealth/session")))["testCertificate"]!;

    private async Task Sign(string id, string morph = "8500/3")
    {
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = "Пухлина з помірною атипією", conclusionText = "Інвазивна протокова карцинома", icd10 = "C50.4", icdoTopo = "C50.4", icdoMorph = morph }));
        await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer = await Signer() }));
    }

    private async Task<JsonNode> Case(string id) => await Json(await Pathologist.GetAsync($"{B}/cases/{id}"));

    private static List<JsonNode> Slides(JsonNode c) => c["objects"]!.AsArray().SelectMany(o => o!["blocks"]!.AsArray()).SelectMany(b => b!["slides"]!.AsArray()).Select(x => x!).ToList();

    private static int Pages(byte[] pdf) => Regex.Matches(System.Text.Encoding.Latin1.GetString(pdf), @"/Type\s*/Page[^s]").Count;

    [Fact]
    public async Task Referrer_answer_is_recorded_in_case_events_only_after_a_query_and_is_not_queued_for_the_mis()
    {
        var id = await Referral(await NewPatient());
        Assert.Equal(HttpStatusCode.Conflict, (await Histotech.PostAsJsonAsync($"{B}/incoming/{id}/query-answer", new { text = "Уточнення" })).StatusCode);
        await Json(await Pathologist.PostAsJsonAsync($"{B}/incoming/{id}/query", new { text = "Уточніть локалізацію пухлини" }));
        Assert.Equal(HttpStatusCode.BadRequest, (await Histotech.PostAsJsonAsync($"{B}/incoming/{id}/query-answer", new { text = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Registrar.PostAsJsonAsync($"{B}/incoming/{id}/query-answer", new { text = "x" })).StatusCode);

        var c = await Json(await Histotech.PostAsJsonAsync($"{B}/incoming/{id}/query-answer", new { text = "Верхній зовнішній квадрант, ліва залоза", author = "Ткаченко В. Ю." }));
        Assert.Contains(c["events"]!.AsArray(), e => S(e!["event"]) == MisEvents.Query);
        var answer = Assert.Single(c["events"]!.AsArray(), e => S(e!["event"]) == MisEvents.QueryAnswer)!;
        Assert.Contains("Верхній зовнішній квадрант", S(JsonNode.Parse(S(answer["payload"]))!["text"]));
        Assert.Contains(c["stageLog"]!.AsArray(), l => (l!["comment"]?.GetValue<string>() ?? "").Contains("Відповідь направника (Ткаченко В. Ю.)"));
        Assert.Equal(MisDeliveryStatuses.Delivered, await Db(db => db.MisEvents.Where(e => e.OrderId == id && e.Event == MisEvents.QueryAnswer).Select(e => e.Status).FirstAsync()));
    }

    [Fact]
    public async Task Labels_pdf_for_containers_cassettes_and_slides_is_printable_and_audited()
    {
        var id = await CaseAtMicroscopy(await NewPatient(), blocks: 2);
        foreach (var (what, size) in new[] { ("all", "50x25"), ("all", "30x20"), ("all", "a4"), ("containers", "50x25"), ("blocks", "50x25"), ("slides", "30x20") })
        {
            var r = await Histotech.GetAsync($"{B}/cases/{id}/labels.pdf?what={what}&size={size}");
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal("application/pdf", r.Content.Headers.ContentType!.MediaType);
            Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString((await r.Content.ReadAsByteArrayAsync())[..4]));
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Histotech.GetAsync($"{B}/cases/{id}/labels.pdf?what=усе")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Registrar.GetAsync($"{B}/cases/{id}/labels.pdf")).StatusCode);
        Assert.True(await Db(db => db.AuditLog.AnyAsync(a => a.EntityId == id && a.Action == "PATH_LABELS")));
    }

    [Fact]
    public async Task Simplex_visit_event_is_emitted_on_acceptance_only_while_the_transition_setting_is_on()
    {
        var settings = Api + "settings/lab";
        await Json(await Admin.PutAsJsonAsync(settings, new { pathologyMirrorToSimplexCabinet = true }));
        try
        {
            Assert.True((await Json(await Admin.GetAsync(settings)))["pathologyMirrorToSimplexCabinet"]!.GetValue<bool>());
            var on = S((await Accept(await Referral(await NewPatient())))["id"]);
            var payload = JsonNode.Parse((await Db(db => db.MisEvents.Where(e => e.OrderId == on && e.Event == MisEvents.SimplexVisit).Select(e => e.Payload).FirstAsync()))!)!;
            var body = payload["payload"] ?? payload;
            Assert.Equal(PathologyService.SimplexCabinet, S(body["cabinet"]));
            Assert.Contains(S(body["serviceGroup"]), PathologyService.SimplexServiceGroups);
        }
        finally { await Json(await Admin.PutAsJsonAsync(settings, new { pathologyMirrorToSimplexCabinet = false })); }

        var off = S((await Accept(await Referral(await NewPatient())))["id"]);
        Assert.DoesNotContain(MisEvents.SimplexVisit, await Events(off));
        Assert.Contains(MisEvents.Received, await Events(off));
    }

    [Fact]
    public async Task Stage_queues_count_cases_cito_and_overdue_per_stage_without_the_signed_stage()
    {
        var routine = S((await Accept(await Referral(await NewPatient())))["id"]);
        var cito = S((await Accept(await Referral(await NewPatient(), PathKinds.Cito)))["id"]);
        var late = S((await Accept(await Referral(await NewPatient())))["id"]);
        await Db(db => db.Orders.Where(o => o.Id == late).ExecuteUpdateAsync(s => s.SetProperty(o => o.SlaDueAt, DateTime.UtcNow.AddDays(-2))));

        var list = await Json(await Pathologist.GetAsync($"{B}/cases"));
        var received = list["queues"]!.AsArray().First(q => S(q!["stage"]) == PathStages.Received)!;
        Assert.Equal(PathStages.Label(PathStages.Received), S(received["label"]));
        Assert.True(received["count"]!.GetValue<int>() >= 3);
        Assert.True(received["cito"]!.GetValue<int>() >= 1);
        Assert.True(received["overdue"]!.GetValue<int>() >= 1);
        Assert.DoesNotContain(list["queues"]!.AsArray(), q => S(q!["stage"]) == PathStages.Signed);
        var items = list["items"]!.AsArray().Select(i => S(i!["id"])).ToList();
        Assert.True(items.IndexOf(cito) < items.IndexOf(late));
        Assert.True(items.IndexOf(late) < items.IndexOf(routine));
    }

    [Fact]
    public async Task Antibody_or_reagent_is_written_off_from_stock_with_lot_and_expiry_and_bad_lots_are_refused()
    {
        var code = await Db(async db => (await db.StainMethods.AsNoTracking().FirstAsync(m => m.Name == "Гематоксилін-еозин (Г-Е)")).Code);
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var good = Guid.NewGuid().ToString();
        var expired = Guid.NewGuid().ToString();
        var empty = Guid.NewGuid().ToString();
        var wrong = Guid.NewGuid().ToString();
        await Db(async db =>
        {
            db.ReagentLots.Add(new LabReagentLot { Id = good, TestCode = code, ReagentName = "Еозин", LotNumber = "GOOD-" + suffix, ExpiryDate = DateTime.UtcNow.AddDays(60), TestsInitial = 10, TestsRemaining = 10, MinimumTests = 2 });
            db.ReagentLots.Add(new LabReagentLot { Id = expired, TestCode = code, ReagentName = "Еозин", LotNumber = "OLD-" + suffix, ExpiryDate = DateTime.UtcNow.AddDays(-3), TestsInitial = 10, TestsRemaining = 10, MinimumTests = 2 });
            db.ReagentLots.Add(new LabReagentLot { Id = empty, TestCode = code, ReagentName = "Еозин", LotNumber = "EMPTY-" + suffix, ExpiryDate = DateTime.UtcNow.AddDays(90), TestsInitial = 10, TestsRemaining = 0, MinimumTests = 2 });
            db.ReagentLots.Add(new LabReagentLot { Id = wrong, TestCode = "ZZ-OTHER", ReagentName = "Інше антитіло", LotNumber = "WR-" + suffix, ExpiryDate = DateTime.UtcNow.AddDays(30), TestsInitial = 5, TestsRemaining = 5 });
            return await db.SaveChangesAsync();
        });

        var id = await CaseAtMicroscopy(await NewPatient(), blocks: 3);
        var slides = Slides(await Case(id)).Select(s => S(s["id"])).ToList();
        var lots = (await Json(await Histotech.GetAsync($"{B}/reagent-lots?code={code}"))).AsArray();
        Assert.Contains(lots, l => S(l!["lotNumber"]) == "OLD-" + suffix && l["expired"]!.GetValue<bool>() && !l["usable"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.Forbidden, (await Pathologist.PostAsJsonAsync($"{B}/slides/{slides[0]}/reagent", new { lotId = good })).StatusCode);

        Assert.Equal("reagent-expired", await Problem(await Histotech.PostAsJsonAsync($"{B}/slides/{slides[0]}/reagent", new { lotId = expired }), HttpStatusCode.Conflict));
        Assert.Equal("reagent-insufficient", await Problem(await Histotech.PostAsJsonAsync($"{B}/slides/{slides[0]}/reagent", new { lotId = empty }), HttpStatusCode.Conflict));
        Assert.Equal(HttpStatusCode.BadRequest, (await Histotech.PostAsJsonAsync($"{B}/slides/{slides[0]}/reagent", new { lotId = wrong })).StatusCode);

        var ok = await Json(await Histotech.PostAsJsonAsync($"{B}/slides/{slides[0]}/reagent", new { lotId = good }));
        Assert.Equal("GOOD-" + suffix, S(ok["lotNumber"]));
        Assert.Equal(9, ok["remaining"]!.GetValue<int>());
        var view = Slides(await Case(id)).Single(s => S(s["id"]) == slides[0])["reagent"]!;
        Assert.Equal("GOOD-" + suffix, S(view["lot"]));
        Assert.True(view["expiry"]!.GetValue<DateTime>() > DateTime.UtcNow);
        Assert.Equal(9, await Db(db => db.ReagentLots.Where(l => l.Id == good).Select(l => l.TestsRemaining).FirstAsync()));
        Assert.True(await Db(db => db.ReagentConsumptions.AnyAsync(c => c.LotId == good && c.Kind == "PATHOLOGY" && c.Units == 1)));
        Assert.Equal(HttpStatusCode.Conflict, (await Histotech.PostAsJsonAsync($"{B}/slides/{slides[0]}/reagent", new { lotId = good })).StatusCode);

        // без явного лота — придатний лот із найближчим строком (FEFO); прострочений і порожній пропускаються
        var auto = await Json(await Histotech.PostAsJsonAsync($"{B}/slides/{slides[1]}/reagent", new { }));
        Assert.DoesNotContain("OLD-" + suffix, S(auto["lotNumber"]));
        Assert.DoesNotContain("EMPTY-" + suffix, S(auto["lotNumber"]));

        // лот, що опустився до мінімуму, дає попередження
        await Db(db => db.ReagentLots.Where(l => l.Id == good).ExecuteUpdateAsync(s => s.SetProperty(l => l.TestsRemaining, 2)));
        var warn = await Json(await Histotech.PostAsJsonAsync($"{B}/slides/{slides[2]}/reagent", new { lotId = good }));
        Assert.Contains("мінімум", S(warn["warning"]));
    }

    [Fact]
    public async Task Slide_image_file_is_stored_with_hash_downloaded_replaced_and_removed()
    {
        var id = await CaseAtMicroscopy(await NewPatient());
        var sid = S(Slides(await Case(id))[0]["id"]);
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

        static MultipartFormDataContent Form(byte[] bytes, string type, string name)
        {
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue(type);
            return new MultipartFormDataContent { { file, "file", name } };
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await Registrar.PostAsync($"{B}/slides/{sid}/wsi/image", Form(png, "image/png", "a.png"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Histotech.PostAsync($"{B}/slides/{sid}/wsi/image", Form(png, "text/plain", "a.txt"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Histotech.PostAsync($"{B}/slides/{sid}/wsi/image", Form(Array.Empty<byte>(), "image/png", "a.png"))).StatusCode);

        var up = await Histotech.PostAsync($"{B}/slides/{sid}/wsi/image", Form(png, "image/png", "scan-001.png"));
        Assert.Equal(HttpStatusCode.Created, up.StatusCode);
        var meta = await Json(up);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(png)).ToLowerInvariant(), S(meta["sha256"]));
        Assert.Equal(png.Length, meta["sizeBytes"]!.GetValue<int>());

        var get = await Pathologist.GetAsync($"{B}/slides/{sid}/wsi/image");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal(png, await get.Content.ReadAsByteArrayAsync());
        Assert.Equal(S(meta["imageId"]), S(Slides(await Case(id))[0]["wsiImageId"]));
        Assert.Contains((await Json(await Pathologist.GetAsync($"{B}/cases/{id}/wsi"))).AsArray(), w => S(w!["imageId"]) == S(meta["imageId"]));

        // заміна: попередній файл позначається видаленим
        var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, 0x4A, 0x46, 0x49, 0x46, 0, 1, 1, 0, 0, 1, 0, 1, 0, 0, 0xFF, 0xD9 };
        var again = await Json(await Histotech.PostAsync($"{B}/slides/{sid}/wsi/image", Form(jpeg, "image/jpeg", "scan-002.jpg")));
        Assert.NotEqual(S(meta["imageId"]), S(again["imageId"]));
        Assert.Equal(jpeg, await (await Pathologist.GetAsync($"{B}/slides/{sid}/wsi/image")).Content.ReadAsByteArrayAsync());
        Assert.Equal(RecordStates.Deleted, await Db(db => db.Attachments.Where(a => a.Id == S(meta["imageId"])).Select(a => a.RecordState).FirstAsync()));

        await Json(await Histotech.DeleteAsync($"{B}/slides/{sid}/wsi/image"));
        Assert.Equal(HttpStatusCode.NotFound, (await Pathologist.GetAsync($"{B}/slides/{sid}/wsi/image")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Histotech.DeleteAsync($"{B}/slides/{sid}/wsi/image")).StatusCode);
    }

    private async Task<(string Case, string Block, string Issue)> OverdueIssue()
    {
        var id = await CaseAtMicroscopy(await NewPatient());
        await Sign(id);
        var blockId = S((await Case(id))["objects"]![0]!["blocks"]![0]!["id"]);
        var issued = await Json(await Histotech.PostAsJsonAsync($"{B}/blocks/{blockId}/issue", new { recipient = "НІР", document = "Акт", purpose = "Друга думка", dueBack = DateTime.UtcNow.AddDays(7) }));
        var issueId = S(issued["issueId"]);
        await Db(db => db.PathIssues.Where(i => i.Id == issueId).ExecuteUpdateAsync(s => s.SetProperty(i => i.DueBack, DateTime.UtcNow.AddDays(-2))));
        return (id, blockId, issueId);
    }

    [Fact]
    public async Task Overdue_return_creates_one_head_task_which_return_or_the_head_closes()
    {
        var a = await OverdueIssue();
        var t = (await Json(await Histotech.GetAsync($"{B}/archive/tasks"))).AsArray().First(x => S(x!["issueId"]) == a.Issue)!;
        Assert.Equal("HEAD", S(t["assigneeRole"]));
        Assert.Equal(PathArchiveTaskStatuses.Open, S(t["status"]));
        Assert.Equal(a.Case, S(t["caseId"]));
        Assert.Contains("Не повернуто у строк", S(t["text"]));
        Assert.True((await Json(await Histotech.GetAsync($"{B}/summary")))["archiveTasks"]!.GetValue<int>() >= 1);
        Assert.Single((await Json(await Histotech.GetAsync($"{B}/archive/tasks"))).AsArray(), x => S(x!["issueId"]) == a.Issue);

        await Json(await Histotech.PostAsync($"{B}/blocks/{a.Block}/return", null));
        Assert.DoesNotContain((await Json(await Histotech.GetAsync($"{B}/archive/tasks"))).AsArray(), x => S(x!["issueId"]) == a.Issue);
        var done = (await Json(await Histotech.GetAsync($"{B}/archive/tasks?status=DONE"))).AsArray().First(x => S(x!["issueId"]) == a.Issue)!;
        Assert.Equal("Блок повернуто в архів", S(done["closeNote"]));

        var b = await OverdueIssue();
        var tb = S((await Json(await Histotech.GetAsync($"{B}/archive/tasks"))).AsArray().First(x => S(x!["issueId"]) == b.Issue)!["id"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await Histotech.PostAsJsonAsync($"{B}/archive/tasks/{tb}/close", new { note = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PostAsJsonAsync($"{B}/archive/tasks/{tb}/close", new { note = "" })).StatusCode);
        await Json(await Admin.PostAsJsonAsync($"{B}/archive/tasks/{tb}/close", new { note = "Зв'язались з отримувачем, повернуть до п'ятниці" }));
        Assert.Equal(HttpStatusCode.Conflict, (await Admin.PostAsJsonAsync($"{B}/archive/tasks/{tb}/close", new { note = "ще раз" })).StatusCode);
    }

    [Fact]
    public async Task Long_description_moves_to_a_continuation_page_and_every_form014_field_names_its_source()
    {
        var shortId = await CaseAtMicroscopy(await NewPatient());
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{shortId}/report", new { micro = "Фіброаденома, короткий опис" }));
        Assert.Empty((await Json(await Pathologist.GetAsync($"{B}/cases/{shortId}/form014")))["continuation"]!.AsArray());
        var shortPdf = await (await Pathologist.GetAsync($"{B}/cases/{shortId}/form014.pdf?sides=1,2")).Content.ReadAsByteArrayAsync();

        var id = await CaseAtMicroscopy(await NewPatient());
        var longText = string.Join(" ", Enumerable.Range(1, 260).Select(i => "клітини-" + i));
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = longText }));
        var form = await Json(await Pathologist.GetAsync($"{B}/cases/{id}/form014"));
        var cont = form["continuation"]!.AsArray().Select(S).ToList();
        Assert.Contains("17. Макро- і мікроскопічний опис", cont);
        Assert.DoesNotContain(cont, k => k.StartsWith("18."));
        Assert.Contains("клітини-260", S(form["side2"]!["17. Макро- і мікроскопічний опис"]));
        var pdf = await (await Pathologist.GetAsync($"{B}/cases/{id}/form014.pdf?sides=1,2")).Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf[..4]));
        if (Pages(shortPdf) > 0) Assert.Equal(Pages(shortPdf) + 1, Pages(pdf));

        var src = form["sources"]!.AsObject();
        Assert.Equal(form["side1"]!.AsObject().Count + form["side2"]!.AsObject().Count, src.Count);
        Assert.Contains(src, kv => kv.Key.StartsWith("3.") && S(kv.Value).StartsWith("МІС"));
        Assert.Contains("ЛІС", S(src.First(kv => kv.Key.StartsWith("17.")).Value));
        Assert.Contains(src, kv => kv.Key.StartsWith("18.") && S(kv.Value).StartsWith("ЛІС"));
        Assert.True(PathologyService.NeedsContinuation(longText));
        Assert.EndsWith("«Продовження п. 17/18»)", PathologyService.InlinePart(longText));
    }

    [Fact]
    public async Task Icdo_dictionary_is_editable_by_the_admin_validated_and_protects_codes_used_in_reports()
    {
        var dict = await Json(await Pathologist.GetAsync($"{B}/dictionaries"));
        Assert.Contains(dict["topo"]!.AsArray(), t => S(t!["code"]) == "C50.4");
        Assert.Contains(dict["morph"]!.AsArray(), t => S(t!["code"]) == "8500/3");

        Assert.Equal(HttpStatusCode.Forbidden, (await Pathologist.PutAsJsonAsync($"{B}/icdo", new { axis = "MORPH", code = "8123/1", name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PutAsJsonAsync($"{B}/icdo", new { axis = "MORPH", code = "81231", name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PutAsJsonAsync($"{B}/icdo", new { axis = "TOPO", code = "50.4", name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PutAsJsonAsync($"{B}/icdo", new { axis = "ЩОСЬ", code = "C50", name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PutAsJsonAsync($"{B}/icdo", new { axis = "MORPH", code = "8123/1", name = "" })).StatusCode);

        await Json(await Admin.PutAsJsonAsync($"{B}/icdo", new { axis = "MORPH", code = "8123/1", name = "Тестова пухлина (демо)" }));
        var edited = await Json(await Admin.PutAsJsonAsync($"{B}/icdo", new { axis = "MORPH", code = "8123/1", name = "Тестова пухлина, уточнена" }));
        Assert.False(edited["created"]!.GetValue<bool>());
        Assert.Contains((await Json(await Pathologist.GetAsync($"{B}/dictionaries")))["morph"]!.AsArray(), t => S(t!["code"]) == "8123/1" && S(t["name"]) == "Тестова пухлина, уточнена");

        var id = await CaseAtMicroscopy(await NewPatient());
        await Sign(id, morph: "8123/1");
        Assert.Equal(HttpStatusCode.Conflict, (await Admin.DeleteAsync($"{B}/icdo/MORPH/{Uri.EscapeDataString("8123/1")}")).StatusCode);

        await Json(await Admin.PutAsJsonAsync($"{B}/icdo", new { axis = "TOPO", code = "C77.9", name = "Лімфатичний вузол (демо)" }));
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{B}/icdo/TOPO/C77.9")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.DeleteAsync($"{B}/icdo/TOPO/C77.9")).StatusCode);
    }
}

public class PathologyLabelPdfTests
{
    /// <summary>Літеро-цифрові штрихкоди ПГД (PO/PB/PS) вміщуються на етикетках усіх розмірів (раніше 50×25 падав на розкладці).</summary>
    [Theory]
    [InlineData("PO00000123", "50x25")]
    [InlineData("PS00000123", "50x25")]
    [InlineData("PB00000123", "30x20")]
    [InlineData("PS00000123", "a4")]
    public void Alphanumeric_pathology_barcode_fits_every_label_size(string barcode, string size)
    {
        var pdf = new LabelPdfService().GenerateLabelsPdf(new[] { new LabelDto { Barcode = barcode, PatientName = "Справа Олена Вікторівна", PatientBirthDate = new DateTime(1971, 5, 14), Tube = "Скельце A1-1", OrderNumber = "ПГД-26-0001", CollectedAt = DateTime.UtcNow } }, size);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
