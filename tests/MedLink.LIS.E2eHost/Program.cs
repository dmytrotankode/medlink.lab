using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Tests.Api;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

if (args.Length < 2 || !int.TryParse(args[0], out var port) || port <= 0)
{
    Console.Error.WriteLine("Використання: MedLink.LIS.E2eHost <порт> <файл користувачів.json>");
    return 2;
}
var usersFile = Path.GetFullPath(args[1]);
var contentRoot = Directory.CreateTempSubdirectory("medlink-e2ehost-").FullName;

var factory = new LisApiFactory();
var database = new NpgsqlConnectionStringBuilder(factory.OwnerConnectionString).Database;
Console.WriteLine($"E2E host database {database}");
try
{
    var roles = new Dictionary<string, string>
    {
        [LabRoles.Admin] = DemoDataSeeder.Admin, [LabRoles.Doctor] = DemoDataSeeder.Doctor, [LabRoles.Technician] = DemoDataSeeder.Technician,
        [LabRoles.Phlebotomist] = DemoDataSeeder.Nurse, [LabRoles.LogisticsMan] = DemoDataSeeder.Courier, [LabRoles.Registrar] = DemoDataSeeder.Registrar
    };
    var users = new Dictionary<string, string>();
    foreach (var (role, employeeId) in roles)
    {
        var me = JsonNode.Parse(await factory.As(employeeId).GetStringAsync("/api/v1/lab/context/me"));
        var labRoles = me?["employee"]?["labRoles"]?.AsArray().Select(r => r!.GetValue<string>()).ToList() ?? new List<string>();
        if (!labRoles.Contains(role)) throw new InvalidOperationException($"Тестовий користувач {employeeId}: ролі {string.Join(", ", labRoles)}, очікувалась {role}");
        users[role] = LisApiFactory.IdentityFor(employeeId);
    }
    File.WriteAllText(usersFile, JsonSerializer.Serialize(new { database, tenantId = factory.TenantId, users }, new JsonSerializerOptions { WriteIndented = true }));

    var upstream = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
    var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = contentRoot });
    builder.Configuration.Sources.Clear();
    builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Kestrel:Endpoints:Http:Url"] = $"http://127.0.0.1:{port}" });
    builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
    builder.Logging.ClearProviders();
    var app = builder.Build();
    var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Host", "Connection", "Transfer-Encoding", "Keep-Alive", "Content-Length", "Content-Type" };
    app.Run(async context =>
    {
        var request = new HttpRequestMessage(new HttpMethod(context.Request.Method), context.Request.Path + context.Request.QueryString);
        if (context.Request.ContentLength > 0 || context.Request.Headers.ContainsKey("Transfer-Encoding"))
        {
            var buffer = new MemoryStream();
            await context.Request.Body.CopyToAsync(buffer);
            request.Content = new ByteArrayContent(buffer.ToArray());
            if (context.Request.ContentType != null) request.Content.Headers.TryAddWithoutValidation("Content-Type", context.Request.ContentType);
        }
        foreach (var h in context.Request.Headers)
            if (!skip.Contains(h.Key)) request.Headers.TryAddWithoutValidation(h.Key, h.Value.ToArray());
        using var response = await upstream.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);
        context.Response.StatusCode = (int)response.StatusCode;
        foreach (var h in response.Headers.Concat(response.Content.Headers))
            if (!skip.Contains(h.Key) || h.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)) context.Response.Headers[h.Key] = h.Value.ToArray();
        await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
    });
    await app.StartAsync();
    foreach (var address in app.Urls) Console.WriteLine($"E2E host listening {address}");
    if (app.Urls.Any(u => !u.StartsWith($"http://127.0.0.1:{port}")))
    {
        await app.StopAsync();
        return 3;
    }
    _ = Task.Run(async () =>
    {
        while (await Console.In.ReadLineAsync() != null) { }
        app.Lifetime.StopApplication();
    });
    await app.WaitForShutdownAsync();
    return 0;
}
finally
{
    factory.Dispose();
    Console.WriteLine($"E2E host database {database} dropped");
    try { Directory.Delete(contentRoot, true); } catch (IOException) { }
}
