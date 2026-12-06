// WP-1: нічна прокрутка стенду вперед (POST /stand-console/automation/roll-forward) — додає історію за пропущені доби і сьогоднішній день
// через сервіси продукту, відновлює ранкові інваріанти, не працює під час заморозки (запис відео) і паралельно з іншим прогоном,
// повторний прогін нічого не змінює. Демо-організації: ХОКЛ (профіль HOKL) і «МедЛінк КДЛ» (COMMERCIAL_LAB).
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LabConnector.Emulator;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Stand;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

/// <summary>Стенд ХОКЛ + КДЛ з ключем автоматики; КДЛ додається до переліку організацій після засіву (її ідентифікатор випадковий).</summary>
public sealed class StandApiFactory : HoklApiFactory
{
    public const string Key = "test-stand-automation-key-0123456789";

    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => base.ExtraSettings.Concat(new Dictionary<string, string?>
    {
        ["Lab:StandConsole:AutomationKey"] = Key,
        ["Lab:StandConsole:RollForward:LookbackDays"] = "5",
        ["Lab:StandConsole:RollForward:MaxGapDaysPerRun"] = "5",
        ["Lab:StandConsole:RollForward:NightMinCommercial"] = "2",
        ["Lab:StandConsole:RollForward:Tenants:0:Id"] = HoklDemoSeeder.DefaultTenantId,
        ["Lab:StandConsole:RollForward:Tenants:0:Profile"] = StandProfiles.Hokl,
        ["Lab:StandConsole:RollForward:Tenants:0:OrdersPerDay"] = "60"
    });

    private bool _kdlConfigured;

    public IConfiguration Config => Services.GetRequiredService<IConfiguration>();

    /// <summary>Додати демо-КДЛ до переліку організацій стенду (малий обсяг доби).</summary>
    public void ConfigureKdl()
    {
        if (_kdlConfigured) return;
        Config["Lab:StandConsole:RollForward:Tenants:1:Id"] = TenantId;
        Config["Lab:StandConsole:RollForward:Tenants:1:Profile"] = StandProfiles.CommercialLab;
        Config["Lab:StandConsole:RollForward:Tenants:1:OrdersPerDay"] = "8";
        _kdlConfigured = true;
    }

    public HttpClient Automation(string? key = Key)
    {
        var c = CreateClient();
        if (key != null) c.DefaultRequestHeaders.Add(StandOptions.AutomationHeader, key);
        return c;
    }

    public async Task<T> InTenantAsync<T>(string tenantId, Func<LisDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, () => action(db));
    }
}

[CollectionDefinition("stand")]
public class StandCollection : ICollectionFixture<StandApiFactory> { }

[Collection("stand")]
public class StandRollForwardTests
{
    private const string Base = "/api/v1/lab";
    private readonly StandApiFactory _f;
    public StandRollForwardTests(StandApiFactory f) { _f = f; _f.ConfigureKdl(); }

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private Task<HttpResponseMessage> RollAsync(bool dryRun = false) => _f.Automation().PostAsync($"{Base}/stand-console/automation/roll-forward?dryRun={dryRun.ToString().ToLowerInvariant()}", null);

    private static JsonNode Tenant(JsonNode report, string profile) => report["tenants"]!.AsArray().Single(t => (string?)t!["profile"] == profile)!;

    private static string Describe(JsonNode tenant) => string.Join("; ", tenant["invariants"]!.AsArray()
        .Select(i => $"{i!["code"]}: ok={i["ok"]} actual={i["actual"]} expected={i["expected"]} repaired={i["repaired"]} err={i["error"]}"));

    // ------------------------------------------------------------------ прокрутка й ідемпотентність

    [Fact]
    public async Task Roll_forward_fills_history_repairs_invariants_and_second_run_changes_nothing()
    {
        // як на стенді КДЛ: зміна каси відкрита кілька діб тому і так і не закрита
        var staleShift = await StaleShiftAsync();

        var first = await Json(await RollAsync());
        Assert.False((bool)first["dryRun"]!);
        Assert.Equal(2, first["tenants"]!.AsArray().Count);
        foreach (var profile in new[] { StandProfiles.Hokl, StandProfiles.CommercialLab })
        {
            var t = Tenant(first, profile);
            Assert.True((string?)t["error"] == null, profile + ": " + t["error"]);
            Assert.NotEqual(StandRunStatuses.Failed, (string?)t["status"]);
            var red = t["red"]!.AsArray().Select(x => (string)x!).ToList();
            foreach (var core in new[] { "DATE-BOMBS", "ORD-STALE", "ORD-HISTORY", "ORD-TODAY", "QC-LOTS", "LOT-EXP", "KPI" })
                Assert.True(!red.Contains(core), $"{profile}: червоний {core} — {Describe(t)}");
            Assert.True(t["invariants"]!.AsArray().All(i => (string?)i!["error"] == null), profile + ": " + Describe(t));
        }
        Assert.True((int)Tenant(first, StandProfiles.CommercialLab)["daysFilled"]! > 0, "КДЛ: історію не дозаповнено — " + Describe(Tenant(first, StandProfiles.CommercialLab)));

        // забір і прийом пробірок КДЛ виконує «Робот стенду» зі своїми правами (виклик автоматики анонімний): минулі доби без незабраних пробірок
        var robot = StandRobot.EmployeeId(_f.TenantId);
        var dayAgo = DateTime.UtcNow.AddDays(-1);
        var pending = await _f.InTenantAsync(_f.TenantId, db => db.Samples.AsNoTracking()
            .CountAsync(s => s.Order!.CreatedBy == robot && s.Status == SampleStatuses.Pending && s.Order.Status != OrderStatuses.Cancelled && s.Order.OrderDatetime < dayAgo));
        Assert.Equal(0, pending);

        // зміна каси, відкрита кілька діб тому, закрита сервісом каси з Z-звітом на кінець своєї доби
        if (staleShift != null)
        {
            var shift = await _f.InTenantAsync(_f.TenantId, db => db.CashShifts.AsNoTracking().FirstAsync(s => s.Id == staleShift));
            Assert.Equal(CashShiftStatuses.Closed, shift.Status);
            Assert.NotNull(shift.ClosedAt);
            Assert.NotNull(shift.ZReportJson);
            Assert.True(shift.ClosedAt <= DateTime.UtcNow.AddMinutes(1));
        }

        // жодного замовлення в майбутньому, доби історії заповнені
        foreach (var tenantId in new[] { HoklDemoSeeder.DefaultTenantId, _f.TenantId })
        {
            var future = await _f.InTenantAsync(tenantId, db => db.Orders.AsNoTracking().CountAsync(o => o.OrderDatetime > DateTime.UtcNow.AddMinutes(2)));
            Assert.Equal(0, future);
        }

        // журнал прогонів
        var runId = (string)first["runId"]!;
        var runs = await _f.InTenantAsync(_f.TenantId, db => db.StandRuns.AsNoTracking().Where(r => r.RunId == runId).ToListAsync());
        var run = Assert.Single(runs);
        Assert.Equal(StandRunTriggers.Automation, run.Trigger);
        Assert.NotNull(run.FinishedAt);

        // повторний прогін тієї ж ночі нічого не додає
        var second = await Json(await RollAsync());
        foreach (var t in second["tenants"]!.AsArray())
        {
            Assert.True((int)t!["ordersAdded"]! == 0, $"{t["profile"]}: повтор додав замовлення — {Describe(t)}");
            Assert.Equal(0, (int)t["daysFilled"]!);
        }
    }

    [Fact]
    public async Task Dry_run_reports_without_writing_orders()
    {
        var before = await _f.InTenantAsync(_f.TenantId, db => db.Orders.AsNoTracking().CountAsync());
        var report = await Json(await RollAsync(dryRun: true));
        Assert.True((bool)report["dryRun"]!);
        Assert.All(report["tenants"]!.AsArray(), t => Assert.Equal(StandRunStatuses.DryRun, (string?)t!["status"]));
        Assert.Equal(before, await _f.InTenantAsync(_f.TenantId, db => db.Orders.AsNoTracking().CountAsync()));
    }

    // ------------------------------------------------------------------ заморозка, блокування, ключ

    [Fact]
    public async Task Freeze_blocks_roll_forward_until_cleared()
    {
        var c = _f.Automation();
        var frozen = await Json(await c.PostAsJsonAsync($"{Base}/stand-console/automation/freeze", new { hours = 2, reason = "Запис ролика ХОКЛ" }));
        try
        {
            Assert.True((bool)frozen["active"]!);
            Assert.Equal("Запис ролика ХОКЛ", (string?)frozen["reason"]);
            var r = await RollAsync();
            Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
            Assert.Contains(StandFreezeService.FrozenCode, await r.Content.ReadAsStringAsync());
            var status = await Json(await c.GetAsync($"{Base}/stand-console/automation/status"));
            Assert.True((bool)status["freeze"]!["active"]!);
        }
        finally
        {
            var cleared = await Json(await c.DeleteAsync($"{Base}/stand-console/automation/freeze"));
            Assert.False((bool)cleared["active"]!);
        }
        Assert.Equal(HttpStatusCode.OK, (await RollAsync(dryRun: true)).StatusCode);
    }

    [Fact]
    public async Task Freeze_longer_than_maximum_is_capped()
    {
        var c = _f.Automation();
        try
        {
            var f = await Json(await c.PostAsJsonAsync($"{Base}/stand-console/automation/freeze", new { hours = 1000 }));
            var until = (DateTime)f["until"]!;
            Assert.True(until <= DateTime.UtcNow.AddHours(72).AddMinutes(1), "заморозка до " + until);
        }
        finally { await c.DeleteAsync($"{Base}/stand-console/automation/freeze"); }
    }

    [Fact]
    public async Task Concurrent_run_is_rejected()
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await using (var held = await StandRunLock.TryAcquireAsync(db))
        {
            Assert.NotNull(held);
            var r = await RollAsync(dryRun: true);
            Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
            Assert.Contains("STAND_RUN_IN_PROGRESS", await r.Content.ReadAsStringAsync());
            // «Скинути»/«Підготувати» з пульта теж чекають кінця прогону
            var prepare = await (await _f.HoklAsync("admin")).PostAsync($"{Base}/stand-console/prepare", null);
            Assert.Equal(HttpStatusCode.Conflict, prepare.StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await RollAsync(dryRun: true)).StatusCode);
    }

    [Fact]
    public async Task Automation_key_is_required_and_routes_vanish_without_it()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _f.Automation(key: null).GetAsync($"{Base}/stand-console/automation/freshness")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _f.Automation(key: "wrong").PostAsync($"{Base}/stand-console/automation/roll-forward?dryRun=true", null)).StatusCode);
        Assert.True(StandAutomationKeyFilter.KeyMatches(StandApiFactory.Key, " " + StandApiFactory.Key + " "));
        Assert.False(StandAutomationKeyFilter.KeyMatches(StandApiFactory.Key, StandApiFactory.Key + "x"));
        Assert.False(StandAutomationKeyFilter.KeyMatches(null, StandApiFactory.Key));

        // без ключа в конфігурації маршрутів автоматики немає
        _f.Config["Lab:StandConsole:AutomationKey"] = "";
        try
        {
            Assert.Equal(HttpStatusCode.NotFound, (await _f.Automation().GetAsync($"{Base}/stand-console/automation/freshness")).StatusCode);
        }
        finally { _f.Config["Lab:StandConsole:AutomationKey"] = StandApiFactory.Key; }
    }

    // ------------------------------------------------------------------ пульт

    [Fact]
    public async Task Console_shows_freshness_of_current_organization()
    {
        var admin = await _f.HoklAsync("admin");
        var fresh = await Json(await admin.GetAsync($"{Base}/stand-console/freshness"));
        Assert.Equal(StandProfiles.Hokl, (string?)fresh["tenant"]!["profile"]);
        var codes = fresh["tenant"]!["invariants"]!.AsArray().Select(i => (string)i!["code"]!).ToList();
        Assert.Contains("ORD-HISTORY", codes);
        Assert.Contains("CRIT", codes);
        Assert.Contains("DUTY", codes);
        Assert.DoesNotContain("CASH", codes); // ХОКЛ без каси
        Assert.False((bool)fresh["freeze"]!["active"]!);

        var status = await Json(await admin.GetAsync($"{Base}/stand-console/status"));
        Assert.Equal(StandProfiles.Hokl, (string?)status["standProfile"]);
        Assert.NotNull(status["freeze"]);

        // технік не має права пульта
        var tech = await _f.HoklAsync("tech1");
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync($"{Base}/stand-console/freshness")).StatusCode);
    }

    [Fact]
    public async Task Console_roll_forward_runs_for_current_organization_and_logs_run()
    {
        var admin = await _f.HoklAsync("admin");
        var report = await Json(await admin.PostAsync($"{Base}/stand-console/roll-forward?dryRun=true", null));
        var t = Assert.Single(report["tenants"]!.AsArray());
        Assert.Equal(HoklDemoSeeder.DefaultTenantId, (string?)t!["tenantId"]);
        var runId = (string)report["runId"]!;
        var run = await _f.InHoklAsync(async (_, db) => await db.StandRuns.AsNoTracking().FirstOrDefaultAsync(r => r.RunId == runId));
        Assert.NotNull(run);
        Assert.Equal(StandRunTriggers.Console, run!.Trigger);
        Assert.Equal(StandRunStatuses.DryRun, run.Status);
    }

    // ------------------------------------------------------------------ узгодженість з емуляторами

    [Fact]
    public void Qc_lots_match_emulator_device_profiles()
    {
        var emulator = DeviceProfiles.All.SelectMany(p => p.QcLevels.Select(l => (p.TypeCode, l.Lot, l.Targets))).ToList();
        Assert.Equal(emulator.Count, StandQcLots.All.Length);
        foreach (var (type, lot, targets) in emulator)
        {
            var mine = Assert.Single(StandQcLots.All, l => l.Lot == lot);
            Assert.Equal(type, mine.TypeCode);
            Assert.Equal(targets.Count, mine.Targets.Count);
            foreach (var (code, t) in targets)
            {
                Assert.True(mine.Targets.TryGetValue(code, out var m), $"{lot}: немає каналу {code}");
                Assert.Equal(t.Mean, m.Mean, 6);
                Assert.Equal(t.Sd, m.Sd, 6);
            }
        }
    }

    // ------------------------------------------------------------------ QC-LOTS: без дублів лотів і цілей (стенд ХОКЛ, 06.12)

    [Fact]
    public void Emulator_served_analyzer_is_connector_tcp_on_loopback()
    {
        Assert.True(QcLotsInvariant.ServedByEmulator(new LabAnalyzer { ConnectorId = "c", ConnectionMode = "TCP", TcpHost = "127.0.0.1" }));
        Assert.True(QcLotsInvariant.ServedByEmulator(new LabAnalyzer { ConnectorId = "c", ConnectionMode = "TCP", TcpHost = "localhost" }));
        Assert.False(QcLotsInvariant.ServedByEmulator(new LabAnalyzer { ConnectorId = null, ConnectionMode = "TCP", TcpHost = "127.0.0.1" }));
        Assert.False(QcLotsInvariant.ServedByEmulator(new LabAnalyzer { ConnectorId = "c", ConnectionMode = "TCP", TcpHost = "192.168.1.102" }));
        Assert.False(QcLotsInvariant.ServedByEmulator(new LabAnalyzer { ConnectorId = "c", ConnectionMode = "TCP", TcpHost = "0.0.0.0" }));
        Assert.False(QcLotsInvariant.ServedByEmulator(new LabAnalyzer { ConnectorId = "c", ConnectionMode = "COM", TcpHost = "127.0.0.1" }));
    }

    [Fact]
    public async Task Qc_lots_go_only_to_emulator_analyzer_without_own_lot_and_rerun_adds_no_duplicates()
    {
        var robot = StandRobot.EmployeeId(HoklDemoSeeder.DefaultTenantId);
        var sfx = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        // EMU — емулятор, своїх лотів немає; OWN — емулятор, власний чинний лот з історією і порожній лот робота; OTHER — не емулятор, порожній лот робота
        var (emu, own, other, ownLot, robotOnOwn, robotOnOther) = await _f.InHoklAsync(async (_, db) =>
        {
            var type = await db.AnalyzerTypes.AsNoTracking().FirstAsync(t => t.Code == "SYSMEXXN");
            var connector = await db.Connectors.AsNoTracking().OrderBy(c => c.Name).Select(c => c.Id).FirstAsync();
            var hema = await db.Analyzers.AsNoTracking().Include(a => a.ParameterMap).FirstAsync(a => a.Code == "OKL-HEMA");
            LabAnalyzer New(string code, bool served)
            {
                var a = new LabAnalyzer
                {
                    Code = $"{code}-{sfx}", Name = "Sysmex XN (тест QC-LOTS)", AnalyzerTypeId = type.Id, ConnectionMode = "TCP", IsActive = true,
                    ConnectorId = served ? connector : null, TcpHost = served ? "127.0.0.1" : "10.0.0.15", TcpPort = 47111
                };
                foreach (var m in hema.ParameterMap)
                    a.ParameterMap.Add(new LabAnalyzerParameterMap { AnalyzerId = a.Id, AnalyzerCode = m.AnalyzerCode, TestCode = m.TestCode, Factor = 1, IsEnabled = true });
                db.Analyzers.Add(a);
                return a;
            }
            var e = New("T-XN-EMU", true); var o = New("T-XN-OWN", true); var x = New("T-XN-OTHER", false);
            var lab = new LabQcMaterial { AnalyzerId = o.Id, Name = "Контроль лабораторії", Level = "LEVEL_2_NORMAL", LotNumber = "LAB-" + sfx, ExpiryDate = DateTime.UtcNow.Date.AddMonths(6), IsActive = true };
            lab.Targets.Add(new LabQcTarget { QcMaterialId = lab.Id, TestCode = "WBC", TargetMean = 7, TargetSd = 0.3 });
            db.QcMaterials.Add(lab);
            db.QcResults.Add(new LabQcResult { QcMaterialId = lab.Id, AnalyzerId = o.Id, TestCode = "WBC", MeasuredValue = 7.1, TargetMean = 7, TargetSd = 0.3, ZScore = 0.33, RunAt = DateTime.UtcNow.AddHours(-2) });
            LabQcMaterial RobotLot(LabAnalyzer a, string lot)
            {
                var m = new LabQcMaterial { AnalyzerId = a.Id, Name = "Контроль (робот)", Level = "LEVEL_1_LOW", LotNumber = lot, ExpiryDate = DateTime.UtcNow.Date.AddMonths(12), IsActive = true, CreatedBy = robot };
                m.Targets.Add(new LabQcTarget { QcMaterialId = m.Id, TestCode = "WBC", TargetMean = 2.9, TargetSd = 0.12 });
                db.QcMaterials.Add(m);
                return m;
            }
            var r1 = RobotLot(o, "XN1-24091");
            var r2 = RobotLot(x, "XN2-24092");
            await db.SaveChangesAsync();
            return (e.Id, o.Id, x.Id, lab.Id, r1.Id, r2.Id);
        });

        var first = await QcLotsAsync();
        Assert.False(first.Before.Ok);
        Assert.True(first.After.Ok, first.After.Actual);
        Assert.True(first.Changes >= 4, first.Before.Actual); // 2 лоти на EMU + 2 деактивації

        var builtIn = StandQcLots.All.Where(l => l.TypeCode == "SYSMEXXN").Select(l => l.Lot).ToList();
        async Task<List<LabQcMaterial>> MaterialsAsync(string analyzerId) =>
            await _f.InHoklAsync(async (_, db) => await db.QcMaterials.AsNoTracking().Include(m => m.Targets).Where(m => m.AnalyzerId == analyzerId).ToListAsync());

        // EMU: по одному лоту кожного рівня, по одній цілі на тест
        var emuLots = await MaterialsAsync(emu);
        foreach (var lot in builtIn)
        {
            var m = Assert.Single(emuLots, x => x.LotNumber == lot);
            Assert.True(m.IsActive);
            Assert.NotEmpty(m.Targets);
            Assert.Equal(m.Targets.Count, m.Targets.Select(t => t.TestCode.ToUpperInvariant()).Distinct().Count());
        }
        // OWN: вбудовані лоти не створено, порожній лот робота деактивовано (не видалено), власний лот не зачеплено
        var ownLots = await MaterialsAsync(own);
        Assert.DoesNotContain(ownLots, m => builtIn.Contains(m.LotNumber) && m.IsActive);
        var deactivated = Assert.Single(ownLots, m => m.Id == robotOnOwn);
        Assert.False(deactivated.IsActive);
        Assert.NotEqual(RecordStates.Deleted, deactivated.RecordState);
        Assert.True(Assert.Single(ownLots, m => m.Id == ownLot).IsActive);
        // OTHER (не емулятор): нічого нового, лот робота деактивовано
        var otherLots = await MaterialsAsync(other);
        Assert.False(Assert.Single(otherLots).IsActive);
        // жоден прилад типу без емулятора не отримав активних лотів робота
        var strayRobotLots = await _f.InHoklAsync(async (_, db) => await db.QcMaterials.AsNoTracking()
            .CountAsync(m => m.IsActive && m.CreatedBy == robot && builtIn.Contains(m.LotNumber) && m.AnalyzerId != emu && m.RecordState != RecordStates.Deleted));
        Assert.Equal(0, strayRobotLots);
        // деактивації в аудиті
        var audited = await _f.InHoklAsync(async (_, db) => await db.AuditLog.AsNoTracking()
            .CountAsync(l => l.Action == "DEACTIVATE" && l.Entity == "lab_qc_material" && (l.EntityId == robotOnOwn || l.EntityId == robotOnOther)));
        Assert.Equal(2, audited);

        // повторний прогін: нічого не змінює
        var second = await QcLotsAsync();
        Assert.True(second.Before.Ok, second.Before.Actual);
        Assert.Equal(0, second.Changes);
        var emuAgain = await MaterialsAsync(emu);
        Assert.Equal(emuLots.Count, emuAgain.Count);
        Assert.Equal(emuLots.Sum(m => m.Targets.Count), emuAgain.Sum(m => m.Targets.Count));

        // прострочений лот поновлюється тим самим записом без дублів цілей; повторна копія лоту робота деактивується
        var xn1 = emuAgain.Single(m => m.LotNumber == builtIn[0]);
        var copy = await _f.InHoklAsync(async (_, db) =>
        {
            var m = await db.QcMaterials.FirstAsync(x => x.Id == xn1.Id);
            m.ExpiryDate = DateTime.UtcNow.Date.AddDays(-1);
            var dup = new LabQcMaterial { AnalyzerId = emu, Name = "Повтор (робот)", Level = m.Level, LotNumber = m.LotNumber, ExpiryDate = DateTime.UtcNow.Date.AddMonths(12), IsActive = true, CreatedBy = robot };
            dup.Targets.Add(new LabQcTarget { QcMaterialId = dup.Id, TestCode = "WBC", TargetMean = 2.9, TargetSd = 0.12 });
            db.QcMaterials.Add(dup);
            await db.SaveChangesAsync();
            return dup.Id;
        });
        var third = await QcLotsAsync();
        Assert.False(third.Before.Ok);
        Assert.True(third.After.Ok, third.After.Actual);
        var emuFinal = await MaterialsAsync(emu);
        var renewed = emuFinal.Single(m => m.Id == xn1.Id);
        Assert.True(renewed.IsActive);
        Assert.True(renewed.ExpiryDate > DateTime.UtcNow.Date.AddDays(14));
        Assert.Equal(xn1.Targets.Count, renewed.Targets.Count);
        Assert.False(emuFinal.Single(m => m.Id == copy).IsActive);
        Assert.Single(emuFinal, m => m.LotNumber == builtIn[0] && m.IsActive);

        // цілі ідемпотентні за кодом тесту: повтор коду (в іншому регістрі) в запиті оновлює наявну ціль
        var code = renewed.Targets[0].TestCode;
        var count = await _f.InHoklAsync(async (sp, db) =>
        {
            await StandRobot.ActAsync(db, sp.GetRequiredService<ICurrentEmployee>());
            var updated = await sp.GetRequiredService<QcService>().UpdateMaterialAsync(renewed.Id, new QcMaterialRequest
            {
                Level = renewed.Level, ExpiryDate = renewed.ExpiryDate, OpenStabilityDays = renewed.OpenStabilityDays, IsActive = true,
                Targets = { new QcTargetRequest { TestCode = code.ToLowerInvariant(), TargetMean = 3.0, TargetSd = 0.1 }, new QcTargetRequest { TestCode = code, TargetMean = 3.1, TargetSd = 0.1 } }
            });
            return updated.Targets.Count(t => t.TestCode.Equals(code, StringComparison.OrdinalIgnoreCase));
        });
        Assert.Equal(1, count);
    }

    /// <summary>Перевірка й ремонт QC-LOTS в організації ХОКЛ від імені «Робота стенду», як у прокрутці.</summary>
    private Task<(StandCheck Before, int Changes, StandCheck After)> QcLotsAsync() => _f.InHoklAsync(async (sp, db) =>
    {
        var robot = await StandRobot.ActAsync(db, sp.GetRequiredService<ICurrentEmployee>());
        var ctx = new StandRunContext
        {
            Db = db, Services = sp, Tenant = new StandTenant(HoklDemoSeeder.DefaultTenantId, StandProfiles.Hokl, 60), Options = StandOptions.From(_f.Config),
            Now = DateTime.UtcNow, RobotId = robot
        };
        var inv = new QcLotsInvariant();
        var before = await inv.CheckAsync(ctx);
        var changes = before.Ok ? 0 : await ctx.InTxAsync(() => inv.RepairAsync(ctx));
        db.ChangeTracker.Clear();
        return (before, changes, await inv.CheckAsync(ctx));
    });

    [Fact]
    public void Expected_volume_follows_profile_and_weekends()
    {
        var monday = new DateTime(2026, 12, 7);
        var sunday = new DateTime(2026, 12, 6);
        Assert.True(StandProfiles.Expected(StandProfiles.CommercialLab, 100, sunday, sunday.AddDays(1)) < StandProfiles.Expected(StandProfiles.CommercialLab, 100, monday, monday.AddDays(1)));
        Assert.True(StandProfiles.Expected(StandProfiles.Hokl, 100, monday, monday.AddHours(6)) < StandProfiles.Expected(StandProfiles.Hokl, 100, monday, monday.AddDays(1)));
        Assert.Equal(StandOptions.Seed("t", monday, "x"), StandOptions.Seed("t", monday, "x"));
        Assert.NotEqual(StandOptions.Seed("t", monday, "x"), StandOptions.Seed("t", sunday, "x"));
    }

    /// <summary>Відкрита зміна КДЛ «з позавчора»: наявна відкрита або відкрита сервісом каси, з датою відкриття на 3 доби раніше.</summary>
    private async Task<string?> StaleShiftAsync() => await _f.InTenantAsync(_f.TenantId, async db =>
    {
        var desk = await CashInvariant.DeskAsync(db);
        if (desk == null) return null;
        var shift = await db.CashShifts.FirstOrDefaultAsync(s => s.Status == CashShiftStatuses.Open);
        if (shift == null)
        {
            var r = await _f.As(DemoDataSeeder.Admin).PostAsJsonAsync($"{Base}/cash/registers/{desk.Id}/shifts", new { openingCash = 300 });
            Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
            shift = await db.CashShifts.FirstAsync(s => s.Status == CashShiftStatuses.Open);
        }
        shift.OpenedAt = DateTime.UtcNow.AddDays(-3);
        await db.SaveChangesAsync();
        return shift.Id;
    });
}
