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
        Assert.DoesNotContain("$t(", page);
        Assert.DoesNotContain("a6accf55", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("listOrganizations", page);
        Assert.Contains("created ()", page);
        Assert.Contains("Призначити роль", page);
        Assert.Contains("Адреса МІС", page);
        Assert.Contains("Зберегти адресу МІС", page);
        Assert.Contains("saveOrganizationMis", page);
        Assert.Contains("Логін", page);
        Assert.Contains("Пароль", page);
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

        // created() лише читає список: жодного виклику пакета чи співробітників.
        var created = MethodBody(page, "created ()");
        Assert.Contains("loadOrganizations()", created);
        Assert.DoesNotContain("loadPackage", created);
        Assert.DoesNotContain("loadEmployees", created);
        Assert.DoesNotContain("getOrganizationPackage", created);

        // Елемент списку не тягне співробітників.
        Assert.DoesNotContain("loadEmployees", MethodBody(page, "async loadOrganizations ()"));

        // Вибір організації читає пакет і співробітників.
        var select = MethodBody(page, "async selectOrganization (event, row)");
        Assert.Contains("loadPackage(", select);
        Assert.Contains("loadEmployees(", select);
        Assert.Contains("getOrganizationPackage(", MethodBody(page, "async loadPackage (organizationId)"));
        Assert.Contains("listEmployees(", MethodBody(page, "async loadEmployees (organizationId)"));

        // Без збереженої адреси МІС пакет все одно читається: підказки «спочатку збережіть адресу» більше немає.
        Assert.DoesNotContain("Спочатку збережіть адресу МІС", select);
        Assert.Contains("loadEmployees", select);

        // Повідомлення про адресу не просто оголошене, а справді встановлюється.
        Assert.Contains("misAddressNotice", page);
        Assert.Contains("addressSavedNotice", page);
        Assert.Contains("Адресу МІС збережено", page);
        Assert.Contains("defaultAddressNotice", page);
        Assert.Contains("Використовується адреса Нашої МІС", page);
        // Після успішного збереження показується «Адресу МІС збережено».
        Assert.Contains("this.addressSavedNotice", MethodBody(page, "async saveMisAddress ()"));
        // Коли пакет прочитано з адреси Нашої МІС (своєї адреси немає), показується відповідне повідомлення.
        Assert.Contains("this.defaultAddressNotice", select);

        // Архівований рядок позначений, і його вибір не читає пакет.
        Assert.Contains("Архівовано", page);
        Assert.Contains("archived", select);
        Assert.Contains("archivedNotice", page);
        // Для архівованого рядка не показуємо ні банер «немає в МІС», ні кнопку архівування.
        Assert.Contains("archivedSelected", page);
        Assert.Contains("!packageInMis && !archivedSelected", page);
        // Вибір архівованого рядка не робить жодного запиту і не дає помилки.
        var archivedBranch = select.Substring(select.IndexOf("if (row.archived)", StringComparison.Ordinal));
        var branchEnd = archivedBranch.IndexOf('}');
        Assert.Contains("return", archivedBranch);
        Assert.DoesNotContain("loadPackage", archivedBranch[..branchEnd]);
        Assert.DoesNotContain("describeApiError", archivedBranch[..branchEnd]);

        // Форма власника: логін, пароль, роль без значення за замовчуванням і пояснення про identity.
        Assert.Contains("ownerFormOpen", page);
        Assert.Contains("ownerIdentityLogin", page);
        Assert.Contains("ownerIdentityPassword", page);
        Assert.Contains("ownerLabRole", page);
        Assert.Contains("Логін власника", page);
        Assert.Contains("Пароль власника", page);
        Assert.Contains("Роль власника", page);
        Assert.Contains("через сервер ідентифікації", page);
        Assert.Contains("openOwnerForm", page);
        Assert.Contains("labRole: null", page);
        // Українське пояснення, коли організацію створено без ролі.
        Assert.Contains("ownerNote", page);
        Assert.Contains("globalAdminOwnerNote", page);
        // У працівника з обліковим записом логін і пароль не показуються.
        Assert.Contains("!props.row.hasAccount", page);

        // Працівник із роллю в лабораторії: логін, ролі МІС і спеціальність — лише читання.
        Assert.Contains("props.row.login", page);
        Assert.Contains("globalAdminEmployeeLogin", page);
        Assert.Contains("Ролі в МІС", page);
        Assert.Contains("props.row.misRoleCaptions", page);
        Assert.Contains("Роль у лабораторії", page);
        Assert.Contains("globalAdminEmployeeLabRole", page);
        Assert.Contains("Спеціальність", page);
        Assert.Contains("props.row.mainSpeciality", page);
        // Вибір ролі та логін/пароль лишаються лише для тих, у кого ролі ще немає.
        Assert.Contains("v-if=\"!props.row.labRoles || !props.row.labRoles.length\"", page);

        // Уже імпортовану організацію можна оновити з МІС; кнопки створення при цьому не видно.
        Assert.Contains("Оновити з МІС", page);
        Assert.Contains("globalAdminResyncOrganization", page);
        Assert.Contains("resyncOrganization", page);
        Assert.Contains("v-if=\"!organizationPackage.existsInLaboratory\"", page);
        // Стовпець спеціальності видимий завжди, навіть коли значення немає.
        Assert.Contains("{ name: 'speciality', label: 'Спеціальність'", page);
        Assert.Contains("globalAdminEmployeeSpecialityEmpty", page);
        Assert.Contains("body-cell-speciality", page);

        // Тексти картки, власника, підрозділів і місць провадження.
        Assert.Contains("ЄДРПОУ", page);
        Assert.Contains("eHealthId", page);
        Assert.Contains("Ідентифікатор клієнта eHealth", page);
        Assert.Contains("Власник", page);
        Assert.Contains("Підрозділи", page);
        Assert.Contains("Місце провадження", page);
        Assert.Contains("Підрозділ", page);
        Assert.Contains("Створити в лабораторії", page);
        Assert.Contains("Організація вже створена", page);
        Assert.Contains("existsInLaboratory", page);
        Assert.Contains("Організації немає в списку МІС", page);
        Assert.Contains("Архівувати", page);

        // Банер невдач прибрано.
        Assert.DoesNotContain("payload.failures", page);
        Assert.DoesNotContain("organizationFailureWarning", page);
        Assert.DoesNotContain("organizationFailures", page);
        Assert.DoesNotContain("$t(", page);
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
