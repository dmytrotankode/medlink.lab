// Фонові проходи по організаціях (критичні результати, доставка в МІС, сповіщення, ЕСОЗ, очищення журналів):
// збій в одній організації журналюється і не зупиняє прохід для решти. Інакше одна організація з «поганими» даними
// щоразу обривала прохід, і організації після неї в списку не отримували сповіщень.
namespace MedLink.LIS.Api.Tenancy;

public static class TenantPass
{
    /// <summary>
    /// Виконує <paramref name="run"/> для кожної організації й підсумовує результати через <paramref name="add"/>.
    /// <paramref name="isolateFailures"/> = false (прохід однієї організації на вимогу, тести) — помилка прокидається як раніше.
    /// </summary>
    public static async Task<T> EachAsync<T>(IEnumerable<string> tenantIds, ILogger log, string pass, Func<string, Task<T>> run, Func<T, T, T> add, T seed,
        bool isolateFailures, CancellationToken ct)
    {
        var total = seed;
        foreach (var tenantId in tenantIds)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                total = add(total, await run(tenantId));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (isolateFailures)
            {
                log.LogError(ex, "Фоновий прохід «{Pass}»: збій в організації {TenantId}; решта організацій обробляється далі", pass, tenantId);
            }
        }
        return total;
    }

    public static Task<int> SumAsync(IEnumerable<string> tenantIds, ILogger log, string pass, Func<string, Task<int>> run, bool isolateFailures, CancellationToken ct) =>
        EachAsync(tenantIds, log, pass, run, (a, b) => a + b, 0, isolateFailures, ct);
}
