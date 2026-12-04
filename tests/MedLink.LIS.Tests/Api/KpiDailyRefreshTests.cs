// FR-PERF-028 (потік K5): GET «Динаміка показників» лише читає lab_kpi_daily, перебудову робить фоновий KpiDailyRefreshWorker
// (попередня й поточна доба; порожня таблиця — 90 діб) у контексті кожної організації; перебудова рахує всю організацію,
// навіть якщо її запустив користувач з обмеженням за відділеннями.
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Bi;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("hokl-kpi")]
public class KpiDailyRefreshHoklTests
{
    private readonly HoklKpiApiFactory _f;
    public KpiDailyRefreshHoklTests(HoklKpiApiFactory f) => _f = f;

    private Task<int> OrdersOnAsync(DateTime from, DateTime to) =>
        _f.InHoklAsync((_, db) => db.KpiDaily.AsNoTracking().Where(k => k.Day >= from && k.Day <= to && k.Metric == KpiMetrics.Orders).SumAsync(k => k.Cnt));

    [Fact, Trait("TZ", "FR-PERF-028")]
    public async Task Trends_only_read_aggregates_and_background_refresh_restores_recent_days()
    {
        var window = await _f.InHoklAsync((sp, _) => sp.GetRequiredService<KpiDailyService>().RefreshWindowAsync());
        Assert.NotNull(window);
        var (from, to) = window.Value;
        Assert.Equal(from.AddDays(1), to); // таблиця заповнена — актуалізуються лише попередня й поточна доба
        Assert.True(await OrdersOnAsync(from, to) > 0, "агрегати ХОКЛ за останні дві доби");

        await _f.InHoklAsync((_, db) => db.KpiDaily.Where(k => k.Day >= from).ExecuteDeleteAsync());
        var c = await _f.HoklAsync("admin");
        var r = await c.GetAsync($"/api/v1/lab/analytics/kpi/trends?mode=prev&from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");
        var body = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, body);
        // запит не перебудовує агрегати: повертає те, що є, і нічого не пише
        Assert.Equal(0, JsonNode.Parse(body)!["tiles"]![0]!["orders"]!.GetValue<int>());
        Assert.Equal(0, await _f.InHoklAsync((_, db) => db.KpiDaily.AsNoTracking().CountAsync(k => k.Day >= from)));

        var worker = _f.Services.GetRequiredService<KpiDailyRefreshWorker>();
        Assert.True(await worker.RefreshTenantAsync(HoklDemoSeeder.DefaultTenantId, CancellationToken.None) > 0);
        // відновлені агрегати дорівнюють живим замовленням цих діб (знімок сідера міг бути старішим за пізніше додані замовлення)
        var live = await _f.InHoklAsync(async (_, db) =>
        {
            var zone = LabClock.Zone(await db.Tenants.AsNoTracking().Where(t => t.Id == HoklDemoSeeder.DefaultTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());
            DateTime Utc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone);
            var (start, end) = (Utc(from), Utc(to.AddDays(1)));
            return await db.Orders.AsNoTracking().CountAsync(o => o.LabDepartment == null && o.Status != OrderStatuses.Cancelled && o.OrderDatetime >= start && o.OrderDatetime < end);
        });
        Assert.True(live > 0);
        Assert.Equal(live, await OrdersOnAsync(from, to));
        r = await c.GetAsync($"/api/v1/lab/analytics/kpi/trends?mode=prev&from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");
        Assert.Equal(live, JsonNode.Parse(await r.Content.ReadAsStringAsync())!["tiles"]![0]!["orders"]!.GetValue<int>());
        // повторний прохід ідемпотентний
        await worker.RefreshTenantAsync(HoklDemoSeeder.DefaultTenantId, CancellationToken.None);
        Assert.Equal(live, await OrdersOnAsync(from, to));
    }

    [Fact, Trait("TZ", "FR-PERF-028")]
    public async Task Rebuild_started_under_department_scope_counts_the_whole_organization()
    {
        var day = (await _f.InHoklAsync((sp, _) => sp.GetRequiredService<KpiDailyService>().RefreshWindowAsync()))!.Value.From;
        await _f.InHoklAsync((sp, _) => sp.GetRequiredService<KpiDailyService>().RebuildAsync(day, day)); // еталон — перебудова без обмежень
        var full = await OrdersOnAsync(day, day);
        Assert.True(full > 0);
        var (scoped, total) = await _f.InHoklAsync(async (sp, db) =>
        {
            var dept = await db.Orders.AsNoTracking().Where(o => o.DepartmentId != null).GroupBy(o => o.DepartmentId)
                .OrderBy(g => g.Count()).Select(g => g.Key).FirstAsync();
            var all = await db.Orders.AsNoTracking().CountAsync();
            using var limited = db.Division.RunAs(new[] { dept! });
            var visible = await db.Orders.AsNoTracking().CountAsync();
            await sp.GetRequiredService<KpiDailyService>().RebuildAsync(day, day);
            return (visible, all);
        });
        Assert.True(scoped < total, "обмеження за відділенням справді звужує вибірку");
        Assert.Equal(full, await OrdersOnAsync(day, day));
    }
}

[Collection("api")]
public class KpiDailyRefreshApiTests
{
    private readonly LisApiFactory _f;
    public KpiDailyRefreshApiTests(LisApiFactory f) => _f = f;

    private async Task<T> InTenantAsync<T>(Func<IServiceProvider, LisDbContext, Task<T>> action)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(_f.TenantId, () => action(scope.ServiceProvider, db));
    }

    [Fact, Trait("TZ", "FR-PERF-028")]
    public async Task Background_refresh_backfills_an_empty_table_then_keeps_two_recent_days()
    {
        await ReceivedOrder(_f, new[] { "GLU" });
        await InTenantAsync((_, db) => db.KpiDaily.ExecuteDeleteAsync());

        var window = await InTenantAsync((sp, _) => sp.GetRequiredService<KpiDailyService>().RefreshWindowAsync());
        Assert.NotNull(window);
        Assert.Equal(KpiDailyService.BackfillDays - 1, (window.Value.To - window.Value.From).Days);
        // порожня таблиця без замовлень у вікні — актуалізувати нічого
        Assert.Null(await InTenantAsync((sp, _) => sp.GetRequiredService<KpiDailyService>().RefreshWindowAsync(DateTime.UtcNow.AddYears(5))));

        var worker = _f.Services.GetRequiredService<KpiDailyRefreshWorker>();
        Assert.True(await worker.RefreshTenantAsync(_f.TenantId, CancellationToken.None) > 0);

        var (aggregated, live) = await InTenantAsync(async (_, db) =>
        {
            var zone = LabClock.Zone(await db.Tenants.AsNoTracking().Where(t => t.Id == _f.TenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());
            var start = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(window.Value.From, DateTimeKind.Unspecified), zone);
            var agg = await db.KpiDaily.AsNoTracking().Where(k => k.Metric == KpiMetrics.Orders).SumAsync(k => k.Cnt);
            var liveOrders = await db.Orders.AsNoTracking().CountAsync(o => o.LabDepartment == null && o.Status != OrderStatuses.Cancelled && o.OrderDatetime >= start);
            return (agg, liveOrders);
        });
        Assert.True(live > 0);
        Assert.Equal(live, aggregated);

        var next = await InTenantAsync((sp, _) => sp.GetRequiredService<KpiDailyService>().RefreshWindowAsync());
        Assert.Equal(next!.Value.From.AddDays(1), next.Value.To);
        // повний прохід по всіх організаціях під RLS проходить без помилок
        Assert.True(await worker.RunAsync(CancellationToken.None, isolateFailures: false) > 0);
    }

    [Fact, Trait("TZ", "FR-PERF-028")]
    public async Task Concurrent_rebuilds_of_the_same_day_write_single_counts()
    {
        await ReceivedOrder(_f, new[] { "GLU" });
        await ReceivedOrder(_f, new[] { "CREAT" }, cito: true);
        var zone = await InTenantAsync(async (_, db) => LabClock.Zone(await db.Tenants.AsNoTracking().Where(t => t.Id == _f.TenantId).Select(t => t.TimeZone).FirstOrDefaultAsync()));
        var day = DateTime.UtcNow.ToLab(zone).Date;

        // кілька перебудов тієї самої доби одночасно, кожна у власному з'єднанні й транзакції (як фоновий процес і підготовка стенду)
        for (var round = 0; round < 3; round++)
            await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
            {
                using var scope = _f.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                using var tenant = db.Tenant.RunAs(_f.TenantId);
                using var division = db.Division.RunAs(null);
                await scope.ServiceProvider.GetRequiredService<KpiDailyService>().RebuildAsync(day, day);
            })));

        var (orders, live, duplicates) = await InTenantAsync(async (_, db) =>
        {
            DateTime Utc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone);
            var (start, end) = (Utc(day), Utc(day.AddDays(1)));
            var agg = await db.KpiDaily.AsNoTracking().Where(k => k.Day == day && k.Metric == KpiMetrics.Orders).SumAsync(k => k.Cnt);
            var liveOrders = await db.Orders.AsNoTracking().CountAsync(o => o.LabDepartment == null && o.Status != OrderStatuses.Cancelled && o.OrderDatetime >= start && o.OrderDatetime < end);
            var dup = await db.KpiDaily.AsNoTracking().Where(k => k.Day == day).GroupBy(k => new { k.Metric, k.Dim, k.Dim2 }).Where(g => g.Count() > 1).CountAsync();
            return (agg, liveOrders, dup);
        });
        Assert.True(live >= 2);
        Assert.Equal(0, duplicates);
        Assert.Equal(live, orders);
    }
}
