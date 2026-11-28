using System.Text.Json.Serialization.Metadata;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Models;

namespace MedLink.LIS.Api.Infrastructure;

public enum PersonalDataLevel
{
    Full,
    MaskedTaxId,
    Minimal
}

public static class PersonalDataAccess
{
    private static readonly AsyncLocal<PersonalDataLevel?> Current = new();

    public static PersonalDataLevel LevelOf(string? role) => role switch
    {
        null => PersonalDataLevel.Minimal,
        LabRoles.Admin or LabRoles.Registrar or LabRoles.Doctor or LabRoles.Pathologist or LabRoles.PathologyRegistrar or LabRoles.Financier or LabRoles.LabHead or LabRoles.Bacteriologist => PersonalDataLevel.Full,
        LabRoles.Phlebotomist or LabRoles.Technician or LabRoles.Histotechnician or LabRoles.SeniorNurse or LabRoles.QualityManager or LabRoles.Auditor => PersonalDataLevel.MaskedTaxId,
        _ => PersonalDataLevel.Minimal
    };

    public static PersonalDataLevel LevelOf(IEnumerable<string>? roles)
    {
        var levels = (roles ?? Enumerable.Empty<string>()).Select(r => LevelOf(r)).ToList();
        return levels.Count == 0 ? PersonalDataLevel.Minimal : levels.Min();
    }

    public static void Use(bool employeeResolved, IEnumerable<string>? roles) => Current.Value = employeeResolved ? LevelOf(roles) : PersonalDataLevel.Full;

    public static PersonalDataLevel Level => Current.Value ?? PersonalDataLevel.Full;

    public static string? MaskTaxId(string? ipn, PersonalDataLevel level)
    {
        if (string.IsNullOrEmpty(ipn)) return ipn;
        if (level == PersonalDataLevel.Full) return ipn;
        if (level == PersonalDataLevel.Minimal) return null;
        var tail = ipn.Length > 2 ? ipn[^2..] : "";
        return new string('*', Math.Max(ipn.Length - tail.Length, 0)) + tail;
    }

    public static string Initials(params string?[] parts) =>
        string.Join(" ", parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => char.ToUpperInvariant(p!.Trim()[0]) + "."));

    public static void ModifyJson(JsonTypeInfo info)
    {
        foreach (var p in info.Properties)
        {
            if (p.PropertyType == typeof(string) && p.Get != null && info.Type != typeof(PatientDto) && p.Name.Equals("patientName", StringComparison.OrdinalIgnoreCase))
            {
                var orig = p.Get;
                p.Get = o => Level == PersonalDataLevel.Minimal && orig(o) is string s && !string.IsNullOrWhiteSpace(s) ? Initials(s.Split(' ', StringSplitOptions.RemoveEmptyEntries)) : orig(o);
            }
        }
        if (info.Type != typeof(PatientDto)) return;
        foreach (var p in info.Properties)
        {
            var original = p.Get;
            if (original == null) continue;
            switch (p.Name.ToLowerInvariant())
            {
                case "taxid":
                    p.Get = o => MaskTaxId((string?)original(o), Level);
                    break;
                case "phone" or "email" or "address" or "birthdate" or "lastnamelatin" or "firstnamelatin":
                    p.Get = o => Level == PersonalDataLevel.Minimal ? null : original(o);
                    break;
                case "lastname":
                    p.Get = o => Level == PersonalDataLevel.Minimal ? Initials((string?)original(o)) : original(o);
                    break;
                case "firstname":
                    p.Get = o => Level == PersonalDataLevel.Minimal ? Initials((string?)original(o)) : original(o);
                    break;
                case "secondname":
                    p.Get = o => Level == PersonalDataLevel.Minimal && original(o) is string s ? Initials(s) : original(o);
                    break;
                case "fullname":
                    p.Get = o => Level == PersonalDataLevel.Minimal && o is PatientDto d ? Initials(d.LastName, d.FirstName, d.SecondName) : original(o);
                    break;
            }
        }
    }
}
