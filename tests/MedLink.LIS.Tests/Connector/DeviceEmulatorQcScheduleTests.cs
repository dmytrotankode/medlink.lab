// Емулятори приладів стенду (ПР-10): контроль якості за розкладом лотами з ЛІС, один навмисний провал Вестгарда на добу,
// файл команд, розрахункові індекси гематології (MCV/MCH/MCHC) не надсилаються; API коннектора connector/qc/materials.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LabConnector.Emulator;
using MedLink.LIS.Core.Contracts;
using MedLink.LIS.Tests.Api;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static MedLink.LIS.Tests.Api.ConnectorTestLab;

namespace MedLink.LIS.Tests.Connector;

public class DeviceEmulatorQcScheduleTests
{
    private static readonly TimeZoneInfo Kyiv = QcSchedule.ResolveZone("Europe/Kyiv");

    private static DeviceEmulator Emulator(DeviceProfile profile, bool sendDerived = false) =>
        new(new DeviceEmulatorOptions { Profile = profile, SendDerived = sendDerived, Seed = 7 }, NullLogger.Instance);

    [Fact]
    public void Schedule_parses_slots_and_rota_and_finds_next_slot_in_lab_time()
    {
        Assert.True(QcSchedule.TryParseSlots("13:40, 07:40", out var slots));
        Assert.Equal(new[] { new TimeSpan(7, 40, 0), new TimeSpan(13, 40, 0) }, slots);
        Assert.False(QcSchedule.TryParseSlots("25:00", out _));
        Assert.False(QcSchedule.TryParseSlots("", out _));
        Assert.True(QcSchedule.TryParseRota("1/3", out var index, out var every));
        Assert.Equal((1, 3), (index, every));
        Assert.False(QcSchedule.TryParseRota("3/3", out _, out _));

        var s = new QcSchedule(slots, Kyiv);
        // 05.12.2026 06:00 UTC = 08:00 за Києвом → наступний слот 13:40 (11:40 UTC), після нього — 07:40 наступної доби
        var next = s.NextAfter(new DateTime(2026, 12, 5, 6, 0, 0, DateTimeKind.Utc));
        Assert.Equal(new DateTime(2026, 12, 5, 11, 40, 0, DateTimeKind.Utc), next);
        Assert.Equal(1, s.SlotIndex(next));
        Assert.Equal(new DateTime(2026, 12, 6, 5, 40, 0, DateTimeKind.Utc), s.NextAfter(next));
    }

    [Fact]
    public void Fail_rota_gives_each_device_one_failed_run_on_its_own_days()
    {
        Assert.True(QcSchedule.TryParseSlots("07:40,13:40", out var slots));
        var devices = Enumerable.Range(0, 3).Select(i => new QcSchedule(slots, Kyiv, failIndex: i, failEvery: 3, failSlot: 0)).ToList();
        var day = new DateTime(2026, 12, 5, 5, 40, 0, DateTimeKind.Utc);
        for (var d = 0; d < 6; d++)
        {
            var morning = day.AddDays(d);
            var afternoon = morning.AddHours(6);
            // щодня рівно один прилад має провал, і лише в ранковому слоті
            Assert.Equal(1, devices.Count(x => x.IsFailRun(morning)));
            Assert.Equal(0, devices.Count(x => x.IsFailRun(afternoon)));
        }
        Assert.False(new QcSchedule(slots, Kyiv).IsFailDay(day));
    }

    [Fact]
    public void Qc_readings_stay_within_limits_and_the_failed_run_breaks_1_3s_on_one_code()
    {
        var level = new QcLevelSpec("HM1-26111", new Dictionary<string, (double Mean, double Sd)> { ["WBC"] = (7.5, 0.3), ["HGB"] = (130, 3), ["PLT"] = (250, 12) });
        var emu = Emulator(DeviceProfiles.SysmexXn);
        for (var day = 0L; day < 30; day++)
        {
            foreach (var r in emu.BuildQcReadings(level, fail: false, day))
            {
                var (mean, sd) = level.Targets[r.Code];
                Assert.InRange(Math.Abs(double.Parse(r.Value, System.Globalization.CultureInfo.InvariantCulture) - mean) / sd, 0, DeviceEmulator.NormalZLimit + 0.05);
                Assert.Equal("N", r.Flag);
            }
            var failed = emu.BuildQcReadings(level, fail: true, day);
            var off = failed.Where(r => Math.Abs(double.Parse(r.Value, System.Globalization.CultureInfo.InvariantCulture) - level.Targets[r.Code].Mean) / level.Targets[r.Code].Sd > 3).ToList();
            var bad = Assert.Single(off);
            Assert.Equal(day % 2 == 0 ? "H" : "L", bad.Flag);
        }
    }

    [Fact]
    public void Hematology_order_omits_calculated_indices_and_keeps_red_cell_values_coherent()
    {
        var codes = new[] { "WBC", "RBC", "HGB", "HCT", "MCV", "MCH", "MCHC", "PLT" };
        var emu = Emulator(DeviceProfiles.SysmexXn);
        for (var i = 0; i < 20; i++)
        {
            var readings = emu.MeasureOrder(codes).ToDictionary(r => r.Code, r => double.Parse(r.Value, System.Globalization.CultureInfo.InvariantCulture));
            Assert.DoesNotContain("MCV", readings.Keys);
            Assert.DoesNotContain("MCH", readings.Keys);
            Assert.DoesNotContain("MCHC", readings.Keys);
            // індекси, які розрахує ЛІС, правдоподібні
            var mcv = readings["HCT"] * 10 / readings["RBC"];
            var mchc = readings["HGB"] / readings["HCT"] * 100;
            Assert.InRange(mcv, 65, 100);
            Assert.InRange(mchc, 300, 360);
        }
        var real = Emulator(DeviceProfiles.SysmexXn, sendDerived: true).MeasureOrder(codes).Select(r => r.Code).ToList();
        Assert.Contains("MCV", real);
        Assert.Contains("MCHC", real);
        // біохімія не має розрахункових каналів — замовлення без змін
        Assert.Equal(2, Emulator(DeviceProfiles.MindrayBs).MeasureOrder(new[] { "GLU", "ALT" }).Count);
    }

    [Fact]
    public void Control_file_commands_switch_offline_qc_and_sample_errors()
    {
        var emu = Emulator(DeviceProfiles.CoagCa600);
        Assert.NotNull(emu.ApplyCommand("offline 5"));
        Assert.InRange((emu.OfflineUntil - DateTime.UtcNow).TotalMinutes, 4.5, 5.1);
        Assert.NotNull(emu.ApplyCommand("online"));
        Assert.True(emu.OfflineUntil < DateTime.UtcNow);
        Assert.NotNull(emu.ApplyCommand("OFFLINE"));
        Assert.InRange((emu.OfflineUntil - DateTime.UtcNow).TotalMinutes, 9.5, 10.1);
        Assert.NotNull(emu.ApplyCommand("qc-now"));
        Assert.NotNull(emu.ApplyCommand("qc-fail"));
        Assert.NotNull(emu.ApplyCommand("sample-error 2"));
        Assert.NotNull(emu.ApplyCommand("status-error Тиск"));
        Assert.Null(emu.ApplyCommand("# коментар"));
        Assert.Null(emu.ApplyCommand(""));
        Assert.Null(emu.ApplyCommand("format c:"));
    }

    [Fact]
    public void Lis_materials_become_qc_levels_by_device_channel()
    {
        var levels = DeviceEmulatorCommand.ToQcLevels(new[]
        {
            new AnalyzerQcMaterialDto { Lot = "HM1-26111", Level = "LEVEL_1_LOW", Name = "Рівень 1", Targets = new List<AnalyzerQcTargetDto>
            {
                new() { AnalyzerCode = "WBC", TestCode = "CBC_WBC", Mean = 3.1, Sd = 0.2 },
                new() { AnalyzerCode = "HGB", TestCode = "CBC_HGB", Mean = 80, Sd = 0 }
            } },
            new AnalyzerQcMaterialDto { Lot = "EMPTY", Level = "LEVEL_2_NORMAL", Name = "Без цілей", Targets = new List<AnalyzerQcTargetDto>() }
        });
        var level = Assert.Single(levels);
        Assert.Equal("HM1-26111", level.Lot);
        Assert.Equal(new[] { "WBC" }, level.Targets.Keys);
        Assert.Equal((3.1, 0.2), level.Targets["wbc"]);
    }
}

/// <summary>API коннектора: активні лоти ВКЯ приладу з цілями в одиницях приладу.</summary>
[Collection("api")]
public class ConnectorQcMaterialsApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public ConnectorQcMaterialsApiTests(LisApiFactory f) => _f = f;

    [Fact]
    public async Task Connector_gets_active_lots_with_targets_converted_to_device_units()
    {
        var lab = await ConnectorTestLab.CreateAsync(_f);
        var code = await lab.NewTestAsync("QE");
        var unmapped = await lab.NewTestAsync("QU");
        var analyzerId = await lab.NewAnalyzerAsync("MINDRAY240", ("GLU", code, 2.0));
        var lot = "EMU-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        await Json(await lab.Admin.PostAsJsonAsync($"{Base}/qc/materials", new
        {
            analyzerId, name = "Контроль норма", level = "LEVEL_2_NORMAL", lotNumber = lot, expiryDate = DateTime.UtcNow.AddMonths(6),
            targets = new[] { new { testCode = code, targetMean = 10.0, targetSd = 0.4 }, new { testCode = unmapped, targetMean = 5.0, targetSd = 0.2 } }
        }));
        var expired = await Json(await lab.Admin.PostAsJsonAsync($"{Base}/qc/materials", new
        {
            analyzerId, name = "Контроль старий", level = "LEVEL_1_LOW", lotNumber = lot + "-OLD", expiryDate = DateTime.UtcNow.AddMonths(3),
            targets = new[] { new { testCode = code, targetMean = 4.0, targetSd = 0.2 } }
        }));
        var expiredId = S(expired["id"]);
        await _f.Db(async db =>
        {
            var m = await db.QcMaterials.FirstAsync(x => x.Id == expiredId);
            m.ExpiryDate = DateTime.UtcNow.Date.AddDays(-1);
            return await db.SaveChangesAsync();
        }, lab.TenantId);

        var list = (await Json(await lab.Connector.GetAsync($"{Base}/connector/qc/materials?analyzerId={analyzerId}"))).AsArray();
        var material = Assert.Single(list)!;
        Assert.Equal(lot, S(material["lot"]));
        var target = Assert.Single(material["targets"]!.AsArray())!;
        Assert.Equal("GLU", S(target["analyzerCode"]));
        Assert.Equal(5.0, target["mean"]!.GetValue<double>(), 6);
        Assert.Equal(0.2, target["sd"]!.GetValue<double>(), 6);

        // інша інсталяція коннектора тієї ж організації не бачить лотів чужого приладу
        var other = await Json(await lab.Admin.PostAsJsonAsync($"{Base}/connectors", new { name = "Коннектор 2", pollIntervalSec = 30, heartbeatIntervalSec = 30 }));
        var registered = await Json(await _f.CreateClient().PostAsJsonAsync($"{Base}/connector/register", new { installKey = S(other["installKey"]), hostName = "PC-2", osDescription = "Windows 11", version = "4.0.0" }));
        var foreign = _f.CreateClient();
        foreign.DefaultRequestHeaders.Add("X-MedLink-ApiKey", S(registered["apiKey"]));
        Assert.Equal(HttpStatusCode.Unauthorized, (await foreign.GetAsync($"{Base}/connector/qc/materials?analyzerId={analyzerId}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await lab.Connector.GetAsync($"{Base}/connector/qc/materials")).StatusCode);
    }
}
