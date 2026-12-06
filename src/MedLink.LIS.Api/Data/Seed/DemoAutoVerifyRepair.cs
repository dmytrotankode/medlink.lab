// =============================================================================
// A5 (хвиля 0, 05.12.2026): у демо-даних немає автоверифікованих результатів поза нормою.
// Генератори вже не створюють таких результатів; цей ремонт один раз виправляє раніше засіяні стенди:
// автоверифіковане відхилення стає верифікованим лікарем (за правилом лабораторії відхилення верифікує людина).
// =============================================================================
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

public static class DemoAutoVerifyRepair
{
    /// <summary>Маркер ремонту для демо-історії BI (<see cref="DemoAnalyticsSeeder"/>).</summary>
    public const string AnalyticsMarker = "demo.w0.noautodev";

    private static readonly string[] Deviations = { ResultFlags.Low, ResultFlags.High, ResultFlags.Abnormal, ResultFlags.CritLow, ResultFlags.CritHigh };

    /// <summary>Переводить автоверифіковані відхилення поточного тенанта у верифіковані лікарем <paramref name="doctorId"/>. Повертає кількість.</summary>
    public static async Task<int> RunAsync(LisDbContext db, string doctorId, ILogger log)
    {
        var ids = await db.Results.Where(r => r.IsAutoVerified && Deviations.Contains(r.Flag)).Select(r => r.OrderTestId).ToListAsync();
        foreach (var chunk in ids.Chunk(500))
        {
            var part = chunk.ToList();
            await db.Results.Where(r => part.Contains(r.OrderTestId)).ExecuteUpdateAsync(u => u
                .SetProperty(r => r.IsAutoVerified, false).SetProperty(r => r.VerifiedById, doctorId).SetProperty(r => r.AutoVerifyBlockReason, (string?)null));
            await db.OrderTests.Where(t => part.Contains(t.Id) && t.Status == OrderTestStatuses.AutoVerified).ExecuteUpdateAsync(u => u.SetProperty(t => t.Status, OrderTestStatuses.Verified));
        }
        if (ids.Count > 0) log.LogInformation("Демо-дані: {Count} автоверифікованих відхилень переведено у верифіковані лікарем", ids.Count);
        return ids.Count;
    }
}
