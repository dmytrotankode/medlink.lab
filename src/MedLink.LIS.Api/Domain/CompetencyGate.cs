using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Domain;

public static class CompetencyModes
{
    public const string Off = "OFF", Expired = "EXPIRED", Strict = "STRICT";
    public static readonly string[] All = { Off, Expired, Strict };
    public static string Label(string? m) => m switch
    {
        Expired => "Блокувати при простроченому або скасованому допуску",
        Strict => "Верифікація лише з чинним допуском",
        _ => "Не перевіряти"
    };
}

/// <summary>Точка перевірки допуску (FR-GAP-040): VERIFY — верифікація (типово), ENTRY — ручне введення результату, BOTH — обидві.</summary>
public static class CompetencyCheckPoints
{
    public const string Verify = "VERIFY", Entry = "ENTRY", Both = "BOTH";
    public static readonly string[] All = { Verify, Entry, Both };
    public static bool AtVerify(string? p) => (p ?? Verify).ToUpperInvariant() is Verify or Both;
    public static bool AtEntry(string? p) => (p ?? Verify).ToUpperInvariant() is Entry or Both;
    public static string Label(string? p) => (p ?? Verify).ToUpperInvariant() switch { Entry => "При введенні результату", Both => "При введенні й верифікації", _ => "При верифікації" };
}

public sealed record CompetencyVerdict(bool Allowed, string? Code, string? Message, List<object> Checked);

public static class CompetencyGate
{
    public static async Task EnsureCanVerifyAsync(LisDbContext db, string? employeeId, LabOrderTest test, string? analyzerId, DateTime now)
    {
        var point = await db.Settings.AsNoTracking().Select(s => s.CompetencyCheckPoint).FirstOrDefaultAsync();
        if (!CompetencyCheckPoints.AtVerify(point)) return;
        var v = await CheckAsync(db, employeeId, test.TestId, test.TestCode, analyzerId, now);
        if (!v.Allowed) throw new ConflictException(v.Message!) { Code = v.Code };
    }

    /// <summary>Ручне введення результату співробітником (FR-GAP-040, точка ENTRY/BOTH): без чинного допуску — 409, як і для верифікації.</summary>
    public static async Task EnsureCanEnterAsync(LisDbContext db, string? employeeId, LabOrderTest test, string? analyzerId, DateTime now)
    {
        var point = await db.Settings.AsNoTracking().Select(s => s.CompetencyCheckPoint).FirstOrDefaultAsync();
        if (!CompetencyCheckPoints.AtEntry(point)) return;
        var v = await CheckAsync(db, employeeId, test.TestId, test.TestCode, analyzerId, now, entry: true);
        if (!v.Allowed) throw new ConflictException(v.Message!) { Code = v.Code };
    }

    public static async Task<CompetencyVerdict> CheckAsync(LisDbContext db, string? employeeId, string? testId, string testCode, string? analyzerId, DateTime now, bool entry = false)
    {
        var mode = (await db.Settings.AsNoTracking().Select(s => s.CompetencyCheckMode).FirstOrDefaultAsync() ?? CompetencyModes.Off).ToUpperInvariant();
        if (mode == CompetencyModes.Off || string.IsNullOrWhiteSpace(employeeId)) return new CompetencyVerdict(true, null, null, new());
        var action = entry ? "Введення результату неможливе" : "Верифікація неможлива";

        var sectionCode = string.IsNullOrEmpty(testId) ? null
            : await db.Tests.AsNoTracking().Where(t => t.Id == testId && t.LabSectionId != null).Select(t => t.LabSection!.Code).FirstOrDefaultAsync();
        var analyzer = string.IsNullOrEmpty(analyzerId) ? null : await db.Analyzers.AsNoTracking().Where(a => a.Id == analyzerId).Select(a => new { a.Code, a.Name }).FirstOrDefaultAsync();
        var targets = new List<(string Kind, string Code, string Label)> { ("TEST", testCode, $"показника {testCode}") };
        if (!string.IsNullOrEmpty(sectionCode)) targets.Add(("SECTION", sectionCode, $"розділу {sectionCode}"));
        if (analyzer != null) targets.Add(("ANALYZER", analyzer.Code, $"приладу {analyzer.Name}"));

        var codes = targets.Select(t => t.Code).ToList();
        var rows = await db.Competencies.AsNoTracking()
            .Where(c => c.EmployeeId == employeeId && c.RecordState != RecordStates.Deleted && codes.Contains(c.TargetCode)).ToListAsync();
        bool Valid(LabStaffCompetency c) => c.IsActive && (c.ValidUntil == null || c.ValidUntil >= now);
        var found = targets.Select(t => (t.Kind, t.Code, t.Label, Row: rows.FirstOrDefault(r => r.Kind == t.Kind && r.TargetCode == t.Code))).ToList();
        var check = found.Select(f => (object)new { kind = f.Kind, code = f.Code, exists = f.Row != null, valid = f.Row != null && Valid(f.Row), validUntil = f.Row?.ValidUntil, revoked = f.Row != null && !f.Row.IsActive }).ToList();

        var bad = found.Where(f => f.Row != null && !Valid(f.Row)).ToList();
        if (bad.Count > 0)
        {
            var timeZone = await db.Tenants.AsNoTracking().Where(t => t.Id == db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync();
            var why = string.Join("; ", bad.Select(b => !b.Row!.IsActive ? $"допуск до {b.Label} скасовано" : $"допуск до {b.Label} закінчився {b.Row.ValidUntil!.Value.ToLab(timeZone):dd.MM.yyyy}"));
            return new CompetencyVerdict(false, "COMPETENCY_EXPIRED",
                $"{action}: {why}. Поновити допуск може завідувач або адміністратор лабораторії: «Якість і персонал» → «Допуски персоналу».", check);
        }
        if (mode == CompetencyModes.Strict)
        {
            var hasTestOrSection = found.Any(f => (f.Kind == "TEST" || f.Kind == "SECTION") && f.Row != null);
            var needAnalyzer = found.FirstOrDefault(f => f.Kind == "ANALYZER");
            var missing = new List<string>();
            if (!hasTestOrSection) missing.Add(sectionCode != null ? $"показника {testCode} або розділу {sectionCode}" : $"показника {testCode}");
            if (needAnalyzer.Kind != null && needAnalyzer.Row == null) missing.Add(needAnalyzer.Label);
            if (missing.Count > 0)
                return new CompetencyVerdict(false, "COMPETENCY_REQUIRED",
                    $"{action}: немає допуску до {string.Join(" і ", missing)}. Надати допуск може завідувач або адміністратор лабораторії: «Якість і персонал» → «Допуски персоналу».", check);
        }
        return new CompetencyVerdict(true, null, null, check);
    }
}
