// FR-PERF-027 (потік K4): «Рекомендації» зайнятості ресурсів будуються з чотирьох звітів (обладнання, персонал, пункти забору,
// реагенти), які сторінка водночас запитує й окремо. Раніше рекомендації перераховували всі чотири послідовно (≈1,9 с на стенді).
// Тепер: (1) у межах запиту чотири звіти рахуються паралельно, кожен у власній області DI зі своїм з'єднанням і транзакцією
// організації; (2) короткий кеш (Lab:Utilization:CacheSeconds, типово 30 с; 0 — вимкнено) за організацією, доступними
// підрозділами, параметрами й видом звіту: паралельні запити сторінки ділять одне обчислення, зокрема ще не завершене.
using MedLink.LIS.Api.Data;

namespace MedLink.LIS.Api.Services;

/// <summary>Короткий кеш звітів зайнятості: ключ — організація, підрозділи доступу, параметри й вид звіту; запис діє TTL, не переживає перезапуск.</summary>
public sealed class UtilizationResultCache
{
    public const int DefaultSeconds = 30;
    private const int MaxEntries = 256;
    private readonly Dictionary<string, (DateTime Expires, Task<object> Value)> _items = new();
    private readonly Func<DateTime> _now;
    public UtilizationResultCache() : this(() => DateTime.UtcNow) { }
    public UtilizationResultCache(Func<DateTime> now) { _now = now; }

    public async Task<T> GetOrAddAsync<T>(string key, TimeSpan ttl, Func<Task<T>> factory) where T : class
    {
        if (ttl <= TimeSpan.Zero) return await factory();
        Task<object> task;
        lock (_items)
        {
            var now = _now();
            if (_items.TryGetValue(key, out var hit) && hit.Expires > now && !hit.Value.IsFaulted && !hit.Value.IsCanceled) task = hit.Value;
            else
            {
                if (_items.Count >= MaxEntries) foreach (var kv in _items.Where(kv => kv.Value.Expires <= now).ToList()) _items.Remove(kv.Key);
                if (_items.Count >= MaxEntries) _items.Clear();
                task = Box(factory());
                _items[key] = (now + ttl, task);
            }
        }
        return (T)await task;
    }

    private static async Task<object> Box<T>(Task<T> task) where T : class => await task;
}

public sealed partial class UtilizationService
{
    private TimeSpan CacheTtl => TimeSpan.FromSeconds(_config?.GetValue<int?>("Lab:Utilization:CacheSeconds") ?? UtilizationResultCache.DefaultSeconds);

    private string CacheKey(string kind, UtilizationFilter f, UtilParams p)
    {
        var depts = _db.AllowedDepartmentIds is { } ids ? string.Join(",", ids.OrderBy(x => x, StringComparer.Ordinal)) : "*";
        return $"{_db.CurrentTenantId}|{depts}|{kind}|{p}|{f.AnalyzerId}";
    }

    /// <summary>
    /// Звіт виду kind: з короткого кешу (спільне, можливо ще незавершене, обчислення паралельних запитів сторінки) або обчисленням.
    /// isolated — обчислити у власній області DI (окреме з'єднання), щоб кілька звітів одного запиту рахувалися паралельно.
    /// Спільне кешоване обчислення завжди виконується у власній області: скасування запиту, що його почав, не зриває інших.
    /// </summary>
    private Task<T> SharedAsync<T>(string kind, UtilizationFilter f, UtilParams p, Func<UtilizationService, Task<T>> compute, bool isolated) where T : class
    {
        var ttl = _cache == null ? TimeSpan.Zero : CacheTtl;
        if (ttl <= TimeSpan.Zero) return isolated && _scopes != null ? InScopeAsync(compute) : compute(this);
        return _cache!.GetOrAddAsync(CacheKey(kind, f, p), ttl, () => _scopes != null ? InScopeAsync(compute) : compute(this));
    }

    private async Task<T> InScopeAsync<T>(Func<UtilizationService, Task<T>> compute)
    {
        await using var scope = _scopes!.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var svc = scope.ServiceProvider.GetRequiredService<UtilizationService>();
        return await db.RunInTenantAsync(() => compute(svc));
    }

    public async Task<EquipmentResult> EquipmentAsync(UtilizationFilter f, UtilParams? resolved = null)
    {
        var p = resolved ?? await ResolveAsync(f);
        return await SharedAsync("equipment", f, p, s => s.EquipmentCoreAsync(f, p), isolated: false);
    }

    public async Task<StaffResult> StaffAsync(UtilizationFilter f, UtilParams? resolved = null)
    {
        var p = resolved ?? await ResolveAsync(f);
        return await SharedAsync("staff", f, p, s => s.StaffCoreAsync(f, p), isolated: false);
    }

    public async Task<PointsResult> PointsAsync(UtilizationFilter f, UtilParams? resolved = null)
    {
        var p = resolved ?? await ResolveAsync(f);
        return await SharedAsync("points", f, p, s => s.PointsCoreAsync(f, p), isolated: false);
    }

    public async Task<ReagentForecastResult> ReagentForecastAsync(UtilizationFilter f, UtilParams? resolved = null)
    {
        var p = resolved ?? await ResolveAsync(f);
        return await SharedAsync("reagents", f, p, s => s.ReagentForecastCoreAsync(f, p), isolated: false);
    }

    /// <summary>Чотири звіти для рекомендацій — паралельно (кожен у власній області) або зі спільного кешу.</summary>
    private async Task<(EquipmentResult Eq, StaffResult Staff, PointsResult Points, ReagentForecastResult Reagents)> SourcesAsync(UtilizationFilter f, UtilParams p)
    {
        var eq = SharedAsync("equipment", f, p, s => s.EquipmentCoreAsync(f, p), isolated: true);
        var staff = SharedAsync("staff", f, p, s => s.StaffCoreAsync(f, p), isolated: true);
        var pts = SharedAsync("points", f, p, s => s.PointsCoreAsync(f, p), isolated: true);
        var rgt = SharedAsync("reagents", f, p, s => s.ReagentForecastCoreAsync(f, p), isolated: true);
        await Task.WhenAll(eq, staff, pts, rgt);
        return (await eq, await staff, await pts, await rgt);
    }
}
