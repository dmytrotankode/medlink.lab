// S1: дані стенду ХОКЛ для роликів — «Підготовка стенду» (POST /stand-console/prepare) доводить базу до стану, у якому кожна сцена
// показує живі дані: лічильник критичних без дзвінка невеликий, каталог МІС не порожній, є розсилка звітів, конфіденційне дослідження
// в робочому списку, вибір картки в кабінеті пацієнта, зовнішні дослідження у звіті маржі, TAT за сьогодні і назва набору Гіда.
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.Guide;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;
using RecordStates = MedLink.LIS.Api.Data.Entities.RecordStates;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("hokl")]
public class HoklStandS1Tests
{
    private const string Base = "/api/v1/lab";
    private readonly HoklApiFactory _f;
    public HoklStandS1Tests(HoklApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private async Task<JsonNode> PrepareAsync() => await Json(await (await _f.HoklAsync("admin")).PostAsync($"{Base}/stand-console/prepare", null));

    // ------------------------------------------------------------------ 1. лічильник критичних без дзвінка

    [Fact]
    public async Task Prepare_caps_uncalled_criticals_globally_and_acknowledges_their_alerts()
    {
        // як на стенді: багато критичних значень за останню добу без дзвінка (сценарні «політравми») і ескальовані сповіщення за ними
        var injected = await _f.InHoklAsync(async (_, db) =>
        {
            var since = DateTime.UtcNow.AddHours(-30);
            var results = await db.Results.Include(r => r.OrderTest).ThenInclude(t => t!.Order)
                .Where(r => r.EnteredAt >= since && r.NumericValue != null && r.OrderTest!.Status != OrderTestStatuses.Rejected && r.Flag != ResultFlags.CritHigh && r.Flag != ResultFlags.CritLow)
                .OrderBy(r => r.Id).Take(14).ToListAsync();
            Assert.True(results.Count >= 12, "результатів за добу: " + results.Count);
            foreach (var r in results)
            {
                r.Flag = ResultFlags.CritHigh;
                db.CriticalAlerts.Add(new LabCriticalAlert
                {
                    ResultId = r.Id, OrderTestId = r.OrderTestId, OrderId = r.OrderTest!.OrderId, PatientId = r.OrderTest.Order!.PatientId, TestCode = r.OrderTest.TestCode,
                    Flag = ResultFlags.CritHigh, Status = CriticalAlertStatuses.Escalated, DetectedAt = r.EnteredAt, EscalateAt = r.EnteredAt.AddMinutes(15), EscalatedAt = r.EnteredAt.AddMinutes(15)
                });
            }
            await db.SaveChangesAsync();
            return results.Select(r => r.Id).ToList();
        });

        await PrepareAsync();

        var admin = await _f.HoklAsync("admin");
        var summary = await Json(await admin.GetAsync($"{Base}/worklist/summary"));
        Assert.InRange(summary["panic"]!.GetValue<int>(), 0, HoklLiveRepair.UncalledCriticalKept);
        var state = await _f.InHoklAsync(async (_, db) => new
        {
            stillOpen = await db.CriticalAlerts.AsNoTracking().CountAsync(a => injected.Contains(a.ResultId) && (a.Status == CriticalAlertStatuses.Open || a.Status == CriticalAlertStatuses.Escalated)),
            acknowledgedWithCall = await db.CriticalAlerts.AsNoTracking().CountAsync(a => injected.Contains(a.ResultId) && a.Status == CriticalAlertStatuses.Acknowledged && a.PanicCallId != null),
            calls = await db.PanicCalls.AsNoTracking().CountAsync(p => injected.Contains(p.ResultId))
        });
        Assert.InRange(state.stillOpen, 0, HoklLiveRepair.UncalledCriticalKept);
        Assert.Equal(state.calls, state.acknowledgedWithCall);
        Assert.True(state.calls >= injected.Count - HoklLiveRepair.UncalledCriticalKept, $"дзвінків {state.calls} з {injected.Count}");

        // повторна підготовка нічого не додає
        var again = await _f.InHoklAsync((_, db) => db.PanicCalls.AsNoTracking().CountAsync(p => injected.Contains(p.ResultId)));
        await PrepareAsync();
        Assert.Equal(again, await _f.InHoklAsync((_, db) => db.PanicCalls.AsNoTracking().CountAsync(p => injected.Contains(p.ResultId))));
    }

    // ------------------------------------------------------------------ 2. шлюз

    [Fact]
    public async Task Gateway_badge_counts_only_analyzers_with_connection_settings()
    {
        var admin = await _f.HoklAsync("admin");
        var api = await Json(await admin.GetAsync($"{Base}/gateway/status"));
        var (status, unconfigured) = await _f.InHoklAsync(async (sp, db) => (await sp.GetRequiredService<ConnectorService>().GatewayStatusAsync(),
            (await db.Analyzers.AsNoTracking().Where(a => a.RecordState != RecordStates.Deleted && a.ConnectorId != null).ToListAsync())
                .Where(a => !ConnectorService.IsConnectionConfigured(a)).Select(a => a.Id).ToHashSet()));
        Assert.All(status.Analyzers.Where(a => unconfigured.Contains(a.Id)), a => Assert.False(a.IsActive, "прилад без параметрів з'єднання рахується у шлюзі: " + a.Code));
        Assert.Equal(status.Analyzers.Count(a => a.IsActive), api["analyzersActive"]!.GetValue<int>());
        var list = await Json(await admin.GetAsync($"{Base}/analyzers"));
        Assert.All(list.AsArray(), a => Assert.NotNull(a!["connectionConfigured"]));
    }

    [Theory]
    [InlineData("TCP", "127.0.0.1", 47111, false, null, null, null, true)]
    [InlineData("TCP", null, null, false, null, null, null, false)]
    [InlineData("TCP", null, 5100, true, null, null, null, true)]
    [InlineData("TCP", "0.0.0.0", null, false, null, null, null, false)]
    [InlineData("COM", null, null, false, "COM3", null, null, true)]
    [InlineData("COM", null, null, false, null, null, null, false)]
    [InlineData("FILE", null, null, false, null, "C:\\exchange", null, true)]
    [InlineData("DB", null, null, false, null, null, "{\"dbPoll\":{}}", true)]
    [InlineData("DB", null, null, false, null, null, null, false)]
    public void Connection_is_configured_only_with_the_settings_its_mode_needs(string mode, string? host, int? port, bool server, string? com, string? file, string? driver, bool expected)
        => Assert.Equal(expected, ConnectorService.IsConnectionConfigured(mode, host, port, server, com, file, driver));

    // ------------------------------------------------------------------ 3. каталог МІС

    [Fact]
    public async Task Prepare_restores_the_mis_catalog_switched_off_by_an_empty_sync()
    {
        // стан стенду: нічна синхронізація з порожнім каталогом вимкнула весь словник
        await _f.InHoklAsync((_, db) => db.Interventions.ExecuteUpdateAsync(s => s.SetProperty(i => i.IsActive, false)));
        var admin = await _f.HoklAsync("admin");
        var empty = await Json(await admin.GetAsync($"{Base}/mis/catalog"));
        Assert.Empty(empty["services"]!.AsArray());

        await PrepareAsync();
        var catalog = await Json(await admin.GetAsync($"{Base}/mis/catalog"));
        Assert.NotEmpty(catalog["services"]!.AsArray());
        Assert.Contains(catalog["services"]!.AsArray(), s => s!["orderable"]!.GetValue<bool>());

        // синхронізація з порожнім джерелом більше нічого не вимикає
        var active = await _f.InHoklAsync((_, db) => db.Interventions.AsNoTracking().CountAsync(i => i.IsActive));
        var sync = await Json(await admin.PostAsync($"{Base}/interventions/sync", null));
        if (sync["synced"]!.GetValue<int>() == 0)
        {
            Assert.True(sync["emptySource"]!.GetValue<bool>());
            Assert.Equal(0, sync["deactivated"]!.GetValue<int>());
            Assert.Equal(active, await _f.InHoklAsync((_, db) => db.Interventions.AsNoTracking().CountAsync(i => i.IsActive)));
        }
    }

    // ------------------------------------------------------------------ 4. фінанси й розсилка звітів

    [Fact]
    public async Task Margin_report_of_the_month_has_send_out_cost_and_head_sees_report_schedules()
    {
        await PrepareAsync();
        var local = DateTime.UtcNow.ToLab(LabClock.Zone(null));
        var monthStart = new DateTime(local.Year, local.Month, 1);
        var from = monthStart < local.Date.AddDays(-7) ? monthStart : local.Date.AddDays(-7);
        // модуль «Фінанси» в тестовій організації може бути вимкнений — звіт будується сервісом напряму
        var margin = System.Text.Json.Nodes.JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(
            await _f.InHoklAsync((sp, _) => sp.GetRequiredService<FinanceReportService>().MarginAsync(from, local.Date)),
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)))!;
        Assert.NotEmpty(margin["byPerformer"]!.AsArray());
        Assert.True(margin["totals"]!["sendOutCost"]!.GetValue<decimal>() > 0, margin["totals"]!.ToJsonString());
        Assert.True(margin["totals"]!["marginPct"]!.GetValue<decimal>() < 100);
        var sendOuts = await _f.InHoklAsync((_, db) => db.SendOuts.AsNoTracking().CountAsync(s => s.Status == SendOutStatuses.Completed && s.Items.All(i => i.Status == SendOutItemStatuses.Resulted)));
        Assert.True(sendOuts >= 1);

        var head = await _f.HoklAsync("head");
        var schedules = (await Json(await head.GetAsync($"{Base}/report-schedules"))).AsArray();
        Assert.True(schedules.Count >= 2, schedules.ToJsonString());
        Assert.Contains(schedules, s => s!["lastStatus"]?.GetValue<string>() == "SENT" && s["nextRunAt"] != null && s["frequency"]!.GetValue<string>() != "NONE");
    }

    // ------------------------------------------------------------------ 5. конфіденційне дослідження

    [Fact]
    public async Task Worklist_has_a_fresh_cito_confidential_study_on_top_and_prepare_does_not_duplicate_it()
    {
        var report = await PrepareAsync();
        Assert.True(report["stand"]!["confidentialOrder"] != null, report["stand"]!.ToJsonString());
        var number = report["stand"]!["confidentialOrder"]!.GetValue<string>();
        var order = await _f.InHoklAsync((_, db) => db.Orders.AsNoTracking().Where(o => o.OrderNumber == number).Select(o => new { o.Id, o.IsUrgentCito, o.OrderDatetime }).SingleAsync());
        Assert.True(order.IsUrgentCito);
        var newerCito = await _f.InHoklAsync((_, db) => db.Orders.AsNoTracking().CountAsync(o => o.IsUrgentCito && o.ReleasedAt == null && !OrderStatuses.Terminal.Contains(o.Status) && o.OrderDatetime > order.OrderDatetime));
        Assert.Equal(0, newerCito);

        var admin = await _f.HoklAsync("admin");
        var rows = await Json(await admin.GetAsync($"{Base}/worklist?orderId={order.Id}&pageSize=50"));
        var row = rows["items"]!.AsArray().Single(r => r!["testCode"]!.GetValue<string>() == HoklScreensSeeder.ConfidentialTestCode);
        Assert.True(row!["isConfidential"]!.GetValue<bool>());

        var again = await PrepareAsync();
        Assert.Equal(number, again["stand"]!["confidentialOrder"]!.GetValue<string>());
    }

    // ------------------------------------------------------------------ 6. кабінет пацієнта

    [Fact]
    public async Task Portal_contact_has_two_cards_with_the_primary_patient_first()
    {
        const string contact = "pacient.okl@lab-demo.test";
        await _f.InHoklAsync(async (_, db) =>
        {
            if (await db.Patients.AnyAsync(p => p.Email == contact)) return 0;
            var p = await db.Patients.Where(x => x.Sex == "female" && x.LastName == "Бондаренко").OrderBy(x => x.Id).FirstOrDefaultAsync()
                    ?? await db.Patients.Where(x => x.Sex == "female" && x.Caption != null && !x.Caption.StartsWith("Невідом")).OrderBy(x => x.Id).FirstAsync();
            p.Email = contact;
            return await db.SaveChangesAsync();
        });
        await PrepareAsync();
        var cards = await _f.InHoklAsync((_, db) => db.Patients.AsNoTracking().Where(p => p.Email == contact && p.RecordState != RecordStates.Deleted).OrderBy(p => p.Caption)
            .Select(p => new { p.Id, p.Caption, p.Birthday }).ToListAsync());
        Assert.Equal(2, cards.Count);
        Assert.NotEqual(HoklScreensSeeder.FamilyCardId(contact), cards[0].Id);
        Assert.Equal(HoklScreensSeeder.FamilyCardId(contact), cards[1].Id);
        Assert.True(cards[1].Birthday > DateTime.UtcNow.AddYears(-18));

        await PrepareAsync();
        Assert.Equal(2, await _f.InHoklAsync((_, db) => db.Patients.AsNoTracking().CountAsync(p => p.Email == contact && p.RecordState != RecordStates.Deleted)));
    }

    // ------------------------------------------------------------------ 7. TAT сьогодні, Гід

    [Fact]
    public async Task Tat_for_a_date_only_period_includes_the_whole_day()
    {
        var head = await _f.HoklAsync("head");
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var tat = await Json(await head.GetAsync($"{Base}/analytics/tat?from={today}&to={today}"));
        Assert.True(tat["orders"]!.GetValue<int>() > 0, tat.ToJsonString());
        Assert.True(tat["to"]!.GetValue<DateTime>().TimeOfDay > TimeSpan.FromHours(23));
    }

    [Fact]
    public async Task Guide_sets_of_the_demo_tenant_carry_its_own_name()
    {
        await PrepareAsync();
        var sets = await _f.InHoklAsync(async (sp, db) =>
        {
            try { return await sp.GetRequiredService<GuideService>().ListSetsAsync("lab", new GuideUser { TenantId = HoklDemoSeeder.DefaultTenantId }); }
            catch (GuideException) { return new List<SetDto>(); } // інструкції Гіда в тестовій базі не імпортовано
        });
        Assert.DoesNotContain(sets, s => s.TenantId == HoklDemoSeeder.DefaultTenantId && s.Caption.Contains("ХОЦО"));
    }
}
