using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
using MedLink.LIS.Api.Services.Mis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MedLink.LIS.Tests.Api;

[Collection("global-admin")]
public class MisDirectoryRefreshTests
{
    private const string EmployeeEhdId = "6d1f2a44-9d3b-4f0e-9c25-000000000001";
    private readonly GlobalAdminApiFactory _f;

    public MisDirectoryRefreshTests(GlobalAdminApiFactory factory) => _f = factory;

    [Fact]
    public async Task Page_load_reads_only_the_organization_list()
    {
        var listedId = Guid.NewGuid().ToString();
        var storedOnlyId = Guid.NewGuid().ToString();
        var directory = new ScriptedMisDirectory();
        directory.Organizations.Add(new MisOrganizationSummary { Id = listedId, Caption = "Клініка зі списку", Edrpou = "12345678", EhealthId = "legal-listed" });
        directory.Packages[listedId] = new MisOrganizationPackage { Bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(listedId) };

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        await SeedAsync(db, storedOnlyId, "Збережена клініка");

        // Картки eHealth закриті RLS поточною організацією, тому список читається в контексті тенанта, як у HTTP-запиті.
        var result = await db.RunAsTenantAsync(_f.TenantId, () => Create(scope.ServiceProvider, db, directory).OrganizationsAsync());

        // Одне читання списку і жодного читання пакета.
        Assert.Equal(1, directory.OrganizationsCalls);
        Assert.Empty(directory.PackageCalls);

        var listed = Assert.Single(result.Organizations, row => row.Id == listedId);
        Assert.True(listed.InMis);
        Assert.Null(listed.MissingReason);
        Assert.Equal("Клініка зі списку", listed.Caption);
        Assert.Equal("12345678", listed.Edrpou);

        // Збереженої організації немає в списку МІС — вона лишається з українською причиною.
        var stored = Assert.Single(result.Organizations, row => row.Id == storedOnlyId);
        Assert.False(stored.InMis);
        Assert.Equal(ApiText.Mis.ValidationOrganizationMissingInMis, stored.MissingReason);
        Assert.Equal("Збережена клініка", stored.Caption);
        Assert.True(stored.ExistsInLaboratory);

        // Лише збережена адреса (без імпорту) теж дає рядок, але не робить організацію імпортованою.
        var addressOnlyId = Guid.NewGuid().ToString();
        await SeedAddressAsync(db, addressOnlyId, "https://saved-only.example/api");
        var withAddress = await db.RunAsTenantAsync(_f.TenantId, () => Create(scope.ServiceProvider, db, directory).OrganizationsAsync());
        var addressOnly = Assert.Single(withAddress.Organizations, row => row.Id == addressOnlyId);
        Assert.False(addressOnly.InMis);
        Assert.Equal(MisDirectoryRefreshService.OrganizationMissingInMis, addressOnly.MissingReason);
        Assert.Equal("https://saved-only.example/api", addressOnly.MisBaseUrl);
        Assert.False(addressOnly.ExistsInLaboratory);
        Assert.Null(addressOnly.Caption);
        Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == addressOnlyId));

        // Список не створює організацію і не змінює стан збереженої.
        Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == listedId));
        Assert.Equal(RecordStates.Active, (await db.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == storedOnlyId)).RecordState);
        Assert.False(await db.RunAsTenantAsync(storedOnlyId, () => db.MisDepartments.AnyAsync(d => d.OrganizationId == storedOnlyId && d.RecordState == RecordStates.Deleted)));
    }

    [Fact]
    public async Task Package_preview_reads_one_organization_and_writes_nothing()
    {
        var organizationId = Guid.NewGuid().ToString();
        var directory = new ScriptedMisDirectory();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        bundle.Organization.Caption = "Клініка перегляду";
        bundle.EhealthOrganization!.Edrpou = "99887766";
        bundle.Divisions = new List<MisDivisionRow>
        {
            new() { Id = Guid.NewGuid().ToString(), Name = "Приймання", DepartmentId = bundle.Departments[0].Id, OrganizationId = organizationId, Discriminator = "EhealthDivision" },
            new() { Id = Guid.NewGuid().ToString(), Name = "Місце провадження", DepartmentId = bundle.Departments[1].Id, OrganizationId = organizationId, Discriminator = "EhealthLicensedUnit" }
        };
        directory.Packages[organizationId] = new MisOrganizationPackage
        {
            Bundle = bundle,
            Employees = new List<MisEmployeeBundle> { ApprovedEmployee(bundle.Departments[0].Id) }
        };

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();

        var preview = await Create(scope.ServiceProvider, db, directory).PackageAsync(organizationId);

        Assert.Equal(1, directory.PackageCalls[organizationId]);
        Assert.Equal(0, directory.OrganizationsCalls);
        Assert.Equal(organizationId, preview.Id);
        Assert.Equal("Клініка перегляду", preview.Caption);
        Assert.False(preview.ExistsInLaboratory);
        Assert.Equal("99887766", preview.EhealthOrganization!.Edrpou);
        Assert.Equal("client-id-1", preview.EhealthOrganization.SecurityClientId);
        Assert.Equal("Ірина", preview.Owner!.FirstName);
        Assert.Equal(3, preview.Departments.Count);
        Assert.Equal(2, preview.Divisions.Count);
        Assert.Contains(preview.Divisions, row => row.Kind == "EhealthDivision");
        Assert.Contains(preview.Divisions, row => row.Kind == "EhealthLicensedUnit");
        Assert.Equal(1, preview.EmployeeCount);

        // Перегляд нічого не записав.
        Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == organizationId));
        Assert.False(await db.RunAsTenantAsync(organizationId, () => db.MisDepartments.AnyAsync(d => d.OrganizationId == organizationId)));
    }

    [Fact]
    public async Task Package_preview_reports_a_missing_package_with_ukrainian_text()
    {
        var organizationId = Guid.NewGuid().ToString();
        var directory = new ScriptedMisDirectory();
        directory.PackageErrors[organizationId] = new LisException(429, "МІС", "МІС повернула помилку 429");

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();

        var error = await Assert.ThrowsAsync<NotFoundException>(() => Create(scope.ServiceProvider, db, directory).PackageAsync(organizationId));
        Assert.Equal(MisDirectoryRefreshService.UnreadOrganization + " (429)", error.Message);
        Assert.DoesNotContain(ApiText.Mis.MessageMisRequestFailed(429), error.Message, StringComparison.Ordinal);
        Assert.Equal(1, directory.PackageCalls[organizationId]);
    }

    [Fact]
    public async Task Upsert_is_one_transaction_and_rolls_back_on_employee_failure()
    {
        var brokenId = Guid.NewGuid().ToString();
        var directory = new ScriptedMisDirectory();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(brokenId);
        bundle.Organization.Caption = "Клініка зі збоєм синхронізації";
        directory.Packages[brokenId] = new MisOrganizationPackage
        {
            Bundle = bundle,
            // Прізвище довше за cmn_person.last_name (100): SyncAsync падає на записі в базу
            // вже після того, як UpsertAsync записав організацію і відділення.
            Employees = new List<MisEmployeeBundle> { Employee(bundle.Departments[0].Id, new string('Я', 200)) }
        };

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();

        // Помилка бази даних не є помилкою МІС: вона не перетворюється на «не вдалося прочитати» і не ковтається.
        await Assert.ThrowsAnyAsync<Exception>(() => Create(scope.ServiceProvider, db, directory).UpsertAsync(brokenId));

        Assert.Equal(1, directory.PackageCalls[brokenId]);
        Assert.Equal(0, directory.OrganizationsCalls);
        Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == brokenId));
        Assert.False(await db.RunAsTenantAsync(brokenId, () => db.MisDepartments.IgnoreQueryFilters().AnyAsync(d => d.OrganizationId == brokenId)));
        Assert.False(await db.EhdOrganizations.IgnoreQueryFilters().AsNoTracking().AnyAsync(c => c.OrganizationId == brokenId));
        Assert.False(await db.EhdEmployees.IgnoreQueryFilters().AsNoTracking().AnyAsync(e => e.OrganizationId == brokenId));
        Assert.False(await db.EhdEmployees.IgnoreQueryFilters().AsNoTracking().AnyAsync(e => e.Id == EmployeeEhdId));
    }

    [Fact]
    public async Task Savepoint_keeps_a_previously_stored_organization()
    {
        // Це гілка, яка працює в HTTP-запиті: TenantResolutionMiddleware уже тримає транзакцію.
        var goodId = Guid.NewGuid().ToString();
        var brokenId = Guid.NewGuid().ToString();
        var directory = new ScriptedMisDirectory();
        var good = GlobalAdminOrganizationApiTests.OrganizationBundle(goodId);
        var broken = GlobalAdminOrganizationApiTests.OrganizationBundle(brokenId);
        good.Organization.Caption = "Успішна клініка";
        broken.Organization.Caption = "Клініка зі збоєм";
        directory.Packages[goodId] = new MisOrganizationPackage { Bundle = good };
        directory.Packages[brokenId] = new MisOrganizationPackage
        {
            Bundle = broken,
            // Друга організація падає вже на записі в базу: прізвище довше за cmn_person.last_name (100).
            Employees = new List<MisEmployeeBundle> { Employee(broken.Departments[0].Id, new string('Я', 200)) }
        };

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var service = Create(scope.ServiceProvider, db, directory);

        await using var outer = await db.Database.BeginTransactionAsync();
        var created = await service.UpsertAsync(goodId);
        Assert.Equal(goodId, created.OrganizationId);
        // Помилка бази в SyncAsync не є помилкою МІС, тому вона піднімається наверх.
        await Assert.ThrowsAnyAsync<Exception>(() => service.UpsertAsync(brokenId));

        // Відкат дійшов лише до точки збереження: попередня організація в транзакції лишилась.
        Assert.Equal(RecordStates.Active, (await db.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == goodId)).RecordState);
        // Читаємо під тенантом організації: інакше RLS приховає рядки і перевірка нічого не доведе.
        Assert.True(await db.RunAsTenantAsync(goodId, () => db.MisDepartments.AnyAsync(d => d.OrganizationId == goodId)));
        Assert.False(await db.RunAsTenantAsync(brokenId, () => db.MisDepartments.IgnoreQueryFilters().AnyAsync(d => d.OrganizationId == brokenId)));
        Assert.False(await db.EhdOrganizations.IgnoreQueryFilters().AsNoTracking().AnyAsync(c => c.OrganizationId == brokenId));
        Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == brokenId));

        await outer.CommitAsync();

        Assert.Equal(RecordStates.Active, (await db.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == goodId)).RecordState);
        Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == brokenId));
    }

    [Fact]
    public async Task A_failure_without_a_savepoint_supporting_transaction_still_leaves_no_partial_rows()
    {
        // Власна транзакція (поза HTTP-запитом): сервіс відкриває її сам, а відкат іде транзакцією цілком.
        var brokenId = Guid.NewGuid().ToString();
        var directory = new ScriptedMisDirectory();
        var broken = GlobalAdminOrganizationApiTests.OrganizationBundle(brokenId);
        broken.Organization.Caption = "Клініка зі збоєм без точки";
        directory.Packages[brokenId] = new MisOrganizationPackage
        {
            Bundle = broken,
            Employees = new List<MisEmployeeBundle> { Employee(broken.Departments[0].Id, new string('Я', 200)) }
        };

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();

        await Assert.ThrowsAnyAsync<Exception>(() => Create(scope.ServiceProvider, db, directory).UpsertAsync(brokenId));

        // Жодного часткового рядка: ні організації, ні підрозділів, ні співробітників, ні eHealth-профілів.
        Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == brokenId));
        Assert.False(await db.RunAsTenantAsync(brokenId, () => db.MisDepartments.IgnoreQueryFilters().AnyAsync(d => d.OrganizationId == brokenId)));
        Assert.False(await db.RunAsTenantAsync(brokenId, () => db.Employees.IgnoreQueryFilters().AnyAsync(e => e.OrganizationId == brokenId)));
        Assert.False(await db.EhdOrganizations.IgnoreQueryFilters().AsNoTracking().AnyAsync(c => c.OrganizationId == brokenId));
        Assert.False(await db.EhdEmployees.IgnoreQueryFilters().AsNoTracking().AnyAsync(e => e.OrganizationId == brokenId));
        Assert.False(await db.MisOrganizationAddresses.AsNoTracking().AnyAsync(a => a.OrganizationId == brokenId));
    }

    [Fact]
    public async Task Upsert_reports_a_missing_package_without_writing()
    {
        var missingId = Guid.NewGuid().ToString();
        var directory = new ScriptedMisDirectory();

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();

        var error = await Assert.ThrowsAsync<NotFoundException>(() => Create(scope.ServiceProvider, db, directory).UpsertAsync(missingId));
        Assert.Equal(OrganizationImportService.OrganizationMissing, error.Message);
        Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == missingId));
    }

    [Theory]
    [InlineData(typeof(TaskCanceledException), "{0}: {1}")]
    [InlineData(typeof(TimeoutException), "{0}: {1}")]
    [InlineData(typeof(JsonException), "{0}: {2}")]
    public void Unread_reason_names_a_timeout_and_an_invalid_response(Type exceptionType, string expected)
    {
        var exception = (Exception)Activator.CreateInstance(exceptionType)!;
        Assert.Equal(string.Format(expected, MisDirectoryRefreshService.UnreadOrganization, MisDirectoryRefreshService.TimeoutReason, MisDirectoryRefreshService.InvalidResponseReason),
            MisDirectoryRefreshService.UnreadReason(exception));
    }

    [Fact]
    public void Unread_reason_keeps_the_status_for_a_transport_error()
    {
        Assert.Equal(MisDirectoryRefreshService.UnreadOrganization + " (400)",
            MisDirectoryRefreshService.UnreadReason(new HttpRequestException("МІС", null, System.Net.HttpStatusCode.BadRequest)));
        Assert.Equal(MisDirectoryRefreshService.UnreadOrganization,
            MisDirectoryRefreshService.UnreadReason(new InvalidOperationException("Немає адреси")));
    }

    private static MisDirectoryRefreshService Create(IServiceProvider services, LisDbContext db, IMisDirectory directory) =>
        new(directory,
            services.GetRequiredService<OrganizationImportService>(),
            services.GetRequiredService<EmployeeImportService>(),
            db,
            NullLogger<MisDirectoryRefreshService>.Instance,
            services.GetRequiredService<MisRoleCatalog>());

    private static CurrentEmployee Current()
    {
        var current = new CurrentEmployee();
        current.Set(new OrgEmployee { Id = Guid.NewGuid().ToString(), Caption = "Автор імпорту" }, Guid.NewGuid().ToString(), null);
        return current;
    }

    private static async Task SeedAsync(LisDbContext db, string organizationId, string caption)
    {
        var seeded = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        seeded.Organization.Caption = caption;
        await new OrganizationImportService(db, Current()).UpsertAsync(seeded);
    }

    private static async Task SeedAddressAsync(LisDbContext db, string organizationId, string baseUrl)
    {
        db.MisOrganizationAddresses.Add(new MisOrganizationAddress { OrganizationId = organizationId, BaseUrl = baseUrl });
        await db.SaveChangesAsync();
    }

    private static MisEmployeeBundle ApprovedEmployee(string departmentId) => Employee(departmentId, "Тест");

    private static MisEmployeeBundle Employee(string departmentId, string lastName) => new()
    {
        Person = new MisCmnPersonRow { Id = Guid.NewGuid().ToString(), LastName = lastName, Name = "Тест" },
        Employee = new MisOrgEmployeeRow { Id = Guid.NewGuid().ToString(), PersonId = Guid.NewGuid().ToString(), Caption = "Працівник Тест", DepartmentId = departmentId },
        EhdEmployee = new MisEhdEmployeeRow
        {
            Id = EmployeeEhdId,
            EmployeeId = Guid.NewGuid().ToString(),
            EhealthId = "eh-duplicate",
            EmployeeTypeCode = "SPECIALIST",
            Status = (int)MedLink.LIS.Api.Services.Ehealth.EhealthEmployeeStatus.APPROVED
        }
    };

    private sealed class ScriptedMisDirectory : IMisDirectory
    {
        public List<MisOrganizationSummary> Organizations { get; } = new();
        public Dictionary<string, MisOrganizationPackage> Packages { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Exception> PackageErrors { get; } = new(StringComparer.OrdinalIgnoreCase);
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
            if (PackageErrors.TryGetValue(organizationId, out var error)) throw error;
            return Task.FromResult(Packages.TryGetValue(organizationId, out var package) ? package : null);
        }

        public Task<IReadOnlyList<MisEmployeeSummary>> EmployeesWithoutAccountAsync(string organizationId, string? baseUrl, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MisEmployeeSummary>>(new List<MisEmployeeSummary>());

        public Task<MisEmployeeBundle?> EmployeeAsync(string organizationId, string employeeId, string? baseUrl, CancellationToken cancellationToken = default) =>
            Task.FromResult<MisEmployeeBundle?>(null);
    }
}
