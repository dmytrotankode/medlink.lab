// Дефекти першої прокрутки стенду після деплою 06.12:
//  • ORD-HISTORY / ORD-TODAY: ремонт іде у власних транзакціях, а підрахунок замовлень — поза контекстом організації («42704: app.tenant_id is not set»);
//    у тестах це ховав типовий app.tenant_id у рядку підключення, тож тут сесійне значення скидається, як на стенді;
//  • «Робот стенду» з виклику автоматики (анонімний запит, лише ключ) не мав прав: забір пробірок КДЛ — OperationDeniedException;
//  • ORD-STALE ХОКЛ рахував тимчасові картки масового надходження, які ремонт навмисно не закриває: червоний інваріант і 0 змін.
using System.Net.Http.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Stand;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("stand")]
public class StandRollForwardDeployFixesTests
{
    private const string Base = "/api/v1/lab";
    private readonly StandApiFactory _f;
    public StandRollForwardDeployFixesTests(StandApiFactory f) { _f = f; _f.ConfigureKdl(); }

    private StandRunContext Context(IServiceProvider sp, LisDbContext db, string tenantId, string robotId)
    {
        var options = StandOptions.From(_f.Config);
        return new StandRunContext
        {
            Db = db, Services = sp, Tenant = options.TenantOf(tenantId)!, Options = options,
            Now = sp.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, RobotId = robotId
        };
    }

    [Fact]
    public async Task History_and_today_repairs_count_orders_inside_tenant_context()
    {
        using var scope = _f.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<LisDbContext>();
        await db.Database.OpenConnectionAsync();
        try
        {
            // як на стенді: у сесії немає типового app.tenant_id — запит поза контекстом організації відхиляє RLS
            await db.Database.ExecuteSqlRawAsync("SELECT set_config('app.tenant_id', '', false)");
            using var tenant = db.Tenant.RunAs(_f.TenantId);
            using var division = db.Division.RunAs(null);
            var outside = await Assert.ThrowsAnyAsync<Exception>(() => db.Orders.AsNoTracking().CountAsync());
            Assert.Contains("app.tenant_id is not set", outside.ToString());

            var robot = await db.RunInTenantAsync(async () =>
            {
                await using var tx = await db.BeginNestedAsync();
                var id = await StandRobot.ActAsync(db, sp.GetRequiredService<ICurrentEmployee>());
                await tx.CommitAsync();
                return id;
            });
            // нульовий обсяг доби: ремонти лише рахують замовлення (саме цей підрахунок падав), нічого не дозаповнюючи —
            // історію для основного тесту прокрутки лишаємо з пропусками
            var full = StandOptions.From(_f.Config);
            var ctx = new StandRunContext
            {
                Db = db, Services = sp, Tenant = full.TenantOf(_f.TenantId)! with { OrdersPerDay = 0 },
                Options = new StandOptions { LookbackDays = full.LookbackDays, MaxGapDaysPerRun = full.MaxGapDaysPerRun, NightMinCommercial = 0, NightMinHokl = 0 },
                Now = sp.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, RobotId = robot
            };
            Assert.Equal(0, await new HistoryInvariant().RepairAsync(ctx));
            Assert.Equal(0, await new OrdTodayInvariant().RepairAsync(ctx));
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    [Fact]
    public async Task Stand_robot_acts_with_its_own_profile_rights_in_an_anonymous_automation_request()
    {
        using var scope = _f.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var accessor = sp.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext { RequestServices = sp }; // виклик автоматики: користувача немає, лише ключ стенду
        try
        {
            var db = sp.GetRequiredService<LisDbContext>();
            await db.RunAsTenantAsync(_f.TenantId, async () =>
            {
                var current = sp.GetRequiredService<ICurrentEmployee>();
                await using (var tx = await db.BeginNestedAsync())
                {
                    await StandRobot.ActAsync(db, current);
                    await tx.CommitAsync();
                }
                var policy = sp.GetRequiredService<IRolePolicy>();
                foreach (var op in new[] { nameof(ApplicationOperations.SampleCollect), nameof(ApplicationOperations.SampleReceive) })
                    Assert.True(policy.Can(op), $"Робот стенду: немає права {op}");

                // верифікація — від імені лікаря лабораторії організації, з його профілем
                var doctor = await StandRobot.DoctorAsync(db);
                Assert.NotNull(doctor);
                current.SetServiceActor(doctor!, StandRobot.ActorIp);
                Assert.True(policy.Can(nameof(ApplicationOperations.OrderTestVerify)), "Лікар: немає права верифікації");
            });
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    [Fact]
    public async Task Spoofed_robot_address_in_an_http_request_does_not_grant_service_actor_rights()
    {
        // пробірка, яку можна забрати; аудитор права забору не має
        var admin = _f.As(MedLink.LIS.Api.Data.Seed.DemoDataSeeder.Admin);
        var order = await LabFlow.Json(await admin.PostAsJsonAsync($"{Base}/orders", new
        {
            patientId = await LabFlow.NewPatient(_f), doctorId = MedLink.LIS.Api.Data.Seed.DemoDataSeeder.Doctor,
            departmentId = _f.DivisionId(MedLink.LIS.Api.Data.Seed.DemoDataSeeder.DeptCode), testIds = new[] { "WBC" }
        }));
        var barcode = order["samples"]!.AsArray()[0]!["barcode"]!.GetValue<string>();
        var auditor = await _f.AsNewEmployeeAsync(LabRoles.Auditor);
        foreach (var h in new[] { "X-Forwarded-For", "X-Real-IP", "X-Client-IP", "Forwarded" })
            auditor.DefaultRequestHeaders.TryAddWithoutValidation(h, h == "Forwarded" ? "for=" + StandRobot.ActorIp : StandRobot.ActorIp);
        auditor.DefaultRequestHeaders.TryAddWithoutValidation(StandOptions.AutomationHeader, StandApiFactory.Key);
        var r = await auditor.PostAsJsonAsync($"{Base}/samples/{barcode}/collect", new { volumeMl = 4.0 });
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, r.StatusCode);
        var status = await _f.InTenantAsync(_f.TenantId, db => db.Samples.AsNoTracking().Where(s => s.Barcode == barcode).Select(s => s.Status).FirstAsync());
        Assert.Equal(SampleStatuses.Pending, status);
    }

    [Fact]
    public async Task Stale_invariant_ignores_mass_casualty_cards_awaiting_identification_like_the_repair()
    {
        var registrar = await _f.HoklAsync("registrar");
        var created = await LabFlow.Json(await registrar.PostAsJsonAsync($"{Base}/mass-casualty/register", new { count = 2 }));
        Assert.Equal(2, (int)created["count"]!);

        async Task<int> StaleAsync() => await _f.InHoklAsync(async (sp, db) =>
            int.Parse((await new OrdStaleInvariant().CheckAsync(Context(sp, db, HoklDemoSeeder.DefaultTenantId, StandRobot.EmployeeId(HoklDemoSeeder.DefaultTenantId)))).Actual));

        var temp = await _f.InHoklAsync((_, db) => db.Orders.Where(o => o.ClinicalNotes != null && o.ClinicalNotes.StartsWith("Масове надходження") && o.ReleasedAt == null)
            .Where(o => db.PatientIdentifiers.Any(i => i.PatientId == o.PatientId && i.System == MedLink.LIS.Api.Services.MassCasualtyService.TemporarySystem))
            .Select(o => new { o.Id, o.OrderDatetime }).ToListAsync());
        Assert.True(temp.Count >= 2);
        var before = await StaleAsync();
        try
        {
            // картки «з позавчора»: досі чекають ідентифікації
            await _f.InHoklAsync(async (_, db) =>
            {
                var ids = temp.Select(t => t.Id).ToList();
                foreach (var o in await db.Orders.Where(o => ids.Contains(o.Id)).ToListAsync()) o.OrderDatetime = DateTime.UtcNow.AddDays(-2);
                return await db.SaveChangesAsync();
            });
            Assert.Equal(before, await StaleAsync());
            // ремонт їх і не закриває: інваріант і ремонт узгоджені
            var stillOpen = await _f.InHoklAsync(async (sp, db) =>
            {
                await sp.GetRequiredService<HoklLiveRepair>().CloseStaleAsync(DateTime.UtcNow);
                var ids = temp.Select(t => t.Id).ToList();
                return await db.Orders.AsNoTracking().CountAsync(o => ids.Contains(o.Id) && o.ReleasedAt == null);
            });
            Assert.Equal(temp.Count, stillOpen);
        }
        finally
        {
            await _f.InHoklAsync(async (_, db) =>
            {
                foreach (var t in temp) (await db.Orders.FirstAsync(o => o.Id == t.Id)).OrderDatetime = t.OrderDatetime;
                return await db.SaveChangesAsync();
            });
        }
    }
}
