// FR-PERF-027 (потік K4): сторінка «Зайнятість ресурсів» водночас запитує чотири звіти й рекомендації. З увімкненим коротким кешем
// паралельні запити ділять обчислення, а рекомендації будуються з тих самих звітів; повторний запит у межах TTL дає той самий результат.
using System.Net;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

public sealed class UtilizationCacheApiFactory : LisApiFactory
{
    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?> { ["Lab:Utilization:CacheSeconds"] = "30" };
}

public class UtilizationSharedApiTests : IClassFixture<UtilizationCacheApiFactory>
{
    private const string Base = "/api/v1/lab/utilization/";
    private readonly UtilizationCacheApiFactory _f;
    public UtilizationSharedApiTests(UtilizationCacheApiFactory f) => _f = f;

    [Fact, Trait("TZ", "FR-PERF-027")]
    public async Task Parallel_page_requests_share_reports_and_recommendations_stay_consistent()
    {
        var o = await ReceivedOrder(_f, new[] { "GLU" });
        await Enter(_f, DemoDataSeeder.Technician, o, "GLU", 5.2);
        var admin = _f.As(DemoDataSeeder.Admin);
        var q = $"?from={DateTime.UtcNow.AddDays(-13):yyyy-MM-dd}&to={DateTime.UtcNow:yyyy-MM-dd}";
        var sections = new[] { "equipment", "staff", "collection-points", "forecast/reagents", "recommendations" };

        var responses = await Task.WhenAll(sections.Select(s => admin.GetAsync(Base + s + q)));
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var bodies = await Task.WhenAll(responses.Select(r => r.Content.ReadAsStringAsync()));

        // повтор у межах TTL — ті самі звіти й рекомендації (спільне обчислення, а не нове)
        for (var i = 0; i < sections.Length; i++)
            Assert.Equal(bodies[i], await admin.GetStringAsync(Base + sections[i] + q));

        // рекомендації посилаються на прилади звіту обладнання того ж періоду
        var equipmentIds = JsonNode.Parse(bodies[0])!["rows"]!.AsArray().Select(r => r!["id"]!.GetValue<string>()).ToHashSet();
        var items = JsonNode.Parse(bodies[4])!["items"]!.AsArray();
        Assert.All(items.Where(x => x!["resourceType"]!.GetValue<string>() == "EQUIPMENT" && x["resourceId"] != null), x => Assert.Contains(x!["resourceId"]!.GetValue<string>(), equipmentIds));
    }
}
