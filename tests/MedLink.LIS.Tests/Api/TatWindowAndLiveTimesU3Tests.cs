// U3 (запис ролика ХОКЛ 04.12.2026): віджет TAT дашборду — ковзне вікно 24 год із датою й часом в UTC (одразу після півночі
// «сьогодні» було порожнє); живі замовлення стенду (подія пульта «Результат з аналізатора», сцени роликів) мали забір, прийом і
// результат в одну секунду — медіани етапів 0 хв. Подія пульта тепер ставить реалістичні хвилини, а «Підготовка стенду» розводить
// уже «стиснуті» видані замовлення (повторно нічого не змінює, кількість записів не змінюється).
using System.Globalization;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("hokl")]
public class TatWindowAndLiveTimesU3Tests
{
    private const string Base = "/api/v1/lab";
    private readonly HoklApiFactory _f;
    public TatWindowAndLiveTimesU3Tests(HoklApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string Iso(DateTime utc) => Uri.EscapeDataString(utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));

    // ------------------------------------------------------------------ 1. ковзне вікно 24 год

    [Fact]
    public async Task Tat_accepts_a_rolling_24_hour_window_of_utc_datetimes_without_widening_it()
    {
        var head = await _f.HoklAsync("head");
        var now = DateTime.UtcNow;
        var from = now.AddHours(-24);
        var tat = await Json(await head.GetAsync($"{Base}/analytics/tat?from={Iso(from)}&to={Iso(now)}"));
        Assert.True(tat["orders"]!.GetValue<int>() > 0, tat.ToJsonString());
        Assert.True(tat["completed"]!.GetValue<int>() > 0, tat.ToJsonString());
        Assert.InRange((tat["from"]!.GetValue<DateTime>().ToUniversalTime() - from).Duration(), TimeSpan.Zero, TimeSpan.FromSeconds(1));
        Assert.InRange((tat["to"]!.GetValue<DateTime>().ToUniversalTime() - now).Duration(), TimeSpan.Zero, TimeSpan.FromSeconds(1));

        // межа «рівно північ UTC» з часом — точна межа, а не кінець доби (дата без часу — кінець доби, див. HoklStandS1Tests)
        var midnight = now.Date;
        var exact = await Json(await head.GetAsync($"{Base}/analytics/tat?from={Iso(midnight.AddHours(-24))}&to={Iso(midnight)}"));
        Assert.Equal(midnight, exact["to"]!.GetValue<DateTime>().ToUniversalTime());
    }

    // ------------------------------------------------------------------ 2. подія пульта

    [Fact]
    public async Task Stand_analyzer_result_event_has_minutes_between_order_collection_receipt_and_result()
    {
        var admin = await _f.HoklAsync("admin");
        var ev = await Json(await admin.PostAsync($"{Base}/stand-console/events/analyzer-result", null));
        var orderId = ev["orderId"]!.GetValue<string>();
        var o = await _f.InHoklAsync((_, db) => db.Orders.AsNoTracking().Where(x => x.Id == orderId).Select(x => new
        {
            x.OrderDatetime, x.SlaDueAt, x.SlaMinutes,
            Collected = x.Samples.Min(s => s.CollectedAt), Received = x.Samples.Max(s => s.ReceivedAt),
            Resulted = x.Tests.Where(t => t.Result != null).Min(t => (DateTime?)t.Result!.EnteredAt),
            Started = x.Tests.Min(t => t.AnalysisStartedAt)
        }).SingleAsync());
        Assert.NotNull(o.Collected); Assert.NotNull(o.Received); Assert.NotNull(o.Resulted);
        var stages = TatCalculator.Compute(new TatTimestamps { OrderedAt = o.OrderDatetime, CollectedAt = o.Collected, ReceivedAt = o.Received, ResultedAt = o.Resulted, AnalysisStartedAt = o.Started });
        foreach (var name in TatCalculator.StageNames.Take(3))
            Assert.True(stages.Stages.Single(s => s.Name == name).Minutes >= 1, $"{name}: {stages.Stages.Single(s => s.Name == name).Minutes} хв");
        Assert.True(stages.AnalyticsMinutes > 0, "аналітика: " + stages.AnalyticsMinutes);
        Assert.True(o.Resulted - o.OrderDatetime < TimeSpan.FromMinutes(45), "CITO у межах норми");
        // строк SLA рахується від нового часу замовлення
        if (o.SlaDueAt.HasValue && o.SlaMinutes.HasValue) Assert.Equal(o.SlaMinutes.Value, (o.SlaDueAt.Value - o.OrderDatetime).TotalMinutes, 3);
    }

    // ------------------------------------------------------------------ 3. підготовка стенду розводить «стиснуті» видані замовлення

    [Fact]
    public async Task Prepare_spreads_released_orders_stamped_at_one_instant_and_a_second_pass_changes_nothing()
    {
        // видане замовлення, як після сцени ролика: забір, прийом, початок аналізу й результати — за секунди після замовлення
        var target = await _f.InHoklAsync(async (_, db) =>
        {
            var since = DateTime.UtcNow.AddDays(-2);
            var id = await db.Orders.AsNoTracking()
                .Where(o => o.PathologyKind == null && o.LabDepartment == null && o.ReleasedAt != null && o.OrderDatetime >= since
                            && o.Samples.Any() && o.Samples.All(s => s.ReceivedAt != null) && o.Tests.Any(t => t.Result != null) && o.Tests.Where(t => t.Result != null).All(t => t.Result!.VerifiedAt != null))
                .OrderBy(o => o.Id).Select(o => o.Id).FirstAsync();
            var order = await db.Orders.Include(o => o.Samples).Include(o => o.Tests).ThenInclude(t => t.Result).SingleAsync(o => o.Id == id);
            var t0 = order.OrderDatetime;
            foreach (var s in order.Samples) { s.CollectedAt = t0.AddSeconds(1); s.ReceivedAt = t0.AddSeconds(2); }
            foreach (var t in order.Tests)
            {
                if (t.AnalysisStartedAt != null) t.AnalysisStartedAt = t0.AddSeconds(2.5);
                if (t.Result != null) { t.Result.EnteredAt = t0.AddSeconds(3); t.Result.MeasuredAt = t0.AddSeconds(3); }
            }
            await db.SaveChangesAsync();
            return new { order.Id, Ordered = t0, order.ReleasedAt };
        });
        Assert.Contains(TatCalculator.Compute(new TatTimestamps { OrderedAt = target.Ordered, CollectedAt = target.Ordered.AddSeconds(1), ReceivedAt = target.Ordered.AddSeconds(2), ResultedAt = target.Ordered.AddSeconds(3) })
            .Stages.Take(3), s => s.Minutes == 0);

        await Json(await (await _f.HoklAsync("admin")).PostAsync($"{Base}/stand-console/prepare", null));

        var after = await Snapshot(target.Id);
        Assert.True(after.Collected - after.Ordered >= HoklLiveRepair.MinRealisticStage, $"забір: {after.Collected - after.Ordered}");
        Assert.True(after.Received - after.Collected >= HoklLiveRepair.MinRealisticStage, $"доставка: {after.Received - after.Collected}");
        Assert.True(after.Resulted - after.Received >= HoklLiveRepair.MinRealisticStage, $"аналіз: {after.Resulted - after.Received}");
        Assert.True(after.Started > after.Received && after.Started < after.Resulted, "початок аналізу — між прийомом і результатом");
        Assert.True(after.Verified >= after.Resulted && after.Verified <= after.Released, "верифікація — між результатом і видачею");
        // час замовлення й видачі (загальний TAT і ціль G1) — як були
        Assert.Equal(target.Ordered, after.Ordered);
        Assert.Equal(target.ReleasedAt, after.Released);

        // повторний прохід нічого не змінює; записи не додаються й не видаляються
        var countsBefore = await _f.InHoklAsync((sp, _) => sp.GetRequiredService<HoklDemoSeeder>().CountsAsync());
        await _f.InHoklAsync((sp, _) => sp.GetRequiredService<HoklLiveRepair>().SpreadCompressedTimelinesAsync(DateTime.UtcNow));
        Assert.Equal(after, await Snapshot(target.Id));
        Assert.Equal(countsBefore, await _f.InHoklAsync((sp, _) => sp.GetRequiredService<HoklDemoSeeder>().CountsAsync()));
    }

    [Fact]
    public void Timeline_map_is_monotonic_and_gives_each_simultaneous_stamp_its_own_anchor()
    {
        var t0 = new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);
        var old = new[] { t0, t0.AddSeconds(1), t0.AddSeconds(2), t0.AddSeconds(3), t0.AddMinutes(10), t0.AddMinutes(20) };
        var nw = new[] { t0, t0.AddMinutes(4), t0.AddMinutes(9), t0.AddMinutes(16), t0.AddMinutes(18), t0.AddMinutes(20) };
        for (var i = 0; i < old.Length; i++) Assert.Equal(nw[i], HoklLiveRepair.MapTimeline(old[i], old, nw));
        Assert.Equal(t0.AddMinutes(-5), HoklLiveRepair.MapTimeline(t0.AddMinutes(-5), old, nw));
        Assert.Equal(t0.AddMinutes(30), HoklLiveRepair.MapTimeline(t0.AddMinutes(30), old, nw));
        var xs = Enumerable.Range(0, 1300).Select(s => t0.AddSeconds(s)).ToList();
        var mapped = xs.Select(x => HoklLiveRepair.MapTimeline(x, old, nw)).ToList();
        Assert.Equal(mapped.OrderBy(x => x), mapped);
        // збіг кількох опорних міток — найпізніша (етап нульової тривалості)
        var tie = new[] { t0, t0, t0.AddMinutes(1), t0.AddMinutes(2), t0.AddMinutes(3), t0.AddMinutes(4) };
        Assert.Equal(nw[1], HoklLiveRepair.MapTimeline(t0, tie, nw));
    }

    private sealed record Timeline(DateTime Ordered, DateTime? Collected, DateTime? Received, DateTime? Resulted, DateTime? Started, DateTime? Verified, DateTime? Released);

    private Task<Timeline> Snapshot(string id) => _f.InHoklAsync((_, db) => db.Orders.AsNoTracking().Where(o => o.Id == id).Select(o => new Timeline(
        o.OrderDatetime, o.Samples.Min(s => s.CollectedAt), o.Samples.Min(s => s.ReceivedAt),
        o.Tests.Where(t => t.Result != null).Min(t => (DateTime?)t.Result!.EnteredAt), o.Tests.Min(t => t.AnalysisStartedAt),
        o.Tests.Where(t => t.Result != null).Max(t => t.Result!.VerifiedAt), o.ReleasedAt)).SingleAsync());
}
