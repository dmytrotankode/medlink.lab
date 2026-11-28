using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class RightsMapRoleValuesTests
{
    private const string Lab = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public RightsMapRoleValuesTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    [Fact]
    public void Personal_data_level_of_every_role_and_the_widest_of_several_roles()
    {
        var expected = new Dictionary<string, PersonalDataLevel>
        {
            [LabRoles.Admin] = PersonalDataLevel.Full,
            [LabRoles.Doctor] = PersonalDataLevel.Full,
            [LabRoles.Pathologist] = PersonalDataLevel.Full,
            [LabRoles.Technician] = PersonalDataLevel.MaskedTaxId,
            [LabRoles.Histotechnician] = PersonalDataLevel.MaskedTaxId,
            [LabRoles.Phlebotomist] = PersonalDataLevel.MaskedTaxId,
            [LabRoles.SeniorNurse] = PersonalDataLevel.MaskedTaxId,
            [LabRoles.Courier] = PersonalDataLevel.Minimal,
            [LabRoles.LogisticsMan] = PersonalDataLevel.Minimal,
            [LabRoles.Registrar] = PersonalDataLevel.Full,
            [LabRoles.PathologyRegistrar] = PersonalDataLevel.Full,
            [LabRoles.Financier] = PersonalDataLevel.Full,
            [LabRoles.LabHead] = PersonalDataLevel.Full,
            [LabRoles.QualityManager] = PersonalDataLevel.MaskedTaxId,
            [LabRoles.Bacteriologist] = PersonalDataLevel.Full,
            [LabRoles.Auditor] = PersonalDataLevel.MaskedTaxId
        };
        Assert.Equal(LabRoles.All.OrderBy(x => x), expected.Keys.OrderBy(x => x));
        foreach (var (role, level) in expected)
        {
            Assert.Equal(level, PersonalDataAccess.LevelOf(role));
            Assert.Equal(level, PersonalDataAccess.LevelOf(new[] { role }));
        }

        Assert.Equal(PersonalDataLevel.MaskedTaxId, PersonalDataAccess.LevelOf(new[] { LabRoles.Courier, LabRoles.Technician }));
        Assert.Equal(PersonalDataLevel.Full, PersonalDataAccess.LevelOf(new[] { LabRoles.LogisticsMan, LabRoles.Financier }));
        Assert.Equal(PersonalDataLevel.Full, PersonalDataAccess.LevelOf(new[] { LabRoles.SeniorNurse, LabRoles.PathologyRegistrar, LabRoles.Courier }));
        Assert.Equal(PersonalDataLevel.MaskedTaxId, PersonalDataAccess.LevelOf(new[] { LabRoles.Histotechnician, LabRoles.Courier, LabRoles.LogisticsMan }));
        Assert.Equal(PersonalDataLevel.Minimal, PersonalDataAccess.LevelOf(new[] { LabRoles.Courier, LabRoles.LogisticsMan }));
        Assert.Equal(PersonalDataLevel.Minimal, PersonalDataAccess.LevelOf(Array.Empty<string>()));
        Assert.Equal(PersonalDataLevel.Minimal, PersonalDataAccess.LevelOf((IEnumerable<string>?)null));
    }

    [Fact]
    public void Staff_category_of_every_role()
    {
        var expected = new Dictionary<string, string>
        {
            [LabRoles.Admin] = "0002",
            [LabRoles.Doctor] = "0002",
            [LabRoles.Pathologist] = "0002",
            [LabRoles.Technician] = "0003",
            [LabRoles.Histotechnician] = "0003",
            [LabRoles.Phlebotomist] = "0005",
            [LabRoles.SeniorNurse] = "0005",
            [LabRoles.Courier] = "0001",
            [LabRoles.LogisticsMan] = "0001",
            [LabRoles.Registrar] = "0001",
            [LabRoles.PathologyRegistrar] = "0001",
            [LabRoles.Financier] = "0001",
            [LabRoles.LabHead] = "0002",
            [LabRoles.QualityManager] = "0001",
            [LabRoles.Bacteriologist] = "0002",
            [LabRoles.Auditor] = "0001"
        };
        Assert.Equal(LabRoles.All.OrderBy(x => x), expected.Keys.OrderBy(x => x));
        foreach (var (role, code) in expected)
            Assert.Equal(code, OrgDictionaryService.PositionTypeCodeFor(role));
        Assert.Throws<InvalidOperationException>(() => OrgDictionaryService.PositionTypeCodeFor("LOGISTICS_COURIER"));
    }

    [Fact]
    public async Task The_financier_sees_the_full_tax_number_and_the_ordered_tests_but_no_result_values()
    {
        const string taxId = "3012345678";
        var orderId = await _f.Db(async db =>
        {
            var id = await db.OrderTests.Where(t => t.Result != null).Select(t => t.OrderId).FirstAsync();
            var patientId = await db.Orders.Where(o => o.Id == id).Select(o => o.PatientId).FirstAsync();
            var patient = await db.Patients.FirstAsync(p => p.Id == patientId);
            if (string.IsNullOrEmpty(patient.Ipn))
            {
                patient.Ipn = taxId;
                await db.SaveChangesAsync();
            }
            return id;
        });

        var byAdmin = await Json(await _f.As(DemoDataSeeder.Admin).GetAsync($"{Lab}/orders/{orderId}"));
        var fullTaxId = byAdmin["patient"]!["taxId"]!.GetValue<string>();
        Assert.Matches("^[0-9]{10}$", fullTaxId);
        Assert.Contains(byAdmin["tests"]!.AsArray(), t => t!["result"] != null);

        var financier = await _f.AsNewEmployeeAsync(LabRoles.Financier);
        var byFinancier = await Json(await financier.GetAsync($"{Lab}/orders/{orderId}"));
        Assert.Equal(fullTaxId, byFinancier["patient"]!["taxId"]!.GetValue<string>());
        Assert.Equal(byAdmin["patient"]!["lastName"]!.GetValue<string>(), byFinancier["patient"]!["lastName"]!.GetValue<string>());
        var tests = byFinancier["tests"]!.AsArray();
        Assert.Equal(byAdmin["tests"]!.AsArray().Select(t => t!["testName"]!.GetValue<string>()), tests.Select(t => t!["testName"]!.GetValue<string>()));
        Assert.All(tests, t => Assert.Null(t!["result"]));

        var technician = await _f.AsNewEmployeeAsync(LabRoles.Technician);
        var byTechnician = await Json(await technician.GetAsync($"{Lab}/orders/{orderId}"));
        Assert.NotEqual(fullTaxId, byTechnician["patient"]!["taxId"]!.GetValue<string>());
        Assert.EndsWith(fullTaxId[^2..], byTechnician["patient"]!["taxId"]!.GetValue<string>());
    }
}
