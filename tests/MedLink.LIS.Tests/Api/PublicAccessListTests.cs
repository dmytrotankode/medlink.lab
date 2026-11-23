using System.Net;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class PublicAccessListTests
{
    private readonly LisApiFactory _f;
    public PublicAccessListTests(LisApiFactory f) => _f = f;

    private List<(string Route, bool Anonymous)> LabEndpoints()
    {
        _f.CreateClient();
        return _f.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(e => (Route: e.RoutePattern.RawText!.TrimStart('/'), Anonymous: e.Metadata.GetMetadata<IAllowAnonymous>() != null))
            .Where(e => e.Route.StartsWith(PublicAccess.ApiPrefix, StringComparison.OrdinalIgnoreCase))
            .Distinct().ToList();
    }

    [Fact]
    public void Every_anonymous_lab_endpoint_is_on_the_public_list_and_no_other()
    {
        var endpoints = LabEndpoints();
        var unlisted = endpoints.Where(e => e.Anonymous && PublicAccess.Find(e.Route) == null).Select(e => e.Route).ToList();
        var listedButSignedIn = endpoints.Where(e => !e.Anonymous && PublicAccess.Find(e.Route) != null).Select(e => e.Route).ToList();
        var unused = PublicAccess.Routes.Where(r => !endpoints.Any(e => e.Anonymous && PublicAccess.Find(e.Route) == r)).Select(r => r.RoutePrefix).ToList();
        Assert.True(unlisted.Count == 0, "Публічний маршрут поза списком: " + string.Join("; ", unlisted));
        Assert.True(listedButSignedIn.Count == 0, "Маршрут зі списку вимагає входу: " + string.Join("; ", listedButSignedIn));
        Assert.True(unused.Count == 0, "Запис списку без маршруту: " + string.Join("; ", unused));
        Assert.Contains(endpoints, e => e.Anonymous && e.Route == "api/v1/lab/queue/public/{tenantId:guid}/board");
        Assert.Contains(endpoints, e => e.Anonymous && e.Route == "api/v1/lab/queue/public/tickets/{accessCode}");
        Assert.Equal(LabModules.Queue, PublicAccess.Find("api/v1/lab/queue/public/tickets/{accessCode}")!.Module);
    }

    [Fact]
    public async Task Queue_desk_and_setup_endpoints_are_not_public()
    {
        var anon = _f.CreateClient();
        foreach (var path in new[] { "queue/tickets", "queue/services", "queue/rooms", "queue/report" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/" + PublicAccess.ApiPrefix + path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsync("/api/v1/lab/queue/call-next", new StringContent("{}", System.Text.Encoding.UTF8, "application/json"))).StatusCode);
    }
}
