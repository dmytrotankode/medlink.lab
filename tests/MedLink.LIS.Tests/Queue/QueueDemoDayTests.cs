// Демо-доба електронної черги стенду (ПР-2): генератор талонів доби QueueDaySeeder — усі стани, повторний запуск без дублів,
// робот не чіпає талонів, яких торкнувся персонал, номери живого кіоску не повторюють згенерованих, права завідувача на чергу.
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Tests.Api;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Queue;

[Collection("api")]
public class QueueDemoDayTests
{
    private const string Api = "/api/v1/lab/";
    private readonly LisApiFactory _f;
    public QueueDemoDayTests(LisApiFactory f) => _f = f;

    // 18.11.2026 11:00 за Києвом (UTC+2) — робочий час, після ранкового піку
    private static readonly DateTime Late = new(2026, 11, 18, 9, 0, 0, DateTimeKind.Utc);

    private async Task<T> Seeding<T>(string tenantId, Func<QueueDaySeeder, LisDbContext, Task<T>> body)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var seeder = scope.ServiceProvider.GetRequiredService<QueueDaySeeder>();
        return await db.RunAsTenantAsync(tenantId, () => body(seeder, db));
    }

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    [Fact]
    public async Task Working_hours_day_has_every_state_and_repeat_run_creates_nothing()
    {
        var t = await _f.CreateTenantAsync();
        var report = await Seeding(t.TenantId, (s, _) => s.SeedDayAsync(QueueDayProfiles.Commercial, Late));
        Assert.Equal("2026-11-18", report.Day);
        Assert.True(report.Created >= 25, $"створено {report.Created}");
        foreach (var status in new[] { QueueTicketStatuses.Waiting, QueueTicketStatuses.Called, QueueTicketStatuses.Serving, QueueTicketStatuses.Done, QueueTicketStatuses.NoShow, QueueTicketStatuses.Booked })
            Assert.True(report.Statuses.GetValueOrDefault(status) > 0, "стан " + status);

        var (services, rooms, priorities, numbers) = await Seeding(t.TenantId, async (_, db) => (
            await db.QueueServices.AsNoTracking().Select(s => s.Code).ToListAsync(),
            await db.QueueRooms.AsNoTracking().Select(r => r.Code).ToListAsync(),
            await db.QueueTickets.AsNoTracking().Where(x => x.QueueDay == "2026-11-18").Select(x => x.Priority).Distinct().ToListAsync(),
            await db.QueueTickets.AsNoTracking().Where(x => x.QueueDay == "2026-11-18").Select(x => x.Number).ToListAsync()));
        Assert.Equal(new[] { "BLD", "MAT", "RES" }, services.OrderBy(x => x));
        Assert.Equal(new[] { "K1", "K2", "REG" }, rooms.OrderBy(x => x));
        Assert.Contains(QueuePriorities.Child, priorities);
        Assert.Contains(QueuePriorities.Benefit, priorities);
        Assert.Contains(QueuePriorities.Appointment, priorities);
        Assert.Equal(numbers.Count, numbers.Distinct().Count());

        var again = await Seeding(t.TenantId, (s, _) => s.SeedDayAsync(QueueDayProfiles.Commercial, Late));
        Assert.Equal(0, again.Created);
        Assert.Equal(0, again.Advanced);
        Assert.Equal(report.Statuses.Values.Sum(), again.Statuses.Values.Sum());
    }

    [Fact]
    public async Task Later_run_finishes_untouched_robot_tickets_and_keeps_staff_touched_ones()
    {
        var t = await _f.CreateTenantAsync();
        await Seeding(t.TenantId, (s, _) => s.SeedDayAsync(QueueDayProfiles.Commercial, Late));
        var touchedId = await Seeding(t.TenantId, async (_, db) =>
        {
            var ticket = await db.QueueTickets.Where(x => x.QueueDay == "2026-11-18" && x.Status == QueueTicketStatuses.Waiting).OrderBy(x => x.IssuedAt).FirstAsync();
            ticket.Status = QueueTicketStatuses.Serving;
            ticket.CalledAt = ticket.ServingAt = Late;
            await db.SaveChangesAsync();
            return ticket.Id;
        });

        var later = Late.AddHours(3);
        var report = await Seeding(t.TenantId, (s, _) => s.SeedDayAsync(QueueDayProfiles.Commercial, later));
        Assert.True(report.Advanced > 0);
        var rows = await Seeding(t.TenantId, (_, db) => db.QueueTickets.AsNoTracking().Where(x => x.QueueDay == "2026-11-18")
            .Select(x => new { x.Id, x.Status, x.IssuedAt, x.AppointmentAt, x.ModifiedOn, x.CreatedBy }).ToListAsync());
        Assert.Equal(QueueTicketStatuses.Serving, rows.Single(x => x.Id == touchedId).Status);
        Assert.All(rows.Where(x => x.Id != touchedId && x.IssuedAt <= Late), x =>
            Assert.True(x.Status is QueueTicketStatuses.Done or QueueTicketStatuses.NoShow || x.Status == QueueTicketStatuses.Booked && x.AppointmentAt > later,
                $"{x.Id}: {x.Status}"));
        Assert.Contains(rows, x => x.IssuedAt > Late && x.Status == QueueTicketStatuses.Waiting);
    }

    [Fact]
    public async Task Before_opening_only_appointments_issued_yesterday_exist()
    {
        var t = await _f.CreateTenantAsync();
        var early = new DateTime(2026, 11, 19, 4, 0, 0, DateTimeKind.Utc); // 06:00 за Києвом
        var report = await Seeding(t.TenantId, (s, _) => s.SeedDayAsync(QueueDayProfiles.Commercial, early));
        Assert.Equal(6, report.Created);
        Assert.Equal(new[] { QueueTicketStatuses.Booked }, report.Statuses.Keys);
        var codes = await Seeding(t.TenantId, (_, db) => db.QueueTickets.AsNoTracking().Where(x => x.QueueDay == "2026-11-19").Select(x => x.CheckInCode).ToListAsync());
        Assert.All(codes, c => Assert.Matches("^[0-9]{6}$", c));
    }

    [Fact]
    public async Task Kiosk_after_seeding_today_shows_buttons_and_issues_a_new_number()
    {
        var t = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(t);
        await Json(await admin.PutAsJsonAsync(Api + "settings/lab", new { modules = new Dictionary<string, bool> { ["queue"] = true } }));
        var report = await Seeding(t.TenantId, (s, _) => s.SeedTodayAsync());
        Assert.True(report.Created >= 6);
        var seeded = await Seeding(t.TenantId, (_, db) => db.QueueTickets.AsNoTracking().Where(x => x.QueueDay == report.Day).Select(x => x.Number).ToListAsync());

        var kiosk = _f.CreateClient();
        var buttons = (await Json(await kiosk.GetAsync(Api + $"queue/public/{t.TenantId}/services"))).AsArray().Select(x => x!["code"]!.GetValue<string>()).ToList();
        Assert.Contains("BLD", buttons);
        Assert.Contains("MAT", buttons);
        Assert.Contains("RES", buttons);
        var ticket = await Json(await kiosk.PostAsJsonAsync(Api + $"queue/public/{t.TenantId}/tickets", new { service = "BLD" }));
        Assert.DoesNotContain(ticket["number"]!.GetValue<string>(), seeded);

        // повторний запуск після живої видачі нічого не дублює й не перенумеровує
        var again = await Seeding(t.TenantId, (s, _) => s.SeedTodayAsync());
        var numbers = await Seeding(t.TenantId, (_, db) => db.QueueTickets.AsNoTracking().Where(x => x.QueueDay == report.Day).Select(x => x.Number).ToListAsync());
        Assert.Equal(numbers.Count, numbers.Distinct().Count());
        Assert.True(again.Created >= 0);
    }

    [Fact]
    public async Task Lab_head_can_issue_and_see_queue_tickets()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        await Json(await admin.PutAsJsonAsync(Api + "settings/lab", new { modules = new Dictionary<string, bool> { ["queue"] = true } }));
        try
        {
            var head = await _f.AsNewEmployeeAsync(LabRoles.LabHead);
            var ticket = await Json(await head.PostAsJsonAsync(Api + "queue/tickets", new { service = "BLD" }));
            Assert.StartsWith("BLD-", ticket["number"]!.GetValue<string>());
            var list = (await Json(await head.GetAsync(Api + "queue/tickets?number=" + ticket["number"]!.GetValue<string>()))).AsArray();
            Assert.Single(list);
        }
        finally
        {
            await Json(await admin.PutAsJsonAsync(Api + "settings/lab", new { modules = new Dictionary<string, bool> { ["queue"] = false } }));
        }
    }
}
