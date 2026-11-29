using System.Net;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Mis;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace MedLink.LIS.Tests.Api;

public class EvomisMisDirectoryTests
{
    private const string Secret = "client-secret-must-not-leak";

    [Fact]
    public async Task Inactive_organization_is_excluded_and_a_secret_does_not_reach_the_dto()
    {
        var handler = new MisHandler();
        handler.Body = request => request.RequestUri!.AbsolutePath switch
        {
            "/api/Organization" => """
                [
                  {"id":"org-active","caption":"Активна","recordState":2},
                  {"id":"org-inactive","caption":"Неактивна","recordState":4}
                ]
                """,
            "/api/EhealthOrganization" => $$"""
                [
                  {"id":"eh-1","organizationId":"org-active","edrpou":"12345678","ehealthId":"eh-legal","securityClientSecret":"{{Secret}}","recordState":2},
                  {"id":"eh-2","organizationId":"org-inactive","edrpou":"00000000","recordState":2}
                ]
                """,
            _ => "[]"
        };
        var directory = Create(handler);

        var list = await directory.OrganizationsAsync(MisRoot);

        Assert.Equal(new[] { "org-active" }, list.Select(row => row.Id).ToArray());
        Assert.Equal("12345678", list[0].Edrpou);
        Assert.Equal("eh-legal", list[0].EhealthId);
        Assert.DoesNotContain(Secret, JsonSerializer.Serialize(list), StringComparison.Ordinal);
        Assert.DoesNotContain(handler.Paths, path => path.Contains("/api/Department", StringComparison.Ordinal));
        Assert.Equal("Bearer unit-token", handler.Authorization);
        // Список — рівно два сторінкові читання, без пакета.
        Assert.Equal(2, handler.Paths.Count);
    }

    [Fact]
    public async Task Organization_without_record_state_is_listed_and_an_explicit_other_state_is_not()
    {
        var handler = new MisHandler();
        handler.Body = request => request.RequestUri!.AbsolutePath switch
        {
            "/api/Organization" => """
                [
                  {"id":"org-live","caption":"Жива клініка","fullName":"Жива клініка повна","code":"LIVE","parentId":null},
                  {"id":"org-dead","caption":"Закрита","fullName":"Закрита повна","code":"DEAD","parentId":null,"recordState":4},
                  {"id":"org-other","caption":"Інший стан","fullName":"Інший стан","code":"OTH","parentId":null,"recordState":0}
                ]
                """,
            "/api/EhealthOrganization" => """
                [
                  {"id":"eh-live","organizationId":"org-live","caption":"Жива","edrpou":"12345678","ehealthId":"legal-live"},
                  {"id":"eh-dead","organizationId":"org-dead","edrpou":"00000000","ehealthId":"legal-dead","recordState":4}
                ]
                """,
            _ => "[]"
        };

        var list = await Create(handler).OrganizationsAsync(MisRoot);

        Assert.Equal(new[] { "org-live" }, list.Select(row => row.Id).ToArray());
        Assert.Equal("Жива клініка", list[0].Caption);
        Assert.Equal("12345678", list[0].Edrpou);
        Assert.Equal("legal-live", list[0].EhealthId);
    }

    [Fact]
    public async Task Package_is_read_with_one_request_and_maps_every_section()
    {
        var handler = new MisHandler { Body = PackageBody };
        var directory = Create(handler);

        var package = await directory.OrganizationPackageAsync("org-1", MisRoot);

        // Один і той самий пакет замість шести окремих читання.
        Assert.NotNull(package);
        Assert.Single(handler.Paths);
        Assert.StartsWith("/api/AdminOrganization/package", handler.Paths[0], StringComparison.Ordinal);
        Assert.Contains("organizationId=org-1", handler.Paths[0], StringComparison.Ordinal);

        var bundle = package!.Bundle;
        Assert.Equal("org-1", bundle.Organization.Id);
        Assert.Equal("Клініка", bundle.Organization.Caption);
        Assert.Equal("Клініка повна", bundle.Organization.FullName);
        Assert.Equal("12345678", bundle.EhealthOrganization!.Edrpou);
        Assert.Equal("client-1", bundle.EhealthOrganization.SecurityClientId);

        // Підрозділи: recordState 4 відкинуто.
        Assert.Equal(new[] { "dep-1", "dep-2" }, bundle.Departments.Select(row => row.Id).OrderBy(id => id).ToArray());
        Assert.Equal("Приймання", bundle.Departments.Single(row => row.Id == "dep-1").DepartmentType!.Caption);

        // Підрозділи eHealth і місця провадження мають правильний дискримінатор.
        var division = bundle.Divisions.Single(row => row.Id == "div-1");
        Assert.Equal("EhealthDivision", division.Discriminator);
        var unit = bundle.Divisions.Single(row => row.Id == "unit-1");
        Assert.Equal("EhealthLicensedUnit", unit.Discriminator);

        // Власник заповнений з кореневих блоків пакета.
        Assert.Equal("owner-1", bundle.Owner!.Id);
        Assert.Equal("Іван", bundle.Owner.FirstName);
        Assert.Equal("Власник Іван", bundle.OwnerEmployee!.Caption);

        // Співробітники: лише APPROVED і з непорожнім ehealthId.
        Assert.Equal(new[] { "emp-a" }, package.Employees.Select(row => row.Employee.Id).ToArray());
        Assert.Equal("eh-a", package.Employees[0].EhdEmployee.EhealthId);

        // Картка дає контакти, а неактивні рядки в пакет не потрапляють.
        Assert.Equal(new[] { "addr-1" }, bundle.Addresses.Select(row => row.Id).ToArray());
        Assert.Equal(new[] { "phone-1" }, bundle.Phones.Select(row => row.Id).ToArray());
        Assert.Equal(new[] { "doc-1" }, bundle.Documents.Select(row => row.Id).ToArray());
        Assert.Equal(new[] { "lic-1" }, bundle.Licenses.Select(row => row.Id).ToArray());
        Assert.Equal(new[] { "arc-1" }, bundle.Archives.Select(row => row.Id).ToArray());

        var serialized = JsonSerializer.Serialize(package);
        Assert.DoesNotContain(Secret, serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("securityClientSecret", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("addr-off", serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("phone-off", serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("emp-b", serialized, StringComparison.Ordinal);

        // Ні /Ext/, ні окремих довідників підрозділів пакет не читає.
        Assert.DoesNotContain(handler.Paths, path => path.Contains("/Ext/", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Paths, path => path.Contains("api/EhealthDivision", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Paths, path => path.Contains("api/EhealthEmployee", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Paths, path => path.Contains("api/Department", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Package_without_a_body_is_null_and_an_empty_id_does_not_call_the_network()
    {
        var handler = new MisHandler { Body = _ => "[]" };
        var directory = Create(handler);

        Assert.Null(await directory.OrganizationPackageAsync("org-1", MisRoot));
        Assert.Null(await directory.OrganizationAsync("org-1", MisRoot));
        Assert.Equal(2, handler.Paths.Count);

        handler.Paths.Clear();
        Assert.Null(await directory.OrganizationPackageAsync("", MisRoot));
        Assert.Empty(handler.Paths);
    }

    [Fact]
    public async Task Employee_without_ehealth_id_or_approval_is_filtered_for_both_status_shapes()
    {
        var handler = new MisHandler();
        handler.Body = request =>
        {
            if (request.RequestUri!.AbsolutePath != "/api/AdminOrganization/package") return "[]";
            return """
                {
                  "organization": {"id":"org-1","caption":"Клініка"},
                  "employees": [
                    {"id":"eh-a","employeeId":"emp-a","caption":"Затверджений","ehealthId":"ehealth-a","employeeTypeCode":"SPECIALIST","status":1,"recordState":2,"userId":"","organizationId":"org-1"},
                    {"id":"eh-b","employeeId":"emp-b","caption":"Без ідентифікатора","ehealthId":"","employeeTypeCode":"SPECIALIST","status":"APPROVED","recordState":2,"organizationId":"org-1"},
                    {"id":"eh-c","employeeId":"emp-c","caption":"Зупинений","ehealthId":"ehealth-c","employeeTypeCode":"DOCTOR","status":2,"recordState":2,"organizationId":"org-1"},
                    {"id":"eh-d","employeeId":"emp-d","caption":"Рядком","ehealthId":"ehealth-d","employeeTypeCode":"OWNER","status":"APPROVED","recordState":2,"userId":"11111111-1111-1111-1111-111111111111","organizationId":"org-1"},
                    {"id":"eh-e","employeeId":"emp-e","caption":"Видалений","ehealthId":"ehealth-e","status":1,"recordState":4,"organizationId":"org-1"},
                    {"id":"eh-f","employeeId":"emp-f","caption":"Без стану","ehealthId":"ehealth-f","status":1,"organizationId":"org-1"}
                  ]
                }
                """;
        };

        var package = await Create(handler).OrganizationPackageAsync("org-1", MisRoot);

        Assert.NotNull(package);
        Assert.Equal(new[] { "emp-a", "emp-d", "emp-f" }, package!.Employees.Select(row => row.Employee.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task Employee_on_demand_import_reads_its_own_card_once()
    {
        var handler = new MisHandler();
        handler.Body = request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/EhealthEmployee")
                return """[{"id":"card-a","employeeId":"emp-a","caption":"А","ehealthId":"eh-a","employeeTypeCode":"SPECIALIST","status":1,"recordState":2,"organizationId":"org-1"}]""";
            if (path == "/api/EhealthEmployee/Ext/card-a") return """{"id":"card-a","employeeId":"emp-a","caption":"А повна","ehealthId":"eh-a","status":1,"recordState":2,"organizationId":"org-1"}""";
            return "[]";
        };

        var employee = await Create(handler).EmployeeAsync("org-1", "emp-a", MisRoot);

        Assert.NotNull(employee);
        Assert.Equal("А повна", employee!.Employee.Caption);
        Assert.Equal(1, handler.Paths.Count(path => path.Contains("/api/EhealthEmployee", StringComparison.Ordinal) && !path.Contains("/Ext/", StringComparison.Ordinal)));
        Assert.Equal(1, handler.Paths.Count(path => path.Contains("/api/EhealthEmployee/Ext/card-a", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Empty_base_url_does_not_call_the_network()
    {
        var handler = new MisHandler { Body = _ => throw new InvalidOperationException("network") };
        var error = await Assert.ThrowsAsync<LisException>(() => Create(handler).OrganizationsAsync(""));
        Assert.Equal(EvomisMisDirectory.AddressIsNotConfigured, error.Message);
        Assert.Empty(handler.Paths);
    }

    [Fact]
    public async Task Unknown_provider_is_rejected_without_calling_evomis()
    {
        var handler = new MisHandler { Body = _ => throw new InvalidOperationException("network") };
        var configured = new ConfiguredMisDirectory(Options.Create(new MisOptions { Provider = "other", BaseUrl = "" }), Create(handler));
        var error = await Assert.ThrowsAsync<LisException>(() => configured.OrganizationsAsync(MisRoot));
        Assert.Equal(ConfiguredMisDirectory.UnknownProvider, error.Message);
        Assert.Empty(handler.Paths);
    }

    [Fact]
    public async Task Empty_appsettings_base_url_uses_the_passed_address_and_the_accountless_employee_endpoint()
    {
        var handler = new MisHandler();
        handler.Body = request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/api/Organization", StringComparison.Ordinal)) return """[{"id":"org-1","caption":"Клініка","recordState":2}]""";
            if (path.EndsWith("/api/EhealthOrganization", StringComparison.Ordinal)) return "[]";
            if (path.Contains("/api/AdminOrganization/synced-employees-without-account", StringComparison.Ordinal))
                return """[{"employeeId":"emp-1","personId":"p-1","departmentId":"d-1","caption":"Іваненко","departmentCaption":"Лабораторія","email":"a@b.c","phone":"380"},{"employeeId":"emp-off","caption":"Закритий","recordState":4}]""";
            return "[]";
        };
        var directory = new ConfiguredMisDirectory(Options.Create(new MisOptions { Provider = "evomis", BaseUrl = "" }), Create(handler));
        const string root = "https://clinic.example/link/api";

        var list = await directory.OrganizationsAsync(root);
        Assert.Equal(new[] { "org-1" }, list.Select(row => row.Id).ToArray());
        Assert.All(handler.Addresses, address => Assert.StartsWith(root + "/", address, StringComparison.Ordinal));

        var before = handler.Paths.Count;
        var people = await directory.EmployeesWithoutAccountAsync("org-1", root);
        var added = handler.Paths.Skip(before).ToList();
        Assert.Equal(new[] { "emp-1" }, people.Select(row => row.Id).ToArray());
        Assert.Equal("emp-1", people[0].Id);
        Assert.Equal("Іваненко", people[0].Name);
        Assert.Equal("Лабораторія", people[0].Department);
        Assert.True(people[0].UserIdIsEmpty);
        Assert.Single(added);
        Assert.Contains("/api/AdminOrganization/synced-employees-without-account", added[0], StringComparison.Ordinal);
        Assert.Contains("organizationId=org-1", added[0], StringComparison.Ordinal);
        Assert.DoesNotContain(added, path => path.Contains("/api/EhealthEmployee", StringComparison.Ordinal));
        Assert.StartsWith(root + "/", handler.Addresses[^1], StringComparison.Ordinal);

        var syncBefore = handler.Addresses.Count;
        await directory.OrganizationPackageAsync("org-1", "https://org.example/api");
        var synced = handler.Addresses.Skip(syncBefore).ToList();
        Assert.Single(synced);
        Assert.All(synced, address => Assert.StartsWith("https://org.example/api/", address, StringComparison.Ordinal));
        Assert.Contains(synced, address => address.Contains("/api/AdminOrganization/package", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rate_limited_request_waits_and_succeeds_on_a_single_retry()
    {
        var handler = new MisHandler();
        handler.Body = _ => """[{"id":"org-1","caption":"Клініка","recordState":2}]""";
        handler.TooManyRequests["/api/Organization"] = 1;

        var list = await Create(handler).OrganizationsAsync(MisRoot);

        Assert.Equal(new[] { "org-1" }, list.Select(row => row.Id).ToArray());
        // Один 429 і рівно одна повторна спроба, а не цикл.
        Assert.Equal(2, handler.Paths.Count(path => path.StartsWith("/api/Organization", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Persistent_rate_limit_is_reported_as_the_mis_status()
    {
        var handler = new MisHandler();
        handler.Body = _ => """[{"id":"org-1","caption":"Клініка","recordState":2}]""";
        handler.TooManyRequests["/api/Organization"] = 5;

        var error = await Assert.ThrowsAsync<LisException>(() => Create(handler).OrganizationsAsync(MisRoot));

        Assert.Equal(429, error.StatusCode);
        Assert.Equal("МІС повернула помилку 429", error.Message);
        Assert.Equal(2, handler.Paths.Count(path => path.StartsWith("/api/Organization", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Package_is_rate_limited_with_a_single_retry()
    {
        var handler = new MisHandler { Body = PackageBody };
        handler.TooManyRequests["/api/AdminOrganization/package"] = 1;

        var package = await Create(handler).OrganizationPackageAsync("org-1", MisRoot);

        Assert.NotNull(package);
        Assert.Equal(2, handler.Paths.Count(path => path.Contains("/api/AdminOrganization/package", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Card_keeps_a_nested_row_without_record_state_and_drops_a_deleted_one()
    {
        var handler = new MisHandler { Body = request => request.RequestUri!.AbsolutePath != "/api/AdminOrganization/package" ? "[]" : """
            {
              "organization": {"id":"org-1","caption":"Клініка","recordState":2},
              "card": {
                "addresses":[{"id":"addr-no-state","street":"Хрещатик"},{"id":"addr-deleted","street":"Закрита","recordState":4}],
                "phones":[{"id":"phone-no-state","number":"1"},{"id":"phone-deleted","number":"0","recordState":4}],
                "documents":[{"id":"doc-no-state","number":"АА"},{"id":"doc-deleted","number":"ББ","recordState":4}],
                "licenses":[{"id":"lic-no-state"},{"id":"lic-deleted","recordState":4}],
                "archives":[{"id":"arc-no-state"},{"id":"arc-deleted","recordState":4}],
                "accreditation":{"id":"acc-no-state"}
              }
            }
            """ };

        var bundle = (await Create(handler).OrganizationPackageAsync("org-1", MisRoot))!.Bundle;

        // recordState відсутній — рядок активний; recordState 4 — рядок не потрапляє в пакет.
        Assert.Equal(new[] { "addr-no-state" }, bundle.Addresses.Select(row => row.Id).ToArray());
        Assert.Equal(new[] { "phone-no-state" }, bundle.Phones.Select(row => row.Id).ToArray());
        Assert.Equal(new[] { "doc-no-state" }, bundle.Documents.Select(row => row.Id).ToArray());
        Assert.Equal(new[] { "lic-no-state" }, bundle.Licenses.Select(row => row.Id).ToArray());
        Assert.Equal(new[] { "arc-no-state" }, bundle.Archives.Select(row => row.Id).ToArray());
        Assert.Equal("acc-no-state", bundle.Accreditation!.Id);
        var serialized = JsonSerializer.Serialize(bundle);
        Assert.DoesNotContain("addr-deleted", serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("phone-deleted", serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("doc-deleted", serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("lic-deleted", serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("arc-deleted", serialized, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Out_of_range_division_coordinates_are_stored_as_zero_instead_of_failing()
    {
        // МІС інколи віддає сміття в координатах; колонка numeric(18,2), тому збереження падало на переповненні.
        var handler = new MisHandler { Body = request => request.RequestUri!.AbsolutePath != "/api/AdminOrganization/package" ? "[]" : """
            {
              "organization": {"id":"org-1","caption":"Клініка","recordState":2},
              "departments": [{"id":"dep-1","caption":"Приймання","organizationId":"org-1","recordState":2}],
              "divisions": [
                {"id":"div-huge","name":"Сміття","departmentId":"dep-1","organizationId":"org-1","recordState":2,"locationLatitude":11111111111111110000,"locationLongitude":88888888888},
                {"id":"div-precise","name":"Занадто точні","departmentId":"dep-1","organizationId":"org-1","recordState":2,"locationLatitude":50.43499,"locationLongitude":30.51661},
                {"id":"div-good","name":"Нормальні","departmentId":"dep-1","organizationId":"org-1","recordState":2,"locationLatitude":50.45,"locationLongitude":30.52}
              ]
            }
            """ };

        var bundle = (await Create(handler).OrganizationPackageAsync("org-1", MisRoot))!.Bundle;

        Assert.Equal(0m, bundle.Divisions.Single(row => row.Id == "div-huge").LocationLatitude);
        Assert.Equal(0m, bundle.Divisions.Single(row => row.Id == "div-huge").LocationLongitude);
        Assert.Equal(0m, bundle.Divisions.Single(row => row.Id == "div-precise").LocationLatitude);
        Assert.Equal(0m, bundle.Divisions.Single(row => row.Id == "div-precise").LocationLongitude);
        Assert.Equal(50.45m, bundle.Divisions.Single(row => row.Id == "div-good").LocationLatitude);
        Assert.Equal(30.52m, bundle.Divisions.Single(row => row.Id == "div-good").LocationLongitude);
    }

    [Fact]
    public async Task Package_maps_flat_and_nested_specialities_and_profiles()
    {
        var handler = new MisHandler { Body = request => request.RequestUri!.AbsolutePath != "/api/AdminOrganization/package" ? "[]" : """
            {
              "organization": {"id":"org-1","caption":"Клініка","recordState":2},
              "employees": [
                {
                  "id":"card-a","employeeId":"emp-a","caption":"А","ehealthId":"eh-a","employeeTypeCode":"SPECIALIST","status":1,"recordState":2,"organizationId":"org-1",
                  "profiles":[
                    {"id":"profile-1","caption":"Лікар","code":"SPECIALIST","ehealthType":"DOCTOR"},
                    {"id":"profile-2","caption":"Асистент","ehealthType":"ASSISTANT"}
                  ],
                  "specialities":[
                    {"id":"link-nested","employeeId":"emp-a","isMainSpeciality":true,"speciality":{"id":"spec-nested","caption":"Лікар-лаборант","code":"LAB_DOC"}},
                    {"id":"link-flat","employeeId":"emp-a","specialityId":"spec-flat","caption":"Бактеріолог","code":"BACT","isMainSpeciality":false}
                  ]
                }
              ]
            }
            """ };

        var package = await Create(handler).OrganizationPackageAsync("org-1", MisRoot);
        var employee = package!.Employees.Single();

        Assert.Equal(new[] { "SPECIALIST", "ASSISTANT" }, employee.Roles.Select(row => row.Code).ToArray());
        Assert.Equal("DOCTOR", employee.Roles[0].EhealthType);

        var nested = employee.EmployeeSpecialities.Single(row => row.Id == "link-nested");
        Assert.Equal("spec-nested", nested.SpecialityId);
        Assert.Equal("LAB_DOC", nested.Speciality!.Code);
        Assert.True(nested.IsMainSpeciality);

        var flat = employee.EmployeeSpecialities.Single(row => row.Id == "link-flat");
        Assert.Equal("spec-flat", flat.SpecialityId);
        Assert.Equal("Бактеріолог", flat.Speciality!.Caption);
        Assert.Equal("BACT", flat.Speciality!.Code);

        Assert.DoesNotContain(employee.EhealthSpecialities, row => row.Id == "link-nested" || row.Id == "link-flat");
    }

    [Fact]
    public async Task Package_maps_the_nested_speciality_shape()
    {
        var handler = new MisHandler { Body = request => request.RequestUri!.AbsolutePath != "/api/AdminOrganization/package" ? "[]" : """
            {
              "organization": {"id":"org-1","caption":"Клініка","recordState":2},
              "employees": [
                {
                  "id":"card-b","employeeId":"emp-b","caption":"Б","ehealthId":"eh-b","employeeTypeCode":"SPECIALIST","status":1,"recordState":2,"organizationId":"org-1",
                  "specialities":[
                    {"id":"link-b","employeeId":"emp-b","specialityId":"spec-b","speciality":{"id":"spec-b","caption":"Хірург","code":"SURG"}}
                  ],
                  "ehealthSpecialities":[
                    {"id":"ehd-b","caption":"Хірург","specialityCode":"SURG","specialityOfficio":true,"levelCode":"SECOND"}
                  ]
                }
              ]
            }
            """ };

        var employee = (await Create(handler).OrganizationPackageAsync("org-1", MisRoot))!.Employees.Single();

        var link = Assert.Single(employee.EmployeeSpecialities);
        Assert.Equal("spec-b", link.SpecialityId);
        Assert.Equal("Хірург", link.Speciality!.Caption);
        Assert.Equal("SURG", link.Speciality!.Code);
        Assert.Empty(employee.EhealthSpecialities.Where(row => row.Id == "link-b"));
        var ehealth = Assert.Single(employee.EhealthSpecialities);
        Assert.Equal("SECOND", ehealth.LevelCode);
    }

    [Fact]
    public async Task Owner_roles_and_specialities_come_from_the_root_blocks()
    {
        var handler = new MisHandler { Body = request => request.RequestUri!.AbsolutePath != "/api/AdminOrganization/package" ? "[]" : """
            {
              "organization": {"id":"org-1","caption":"Клініка","recordState":2},
              "owner": {"id":"owner-1","firstName":"Іван","discriminator":"EhealthOrganizationOwner","recordState":2},
              "ownerPerson": {"id":"p-owner","lastName":"Власник","name":"Іван","caption":"Власник Іван"},
              "ownerEmployee": {"id":"emp-owner","caption":"Власник Іван","personId":"p-owner"},
              "ownerProfiles": [
                {"id":"owner-profile","caption":"Власник","code":"OWNER","ehealthType":"OWNER"},
                {"id":"owner-profile-2","caption":"Лікар","code":"SPECIALIST","ehealthType":"SPECIALIST"}
              ],
              "ownerSpecialities": [
                {"id":"owner-link","specialityId":"owner-spec","caption":"Терапевт","code":"THER","isMainSpeciality":true}
              ],
              "ownerEhealthSpecialities": [
                {"id":"owner-ehd","caption":"Терапевт","specialityCode":"THER","levelCode":"FIRST"}
              ]
            }
            """ };

        var bundle = (await Create(handler).OrganizationPackageAsync("org-1", MisRoot))!.Bundle;

        Assert.Equal(new[] { "OWNER", "SPECIALIST" }, bundle.Roles.Select(row => row.Code).ToArray());
        var speciality = Assert.Single(bundle.OwnerEmployeeSpecialities);
        Assert.Equal("owner-spec", speciality.SpecialityId);
        Assert.Equal("THER", speciality.Speciality!.Code);
        Assert.True(speciality.IsMainSpeciality);
        var ehealth = Assert.Single(bundle.OwnerEhealthSpecialities);
        Assert.Equal("FIRST", ehealth.LevelCode);
    }

    /// <summary>Відповідь МІС у формі зафіксованого контракту GET api/AdminOrganization/package.</summary>
    private static string PackageBody(HttpRequestMessage request)
    {
        if (request.RequestUri!.AbsolutePath != "/api/AdminOrganization/package") return "[]";
        return PackageJson.Replace("SECRET_PLACEHOLDER", Secret, StringComparison.Ordinal);
    }

    private const string PackageJson = """
        {
          "organization": {"id":"org-1","caption":"Клініка","fullName":"Клініка повна","code":"CL-1","parentId":null,"description":"Опис","category":"CLINIC","allowsOperatingWithoutEhealth":false,"recordState":2},
          "ehealthOrganization": {"id":"eh-1","organizationId":"org-1","caption":"Клініка","edrpou":"12345678","typeCode":"MSP","securityRedirectUri":"https://lis.example/cb","publicOfferConsentText":null,"publicOfferConsent":true,"ehealthId":"legal-1","ownerId":"owner-1","accreditationId":null,"employeeRequestId":null,"securityClientId":"client-1","securityClientSecret":"SECRET_PLACEHOLDER","status":2,"isUpdatedDataInEhealth":true,"noTaxId":false,"recordState":2},
          "departments": [
            {"id":"dep-1","caption":"Приймання","fullName":"Приймання повне","code":"D1","organizationId":"org-1","recordState":2,"departmentTypeId":"type-1","departmentType":{"id":"type-1","caption":"Приймання","code":"ADM","enumType":"DepartmentType","valueType":1}},
            {"id":"dep-2","caption":"Гематологія","code":"D2","organizationId":"org-1","recordState":2},
            {"id":"dep-off","caption":"Закритий","organizationId":"org-1","recordState":4}
          ],
          "divisions": [
            {"id":"div-1","name":"Приймання","departmentId":"dep-1","organizationId":"org-1","ehealthId":"div-eh","status":1,"recordState":2}
          ],
          "licensedUnits": [
            {"id":"unit-1","name":"Місце провадження","departmentId":"dep-2","organizationId":"org-1","ehealthId":"unit-eh","status":1,"recordState":2}
          ],
          "employees": [
            {"id":"card-a","employeeId":"emp-a","caption":"А","ehealthId":"eh-a","employeeTypeCode":"SPECIALIST","status":1,"recordState":2,"organizationId":"org-1","person":{"id":"p-a","lastName":"Тест","name":"А"}},
            {"id":"card-b","employeeId":"emp-b","caption":"Зупинений","ehealthId":"eh-b","employeeTypeCode":"DOCTOR","status":2,"recordState":2,"organizationId":"org-1"}
          ],
          "owner": {"id":"owner-1","firstName":"Іван","lastName":"Власник","discriminator":"EhealthOrganizationOwner","recordState":2},
          "ownerPerson": {"id":"p-owner","lastName":"Власник","name":"Іван","caption":"Власник Іван"},
          "ownerEmployee": {"id":"emp-owner","caption":"Власник Іван","personId":"p-owner","departmentId":"dep-1","startDate":"2020-01-01T00:00:00Z"},
          "ownerEhealthEmployee": {"id":"eh-owner","employeeId":"emp-owner","ehealthId":"owner-eh","employeeTypeCode":"OWNER","status":1,"recordState":2},
          "card": {
            "addresses":[{"id":"addr-1"},{"id":"addr-off","recordState":4}],
            "phones":[{"id":"phone-1","number":"1"},{"id":"phone-off","number":"0","recordState":4}],
            "documents":[{"id":"doc-1","number":"АА"},{"id":"doc-off","number":"ББ","recordState":4}],
            "accreditation":null,
            "licenses":[{"id":"lic-1"},{"id":"lic-off","recordState":4}],
            "archives":[{"id":"arc-1"},{"id":"arc-off","recordState":4}]
          }
        }
        """;

    private const string MisRoot = "http://mis.test";

    private static EvomisMisDirectory Create(MisHandler handler)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer unit-token";
        return new EvomisMisDirectory(new SingleClientFactory(handler), new HttpContextAccessor { HttpContext = context });
    }

    private sealed class SingleClientFactory : IHttpClientFactory
    {
        private readonly HttpClient _client;
        public SingleClientFactory(HttpMessageHandler handler) => _client = new HttpClient(handler);
        public HttpClient CreateClient(string name) => _client;
    }

    private sealed class MisHandler : HttpMessageHandler
    {
        public List<string> Paths { get; } = new();
        public List<string> Addresses { get; } = new();
        public string? Authorization { get; private set; }
        public Func<HttpRequestMessage, string>? Body { get; set; }
        /// <summary>Скільки перших відповідей на шлях віддати як 429 з Retry-After.</summary>
        public Dictionary<string, int> TooManyRequests { get; } = new(StringComparer.OrdinalIgnoreCase);
        public TimeSpan RetryAfter { get; set; } = TimeSpan.Zero;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var key = request.RequestUri!.AbsolutePath;
            Paths.Add(request.RequestUri.PathAndQuery);
            Addresses.Add(request.RequestUri.AbsoluteUri);
            Authorization = request.Headers.Authorization?.ToString();
            if (TooManyRequests.TryGetValue(key, out var remaining) && remaining > 0)
            {
                TooManyRequests[key] = remaining - 1;
                var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("[]", Encoding.UTF8, "application/json") };
                if (RetryAfter > TimeSpan.Zero) limited.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(RetryAfter);
                return Task.FromResult(limited);
            }
            var json = Body?.Invoke(request) ?? "[]";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}
