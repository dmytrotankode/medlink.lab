using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Localization;
using MedLink.LIS.Api.Services.Identity;
using MedLink.LIS.Api.Services.Mis;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

public sealed class FakeMisDirectory : IMisDirectory
{
    public List<MisOrganizationSummary> Organizations { get; } = new();
    public Dictionary<string, MisOrganizationBundle> Bundles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<MisEmployeeSummary>> AccountlessEmployees { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, MisEmployeeBundle> EmployeeBundles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> BundleErrors { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Скільки разів читали список організацій і пакет: сторінка не має читати пакети.</summary>
    public int OrganizationsCalls { get; private set; }
    public Dictionary<string, int> PackageCalls { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Task<IReadOnlyList<MisOrganizationSummary>> OrganizationsAsync(string? baseUrl, CancellationToken cancellationToken = default)
    {
        OrganizationsCalls++;
        return Task.FromResult<IReadOnlyList<MisOrganizationSummary>>(Organizations);
    }

    public async Task<MisOrganizationBundle?> OrganizationAsync(string organizationId, string? baseUrl, CancellationToken cancellationToken = default) =>
        (await OrganizationPackageAsync(organizationId, baseUrl, cancellationToken))?.Bundle;

    public Task<MisOrganizationPackage?> OrganizationPackageAsync(string organizationId, string? baseUrl, CancellationToken cancellationToken = default)
    {
        PackageCalls.TryGetValue(organizationId, out var count);
        PackageCalls[organizationId] = count + 1;
        if (BundleErrors.Contains(organizationId))
            throw new LisException(400, "МІС", "МІС повернула помилку 400");
        if (!Bundles.TryGetValue(organizationId, out var bundle)) return Task.FromResult<MisOrganizationPackage?>(null);
        var prefix = organizationId + ":";
        var employees = EmployeeBundles
            .Where(pair => pair.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(pair => pair.Value)
            .Where(row => !string.IsNullOrWhiteSpace(row.EhdEmployee?.EhealthId))
            .ToList();
        return Task.FromResult<MisOrganizationPackage?>(new MisOrganizationPackage { Bundle = bundle, Employees = employees });
    }

    public Task<IReadOnlyList<MisEmployeeSummary>> EmployeesWithoutAccountAsync(string organizationId, string? baseUrl, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MisEmployeeSummary>>(AccountlessEmployees.TryGetValue(organizationId, out var rows) ? rows : new List<MisEmployeeSummary>());

    public Task<MisEmployeeBundle?> EmployeeAsync(string organizationId, string employeeId, string? baseUrl, CancellationToken cancellationToken = default) =>
        Task.FromResult(EmployeeBundles.TryGetValue(organizationId + ":" + employeeId, out var bundle) ? bundle : null);
}

public sealed class GlobalAdminApiFactory : LisApiFactory
{
    public FakeMisDirectory Directory { get; } = new();
    public ScriptedIdentityDirectory Identity { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            Replace<IMisDirectory>(services, Directory);
            Replace<IIdentityAccountDirectory>(services, Identity);
        });
    }

    private static void Replace<TService>(IServiceCollection services, TService instance) where TService : class
    {
        foreach (var descriptor in services.Where(d => d.ServiceType == typeof(TService)).ToList()) services.Remove(descriptor);
        services.AddSingleton(instance);
    }

    public async Task<HttpClient> GlobalAdminAsync()
    {
        var client = AsIdentity(DemoDataSeeder.GlobalAdminIdentityUserId);
        var response = await client.PostAsync("/api/account/try-authenticate/", null);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(await response.Content.ReadAsStringAsync());
        return client;
    }
}

[CollectionDefinition("global-admin")]
public sealed class GlobalAdminCollection : ICollectionFixture<GlobalAdminApiFactory> { }

[Collection("global-admin")]
public class GlobalAdminOrganizationApiTests
{
    private readonly GlobalAdminApiFactory _f;
    public GlobalAdminOrganizationApiTests(GlobalAdminApiFactory factory) => _f = factory;

    [Fact]
    public async Task Non_admin_is_forbidden_and_the_list_does_not_create_an_organization()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = OrganizationBundle(organizationId);
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = organizationId, Caption = bundle.Organization.Caption, Edrpou = "55667788", EhealthId = "legal-1" });
        _f.Directory.Bundles[organizationId] = bundle;

        var technician = _f.As(DemoDataSeeder.Technician);
        await Problem(await technician.GetAsync("/api/global-admin/organizations"), HttpStatusCode.Forbidden, GlobalAdminControllerForbidden.Organization);
        await Problem(await technician.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }), HttpStatusCode.Forbidden, GlobalAdminControllerForbidden.Organization);
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == organizationId));
        }

        var admin = await _f.GlobalAdminAsync();
        var list = await Json(await admin.GetAsync("/api/global-admin/organizations"));
        Assert.Contains(OrganizationRows(list), row => row!["id"]!.GetValue<string>() == organizationId);
        // Відкриття сторінки лише читає список: жодного пакета і жодного запису.
        Assert.Equal(0, _f.Directory.PackageCalls.GetValueOrDefault(organizationId));
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == organizationId));
        }

        var created = await Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));
        Assert.Equal(organizationId, created["organizationId"]!.GetValue<string>());
        Assert.Equal(1, _f.Directory.PackageCalls[organizationId]);
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            Assert.Equal(3, await db.RunAsTenantAsync(organizationId, () => db.MisDepartments.CountAsync(d => d.OrganizationId == organizationId && d.RecordState == RecordStates.Active)));
            Assert.Equal(1, await db.RunAsTenantAsync(organizationId, () => db.Employees.CountAsync(e => e.OrganizationId == organizationId && e.RecordState == RecordStates.Active)));
        }

        bundle.Organization.Caption = "Клініка після оновлення";
        _f.Directory.Organizations.Single(row => row.Id == organizationId).Caption = bundle.Organization.Caption;
        var again = await Json(await admin.GetAsync("/api/global-admin/organizations"));
        Assert.Contains(OrganizationRows(again), row => row!["id"]!.GetValue<string>() == organizationId && row["caption"]!.GetValue<string>() == "Клініка після оновлення");
        // Список більше не оновлює збережену організацію: назва в лабораторії змінюється лише через POST.
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            Assert.Equal(1, await db.MisOrganizations.AsNoTracking().CountAsync(o => o.Id == organizationId));
            Assert.NotEqual("Клініка після оновлення", (await db.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == organizationId)).Caption);
        }

        var repeated = await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId });
        Assert.NotEqual(HttpStatusCode.Conflict, repeated.StatusCode);
        await Json(repeated);
        Assert.Equal(2, _f.Directory.PackageCalls[organizationId]);

        _f.Directory.Organizations.RemoveAll(row => row.Id == organizationId);
        var hidden = await Json(await admin.GetAsync("/api/global-admin/organizations"));
        // Організація лишається в лабораторії, тому рядок у списку є, але позначений як відсутній у МІС.
        var missing = OrganizationRows(hidden).Single(row => row!["id"]!.GetValue<string>() == organizationId)!;
        Assert.False(missing["inMis"]!.GetValue<bool>());
        Assert.Equal(ApiText.Mis.ValidationOrganizationMissingInMis, missing["missingReason"]!.GetValue<string>());
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var stored = await db.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == organizationId);
            Assert.Equal(RecordStates.Active, stored.RecordState);
        }
    }

    [Fact]
    public async Task A_saved_mis_address_survives_and_a_blank_address_is_rejected()
    {
        const string otherMis = "https://other.example/api";
        var organizationId = Guid.NewGuid().ToString();
        var bundle = OrganizationBundle(organizationId);
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = organizationId, Caption = bundle.Organization.Caption, Edrpou = "55667788", EhealthId = "legal-1" });
        _f.Directory.Bundles[organizationId] = bundle;

        var createdId = Guid.NewGuid().ToString();
        _f.Directory.Bundles[createdId] = OrganizationBundle(createdId);

        var technician = _f.As(DemoDataSeeder.Technician);
        var admin = await _f.GlobalAdminAsync();
        // Створення не створює рядок адреси, доки адміністратор її не зберіг: організація не має її в лабораторії.
        await Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId = createdId }));
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            // Імпорт не створює рядок адреси: він з'являється лише коли адміністратор зберігає адресу.
            Assert.False(await db.MisOrganizationAddresses.AsNoTracking().AnyAsync(a => a.OrganizationId == createdId));
        }

        var list = await Json(await admin.GetAsync("/api/global-admin/organizations"));
        // Збереженої адреси ще немає: список показує рядок МІС без адреси.
        Assert.Null(OrganizationRows(list).Single(item => item!["id"]!.GetValue<string>() == organizationId)!["misBaseUrl"]);

        await Problem(
            await technician.PutAsJsonAsync($"/api/global-admin/organizations/{organizationId}/mis", new { baseUrl = otherMis }),
            HttpStatusCode.Forbidden,
            GlobalAdminControllerForbidden.MisAddress);
        await Problem(
            await admin.PutAsJsonAsync($"/api/global-admin/organizations/{organizationId}/mis", new { baseUrl = "   " }),
            HttpStatusCode.BadRequest,
            MisBaseAddress.AddressIsRequired);

        var saved = await Json(await admin.PutAsJsonAsync($"/api/global-admin/organizations/{organizationId}/mis", new { baseUrl = "  " + otherMis + "  " }));
        Assert.Equal(otherMis, saved["misBaseUrl"]!.GetValue<string>());

        var again = await Json(await admin.GetAsync("/api/global-admin/organizations"));
        Assert.Equal(otherMis, OrganizationRows(again).Single(item => item!["id"]!.GetValue<string>() == organizationId)!["misBaseUrl"]!.GetValue<string>());
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            // Адреса зберігається в окремій таблиці, а не в org_organization.
            Assert.Equal(otherMis, (await db.MisOrganizationAddresses.AsNoTracking().SingleAsync(a => a.OrganizationId == organizationId)).BaseUrl);
            Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == organizationId));
        }
    }

    [Fact]
    public async Task One_unread_organization_does_not_break_the_list_and_a_non_admin_stays_forbidden()
    {
        var firstId = Guid.NewGuid().ToString();
        var secondId = Guid.NewGuid().ToString();
        var failedId = Guid.NewGuid().ToString();
        var first = OrganizationBundle(firstId);
        var second = OrganizationBundle(secondId);
        first.Organization.Caption = "Перша клініка";
        second.Organization.Caption = "Друга клініка";
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = firstId, Caption = first.Organization.Caption, Edrpou = "55667788", EhealthId = "legal-1" });
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = failedId, Caption = "Збійна клініка", Edrpou = "11112222", EhealthId = "legal-bad" });
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = secondId, Caption = second.Organization.Caption, Edrpou = "55667788", EhealthId = "legal-1" });
        _f.Directory.Bundles[firstId] = first;
        _f.Directory.Bundles[secondId] = second;
        _f.Directory.BundleErrors.Add(failedId);
        // Організація вже була в лабораторії з попереднього створення: саме такий рядок адміністратор має виправити.
        using (var seed = _f.Services.CreateScope())
        {
            var seedDb = seed.ServiceProvider.GetRequiredService<LisDbContext>();
            var actor = new CurrentEmployee();
            actor.Set(new OrgEmployee { Id = Guid.NewGuid().ToString(), Caption = "Автор імпорту" }, Guid.NewGuid().ToString(), null);
            var seeded = OrganizationBundle(failedId);
            seeded.Organization.Caption = "Збережена до збою";
            await new OrganizationImportService(seedDb, actor).UpsertAsync(seeded);
        }
        try
        {
            var technician = _f.As(DemoDataSeeder.Technician);
            await Problem(await technician.GetAsync("/api/global-admin/organizations"), HttpStatusCode.Forbidden, GlobalAdminControllerForbidden.Organization);

            var admin = await _f.GlobalAdminAsync();
            // Перший і другий рядки створюються окремим POST: список сам нічого не створює.
            await Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId = firstId }));
            await Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId = secondId }));

            var response = await admin.GetAsync("/api/global-admin/organizations");
            var body = await Json(response);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var rows = OrganizationRows(body);
            Assert.Contains(rows, row => row!["id"]!.GetValue<string>() == firstId && row["caption"]!.GetValue<string>() == "Перша клініка");
            Assert.Contains(rows, row => row!["id"]!.GetValue<string>() == secondId && row["caption"]!.GetValue<string>() == "Друга клініка");
            // Список не читає пакети: жодна організація не пішла на читання пакета.
            Assert.Equal(1, _f.Directory.PackageCalls[firstId]);
            Assert.Equal(1, _f.Directory.PackageCalls[secondId]);
            Assert.Equal(0, _f.Directory.PackageCalls.GetValueOrDefault(failedId));
            Assert.DoesNotContain("failures", body.AsObject().Select(pair => pair.Key));
            using var scope = _f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            Assert.Equal(RecordStates.Active, (await db.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == firstId)).RecordState);
            Assert.Equal(RecordStates.Active, (await db.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == secondId)).RecordState);
            // Раніше збережена організація лишається активной: список більше не вимикає і не перечитує її.
            var keptFailed = await db.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == failedId);
            Assert.Equal(RecordStates.Active, keptFailed.RecordState);
            Assert.Equal("Збережена до збою", keptFailed.Caption);
        }
        finally
        {
            _f.Directory.BundleErrors.Remove(failedId);
            _f.Directory.Organizations.RemoveAll(row => row.Id == firstId || row.Id == secondId || row.Id == failedId);
            _f.Directory.Bundles.Remove(firstId);
            _f.Directory.Bundles.Remove(secondId);
        }
    }

    internal static JsonArray OrganizationRows(JsonNode body) => body["organizations"]!.AsArray();

    [Fact]
    public async Task Mid_write_failure_inside_the_request_transaction_leaves_no_partial_rows()
    {
        // Тут транзакцію тримає TenantResolutionMiddleware, тому працює гілка точки збереження.
        var brokenId = Guid.NewGuid().ToString();
        var broken = OrganizationBundle(brokenId);
        broken.Organization.Caption = "Клініка зі збоєм запису";
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = brokenId, Caption = broken.Organization.Caption, Edrpou = "11112222", EhealthId = "legal-bad" });
        _f.Directory.Bundles[brokenId] = broken;
        // Прізвище довше за cmn_person.last_name (100): SyncAsync падає вже після UpsertAsync.
        _f.Directory.EmployeeBundles[brokenId + ":" + Guid.NewGuid()] = BadEmployeeBundle(broken.Departments[0].Id);
        try
        {
            var admin = await _f.GlobalAdminAsync();
            var response = await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId = brokenId });
            var text = await response.Content.ReadAsStringAsync();
            // Помилка запису не є помилкою МІС: запит завершується помилкою, а не «не вдалося прочитати організацію».
            Assert.False(response.IsSuccessStatusCode, text);
            Assert.DoesNotContain(MisDirectoryRefreshService.UnreadOrganization, text, StringComparison.Ordinal);
            Assert.Equal(1, _f.Directory.PackageCalls[brokenId]);
            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                // Для збійної організації не лишилось жодного рядка.
                Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == brokenId));
                Assert.False(await db.RunAsTenantAsync(brokenId, () => db.MisDepartments.AnyAsync(d => d.OrganizationId == brokenId)));
                Assert.False(await db.RunAsTenantAsync(brokenId, () => db.EhdEmployees.AnyAsync(e => e.OrganizationId == brokenId)));
                Assert.False(await db.EhdOrganizations.IgnoreQueryFilters().AsNoTracking().AnyAsync(c => c.OrganizationId == brokenId));
            }
        }
        finally
        {
            _f.Directory.Organizations.RemoveAll(row => row.Id == brokenId);
            _f.Directory.Bundles.Remove(brokenId);
            foreach (var key in _f.Directory.EmployeeBundles.Keys.Where(k => k.StartsWith(brokenId + ":", StringComparison.OrdinalIgnoreCase)).ToList())
                _f.Directory.EmployeeBundles.Remove(key);
        }
    }

    [Fact]
    public async Task Mis_address_is_saved_for_an_organization_that_was_never_imported()
    {
        var neverImportedId = Guid.NewGuid().ToString();
        var bundle = OrganizationBundle(neverImportedId);
        bundle.Organization.Caption = "Неімпортована клініка";
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = neverImportedId, Caption = bundle.Organization.Caption });
        _f.Directory.Bundles[neverImportedId] = bundle;
        _f.Directory.BundleErrors.Add(neverImportedId);
        const string address = "https://other-mis.example/api";
        try
        {
            var admin = await _f.GlobalAdminAsync();
            var body = await Json(await admin.GetAsync("/api/global-admin/organizations"));
            // Організація є в списку МІС, тому адресу можна зберегти ще до створення.
            var row = OrganizationRows(body).Single(item => item!["id"]!.GetValue<string>() == neverImportedId)!;
            Assert.True(row["inMis"]!.GetValue<bool>());
            Assert.Null(row["edrpou"]);

            var technician = _f.As(DemoDataSeeder.Technician);
            await Problem(
                await technician.PutAsJsonAsync($"/api/global-admin/organizations/{neverImportedId}/mis", new { baseUrl = address }),
                HttpStatusCode.Forbidden,
                GlobalAdminControllerForbidden.MisAddress);
            await Problem(
                await admin.PutAsJsonAsync($"/api/global-admin/organizations/{neverImportedId}/mis", new { baseUrl = "   " }),
                HttpStatusCode.BadRequest,
                MisBaseAddress.AddressIsRequired);

            var saved = await Json(await admin.PutAsJsonAsync($"/api/global-admin/organizations/{neverImportedId}/mis", new { baseUrl = address }));
            Assert.Equal(address, saved["misBaseUrl"]!.GetValue<string>());
            using var scope = _f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            // Рядок адреси збережено, але org_organization не створено: організація лишається неімпортованою.
            Assert.Equal(address, (await db.MisOrganizationAddresses.AsNoTracking().SingleAsync(a => a.OrganizationId == neverImportedId)).BaseUrl);
            Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == neverImportedId));
        }
        finally
        {
            _f.Directory.BundleErrors.Remove(neverImportedId);
            _f.Directory.Organizations.RemoveAll(row => row.Id == neverImportedId);
            _f.Directory.Bundles.Remove(neverImportedId);
        }
    }

    [Fact]
    public async Task An_invalid_or_relative_or_scripted_address_is_rejected_and_https_is_saved()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = OrganizationBundle(organizationId);
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = organizationId, Caption = bundle.Organization.Caption });
        _f.Directory.Bundles[organizationId] = bundle;
        try
        {
            var admin = await _f.GlobalAdminAsync();
            foreach (var invalid in new[]
            {
                "javascript:alert(1)",
                "/api/mis",
                "mis.example/api",
                "ftp://mis.example/api",
                "https://user:secret@mis.example/api",
                "https://mis.example/api?tenant=1",
                "https://mis.example/api#fragment",
                "https://" + new string('a', 600) + ".example/api"
            })
            {
                var response = await admin.PutAsJsonAsync($"/api/global-admin/organizations/{organizationId}/mis", new { baseUrl = invalid });
                var text = await response.Content.ReadAsStringAsync();
                Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{invalid}: {(int)response.StatusCode} {text}");
                Assert.Contains(MisBaseAddress.AddressIsInvalid, JsonNode.Parse(text)!["detail"]!.GetValue<string>());
            }
            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                Assert.False(await db.MisOrganizationAddresses.AsNoTracking().AnyAsync(a => a.OrganizationId == organizationId));
            }

            // Коректна https-адреса зберігається без зайвих пробілів по краях.
            var saved = await Json(await admin.PutAsJsonAsync($"/api/global-admin/organizations/{organizationId}/mis", new { baseUrl = "  https://mis.example/link/api  " }));
            Assert.Equal("https://mis.example/link/api", saved["misBaseUrl"]!.GetValue<string>());
            // http теж дозволений: локальна МІС часто працює без TLS. Завершальний слеш не є помилкою.
            var http = await Json(await admin.PutAsJsonAsync($"/api/global-admin/organizations/{organizationId}/mis", new { baseUrl = "http://localhost:8081/api/" }));
            Assert.Equal("http://localhost:8081/api/", http["misBaseUrl"]!.GetValue<string>());
            // Під час запиту до МІС завершальний слеш прибирається (MisBaseAddress.RequestRoot).
            Assert.Equal("http://localhost:8081/api", MisBaseAddress.RequestRoot(http["misBaseUrl"]!.GetValue<string>()));
        }
        finally
        {
            _f.Directory.Organizations.RemoveAll(row => row.Id == organizationId);
            _f.Directory.Bundles.Remove(organizationId);
        }
    }

    [Fact]
    public async Task Create_without_an_organization_id_reports_that_it_is_not_specified()
    {
        var admin = await _f.GlobalAdminAsync();

        var empty = await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId = "   " });
        await Problem(empty, HttpStatusCode.NotFound, ApiText.GlobalAdmin.ValidationOrganizationNotSpecified);

        var missing = await admin.PostAsJsonAsync("/api/global-admin/organizations", new { });
        await Problem(missing, HttpStatusCode.NotFound, ApiText.GlobalAdmin.ValidationOrganizationNotSpecified);
    }

    internal static MisEmployeeBundle BadEmployeeBundle(string departmentId) => new()
    {
        Person = new MisCmnPersonRow { Id = Guid.NewGuid().ToString(), LastName = new string('Я', 200), Name = "Тест" },
        Employee = new MisOrgEmployeeRow { Id = Guid.NewGuid().ToString(), PersonId = Guid.NewGuid().ToString(), Caption = "Працівник Тест", DepartmentId = departmentId },
        EhdEmployee = new MisEhdEmployeeRow
        {
            Id = Guid.NewGuid().ToString(),
            EmployeeId = Guid.NewGuid().ToString(),
            EhealthId = "eh-too-long-last-name",
            EmployeeTypeCode = "SPECIALIST",
            Status = (int)MedLink.LIS.Api.Services.Ehealth.EhealthEmployeeStatus.APPROVED
        }
    };

    internal static MisOrganizationBundle OrganizationBundle(string organizationId)
    {
        var departments = new[] { Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), Guid.NewGuid().ToString() };
        var ownerId = Guid.NewGuid().ToString();
        var personId = Guid.NewGuid().ToString();
        var employeeId = Guid.NewGuid().ToString();
        var partyId = Guid.NewGuid().ToString();
        return new MisOrganizationBundle
        {
            Organization = new MisOrganizationRow { Id = organizationId, Caption = "Клініка з МІС", FullName = "Клініка з МІС" },
            Departments = departments.Select((id, index) => new MisDepartmentRow { Id = id, Caption = "Відділення " + index, Code = "A" + index, Location = "адреса " + index, OrganizationId = organizationId }).ToList(),
            EhealthOrganization = new MisEhealthOrganizationRow { Id = Guid.NewGuid().ToString(), OrganizationId = organizationId, OwnerId = ownerId, Edrpou = "55667788", EhealthId = "legal-1", SecurityClientId = "client-id-1", Status = 2 },
            Owner = new MisEhdPersonRow { Id = ownerId, FirstName = "Ірина", LastName = "Власниця", OrganizationId = organizationId, Discriminator = "EhealthOrganizationOwner" },
            OwnerPerson = new MisCmnPersonRow { Id = personId, LastName = "Власниця", Name = "Ірина" },
            OwnerEmployee = new MisOrgEmployeeRow { Id = employeeId, PersonId = personId, Caption = "Власниця Ірина", DepartmentId = departments[0] },
            OwnerEhdEmployee = new MisEhdEmployeeRow { Id = Guid.NewGuid().ToString(), EmployeeId = employeeId, PartyId = partyId, EmployeeTypeCode = "OWNER", EhealthId = "owner-eh", Status = 1, OrganizationId = organizationId },
            OwnerParty = new MisEhdPersonRow { Id = partyId, FirstName = "Ірина", LastName = "Власниця", Discriminator = "EhealthEmployeeParty", OrganizationId = organizationId },
            // Роль МІС власника: лабораторія дзеркалить її у свій каталог.
            Roles = new List<MisRoleRow> { new() { Id = Guid.NewGuid().ToString(), Caption = "Лікар", Code = "SPECIALIST", EhealthType = "SPECIALIST" } }
        };
    }

    internal static async Task<JsonNode> Json(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");
        return JsonNode.Parse(text)!;
    }

    internal static async Task Problem(HttpResponseMessage response, HttpStatusCode status, string detail)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"Очікувано {(int)status}, отримано {(int)response.StatusCode}: {text}");
        Assert.Contains(detail, JsonNode.Parse(text)!["detail"]!.GetValue<string>());
    }
}

internal static class GlobalAdminControllerForbidden
{
    public static string Organization => ApiText.GlobalAdmin.ForbiddenOrganization;
    public static string MisAddress => ApiText.GlobalAdmin.ForbiddenMisAddress;
    public static string Employee => ApiText.GlobalAdmin.ForbiddenEmployee;
}

[Collection("global-admin")]
public class GlobalAdminEmployeeApiTests
{
    private readonly GlobalAdminApiFactory _f;
    public GlobalAdminEmployeeApiTests(GlobalAdminApiFactory factory) => _f = factory;

    [Fact]
    public async Task Create_stores_approved_people_and_role_assignment_updates_the_same_row()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = organizationId, Caption = bundle.Organization.Caption, Edrpou = "55667788", EhealthId = "legal-1" });
        _f.Directory.Bundles[organizationId] = bundle;

        var linkedId = Guid.NewGuid().ToString();
        var needsLoginId = Guid.NewGuid().ToString();
        var unregisteredId = Guid.NewGuid().ToString();
        var serviceId = Guid.NewGuid().ToString();
        var extraServiceId = Guid.NewGuid().ToString();
        var phoneId = Guid.NewGuid().ToString();
        var documentId = Guid.NewGuid().ToString();
        var userId = Guid.NewGuid().ToString();
        _f.Directory.EmployeeBundles[organizationId + ":" + linkedId] = EmployeeBundle(linkedId, "eh-linked", userId, serviceId, extraServiceId, phoneId, documentId);
        _f.Directory.EmployeeBundles[organizationId + ":" + needsLoginId] = EmployeeBundle(needsLoginId, "eh-login", null, serviceId, extraServiceId, phoneId + "-b", documentId + "-b");
        _f.Directory.EmployeeBundles[organizationId + ":" + unregisteredId] = EmployeeBundle(unregisteredId, "", null, serviceId, extraServiceId, phoneId + "-c", documentId + "-c");
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>
        {
            new() { Id = needsLoginId, Name = "Працівник Тест", Department = "Приймання", UserIdIsEmpty = true }
        };

        var before = _f.Identity.Last;
        var admin = await _f.GlobalAdminAsync();
        await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync("/api/global-admin/organizations"));
        Assert.Same(before, _f.Identity.Last);

        await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));
        Assert.Equal(1, _f.Directory.PackageCalls[organizationId]);

        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            Assert.False(await db.RunAsTenantAsync(organizationId, () => db.Employees.AnyAsync(e => e.Id == unregisteredId)));
            var linked = await db.RunAsTenantAsync(organizationId, () => db.Employees.AsNoTracking().Include(e => e.Person).SingleAsync(e => e.Id == linkedId));
            var needsLogin = await db.RunAsTenantAsync(organizationId, () => db.Employees.AsNoTracking().Include(e => e.Person).SingleAsync(e => e.Id == needsLoginId));
            Assert.Equal(userId, linked.Person!.UserId);
            Assert.True(string.IsNullOrEmpty(needsLogin.Person!.UserId));
            Assert.Equal(0, await db.RunAsTenantAsync(organizationId, () => db.EmployeeSettings.CountAsync(s => s.EmployeeId == linkedId || s.EmployeeId == needsLoginId)));
        }

        var technician = _f.As(DemoDataSeeder.Registrar);
        await GlobalAdminOrganizationApiTests.Problem(await technician.GetAsync($"/api/global-admin/organizations/{organizationId}/employees"), HttpStatusCode.Forbidden, GlobalAdminControllerForbidden.Employee);
        await GlobalAdminOrganizationApiTests.Problem(await technician.PostAsJsonAsync($"/api/global-admin/organizations/{organizationId}/employees", new { employeeId = linkedId, labRole = "LAB_TECHNICIAN" }), HttpStatusCode.Forbidden, GlobalAdminControllerForbidden.Employee);

        var listed = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/employees"));
        var rows = listed.AsArray();
        var ids = rows.Select(row => row!["id"]!.GetValue<string>()).ToArray();
        // МІС віддає людину без облікового запису; решта — імпортовані працівники лабораторії без ролі
        // (власник і linkedId), яких МІС уже не повертає, бо в них є user_id.
        Assert.Contains(needsLoginId, ids);
        Assert.Contains(linkedId, ids);
        Assert.DoesNotContain(unregisteredId, ids);
        var needsLoginRow = rows.Single(row => row!["id"]!.GetValue<string>() == needsLoginId)!;
        Assert.Equal("Працівник Тест", needsLoginRow["name"]!.GetValue<string>());
        Assert.Equal("Приймання", needsLoginRow["department"]!.GetValue<string>());
        Assert.True(needsLoginRow["userIdIsEmpty"]!.GetValue<bool>());
        Assert.False(needsLoginRow["hasAccount"]!.GetValue<bool>());
        // Людина з обліковим записом, але без ролі, показується з hasAccount = true.
        var linkedRow = rows.Single(row => row!["id"]!.GetValue<string>() == linkedId)!;
        Assert.True(linkedRow["hasAccount"]!.GetValue<bool>());
        Assert.False(linkedRow["userIdIsEmpty"]!.GetValue<bool>());

        _f.Directory.EmployeeBundles.Remove(organizationId + ":" + linkedId);
        await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));
        Assert.Equal(2, _f.Directory.PackageCalls[organizationId]);
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var removed = await db.RunAsTenantAsync(organizationId, () => db.Employees.AsNoTracking().SingleAsync(e => e.Id == linkedId));
            Assert.Equal(RecordStates.Deleted, removed.RecordState);
        }

        await GlobalAdminOrganizationApiTests.Problem(
            await admin.PostAsJsonAsync($"/api/global-admin/organizations/{organizationId}/employees", new { employeeId = needsLoginId, labRole = "REGISTRAR" }),
            HttpStatusCode.BadRequest, EmployeeImportService.LoginIsRequired);
        Assert.Same(before, _f.Identity.Last);

        var created = await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync($"/api/global-admin/organizations/{organizationId}/employees", new { employeeId = needsLoginId, labRole = "REGISTRAR", identityLogin = "new.lab.user", identityPassword = "Secret1" }));
        Assert.Equal(needsLoginId, created["employeeId"]!.GetValue<string>());
        Assert.Equal("new.lab.user", _f.Identity.Last!.Login);
        var identityAfterCreate = _f.Identity.Last;

        var repeated = await admin.PostAsJsonAsync($"/api/global-admin/organizations/{organizationId}/employees", new { employeeId = needsLoginId, labRole = "LAB_DOCTOR" });
        Assert.NotEqual(HttpStatusCode.Conflict, repeated.StatusCode);
        await GlobalAdminOrganizationApiTests.Json(repeated);
        Assert.Same(identityAfterCreate, _f.Identity.Last);
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            Assert.Equal(1, await db.RunAsTenantAsync(organizationId, () => db.Employees.CountAsync(e => e.Id == needsLoginId)));
            var settings = await db.RunAsTenantAsync(organizationId, () => db.EmployeeSettings.AsNoTracking().SingleAsync(s => s.EmployeeId == needsLoginId));
            Assert.Equal(new[] { "LAB_DOCTOR" }, settings.LabRoles);
        }
    }

    private static MisEmployeeBundle EmployeeBundle(string employeeId, string ehealthId, string? userId, string serviceId, string extraServiceId, string phoneId, string documentId)
    {
        var personId = Guid.NewGuid().ToString();
        var ehdId = Guid.NewGuid().ToString();
        var partyId = Guid.NewGuid().ToString();
        return new MisEmployeeBundle
        {
            Person = new MisCmnPersonRow { Id = personId, LastName = "Працівник", Name = "Тест", UserId = userId },
            Employee = new MisOrgEmployeeRow { Id = employeeId, PersonId = personId, Caption = "Працівник Тест" },
            EhdEmployee = new MisEhdEmployeeRow { Id = ehdId, EmployeeId = employeeId, PartyId = partyId, EhealthId = ehealthId, EmployeeTypeCode = "SPECIALIST", Status = 1 },
            Party = new MisEhdPersonRow { Id = partyId, FirstName = "Тест", LastName = "Працівник", Discriminator = "EhealthEmployeeParty" },
            HealthCareServices = new List<MisHealthCareServiceRow>
            {
                new() { Id = serviceId, Caption = "Послуга співробітника" },
                new() { Id = extraServiceId, Caption = "Чужа послуга організації" }
            },
            EmployeeServices = new List<MisEmployeeServiceRow>
            {
                new() { Id = Guid.NewGuid().ToString(), EmployeeId = ehdId, HealthCareServiceId = serviceId }
            },
            Phones = new List<MisPhoneRow> { new() { Id = phoneId, Number = "+380501112233", EntityId = partyId } },
            Documents = new List<MisDocumentRow> { new() { Id = documentId, Number = "АА123456", EntityId = partyId } }
        };
    }
}
