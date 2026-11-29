using System.Text.RegularExpressions;

namespace MedLink.LIS.Tests.Api;

public class GlobalAdminPageTests
{
    [Fact]
    public void Screen_does_not_translate_or_derive_the_role_from_a_guid()
    {
        var root = RepoRoot();
        var page = File.ReadAllText(Path.Combine(root, "src", "MedLink.LIS.Web", "src", "pages", "admin", "GlobalAdminPage.vue"));
        var menu = File.ReadAllText(Path.Combine(root, "src", "MedLink.LIS.Web", "src", "components", "baseElements", "menuDrawer.vue"));
        var access = File.ReadAllText(Path.Combine(root, "src", "MedLink.LIS.Web", "src", "utils", "menuAccess.js"));
        var layout = File.ReadAllText(Path.Combine(root, "src", "MedLink.LIS.Web", "src", "layouts", "baseLayout", "BaseLayout.vue"));
        var routes = File.ReadAllText(Path.Combine(root, "src", "MedLink.LIS.Web", "src", "router", "laboratoryRoutes.js"));
        Assert.Contains("$t('GlobalAdmin.", page);
        Assert.DoesNotContain("a6accf55", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("listOrganizations", page);
        Assert.Contains("created ()", page);
        Assert.Contains("$t('GlobalAdmin.Employee.AssignRole')", page);
        Assert.Contains("$t('GlobalAdmin.Mis.AddressLabel')", page);
        Assert.Contains("$t('GlobalAdmin.Mis.SaveAddress')", page);
        Assert.Contains("saveOrganizationMis", page);
        Assert.Contains("$t('GlobalAdmin.Employee.LoginLabel')", page);
        Assert.Contains("$t('GlobalAdmin.Employee.PasswordLabel')", page);
        Assert.Contains("Object.keys(ROLE)", page);
        Assert.Contains("globalAdmin: true", menu);
        Assert.Contains("this.user.isGlobalAdmin", menu);
        Assert.DoesNotContain("hasFullRights: true", menu);
        Assert.Contains("lab-global-admin", access);
        Assert.Contains("user.isGlobalAdmin", access);
        Assert.Contains("this.user", layout);
        Assert.Contains("lab-global-admin", routes);
        Assert.Contains("Організації та співробітники", routes);
        Assert.Contains("if (routeName === 'lab-global-admin' && !(user && user.isGlobalAdmin)) return false;", access);
        Assert.DoesNotContain("if (routeName === 'lab-global-admin' && (user && user.isGlobalAdmin)) return false;", access);
        Assert.DoesNotContain("if (routeName === 'lab-global-admin' && !(user && user.isGlobalAdmin)) return true;", access);
    }

    [Fact]
    public void Screen_loads_only_the_list_on_open_and_the_package_on_selection()
    {
        var page = File.ReadAllText(Path.Combine(RepoRoot(), "src", "MedLink.LIS.Web", "src", "pages", "admin", "GlobalAdminPage.vue"));

        Assert.Contains("getOrganizationPackage", page);
        Assert.Contains("archiveOrganization", page);

        var created = MethodBody(page, "created ()");
        Assert.Contains("loadOrganizations()", created);
        Assert.DoesNotContain("loadPackage", created);
        Assert.DoesNotContain("loadEmployees", created);
        Assert.DoesNotContain("getOrganizationPackage", created);

        Assert.DoesNotContain("loadEmployees", MethodBody(page, "async loadOrganizations ()"));

        var select = MethodBody(page, "async selectOrganization (event, row)");
        Assert.Contains("loadPackage(", select);
        Assert.Contains("loadEmployees(", select);
        Assert.Contains("getOrganizationPackage(", MethodBody(page, "async loadPackage (organizationId)"));
        Assert.Contains("listEmployees(", MethodBody(page, "async loadEmployees (organizationId)"));

        Assert.DoesNotContain("$t('GlobalAdmin.Notice.DefaultAddress')", created);
        Assert.Contains("loadEmployees", select);

        Assert.Contains("misAddressNotice", page);
        Assert.Contains("addressSavedNotice", page);
        Assert.Contains("$t('GlobalAdmin.Notice.AddressSaved')", page);
        Assert.Contains("defaultAddressNotice", page);
        Assert.Contains("$t('GlobalAdmin.Notice.DefaultAddress')", page);
        Assert.Contains("this.addressSavedNotice", MethodBody(page, "async saveMisAddress ()"));
        Assert.Contains("this.defaultAddressNotice", select);

        Assert.Contains("$t('GlobalAdmin.Organization.ArchivedBadge')", page);
        Assert.Contains("archived", select);
        Assert.Contains("archivedNotice", page);
        Assert.Contains("archivedSelected", page);
        Assert.Contains("!packageInMis && !archivedSelected", page);
        var archivedBranch = select.Substring(select.IndexOf("if (row.archived)", StringComparison.Ordinal));
        var branchEnd = archivedBranch.IndexOf('}');
        Assert.Contains("return", archivedBranch);
        Assert.DoesNotContain("loadPackage", archivedBranch[..branchEnd]);
        Assert.DoesNotContain("describeApiError", archivedBranch[..branchEnd]);

        Assert.Contains("ownerFormOpen", page);
        Assert.Contains("ownerIdentityLogin", page);
        Assert.Contains("ownerIdentityPassword", page);
        Assert.Contains("ownerLabRole", page);
        Assert.Contains("$t('GlobalAdmin.OwnerForm.Login')", page);
        Assert.Contains("$t('GlobalAdmin.OwnerForm.Password')", page);
        Assert.Contains("$t('GlobalAdmin.OwnerForm.Role')", page);
        Assert.Contains("$t('GlobalAdmin.OwnerForm.Hint')", page);
        Assert.Contains("openOwnerForm", page);
        Assert.Contains("labRole: null", page);
        Assert.Contains("ownerNote", page);
        Assert.Contains("globalAdminOwnerNote", page);
        Assert.Contains("!props.row.hasAccount", page);

        Assert.Contains("props.row.login", page);
        Assert.Contains("globalAdminEmployeeLogin", page);
        Assert.Contains("$t('GlobalAdmin.Employee.MisRoles'", page);
        Assert.Contains("misRoleNames", page);
        Assert.Contains("$t('GlobalAdmin.Employee.LabRole'", page);
        Assert.Contains("globalAdminEmployeeLabRole", page);
        Assert.Contains("$t('GlobalAdmin.Employee.Speciality'", page);
        Assert.Contains("props.row.mainSpeciality", page);
        Assert.Contains("v-if=\"!props.row.labRoles || !props.row.labRoles.length\"", page);

        Assert.Contains("$t('GlobalAdmin.Organization.Resync')", page);
        Assert.Contains("globalAdminResyncOrganization", page);
        Assert.Contains("resyncOrganization", page);
        Assert.Contains("v-if=\"!organizationPackage.existsInLaboratory\"", page);
        Assert.Contains("{ name: 'speciality', label: this.$t('GlobalAdmin.Column.Speciality'), field: 'mainSpeciality'", page);
        Assert.Contains("globalAdminEmployeeSpecialityEmpty", page);
        Assert.Contains("body-cell-speciality", page);
        Assert.Contains("$t('GlobalAdmin.Column.EmployeeType')", page);
        Assert.Contains("globalAdminEmployeeTypeEmpty", page);
        Assert.Contains("body-cell-employeeTypeCode", page);

        Assert.Contains("$t('GlobalAdmin.Column.Edrpou')", page);
        Assert.Contains("$t('GlobalAdmin.Card.EhealthId'", page);
        Assert.Contains("$t('GlobalAdmin.Card.ClientId'", page);
        Assert.Contains("$t('GlobalAdmin.Card.Owner'", page);
        Assert.Contains("$t('GlobalAdmin.Departments.Title')", page);
        Assert.Contains("$t('GlobalAdmin.Divisions.Title')", page);
        Assert.Contains("$t('GlobalAdmin.Column.Department')", page);
        Assert.Contains("$t('GlobalAdmin.Organization.Create')", page);
        Assert.Contains("$t('GlobalAdmin.Organization.Exists')", page);
        Assert.Contains("existsInLaboratory", page);
        Assert.Contains("$t('GlobalAdmin.Organization.MissingInMis')", page);
        Assert.Contains("$t('GlobalAdmin.Organization.Archive')", page);

        Assert.DoesNotContain("payload.failures", page);
        Assert.DoesNotContain("organizationFailureWarning", page);
        Assert.DoesNotContain("organizationFailures", page);
    }

    [Fact]
    public void Screen_shows_every_speciality_and_marks_the_main_one()
    {
        var page = File.ReadAllText(Path.Combine(RepoRoot(), "src", "MedLink.LIS.Web", "src", "pages", "admin", "GlobalAdminPage.vue"));

        Assert.Contains("props.row.specialities", page);
        Assert.Contains("v-for=\"item in props.row.specialities\"", page);
        Assert.Contains("item.isMain", page);
        Assert.Contains("$t('GlobalAdmin.Employee.MainSpecialityBadge')", page);
        Assert.Contains("globalAdminEmployeeMainSpeciality", page);
        Assert.Contains("globalAdminEmployeeSpecialityList", page);
        Assert.Contains("row.misRoles.map(role => role.caption || role.code)", page);
        Assert.Contains("props.row.employeeTypeCode", page);
        Assert.DoesNotContain("//", page, StringComparison.Ordinal);
    }

    private static string MethodBody(string page, string signature)
    {
        var start = page.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start > 0, signature + " не знайдено");
        var next = Regex.Match(page.Substring(start + signature.Length), @"\n    (async )?[a-zA-Z]+ ?\(");
        var length = next.Success ? next.Index : page.Length - start - signature.Length;
        return page.Substring(start, signature.Length + length);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "src", "MedLink.LIS.Web", "src", "pages", "admin"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Корінь репозиторію не знайдено");
    }
}
