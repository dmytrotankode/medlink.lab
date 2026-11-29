using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Controllers.adm;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
using MedLink.LIS.Api.Services.Mis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("global-admin")]
public class GlobalAdminPackageApiTests
{
    private readonly GlobalAdminApiFactory _f;
    public GlobalAdminPackageApiTests(GlobalAdminApiFactory factory) => _f = factory;

    [Fact]
    public async Task Package_is_forbidden_for_a_non_admin_and_returns_one_organization()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        bundle.Organization.Caption = "Клініка перегляду";
        bundle.Divisions = new List<MisDivisionRow>
        {
            new() { Id = Guid.NewGuid().ToString(), Name = "Приймання", DepartmentId = bundle.Departments[0].Id, OrganizationId = organizationId, Discriminator = "EhealthDivision" },
            new() { Id = Guid.NewGuid().ToString(), Name = "Місце провадження", DepartmentId = bundle.Departments[1].Id, OrganizationId = organizationId, Discriminator = "EhealthLicensedUnit" }
        };
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = organizationId, Caption = bundle.Organization.Caption });
        _f.Directory.Bundles[organizationId] = bundle;
        _f.Directory.EmployeeBundles[organizationId + ":" + Guid.NewGuid()] = ApprovedEmployee(bundle.Departments[0].Id);
        try
        {
            var technician = _f.As(DemoDataSeeder.Technician);
            await GlobalAdminOrganizationApiTests.Problem(
                await technician.GetAsync($"/api/global-admin/organizations/{organizationId}/package"),
                HttpStatusCode.Forbidden,
                GlobalAdminControllerForbidden.Organization);
            Assert.Equal(0, _f.Directory.PackageCalls.GetValueOrDefault(organizationId));

            var admin = await _f.GlobalAdminAsync();
            var preview = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/package"));

            // Один запит на вибрану організацію і жодного запису в лабораторію.
            Assert.Equal(1, _f.Directory.PackageCalls[organizationId]);
            Assert.Equal(organizationId, preview["id"]!.GetValue<string>());
            Assert.Equal("Клініка перегляду", preview["caption"]!.GetValue<string>());
            Assert.False(preview["existsInLaboratory"]!.GetValue<bool>());
            Assert.Equal(1, preview["employeeCount"]!.GetValue<int>());
            Assert.Equal("55667788", preview["ehealthOrganization"]!["edrpou"]!.GetValue<string>());
            Assert.Equal("client-id-1", preview["ehealthOrganization"]!["securityClientId"]!.GetValue<string>());
            Assert.Equal("Ірина", preview["owner"]!["firstName"]!.GetValue<string>());
            Assert.Equal(3, preview["departments"]!.AsArray().Count);
            var kinds = preview["divisions"]!.AsArray().Select(row => row!["kind"]!.GetValue<string>()).ToList();
            Assert.Contains("EhealthDivision", kinds);
            Assert.Contains("EhealthLicensedUnit", kinds);

            using var scope = _f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == organizationId));
        }
        finally
        {
            _f.Directory.Organizations.RemoveAll(row => row.Id == organizationId);
            _f.Directory.Bundles.Remove(organizationId);
            foreach (var key in _f.Directory.EmployeeBundles.Keys.Where(k => k.StartsWith(organizationId + ":", StringComparison.OrdinalIgnoreCase)).ToList())
                _f.Directory.EmployeeBundles.Remove(key);
        }
    }

    [Fact]
    public async Task List_does_not_create_organizations_and_reports_a_missing_one()
    {
        var listedId = Guid.NewGuid().ToString();
        var storedOnlyId = Guid.NewGuid().ToString();
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = listedId, Caption = "Клініка зі списку", Edrpou = "12345678", EhealthId = "legal-listed" });

        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var actor = new CurrentEmployee();
            actor.Set(new OrgEmployee { Id = Guid.NewGuid().ToString(), Caption = "Автор імпорту" }, Guid.NewGuid().ToString(), null);
            var seeded = GlobalAdminOrganizationApiTests.OrganizationBundle(storedOnlyId);
            seeded.Organization.Caption = "Збережена клініка";
            await new OrganizationImportService(db, actor).UpsertAsync(seeded);
        }
        try
        {
            var admin = await _f.GlobalAdminAsync();
            var packageCallsBefore = TotalPackageCalls();
            var body = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync("/api/global-admin/organizations"));

            // Відкриття сторінки читає лише список: жодного пакета і жодного створення.
            Assert.Equal(packageCallsBefore, TotalPackageCalls());
            var rows = GlobalAdminOrganizationApiTests.OrganizationRows(body);
            var listed = rows.Single(row => row!["id"]!.GetValue<string>() == listedId)!;
            Assert.True(listed["inMis"]!.GetValue<bool>());
            Assert.Null(listed["missingReason"]);
            var missing = rows.Single(row => row!["id"]!.GetValue<string>() == storedOnlyId)!;
            Assert.False(missing["inMis"]!.GetValue<bool>());
            Assert.Equal(ApiText.Mis.ValidationOrganizationMissingInMis, missing["missingReason"]!.GetValue<string>());
            Assert.DoesNotContain("failures", body.AsObject().Select(pair => pair.Key));

            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == listedId));
                Assert.Equal(RecordStates.Active, (await db.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == storedOnlyId)).RecordState);
            }
        }
        finally
        {
            _f.Directory.Organizations.RemoveAll(row => row.Id == listedId);
        }
    }

    [Fact]
    public async Task Create_reads_one_package_and_stores_departments_and_employees()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        bundle.Organization.Caption = "Нова клініка";
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = organizationId, Caption = bundle.Organization.Caption });
        _f.Directory.Bundles[organizationId] = bundle;
        var employeeId = Guid.NewGuid().ToString();
        var serviceId = Guid.NewGuid().ToString();
        _f.Directory.EmployeeBundles[organizationId + ":" + employeeId] = Employee(employeeId, serviceId);
        try
        {
            var admin = await _f.GlobalAdminAsync();
            var organizationsCallsBefore = _f.Directory.OrganizationsCalls;
            var created = await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            // Створення читає один пакет і не читає список організацій.
            Assert.Equal(1, _f.Directory.PackageCalls[organizationId]);
            Assert.Equal(organizationsCallsBefore, _f.Directory.OrganizationsCalls);
            Assert.Equal(organizationId, created["organizationId"]!.GetValue<string>());
            Assert.Equal(3, created["departmentCount"]!.GetValue<int>());
            Assert.NotNull(created["ownerId"]);

            using var scope = _f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            Assert.Equal(RecordStates.Active, (await db.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == organizationId)).RecordState);
            Assert.Equal(3, await db.RunAsTenantAsync(organizationId, () => db.MisDepartments.CountAsync(d => d.OrganizationId == organizationId && d.RecordState == RecordStates.Active)));
            Assert.Equal(RecordStates.Active, (await db.RunAsTenantAsync(organizationId, () => db.Employees.AsNoTracking().SingleAsync(e => e.Id == employeeId))).RecordState);
            // Перший вибір на сторінці: existsInLaboratory стає true, тому кнопка створення вимикається.
            var preview = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/package"));
            Assert.True(preview["existsInLaboratory"]!.GetValue<bool>());
            Assert.Equal(2, _f.Directory.PackageCalls[organizationId]);
        }
        finally
        {
            _f.Directory.Organizations.RemoveAll(row => row.Id == organizationId);
            _f.Directory.Bundles.Remove(organizationId);
            foreach (var key in _f.Directory.EmployeeBundles.Keys.Where(k => k.StartsWith(organizationId + ":", StringComparison.OrdinalIgnoreCase)).ToList())
                _f.Directory.EmployeeBundles.Remove(key);
        }
    }

    [Fact]
    public async Task Owner_login_links_the_identity_account_sets_user_id_and_assigns_the_role()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var ownerEmployeeId = bundle.OwnerEmployee!.Id;
        try
        {
            var admin = await _f.GlobalAdminAsync();
            var created = await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations",
                new { organizationId, ownerIdentityLogin = "owner.lab", ownerIdentityPassword = "Secret1", ownerLabRole = "LAB_ADMIN" }));

            // Обліковий запис прив'язано через сервер ідентифікації, user_id повернуто клієнту.
            Assert.Equal(ScriptedIdentityDirectory.PickedUserId, created["ownerUserId"]!.GetValue<string>());
            Assert.Null(created["ownerNote"]);
            Assert.Equal("owner.lab", _f.Identity.Last!.Login);
            Assert.Equal(bundle.EhealthOrganization!.Edrpou, _f.Identity.Last!.SubjectId);

            using var scope = _f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var owner = await db.RunAsTenantAsync(organizationId, () => db.Employees.AsNoTracking().Include(e => e.Person).Include(e => e.LabSettings).SingleAsync(e => e.Id == ownerEmployeeId));
            // Власник тепер може увійти через identity.
            Assert.Equal(ScriptedIdentityDirectory.PickedUserId, owner.Person!.UserId);
            Assert.Equal(new[] { "LAB_ADMIN" }, owner.LabSettings!.LabRoles);
        }
        finally
        {
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Owner_without_credentials_keeps_an_empty_user_id_and_reports_the_note()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var ownerEmployeeId = bundle.OwnerEmployee!.Id;
        var before = _f.Identity.Last;
        try
        {
            var admin = await _f.GlobalAdminAsync();
            var created = await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            // Сервер ідентифікації не турбували.
            Assert.Same(before, _f.Identity.Last);
            Assert.Null(created["ownerUserId"]);
            Assert.Null(created["ownerNote"]);

            using var scope = _f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var owner = await db.RunAsTenantAsync(organizationId, () => db.Employees.AsNoTracking().Include(e => e.Person).SingleAsync(e => e.Id == ownerEmployeeId));
            Assert.True(string.IsNullOrEmpty(owner.Person!.UserId));
        }
        finally
        {
            Cleanup(organizationId);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Owner_login_without_role_and_role_without_login_are_rejected(bool withLogin)
    {
        var organizationId = Guid.NewGuid().ToString();
        _f.Directory.Bundles[organizationId] = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        try
        {
            var admin = await _f.GlobalAdminAsync();
            var body = withLogin
                ? (object)new { organizationId, ownerIdentityLogin = "owner.lab", ownerIdentityPassword = "Secret1" }
                : new { organizationId, ownerLabRole = "LAB_ADMIN" };
            await GlobalAdminOrganizationApiTests.Problem(
                await admin.PostAsJsonAsync("/api/global-admin/organizations", body),
                HttpStatusCode.BadRequest,
                withLogin ? EmployeeImportService.OwnerLoginWithoutRole : EmployeeImportService.OwnerRoleWithoutLogin);

            using var scope = _f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            // Валідація спрацьовує до звернення до МІС: нічого не створено.
            Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == organizationId));
        }
        finally
        {
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Failed_identity_call_rolls_back_the_whole_organization()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        _f.Identity.Handle = _ => throw new ConflictException("Обліковий запис Identity належить іншій організації");
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Problem(
                await admin.PostAsJsonAsync("/api/global-admin/organizations",
                    new { organizationId, ownerIdentityLogin = "owner.foreign", ownerIdentityPassword = "Secret1", ownerLabRole = "LAB_ADMIN" }),
                HttpStatusCode.Conflict,
                "Обліковий запис Identity належить іншій організації");

            using var scope = _f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            // Ні організації, ні підрозділів, ні працівників — усе відкотилось.
            Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == organizationId));
            Assert.False(await db.RunAsTenantAsync(organizationId, () => db.MisDepartments.IgnoreQueryFilters().AnyAsync(d => d.OrganizationId == organizationId)));
            Assert.False(await db.RunAsTenantAsync(organizationId, () => db.Employees.IgnoreQueryFilters().AnyAsync(e => e.OrganizationId == organizationId)));
        }
        finally
        {
            _f.Identity.Handle = null;
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Employees_list_includes_an_accounted_employee_without_a_laboratory_role()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        // МІС повертає порожній список: людина вже має user_id, тому МІС її не показує.
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>();
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));
            var ownerEmployeeId = bundle.OwnerEmployee!.Id;
            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                await db.RunAsTenantAsync(organizationId, async () =>
                {
                    var owner = await db.Employees.Include(e => e.Person).SingleAsync(e => e.Id == ownerEmployeeId);
                    owner.Person!.UserId = ScriptedIdentityDirectory.PickedUserId;
                    await db.SaveChangesAsync();
                });
            }

            var listed = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/employees"));
            var rows = listed.AsArray();
            var ownerRow = Assert.Single(rows, row => row!["id"]!.GetValue<string>() == ownerEmployeeId);
            // Людина з обліковим записом і без ролі в лабораторії все одно потрапляє в список.
            Assert.True(ownerRow!["hasAccount"]!.GetValue<bool>());
            Assert.False(ownerRow["userIdIsEmpty"]!.GetValue<bool>());
            Assert.Equal("Власниця Ірина", ownerRow["name"]!.GetValue<string>());
        }
        finally
        {
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Owner_with_an_existing_account_and_a_different_login_gets_the_existing_login_in_the_note()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var ownerEmployeeId = bundle.OwnerEmployee!.Id;
        var existingUserId = "38741d42-0000-4000-8000-000000000001";
        _f.Identity.ExistingLogin = "Test_owner1";
        var ensureBefore = _f.Identity.Last;
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            // МІС уже мав user_id у власника — саме як у живому тесті.
            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                await db.RunAsTenantAsync(organizationId, async () =>
                {
                    var owner = await db.Employees.Include(e => e.Person).SingleAsync(e => e.Id == ownerEmployeeId);
                    owner.Person!.UserId = existingUserId;
                    await db.SaveChangesAsync();
                });
            }

            var created = await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations",
                new { organizationId, ownerIdentityLogin = "owner.vazhlyvyi", ownerIdentityPassword = "Secret1", ownerLabRole = "LAB_ADMIN" }));

            // Другий обліковий запис не створюється, а адміністратор бачить робочий логін.
            Assert.Same(ensureBefore, _f.Identity.Last);
            Assert.Equal(existingUserId, created["ownerUserId"]!.GetValue<string>());
            Assert.Equal("Власник вже має обліковий запис у системі ідентифікації: Test_owner1. Використано його.", created["ownerNote"]!.GetValue<string>());

            using var scope2 = _f.Services.CreateScope();
            var db2 = scope2.ServiceProvider.GetRequiredService<LisDbContext>();
            var ownerAfter = await db2.RunAsTenantAsync(organizationId, () => db2.Employees.AsNoTracking().Include(e => e.Person).Include(e => e.LabSettings).SingleAsync(e => e.Id == ownerEmployeeId));
            Assert.Equal(existingUserId, ownerAfter.Person!.UserId);
            Assert.Equal(new[] { "LAB_ADMIN" }, ownerAfter.LabSettings!.LabRoles);
        }
        finally
        {
            _f.Identity.ExistingLogin = "owner.existing";
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Owner_without_an_account_still_creates_the_identity_account()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        try
        {
            var admin = await _f.GlobalAdminAsync();
            var created = await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations",
                new { organizationId, ownerIdentityLogin = "owner.vazhlyvyi", ownerIdentityPassword = "Secret1", ownerLabRole = "LAB_ADMIN" }));

            Assert.Equal("owner.vazhlyvyi", _f.Identity.Last!.Login);
            Assert.Equal(ScriptedIdentityDirectory.PickedUserId, created["ownerUserId"]!.GetValue<string>());
            Assert.Null(created["ownerNote"]);
        }
        finally
        {
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Owner_is_listed_after_creation_with_his_account_and_role()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var ownerEmployeeId = bundle.OwnerEmployee!.Id;
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>();
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations",
                new { organizationId, ownerIdentityLogin = "owner.vazhlyvyi", ownerIdentityPassword = "Secret1", ownerLabRole = "LAB_ADMIN" }));

            var listed = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/employees"));
            var rows = listed.AsArray();
            // Власник уже має роль, але рядок усе одно є — і рівно один.
            var ownerRow = Assert.Single(rows, row => row!["id"]!.GetValue<string>() == ownerEmployeeId);
            Assert.True(ownerRow!["hasAccount"]!.GetValue<bool>());
            Assert.True(ownerRow["isOwner"]!.GetValue<bool>());
            Assert.Equal("LAB_ADMIN", ownerRow["labRoles"]![0]!.GetValue<string>());
        }
        finally
        {
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Owner_is_detected_by_identity_even_when_the_mis_says_specialist()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        // Як у МІС насправді: власник має 'SPECIALIST', коду 'OWNER' у базі немає взагалі.
        bundle.OwnerEhdEmployee!.EmployeeTypeCode = "SPECIALIST";
        // МІС надсилає entityId власника — саме на ньому тримається імпорт і розпізнавання власника.
        bundle.Owner!.EntityId = bundle.OwnerEmployee!.PersonId;
        _f.Directory.Bundles[organizationId] = bundle;
        var ownerEmployeeId = bundle.OwnerEmployee!.Id;
        // Власник також є у списку МІС: перевіряємо, що дубля не буде.
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>
        {
            new() { Id = ownerEmployeeId, Name = "Власниця Ірина", Department = "Приймання", UserIdIsEmpty = true }
        };
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations",
                new { organizationId, ownerIdentityLogin = "owner.vazhlyvyi", ownerIdentityPassword = "Secret1", ownerLabRole = "LAB_DOCTOR" }));

            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                // Власника знайдено ланцюгом ehd_organization.owner_id -> ehd_person.entity_id -> org_employee.
                var chainOwner = await db.RunAsTenantAsync(organizationId, () => (
                    from c in db.EhdOrganizations
                    join p in db.EhdPersons on c.OwnerId equals p.Id
                    join e in db.Employees on p.EntityId equals e.PersonId
                    where c.OrganizationId == organizationId && e.OrganizationId == organizationId
                    select e.Id).ToListAsync());
                Assert.Equal(new[] { ownerEmployeeId }, chainOwner);
                Assert.Equal(0, await db.RunAsTenantAsync(organizationId, () => db.EhdEmployees.CountAsync(e => e.OrganizationId == organizationId && e.EmployeeTypeCode == "OWNER")));
            }

            var listed = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/employees"));
            var rows = listed.AsArray();
            // Рівно один рядок власника, позначений через ідентичність, а не через тип.
            var ownerRows = rows.Where(row => row!["isOwner"]!.GetValue<bool>()).ToList();
            var ownerRow = Assert.Single(ownerRows);
            Assert.Equal(ownerEmployeeId, ownerRow!["id"]!.GetValue<string>());
            Assert.True(ownerRow["hasAccount"]!.GetValue<bool>());
            Assert.Equal("LAB_DOCTOR", ownerRow["labRoles"]![0]!.GetValue<string>());
            // Той самий власник не повертається двічі.
            Assert.Single(rows, row => row!["id"]!.GetValue<string>() == ownerEmployeeId);
        }
        finally
        {
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Archived_organization_becomes_deleted_and_leaves_the_list()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));
            // МІС більше не повертає організацію: у списку вона лишається з ознакою відсутності.
            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                Assert.Equal(RecordStates.Active, (await db.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == organizationId)).RecordState);
            }
            var before = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync("/api/global-admin/organizations"));
            var row = GlobalAdminOrganizationApiTests.OrganizationRows(before).Single(item => item!["id"]!.GetValue<string>() == organizationId)!;
            Assert.False(row["inMis"]!.GetValue<bool>());
            Assert.Equal(ApiText.Mis.ValidationOrganizationMissingInMis, row["missingReason"]!.GetValue<string>());

            var technician = _f.As(DemoDataSeeder.Technician);
            await GlobalAdminOrganizationApiTests.Problem(
                await technician.DeleteAsync($"/api/global-admin/organizations/{organizationId}"),
                HttpStatusCode.Forbidden,
                GlobalAdminControllerForbidden.Organization);
            await GlobalAdminOrganizationApiTests.Problem(
                await admin.DeleteAsync($"/api/global-admin/organizations/{Guid.NewGuid()}"),
                HttpStatusCode.NotFound,
                ApiText.Mis.ValidationOrganizationMissing);
            await GlobalAdminOrganizationApiTests.Problem(
                await admin.DeleteAsync("/api/global-admin/organizations/not-a-guid"),
                HttpStatusCode.NotFound,
                GlobalAdminController.OrganizationIdInvalid);

            var archived = await GlobalAdminOrganizationApiTests.Json(await admin.DeleteAsync($"/api/global-admin/organizations/{organizationId}"));
            Assert.Equal(GlobalAdminController.OrganizationArchived, archived["message"]!.GetValue<string>());

            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                Assert.Equal(RecordStates.Deleted, (await db.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == organizationId)).RecordState);
                Assert.All(await db.RunAsTenantAsync(organizationId, () => db.MisDepartments.IgnoreQueryFilters().Where(d => d.OrganizationId == organizationId).Select(d => d.RecordState).ToListAsync()), state => Assert.Equal(RecordStates.Deleted, state));
                Assert.Equal(RecordStates.Deleted, (await db.RunAsTenantAsync(organizationId, () => db.Employees.AsNoTracking().SingleAsync(e => e.Id == bundle.OwnerEmployee!.Id))).RecordState);
                // Тенант лишається: організацію можна відновити, зберігши адресу МІС.
                Assert.NotNull(await db.RunAsTenantAsync(organizationId, () => db.Tenants.AsNoTracking().SingleOrDefaultAsync(t => t.Id == organizationId)));
            }

            var after = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync("/api/global-admin/organizations"));
            // Архівований рядок лишається у списку з назвою та ознакою «архівовано», щоб його можна було відновити.
            var archivedRow = GlobalAdminOrganizationApiTests.OrganizationRows(after).SingleOrDefault(item => item!["id"]!.GetValue<string>() == organizationId);
            Assert.NotNull(archivedRow);
            Assert.Equal(bundle.Organization.Caption, archivedRow!["caption"]!.GetValue<string>());
            Assert.True(archivedRow["archived"]!.GetValue<bool>());
            Assert.False(archivedRow["existsInLaboratory"]!.GetValue<bool>());
        }
        finally
        {
            _f.Directory.Organizations.RemoveAll(row => row.Id == organizationId);
            _f.Directory.Bundles.Remove(organizationId);
            foreach (var key in _f.Directory.EmployeeBundles.Keys.Where(k => k.StartsWith(organizationId + ":", StringComparison.OrdinalIgnoreCase)).ToList())
                _f.Directory.EmployeeBundles.Remove(key);
        }
    }

    [Fact]
    public async Task Saved_address_does_not_mark_the_organization_as_imported_and_create_still_works()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        bundle.Organization.Caption = "Адреса без імпорту";
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = organizationId, Caption = bundle.Organization.Caption });
        _f.Directory.Bundles[organizationId] = bundle;
        var employeeId = Guid.NewGuid().ToString();
        _f.Directory.EmployeeBundles[organizationId + ":" + employeeId] = Employee(employeeId, Guid.NewGuid().ToString(), bundle.Departments[0].Id);
        const string address = "https://saved-mis.example/api";
        try
        {
            var admin = await _f.GlobalAdminAsync();
            // Адреса збережена до імпорту: рядок org_organization не створюється.
            var saved = await GlobalAdminOrganizationApiTests.Json(await admin.PutAsJsonAsync($"/api/global-admin/organizations/{organizationId}/mis", new { baseUrl = address }));
            Assert.Equal(address, saved["misBaseUrl"]!.GetValue<string>());
            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                Assert.False(await db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == organizationId));
                Assert.Equal(address, (await db.MisOrganizationAddresses.AsNoTracking().SingleAsync(a => a.OrganizationId == organizationId)).BaseUrl);
            }

            // Пакет читається зі збереженої адреси, але організація ще не імпортована.
            var preview = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/package"));
            Assert.False(preview["existsInLaboratory"]!.GetValue<bool>());
            Assert.Equal(address, preview["misBaseUrl"]!.GetValue<string>());
            Assert.Equal(3, preview["departments"]!.AsArray().Count);

            // Кнопка «Створити в лабораторії» не заблокована: POST створює організацію з підрозділами і співробітниками.
            var created = await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));
            Assert.Equal(organizationId, created["organizationId"]!.GetValue<string>());
            Assert.Equal(3, created["departmentCount"]!.GetValue<int>());
            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                Assert.Equal(RecordStates.Active, (await db.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == organizationId)).RecordState);
                Assert.Equal(3, await db.RunAsTenantAsync(organizationId, () => db.MisDepartments.CountAsync(d => d.OrganizationId == organizationId && d.RecordState == RecordStates.Active)));
                Assert.Equal(RecordStates.Active, (await db.RunAsTenantAsync(organizationId, () => db.Employees.AsNoTracking().SingleAsync(e => e.Id == employeeId))).RecordState);
            }
            var after = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/package"));
            Assert.True(after["existsInLaboratory"]!.GetValue<bool>());
        }
        finally
        {
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Imported_organization_reports_exists_in_laboratory_without_a_saved_address()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        bundle.Organization.Caption = "Уже в лабораторії";
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = organizationId, Caption = bundle.Organization.Caption });
        _f.Directory.Bundles[organizationId] = bundle;
        try
        {
            var admin = await _f.GlobalAdminAsync();
            // Імпорт без збереженої адреси: використовується «Наша МІС».
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));
            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                Assert.False(await db.MisOrganizationAddresses.AsNoTracking().AnyAsync(a => a.OrganizationId == organizationId));
            }

            var preview = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/package"));
            Assert.True(preview["existsInLaboratory"]!.GetValue<bool>());
            Assert.False(string.IsNullOrWhiteSpace(preview["misBaseUrl"]!.GetValue<string>()));

            // Список теж має ознаку імпортованої організації.
            var list = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync("/api/global-admin/organizations"));
            var row = GlobalAdminOrganizationApiTests.OrganizationRows(list).Single(item => item!["id"]!.GetValue<string>() == organizationId)!;
            Assert.True(row["existsInLaboratory"]!.GetValue<bool>());
            Assert.True(row["inMis"]!.GetValue<bool>());
        }
        finally
        {
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task List_keeps_a_saved_address_organization_that_is_missing_in_mis()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        bundle.Organization.Caption = "Клініка лише з адресою";
        // МІС організацію не повертає: у списку вона лише тому, що для неї збережено адресу.
        _f.Directory.Bundles[organizationId] = bundle;
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PutAsJsonAsync($"/api/global-admin/organizations/{organizationId}/mis", new { baseUrl = "https://only-address.example/api" }));

            var list = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync("/api/global-admin/organizations"));
            var row = GlobalAdminOrganizationApiTests.OrganizationRows(list).SingleOrDefault(item => item!["id"]!.GetValue<string>() == organizationId);
            Assert.NotNull(row);
            Assert.False(row!["inMis"]!.GetValue<bool>());
            Assert.Equal(ApiText.Mis.ValidationOrganizationMissingInMis, row["missingReason"]!.GetValue<string>());
            Assert.Equal("https://only-address.example/api", row["misBaseUrl"]!.GetValue<string>());
            // Лише адреса — не імпорт: рядок не має вдавати імпортовану організацію.
            Assert.False(row["existsInLaboratory"]!.GetValue<bool>());
            Assert.Null(row["caption"]);
        }
        finally
        {
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task An_active_catalog_row_without_departments_is_not_imported_in_the_list_or_the_package()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        bundle.Organization.Caption = "Каталог без підрозділів";
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = organizationId, Caption = bundle.Organization.Caption });
        _f.Directory.Bundles[organizationId] = bundle;
        try
        {
            // Активний рядок довідника і тенант є, підрозділів немає — це не імпортована організація.
            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                db.MisOrganizations.Add(new OrgOrganization { Id = organizationId, Caption = bundle.Organization.Caption, RecordState = RecordStates.Active });
                await db.SaveChangesAsync();
                await db.RunAsTenantAsync(organizationId, async () =>
                {
                    db.Tenants.Add(new TnTenant { Id = organizationId, Name = bundle.Organization.Caption! });
                    await db.SaveChangesAsync();
                });
            }

            var admin = await _f.GlobalAdminAsync();
            var list = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync("/api/global-admin/organizations"));
            var row = GlobalAdminOrganizationApiTests.OrganizationRows(list).Single(item => item!["id"]!.GetValue<string>() == organizationId)!;
            // Список використовує той самий критерій, що й картка: без активного підрозділу імпорту немає.
            Assert.False(row["existsInLaboratory"]!.GetValue<bool>());

            var preview = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/package"));
            Assert.False(preview["existsInLaboratory"]!.GetValue<bool>());
        }
        finally
        {
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Archived_organization_with_a_saved_address_stays_in_the_list_with_its_caption()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        bundle.Organization.Caption = "Архівована клініка";
        // МІС організацію більше не повертає: рядок має лишитися з назвою, адресою та ознакою «архівовано».
        _f.Directory.Bundles[organizationId] = bundle;
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));
            await GlobalAdminOrganizationApiTests.Json(await admin.PutAsJsonAsync($"/api/global-admin/organizations/{organizationId}/mis", new { baseUrl = "https://archived.example/api" }));

            var archived = await GlobalAdminOrganizationApiTests.Json(await admin.DeleteAsync($"/api/global-admin/organizations/{organizationId}"));
            Assert.Equal(GlobalAdminController.OrganizationArchived, archived["message"]!.GetValue<string>());

            // Адреса лишається, щоб організацію можна було відновити.
            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                Assert.Equal("https://archived.example/api", (await db.MisOrganizationAddresses.AsNoTracking().SingleAsync(a => a.OrganizationId == organizationId)).BaseUrl);
            }

            var list = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync("/api/global-admin/organizations"));
            var row = GlobalAdminOrganizationApiTests.OrganizationRows(list).SingleOrDefault(item => item!["id"]!.GetValue<string>() == organizationId);
            Assert.NotNull(row);
            // Назва береться з довідника навіть для архівованого рядка.
            Assert.Equal("Архівована клініка", row!["caption"]!.GetValue<string>());
            Assert.True(row["archived"]!.GetValue<bool>());
            Assert.False(row["inMis"]!.GetValue<bool>());
            Assert.False(row["existsInLaboratory"]!.GetValue<bool>());
            Assert.Equal("https://archived.example/api", row["misBaseUrl"]!.GetValue<string>());
        }
        finally
        {
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Two_imported_organizations_in_different_tenants_are_both_reported_by_one_list_request()
    {
        // Це той випадок, заради якого існує політика переліку: адміністратор бачить ознаку імпорту
        // для організацій різних тенантів з одного запиту, хоча org_department закритий RLS.
        var firstId = Guid.NewGuid().ToString();
        var secondId = Guid.NewGuid().ToString();
        var first = GlobalAdminOrganizationApiTests.OrganizationBundle(firstId);
        var second = GlobalAdminOrganizationApiTests.OrganizationBundle(secondId);
        first.Organization.Caption = "Імпортована перша";
        second.Organization.Caption = "Імпортована друга";
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = firstId, Caption = first.Organization.Caption });
        _f.Directory.Organizations.Add(new MisOrganizationSummary { Id = secondId, Caption = second.Organization.Caption });
        _f.Directory.Bundles[firstId] = first;
        _f.Directory.Bundles[secondId] = second;
        try
        {
            var admin = await _f.GlobalAdminAsync();
            // Дві різні організації — це два різні тенанти в лабораторії.
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId = firstId }));
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId = secondId }));

            var list = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync("/api/global-admin/organizations"));
            var rows = GlobalAdminOrganizationApiTests.OrganizationRows(list);
            var firstRow = rows.Single(row => row!["id"]!.GetValue<string>() == firstId)!;
            var secondRow = rows.Single(row => row!["id"]!.GetValue<string>() == secondId)!;
            // Обидві ознаки з одного запиту: значить, читання підрозділів справді працює між тенантами.
            Assert.True(firstRow["existsInLaboratory"]!.GetValue<bool>());
            Assert.True(secondRow["existsInLaboratory"]!.GetValue<bool>());
            // Кожна організація — окремий тенант зі своїми підрозділами.
            using var scope = _f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            Assert.NotEqual(firstId, secondId);
            Assert.True(await db.RunAsTenantAsync(firstId, () => db.MisDepartments.AnyAsync(d => d.OrganizationId == firstId)));
            Assert.True(await db.RunAsTenantAsync(secondId, () => db.MisDepartments.AnyAsync(d => d.OrganizationId == secondId)));
        }
        finally
        {
            Cleanup(firstId);
            Cleanup(secondId);
        }
    }

    [Fact]
    public async Task Worker_with_two_mis_roles_stores_both_role_rows_and_applies_the_mapped_laboratory_role()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var employeeId = Guid.NewGuid().ToString();
        var employee = Employee(employeeId, Guid.NewGuid().ToString());
        // Дві ролі МІС: лікар і старша медсестра.
        employee.Roles = new List<MisRoleRow>
        {
            new() { Id = Guid.NewGuid().ToString(), Caption = "Лікар", Code = "SPECIALIST", EhealthType = "SPECIALIST" },
            new() { Id = Guid.NewGuid().ToString(), Caption = "Асистент", Code = "ASSISTANT", EhealthType = "ASSISTANT" }
        };
        _f.Directory.EmployeeBundles[organizationId + ":" + employeeId] = employee;
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>
        {
            new() { Id = employeeId, Name = "Працівник Тест", Department = "Приймання", UserIdIsEmpty = true }
        };
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                // Обидві ролі МІС є в каталозі лабораторії.
                var codes = await db.EnumRecords.AsNoTracking().Where(r => r.EnumType == "EhealthRoles" && (r.Code == "SPECIALIST" || r.Code == "ASSISTANT")).Select(r => r.Code).ToListAsync();
                Assert.Contains("SPECIALIST", codes);
                Assert.Contains("ASSISTANT", codes);
            }

            // Роль адміністратор не вибирав: імпорт бере типову з ролей МІС (SPECIALIST -> LAB_DOCTOR).
            var created = await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync(
                $"/api/global-admin/organizations/{organizationId}/employees",
                new { employeeId, identityLogin = "worker.two", identityPassword = "Secret1" }));
            Assert.Equal(employeeId, created["employeeId"]!.GetValue<string>());

            using var scope2 = _f.Services.CreateScope();
            var db2 = scope2.ServiceProvider.GetRequiredService<LisDbContext>();
            var stored = await db2.RunAsTenantAsync(organizationId, () => db2.Employees.AsNoTracking().Include(e => e.LabSettings).SingleAsync(e => e.Id == employeeId));
            Assert.Equal(new[] { "LAB_DOCTOR" }, stored.LabSettings!.LabRoles);
        }
        finally
        {
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            foreach (var key in _f.Directory.EmployeeBundles.Keys.Where(k => k.StartsWith(organizationId + ":", StringComparison.OrdinalIgnoreCase)).ToList())
                _f.Directory.EmployeeBundles.Remove(key);
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Unknown_mis_role_code_is_still_stored_in_the_laboratory_catalogue()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var employeeId = Guid.NewGuid().ToString();
        var employee = Employee(employeeId, Guid.NewGuid().ToString());
        employee.Roles = new List<MisRoleRow> { new() { Id = Guid.NewGuid().ToString(), Caption = "Невідома роль", Code = "SOME_NEW_ROLE", EhealthType = "SOME_NEW_ROLE" } };
        _f.Directory.EmployeeBundles[organizationId + ":" + employeeId] = employee;
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>
        {
            new() { Id = employeeId, Name = "Працівник Тест", Department = "Приймання", UserIdIsEmpty = true }
        };
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));
            // Невідомий код не губиться: рядок ролі зберігається, навіть без типової лабораторної ролі.
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync(
                $"/api/global-admin/organizations/{organizationId}/employees",
                new { employeeId, identityLogin = "worker.unknown", identityPassword = "Secret1" }));

            using var scope = _f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            Assert.True(await db.EnumRecords.AsNoTracking().AnyAsync(r => r.EnumType == "EhealthRoles" && r.Code == "SOME_NEW_ROLE"));
        }
        finally
        {
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            foreach (var key in _f.Directory.EmployeeBundles.Keys.Where(k => k.StartsWith(organizationId + ":", StringComparison.OrdinalIgnoreCase)).ToList())
                _f.Directory.EmployeeBundles.Remove(key);
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Worker_speciality_is_stored_and_the_missing_catalogue_row_is_created()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var employeeId = Guid.NewGuid().ToString();
        var employee = Employee(employeeId, Guid.NewGuid().ToString());
        var specialityId = Guid.NewGuid().ToString();
        employee.EmployeeSpecialities = new List<MisEmployeeSpecialityRow>
        {
            new()
            {
                Id = Guid.NewGuid().ToString(),
                EmployeeId = employeeId,
                SpecialityId = specialityId,
                IsMainSpeciality = true,
                Caption = "Лікар-лаборант",
                Speciality = new MisSpecialityRow { Id = specialityId, Caption = "Лікар-лаборант", Code = "LAB_DOC" }
            }
        };
        _f.Directory.EmployeeBundles[organizationId + ":" + employeeId] = employee;
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>
        {
            new() { Id = employeeId, Name = "Працівник Тест", Department = "Приймання", UserIdIsEmpty = true }
        };
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync(
                $"/api/global-admin/organizations/{organizationId}/employees",
                new { employeeId, identityLogin = "worker.spec", identityPassword = "Secret1" }));

            using var scope = _f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            // Рядок довідника спеціальностей створено, зв'язок працівника збережено.
            var speciality = await db.Specialities.AsNoTracking().SingleAsync(s => s.Id == specialityId);
            Assert.Equal("Лікар-лаборант", speciality.Caption);
            var link = await db.RunAsTenantAsync(organizationId, () => db.EmployeeSpecialities.AsNoTracking().SingleAsync(s => s.EmployeeId == employeeId && s.SpecialityId == specialityId));
            Assert.True(link.IsMainSpeciality);
        }
        finally
        {
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            foreach (var key in _f.Directory.EmployeeBundles.Keys.Where(k => k.StartsWith(organizationId + ":", StringComparison.OrdinalIgnoreCase)).ToList())
                _f.Directory.EmployeeBundles.Remove(key);
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Employees_list_returns_the_login_and_mis_roles_read_from_the_systems()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>();
        var ownerEmployeeId = bundle.OwnerEmployee!.Id;
        _f.Identity.ExistingLogin = "owner.live";
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations",
                new { organizationId, ownerIdentityLogin = "owner.live", ownerIdentityPassword = "Secret1", ownerLabRole = "LAB_ADMIN" }));

            var listed = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/employees"));
            var ownerRow = listed.AsArray().Single(row => row!["id"]!.GetValue<string>() == ownerEmployeeId)!;
            // Логін приходить з identity, ролі МІС — з ehd_employee, лабораторна роль — з налаштувань.
            Assert.Equal("owner.live", ownerRow["login"]!.GetValue<string>());
            Assert.True(ownerRow["hasAccount"]!.GetValue<bool>());
            Assert.True(ownerRow["isOwner"]!.GetValue<bool>());
            Assert.Contains(ownerRow["misRoleCodes"]!.AsArray().Select(code => code!.GetValue<string>()), code => code == "OWNER" || code == "SPECIALIST");
            Assert.Equal("LAB_ADMIN", ownerRow["labRoles"]![0]!.GetValue<string>());
        }
        finally
        {
            _f.Identity.ExistingLogin = "owner.existing";
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Second_import_keeps_one_organization_and_does_not_duplicate_rows()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var employeeId = Guid.NewGuid().ToString();
        var employee = Employee(employeeId, Guid.NewGuid().ToString());
        var specialityId = Guid.NewGuid().ToString();
        employee.EmployeeSpecialities = new List<MisEmployeeSpecialityRow>
        {
            new() { Id = Guid.NewGuid().ToString(), EmployeeId = employeeId, SpecialityId = specialityId, IsMainSpeciality = true, Caption = "Лікар-лаборант",
                Speciality = new MisSpecialityRow { Id = specialityId, Caption = "Лікар-лаборант", Code = "LAB_DOC" } }
        };
        employee.Roles = new List<MisRoleRow> { new() { Id = Guid.NewGuid().ToString(), Caption = "Лікар", Code = "SPECIALIST", EhealthType = "SPECIALIST" } };
        _f.Directory.EmployeeBundles[organizationId + ":" + employeeId] = employee;
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>
        {
            new() { Id = employeeId, Name = "Працівник Тест", Department = "Приймання", UserIdIsEmpty = true }
        };
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));
            // Повторний імпорт тієї самої організації — це і є «Оновити з МІС».
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            using var scope = _f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            // Один рядок організації, один набір підрозділів, один працівник власника.
            Assert.Equal(1, await db.MisOrganizations.AsNoTracking().CountAsync(o => o.Id == organizationId));
            Assert.Equal(3, await db.RunAsTenantAsync(organizationId, () => db.MisDepartments.CountAsync(d => d.OrganizationId == organizationId && d.RecordState == RecordStates.Active)));
            Assert.Equal(1, await db.RunAsTenantAsync(organizationId, () => db.Employees.CountAsync(e => e.OrganizationId == organizationId && e.Id == bundle.OwnerEmployee!.Id)));
            // Спеціальності та ролі не задвоєні: рівно двоє працівників (власник і працівник із пакета).
            Assert.Equal(2, await db.RunAsTenantAsync(organizationId, () => db.Employees.CountAsync(e => e.OrganizationId == organizationId)));
            Assert.Equal(1, await db.Specialities.AsNoTracking().CountAsync(s => s.Id == specialityId));
            Assert.Equal(1, await db.EnumRecords.AsNoTracking().CountAsync(r => r.EnumType == "EhealthRoles" && r.Code == "SPECIALIST"));
        }
        finally
        {
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            foreach (var key in _f.Directory.EmployeeBundles.Keys.Where(k => k.StartsWith(organizationId + ":", StringComparison.OrdinalIgnoreCase)).ToList())
                _f.Directory.EmployeeBundles.Remove(key);
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Second_import_keeps_the_role_and_the_identity_account_assigned_in_between()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var ownerEmployeeId = bundle.OwnerEmployee!.Id;
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            // Адміністратор призначає власнику іншу роль і прив'язує обліковий запис.
            var assignedRole = "LAB_TECHNICIAN";
            var assignedUserId = "44444444-4444-4444-8444-444444444444";
            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                await db.RunAsTenantAsync(organizationId, async () =>
                {
                    var owner = await db.Employees.Include(e => e.Person).Include(e => e.LabSettings).SingleAsync(e => e.Id == ownerEmployeeId);
                    owner.Person!.UserId = assignedUserId;
                    owner.LabSettings!.LabRoles = new List<string> { assignedRole };
                    await db.SaveChangesAsync();
                });
            }

            // Повторний імпорт не сміє перезаписати роль (MIS дає SPECIALIST -> LAB_DOCTOR) чи user_id.
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            using var scope2 = _f.Services.CreateScope();
            var db2 = scope2.ServiceProvider.GetRequiredService<LisDbContext>();
            var after = await db2.RunAsTenantAsync(organizationId, () => db2.Employees.AsNoTracking().Include(e => e.Person).Include(e => e.LabSettings).SingleAsync(e => e.Id == ownerEmployeeId));
            Assert.Equal(new[] { assignedRole }, after.LabSettings!.LabRoles);
            Assert.Equal(assignedUserId, after.Person!.UserId);
        }
        finally
        {
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task After_resync_the_employees_list_returns_the_main_speciality_for_an_existing_worker()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var employeeId = Guid.NewGuid().ToString();
        var employee = Employee(employeeId, Guid.NewGuid().ToString());
        var specialityId = Guid.NewGuid().ToString();
        _f.Directory.EmployeeBundles[organizationId + ":" + employeeId] = employee;
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>
        {
            new() { Id = employeeId, Name = "Працівник Тест", Department = "Приймання", UserIdIsEmpty = true }
        };
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            // МІС додала спеціальність уже після створення організації; працівник існує в лабораторії.
            employee.EmployeeSpecialities = new List<MisEmployeeSpecialityRow>
            {
                new() { Id = Guid.NewGuid().ToString(), EmployeeId = employeeId, SpecialityId = specialityId, IsMainSpeciality = true, Caption = "Лікар-лаборант",
                    Speciality = new MisSpecialityRow { Id = specialityId, Caption = "Лікар-лаборант", Code = "LAB_DOC" } }
            };
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            var listed = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/employees"));
            var row = listed.AsArray().SingleOrDefault(item => item!["id"]!.GetValue<string>() == employeeId);
            Assert.NotNull(row);
            Assert.Equal("Лікар-лаборант", row!["mainSpeciality"]!.GetValue<string>());
        }
        finally
        {
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            foreach (var key in _f.Directory.EmployeeBundles.Keys.Where(k => k.StartsWith(organizationId + ":", StringComparison.OrdinalIgnoreCase)).ToList())
                _f.Directory.EmployeeBundles.Remove(key);
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Employee_list_shows_every_stored_role_and_speciality()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var employeeId = Guid.NewGuid().ToString();
        var employee = Employee(employeeId, Guid.NewGuid().ToString());
        employee.Roles = new List<MisRoleRow>
        {
            new() { Id = Guid.NewGuid().ToString(), Caption = "Лікар", Code = "SPECIALIST", EhealthType = "SPECIALIST" },
            new() { Id = Guid.NewGuid().ToString(), Caption = "Асистент", Code = "ASSISTANT", EhealthType = "ASSISTANT" }
        };
        var mainSpecialityId = Guid.NewGuid().ToString();
        var secondSpecialityId = Guid.NewGuid().ToString();
        employee.EmployeeSpecialities = new List<MisEmployeeSpecialityRow>
        {
            new()
            {
                Id = Guid.NewGuid().ToString(), EmployeeId = employeeId, SpecialityId = secondSpecialityId, Caption = "Бактеріолог",
                Speciality = new MisSpecialityRow { Id = secondSpecialityId, Caption = "Бактеріолог", Code = "BACT" }
            },
            new()
            {
                Id = Guid.NewGuid().ToString(), EmployeeId = employeeId, SpecialityId = mainSpecialityId, IsMainSpeciality = true, Caption = "Лікар-лаборант",
                Speciality = new MisSpecialityRow { Id = mainSpecialityId, Caption = "Лікар-лаборант", Code = "LAB_DOC" }
            }
        };
        _f.Directory.EmployeeBundles[organizationId + ":" + employeeId] = employee;
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>
        {
            new() { Id = employeeId, Name = "Працівник Тест", Department = "Приймання", UserIdIsEmpty = true }
        };
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            var listed = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/employees"));
            var row = listed.AsArray().Single(item => item!["id"]!.GetValue<string>() == employeeId)!;

            var roles = row["misRoles"]!.AsArray();
            Assert.Equal(new[] { "ASSISTANT", "SPECIALIST" }, roles.Select(item => item!["code"]!.GetValue<string>()).ToArray());
            Assert.Equal("Асистент", roles[0]!["caption"]!.GetValue<string>());
            Assert.Equal("ASSISTANT", roles[0]!["ehealthType"]!.GetValue<string>());

            var specialities = row["specialities"]!.AsArray();
            Assert.Equal(2, specialities.Count);
            Assert.True(specialities[0]!["isMain"]!.GetValue<bool>());
            Assert.Equal("Лікар-лаборант", specialities[0]!["caption"]!.GetValue<string>());
            Assert.Equal("Бактеріолог", specialities[1]!["caption"]!.GetValue<string>());

            Assert.Equal("Лікар-лаборант", row["mainSpeciality"]!.GetValue<string>());
            Assert.Equal(new[] { "ASSISTANT", "SPECIALIST" }, row["misRoleCodes"]!.AsArray().Select(code => code!.GetValue<string>()).ToArray());
            Assert.Equal(new[] { "Асистент", "Лікар" }, row["misRoleCaptions"]!.AsArray().Select(code => code!.GetValue<string>()).ToArray());
            Assert.Contains(row["misRoleCodes"]!.AsArray().Select(code => code!.GetValue<string>()), code => code == row["employeeTypeCode"]!.GetValue<string>());
        }
        finally
        {
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            foreach (var key in _f.Directory.EmployeeBundles.Keys.Where(k => k.StartsWith(organizationId + ":", StringComparison.OrdinalIgnoreCase)).ToList())
                _f.Directory.EmployeeBundles.Remove(key);
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Employee_list_returns_every_role_and_speciality_in_a_stable_order()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        bundle.Roles.Clear();
        _f.Directory.Bundles[organizationId] = bundle;
        var ownerEmployeeId = bundle.OwnerEmployee!.Id;
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>();
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            var listed = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/employees"));
            var row = listed.AsArray().Single(item => item!["id"]!.GetValue<string>() == ownerEmployeeId)!;
            Assert.NotNull(row["misRoles"]);
            Assert.NotNull(row["specialities"]);
            Assert.NotNull(row["misRoleCodes"]);
            Assert.False(string.IsNullOrWhiteSpace(row["employeeTypeCode"]!.GetValue<string>()));
            Assert.Contains(row["misRoles"]!.AsArray(), item => item!["code"]!.GetValue<string>() == row["employeeTypeCode"]!.GetValue<string>());

            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                var stored = await db.RunAsTenantAsync(organizationId, () => db.EhdEmployees.AsNoTracking()
                    .Where(e => e.EmployeeId == ownerEmployeeId && e.RecordState == RecordStates.Active).Select(e => e.EmployeeTypeCode).ToListAsync());
                Assert.Equal(new[] { "OWNER" }, stored.ToArray());
            }
        }
        finally
        {
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Owner_roles_survive_a_package_that_carries_only_owner_specialities()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var ownerEmployeeId = bundle.OwnerEmployee!.Id;
        var specialityId = Guid.NewGuid().ToString();
        var role = new MisRoleRow { Id = Guid.NewGuid().ToString(), Caption = "Лікар", Code = "SPECIALIST", EhealthType = "SPECIALIST" };
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>();
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                var import = scope.ServiceProvider.GetRequiredService<EmployeeImportService>();
                await import.ApplyOwnerProfileAsync(organizationId, ownerEmployeeId, new[] { role }, Array.Empty<MisEmployeeSpecialityRow>(), Array.Empty<MisEhdSpecialityRow>());
                await import.ApplyOwnerProfileAsync(organizationId, ownerEmployeeId, Array.Empty<MisRoleRow>(), new[]
                {
                    new MisEmployeeSpecialityRow
                    {
                        Id = Guid.NewGuid().ToString(), EmployeeId = ownerEmployeeId, SpecialityId = specialityId, IsMainSpeciality = true, Caption = "Терапевт",
                        Speciality = new MisSpecialityRow { Id = specialityId, Caption = "Терапевт", Code = "THER" }
                    }
                }, Array.Empty<MisEhdSpecialityRow>());

                var active = await db.RunAsTenantAsync(organizationId, () => db.EhdEmployeeProfiles.AsNoTracking()
                    .Where(p => p.EmployeeId == ownerEmployeeId && p.RecordState == RecordStates.Active).Select(p => p.Code).ToListAsync());
                Assert.Contains(role.Code, active);
            }
        }
        finally
        {
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Owner_gets_every_role_and_speciality_from_the_root_package_blocks()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var ownerEmployeeId = bundle.OwnerEmployee!.Id;
        var specialityId = Guid.NewGuid().ToString();
        bundle.OwnerEmployeeSpecialities = new List<MisEmployeeSpecialityRow>
        {
            new()
            {
                Id = Guid.NewGuid().ToString(), EmployeeId = ownerEmployeeId, SpecialityId = specialityId, IsMainSpeciality = true, Caption = "Терапевт",
                Speciality = new MisSpecialityRow { Id = specialityId, Caption = "Терапевт", Code = "THER" }
            }
        };
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>();
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            using (var scope = _f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                var profiles = await db.RunAsTenantAsync(organizationId, () => db.EhdEmployeeProfiles.AsNoTracking()
                    .Where(p => p.EmployeeId == ownerEmployeeId && p.RecordState == RecordStates.Active).Select(p => p.Code).ToListAsync());
                Assert.Contains("SPECIALIST", profiles);
                var link = await db.RunAsTenantAsync(organizationId, () => db.EmployeeSpecialities.AsNoTracking().SingleAsync(s => s.EmployeeId == ownerEmployeeId && s.SpecialityId == specialityId));
                Assert.True(link.IsMainSpeciality);
                Assert.Equal("Терапевт", (await db.Specialities.AsNoTracking().SingleAsync(s => s.Id == specialityId)).Caption);
            }

            var listed = await GlobalAdminOrganizationApiTests.Json(await admin.GetAsync($"/api/global-admin/organizations/{organizationId}/employees"));
            var row = listed.AsArray().Single(item => item!["id"]!.GetValue<string>() == ownerEmployeeId)!;
            Assert.Contains(row["misRoles"]!.AsArray(), item => item!["code"]!.GetValue<string>() == "SPECIALIST");
            Assert.Contains(row["specialities"]!.AsArray(), item => item!["caption"]!.GetValue<string>() == "Терапевт");
            Assert.Equal("Терапевт", row["mainSpeciality"]!.GetValue<string>());
        }
        finally
        {
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Employee_type_is_filled_from_the_first_mis_role_when_the_package_has_none()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var employeeId = Guid.NewGuid().ToString();
        var employee = Employee(employeeId, Guid.NewGuid().ToString());
        employee.EhdEmployee.EmployeeTypeCode = null;
        employee.Roles = new List<MisRoleRow> { new() { Id = Guid.NewGuid().ToString(), Caption = "Лікар", Code = "eHealth_Specialist", EhealthType = "SPECIALIST" } };
        _f.Directory.EmployeeBundles[organizationId + ":" + employeeId] = employee;
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>();
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            using var scope = _f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var ehd = await db.RunAsTenantAsync(organizationId, () => db.EhdEmployees.AsNoTracking().SingleAsync(e => e.EmployeeId == employeeId));
            Assert.Equal("SPECIALIST", ehd.EmployeeTypeCode);
        }
        finally
        {
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            foreach (var key in _f.Directory.EmployeeBundles.Keys.Where(k => k.StartsWith(organizationId + ":", StringComparison.OrdinalIgnoreCase)).ToList())
                _f.Directory.EmployeeBundles.Remove(key);
            Cleanup(organizationId);
        }
    }

    [Fact]
    public async Task Flat_speciality_creates_the_catalogue_row_before_the_link()
    {
        var organizationId = Guid.NewGuid().ToString();
        var bundle = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        _f.Directory.Bundles[organizationId] = bundle;
        var employeeId = Guid.NewGuid().ToString();
        var employee = Employee(employeeId, Guid.NewGuid().ToString());
        var specialityId = Guid.NewGuid().ToString();
        employee.EmployeeSpecialities = new List<MisEmployeeSpecialityRow>
        {
            new() { Id = Guid.NewGuid().ToString(), EmployeeId = employeeId, SpecialityId = specialityId, Caption = "Хірург", Speciality = null }
        };
        _f.Directory.EmployeeBundles[organizationId + ":" + employeeId] = employee;
        _f.Directory.AccountlessEmployees[organizationId] = new List<MisEmployeeSummary>();
        try
        {
            var admin = await _f.GlobalAdminAsync();
            await GlobalAdminOrganizationApiTests.Json(await admin.PostAsJsonAsync("/api/global-admin/organizations", new { organizationId }));

            using var scope = _f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            Assert.Equal("Хірург", (await db.Specialities.AsNoTracking().SingleAsync(s => s.Id == specialityId)).Caption);
            var link = await db.RunAsTenantAsync(organizationId, () => db.EmployeeSpecialities.AsNoTracking().SingleAsync(s => s.EmployeeId == employeeId && s.SpecialityId == specialityId));
            Assert.Equal("Хірург", link.Caption);
        }
        finally
        {
            _f.Directory.AccountlessEmployees.Remove(organizationId);
            foreach (var key in _f.Directory.EmployeeBundles.Keys.Where(k => k.StartsWith(organizationId + ":", StringComparison.OrdinalIgnoreCase)).ToList())
                _f.Directory.EmployeeBundles.Remove(key);
            Cleanup(organizationId);
        }
    }

    private void Cleanup(string organizationId)
    {
        _f.Directory.Organizations.RemoveAll(row => row.Id == organizationId);
        _f.Directory.Bundles.Remove(organizationId);
        foreach (var key in _f.Directory.EmployeeBundles.Keys.Where(k => k.StartsWith(organizationId + ":", StringComparison.OrdinalIgnoreCase)).ToList())
            _f.Directory.EmployeeBundles.Remove(key);
    }

    private static MisEmployeeBundle ApprovedEmployee(string departmentId) => Employee(Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), departmentId);

    private int TotalPackageCalls() => _f.Directory.PackageCalls.Values.Sum();

    private static MisEmployeeBundle Employee(string employeeId, string serviceId, string? departmentId = null)
    {
        var personId = Guid.NewGuid().ToString();
        var ehdId = Guid.NewGuid().ToString();
        var partyId = Guid.NewGuid().ToString();
        return new MisEmployeeBundle
        {
            Person = new MisCmnPersonRow { Id = personId, LastName = "Працівник", Name = "Тест" },
            Employee = new MisOrgEmployeeRow { Id = employeeId, PersonId = personId, Caption = "Працівник Тест", DepartmentId = departmentId },
            EhdEmployee = new MisEhdEmployeeRow { Id = ehdId, EmployeeId = employeeId, PartyId = partyId, EhealthId = "eh-approved", EmployeeTypeCode = "SPECIALIST", Status = 1 },
            Party = new MisEhdPersonRow { Id = partyId, FirstName = "Тест", LastName = "Працівник", Discriminator = "EhealthEmployeeParty" },
            HealthCareServices = new List<MisHealthCareServiceRow> { new() { Id = serviceId, Caption = "Послуга" } },
            EmployeeServices = new List<MisEmployeeServiceRow> { new() { Id = Guid.NewGuid().ToString(), EmployeeId = ehdId, HealthCareServiceId = serviceId } }
        };
    }
}
