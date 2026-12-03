using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Bi;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

/// <summary>G1: реалістичний час виконання (TAT), закриття карток масового надходження, кеш KPI, чип ЄСОЗ і шлюз на демо-стенді.</summary>
[Collection("hokl")]
public class HoklPolishG1Tests
{
    private const string Base = "/api/v1/lab";
    private readonly HoklApiFactory _f;
    public HoklPolishG1Tests(HoklApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static double Median(List<double> v) { v.Sort(); return v.Count == 0 ? 0 : v[v.Count / 2]; }

    [Fact]
    public void Target_minutes_follow_the_agreed_distribution()
    {
        var cito = Enumerable.Range(0, 6000).Select(i => HoklLiveRepair.TargetMinutes("c" + i, true, 45)).ToList();
        var inNorm = cito.Count(x => x <= 45) / (double)cito.Count;
        Assert.InRange(inNorm, 0.86, 0.92);
        Assert.InRange(Median(cito.Where(x => x <= 45).ToList()), 25, 40);
        Assert.InRange(Median(cito.ToList()), 28, 45);

        var routine = Enumerable.Range(0, 6000).Select(i => HoklLiveRepair.TargetMinutes("r" + i, false, 240)).ToList();
        Assert.InRange(routine.Count(x => x <= 240) / (double)routine.Count, 0.90, 0.96);
        Assert.InRange(Median(routine.ToList()), 120, 240);

        // детермінованість
        Assert.Equal(HoklLiveRepair.TargetMinutes("x", false, 240), HoklLiveRepair.TargetMinutes("x", false, 240));
    }

    [Fact]
    public void Cito_in_norm_share_is_even_for_any_run_of_consecutive_orders()
    {
        // за порядковим номером CITO частка «у нормі» в будь-якому відрізку з n замовлень відхиляється від заданої не більше ніж на 1/n — без біноміального розкиду
        foreach (var n in new[] { 20, 37, 40, 60, 500 })
            foreach (var start in new[] { 0, 1, 7, 113, 2024 })
            {
                var inNorm = Enumerable.Range(start, n).Count(k => HoklLiveRepair.TargetMinutes("c" + k, true, 45, k) <= 45);
                Assert.InRange(inNorm / (double)n, HoklLiveRepair.CitoInNormShare - 1.0 / n, HoklLiveRepair.CitoInNormShare + 1.0 / n);
            }
        Assert.Equal(HoklLiveRepair.TargetMinutes("x", true, 45, 5), HoklLiveRepair.TargetMinutes("x", true, 45, 5));
    }

    [Fact]
    public async Task Analytics_tat_shows_realistic_sla_figures_and_repair_is_idempotent()
    {
        var admin = await _f.HoklAsync("admin");
        var tat = await Json(await admin.GetAsync($"{Base}/analytics/tat?from={DateTime.UtcNow.AddDays(-30):yyyy-MM-dd}&to={DateTime.UtcNow.AddDays(1):yyyy-MM-dd}"));
        var orders = tat["orders"]!.GetValue<int>();
        Assert.True(orders >= 100, $"замовлень {orders}");
        var tiles = tat["tiles"]!;
        Assert.InRange(tiles["citoInSlaPct"]!.GetValue<double>(), 78, 100);
        Assert.InRange(tiles["routineInSlaPct"]!.GetValue<double>(), 86, 100);
        Assert.InRange(tiles["citoMedianMin"]!.GetValue<double>(), 20, 46);
        Assert.InRange(tiles["routineMedianMin"]!.GetValue<double>(), 100, 260);
        Assert.True(tat["slaViolations"]!.GetValue<int>() <= orders * 0.14, $"порушень {tat["slaViolations"]} з {orders}");

        // повторний перерахунок нічого не змінює і не видаляє замовлень
        var before = await _f.InHoklAsync((_, db) => db.Orders.CountAsync());
        var changed = await _f.InHoklAsync(async (sp, db) => await sp.GetRequiredService<HoklLiveRepair>().RetimeTatAsync());
        var after = await _f.InHoklAsync((_, db) => db.Orders.CountAsync());
        Assert.Equal(0, changed);
        Assert.Equal(before, after);
        Assert.True(await _f.InHoklAsync(async (_, db) => !await db.Profiles.AnyAsync(p => p.TurnaroundHours < HoklLiveRepair.MinProfileNormHours)));
    }

    [Fact]
    public async Task Identified_mass_casualty_card_that_is_overdue_gets_closed()
    {
        var id = await _f.InHoklAsync(async (_, db) =>
        {
            var o = await db.Orders.Where(x => x.PathologyKind == null && x.LabDepartment == null && x.ReleasedAt != null && x.MisReferralId == null).OrderBy(x => x.OrderNumber).FirstAsync();
            o.ClinicalNotes = "Масове надходження, тимчасова картка 0212-01";
            o.IsUrgentCito = true; o.OrderDatetime = DateTime.UtcNow.AddHours(-3);
            o.Status = OrderStatuses.New; o.ReleasedAt = null; o.CompletedAt = null;
            await db.SaveChangesAsync();
            return o.Id;
        });
        await _f.InHoklAsync(async (sp, _) => await sp.GetRequiredService<HoklLiveRepair>().PrepareLiveAsync());
        var left = await _f.InHoklAsync((_, db) => db.Orders.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Status, x.ReleasedAt }).FirstAsync());
        Assert.Equal(OrderStatuses.Released, left.Status);
        Assert.NotNull(left.ReleasedAt);
        var live = await Json(await (await _f.HoklAsync("admin")).GetAsync($"{Base}/cito/sla"));
        Assert.True(live["overdue"]!.GetValue<int>() == 0, "прострочені CITO: " + live["items"]!.AsArray().Where(i => i!["overdue"]!.GetValue<bool>()).Select(i => i!.ToJsonString()).FirstOrDefault());
    }

    [Fact]
    public async Task Ehealth_session_flags_the_demo_stand_so_the_header_chip_is_hidden()
    {
        var admin = await _f.HoklAsync("admin");
        var s = await Json(await admin.GetAsync($"{Base}/ehealth/session"));
        Assert.True(s["demoStand"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Kpi_result_cache_reuses_results_until_ttl_expires()
    {
        var now = DateTime.UtcNow;
        var cache = new KpiResultCache(() => now);
        var calls = 0;
        Task<object> Make() { calls++; return Task.FromResult<object>(calls); }
        Assert.Equal(1, await cache.GetOrAddAsync("a", TimeSpan.FromSeconds(60), Make));
        Assert.Equal(1, await cache.GetOrAddAsync("a", TimeSpan.FromSeconds(60), Make));
        Assert.Equal(2, await cache.GetOrAddAsync("b", TimeSpan.FromSeconds(60), Make));
        now = now.AddSeconds(61);
        Assert.Equal(3, await cache.GetOrAddAsync("a", TimeSpan.FromSeconds(60), Make));
        // нульовий TTL — кешу немає
        Assert.Equal(4, await cache.GetOrAddAsync("a", TimeSpan.Zero, Make));
        Assert.Equal(5, await cache.GetOrAddAsync("a", TimeSpan.Zero, Make));
    }
}
