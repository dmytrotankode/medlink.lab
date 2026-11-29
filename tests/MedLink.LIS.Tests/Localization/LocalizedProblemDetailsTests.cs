using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
using MedLink.LIS.Api.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

public class LocalizedProblemDetailsTests : IClassFixture<LisApiFactory>
{
    private readonly LisApiFactory _f;

    public LocalizedProblemDetailsTests(LisApiFactory f) => _f = f;

    private static IConfiguration HiddenStackTraceConfiguration() =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [ProblemDetailsMiddleware.IncludeStackTraceKey] = "false"
        }).Build();

    private static async Task<(int Status, JsonNode Body, string Raw)> MapAsync(Exception exception)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/lab/orders";
        context.Request.Method = "POST";
        context.Response.Body = new MemoryStream();
        await new ProblemDetailsMiddleware(_ => throw exception, NullLogger<ProblemDetailsMiddleware>.Instance, HiddenStackTraceConfiguration()).InvokeAsync(context);
        context.Response.Body.Position = 0;
        var raw = await new StreamReader(context.Response.Body).ReadToEndAsync();
        return (context.Response.StatusCode, JsonNode.Parse(raw)!, raw);
    }

    [Fact]
    public async Task Foreign_object_returns_404_with_the_localized_title_and_detail()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var code = "ISO" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();

        var response = await adminB.PostAsJsonAsync("/api/v1/lab/sections", new { code, name = "Чужий підрозділ", sectionType = "OTHER", departmentId = _f.DivisionId(DemoDataSeeder.DeptCode) });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        var body = JsonNode.Parse(raw)!;
        Assert.Equal(ApiText.Errors.NotFoundTitle, body["title"]!.GetValue<string>());
        Assert.Equal(ApiText.Errors.NotFoundDetail, body["detail"]!.GetValue<string>());
        Assert.Equal(404, body["status"]!.GetValue<int>());
        Assert.Equal("https://httpstatuses.com/404", body["type"]!.GetValue<string>());
        Assert.Equal("/api/v1/lab/sections", body["instance"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(body["traceId"]!.GetValue<string>()));
        Assert.DoesNotContain("lab_section", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_f.DivisionId(DemoDataSeeder.DeptCode), raw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Missing_organization_returns_400_with_code_and_localized_text()
    {
        var (status, body, _) = await MapAsync(new InvalidOperationException("wrapped", new TenantNotSetException()));

        Assert.Equal(400, status);
        Assert.Equal(ApiText.Errors.TenantRequiredTitle, body["title"]!.GetValue<string>());
        Assert.Equal(ApiText.Errors.TenantRequiredDetail, body["detail"]!.GetValue<string>());
        Assert.Equal(ProblemDetailsMiddleware.TenantRequiredCode, body["code"]!.GetValue<string>());
        Assert.Equal(400, body["status"]!.GetValue<int>());
        Assert.Equal("/api/v1/lab/orders", body["instance"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(body["traceId"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Failed_save_returns_409_with_generic_text_and_hides_the_database_detail()
    {
        var exception = new DbUpdateException("save", new PostgresException("duplicate key value violates unique constraint \"ix_lab_order_code\"", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation));

        var (status, body, raw) = await MapAsync(exception);

        Assert.Equal(409, status);
        Assert.Equal(ApiText.Errors.SaveFailedTitle, body["title"]!.GetValue<string>());
        Assert.Equal(ApiText.Errors.SaveFailedDetail, body["detail"]!.GetValue<string>());
        Assert.DoesNotContain("ix_lab_order_code", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("constraint", raw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Foreign_department_reference_is_also_a_localized_404()
    {
        var (status, body, raw) = await MapAsync(new DepartmentNotAllowedException("0d000000-0000-0000-0000-000000000002"));

        Assert.Equal(404, status);
        Assert.Equal(ApiText.Errors.NotFoundTitle, body["title"]!.GetValue<string>());
        Assert.Equal(ApiText.Errors.NotFoundDetail, body["detail"]!.GetValue<string>());
        Assert.DoesNotContain("0d000000", raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unhandled_exception_returns_a_generic_detail_without_the_technical_text()
    {
        var (status, body, raw) = await MapAsync(new InvalidOperationException("Npgsql: relation \"lab_order\" does not exist"));

        Assert.Equal(500, status);
        Assert.Equal(ApiText.Errors.InternalTitle, body["title"]!.GetValue<string>());
        Assert.Equal(ApiText.Errors.InternalDetail, body["detail"]!.GetValue<string>());
        Assert.DoesNotContain("Npgsql", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("lab_order", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("does not exist", raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_api_route_returns_404_with_the_path_in_a_localized_detail()
    {
        var client = await _f.AsAsync(await _f.CreateTenantAsync());
        var response = await client.GetAsync("/api/__missing__");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal(ApiText.Errors.NotFoundTitle, body["title"]!.GetValue<string>());
        Assert.Contains("/api/__missing__", body["detail"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("/api/__missing__", body["instance"]!.GetValue<string>());
    }

    [Fact]
    public async Task Empty_body_on_an_existing_endpoint_returns_400_with_localized_validation_text()
    {
        var client = await _f.AsAsync(await _f.CreateTenantAsync());
        var response = await client.PostAsync("/api/v1/lab/sections", new StringContent(string.Empty, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal(ApiText.Errors.ValidationTitle, body["title"]!.GetValue<string>());
        Assert.Equal(ApiText.Errors.ValidationDetail, body["detail"]!.GetValue<string>());
        Assert.NotNull(body["errors"]);
        Assert.True(body["errors"]!.AsObject().Count > 0);
    }
}
