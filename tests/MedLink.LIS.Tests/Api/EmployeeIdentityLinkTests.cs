using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

public sealed class ScriptedIdentityDirectory : IIdentityAccountDirectory
{
    public const string PickedUserId = "33333333-3333-4333-8333-333333333333";
    public IdentityAccountDraft? Last { get; private set; }
    public Func<IdentityAccountDraft, IdentityAccountLink>? Handle { get; set; }

    public Task<IdentityAccountLink> EnsureAsync(IdentityAccountDraft draft, CancellationToken cancellationToken = default)
    {
        Last = draft;
        if (Handle != null) return Task.FromResult(Handle(draft));
        return Task.FromResult(new IdentityAccountLink(PickedUserId, true, "picked@example.test", "+380509998877", "Петренко", "Петро", "Петрович"));
    }

    /// <summary>Логін наявного облікового запису; за замовчуванням — останній створений у тесті.</summary>
    public string? ExistingLogin { get; set; } = "owner.existing";

    public Task<string?> LoginOfAsync(string userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(ExistingLogin);
}

public sealed class EmployeeIdentityFactory : LisApiFactory
{
    public ScriptedIdentityDirectory Directory { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(Directory);
            services.AddSingleton<IIdentityAccountDirectory>(Directory);
        });
    }
}

public sealed class EmployeeIdentityLinkTests : IClassFixture<EmployeeIdentityFactory>
{
    private readonly EmployeeIdentityFactory _f;
    public EmployeeIdentityLinkTests(EmployeeIdentityFactory factory) => _f = factory;

    [Fact]
    public async Task Employee_without_a_login_stays_local()
    {
        _f.Directory.Handle = null;
        var before = _f.Directory.Last;
        var admin = _f.As(DemoDataSeeder.Admin);
        var created = await Json(await admin.PostAsJsonAsync("/api/v1/lab/dictionaries/employees", new { fullName = "Локальний Співробітник Тест", labRoles = new[] { "LAB_TECHNICIAN" } }));
        Assert.False(created["identityLinked"]!.GetValue<bool>());
        Assert.Same(before, _f.Directory.Last);
        var personUserId = await PersonUserId(created["id"]!.GetValue<string>());
        Assert.True(string.IsNullOrEmpty(personUserId));
    }

    [Fact]
    public async Task Existing_identity_login_is_stored_and_blank_contacts_are_filled()
    {
        _f.Directory.Handle = null;
        var admin = _f.As(DemoDataSeeder.Admin);
        var created = await Json(await admin.PostAsJsonAsync("/api/v1/lab/dictionaries/employees", new
        {
            fullName = "Петренко Петро Петрович",
            labRoles = new[] { "LAB_TECHNICIAN" },
            identityLogin = "petro.identity"
        }));

        Assert.True(created["identityLinked"]!.GetValue<bool>());
        Assert.Equal("picked@example.test", created["email"]!.GetValue<string>());
        Assert.Equal("+380509998877", created["phone"]!.GetValue<string>());
        Assert.Equal(ScriptedIdentityDirectory.PickedUserId, await PersonUserId(created["id"]!.GetValue<string>()));
        Assert.Equal("petro.identity", _f.Directory.Last!.Login);
        Assert.Equal("43215678", _f.Directory.Last.SubjectId);
        Assert.Equal("Петро", _f.Directory.Last.FirstName);
        Assert.Equal("Петренко", _f.Directory.Last.LastName);
    }

    [Fact]
    public async Task Same_identity_user_cannot_be_linked_twice()
    {
        var userId = Guid.NewGuid().ToString();
        _f.Directory.Handle = _ => new IdentityAccountLink(userId, true, "twice@example.test", null, null, null, null);
        var admin = _f.As(DemoDataSeeder.Admin);
        await Json(await admin.PostAsJsonAsync("/api/v1/lab/dictionaries/employees", new
        {
            fullName = "Перший Двічі Тест",
            labRoles = new[] { "LAB_TECHNICIAN" },
            email = "twice@example.test",
            identityLogin = "twice.one"
        }));
        var response = await admin.PostAsJsonAsync("/api/v1/lab/dictionaries/employees", new
        {
            fullName = "Другий Двічі Тест",
            labRoles = new[] { "LAB_TECHNICIAN" },
            email = "twice-other@example.test",
            identityLogin = "twice.two"
        });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task New_identity_password_is_passed_to_the_directory()
    {
        _f.Directory.Handle = draft => new IdentityAccountLink(Guid.NewGuid().ToString(), false, draft.Email, draft.Phone, draft.LastName, draft.FirstName, draft.MiddleName);
        var admin = _f.As(DemoDataSeeder.Admin);
        var created = await Json(await admin.PostAsJsonAsync("/api/v1/lab/dictionaries/employees", new
        {
            fullName = "Новий Обліковий Запис",
            labRoles = new[] { "REGISTRAR" },
            email = "new.account@example.test",
            identityLogin = "new.account",
            identityPassword = "Secret1"
        }));
        Assert.True(created["identityLinked"]!.GetValue<bool>());
        Assert.Equal("Secret1", _f.Directory.Last!.Password);
        Assert.False(string.IsNullOrEmpty(await PersonUserId(created["id"]!.GetValue<string>())));
    }

    private async Task<string?> PersonUserId(string employeeId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        using var tenant = TestTenantScope.Enter(db, _f.TenantId);
        return await db.Employees.AsNoTracking().Where(e => e.Id == employeeId).Select(e => e.Person!.UserId).SingleAsync();
    }

    private static async Task<JsonNode> Json(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {response.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }
}
