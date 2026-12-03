// Підстановка відділення й лікаря в нове направлення (C1, П4 сухого прогону 03.12): лікар — сам і його відділення; реєстратор, медсестра —
// клінічне відділення свого підрозділу або (якщо працює в лабораторії) відділення з його останнього направлення, і черговий лікар цього відділення.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

/// <summary>Типові значення полів «Відділення» і «Лікар закладу». Source: SELF | EMPLOYEE_DEPARTMENT | LAST_ORDER | NONE.</summary>
public sealed record ReferralDefaultsView(string? DepartmentId, string? DepartmentName, string? DoctorId, string? DoctorName, bool DoctorOnDuty, string Source);

public static class ReferralDefaults
{
    /// <summary>За скільки діб шукати останнє направлення співробітника лабораторії.</summary>
    public const int LastOrderDays = 30;

    public const string Self = "SELF", EmployeeDepartment = "EMPLOYEE_DEPARTMENT", LastOrder = "LAST_ORDER", None = "NONE";

    /// <summary>Підрозділ, що може бути відділенням-направником: клінічне відділення або пункт забору (лабораторія сама себе не направляє).</summary>
    public static bool IsReferringDivision(string? type) => type is DivisionTypes.Clinical or DivisionTypes.CollectionPoint;

    public static async Task<ReferralDefaultsView> ForAsync(LisDbContext db, string? employeeId, DateTime now)
    {
        if (string.IsNullOrEmpty(employeeId)) return Empty;
        var me = await db.Employees.AsNoTracking().Include(e => e.Department).FirstOrDefaultAsync(e => e.Id == employeeId && e.RecordState != RecordStates.Deleted);
        if (me == null) return Empty;
        // лікар оформлює направлення сам: він і його відділення
        if (me.LabSettings?.IsDoctor == true)
            return new ReferralDefaultsView(me.DepartmentId, me.Department?.Name, me.Id, me.Caption, false, Self);

        string? deptId = null; string? deptName = null; var source = None;
        if (me.Department != null && IsReferringDivision(me.Department.Type))
        {
            deptId = me.DepartmentId; deptName = me.Department.Name; source = EmployeeDepartment;
        }
        else
        {
            // реєстратор лабораторії: відділення, з якого він оформлював направлення останнім
            var since = now.AddDays(-LastOrderDays);
            var last = await db.Orders.AsNoTracking()
                .Where(o => o.CreatedBy == me.Id && o.OrderDatetime >= since && o.DepartmentId != null && o.RecordState != RecordStates.Deleted
                            && (o.Department!.Type == DivisionTypes.Clinical || o.Department.Type == DivisionTypes.CollectionPoint))
                .OrderByDescending(o => o.OrderDatetime).Select(o => new { o.DepartmentId, o.Department!.Name }).FirstOrDefaultAsync();
            if (last != null) { deptId = last.DepartmentId; deptName = last.Name; source = LastOrder; }
        }
        if (deptId == null) return Empty;

        // лікар: черговий відділення за графіком; без графіка — єдиний лікар відділення (інакше лікаря обирають зі списку)
        var onDuty = await db.DutyShifts.AsNoTracking()
            .Where(s => s.DepartmentId == deptId && s.RecordState != RecordStates.Deleted && s.StartsAt <= now && s.EndsAt > now
                        && s.Employee!.RecordState != RecordStates.Deleted && s.Employee.LabSettings != null && s.Employee.LabSettings.IsDoctor && s.Employee.LabSettings.IsActive)
            .OrderBy(s => s.StartsAt).Select(s => new { s.EmployeeId, s.Employee!.Caption }).FirstOrDefaultAsync();
        if (onDuty != null) return new ReferralDefaultsView(deptId, deptName, onDuty.EmployeeId, onDuty.Caption, true, source);
        var doctors = await db.Employees.AsNoTracking()
            .Where(e => e.DepartmentId == deptId && e.RecordState != RecordStates.Deleted && e.LabSettings != null && e.LabSettings.IsDoctor && e.LabSettings.IsActive)
            .OrderBy(e => e.Caption).Select(e => new { e.Id, e.Caption }).Take(2).ToListAsync();
        return doctors.Count == 1
            ? new ReferralDefaultsView(deptId, deptName, doctors[0].Id, doctors[0].Caption, false, source)
            : new ReferralDefaultsView(deptId, deptName, null, null, false, source);
    }

    private static readonly ReferralDefaultsView Empty = new(null, null, null, null, false, None);
}
