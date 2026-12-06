using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

/// <summary>Наповнення екранів роликів ХОКЛ (F3): кожен екран має дані, історичні CITO закриті, відкритих CITO небагато і всі зі свіжим строком.</summary>
[Collection("hokl")]
public class HoklScreensTests
{
    private const string Base = "/api/v1/lab";
    private readonly HoklApiFactory _f;
    public HoklScreensTests(HoklApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static int Rows(JsonNode node) => node is JsonArray a ? a.Count
        : node["items"] is JsonArray i ? i.Count : node["rows"] is JsonArray r ? r.Count : node["cases"] is JsonArray c ? c.Count : -1;

    // ------------------------------------------------------------------ історичні CITO

    [Fact]
    public async Task Historical_cito_is_closed_and_only_a_few_fresh_open_cito_remain()
    {
        var admin = await _f.HoklAsync("admin");
        var live = await Json(await admin.GetAsync($"{Base}/cito/sla"));
        var open = live["open"]!.GetValue<int>();
        Assert.InRange(open, HoklLiveRepair.FreshCitoMin, 15);
        Assert.True(live["overdue"]!.GetValue<int>() == 0, "прострочені CITO: " + live["items"]!.AsArray().Where(i => i!["overdue"]!.GetValue<bool>()).Select(i => i!.ToJsonString()).FirstOrDefault());

        var stale = await _f.InHoklAsync((_, db) => db.Orders.AsNoTracking().CountAsync(o => o.PathologyKind == null && o.LabDepartment == null && o.ReleasedAt == null
            && o.OrderDatetime < DateTime.UtcNow.AddHours(-13) && o.Status != OrderStatuses.Cancelled && o.Status != OrderStatuses.Rejected
            && (o.ClinicalNotes == null || !o.ClinicalNotes.StartsWith("Масове надходження"))));
        Assert.Equal(0, stale);
    }

    [Fact]
    public async Task Panic_values_without_a_call_stay_a_small_number()
    {
        // S1: прапорці критичних значень — CRIT_HIGH / CRIT_LOW (раніше тест перевіряв неіснуючі коди і проходив завжди);
        // лічильник дашборда — критичні без дзвінка за вікно WorklistService.PanicWindowHours, після підготовки — не більше кількох свіжих
        var admin = await _f.HoklAsync("admin");
        await Json(await admin.PostAsync($"{Base}/stand-console/prepare", null));
        var uncalled = await _f.InHoklAsync((_, db) => db.Results.AsNoTracking().CountAsync(r => (r.Flag == ResultFlags.CritHigh || r.Flag == ResultFlags.CritLow)
            && r.OrderTest!.Status != OrderTestStatuses.Rejected && r.EnteredAt >= DateTime.UtcNow.AddHours(-WorklistService.PanicWindowHours) && !db.PanicCalls.Any(p => p.ResultId == r.Id)));
        Assert.InRange(uncalled, 0, HoklLiveRepair.UncalledCriticalKept);
        var summary = await Json(await admin.GetAsync($"{Base}/worklist/summary"));
        Assert.InRange(summary["panic"]!.GetValue<int>(), 0, 10);
    }

    [Fact]
    public async Task Closed_cito_in_norm_share_is_realistic()
    {
        var share = await _f.InHoklAsync(async (_, db) =>
        {
            var rows = await db.Orders.AsNoTracking().Where(o => o.IsUrgentCito && o.PathologyKind == null && o.LabDepartment == null && o.ReleasedAt != null && o.SlaDueAt != null && o.OrderDatetime < DateTime.UtcNow.AddHours(-4))
                .Select(o => new { o.OrderDatetime, o.ReleasedAt, o.SlaDueAt }).ToListAsync();
            Assert.True(rows.Count >= 20, $"закритих CITO: {rows.Count}");
            return rows.Count(r => r.ReleasedAt <= r.SlaDueAt) / (double)rows.Count;
        });
        Assert.InRange(share, 0.75, 0.97);
    }

    // ------------------------------------------------------------------ екрани

    [Fact]
    public async Task Documents_racks_logistics_routes_and_mail_have_data()
    {
        var admin = await _f.HoklAsync("admin");
        Assert.True(Rows(await Json(await admin.GetAsync($"{Base}/documents"))) >= 8);
        Assert.True(Rows(await Json(await admin.GetAsync($"{Base}/work-racks"))) >= 5);
        Assert.True(Rows(await Json(await admin.GetAsync($"{Base}/logistics/manifests"))) >= 9);
        Assert.True(await _f.InHoklAsync((_, db) => db.CourierRoutes.AsNoTracking().CountAsync()) >= 3);
        Assert.True(Rows(await Json(await admin.GetAsync($"{Base}/mail/cards"))) >= 8);
        var plates = await Json(await admin.GetAsync($"{Base}/plate-assays/runs"));
        Assert.True(Rows(plates) >= 6);
        Assert.Contains(plates.AsArray(), r => r!["kind"]!.GetValue<string>() == "PCR" && r["isValid"]!.GetValue<bool>());
        Assert.Contains(plates.AsArray(), r => r!["kind"]!.GetValue<string>() == "ELISA");
        Assert.Contains(plates.AsArray(), r => !r!["isValid"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Queue_integrations_competencies_route_maps_finance_cytology_journal_referrals_and_economics_are_not_empty()
    {
        var failures = await _f.InHoklAsync(async (sp, _) => { var s = sp.GetRequiredService<HoklScreensSeeder>(); await s.RunAsync(); return s.Failures.ToList(); });
        Assert.True(failures.Count == 0, string.Join(" ## ", failures));
        var c = await _f.InHoklAsync(async (_, db) =>
        {
            var zone = LabClock.Zone(null);
            var today = ElectronicQueueService.Day(DateTime.UtcNow, zone);
            var todayStart = DateTime.UtcNow.ToLab(zone).Date;
            return new
            {
                tickets = await db.QueueTickets.AsNoTracking().CountAsync(t => t.QueueDay == today),
                waiting = await db.QueueTickets.AsNoTracking().CountAsync(t => t.QueueDay == today && t.Status == QueueTicketStatuses.Waiting),
                clients = await db.FhirClients.AsNoTracking().CountAsync(),
                webhooks = await db.WebhookSubscriptions.AsNoTracking().CountAsync(),
                competencies = await db.Competencies.AsNoTracking().CountAsync(),
                routeMaps = await db.RouteMaps.AsNoTracking().CountAsync(),
                routeSteps = await db.RouteSteps.AsNoTracking().CountAsync(),
                preauthRequested = await db.Preauths.AsNoTracking().CountAsync(p => p.Status == PreauthStatuses.Requested),
                preauthApproved = await db.Preauths.AsNoTracking().CountAsync(p => p.Status == PreauthStatuses.Approved),
                preauthRejected = await db.Preauths.AsNoTracking().CountAsync(p => p.Status == PreauthStatuses.Rejected),
                cyto = await db.PathReferrals.AsNoTracking().CountAsync(r => r.Order!.PathologyKind == PathKinds.Cyto),
                cytoSigned = await db.PathReferrals.AsNoTracking().CountAsync(r => r.Order!.PathologyKind == PathKinds.Cyto && r.Stage == PathStages.Signed),
                journalToday = await db.JournalEntries.AsNoTracking().CountAsync(j => j.RegisteredAt >= DateTime.UtcNow.AddHours(-26)),
                referrals = await db.Orders.AsNoTracking().CountAsync(o => o.MisReferralId != null && o.LabDepartment == null),
                sendOutOpen = await db.SendOuts.AsNoTracking().CountAsync(),
                sendOutQueued = await db.OrderTests.AsNoTracking().CountAsync(t => t.PerformerId != null && t.Status == OrderTestStatuses.Pending),
                costNorms = await db.CostNorms.AsNoTracking().CountAsync(),
                consumption = await db.StockMovements.AsNoTracking().CountAsync(m => m.Kind == StockMovementKinds.AutoConsume),
                realBrandPerformers = await db.Performers.AsNoTracking().CountAsync(p => p.Name.Contains("Сінево") || p.Code == "SYNEVO"),
                _ = todayStart
            };
        });
        // демо-доба черги залежить від годинника: до відкриття (07:30) — лише записані на час, у робочий час — живий хвіст із тими, хто чекає
        Assert.True(c.tickets >= 6, "електронна черга за сьогодні");
        Assert.True(c.clients >= 3 && c.webhooks >= 1, "клієнти API й вебхуки");
        Assert.True(c.competencies >= 20, "допуски персоналу");
        Assert.True(c.routeMaps >= 4 && c.routeSteps >= 14, "технологічні карти");
        Assert.True(c.preauthRequested >= 2 && c.preauthApproved >= 3 && c.preauthRejected >= 2, "погодження страхової");
        Assert.True(c.cyto >= 6 && c.cytoSigned >= 3, "цитологія");
        Assert.True(c.journalToday > 10, "журнал відділення за останню добу");
        Assert.True(c.referrals >= 6, "вхідні направлення");
        Assert.True(c.sendOutOpen >= 2 && c.sendOutQueued >= 1, "зовнішні лабораторії");
        Assert.True(c.costNorms >= 10 && c.consumption >= 12, $"економіка тесту: норм {c.costNorms}, списань {c.consumption}");
        Assert.Equal(0, c.realBrandPerformers);
    }

    [Fact]
    public async Task Tat_volume_by_day_has_non_zero_rows()
    {
        var head = await _f.HoklAsync("head");
        var volume = await Json(await head.GetAsync($"{Base}/analytics/volume?groupBy=day"));
        Assert.True(volume["totalTests"]!.GetValue<int>() > 0);
        Assert.Contains(volume["rows"]!.AsArray(), r => r!["tests"]!.GetValue<int>() > 0);
        var tat = await Json(await head.GetAsync($"{Base}/analytics/tat"));
        Assert.True(tat["orders"]!.GetValue<int>() > 0);
    }

    // ------------------------------------------------------------------ повторюваність і підготовка стенду

    [Fact]
    public async Task Seeding_twice_changes_nothing_and_prepare_removes_mass_casualty_cards_only()
    {
        var before = await _f.InHoklAsync(async (sp, db) =>
        {
            await sp.GetRequiredService<HoklScreensSeeder>().RunAsync();
            return await Snapshot(db);
        });
        var again = await _f.InHoklAsync(async (sp, db) =>
        {
            await sp.GetRequiredService<HoklScreensSeeder>().RunAsync();
            return await Snapshot(db);
        });
        Assert.Equal(before, again);

        // тимчасові картки масового надходження видаляються разом із замовленнями, решта даних лишається
        var admin = await _f.HoklAsync("admin");
        // схожа картка S2 створюється одноразово першою підготовкою стенду — її не рахуємо
        var regular = await _f.InHoklAsync((_, db) => db.Patients.AsNoTracking().CountAsync(p => p.Id != HoklScreensSeeder.DuplicateTwinId));
        var mass = await Json(await admin.PostAsJsonAsync($"{Base}/stand-console/events/mass-casualty", new { count = 4 }));
        Assert.NotNull(mass);
        var withCards = await _f.InHoklAsync((_, db) => db.Patients.AsNoTracking().CountAsync());
        Assert.True(withCards > regular);
        var report = await Json(await admin.PostAsync($"{Base}/stand-console/prepare", null));
        Assert.True(report["massCardsRemoved"]!.GetValue<int>() >= 4);
        var after = await _f.InHoklAsync(async (_, db) => new
        {
            patients = await db.Patients.AsNoTracking().CountAsync(p => p.Id != HoklScreensSeeder.DuplicateTwinId),
            temp = await db.PatientIdentifiers.AsNoTracking().CountAsync(i => i.System == MassCasualtyService.TemporarySystem),
            unknown = await db.Patients.AsNoTracking().CountAsync(p => p.Caption != null && p.Caption.StartsWith("Невідом"))
        });
        Assert.Equal(regular, after.patients);
        Assert.Equal(0, after.temp);
        var live = await Json(await admin.GetAsync($"{Base}/cito/sla"));
        Assert.InRange(live["open"]!.GetValue<int>(), HoklLiveRepair.FreshCitoMin, 15);
        Assert.True(live["overdue"]!.GetValue<int>() == 0, "прострочені CITO: " + live["items"]!.AsArray().Where(i => i!["overdue"]!.GetValue<bool>()).Select(i => i!.ToJsonString()).FirstOrDefault());
    }

    private static async Task<string> Snapshot(MedLink.LIS.Api.Data.LisDbContext db) =>
        string.Join("|", await db.Documents.CountAsync(), await db.WorkRacks.CountAsync(), await db.Logistics.CountAsync(), await db.CourierRoutes.CountAsync(), await db.Competencies.CountAsync(),
            await db.RouteMaps.CountAsync(), await db.Preauths.CountAsync(), await db.PlateRuns.CountAsync(), await db.SendOuts.CountAsync(), await db.MailCards.CountAsync(), await db.CostNorms.CountAsync(),
            await db.PathReferrals.CountAsync(), await db.FhirClients.CountAsync());
}
