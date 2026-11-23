using System.Net;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class SampleProcessingRulesApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public SampleProcessingRulesApiTests(LisApiFactory f) => _f = f;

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
        return JsonNode.Parse(text)!.ToJsonString(Relaxed);
    }

    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static object StorageTemplate(string name) => new
    {
        name,
        stages = new object[]
        {
            new { code = "received", name = "Прийом", isRequired = true },
            new { code = "centrifuged", name = "Центрифугування", isRequired = true },
            new { code = "stored", name = "Зберігання", isRequired = false },
            new { code = "disposed", name = "Утилізація", isRequired = false }
        }
    };

    private sealed record Lab(HttpClient Admin, string TenantId, string TestCode, string PatientId);

    private async Task<Lab> LabAsync(string templateCode, string sectionType)
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        var tag = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        await Json(await admin.PutAsJsonAsync($"{Base}/workflow-templates/{templateCode}", StorageTemplate("Зберігання " + tag)));
        var section = await Json(await admin.PostAsJsonAsync($"{Base}/sections", new { code = "S" + tag, name = "Підрозділ " + tag, sectionType, workflowTemplateCode = templateCode }));
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        var code = "ST" + tag;
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code, name = "Показник " + tag, unit = "од", decimalPlaces = 1, biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM", labSectionId = S(section["id"]) }));
        var patient = await Json(await admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Етапна", firstName = "Пацієнтка " + tag, birthDate = "1980-02-03", gender = "F" }));
        return new Lab(admin, tenant.TenantId, code, S(patient["id"]));
    }

    private static async Task<string> ReceivedSampleAsync(Lab lab)
    {
        var order = await Json(await lab.Admin.PostAsJsonAsync($"{Base}/orders", new { patientId = lab.PatientId, testIds = new[] { lab.TestCode } }));
        var barcode = S(order["samples"]![0]!["barcode"]);
        await Json(await lab.Admin.PostAsJsonAsync($"{Base}/samples/{barcode}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
        await Json(await lab.Admin.PostAsJsonAsync($"{Base}/samples/{barcode}/receive", new { }));
        return barcode;
    }

    private static Task<HttpResponseMessage> Stage(HttpClient c, string barcode, object body) => c.PostAsJsonAsync($"{Base}/samples/{barcode}/stage", body);

    [Fact]
    public async Task Stage_on_a_disposed_or_rejected_sample_is_refused_and_storage_stages_keep_the_retention_term()
    {
        var a = await LabAsync("STORE22", "MICROBIOLOGY");
        var b = await LabAsync("STORE22", "PATHOLOGY");
        var barcode = await ReceivedSampleAsync(a);

        Assert.Contains("CENTRIFUGED", await Problem(await Stage(a.Admin, barcode, new { stageCode = "STORED" }), HttpStatusCode.Conflict));
        await Json(await Stage(a.Admin, barcode, new { stageCode = "centrifuged", note = "3000 об/хв" }));
        await Problem(await Stage(a.Admin, barcode, new { stageCode = "STORED", retentionDays = 0 }), HttpStatusCode.BadRequest);
        var stored = await Json(await Stage(a.Admin, barcode, new { stageCode = "STORED" }));
        Assert.Equal("STORED", S(stored["sampleStatus"]));
        Assert.Equal(DateTime.UtcNow.Date.AddDays(30), stored["retainUntil"]!.GetValue<DateTime>().Date);

        var stages = await Json(await a.Admin.GetAsync($"{Base}/samples/{barcode}/stages"));
        var timeline = stages["timeline"]!.AsArray();
        Assert.Equal(new[] { "RECEIVED", "CENTRIFUGED", "STORED", "DISPOSED" }, timeline.Select(t => S(t!["code"])).ToArray());
        var centrifuged = timeline.Single(t => S(t!["code"]) == "CENTRIFUGED")!;
        Assert.True(centrifuged["done"]!.GetValue<bool>());
        Assert.True(centrifuged["minutesFromPrevious"]!.GetValue<double>() >= 0);
        Assert.Null(timeline.Single(t => S(t!["code"]) == "DISPOSED")!["minutesFromPrevious"]);
        Assert.True(stages["totalMinutes"]!.GetValue<double>() >= 0);
        var storedEvent = stages["events"]!.AsArray().Single(e => S(e!["stageCode"]) == "STORED")!;
        Assert.Equal(30, storedEvent["data"]!["retentionDays"]!.GetValue<int>());
        Assert.Contains("retainUntil", (await Json(await a.Admin.GetAsync($"{Base}/audit?entity=lab_sample_stage_event&entityId={S(stored["eventId"])}"))).ToJsonString(Relaxed));

        var disposed = await Json(await Stage(a.Admin, barcode, new { stageCode = "DISPOSED" }));
        Assert.Equal("DISPOSED", S(disposed["sampleStatus"]));
        Assert.Contains("утилізована", await Problem(await Stage(a.Admin, barcode, new { stageCode = "DISPOSED" }), HttpStatusCode.Conflict));

        var second = await ReceivedSampleAsync(a);
        await Json(await Stage(a.Admin, second, new { stageCode = "CENTRIFUGED" }));
        var keptFive = await Json(await Stage(a.Admin, second, new { stageCode = "STORED", retentionDays = 5 }));
        Assert.Equal(DateTime.UtcNow.Date.AddDays(5), keptFive["retainUntil"]!.GetValue<DateTime>().Date);

        var rejected = await ReceivedSampleAsync(a);
        await Json(await a.Admin.PostAsJsonAsync($"{Base}/samples/{rejected}/reject", new { reason = "Гемоліз зразка", createRepeatOrder = false }));
        Assert.Contains("відбракована", await Problem(await Stage(a.Admin, rejected, new { stageCode = "CENTRIFUGED" }), HttpStatusCode.Conflict));

        var barcodeB = await ReceivedSampleAsync(b);
        await Json(await Stage(b.Admin, barcodeB, new { stageCode = "CENTRIFUGED" }));
        var storedB = await Json(await Stage(b.Admin, barcodeB, new { stageCode = "STORED" }));
        Assert.Equal(DateTime.UtcNow.Date.AddDays(3650), storedB["retainUntil"]!.GetValue<DateTime>().Date);
        Assert.Equal(HttpStatusCode.NotFound, (await Stage(b.Admin, second, new { stageCode = "DISPOSED" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.GetAsync($"{Base}/samples/{rejected}/stages")).StatusCode);
        Assert.Equal(new[] { "CENTRIFUGED", "STORED", "DISPOSED" }, (await Json(await a.Admin.GetAsync($"{Base}/samples/{barcode}/stages")))["events"]!.AsArray().Select(e => S(e!["stageCode"])).ToArray());
        Assert.Equal(new[] { "CENTRIFUGED", "STORED" }, (await Json(await b.Admin.GetAsync($"{Base}/samples/{barcodeB}/stages")))["events"]!.AsArray().Select(e => S(e!["stageCode"])).ToArray());

        Assert.Equal(HttpStatusCode.Forbidden, (await Stage(_f.As(DemoDataSeeder.Courier), second, new { stageCode = "DISPOSED" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Stage(_f.As(DemoDataSeeder.Registrar), second, new { stageCode = "DISPOSED" })).StatusCode);

        Assert.Equal(5, await _f.Db(db => db.StageEvents.AsNoTracking().CountAsync(), a.TenantId));
        Assert.Equal(2, await _f.Db(db => db.StageEvents.AsNoTracking().CountAsync(), b.TenantId));
    }

    [Fact]
    public async Task Cytology_section_samples_are_kept_3650_days_by_default()
    {
        var c = await LabAsync("STORE29", "CYTOLOGY");
        var barcode = await ReceivedSampleAsync(c);
        await Json(await Stage(c.Admin, barcode, new { stageCode = "CENTRIFUGED" }));
        var stored = await Json(await Stage(c.Admin, barcode, new { stageCode = "STORED" }));
        Assert.Equal(DateTime.UtcNow.Date.AddDays(3650), stored["retainUntil"]!.GetValue<DateTime>().Date);
        var kept = await ReceivedSampleAsync(c);
        await Json(await Stage(c.Admin, kept, new { stageCode = "CENTRIFUGED" }));
        Assert.Equal(DateTime.UtcNow.Date.AddDays(30), (await Json(await Stage(c.Admin, kept, new { stageCode = "STORED", retentionDays = 30 })))["retainUntil"]!.GetValue<DateTime>().Date);
    }

    [Fact]
    public async Task Workflow_templates_are_validated_and_kept_per_tenant()
    {
        var tenantA = await _f.CreateTenantAsync();
        var tenantB = await _f.CreateTenantAsync();
        var adminA = await _f.AsAsync(tenantA);
        var adminB = await _f.AsAsync(tenantB);
        const string url = $"{Base}/workflow-templates/VALID22";

        await Problem(await adminA.PutAsJsonAsync(url, new { name = " ", stages = new[] { new { code = "A", name = "А" } } }), HttpStatusCode.BadRequest);
        await Problem(await adminA.PutAsJsonAsync(url, new { name = "Шаблон", stages = Array.Empty<object>() }), HttpStatusCode.BadRequest);
        Assert.Contains("код і назву", await Problem(await adminA.PutAsJsonAsync(url, new { name = "Шаблон", stages = new[] { new { code = "A", name = "" } } }), HttpStatusCode.BadRequest));
        Assert.Contains("повторюється", await Problem(await adminA.PutAsJsonAsync(url, new { name = "Шаблон", stages = new[] { new { code = "a", name = "А" }, new { code = "A ", name = "А2" } } }), HttpStatusCode.BadRequest));
        Assert.Contains("рух лише вперед", await Problem(await adminA.PutAsJsonAsync(url, new
        {
            name = "Шаблон",
            stages = new object[] { new { code = "first", name = "Перший", allowedNext = new[] { "second" } }, new { code = "second", name = "Другий", allowedNext = new[] { "first" } } }
        }), HttpStatusCode.BadRequest));
        Assert.Contains("відсутній у шаблоні", await Problem(await adminA.PutAsJsonAsync(url, new
        {
            name = "Шаблон",
            stages = new object[] { new { code = "first", name = "Перший", allowedNext = new[] { "missing" } } }
        }), HttpStatusCode.BadRequest));

        var saved = await Json(await adminA.PutAsJsonAsync(url, new
        {
            name = " Шаблон А ",
            stages = new object[] { new { code = " first ", name = " Перший ", allowedNext = new[] { "second", "Second" } }, new { code = "second", name = "Другий" } }
        }));
        var stages = saved["stages"]!.AsArray();
        Assert.Equal(new[] { "FIRST", "SECOND" }, stages.Select(s => S(s!["code"])).ToArray());
        Assert.Equal("Перший", S(stages[0]!["name"]));
        Assert.Equal(new[] { "SECOND" }, stages[0]!["allowedNext"]!.AsArray().Select(S).ToArray());

        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).PutAsJsonAsync(url, StorageTemplate("Технік"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Doctor).PutAsJsonAsync(url, StorageTemplate("Лікар"))).StatusCode);

        Assert.Contains((await Json(await adminA.GetAsync($"{Base}/workflow-templates"))).AsArray(), t => S(t!["code"]) == "VALID22");
        Assert.DoesNotContain((await Json(await adminB.GetAsync($"{Base}/workflow-templates"))).AsArray(), t => S(t!["code"]) == "VALID22");
        await Json(await adminB.PutAsJsonAsync(url, StorageTemplate("Шаблон Б")));
        Assert.Equal(2, (await Json(await adminA.GetAsync($"{Base}/workflow-templates"))).AsArray().Single(t => S(t!["code"]) == "VALID22")!["stages"]!.AsArray().Count);
        Assert.Equal(4, (await Json(await adminB.GetAsync($"{Base}/workflow-templates"))).AsArray().Single(t => S(t!["code"]) == "VALID22")!["stages"]!.AsArray().Count);
    }
}
