// =============================================================================
// Лікарі відділень і графік чергувань демо-організації ХОКЛ (маркер hokl.duty): співробітники з відділенням, ознакою лікаря й
// телефоном; черговий лікар на відділення і зміну (день/ніч) на тиждень назад і два тижні вперед. Ідемпотентний: дозаповнює
// відсутніх лікарів і зміни, наявні не змінює.
// =============================================================================
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Core.Common;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public sealed record HoklDoctor(string Key, string LastName, string FirstName, string MiddleName, string Division, string Position, string Phone);

public sealed class HoklDutySeeder
{
    public const string Marker = "hokl.duty";
    public const int DaysBack = 7, DaysForward = 14;

    /// <summary>Лікарі клінічних відділень (вигадані): по два на відділення, де є чергування.</summary>
    public static readonly HoklDoctor[] Doctors =
    {
        new("emd-1", "Андрущенко", "Роман", "Леонідович", "EMD", "Черговий лікар приймального відділення", "+380 50 311-40-01"),
        new("emd-2", "Бабенко", "Вікторія", "Сергіївна", "EMD", "Черговий лікар приймального відділення", "+380 50 311-40-02"),
        new("icus-1", "Вовк", "Денис", "Анатолійович", "ICU-S", "Лікар-анестезіолог ВАІТ хірургічної", "+380 50 311-41-01"),
        new("icus-2", "Гаврилюк", "Інна", "Олексіївна", "ICU-S", "Лікар-анестезіолог ВАІТ хірургічної", "+380 50 311-41-02"),
        new("icun-1", "Данильченко", "Артем", "Вікторович", "ICU-N", "Лікар-анестезіолог ВАІТ неврологічної", "+380 50 311-42-01"),
        new("icun-2", "Єрмоленко", "Софія", "Михайлівна", "ICU-N", "Лікар-анестезіолог ВАІТ неврологічної", "+380 50 311-42-02"),
        new("card-1", "Жук", "Максим", "Ігорович", "CARD", "Лікар-кардіолог відділення з ПІТ", "+380 50 311-43-01"),
        new("card-2", "Заєць", "Лариса", "Петрівна", "CARD", "Лікар-кардіолог відділення з ПІТ", "+380 50 311-43-02"),
        new("stroke-1", "Іваненко", "Павло", "Олегович", "STROKE", "Лікар-невролог інсультного відділення", "+380 50 311-44-01"),
        new("stroke-2", "Кириленко", "Алла", "Юріївна", "STROKE", "Лікар-невролог інсультного відділення", "+380 50 311-44-02"),
        new("nsurg-1", "Левченко", "Богдан", "Романович", "NSURG", "Лікар-нейрохірург", "+380 50 311-45-01"),
        new("nsurg-2", "Максименко", "Катерина", "Віталіївна", "NSURG", "Лікар-нейрохірург", "+380 50 311-45-02"),
        new("trauma-1", "Назаренко", "Руслан", "Миколайович", "TRAUMA", "Лікар-травматолог", "+380 50 311-46-01"),
        new("trauma-2", "Онищенко", "Діана", "Андріївна", "TRAUMA", "Лікар-травматолог", "+380 50 311-46-02"),
        new("surg-1", "Приходько", "Євген", "Валерійович", "SURG", "Лікар-хірург", "+380 50 311-47-01"),
        new("surg-2", "Романюк", "Оксана", "Дмитрівна", "SURG", "Лікар-хірург", "+380 50 311-47-02"),
        new("ther-1", "Сидоренко", "Тарас", "Васильович", "THER", "Лікар-терапевт", "+380 50 311-48-01"),
        new("ther-2", "Тимошенко", "Алла", "Борисівна", "THER", "Лікар-терапевт", "+380 50 311-48-02"),
        new("nicu-1", "Ус", "Ярослав", "Геннадійович", "NICU", "Лікар-неонатолог ВІТ новонароджених", "+380 50 311-49-01"),
        new("nicu-2", "Фесенко", "Марта", "Олегівна", "NICU", "Лікар-неонатолог ВІТ новонароджених", "+380 50 311-49-02"),
        new("gyn-1", "Харченко", "Світлана", "Ігорівна", "GYN", "Лікар-акушер-гінеколог", "+380 50 311-50-01"),
        new("gyn-2", "Шаповал", "Анатолій", "Степанович", "GYN", "Лікар-акушер-гінеколог", "+380 50 311-50-02")
    };

    /// <summary>Лабораторні лікарі: ознака лікаря й телефон (ключі з HoklData.Staff).</summary>
    public static readonly (string Key, string Phone)[] LabDoctors =
    {
        ("head", "+380 50 311-30-01"), ("doctor1", "+380 50 311-30-02"), ("doctor2", "+380 50 311-30-03"), ("bact", "+380 50 311-30-04"), ("pathologist", "+380 50 311-30-05"), ("pathologist2", "+380 50 311-30-06")
    };

    /// <summary>Чергування лабораторних підрозділів: підрозділ → лікарі за ключами штату.</summary>
    private static readonly Dictionary<string, string[]> LabDuty = new()
    {
        [HoklData.LabKdl] = new[] { "doctor1", "head" }, [HoklData.LabUrgent] = new[] { "doctor2", "doctor1" }, [HoklData.LabMicro] = new[] { "bact" }, [HoklData.LabPath] = new[] { "pathologist", "pathologist2" }
    };

    private readonly LisDbContext _db;
    public HoklDutySeeder(LisDbContext db) => _db = db;

    public static string DoctorEmployeeId(string key) => HoklDemoSeeder.EmployeeId(key);

    public async Task<int> SeedAsync()
    {
        var n = await SeedDoctorsAsync();
        n += await RepairClinicalDoctorsAsync();
        n += await SeedShiftsAsync();
        return n;
    }

    /// <summary>Службова (вигадана) адреса лікаря для сповіщень: ініціал і прізвище латиницею на домені example.ua, як у пацієнтів демо-даних.</summary>
    public static string DemoEmail(string lastName, string firstName)
    {
        static string Latin(string s) => new string(TransliterationKmu2010.ToLatin(s).ToLowerInvariant().Where(c => c is >= 'a' and <= 'z').ToArray());
        var first = Latin(firstName);
        return (first.Length > 0 ? first[0] + "." : "") + Latin(lastName) + "@example.ua";
    }

    /// <summary>
    /// Лікарі клінічних відділень (П4, П6 сухого прогону 03.12), зокрема додані вручну через «Співробітники»: посада «Лікар…» або тип посади «Лікарі» —
    /// ознака лікаря (список «Лікар закладу», черговий відділення); чергові лікарі без e-mail отримують службову адресу для сповіщень про критичні значення.
    /// </summary>
    public async Task<int> RepairClinicalDoctorsAsync()
    {
        var doctorPosition = await _db.EnumRecordIdAsync("OrgPositionType", OrgDictionaryService.PositionTypeCodeFor(LabRoles.Doctor));
        var rows = await _db.Employees.Include(e => e.Person).Include(e => e.LabSettings).Include(e => e.Department)
            .Where(e => e.RecordState != RecordStates.Deleted && e.Department != null && e.Department.Type == DivisionTypes.Clinical && e.LabSettings != null)
            .ToListAsync();
        var changed = 0;
        foreach (var e in rows)
        {
            var isDoctorByPosition = e.PositionTypeIds.Contains(doctorPosition) || (e.LabSettings!.PositionName ?? "").StartsWith("Лікар", StringComparison.OrdinalIgnoreCase);
            if (!isDoctorByPosition) continue;
            if (!e.LabSettings!.IsDoctor) { e.LabSettings.IsDoctor = true; changed++; }
            if (!e.PositionTypeIds.Contains(doctorPosition)) { e.PositionTypeIds = e.PositionTypeIds.Append(doctorPosition).ToList(); changed++; }
            if (e.Person != null && string.IsNullOrWhiteSpace(e.Person.Email) && !string.IsNullOrWhiteSpace(e.Person.LastName))
            {
                e.Person.Email = DemoEmail(e.Person.LastName!, e.Person.Name ?? "");
                changed++;
            }
        }
        if (changed > 0) await _db.SaveChangesAsync();
        return changed;
    }

    private async Task<int> SeedDoctorsAsync()
    {
        var added = 0;
        var divisions = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Code, d => d.Id);
        var doctorPosition = await _db.EnumRecordIdAsync("OrgPositionType", OrgDictionaryService.PositionTypeCodeFor(LabRoles.Doctor));
        foreach (var d in Doctors)
        {
            var id = DoctorEmployeeId(d.Key);
            if (await _db.Employees.AnyAsync(e => e.Id == id) || !divisions.TryGetValue(d.Division, out var divisionId)) continue;
            var person = new CmnPerson { Id = DeterministicGuid.For("hokl:person:" + d.Key), LastName = d.LastName, Name = d.FirstName, MiddleName = d.MiddleName, NoIpn = true, Phone = d.Phone, Email = DemoEmail(d.LastName, d.FirstName) };
            person.Caption = CmnPerson.BuildCaption(person.LastName, person.Name, person.MiddleName);
            _db.Persons.Add(person);
            _db.Employees.Add(new OrgEmployee
            {
                Id = id, Person = person, PersonId = person.Id, Caption = person.Caption, TenantId = _db.CurrentTenantId, DepartmentId = divisionId,
                Membership = new IdMembership { Id = id, TenantId = _db.CurrentTenantId, UserId = person.Id, RoleIds = new List<Guid>() },
                PositionTypeIds = new List<string> { doctorPosition }, WorkingStartDate = new DateTime(2019, 9, 1, 0, 0, 0, DateTimeKind.Utc),
                LabSettings = new LabEmployeeSettings { EmployeeId = id, TenantId = _db.CurrentTenantId, LabRoles = new List<string>(), PositionName = d.Position, IsActive = true, IsDoctor = true }
            });
            added++;
        }
        // лабораторні лікарі: ознака лікаря й телефон
        foreach (var (key, phone) in LabDoctors)
        {
            var e = await _db.Employees.Include(x => x.Person).Include(x => x.LabSettings).FirstOrDefaultAsync(x => x.Id == DoctorEmployeeId(key));
            if (e == null) continue;
            if (e.LabSettings != null && !e.LabSettings.IsDoctor) { e.LabSettings.IsDoctor = true; added++; }
            if (e.Person != null && string.IsNullOrWhiteSpace(e.Person.Phone)) { e.Person.Phone = phone; added++; }
        }
        if (added > 0) await _db.SaveChangesAsync();
        return added;
    }

    private async Task<int> SeedShiftsAsync()
    {
        var tenant = await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync();
        var zone = LabClock.Zone(tenant);
        var divisions = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Code, d => d.Id);
        var today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone).Date;
        var from = ToUtc(today.AddDays(-DaysBack), zone); var to = ToUtc(today.AddDays(DaysForward + 1), zone);
        var existing = (await _db.DutyShifts.AsNoTracking().Where(s => s.StartsAt >= from && s.StartsAt < to).Select(s => s.DepartmentId + "|" + s.StartsAt.Ticks).ToListAsync()).ToHashSet();

        var plan = new List<(string Division, string[] Keys)>();
        foreach (var g in Doctors.GroupBy(d => d.Division)) plan.Add((g.Key, g.Select(d => d.Key).ToArray()));
        foreach (var (division, keys) in LabDuty) plan.Add((division, keys));

        var added = 0;
        foreach (var (division, keys) in plan)
        {
            if (!divisions.TryGetValue(division, out var divisionId)) continue;
            var present = new List<string>();
            foreach (var k in keys) if (await _db.Employees.AnyAsync(e => e.Id == DoctorEmployeeId(k))) present.Add(k);
            if (present.Count == 0) continue;
            for (var d = -DaysBack; d <= DaysForward; d++)
            {
                var day = today.AddDays(d);
                foreach (var (kind, startHour, hours) in new[] { (DutyShifts.Day, 8, 12), (DutyShifts.Night, 20, 12) })
                {
                    if (present.Count == 1 && kind == DutyShifts.Night && division == HoklData.LabPath) continue; // патанатомія — лише денна зміна
                    var start = ToUtc(day.AddHours(startHour), zone);
                    if (!existing.Add(divisionId + "|" + start.Ticks)) continue;
                    var idx = ((d + 7) * 2 + (kind == DutyShifts.Night ? 1 : 0)) / 2 % present.Count;
                    if (kind == DutyShifts.Night && present.Count > 1) idx = (idx + 1) % present.Count;
                    _db.DutyShifts.Add(new LabDutyShift
                    {
                        Id = DeterministicGuid.For($"hokl:duty:{division}:{start.Ticks}"), DepartmentId = divisionId, EmployeeId = DoctorEmployeeId(present[idx]),
                        StartsAt = start, EndsAt = start.AddHours(hours), Shift = kind
                    });
                    added++;
                }
            }
        }
        if (added > 0) await _db.SaveChangesAsync();
        return added;
    }

    private static DateTime ToUtc(DateTime local, TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone);
}
