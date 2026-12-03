// Демо-стенд з ЄСОЗ через чергу MedLink (емулятор шлюзу, Ehealth:Mode=MedLinkQueue) і пультом показу: справжніх ключів КЕП на стенді немає,
// тому сесія віддає демонстраційний сертифікат поточного співробітника, і патоморфолог може підписати висновок
// (дефект сухого прогону 03.12: на стенді /lab-v2 після «Підписати КЕП» діалог підпису не відкривався — сертифіката не було).
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;

namespace MedLink.LIS.Tests.Api;

public sealed class DemoStandQueueFactory : LisApiFactory
{
    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?>
    {
        ["Ehealth:Mode"] = "MedLinkQueue",
        ["Lab:StandConsole:Enabled"] = "true"
    };
}

public class DemoStandSignApiTests : IClassFixture<DemoStandQueueFactory>
{
    private const string Api = "/api/v1/lab/";
    private const string B = "/api/v1/lab/pathology";
    private readonly DemoStandQueueFactory _f;
    public DemoStandSignApiTests(DemoStandQueueFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Pathologist => _f.As(DemoDataSeeder.Pathologist);
    private HttpClient Histotech => _f.As(DemoDataSeeder.Histotechnician);

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    [Fact]
    public async Task Queue_mode_demo_stand_offers_the_demo_certificate_and_the_pathologist_signs_the_report_with_it()
    {
        var session = await Json(await Pathologist.GetAsync(Api + "ehealth/session"));
        Assert.Equal("MEDLINK_QUEUE", S(session["mode"]));
        Assert.False(session["simulated"]!.GetValue<bool>());
        Assert.True(session["demoStand"]!.GetValue<bool>());
        var cert = session["testCertificate"]!;
        Assert.Equal(10, S(cert["drfo"]).Length);
        Assert.StartsWith("DEMO-", S(cert["certSerial"]));

        // справа до мікроскопії, висновок і підпис демонстраційним сертифікатом
        var patient = S((await Json(await Admin.PostAsJsonAsync(Api + "patients", new { lastName = "Стенд", firstName = "Ірина " + Guid.NewGuid().ToString("N")[..6], birthDate = "1968-03-02", gender = "F" })))["id"]);
        var referral = S((await Json(await Pathologist.PostAsJsonAsync($"{B}/referrals", new
        {
            patientId = patient, kind = PathKinds.Biopsy, clinicalDiagnosis = "C18.7 Злоякісне новоутворення сигмоподібної кишки",
            objects = new[] { new { mark = "1", description = "Стінка кишки", fixative = "10% нейтральний формалін", fixationStartAt = DateTime.UtcNow.AddHours(-12), labeled = true } }
        })))["id"]);
        var incoming = (await Json(await Histotech.GetAsync($"{B}/incoming"))).AsArray().Single(x => S(x!["id"]) == referral)!;
        var c = await Json(await Histotech.PostAsJsonAsync($"{B}/incoming/{referral}/accept", new { scannedBarcodes = incoming["objects"]!.AsArray().Select(o => S(o!["barcode"])).ToList() }));
        var id = S(c["id"]);
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/gross", new
        {
            finish = true, macro = "Фрагмент стінки кишки", pathologistId = DemoDataSeeder.Pathologist, assistantId = DemoDataSeeder.Histotechnician,
            objects = new[] { new { objectId = S(c["objects"]!.AsArray()[0]!["id"]), blocks = new[] { new { pieces = 1 } } } }
        }));
        foreach (var stage in new[] { "PROC", "EMB", "SECT", "STAIN" })
            await Json(await Histotech.PostAsJsonAsync($"{B}/cases/{id}/advance", new { stage }));
        await Json(await Pathologist.PutAsJsonAsync($"{B}/cases/{id}/report", new { micro = "Аденокарцинома G2", conclusionText = "Помірно диференційована аденокарцинома", icd10 = "C18.7", icdoTopo = "C18.7", icdoMorph = "8140/3" }));

        var signed = await Json(await Pathologist.PostAsJsonAsync($"{B}/cases/{id}/report/sign", new { signer = cert }));
        var after = signed["case"] ?? signed;
        Assert.Equal("SIGNED", S(after["stage"]));
    }
}
