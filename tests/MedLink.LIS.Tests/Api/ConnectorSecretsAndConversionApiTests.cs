using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;
using static MedLink.LIS.Tests.Api.ConnectorTestLab;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ConnectorSecretsAndConversionApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public ConnectorSecretsAndConversionApiTests(LisApiFactory f) => _f = f;

    [Fact]
    public async Task Install_key_and_setup_command_are_shown_only_when_created_or_enabled_never_in_lists_or_another_tenant()
    {
        var a = await ConnectorTestLab.CreateAsync(_f);
        var b = await ConnectorTestLab.CreateAsync(_f);
        var created = await Json(await a.Admin.PostAsJsonAsync($"{Base}/connectors", new { name = "Секрет-" + Guid.NewGuid().ToString("N")[..5] }));
        var id = S(created["id"]);
        Assert.StartsWith("MLK-", S(created["installKey"]));
        Assert.Contains("--server http://localhost:5055 ", S(created["setupCommand"]));
        Assert.Equal(S(created["installKey"]), S(created["connector"]!["installKey"]));
        Assert.Contains(S(created["installKey"]), S(created["connector"]!["setupCommand"]));

        var list = (await Json(await a.Admin.GetAsync($"{Base}/connectors"))).AsArray();
        Assert.Contains(list, c => S(c!["id"]) == id);
        foreach (var c in list)
        {
            Assert.Null(c!["installKey"]);
            Assert.Null(c["setupCommand"]);
        }
        var card = await Json(await a.Admin.GetAsync($"{Base}/connectors/{id}"));
        Assert.Null(card["installKey"]);
        Assert.Null(card["setupCommand"]);
        var raw = await a.Admin.GetStringAsync($"{Base}/connectors");
        Assert.DoesNotContain("MLK-", raw);
        Assert.DoesNotContain("--install-key", raw);
        var updated = await Json(await a.Admin.PutAsJsonAsync($"{Base}/connectors/{id}", new { name = "Секрет змінено", pollIntervalSec = 20, heartbeatIntervalSec = 20 }));
        Assert.Null(updated["installKey"]);
        var disabled = await Json(await a.Admin.PostAsync($"{Base}/connectors/{id}/disable", null));
        Assert.Null(disabled["installKey"]);
        Assert.Null(disabled["setupCommand"]);

        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.PostAsync($"{Base}/connectors/{id}/enable", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.GetAsync($"{Base}/connectors/{id}")).StatusCode);
        Assert.DoesNotContain("MLK-", await b.Admin.GetStringAsync($"{Base}/connectors"));

        var enabled = await Json(await a.Admin.PostAsync($"{Base}/connectors/{id}/enable", null));
        Assert.StartsWith("MLK-", S(enabled["installKey"]));
        Assert.NotEqual(S(created["installKey"]), S(enabled["installKey"]));
        Assert.Contains(S(enabled["installKey"]), S(enabled["setupCommand"]));
        Assert.Null((await Json(await a.Admin.GetAsync($"{Base}/connectors/{id}")))["installKey"]);

        var demo = await Json(await _f.As(DemoDataSeeder.Admin).PostAsJsonAsync($"{Base}/connectors", new { name = "Секрет-демо-" + Guid.NewGuid().ToString("N")[..5] }));
        var demoId = S(demo["id"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Base}/connectors", new { name = "Без права" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Base}/connectors", new { name = "Без права" })).StatusCode);
        await Json(await _f.As(DemoDataSeeder.Admin).PostAsync($"{Base}/connectors/{demoId}/disable", null));
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).PostAsync($"{Base}/connectors/{demoId}/enable", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Doctor).PostAsync($"{Base}/connectors/{demoId}/enable", null)).StatusCode);
        var demoEnabled = await Json(await _f.As(DemoDataSeeder.Admin).PostAsync($"{Base}/connectors/{demoId}/enable", null));
        Assert.StartsWith("MLK-", S(demoEnabled["installKey"]));
        foreach (var c in (await Json(await _f.As(DemoDataSeeder.Technician).GetAsync($"{Base}/connectors"))).AsArray())
            Assert.Null(c!["installKey"]);
        await _f.As(DemoDataSeeder.Admin).DeleteAsync($"{Base}/connectors/{demoId}");
    }

    [Fact]
    public async Task Concurrent_registration_with_the_same_install_key_succeeds_only_once_in_its_own_tenant()
    {
        var a = await ConnectorTestLab.CreateAsync(_f);
        var b = await ConnectorTestLab.CreateAsync(_f);
        var analyzerB = await b.NewAnalyzerAsync("MINDRAY240", ("BB1", await b.NewTestAsync("GL"), 1.0));
        var created = await Json(await a.Admin.PostAsJsonAsync($"{Base}/connectors", new { name = "Гонка-" + Guid.NewGuid().ToString("N")[..5] }));
        var key = S(created["installKey"]);
        var rs = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => _f.CreateClient().PostAsJsonAsync($"{Base}/connector/register", new { installKey = key, hostName = "PC" })));
        Assert.Equal(1, rs.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(2, rs.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var okRes = rs.First(r => r.StatusCode == HttpStatusCode.OK);
        var apiKey = JsonNode.Parse(await okRes.Content.ReadAsStringAsync())!["apiKey"]!.GetValue<string>();
        var client = _f.CreateClient();
        client.DefaultRequestHeaders.Add("X-MedLink-ApiKey", apiKey);
        var config = await Json(await client.GetAsync($"{Base}/connector/config"));
        Assert.Equal(S(created["id"]), S(config["connectorId"]));
        Assert.DoesNotContain(config["analyzers"]!.AsArray(), x => S(x!["analyzerId"]) == analyzerB);
        Assert.Equal(HttpStatusCode.Conflict, (await _f.CreateClient().PostAsJsonAsync($"{Base}/connector/register", new { installKey = key, hostName = "PC" })).StatusCode);
        Assert.Equal(1, await _f.Db(db => db.AuditLog.AsNoTracking().CountAsync(l => l.EntityId == S(created["id"]) && l.Action == "REGISTER"), a.TenantId));
        Assert.Equal(0, await _f.Db(db => db.Connectors.AsNoTracking().CountAsync(c => c.Id == S(created["id"])), b.TenantId));
    }

    [Fact]
    public async Task Values_converted_by_the_connector_are_not_multiplied_again_and_each_batch_is_recorded_in_the_journal()
    {
        var a = await ConnectorTestLab.CreateAsync(_f);
        var b = await ConnectorTestLab.CreateAsync(_f);
        var code = await a.NewTestAsync("GL");
        var analyzerId = await a.NewAnalyzerAsync("MINDRAY240", ("AA1", code, 2.0));
        var fresh = await Json(await a.Admin.GetAsync($"{Base}/analyzers/{analyzerId}"));
        Assert.Null(fresh["lastMessageAt"]);
        Assert.Equal(0, (await Json(await a.Admin.GetAsync($"{Base}/analyzers/{analyzerId}/messages")))["total"]!.GetValue<int>());

        var converted = await a.ReceivedOrderAsync(code);
        var messageId = "VC-" + Guid.NewGuid().ToString("N")[..8];
        var r1 = await Json(await a.Connector.PostAsJsonAsync($"{Base}/connector/results", new
        {
            analyzerId, receivedAt = DateTime.UtcNow, rawMessageId = messageId, valuesConverted = true,
            results = new[] { new { barcode = converted.Barcode, analyzerCode = "AA1", value = "13" } }
        }));
        Assert.Equal(1, r1["matched"]!.GetValue<int>());
        Assert.Equal(13.0, (await Json(await a.Admin.GetAsync($"{Base}/results/{converted.Test(code)}")))["numericValue"]!.GetValue<double>());

        var inbound = (await Json(await a.Admin.GetAsync($"{Base}/analyzers/{analyzerId}/messages?direction=IN")))["items"]!.AsArray();
        var entry = Assert.Single(inbound)!;
        Assert.Equal($"Прийнято результатів: 1 (повідомлення {messageId})", S(entry["rawText"]));
        Assert.Equal(1, entry["resultsCount"]!.GetValue<int>());
        var journalAt = await _f.Db(db => db.AnalyzerMessages.AsNoTracking().Where(m => m.AnalyzerId == analyzerId).Select(m => m.ReceivedAt).SingleAsync(), a.TenantId);
        Assert.Equal(journalAt, (await Json(await a.Admin.GetAsync($"{Base}/analyzers/{analyzerId}")))["lastMessageAt"]!.GetValue<DateTime>());
        var row = (await Json(await a.Admin.GetAsync($"{Base}/analyzers"))).AsArray().First(x => S(x!["id"]) == analyzerId)!;
        Assert.Equal(journalAt, row["lastMessageAt"]!.GetValue<DateTime>());

        var raw = await a.ReceivedOrderAsync(code);
        var r2 = await Json(await a.Connector.PostAsJsonAsync($"{Base}/connector/results", new
        {
            analyzerId, receivedAt = DateTime.UtcNow, rawMessageId = "VC-" + Guid.NewGuid().ToString("N")[..8],
            results = new[] { new { barcode = raw.Barcode, analyzerCode = "AA1", value = "6.5" } }
        }));
        Assert.Equal(1, r2["matched"]!.GetValue<int>());
        Assert.Equal(13.0, (await Json(await a.Admin.GetAsync($"{Base}/results/{raw.Test(code)}")))["numericValue"]!.GetValue<double>());
        Assert.Single((await Json(await a.Admin.GetAsync($"{Base}/analyzers/{analyzerId}/messages?direction=IN")))["items"]!.AsArray());

        await _f.Db(async db =>
        {
            var earlier = await db.AnalyzerMessages.Where(m => m.AnalyzerId == analyzerId).SingleAsync();
            earlier.ReceivedAt = earlier.ReceivedAt.AddMinutes(-10);
            await db.SaveChangesAsync();
            return 0;
        }, a.TenantId);
        var third = await a.ReceivedOrderAsync(code);
        await Json(await a.Connector.PostAsJsonAsync($"{Base}/connector/results", new
        {
            analyzerId, receivedAt = DateTime.UtcNow, valuesConverted = true,
            results = new[] { new { barcode = third.Barcode, analyzerCode = "AA1", value = "7" } }
        }));
        Assert.Equal(7.0, (await Json(await a.Admin.GetAsync($"{Base}/results/{third.Test(code)}")))["numericValue"]!.GetValue<double>());
        var inbound2 = (await Json(await a.Admin.GetAsync($"{Base}/analyzers/{analyzerId}/messages?direction=IN")))["items"]!.AsArray();
        Assert.Equal(2, inbound2.Count);
        Assert.Contains(inbound2, m => S(m!["rawText"]) == "Прийнято результатів: 1");

        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Courier).GetAsync($"{Base}/analyzers/{analyzerId}/messages?direction=IN")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.GetAsync($"{Base}/analyzers/{analyzerId}/messages?direction=IN")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.GetAsync($"{Base}/analyzers/{analyzerId}")).StatusCode);
        Assert.DoesNotContain((await Json(await b.Admin.GetAsync($"{Base}/analyzers"))).AsArray(), x => S(x!["id"]) == analyzerId);

        var codeB = await b.NewTestAsync("GL");
        var analyzerB = await b.NewAnalyzerAsync("MINDRAY240", ("AA1", codeB, 2.0));
        var oB = await b.ReceivedOrderAsync(codeB);
        await Json(await b.Connector.PostAsJsonAsync($"{Base}/connector/results", new
        {
            analyzerId = analyzerB, receivedAt = DateTime.UtcNow, rawMessageId = messageId,
            results = new[] { new { barcode = oB.Barcode, analyzerCode = "AA1", value = "6.5" } }
        }));
        Assert.Equal(13.0, (await Json(await b.Admin.GetAsync($"{Base}/results/{oB.Test(codeB)}")))["numericValue"]!.GetValue<double>());
        Assert.Single((await Json(await b.Admin.GetAsync($"{Base}/analyzers/{analyzerB}/messages?direction=IN")))["items"]!.AsArray());
        Assert.Equal(2, await _f.Db(db => db.AnalyzerMessages.AsNoTracking().CountAsync(m => m.Direction == "IN"), a.TenantId));
        Assert.Equal(1, await _f.Db(db => db.AnalyzerMessages.AsNoTracking().CountAsync(m => m.Direction == "IN"), b.TenantId));
    }

    [Fact]
    public async Task Analyzer_last_message_comes_from_the_exchange_journal()
    {
        var a = await ConnectorTestLab.CreateAsync(_f);
        var b = await ConnectorTestLab.CreateAsync(_f);
        var analyzerId = await a.NewAnalyzerAsync("MINDRAY240");
        var fresh = await Json(await a.Admin.GetAsync($"{Base}/analyzers/{analyzerId}"));
        Assert.Null(fresh["lastMessageAt"]);

        var seen = new DateTime(2026, 11, 8, 9, 0, 0, DateTimeKind.Utc);
        await Json(await a.Connector.PostAsJsonAsync($"{Base}/connector/heartbeat", new
        {
            version = "4.0.0", uptimeSec = 5, bufferedCount = 0,
            analyzers = new[] { new { analyzerId, isConnected = true, lastMessageAt = seen } }
        }));
        Assert.Null((await Json(await a.Admin.GetAsync($"{Base}/analyzers/{analyzerId}")))["lastMessageAt"]);

        var at = new DateTime(2026, 11, 8, 10, 30, 0, DateTimeKind.Utc);
        await _f.Db(async db =>
        {
            db.AnalyzerMessages.Add(new LabAnalyzerMessage { AnalyzerId = analyzerId, Direction = "IN", Protocol = "ASTM", RawText = "H|\\^&", ParsedOk = true, ReceivedAt = at });
            await db.SaveChangesAsync();
            return 0;
        }, a.TenantId);
        var list = (await Json(await a.Admin.GetAsync($"{Base}/analyzers"))).AsArray();
        var row = list.First(x => S(x!["id"]) == analyzerId)!;
        Assert.Equal(at, row["lastMessageAt"]!.GetValue<DateTime>());
        Assert.Equal(at, (await Json(await a.Admin.GetAsync($"{Base}/analyzers/{analyzerId}")))["lastMessageAt"]!.GetValue<DateTime>());
        foreach (var x in list)
        {
            if (S(x!["id"]) == analyzerId) continue;
            var total = (await Json(await a.Admin.GetAsync($"{Base}/analyzers/{S(x["id"])}/messages")))["total"]!.GetValue<int>();
            if (total == 0) Assert.Null(x["lastMessageAt"]);
        }

        var analyzerB = await b.NewAnalyzerAsync("MINDRAY240");
        Assert.Null((await Json(await b.Admin.GetAsync($"{Base}/analyzers/{analyzerB}")))["lastMessageAt"]);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.GetAsync($"{Base}/analyzers/{analyzerId}")).StatusCode);
    }

    [Fact]
    public async Task Duplicate_rows_of_the_parameter_map_are_saved_once()
    {
        var a = await ConnectorTestLab.CreateAsync(_f);
        var b = await ConnectorTestLab.CreateAsync(_f);
        var code = await a.NewTestAsync("GL");
        var code2 = await a.NewTestAsync("CH");
        var typeId = await _f.Db(db => db.AnalyzerTypes.AsNoTracking().Where(t => t.Code == "MINDRAY240").Select(t => t.Id).SingleAsync());
        var body = new
        {
            code = "DM" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), name = "Дублі мапи", analyzerTypeId = typeId, connectorId = a.ConnectorId,
            connectionMode = "TCP", tcpHost = "127.0.0.1", tcpPort = 5100,
            parameterMap = new[]
            {
                new { analyzerCode = "aa1", testCode = code, factor = 2.0, offset = 0.0 },
                new { analyzerCode = " AA1 ", testCode = code, factor = 3.0, offset = 0.0 },
                new { analyzerCode = "AA1", testCode = code2, factor = 1.0, offset = 0.0 },
                new { analyzerCode = "BB2", testCode = code2, factor = 1.0, offset = 0.0 },
            }
        };
        var created = await Json(await a.Admin.PostAsJsonAsync($"{Base}/analyzers", body));
        var map = created["parameterMap"]!.AsArray();
        Assert.Equal(3, map.Count);
        var first = Assert.Single(map, m => S(m!["testCode"]) == code)!;
        Assert.Equal("aa1", S(first["analyzerCode"]));
        Assert.Equal(2.0, first["factor"]!.GetValue<double>());
        var id = S(created["id"]);

        var updated = await Json(await a.Admin.PutAsJsonAsync($"{Base}/analyzers/{id}", body));
        Assert.Equal(3, updated["parameterMap"]!.AsArray().Count);
        Assert.Equal(3, await _f.Db(db => db.AnalyzerParameters.AsNoTracking().CountAsync(m => m.AnalyzerId == id), a.TenantId));
        Assert.Equal(0, await _f.Db(db => db.AnalyzerParameters.AsNoTracking().CountAsync(m => m.AnalyzerId == id), b.TenantId));
        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.PutAsJsonAsync($"{Base}/analyzers/{id}", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Base}/analyzers", body)).StatusCode);
    }
}
