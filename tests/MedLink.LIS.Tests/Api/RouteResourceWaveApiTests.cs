// Пакет 3.8 «Маршрути й ресурси»: ресурсна модель послуги (FR-RES), технологічні карти й контроль маршрутів (FR-ROU), аналіз зайнятості
// обладнання, персоналу й пунктів забору (FR-UTL). Тести хвилі, адаптовані до фабрики feedback. Демо-набір вмикається окремо (Lab:DemoExtended).
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

/// <summary>Фабрика з розширеним демо-набором маршрутів, ресурсів і зайнятості (вимкнений у типовій).</summary>
public sealed class RouteResourceWaveDemoFactory : LisApiFactory
{
    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?> { ["Lab:DemoExtended"] = "true" };
}

[Collection("api")]
public class RouteResourceWaveApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public RouteResourceWaveApiTests(LisApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static string U() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private Task<T> Db<T>(Func<LisDbContext, Task<T>> f) => _f.InTenantAsync(f);

    [Fact]
    public async Task Rates_and_resources_are_validated_and_writes_need_the_right()
    {
        var test = await NewCustomTest(_f);
        var pos = "POS" + U();
        await Problem(await Tech.PutAsJsonAsync($"{Base}/service-resources/rates", new { kind = "POSITION", code = pos, name = "Лаборант", hourlyRate = 120 }), HttpStatusCode.Forbidden);
        await Problem(await Admin.PutAsJsonAsync($"{Base}/service-resources/rates", new { kind = "WRONG", code = pos, name = "Лаборант", hourlyRate = 120 }), HttpStatusCode.BadRequest);
        await Problem(await Admin.PutAsJsonAsync($"{Base}/service-resources/rates", new { kind = "POSITION", code = pos, name = "Лаборант", hourlyRate = -1 }), HttpStatusCode.BadRequest);
        var rate = await Json(await Admin.PutAsJsonAsync($"{Base}/service-resources/rates", new { kind = "POSITION", code = pos, name = "Лаборант", hourlyRate = 120 }));
        // повторне збереження за тим самим ключем оновлює ставку
        var again = await Json(await Admin.PutAsJsonAsync($"{Base}/service-resources/rates", new { kind = "POSITION", code = pos, name = "Лаборант", hourlyRate = 150 }));
        Assert.Equal(S(rate["id"]), S(again["id"]));
        Assert.Equal(150m, again["hourlyRate"]!.GetValue<decimal>());

        await Problem(await Tech.PutAsJsonAsync($"{Base}/service-resources/{test}", new[] { new { kind = "PERSONNEL", stage = "ANALYSIS", resourceCode = pos, minutes = 5 } }), HttpStatusCode.Forbidden);
        await Problem(await Admin.PutAsJsonAsync($"{Base}/service-resources/{test}", new[] { new { kind = "PERSONNEL", stage = "NOPE", resourceCode = pos, minutes = 5 } }), HttpStatusCode.BadRequest);
        await Problem(await Admin.PutAsJsonAsync($"{Base}/service-resources/{test}", new[] { new { kind = "PERSONNEL", stage = "ANALYSIS", resourceCode = pos, minutes = -5 } }), HttpStatusCode.BadRequest);
        await Problem(await Admin.PutAsJsonAsync($"{Base}/service-resources/{test}", new[] { new { kind = "EQUIPMENT", stage = "ANALYSIS", resourceCode = "X", minutes = 5, positionsPerSeries = 0 } }), HttpStatusCode.BadRequest);
        await Problem(await Admin.PutAsJsonAsync($"{Base}/service-resources/NO-SUCH-TEST", new[] { new { kind = "PERSONNEL", stage = "ANALYSIS", resourceCode = pos, minutes = 5 } }), HttpStatusCode.NotFound);
        await Problem(await Admin.PutAsJsonAsync($"{Base}/service-resources/{test}", new[] { new { kind = "PERSONNEL", stage = "ANALYSIS", resourceCode = pos, minutes = 5, competencyKind = "TEST" } }), HttpStatusCode.BadRequest);

        // ставку видалити можна, ресурс без ставки лишається з попередженням «немає ставки»
        await Json(await Admin.PutAsJsonAsync($"{Base}/service-resources/{test}", new[] { new { kind = "PERSONNEL", stage = "ANALYSIS", resourceCode = pos, minutes = 30 } }));
        Assert.Equal(75m, (await Json(await Admin.GetAsync($"{Base}/service-resources/{test}")))["personnelPerTest"]!.GetValue<decimal>()); // 30 хв × 150 / 60
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Base}/service-resources/rates/{S(rate["id"])}")).StatusCode);
        var card = await Json(await Admin.GetAsync($"{Base}/service-resources/{test}"));
        Assert.Equal(0m, card["personnelPerTest"]!.GetValue<decimal>());
        Assert.Contains($"POSITION:{pos}", card["missingRates"]!.ToJsonString());
    }

    [Fact]
    public async Task Cost_report_adds_personnel_and_equipment_to_material_cost()
    {
        var test = await NewCustomTest(_f);
        var pos = "POS" + U(); var eq = "EQ" + U(); var room = "RM" + U();
        await Json(await Admin.PutAsJsonAsync($"{Base}/service-resources/rates", new { kind = "POSITION", code = pos, name = "Лаборант", hourlyRate = 120 }));
        await Json(await Admin.PutAsJsonAsync($"{Base}/service-resources/rates", new { kind = "EQUIPMENT", code = eq, name = "Прилад", hourlyRate = 600 }));
        await Json(await Admin.PutAsJsonAsync($"{Base}/service-resources/rates", new { kind = "ROOM", code = room, name = "Ламінар", hourlyRate = 60 }));
        var item = await Json(await Admin.PostAsJsonAsync($"{Base}/stock/items", new { code = "RS" + U(), name = "Реагент ресурсів", category = "REAGENT", unit = "мл", packSize = 100, packPrice = 200m }));
        await Json(await Admin.PutAsJsonAsync($"{Base}/stock/cost-norms/{test}", new[] { new { itemId = S(item["id"]), qtyPerTest = 2m } })); // 2 × 2 = 4 грн матеріалів
        var card = await Json(await Admin.PutAsJsonAsync($"{Base}/service-resources/{test}", new object[]
        {
            new { kind = "PERSONNEL", stage = "ANALYSIS", resourceCode = pos, minutes = 30 },                       // 30/60 × 120 = 60
            new { kind = "EQUIPMENT", stage = "ANALYSIS", resourceCode = eq, minutes = 30, positionsPerSeries = 10 }, // 30/60 × 600 / 10 = 30
            new { kind = "ROOM", stage = "COLLECTION", resourceCode = room, minutes = 10, conditions = "Ламінарний бокс" } // 10/60 × 60 = 10
        }));
        Assert.Equal(60m, card["personnelPerTest"]!.GetValue<decimal>());
        Assert.Equal(30m, card["equipmentPerTest"]!.GetValue<decimal>());
        Assert.Equal(10m, card["roomPerTest"]!.GetValue<decimal>());
        Assert.Equal(4m, card["materialsPerTest"]!.GetValue<decimal>());
        Assert.Equal(104m, card["totalPerTest"]!.GetValue<decimal>());
        Assert.Empty(card["missingRates"]!.AsArray());

        var rep = await Json(await Admin.GetAsync($"{Base}/stock/cost-report?from={DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}&to={DateTime.UtcNow.AddDays(1):yyyy-MM-dd}&testCode={test}"));
        var row = rep["rows"]!.AsArray().Single()!;
        Assert.Equal(60m, row["personnelPerTest"]!.GetValue<decimal>());
        Assert.Equal(30m, row["equipmentPerTest"]!.GetValue<decimal>());
        Assert.Equal(4m, row["materialsPerTest"]!.GetValue<decimal>());
        Assert.Equal(104m, row["costPerTest"]!.GetValue<decimal>());

        // показник лише з ресурсами (без норм матеріалів) теж у звіті; список показує вартість ресурсів
        var only = await NewCustomTest(_f);
        await Json(await Admin.PutAsJsonAsync($"{Base}/service-resources/{only}", new[] { new { kind = "PERSONNEL", stage = "VERIFICATION", resourceCode = pos, minutes = 15 } }));
        var rep2 = await Json(await Admin.GetAsync($"{Base}/stock/cost-report?from={DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}&to={DateTime.UtcNow.AddDays(1):yyyy-MM-dd}&testCode={only}"));
        Assert.Equal(30m, rep2["rows"]!.AsArray().Single()!["costPerTest"]!.GetValue<decimal>());
        var list = await Json(await Admin.GetAsync($"{Base}/service-resources?onlyConfigured=true&search={only}"));
        Assert.Equal(30m, list.AsArray().Single(x => S(x!["testCode"]) == only)!["resourceCost"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task Competency_check_reports_missing_expired_and_valid_permits()
    {
        var test = await NewCustomTest(_f);
        var pos = "POS" + U();
        await Json(await Admin.PutAsJsonAsync($"{Base}/service-resources/{test}", new[] { new { kind = "PERSONNEL", stage = "VERIFICATION", resourceCode = pos, minutes = 5, competencyKind = "TEST", competencyCode = test } }));
        var employee = DemoDataSeeder.Technician;
        var none = await Json(await Admin.GetAsync($"{Base}/service-resources/{test}/competency-check?employeeId={employee}"));
        Assert.False(none["allowed"]!.GetValue<bool>());
        Assert.Equal("NO_COMPETENCY", S(none["checks"]![0]!["reason"]));

        var id = await Db(async db =>
        {
            var c = new LabStaffCompetency { EmployeeId = employee, Kind = "TEST", TargetCode = test, ValidUntil = DateTime.UtcNow.AddDays(-1) };
            db.Competencies.Add(c); await db.SaveChangesAsync(); return c.Id;
        });
        var expired = await Json(await Admin.GetAsync($"{Base}/service-resources/{test}/competency-check?employeeId={employee}"));
        Assert.False(expired["allowed"]!.GetValue<bool>());
        Assert.Equal("EXPIRED", S(expired["checks"]![0]!["reason"]));

        await Db(async db => { var c = await db.Competencies.FirstAsync(x => x.Id == id); c.ValidUntil = DateTime.UtcNow.AddDays(30); return await db.SaveChangesAsync(); });
        var ok = await Json(await Admin.GetAsync($"{Base}/service-resources/{test}/competency-check?employeeId={employee}"));
        Assert.True(ok["allowed"]!.GetValue<bool>());
        // без співробітника — хто має чинний допуск
        var who = await Json(await Admin.GetAsync($"{Base}/service-resources/{test}/competency-check"));
        Assert.Equal(1, who["checks"]![0]!["eligibleCount"]!.GetValue<int>());
        await Problem(await Admin.GetAsync($"{Base}/service-resources/NO-SUCH/competency-check"), HttpStatusCode.NotFound);
    }
}

[Collection("api")]
public class RouteResourceWaveMapTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public RouteResourceWaveMapTests(LisApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static string U() => Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();

    private Task<T> Db<T>(Func<LisDbContext, Task<T>> f) => _f.InTenantAsync(f);

    private sealed record Setup(string SectionCode, string TestCode, string RouteId, string AnalyzerA, string AnalyzerB);

    /// <summary>Власний підрозділ із шаблоном стадій (лише приймання обов'язкове), показник у ньому й маршрут для цього підрозділу.</summary>
    private async Task<Setup> NewSetup(int escalationMinutes = 30)
    {
        var tpl = "RT" + U();
        Func<string, bool, object> stage = (c, req) => new { code = c, name = c, isRequired = req };
        await Json(await Admin.PutAsJsonAsync($"{Base}/workflow-templates/{tpl}", new { name = "Шаблон маршруту " + tpl, stages = new[] { stage("RECEIVED", true), stage("CENTRIFUGED", false), stage("ON_ANALYZER", false), stage("RESULTED", false) } }));
        var sec = await Json(await Admin.PostAsJsonAsync($"{Base}/sections", new { code = "RS" + U(), name = "Підрозділ маршруту " + U(), sectionType = "CLINICAL_BIOCHEM", journalMask = "R{yy}-{seq4}", journalResetPeriod = "YEAR", autoReleaseVerified = false, workflowTemplateCode = tpl }));
        var test = await NewCustomTest(_f);
        await Db(async db => { var t = await db.Tests.FirstAsync(x => x.Code == test); t.LabSectionId = S(sec["id"]); return await db.SaveChangesAsync(); });
        var analyzers = await Db(db => db.Analyzers.AsNoTracking().Where(a => a.IsActive && a.ServiceStatus == AnalyzerServiceStatuses.Active && a.OfflineSince == null).OrderBy(a => a.Code).Select(a => a.Id).Take(2).ToListAsync());
        var route = await Json(await Admin.PostAsJsonAsync($"{Base}/route-maps", new
        {
            code = "RT-" + U(), name = "Маршрут тесту", sectionCode = S(sec["code"]), isDefault = true, escalationMinutes,
            steps = new object[]
            {
                new { stageCode = "REGISTERED", name = "Реєстрація", normMinutes = 0 },
                new { stageCode = "COLLECTED", name = "Забір", normMinutes = 0 },
                new { stageCode = "RECEIVED", name = "Приймання", normMinutes = 5, normWaitMinutes = 0, toleranceMinutes = 0, checklist = new[] { new { text = "Перевірено об'єм", required = true } } },
                new { stageCode = "CENTRIFUGED", name = "Центрифугування", isRequired = true, normMinutes = 5 },
                new { stageCode = "ON_ANALYZER", name = "Аналіз на приладі", normMinutes = 5, normWaitMinutes = 5, analyzerId = analyzers[0],
                    reactions = new object[] { new { trigger = "HEMOLYSIS", action = "RECOLLECT", note = "Повторний забір" }, new { trigger = "ANALYZER_DOWN", action = "ALT_ANALYZER", altAnalyzerId = analyzers[1] } } },
                new { stageCode = "RESULTED", name = "Результат", normMinutes = 0 }
            }
        }));
        return new Setup(S(sec["code"]), test, S(route["id"]), analyzers[0], analyzers[1]);
    }

    private async Task Backdate(string barcode, int receivedMinutesAgo)
    {
        await Db(async db =>
        {
            var s = await db.Samples.FirstAsync(x => x.Barcode == barcode);
            var o = await db.Orders.FirstAsync(x => x.Id == s.OrderId);
            o.OrderDatetime = DateTime.UtcNow.AddMinutes(-receivedMinutesAgo - 60);
            s.CollectedAt = DateTime.UtcNow.AddMinutes(-receivedMinutesAgo - 30);
            s.ReceivedAt = DateTime.UtcNow.AddMinutes(-receivedMinutesAgo);
            return await db.SaveChangesAsync();
        });
    }

    [Fact]
    public async Task Route_directory_validates_resolves_default_and_needs_the_right()
    {
        var s = await NewSetup();
        var body = new { code = "RT-" + U(), name = "Дубль", steps = new[] { new { stageCode = "RECEIVED", name = "Приймання" } } };
        await Problem(await Tech.PostAsJsonAsync($"{Base}/route-maps", body), HttpStatusCode.Forbidden);
        await Problem(await Admin.PostAsJsonAsync($"{Base}/route-maps", new { code = "X", name = "Без етапів", steps = Array.Empty<object>() }), HttpStatusCode.BadRequest);
        await Problem(await Admin.PostAsJsonAsync($"{Base}/route-maps", new { code = "X" + U(), name = "Повтор", steps = new[] { new { stageCode = "A", name = "a" }, new { stageCode = "a", name = "b" } } }), HttpStatusCode.BadRequest);
        await Problem(await Admin.PostAsJsonAsync($"{Base}/route-maps", new { code = "X" + U(), name = "Реакція", steps = new[] { new { stageCode = "A", name = "a", reactions = new[] { new { trigger = "BAD", action = "RECOLLECT" } } } } }), HttpStatusCode.BadRequest);
        await Problem(await Admin.PostAsJsonAsync($"{Base}/route-maps", new { code = "X" + U(), name = "Прилад", steps = new[] { new { stageCode = "A", name = "a", analyzerId = Guid.NewGuid().ToString() } } }), HttpStatusCode.NotFound);

        var card = await Json(await Admin.GetAsync($"{Base}/route-maps/{s.RouteId}"));
        Assert.Equal(6, card["steps"]!.AsArray().Count);
        var received = card["steps"]!.AsArray().Single(x => S(x!["stageCode"]) == "RECEIVED")!;
        Assert.Equal(5, received["limitMinutes"]!.GetValue<int>());
        Assert.Equal("Перевірено об'єм", S(received["checklist"]![0]!["text"]));
        var analyzerStep = card["steps"]!.AsArray().Single(x => S(x!["stageCode"]) == "ON_ANALYZER")!;
        Assert.Equal(2, analyzerStep["reactions"]!.AsArray().Count);
        Assert.Equal(10, analyzerStep["limitMinutes"]!.GetValue<int>());

        // зміна замінює етапи; другий маршрут цього підрозділу «за замовчуванням» знімає прапорець з першого
        var second = await Json(await Admin.PostAsJsonAsync($"{Base}/route-maps", new { code = "RT-" + U(), name = "Другий", sectionCode = s.SectionCode, isDefault = true, steps = new[] { new { stageCode = "RECEIVED", name = "Приймання" } } }));
        Assert.False((await Json(await Admin.GetAsync($"{Base}/route-maps/{s.RouteId}")))["isDefault"]!.GetValue<bool>());
        await Problem(await Admin.PostAsJsonAsync($"{Base}/route-maps", new { code = S(second["code"]), name = "Той самий код", steps = new[] { new { stageCode = "A", name = "a" } } }), HttpStatusCode.Conflict);
        var upd = await Json(await Admin.PutAsJsonAsync($"{Base}/route-maps/{S(second["id"])}", new { code = S(second["code"]), name = "Другий (змінений)", sectionCode = s.SectionCode, steps = new[] { new { stageCode = "RECEIVED", name = "Приймання" }, new { stageCode = "RESULTED", name = "Результат" } } }));
        Assert.Equal(2, upd["steps"]!.AsArray().Count);
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Base}/route-maps/{S(second["id"])}")).StatusCode);
        await Problem(await Admin.GetAsync($"{Base}/route-maps/{S(second["id"])}"), HttpStatusCode.NotFound);
        Assert.Contains(S(card["code"]), (await Admin.GetStringAsync($"{Base}/route-maps")));
        var options = await Json(await Admin.GetAsync($"{Base}/route-maps/options"));
        Assert.Contains("HEMOLYSIS", options["triggers"]!.ToJsonString());
    }

    [Fact]
    public async Task Overdue_stage_is_seen_in_real_time_escalated_and_closed_when_the_sample_moves_on_with_a_reason()
    {
        var s = await NewSetup(escalationMinutes: 30);
        var o = await ReceivedOrder(_f, new[] { s.TestCode });
        await Backdate(o.Barcode, receivedMinutesAgo: 120);

        var monitor = await Json(await Admin.GetAsync($"{Base}/route-control/monitor?sectionCode={s.SectionCode}"));
        var item = monitor["items"]!.AsArray().Single(x => S(x!["barcode"]) == o.Barcode)!;
        Assert.Equal("RECEIVED", S(item["stageCode"]));
        Assert.InRange(item["overMinutes"]!.GetValue<double>(), 110, 120);
        Assert.True(monitor["critical"]!.GetValue<int>() >= 1);

        // ескалація: прострочення 115 хв ≥ 30 → рівень 2 (завідувач підрозділу); повторний прохід нічого не змінює
        await Problem(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Base}/route-control/run", new { }), HttpStatusCode.Forbidden);
        Assert.True((await Json(await Tech.PostAsJsonAsync($"{Base}/route-control/run", new { })))["changed"]!.GetValue<int>() >= 1);
        Assert.Equal(0, (await Json(await Tech.PostAsJsonAsync($"{Base}/route-control/run", new { })))["changed"]!.GetValue<int>());
        var open = (await Json(await Admin.GetAsync($"{Base}/route-deviations?status=open&kind=OVERDUE"))).AsArray().Single(d => S(d!["barcode"]) == o.Barcode)!;
        Assert.Equal(2, open["escalationLevel"]!.GetValue<int>());
        Assert.Equal("SECTION_HEAD", S(open["escalatedToRole"]));
        var devId = S(open["id"]);

        // причина відхилення
        await Problem(await Tech.PutAsJsonAsync($"{Base}/route-deviations/{devId}/reason", new { reason = " " }), HttpStatusCode.BadRequest);
        Assert.Equal("Черга на центрифугу", S((await Json(await Tech.PutAsJsonAsync($"{Base}/route-deviations/{devId}/reason", new { reason = "Черга на центрифугу" })))["reason"]));
        await Problem(await Tech.PostAsJsonAsync($"{Base}/route-deviations/{devId}/escalate", new { }), HttpStatusCode.Conflict); // уже на найвищому рівні

        // проба пішла далі, пропустивши обов'язковий за маршрутом етап центрифугування: SKIPPED, а прострочення RECEIVED закривається з причиною
        var stage = await Tech.PostAsJsonAsync($"{Base}/samples/{o.Barcode}/stage", new { stageCode = "ON_ANALYZER", instrumentId = s.AnalyzerA, data = new Dictionary<string, object?> { ["deviationReason"] = "Терміновий випадок" } });
        Assert.True(stage.IsSuccessStatusCode, await stage.Content.ReadAsStringAsync());
        var all = (await Json(await Admin.GetAsync($"{Base}/route-deviations"))).AsArray().Where(d => S(d!["barcode"]) == o.Barcode).ToList();
        Assert.Contains(all, d => S(d!["kind"]) == "SKIPPED" && S(d["stageCode"]) == "CENTRIFUGED");
        var closed = all.Single(d => S(d!["kind"]) == "OVERDUE")!;
        Assert.False(closed["isOpen"]!.GetValue<bool>());
        Assert.Equal("Черга на центрифугу", S(closed["reason"]));
        Assert.DoesNotContain("\"stageCode\":\"RECEIVED\"", (await Json(await Admin.GetAsync($"{Base}/route-control/monitor?sectionCode={s.SectionCode}")))["items"]!.ToJsonString());

        // виконання: пропущений етап, поточний етап приладу, виконавець і прилад
        var exec = await Json(await Admin.GetAsync($"{Base}/route-exec/samples/{o.Barcode}"));
        var steps = exec["steps"]!.AsArray();
        Assert.Equal("SKIPPED", S(steps.Single(x => S(x!["stageCode"]) == "CENTRIFUGED")!["state"]));
        var current = steps.Single(x => S(x!["stageCode"]) == "ON_ANALYZER")!;
        Assert.Equal("CURRENT", S(current["state"]));
        Assert.Equal(s.AnalyzerA, S(current["instrumentId"]));
        Assert.False(string.IsNullOrEmpty(S(current["executorName"])));
        Assert.Equal("DONE", S(steps.Single(x => S(x!["stageCode"]) == "RECEIVED")!["state"]));
        Assert.True(steps.Single(x => S(x!["stageCode"]) == "RECEIVED")!["overdue"]!.GetValue<bool>());

        // ручне закриття
        var second = await ReceivedOrder(_f, new[] { s.TestCode });
        await Backdate(second.Barcode, 90);
        await Tech.PostAsJsonAsync($"{Base}/route-control/run", new { });
        var dev2 = (await Json(await Admin.GetAsync($"{Base}/route-deviations?status=open"))).AsArray().Single(d => S(d!["barcode"]) == second.Barcode)!;
        Assert.Equal(HttpStatusCode.OK, (await Tech.PostAsJsonAsync($"{Base}/route-deviations/{S(dev2["id"])}/resolve", new { note = "Розібрано" })).StatusCode);
        await Problem(await Tech.PostAsJsonAsync($"{Base}/route-deviations/{S(dev2["id"])}/resolve", new { }), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Wrong_instrument_and_missing_competency_are_recorded_and_reactions_follow_sample_state()
    {
        var s = await NewSetup();
        // етап ON_ANALYZER вимагає допуск і прилад A; виконавець без допуску на іншому приладі
        await Db(async db =>
        {
            var r = await db.RouteSteps.FirstAsync(x => x.RouteId == s.RouteId && x.StageCode == "ON_ANALYZER");
            r.CompetencyKind = "TEST"; r.CompetencyCode = s.TestCode;
            return await db.SaveChangesAsync();
        });
        var o = await ReceivedOrder(_f, new[] { s.TestCode });
        Assert.True((await Tech.PostAsJsonAsync($"{Base}/samples/{o.Barcode}/stage", new { stageCode = "ON_ANALYZER", instrumentId = s.AnalyzerB })).IsSuccessStatusCode);
        var kinds = (await Json(await Admin.GetAsync($"{Base}/route-deviations?kind=WRONG_ANALYZER"))).AsArray().Concat((await Json(await Admin.GetAsync($"{Base}/route-deviations?kind=NO_COMPETENCY"))).AsArray())
            .Where(d => S(d!["barcode"]) == o.Barcode).Select(d => S(d!["kind"])).ToList();
        Assert.Contains("WRONG_ANALYZER", kinds);
        Assert.Contains("NO_COMPETENCY", kinds);

        // реакції: гемоліз → повторний забір; прилад на ТО → інший прилад
        var o2 = await ReceivedOrder(_f, new[] { s.TestCode });
        await Db(async db =>
        {
            (await db.Samples.FirstAsync(x => x.Barcode == o2.Barcode)).IsHemolyzed = true;
            (await db.Analyzers.FirstAsync(x => x.Id == s.AnalyzerA)).ServiceStatus = AnalyzerServiceStatuses.Maintenance;
            return await db.SaveChangesAsync();
        });
        try
        {
            var exec = await Json(await Admin.GetAsync($"{Base}/route-exec/samples/{o2.Barcode}"));
            var sugg = exec["suggestions"]!.AsArray();
            Assert.Contains(sugg, x => S(x!["trigger"]) == "HEMOLYSIS" && S(x["action"]) == "RECOLLECT");
            var alt = sugg.Single(x => S(x!["trigger"]) == "ANALYZER_DOWN")!;
            Assert.Equal("ALT_ANALYZER", S(alt["action"]));
            Assert.Equal(s.AnalyzerB, S(alt["altAnalyzerId"]));
            await Problem(await Tech.PostAsJsonAsync($"{Base}/route-exec/samples/{o2.Barcode}/reactions", new { stageCode = "NOPE", trigger = "HEMOLYSIS", action = "RECOLLECT" }), HttpStatusCode.BadRequest);
            var rec = await Tech.PostAsJsonAsync($"{Base}/route-exec/samples/{o2.Barcode}/reactions", new { stageCode = "ON_ANALYZER", trigger = "HEMOLYSIS", action = "RECOLLECT", note = "Гемоліз" });
            Assert.Equal(HttpStatusCode.Created, rec.StatusCode);
            Assert.Contains((await Json(await Admin.GetAsync($"{Base}/route-deviations?kind=REACTION"))).AsArray(), d => S(d!["barcode"]) == o2.Barcode);
        }
        finally
        {
            await Db(async db => { (await db.Analyzers.FirstAsync(x => x.Id == s.AnalyzerA)).ServiceStatus = AnalyzerServiceStatuses.Active; return await db.SaveChangesAsync(); });
        }
        await Problem(await Admin.GetAsync($"{Base}/route-exec/samples/NO-SUCH-BARCODE"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Analytics_find_bottlenecks_compare_routes_model_a_second_analyzer_and_export_the_event_log()
    {
        var s = await NewSetup();
        var orders = new List<FlowOrder>();
        for (var i = 0; i < 3; i++)
        {
            var o = await ReceivedOrder(_f, new[] { s.TestCode });
            await Backdate(o.Barcode, 100 + i * 10);
            Assert.True((await Tech.PostAsJsonAsync($"{Base}/samples/{o.Barcode}/stage", new { stageCode = "ON_ANALYZER", instrumentId = s.AnalyzerA })).IsSuccessStatusCode);
            orders.Add(o);
        }
        var q = $"routeId={s.RouteId}";
        var bn = await Json(await Admin.GetAsync($"{Base}/route-analytics/bottlenecks?{q}"));
        var row = bn["steps"]!.AsArray().Single(x => S(x!["stageCode"]) == "RECEIVED")!;
        Assert.Equal(3, row["n"]!.GetValue<int>());
        Assert.Equal(3, row["overdueCount"]!.GetValue<int>());
        Assert.Equal(100.0, row["overduePct"]!.GetValue<double>());
        Assert.Equal("ADD_CAPACITY", S(row["recommendation"]));
        Assert.True(row["overMinutesTotal"]!.GetValue<double>() > 250);
        Assert.Equal("RECEIVED", S(bn["steps"]![0]!["stageCode"])); // найбільше прострочення — першим

        var cmp = await Json(await Admin.GetAsync($"{Base}/route-analytics/compare"));
        Assert.Contains(cmp["sections"]!.AsArray(), x => S(x!["key"]) == s.SectionCode && x["cases"]!.GetValue<int>() == 3);
        Assert.Contains(cmp["routes"]!.AsArray(), x => x["cases"]!.GetValue<int>() == 3 && x["overdueCases"]!.GetValue<int>() == 3);

        var whatIf = await Json(await Admin.GetAsync($"{Base}/route-analytics/what-if?{q}&stageCode=RECEIVED&capacityFactor=2"));
        Assert.Equal(3, whatIf["n"]!.GetValue<int>());
        Assert.True(whatIf["after"]!["avgMinutes"]!.GetValue<double>() < whatIf["before"]!["avgMinutes"]!.GetValue<double>());
        Assert.True(whatIf["savedMinutesPerCase"]!.GetValue<double>() > 0);
        var shift = await Json(await Admin.GetAsync($"{Base}/route-analytics/what-if?{q}&stageCode=RECEIVED&extraShiftHours=4&baseShiftHours=8"));
        Assert.Equal("SHIFT", S(shift["scenario"]));
        Assert.Equal(1.5, shift["capacityFactor"]!.GetValue<double>());
        await Problem(await Admin.GetAsync($"{Base}/route-analytics/what-if?{q}&capacityFactor=2"), HttpStatusCode.BadRequest);
        await Problem(await Admin.GetAsync($"{Base}/route-analytics/what-if?{q}&stageCode=RECEIVED&capacityFactor=1"), HttpStatusCode.BadRequest);
        Assert.Equal(0, (await Json(await Admin.GetAsync($"{Base}/route-analytics/what-if?{q}&stageCode=NO_SUCH&capacityFactor=2")))["n"]!.GetValue<int>());

        // журнал подій для process mining: права, заголовок, події проб
        await Problem(await Tech.GetAsync($"{Base}/route-analytics/events.csv"), HttpStatusCode.Forbidden);
        var csv = await Admin.GetAsync($"{Base}/route-analytics/events.csv?{q}");
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.StartsWith("text/csv", csv.Content.Headers.ContentType!.ToString());
        var text = (await csv.Content.ReadAsStringAsync()).TrimStart('﻿');
        Assert.StartsWith("case_id,activity,timestamp,resource,instrument,route,section,order_number,is_cito,source,deviation", text);
        foreach (var o in orders) Assert.Contains($"\"{o.Barcode}\",\"Аналіз на приладі\"", text);
        Assert.Contains("\"Приймання\"", text);
        Assert.Contains("\"stage\"", text);
        Assert.Contains("\"order\"", text);
    }
}

[Trait("TZ", "DEMO-DATA")]
public class RouteResourceWaveDemoTests : IClassFixture<RouteResourceWaveDemoFactory>
{
    private const string Base = "/api/v1/lab";
    private readonly RouteResourceWaveDemoFactory _f;
    public RouteResourceWaveDemoTests(RouteResourceWaveDemoFactory f) => _f = f;

    [Fact]
    public async Task Demo_routes_rates_and_resources_are_seeded_once_and_the_history_feeds_analytics()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var routes = await LabFlow.Json(await admin.GetAsync($"{Base}/route-maps"));
        foreach (var code in new[] { "R-BIOCHEM-STD", "R-HEM-EXPRESS", "R-GENERAL" })
            Assert.Contains(routes.AsArray(), r => r!["code"]!.GetValue<string>() == code);
        Assert.True((await LabFlow.Json(await admin.GetAsync($"{Base}/service-resources/rates"))).AsArray().Count >= 8);
        Assert.NotEmpty((await LabFlow.Json(await admin.GetAsync($"{Base}/service-resources?onlyConfigured=true"))).AsArray());

        var before = await _f.InTenantAsync(async db => new[] { await db.RouteMaps.CountAsync(), await db.RouteSteps.CountAsync(), await db.ResourceRates.CountAsync(), await db.ServiceResources.CountAsync(), await db.StageEvents.CountAsync(), await db.RouteDeviations.CountAsync() });
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            await db.RunAsTenantAsync(_f.TenantId, () => scope.ServiceProvider.GetRequiredService<DemoRouteSeeder>().SeedAsync());
        }
        var after = await _f.InTenantAsync(async db => new[] { await db.RouteMaps.CountAsync(), await db.RouteSteps.CountAsync(), await db.ResourceRates.CountAsync(), await db.ServiceResources.CountAsync(), await db.StageEvents.CountAsync(), await db.RouteDeviations.CountAsync() });
        Assert.Equal(before, after);

        var bn = await LabFlow.Json(await admin.GetAsync($"{Base}/route-analytics/bottlenecks?from={DateTime.UtcNow.AddDays(-90):yyyy-MM-dd}"));
        Assert.NotNull(bn["steps"]);
    }
}

[Trait("TZ", "FR-UTL-001")]
public class RouteResourceWaveUtilizationTests : IClassFixture<LisApiFactory>
{
    private const string Base = "/api/v1/lab/utilization/";
    private const int DaysAgo = 60;
    private readonly LisApiFactory _f;
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static Prepared? _prepared;
    private static LisApiFactory? _preparedFor;

    public RouteResourceWaveUtilizationTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static readonly TimeZoneInfo Kyiv = LabClock.Zone(null);

    private static DateTime Local(int hour, int minute = 0)
    {
        var l = DateTime.SpecifyKind(DateTime.UtcNow.ToLab(Kyiv).Date.AddDays(-DaysAgo).AddHours(hour).AddMinutes(minute), DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(l, Kyiv);
    }
    private static string Iso(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ");
    /// <summary>Період одного київського дня (60 діб тому) + робочі години 8–20 і потужність 1 показник/год.</summary>
    private static string Q(string extra = "") => $"?from={Iso(Local(0))}&to={Iso(Local(23, 59))}&dayStart=8&dayEnd=20&capacity=1{extra}";

    private sealed record Prepared(string AnalyzerId, string AnalyzerName, string PointId, int Samples, string ServiceCode);

    private async Task<Prepared> PrepareAsync()
    {
        await Gate.WaitAsync();
        try
        {
            if (_prepared != null && ReferenceEquals(_preparedFor, _f)) return _prepared;
            var connector = await NewConnector(_f);
            var analyzerId = await NewAnalyzer(_f, connector.Id, ("GLU", "GLU", 1, 0), ("CREAT", "CREAT", 1, 0));
            var orders = new List<FlowOrder>();
            for (var i = 0; i < 4; i++)
            {
                var o = await ReceivedOrder(_f, new[] { "GLU", "CREAT" });
                await Enter(_f, DemoDataSeeder.Technician, o, "GLU", 5.0 + i * 0.1, analyzerId);
                await Enter(_f, DemoDataSeeder.Technician, o, "CREAT", 80 + i, analyzerId);
                orders.Add(o);
            }
            var pointId = _f.DivisionId(DemoDataSeeder.CollectionPointCode);
            var orderIds = orders.Select(o => o.OrderId).ToList();
            var serviceCode = "UT" + Guid.NewGuid().ToString("N")[..4].ToUpperInvariant();
            var (name, samples) = await _f.InTenantAsync(async db =>
            {
                var results = await db.Results.Include(r => r.OrderTest).Where(r => r.AnalyzerId == analyzerId).OrderBy(r => r.OrderTestId).ToListAsync();
                Assert.Equal(8, results.Count);
                for (var i = 0; i < results.Count; i++)
                {
                    var at = i < 5 ? Local(9, i * 5) : Local(14, (i - 5) * 5);
                    var r = results[i];
                    r.EnteredAt = at; r.MeasuredAt = at; r.EnteredById = DemoDataSeeder.Technician;
                    r.OrderTest!.AnalysisStartedAt = at.AddMinutes(-6);
                }
                // пункт забору = підрозділ реєстрації замовлення
                foreach (var order in await db.Orders.Where(o => orderIds.Contains(o.Id)).ToListAsync()) order.DepartmentId = pointId;
                var smp = await db.Samples.Where(s => orderIds.Contains(s.OrderId)).ToListAsync();
                foreach (var s in smp)
                {
                    s.CollectedAt = Local(8, 50); s.CollectedById = DemoDataSeeder.Nurse;
                    s.ReceivedAt = Local(10, 0); s.ReceivedById = DemoDataSeeder.Technician;
                    db.StageEvents.Add(new LabSampleStageEvent { SampleId = s.Id, StageCode = "CENTRIFUGE", At = Local(10, 10), ById = DemoDataSeeder.Technician });
                }
                // простій 11:00–13:00 і lockout 12:00–13:30 перекриваються (разом 2,5 год); ТО 10:00–10:30 поза піком і 09:10–09:40 у пік
                db.EquipmentDowntimes.Add(new LabEquipmentDowntime { AnalyzerId = analyzerId, Status = AnalyzerServiceStatuses.Maintenance, StartedAt = Local(11), EndedAt = Local(13), Reason = "Тест" });
                db.Lockouts.Add(new LabAnalyzerLockout { AnalyzerId = analyzerId, Reason = "Тест", StartedAt = Local(12), ResolvedAt = Local(13, 30) });
                db.EquipmentEvents.Add(new LabEquipmentEvent { AnalyzerId = analyzerId, Kind = EquipmentEventKinds.MaintDaily, StartedAt = Local(10), EndedAt = Local(10, 30), Description = "ТО поза піком", RecordedById = DemoDataSeeder.Technician });
                db.EquipmentEvents.Add(new LabEquipmentEvent { AnalyzerId = analyzerId, Kind = EquipmentEventKinds.MaintDaily, StartedAt = Local(9, 10), EndedAt = Local(9, 40), Description = "ТО у пік", RecordedById = DemoDataSeeder.Technician });
                // черга: SLA 10 хв, очікування 5, 8, 15, 30 хв
                var svc = new LabQueueService { Code = serviceCode, Name = "Тестова послуга", Kind = QueueServiceKinds.Blood, SlaMinutes = 10 };
                db.QueueServices.Add(svc);
                var waits = new[] { 5, 8, 15, 30 };
                for (var i = 0; i < waits.Length; i++)
                {
                    var issued = Local(9, i * 3);
                    db.QueueTickets.Add(new LabQueueTicket
                    {
                        ServiceId = svc.Id, ServiceCode = serviceCode, QueueDay = issued.ToLab(Kyiv).ToString("yyyy-MM-dd"), Seq = i + 1, Number = $"{serviceCode}-{i + 1:000}", Status = QueueTicketStatuses.Done,
                        IssuedAt = issued, WaitingSince = issued, CalledAt = issued.AddMinutes(waits[i]), DoneAt = issued.AddMinutes(waits[i] + 5), CalledById = DemoDataSeeder.Registrar, AccessCode = Guid.NewGuid().ToString("N")[..12]
                    });
                }
                // реагенти: GLU — залишок 20 при темпі 1/добу (WARNING), CREAT — залишок 5 при темпі 2/добу (CRITICAL)
                var glu = new LabReagentLot { AnalyzerId = analyzerId, TestCode = "GLU", ReagentName = "Тест-реагент GLU", LotNumber = "UT-GLU", TestsInitial = 100, TestsRemaining = 20, MinimumTests = 10, ExpiryDate = DateTime.UtcNow.Date.AddDays(200), UnitsPerTest = 1 };
                var cre = new LabReagentLot { AnalyzerId = analyzerId, TestCode = "CREAT", ReagentName = "Тест-реагент CREAT", LotNumber = "UT-CRE", TestsInitial = 100, TestsRemaining = 5, MinimumTests = 10, ExpiryDate = DateTime.UtcNow.Date.AddDays(200), UnitsPerTest = 1 };
                db.ReagentLots.AddRange(glu, cre);
                await db.SaveChangesAsync();
                for (var i = 0; i < 28; i++) db.ReagentConsumptions.Add(new LabReagentConsumption { LotId = glu.Id, AnalyzerId = analyzerId, TestCode = "GLU", Units = 1, At = DateTime.UtcNow.AddHours(-(i + 1) * 12) });
                for (var i = 0; i < 56; i++) db.ReagentConsumptions.Add(new LabReagentConsumption { LotId = cre.Id, AnalyzerId = analyzerId, TestCode = "CREAT", Units = 1, At = DateTime.UtcNow.AddHours(-(i + 1) * 6) });
                await db.SaveChangesAsync();
                return ("Тестовий аналізатор", smp.Count);
            });
            _preparedFor = _f;
            return _prepared = new Prepared(analyzerId, name, pointId, samples, serviceCode);
        }
        finally { Gate.Release(); }
    }

    private async Task<JsonNode> Get(string path, HttpClient? c = null) => await Json(await (c ?? Admin).GetAsync(Base + path));
    private static JsonNode Row(JsonNode rows, string key, string value) => rows.AsArray().First(r => S(r![key]) == value)!;

    [Fact]
    public async Task Equipment_counts_tests_hours_and_utilization_against_capacity()
    {
        var p = await PrepareAsync();
        var j = await Get("equipment" + Q());
        var r = Row(j["rows"]!, "id", p.AnalyzerId);
        Assert.Equal(8, r["tests"]!.GetValue<int>());
        Assert.Equal(5, r["hourly"]![9]!.GetValue<int>());
        Assert.Equal(3, r["hourly"]![14]!.GetValue<int>());
        Assert.Equal(9, r["peakHour"]!.GetValue<int>());
        Assert.Equal(2, r["activeHours"]!.GetValue<int>());
        Assert.Equal(12, r["workHours"]!.GetValue<double>());
        // 8 результатів / (1 показник/год × 12 робочих годин)
        Assert.Equal(66.7, r["utilizationPct"]!.GetValue<double>());
        Assert.Equal("NORMAL", S(r["level"]));
        Assert.Equal(6.0, r["avgAnalysisMinutes"]!.GetValue<double>());
        Assert.Equal(8, j["parameters"]!["dayStart"]!.GetValue<int>());
        Assert.Equal(1, j["parameters"]!["capacity"]!.GetValue<double>());
    }

    [Fact]
    public async Task Equipment_downtime_lockout_and_maintenance_are_merged_without_double_counting()
    {
        var p = await PrepareAsync();
        var r = Row((await Get("equipment" + Q()))["rows"]!, "id", p.AnalyzerId);
        Assert.Equal(2.0, r["downtimeHours"]!.GetValue<double>());
        Assert.Equal(1.5, r["lockoutHours"]!.GetValue<double>());
        Assert.Equal(1.0, r["maintenanceHours"]!.GetValue<double>());
        Assert.Equal(2, r["maintenanceCount"]!.GetValue<int>());
        // 11:00–13:30 (2,5 год, перекриття не рахується двічі) + 2 × 0,5 год ТО
        Assert.Equal(3.5, r["unavailableHours"]!.GetValue<double>());
        Assert.InRange(r["availabilityPct"]!.GetValue<double>(), 85.0, 85.8);
        // ТО о 09:10 припадає на пікову годину 9, о 10:00 — ні
        Assert.Equal(1, r["maintenanceInPeak"]!.GetValue<int>());
        Assert.Contains(9, r["peakHours"]!.AsArray().Select(x => x!.GetValue<int>()));
    }

    [Fact]
    public async Task Equipment_level_follows_thresholds_and_single_analyzer_filter()
    {
        var p = await PrepareAsync();
        var high = Row((await Get("equipment" + Q("&highPct=60")))["rows"]!, "id", p.AnalyzerId);
        Assert.Equal("HIGH", S(high["level"]));
        var low = Row((await Get("equipment" + Q("&lowPct=70&highPct=90")))["rows"]!, "id", p.AnalyzerId);
        Assert.Equal("LOW", S(low["level"]));
        var one = await Get("equipment" + Q("&analyzerId=" + p.AnalyzerId));
        Assert.Single(one["rows"]!.AsArray());
    }

    [Fact]
    public async Task Staff_actions_minutes_shifts_and_roles_follow_the_simple_norm()
    {
        var p = await PrepareAsync();
        var j = await Get("staff" + Q("&minutesPerAction=4&shiftHours=8"));
        var tech = Row(j["employees"]!, "id", DemoDataSeeder.Technician);
        // результатів введено 8, проб прийнято й подій стадії — по кількості проб
        Assert.Equal(8, tech["kinds"]!["RESULT_ENTER"]!.GetValue<int>());
        Assert.Equal(p.Samples, tech["kinds"]!["SAMPLE_RECEIVE"]!.GetValue<int>());
        Assert.Equal(p.Samples, tech["kinds"]!["STAGE"]!.GetValue<int>());
        var actions = tech["actions"]!.GetValue<int>();
        Assert.Equal(2, tech["kinds"]!["EQUIPMENT_LOG"]!.GetValue<int>());
        Assert.Equal(8 + 2 * p.Samples + 2, actions);
        Assert.Equal(actions * 4.0, tech["estimatedMinutes"]!.GetValue<double>());
        Assert.Equal(1, tech["activeDays"]!.GetValue<int>());
        // 8·4 + … хвилин за зміну 8 год = 480 хв
        Assert.Equal(Math.Round(actions * 4.0 * 100 / 480, 1), tech["loadPct"]!.GetValue<double>());
        var nurse = Row(j["employees"]!, "id", DemoDataSeeder.Nurse);
        Assert.Equal(p.Samples, nurse["kinds"]!["SAMPLE_COLLECT"]!.GetValue<int>());
        // усі дії денної зміни (години 8–14), вечірньої й нічної немає
        var shifts = j["shifts"]!.AsArray();
        Assert.Equal(j["totals"]!["actions"]!.GetValue<int>(), shifts.First(s => S(s!["code"]) == "DAY")!["actions"]!.GetValue<int>());
        Assert.Equal(0, shifts.First(s => S(s!["code"]) == "EVENING")!["actions"]!.GetValue<int>());
        Assert.Equal(0, shifts.First(s => S(s!["code"]) == "NIGHT")!["actions"]!.GetValue<int>());
        Assert.Contains(j["roles"]!.AsArray(), r => r!["role"] != null && S(r["role"]) == "LAB_TECHNICIAN");
        Assert.Equal(24, j["hourly"]!.AsArray().Count);
    }

    [Fact]
    public async Task Staff_shift_boundaries_are_parameters()
    {
        await PrepareAsync();
        // денна зміна 11–23: дії о 8–10 потрапляють у нічну (23–11), о 14 — у денну
        var j = await Get("staff" + Q("&dayFrom=11&eveningFrom=23&nightFrom=4"));
        var shifts = j["shifts"]!.AsArray();
        Assert.True(shifts.First(s => S(s!["code"]) == "NIGHT")!["actions"]!.GetValue<int>() > 0);
        Assert.True(shifts.First(s => S(s!["code"]) == "DAY")!["actions"]!.GetValue<int>() > 0);
        await Problem(await Admin.GetAsync(Base + "staff" + Q("&dayFrom=7&eveningFrom=7")), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Collection_point_hours_transit_and_queue_sla()
    {
        var p = await PrepareAsync();
        var j = await Get("collection-points" + Q());
        var point = Row(j["points"]!, "id", p.PointId);
        Assert.Equal(p.Samples, point["collected"]!.GetValue<int>());
        Assert.Equal(p.Samples, point["hourly"]![8]!.GetValue<int>());
        Assert.Equal(0, point["rejected"]!.GetValue<int>());
        Assert.Equal(70.0, point["avgTransitMinutes"]!.GetValue<double>());
        var svc = Row(j["queueByService"]!, "code", p.ServiceCode);
        Assert.Equal(4, svc["issued"]!.GetValue<int>());
        Assert.Equal(4, svc["served"]!.GetValue<int>());
        Assert.Equal(14.5, svc["avgWaitMinutes"]!.GetValue<double>());
        Assert.Equal(30.0, svc["p90WaitMinutes"]!.GetValue<double>());
        Assert.Equal(2, svc["slaBreaches"]!.GetValue<int>());
        Assert.Equal(10, svc["slaMinutes"]!.GetValue<int>());
        var hour9 = j["queueByHour"]!.AsArray().First(h => h!["hour"]!.GetValue<int>() == 9)!;
        Assert.True(hour9["issued"]!.GetValue<int>() >= 4);
        Assert.True(j["totals"]!["queueSlaBreaches"]!.GetValue<int>() >= 2);
    }

    [Fact]
    public async Task Reagent_forecast_uses_consumption_rate_and_remaining_lots()
    {
        var p = await PrepareAsync();
        var j = await Get("forecast/reagents");
        var lots = j["lots"]!.AsArray().Where(l => l!["analyzerId"] != null && S(l["analyzerId"]) == p.AnalyzerId).ToList();
        var glu = lots.First(l => S(l!["testCode"]) == "GLU")!;
        Assert.Equal(20, glu["remaining"]!.GetValue<int>());
        Assert.Equal(1.0, glu["dailyRate"]!.GetValue<double>());
        Assert.Equal(20.0, glu["daysLeft"]!.GetValue<double>());
        Assert.Equal("CONSUMPTION", S(glu["rateSource"]));
        Assert.Equal("WARNING", S(glu["severity"]));
        // потреба на горизонт 30 діб: 30 − 20 = 10 (лот витрачається повністю до кінця строку)
        Assert.Equal(10, glu["suggestedOrder"]!.GetValue<int>());
        Assert.Equal(0, glu["wasteUnits"]!.GetValue<int>());
        var cre = lots.First(l => S(l!["testCode"]) == "CREAT")!;
        Assert.Equal(2.0, cre["dailyRate"]!.GetValue<double>());
        Assert.Equal(2.5, cre["daysLeft"]!.GetValue<double>());
        Assert.Equal("CRITICAL", S(cre["severity"]));
        Assert.True(cre["belowMinimum"]!.GetValue<bool>());
        // критичні — першими
        var rank = j["lots"]!.AsArray().Select(l => S(l!["severity"]) switch { "CRITICAL" => 0, "WARNING" => 1, _ => 2 }).ToList();
        Assert.Equal(0, rank[0]);
        Assert.Equal(rank.OrderBy(x => x), rank);
        // менший горизонт прогнозу: 10 діб — GLU (20 діб) уже не потребує дій
        var narrow = await Get("forecast/reagents?horizonDays=10");
        var glu2 = narrow["lots"]!.AsArray().First(l => l!["analyzerId"] != null && S(l["analyzerId"]) == p.AnalyzerId && S(l["testCode"]) == "GLU")!;
        Assert.Equal("OK", S(glu2["severity"]));
        Assert.Equal(0, glu2["suggestedOrder"]!.GetValue<int>());
    }

    [Fact]
    public async Task Recommendations_cover_peak_maintenance_high_load_and_reagents()
    {
        var p = await PrepareAsync();
        var j = await Get("recommendations" + Q("&highPct=50&peakFactor=1.2"));
        var items = j["items"]!.AsArray().Where(i => i!["resourceId"] != null && S(i["resourceId"]) == p.AnalyzerId).Select(i => S(i!["code"])).ToList();
        // 8 / (1 × 12) = 66,7% ≥ 50% → перевантаження; ТО о 09:10 у пік; доступність 85% < 90%
        Assert.Contains("UTL-EQ-HIGH", items);
        Assert.Contains("UTL-EQ-MAINT-PEAK", items);
        Assert.Contains("UTL-EQ-DOWNTIME", items);
        Assert.Contains("UTL-RGT-RUNOUT", j["items"]!.AsArray().Select(i => S(i!["code"])));
        var first = j["items"]![0]!;
        Assert.Contains(S(first["severity"]), new[] { "CRITICAL", "WARNING" });
        Assert.False(string.IsNullOrWhiteSpace(S(first["title"])));
        Assert.False(string.IsNullOrWhiteSpace(S(first["detail"])));
        Assert.Equal(j["items"]!.AsArray().Count, j["totals"]!["total"]!.GetValue<int>());
        // порядок: критичні → попередження → інформація
        var order = j["items"]!.AsArray().Select(i => S(i!["severity"]) switch { "CRITICAL" => 0, "WARNING" => 1, _ => 2 }).ToList();
        Assert.Equal(order.OrderBy(x => x), order);
    }

    [Fact]
    public async Task Heatmap_is_hour_by_resource_grid_for_every_kind()
    {
        var p = await PrepareAsync();
        var eq = await Get("heatmap" + Q("&kind=equipment"));
        Assert.Equal(24, eq["hours"]!.AsArray().Count);
        var row = Row(eq["rows"]!, "key", p.AnalyzerId);
        Assert.Equal(5, row["cells"]![9]!.GetValue<int>());
        Assert.Equal(3, row["cells"]![14]!.GetValue<int>());
        Assert.Equal(8, row["total"]!.GetValue<int>());
        Assert.Equal(9, row["peakHour"]!.GetValue<int>());
        Assert.True(eq["max"]!.GetValue<int>() >= 5);
        Assert.True(eq["columnTotals"]![9]!.GetValue<int>() >= 5);
        Assert.Equal("tests", S(eq["unit"]));
        var staff = await Get("heatmap" + Q("&kind=staff"));
        Assert.Contains(staff["rows"]!.AsArray(), r => S(r!["key"]) == DemoDataSeeder.Technician);
        var points = await Get("heatmap" + Q("&kind=collection-points"));
        Assert.Equal(p.Samples, Row(points["rows"]!, "key", p.PointId)["cells"]![8]!.GetValue<int>());
        var queue = await Get("heatmap" + Q("&kind=queue"));
        Assert.Equal(4, Row(queue["rows"]!, "key", p.ServiceCode)["total"]!.GetValue<int>());
        await Problem(await Admin.GetAsync(Base + "heatmap" + Q("&kind=nothing")), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Period_is_validated_and_defaults_to_two_weeks()
    {
        await Problem(await Admin.GetAsync(Base + "equipment?from=2026-01-01&to=2026-12-31"), HttpStatusCode.BadRequest);
        await Problem(await Admin.GetAsync(Base + "equipment?from=2026-05-10&to=2026-05-01"), HttpStatusCode.BadRequest);
        var j = await Get("equipment");
        var from = j["parameters"]!["from"]!.GetValue<DateTime>();
        var to = j["parameters"]!["to"]!.GetValue<DateTime>();
        Assert.InRange((to - from).TotalDays, 13, 15);
        Assert.Equal(40, j["parameters"]!["capacity"]!.GetValue<double>());
        Assert.Equal(2.5, (await Get("staff"))["parameters"]!["minutesPerAction"]!.GetValue<double>());
    }

    [Theory]
    [InlineData("equipment")]
    [InlineData("staff")]
    [InlineData("collection-points")]
    [InlineData("forecast/reagents")]
    [InlineData("recommendations")]
    [InlineData("heatmap")]
    public async Task Every_section_exports_csv_and_xlsx(string section)
    {
        await PrepareAsync();
        string Url(string format) => $"{Base}{section}" + (section == "forecast/reagents" ? $"?format={format}" : Q($"&format={format}"));
        var csv = await Admin.GetAsync(Url("csv"));
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
        Assert.Contains($"utilization-{section.Replace("forecast/", "")}", csv.Content.Headers.ContentDisposition!.FileName!);
        Assert.False(string.IsNullOrWhiteSpace(await csv.Content.ReadAsStringAsync()));
        // право на експорт мають і лікар-лаборант
        var xlsx = await Doctor.GetAsync(Url("xlsx"));
        Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
        var bytes = await xlsx.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 200 && bytes[0] == 'P' && bytes[1] == 'K');
    }

    [Fact]
    public async Task Csv_contains_the_analyzer_row_with_utilization()
    {
        var p = await PrepareAsync();
        var csv = await (await Admin.GetAsync(Base + "equipment" + Q("&format=csv"))).Content.ReadAsStringAsync();
        Assert.Contains("Завантаженість, %", csv);
        Assert.Contains(p.AnalyzerName, csv);
        Assert.Contains("66,7", csv.Replace('.', ','));
    }

    [Fact]
    public async Task Access_is_limited_to_admin_and_doctor()
    {
        await PrepareAsync();
        foreach (var id in new[] { DemoDataSeeder.Technician, DemoDataSeeder.Nurse, DemoDataSeeder.Registrar, DemoDataSeeder.Courier })
        {
            await Problem(await _f.As(id).GetAsync(Base + "equipment"), HttpStatusCode.Forbidden);
            await Problem(await _f.As(id).GetAsync(Base + "heatmap?kind=staff"), HttpStatusCode.Forbidden);
            await Problem(await _f.As(id).GetAsync(Base + "equipment?format=csv"), HttpStatusCode.Forbidden);
        }
        Assert.Equal(HttpStatusCode.OK, (await Doctor.GetAsync(Base + "recommendations")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Admin.GetAsync(Base + "forecast/reagents")).StatusCode);
    }

    [Fact]
    public async Task Other_organization_sees_none_of_the_data()
    {
        var p = await PrepareAsync();
        var tenantB = await _f.CreateTenantAsync();
        var b = await _f.AsAsync(tenantB);
        var eq = await Json(await b.GetAsync(Base + "equipment" + Q()));
        Assert.DoesNotContain(eq["rows"]!.AsArray(), r => S(r!["id"]) == p.AnalyzerId);
        var staff = await Json(await b.GetAsync(Base + "staff" + Q()));
        Assert.DoesNotContain(staff["employees"]!.AsArray(), r => S(r!["id"]) == DemoDataSeeder.Technician);
        var pts = await Json(await b.GetAsync(Base + "collection-points" + Q()));
        Assert.DoesNotContain(pts["points"]!.AsArray(), r => S(r!["id"]) == p.PointId);
        Assert.DoesNotContain(pts["queueByService"]!.AsArray(), r => S(r!["code"]) == p.ServiceCode);
        var rg = await Json(await b.GetAsync(Base + "forecast/reagents"));
        Assert.DoesNotContain(rg["lots"]!.AsArray(), r => r!["analyzerId"] != null && S(r["analyzerId"]) == p.AnalyzerId);
        var heat = await Json(await b.GetAsync(Base + "heatmap" + Q("&kind=equipment")));
        Assert.Empty(heat["rows"]!.AsArray());
    }
}

[Trait("TZ", "FR-UTL-010")]
public class RouteResourceWaveUtilizationDemoTests : IClassFixture<RouteResourceWaveDemoFactory>
{
    private const string Base = "/api/v1/lab/utilization";
    private readonly RouteResourceWaveDemoFactory _f;
    public RouteResourceWaveUtilizationDemoTests(RouteResourceWaveDemoFactory f) => _f = f;

    private async Task<JsonNode> GetAsync(string path)
    {
        var r = await _f.As(DemoDataSeeder.Admin).GetAsync($"{Base}/{path}");
        Assert.True(r.IsSuccessStatusCode, path + " → " + (int)r.StatusCode);
        return await LabFlow.Json(r);
    }

    [Fact]
    public async Task Marker_exists_and_sections_are_not_empty()
    {
        var markers = await _f.InTenantAsync(db => db.SeedMarkers.AsNoTracking().Select(m => m.Code).ToListAsync());
        Assert.Contains(SeedService.MarkerCode(DemoUtilizationSeeder.Marker), markers);

        var eq = await GetAsync("equipment");
        Assert.Contains(eq["rows"]!.AsArray(), r => r!["tests"]!.GetValue<int>() > 0);

        var heat = await GetAsync("heatmap?kind=equipment");
        Assert.NotEmpty(heat["rows"]!.AsArray());

        var staff = await GetAsync("staff");
        Assert.NotEmpty(staff["employees"]!.AsArray());

        var points = await GetAsync("collection-points");
        Assert.True(points["totals"]!["queueIssued"]!.GetValue<int>() > 0);

        var rec = await GetAsync("recommendations");
        Assert.NotEmpty(rec["items"]!.AsArray());
    }

    [Fact]
    public async Task Seeder_is_idempotent()
    {
        var before = await _f.InTenantAsync(db => db.Orders.CountAsync());
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var seeder = scope.ServiceProvider.GetRequiredService<DemoUtilizationSeeder>();
            await db.RunAsTenantAsync(_f.TenantId, () => seeder.SeedAsync());
        }
        Assert.Equal(before, await _f.InTenantAsync(db => db.Orders.CountAsync()));
    }

    /// <summary>Викладка 02.12: DemoReferenceSeeder і DemoAnalyticsSeeder на одному старті — CAL-BIO вже є, BI-історія не відкочується.</summary>
    [Fact]
    public async Task Reference_and_analytics_seeders_share_stock_items_and_bi_history_exists()
    {
        var markers = await _f.InTenantAsync(db => db.SeedMarkers.AsNoTracking().Select(m => m.Code).ToListAsync());
        Assert.Contains(SeedService.MarkerCode(DemoReferenceSeeder.Marker), markers);
        Assert.Contains(SeedService.MarkerCode(DemoAnalyticsSeeder.Marker), markers);
        var cal = await _f.InTenantAsync(db => db.StockItems.AsNoTracking().Where(i => i.Code == "CAL-BIO").ToListAsync());
        var item = Assert.Single(cal);
        Assert.Equal("Калібратор біохімічний, 5×5 мл", item.Name); // позиція довідникового сіду, не дубль
        Assert.True(await _f.InTenantAsync(db => db.CostNorms.AnyAsync(n => n.ItemId == item.Id)));

        // повторний прогін обох сідерів поспіль — без змін і без помилок
        var items = await _f.InTenantAsync(db => db.StockItems.CountAsync());
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            await db.RunAsTenantAsync(_f.TenantId, () => scope.ServiceProvider.GetRequiredService<DemoReferenceSeeder>().SeedAsync());
        }
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            await db.RunAsTenantAsync(_f.TenantId, () => scope.ServiceProvider.GetRequiredService<DemoAnalyticsSeeder>().SeedAsync());
        }
        Assert.Equal(items, await _f.InTenantAsync(db => db.StockItems.CountAsync()));
    }
}
