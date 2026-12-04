using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Tests.Protocols;
using Microsoft.EntityFrameworkCore;
using static MedLink.LIS.Tests.Api.ConnectorTestLab;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ConnectorAdditionsApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public ConnectorAdditionsApiTests(LisApiFactory f) => _f = f;

    private static string Eu5600(string barcode) =>
        "<VT>MSH|^~\\&|LabXpert|Mindray|||20261110101500||ORU^R01|42|P|2.3.1||||||UNICODE<CR>PID|1||^^^^MR<CR>PV1|1<CR>" +
        $"OBR|1||{barcode}|00001^Automated Count^99MRC|||20261110100000|||||||||||HM|NotValidated<CR>" +
        "OBX|1|IS|08001^Take Mode^99MRC||A||||||F<CR>" +
        "OBX|16|NM|16611^PH^99MRC||6.5||5.0-8.0|N|||F<CR>" +
        "OBX|17|NM|17511^SGP^99MRC||1.013||1.003-1.030|N|||F<CR>" +
        "OBX|20|NM|16699^XX^99MRC||1||||N|||F<CR><FS><CR>";

    private static Task<HttpResponseMessage> Heartbeat(HttpClient connector, string version) =>
        connector.PostAsJsonAsync($"{Base}/connector/heartbeat", new { version, uptimeSec = 10, bufferedCount = 0, analyzers = Array.Empty<object>() });

    [Fact]
    public async Task Pending_orders_received_only_skip_collected_tubes()
    {
        var code = await LabFlow.NewCustomTest(_f);
        var (connectorId, apiKey, _) = await LabFlow.NewConnector(_f);
        var analyzerId = await LabFlow.NewAnalyzer(_f, connectorId, ("X" + code, code, 1, 0));
        var admin = _f.As(DemoDataSeeder.Admin);
        var o = await LabFlow.Json(await admin.PostAsJsonAsync($"{Base}/orders", new
        {
            patientId = await LabFlow.NewPatient(_f), doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.DeptCode),
            profileIds = Array.Empty<string>(), testIds = new[] { code }
        }));
        var barcode = o["samples"]!.AsArray()[0]!["barcode"]!.GetValue<string>();
        await LabFlow.Json(await admin.PostAsJsonAsync($"{Base}/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        var con = LabFlow.ConnectorClient(_f, apiKey);
        async Task<List<string>> Pending(bool receivedOnly) =>
            (await LabFlow.Json(await con.GetAsync($"{Base}/connector/orders/pending?analyzerId={analyzerId}{(receivedOnly ? "&receivedOnly=true" : "")}")))
                .AsArray().Select(x => x!["barcode"]!.GetValue<string>()).ToList();

        Assert.Contains(barcode, await Pending(false));          // завдання приладу — вже після забору
        Assert.DoesNotContain(barcode, await Pending(true));     // пробірку ще не доставлено в лабораторію

        await LabFlow.Json(await admin.PostAsJsonAsync($"{Base}/samples/{barcode}/receive", new { }));
        Assert.Contains(barcode, await Pending(true));
    }

    [Fact]
    public async Task Heartbeat_and_connector_card_warn_about_an_outdated_version_in_their_own_tenant()
    {
        var a = await ConnectorTestLab.CreateAsync(_f, "3.9.0");
        var b = await ConnectorTestLab.CreateAsync(_f);

        var hb = await Json(await Heartbeat(a.Connector, "3.9.0"));
        Assert.True(hb["versionOutdated"]!.GetValue<bool>());
        Assert.Equal("4.0.0", S(hb["minVersion"]));
        Assert.Contains("застаріла", S(hb["warning"]));
        var card = await Json(await a.Admin.GetAsync($"{Base}/connectors/{a.ConnectorId}"));
        Assert.True(card["versionOutdated"]!.GetValue<bool>());
        Assert.Contains("Мінімально підтримувана — 4.0.0", S(card["versionWarning"]));
        Assert.Contains((await Json(await a.Admin.GetAsync($"{Base}/connectors"))).AsArray(), c => S(c!["id"]) == a.ConnectorId && c!["versionOutdated"]!.GetValue<bool>());

        var hbB = await Json(await Heartbeat(b.Connector, "4.0.0"));
        Assert.False(hbB["versionOutdated"]!.GetValue<bool>());
        Assert.Null(hbB["warning"]);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.GetAsync($"{Base}/connectors/{a.ConnectorId}")).StatusCode);
        Assert.DoesNotContain((await Json(await b.Admin.GetAsync($"{Base}/connectors"))).AsArray(), c => S(c!["id"]) == a.ConnectorId);

        var hb2 = await Json(await Heartbeat(a.Connector, "4.1.2"));
        Assert.False(hb2["versionOutdated"]!.GetValue<bool>());
        Assert.Null(hb2["warning"]);
        Assert.False((await Json(await a.Admin.GetAsync($"{Base}/connectors/{a.ConnectorId}")))["versionOutdated"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Heartbeat(_f.CreateClient(), "3.9.0")).StatusCode);
    }

    [Fact]
    public void Single_instance_guard_blocks_second_instance()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ml-guard-" + Guid.NewGuid().ToString("N"));
        var port = 50000 + Random.Shared.Next(1, 9000);
        Assert.True(MedLink.LabConnector.Services.SingleInstanceGuard.TryAcquire(dir, port, out var first, out _));
        try
        {
            Assert.False(MedLink.LabConnector.Services.SingleInstanceGuard.TryAcquire(dir, port, out var second, out var err));
            Assert.Null(second);
            Assert.Contains("уже запущено", err);
        }
        finally { first!.Dispose(); }
        Assert.True(MedLink.LabConnector.Services.SingleInstanceGuard.TryAcquire(dir, port, out var again, out _));
        again!.Dispose();
        try { Directory.Delete(dir, true); } catch { }
    }

    [Fact]
    public async Task Simulate_parses_with_the_core_profile_parser_matches_the_mnemonic_only_as_fallback_and_keeps_the_long_barcode_by_the_tenant_setting()
    {
        var a = await ConnectorTestLab.CreateAsync(_f);
        var b = await ConnectorTestLab.CreateAsync(_f);
        var code = await a.NewTestAsync("PH");
        var code2 = await a.NewTestAsync("SG");
        var analyzerId = await a.NewAnalyzerAsync("MINDRAY240", ("16611", code, 1.0), ("SGP", code2, 1.0));

        var sim = await Json(await a.Admin.PostAsJsonAsync($"{Base}/analyzers/{analyzerId}/simulate", new { rawMessage = Eu5600("12345678") }));
        Assert.Equal("HL7_MINDRAY", S(sim["parserKind"]));
        Assert.Equal("HL7", S(sim["protocol"]));
        Assert.Equal("Results", S(sim["kind"]));
        Assert.Equal("12345678", S(sim["barcode"]));
        var results = sim["parsedResults"]!.AsArray();
        var ph = results.Single(r => S(r!["analyzerCode"]) == "16611")!;
        Assert.Equal(code, S(ph["testCode"]));
        Assert.Equal("PH", S(ph["alternateCode"]));
        Assert.False(ph["byAlternate"]!.GetValue<bool>());
        var sgp = results.Single(r => S(r!["analyzerCode"]) == "17511")!;
        Assert.Equal(code2, S(sgp["testCode"]));
        Assert.Equal("SGP", S(sgp["matchedBy"]));
        Assert.True(sgp["byAlternate"]!.GetValue<bool>());
        var warnings = sim["warnings"]!.AsArray().Select(S).ToList();
        Assert.Contains(warnings, w => w.Contains("'17511'") && w.Contains("мнемонікою 'SGP'"));
        Assert.Contains(warnings, w => w.Contains("'16699'") && w.Contains("не зіставлено"));
        Assert.DoesNotContain(warnings, w => w.Contains("резервним парсером"));
        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.PostAsJsonAsync($"{Base}/analyzers/{analyzerId}/simulate", new { rawMessage = Eu5600("12345678") })).StatusCode);

        var fuji = SampleFiles.Load("12_fuji_results.txt").Replace("10260052     ", "200000012345 ");
        var fujiA = await a.NewAnalyzerAsync("FUJI");
        var fujiB = await b.NewAnalyzerAsync("FUJI");
        Assert.Equal("20000001", S((await Json(await a.Admin.PostAsJsonAsync($"{Base}/analyzers/{fujiA}/simulate", new { rawMessage = fuji })))["barcode"]));
        await Json(await a.Admin.PutAsJsonAsync($"{Base}/settings/lab", new { acceptLongBarcodes = true }));
        var longA = await Json(await a.Admin.PostAsJsonAsync($"{Base}/analyzers/{fujiA}/simulate", new { rawMessage = fuji }));
        Assert.Equal("TEXT_FUJI", S(longA["parserKind"]));
        Assert.Equal("200000012345", S(longA["barcode"]));
        Assert.All(longA["parsedResults"]!.AsArray(), r => Assert.Equal("200000012345", S(r!["barcode"])));
        Assert.Equal("20000001", S((await Json(await b.Admin.PostAsJsonAsync($"{Base}/analyzers/{fujiB}/simulate", new { rawMessage = fuji })))["barcode"]));

        var fallback = await Json(await a.Admin.PostAsJsonAsync($"{Base}/analyzers/{fujiA}/simulate", new { rawMessage = "H|\\^&|||X<CR>P|1<CR>O|1|12345678<CR>R|1|^^^GLU|5.4|mmol/L||N<CR>L|1|N<CR>" }));
        Assert.Equal("FALLBACK", S(fallback["parserKind"]));
        Assert.Contains("резервним парсером", S(fallback["warnings"]![0]));
    }

    [Fact]
    public async Task Results_matched_by_the_mnemonic_are_logged_and_a_duplicate_message_is_stored_once_per_tenant()
    {
        var a = await ConnectorTestLab.CreateAsync(_f);
        var b = await ConnectorTestLab.CreateAsync(_f);
        var code = await a.NewTestAsync("PH");
        var code2 = await a.NewTestAsync("SG");
        var analyzerId = await a.NewAnalyzerAsync("MINDRAY240", ("16611", code, 2.0), ("SGP", code2, 1.0));
        var o = await a.ReceivedOrderAsync(code, code2);
        var messageId = "GW-" + Guid.NewGuid().ToString("N")[..8];
        var payload = new
        {
            analyzerId, receivedAt = DateTime.UtcNow, rawMessageId = messageId,
            results = new[]
            {
                new { barcode = o.Barcode, analyzerCode = "16611", alternateCode = "PH", value = "6.5" },
                new { barcode = o.Barcode, analyzerCode = "17511", alternateCode = "SGP", value = "1.5" },
            }
        };

        var r = await Json(await a.Connector.PostAsJsonAsync($"{Base}/connector/results", payload));
        Assert.Equal(2, r["matched"]!.GetValue<int>());
        Assert.Equal(0, r["duplicates"]!.GetValue<int>());
        Assert.Equal(13.0, (await Json(await a.Admin.GetAsync($"{Base}/results/{o.Test(code)}")))["numericValue"]!.GetValue<double>());
        Assert.Equal(1.5, (await Json(await a.Admin.GetAsync($"{Base}/results/{o.Test(code2)}")))["numericValue"]!.GetValue<double>());
        var sys = (await Json(await a.Admin.GetAsync($"{Base}/analyzers/{analyzerId}/messages?direction=SYS")))["items"]!.AsArray();
        var entry = Assert.Single(sys)!;
        Assert.Contains("17511 → SGP", S(entry["rawText"]));
        Assert.Contains(messageId, S(entry["rawText"]));
        Assert.DoesNotContain("16611", S(entry["rawText"]));
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Courier).GetAsync($"{Base}/analyzers/{analyzerId}/messages?direction=SYS")).StatusCode);

        var again = await Json(await a.Connector.PostAsJsonAsync($"{Base}/connector/results", payload));
        Assert.Equal(0, again["matched"]!.GetValue<int>());
        Assert.Equal(2, again["duplicates"]!.GetValue<int>());
        Assert.Empty(again["unmatched"]!.AsArray());
        Assert.Equal(1, (await Json(await a.Admin.GetAsync($"{Base}/results/{o.Test(code)}/history"))).AsArray().Count);
        Assert.Equal(1, (await Json(await a.Admin.GetAsync($"{Base}/results/{o.Test(code2)}/history"))).AsArray().Count);
        Assert.Equal(2, await _f.Db(db => db.Results.AsNoTracking().CountAsync(x => x.RawMessageId == messageId), a.TenantId));

        var unmatchedPayload = new { analyzerId, receivedAt = DateTime.UtcNow, rawMessageId = "GW-U-" + Guid.NewGuid().ToString("N")[..8], results = new[] { new { barcode = o.Barcode, analyzerCode = "16699", alternateCode = "XX", value = "1" } } };
        var u1 = await Json(await a.Connector.PostAsJsonAsync($"{Base}/connector/results", unmatchedPayload));
        Assert.Contains("запасний код 'XX'", S(u1["unmatched"]![0]!["reason"]));
        var u2 = await Json(await a.Connector.PostAsJsonAsync($"{Base}/connector/results", unmatchedPayload));
        Assert.Equal(1, u2["duplicates"]!.GetValue<int>());
        Assert.Empty(u2["unmatched"]!.AsArray());
        Assert.Single((await Json(await a.Admin.GetAsync($"{Base}/results/unmatched"))).AsArray(), u => S(u!["barcode"]) == o.Barcode && S(u!["analyzerCode"]) == "16699");

        Assert.Equal(HttpStatusCode.BadRequest, (await b.Connector.PostAsJsonAsync($"{Base}/connector/results", payload)).StatusCode);
        Assert.DoesNotContain((await Json(await b.Admin.GetAsync($"{Base}/results/unmatched"))).AsArray(), u => S(u!["barcode"]) == o.Barcode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.GetAsync($"{Base}/analyzers/{analyzerId}/messages?direction=SYS")).StatusCode);
        var codeB = await b.NewTestAsync("PH");
        var analyzerB = await b.NewAnalyzerAsync("MINDRAY240", ("16611", codeB, 1.0));
        var oB = await b.ReceivedOrderAsync(codeB);
        var rB = await Json(await b.Connector.PostAsJsonAsync($"{Base}/connector/results", new { analyzerId = analyzerB, receivedAt = DateTime.UtcNow, rawMessageId = messageId, results = new[] { new { barcode = oB.Barcode, analyzerCode = "16611", alternateCode = "PH", value = "6.5" } } }));
        Assert.Equal(1, rB["matched"]!.GetValue<int>());
        Assert.Equal(0, rB["duplicates"]!.GetValue<int>());
        Assert.Equal(6.5, (await Json(await b.Admin.GetAsync($"{Base}/results/{oB.Test(codeB)}")))["numericValue"]!.GetValue<double>());
        Assert.Equal(1, await _f.Db(db => db.Results.AsNoTracking().CountAsync(x => x.RawMessageId == messageId), b.TenantId));
        Assert.Equal(1, await _f.Db(db => db.UnmatchedResults.AsNoTracking().CountAsync(x => x.Barcode == o.Barcode), a.TenantId));
        Assert.Equal(0, await _f.Db(db => db.UnmatchedResults.AsNoTracking().CountAsync(x => x.Barcode == o.Barcode), b.TenantId));
    }
}
