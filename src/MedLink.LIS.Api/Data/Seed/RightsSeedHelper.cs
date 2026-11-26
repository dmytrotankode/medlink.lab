using Core.Security;
using Core.Security.Models;
using MedLink.LIS.Api.Data.Helpers;
using Microsoft.EntityFrameworkCore;
using CoreRecordState = Core.Base.Data.RecordState;

namespace MedLink.LIS.Api.Data.Seed;

public sealed class SecuritySeed
{
    public List<LabRoleSeed> LabRoles { get; set; } = new();
    public Dictionary<string, string[]> OperationRoles { get; set; } = new();
    public List<UserProfileSeed> UserProfiles { get; set; } = new();
    public List<IdentityUserSeed> IdentityUsers { get; set; } = new();

    public LabRoleSeed? ForRole(string? code) => LabRoles.FirstOrDefault(r => r.Code == code);

    public LabRoleSeed? ForCaption(string? caption) => LabRoles.FirstOrDefault(r => r.Caption == caption);

    public List<string> LabProfileCaptions() => LabRoles.Select(r => r.Caption).Concat(LabRoles.SelectMany(r => r.FormerCaptions)).Distinct().ToList();

    public string? RenamedCaption(string? caption) =>
        LabRoles.Where(r => r.FormerCaptions.Contains(caption ?? "")).Select(r => r.Caption).ToList() is { Count: 1 } single ? single[0] : null;

    public bool Allows(string role, string operationName) => OperationRoles.TryGetValue(operationName, out var roles) && roles.Contains(role);

    public IEnumerable<string> OperationsOf(string role) => OperationRoles.Where(o => o.Value.Contains(role)).Select(o => o.Key);
}

public sealed class LabRoleSeed
{
    public string Code { get; set; } = "";
    public string Caption { get; set; } = "";
    public List<string> FormerCaptions { get; set; } = new();
}

public sealed class UserProfileSeed
{
    public string EmployeeId { get; set; } = "";
}

public sealed class IdentityUserSeed
{
    public string UserId { get; set; } = "";
    public string? Email { get; set; }
    public string EmployeeId { get; set; } = "";
}

public static class RightsSeedHelper
{
    private static readonly Lazy<SecuritySeed> _security = new(() => SeedService.ReadResource<SecuritySeed>("security.json"));

    public static SecuritySeed Security => _security.Value;

    public static void RenameFormerCaptions(LisDbContext context)
    {
        foreach (var labRole in Security.LabRoles.Where(r => r.FormerCaptions.Count > 0))
        {
            foreach (var former in labRole.FormerCaptions.Where(f => Security.RenamedCaption(f) == labRole.Caption))
            {
                if (!context.SecurityProfiles!.Any(x => x.Caption == labRole.Caption))
                    foreach (var profile in context.SecurityProfiles!.Where(x => x.Caption == former).ToList()) profile.Caption = labRole.Caption;
                if (!context.Roles!.Any(x => x.Caption == labRole.Caption))
                    foreach (var role in context.Roles!.Where(x => x.Caption == former).ToList()) role.Caption = labRole.Caption;
            }
        }
    }

    public static Profile CreateProfileIfAbsent(LisDbContext context, string caption, bool isActive = true)
    {
        var profile = context.SecurityProfiles!.SingleOrDefault(x => x.Caption == caption);
        if (profile == null)
        {
            profile = new Profile { Id = Guid.NewGuid(), IsActive = isActive, Caption = caption };
            context.SecurityProfiles!.Add(profile);
        }

        return profile;
    }

    public static Role CreateRoleIfAbsent(LisDbContext context, string caption, bool isActive = true)
    {
        var role = context.Roles!.SingleOrDefault(x => x.Caption == caption);
        if (role == null)
        {
            role = new Role { Id = Guid.NewGuid(), IsActive = isActive, Caption = caption };
            context.Roles!.Add(role);
        }

        return role;
    }

    public static ProfileRole CreateProfileRoleIfAbsent(LisDbContext context, Profile profile, Role role)
    {
        var profileRole = context.ProfileRoles!.SingleOrDefault(x => x.ProfileId == profile.Id && x.RoleId == role.Id);
        if (profileRole == null)
        {
            profileRole = new ProfileRole { Id = Guid.NewGuid(), ProfileId = profile.Id, RoleId = role.Id };
            context.ProfileRoles!.Add(profileRole);
        }

        return profileRole;
    }

    public static void CreateUpdateRoleOperationRightsIfDiffer(LisDbContext context, Guid roleId, IEnumerable<OperationRight> rights)
    {
        var existingRoleRights = context.RoleOperationRights!.Where(x => x.RoleId == roleId).Include(rr => rr.OperationRight).ToList();
        foreach (var right in rights)
        {
            var existingRR = existingRoleRights.FirstOrDefault(x => x.OperationRight != null && x.OperationRight.OperationName == right.OperationName);
            if (existingRR == null)
            {
                context.RoleOperationRights!.Add(new RoleOperationRight { Id = Guid.NewGuid(), RoleId = roleId, OperationRightId = right.Id });
            }
            else if (existingRR.OperationRight!.IsActive != right.IsActive || existingRR.OperationRight.AccessLevel != right.AccessLevel)
            {
                existingRR.OperationRightId = right.Id;
            }
        }
    }

    public static void RemoveRoleOperationRightsNotIn(LisDbContext context, Guid roleId, IEnumerable<string> operationNames)
    {
        var keep = operationNames.ToHashSet();
        var stale = context.RoleOperationRights!.Where(x => x.RoleId == roleId).Include(rr => rr.OperationRight).AsEnumerable()
            .Where(x => x.OperationRight == null || !keep.Contains(x.OperationRight.OperationName)).ToList();
        context.RoleOperationRights!.RemoveRange(stale);
    }

    public static List<OperationRight> CreateOperationRights()
    {
        var accessLevels = new[] { AccessLevel.No, AccessLevel.Read, AccessLevel.Write };
        var rights = new List<OperationRight>();
        foreach (var access in accessLevels)
        {
            foreach (var op in ApplicationOperations.GetDeclaredOperations())
            {
                rights.Add(CreateOperationRight(op, access));
            }
        }

        return rights;
    }

    public static OperationRight CreateOperationRight(ApplicationOperations.ApplicationOperationData operation, AccessLevel accessLevel)
    {
        var caption = operation.OperationCaption + accessLevel switch
        {
            AccessLevel.Read => ": Режим перегляду",
            AccessLevel.Write => ": Повний доступ",
            _ => ": Ні"
        };

        return new OperationRight { Id = Guid.NewGuid(), OperationName = operation.OperationName, Caption = caption, AccessLevel = accessLevel, IsActive = true };
    }

    public static async Task<List<Guid>> RoleIdsAsync(LisDbContext context, IEnumerable<string> labRoles)
    {
        var ids = new List<Guid>();
        foreach (var target in labRoles.Select(r => Security.ForRole(r)).Where(r => r != null).Select(r => r!))
        {
            var roleIds = await context.SecurityProfiles!.AsNoTracking().Where(p => p.Caption == target.Caption && p.RecordState == CoreRecordState.Active)
                .Join(context.ProfileRoles!.AsNoTracking().Where(pr => pr.RecordState == CoreRecordState.Active), p => p.Id, pr => pr.ProfileId, (p, pr) => pr.RoleId).Distinct().ToListAsync();
            if (roleIds.Count != 1) throw new InvalidOperationException($"Роль {target.Code}: у профілі «{target.Caption}» ролей {roleIds.Count}, очікувалась одна");
            ids.Add(roleIds[0]);
        }
        return ids;
    }

    public static async Task<bool> SetLabSecurityProfilesAsync(LisDbContext context, string employeeId, IEnumerable<string>? labRoles)
    {
        if (!Guid.TryParse(employeeId, out var userId))
        {
            return false;
        }

        var targets = (labRoles ?? Enumerable.Empty<string>()).Select(r => Security.ForRole(r)).Where(r => r != null).Select(r => r!).Distinct().ToList();
        var captions = Security.LabProfileCaptions();
        var labProfiles = await context.SecurityProfiles!.AsNoTracking().Where(p => captions.Contains(p.Caption)).Select(p => new { p.Id, p.Caption }).ToListAsync();
        var targetProfileIds = targets.Select(t => labProfiles.Where(p => p.Caption == t.Caption).Select(p => (Guid?)p.Id).SingleOrDefault()
            ?? throw new InvalidOperationException($"Роль {t.Code}: профіль «{t.Caption}» не знайдено")).ToList();
        var labProfileIds = labProfiles.Select(p => p.Id).ToList();
        var links = await context.UserProfiles!.Where(u => u.UserId == userId && labProfileIds.Contains(u.ProfileId)).ToListAsync();
        var changed = false;
        var free = links.Where(l => !targetProfileIds.Contains(l.ProfileId)).ToList();
        foreach (var targetProfileId in targetProfileIds)
        {
            var link = links.FirstOrDefault(l => l.ProfileId == targetProfileId);
            if (link == null && free.Count > 0)
            {
                link = free[0];
                free.RemoveAt(0);
                link.ProfileId = targetProfileId;
                changed = true;
            }
            if (link == null)
            {
                context.UserProfiles!.Add(new UserProfile { Id = Guid.NewGuid(), UserId = userId, ProfileId = targetProfileId });
                changed = true;
            }
            else if (link.RecordState != CoreRecordState.Active)
            {
                link.RecordState = CoreRecordState.Active;
                changed = true;
            }
        }

        foreach (var extra in free)
        {
            context.UserProfiles!.Remove(extra);
            changed = true;
        }

        return changed;
    }
}
