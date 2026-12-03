// FR-PERF-027 (потік K4): короткий кеш звітів зайнятості — паралельні запити сторінки ділять одне (можливо ще незавершене) обчислення.
using MedLink.LIS.Api.Services;

namespace MedLink.LIS.Tests.Services;

public class UtilizationResultCacheTests
{
    private sealed class Box { public int N { get; init; } }

    [Fact, Trait("TZ", "FR-PERF-027")]
    public async Task Concurrent_requests_share_one_in_flight_computation_until_ttl_expires()
    {
        var now = DateTime.UtcNow;
        var cache = new UtilizationResultCache(() => now);
        var calls = 0;
        var gate = new TaskCompletionSource();
        async Task<Box> Slow() { var n = Interlocked.Increment(ref calls); await gate.Task; return new Box { N = n }; }

        // два запити до завершення першого обчислення — одне обчислення, той самий результат
        var first = cache.GetOrAddAsync("t|*|equipment|p", TimeSpan.FromSeconds(30), Slow);
        var second = cache.GetOrAddAsync("t|*|equipment|p", TimeSpan.FromSeconds(30), Slow);
        gate.SetResult();
        Assert.Same(await first, await second);
        Assert.Equal(1, calls);

        // інший ключ (інший вид звіту, організація чи доступні підрозділи) — окреме обчислення
        Assert.Equal(2, (await cache.GetOrAddAsync("t|*|staff|p", TimeSpan.FromSeconds(30), Slow)).N);
        Assert.Equal(3, (await cache.GetOrAddAsync("t|d1|equipment|p", TimeSpan.FromSeconds(30), Slow)).N);

        // після TTL — нове обчислення
        now = now.AddSeconds(31);
        Assert.Equal(4, (await cache.GetOrAddAsync("t|*|equipment|p", TimeSpan.FromSeconds(30), Slow)).N);
        // нульовий TTL — кешу немає
        Assert.Equal(5, (await cache.GetOrAddAsync("t|*|equipment|p", TimeSpan.Zero, Slow)).N);
        Assert.Equal(6, (await cache.GetOrAddAsync("t|*|equipment|p", TimeSpan.Zero, Slow)).N);
    }

    [Fact, Trait("TZ", "FR-PERF-027")]
    public async Task Failed_computation_is_not_reused()
    {
        var cache = new UtilizationResultCache();
        var calls = 0;
        Task<Box> Fails() { calls++; return Task.FromException<Box>(new InvalidOperationException("збій")); }
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetOrAddAsync("k", TimeSpan.FromSeconds(30), Fails));
        Assert.Equal(7, (await cache.GetOrAddAsync("k", TimeSpan.FromSeconds(30), () => Task.FromResult(new Box { N = 7 }))).N);
        Assert.Equal(1, calls);
    }
}
