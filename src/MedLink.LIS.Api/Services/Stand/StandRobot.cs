// =============================================================================
// «Робот стенду» — службовий співробітник організації стенду, від імені якого нічна прокрутка реєструє замовлення, приймає проби,
// закриває касову зміну тощо: аудит показує, хто що зробив. Створюється один раз (детермінований ідентифікатор від організації).
// Верифікацію результатів виконує лікар лабораторії організації (як у живій роботі), якщо такий є.
// =============================================================================
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Stand;

public static class StandRobot
{
    public const string LastName = "Робот", FirstName = "стенду";
    public const string Caption = "Робот стенду";
    public const string Position = "Службовий обліковий запис нічної актуалізації стенду";
    /// <summary>Мітка службового актора в журналі аудиту (ICurrentEmployee.Ip). Права не дає: їх визначає лише ICurrentEmployee.IsServiceActor (SetServiceActor).</summary>
    public const string ActorIp = "stand-robot";

    public static string EmployeeId(string tenantId) => DeterministicGuid.For("stand:robot:" + tenantId.ToLowerInvariant());

    /// <summary>Створює робота (якщо його немає) і діє від його імені. Повертає ідентифікатор співробітника.</summary>
    public static async Task<string> ActAsync(LisDbContext db, ICurrentEmployee current)
    {
        var id = EmployeeId(db.CurrentTenantId);
        var robot = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id);
        if (robot == null)
        {
            var division = await db.Divisions.AsNoTracking().Where(d => d.Type == DivisionTypes.Laboratory).OrderBy(d => d.Code).Select(d => d.Id).FirstOrDefaultAsync()
                           ?? await db.Divisions.AsNoTracking().OrderBy(d => d.Code).Select(d => d.Id).FirstAsync();
            var person = new CmnPerson { Id = DeterministicGuid.For("stand:robot-person:" + db.CurrentTenantId.ToLowerInvariant()), LastName = LastName, Name = FirstName, NoIpn = true, Caption = Caption };
            db.Persons.Add(person);
            db.Employees.Add(new OrgEmployee
            {
                Id = id, Person = person, PersonId = person.Id, Caption = Caption, TenantId = db.CurrentTenantId, DepartmentId = division,
                Membership = new IdMembership { Id = id, TenantId = db.CurrentTenantId, UserId = person.Id, RoleIds = await RightsSeedHelper.RoleIdsAsync(db, new[] { LabRoles.Admin }) },
                PositionTypeIds = new List<string> { await db.EnumRecordIdAsync("OrgPositionType", OrgDictionaryService.PositionTypeCodeFor(LabRoles.Admin)) },
                LabSettings = new LabEmployeeSettings { EmployeeId = id, TenantId = db.CurrentTenantId, LabRoles = new List<string> { LabRoles.Admin }, PositionName = Position, IsActive = true }
            });
            await db.SaveChangesAsync();
            await RightsSeedHelper.SetLabSecurityProfilesAsync(db, id, new[] { LabRoles.Admin });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            robot = await db.Employees.AsNoTracking().FirstAsync(e => e.Id == id);
        }
        current.SetServiceActor(robot, ActorIp);
        db.CurrentUserId = id;
        return id;
    }

    /// <summary>Лікар лабораторії організації для верифікації (перший активний з роллю LAB_DOCTOR), інакше — робот.</summary>
    public static async Task<OrgEmployee?> DoctorAsync(LisDbContext db) =>
        await db.Employees.AsNoTracking().Where(e => e.LabSettings != null && e.LabSettings.IsActive && e.LabSettings.LabRoles.Contains(LabRoles.Doctor) && e.Id != EmployeeId(db.CurrentTenantId))
            .OrderBy(e => e.Caption).FirstOrDefaultAsync();
}
