// Одноразове виправлення засіяних раніше даних, які потрапляють на екрани: службові назви стенда й емуляторів у коннекторі,
// позначки «(mock)», «Демо Кур'єр», англійське «Lockout» у причинах блокувань. Записи не видаляються — змінюється лише текст.
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

public static class StandDisplayRepair
{
    public const string MarkerKey = "stand-display:neutral-names:v1";
    public const string ConnectorName = "Шлюз приладів КДЛ";
    public const string ConnectorHost = "kdl-gw-01";
    public const string CourierName = "Кравчук Олександр";
    public const string CourierPhone = "+380672143508";
    private const string DemoCourier = "Демо Кур'єр";

    private static readonly string[] ServiceWords = { "емулятор", "стенд", "stand", "mock", "demo", "демо", "lab-v2", "avo-db" };

    public static bool IsServiceText(string? s) => !string.IsNullOrEmpty(s) && ServiceWords.Any(w => s.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>Прибирає «(mock)», «QC-MOCK-» і «Lockout ВКЯ» з довільного тексту.</summary>
    public static string Clean(string s) => s
        .Replace(" (mock)", "", StringComparison.OrdinalIgnoreCase)
        .Replace("(mock)", "", StringComparison.OrdinalIgnoreCase)
        .Replace("QC-MOCK-", "QC-", StringComparison.OrdinalIgnoreCase)
        .Replace("Lockout ВКЯ", "Блокування ВКЯ", StringComparison.OrdinalIgnoreCase);

    public static async Task<int> RunOnceAsync(LisDbContext db)
    {
        var marker = SeedService.MarkerCode(MarkerKey);
        if (await db.SeedMarkers.AnyAsync(m => m.Code == marker)) return 0;
        var n = await ApplyAsync(db);
        db.SeedMarkers.Add(new LabSeedMarker { Code = marker, Note = "Нейтральні назви коннектора, кур'єра, матеріалів ВКЯ", AppliedOn = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return n;
    }

    public static async Task<int> ApplyAsync(LisDbContext db)
    {
        var n = 0;
        void Set(string? before, string after, Action<string> assign) { if (before != after) { assign(after); n++; } }

        foreach (var c in await db.Connectors.ToListAsync())
        {
            if (IsServiceText(c.Name)) Set(c.Name, ConnectorName, v => c.Name = v);
            if (IsServiceText(c.HostName)) Set(c.HostName, ConnectorHost, v => c.HostName = v);
        }
        foreach (var m in await db.Logistics.Where(x => x.CourierName == DemoCourier).ToListAsync()) { Set(m.CourierName, CourierName, v => m.CourierName = v); m.CourierPhone = CourierPhone; }
        foreach (var r in await db.CourierRoutes.Where(x => x.CourierName == DemoCourier).ToListAsync()) Set(r.CourierName, CourierName, v => r.CourierName = v);
        foreach (var s in await db.SendOuts.Where(x => x.CourierName == DemoCourier).ToListAsync()) Set(s.CourierName, CourierName, v => s.CourierName = v);
        foreach (var q in await db.QcMaterials.ToListAsync())
        {
            Set(q.Name, Clean(q.Name).Trim(), v => q.Name = v);
            Set(q.LotNumber, Clean(q.LotNumber), v => q.LotNumber = v);
        }
        foreach (var l in await db.Lockouts.ToListAsync())
        {
            Set(l.Reason, Clean(l.Reason), v => l.Reason = v);
            if (l.Cause != null) Set(l.Cause, Clean(l.Cause), v => l.Cause = v);
        }
        foreach (var nc in await db.Nonconformities.ToListAsync()) Set(nc.Description, Clean(nc.Description), v => nc.Description = v);

        // службові облікові записи стенда «Test_owner…» — вигадані ПІБ (особа лишається тією самою, змінюється лише підпис)
        var technical = await db.Employees.Where(e => e.Caption != null && e.Caption.StartsWith("Test_owner")).OrderBy(e => e.Id).ToListAsync();
        var personIds = technical.Select(e => e.PersonId).ToList();
        var persons = await db.Persons.Where(p => personIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        for (var i = 0; i < technical.Count; i++)
        {
            var (last, first, middle) = StaffNames[i % StaffNames.Length];
            var e = technical[i];
            Set(e.Caption, $"{last} {first} {middle}", v => e.Caption = v);
            if (persons.TryGetValue(e.PersonId, out var p) && (p.LastName ?? "").StartsWith("Test_owner", StringComparison.Ordinal))
            {
                p.LastName = last; p.Name = first; p.MiddleName = middle;
            }
        }
        await db.SaveChangesAsync();
        return n;
    }

    private static readonly (string Last, string First, string Middle)[] StaffNames =
    {
        ("Шевчук", "Ірина", "Петрівна"), ("Бондаренко", "Олена", "Василівна"), ("Ткаченко", "Андрій", "Миколайович"), ("Кравець", "Наталія", "Іванівна"),
        ("Олійник", "Світлана", "Олегівна"), ("Мельник", "Тарас", "Богданович"), ("Коваль", "Юлія", "Сергіївна"), ("Лисенко", "Оксана", "Романівна"),
        ("Савчук", "Дмитро", "Олександрович"), ("Руденко", "Марина", "Анатоліївна"), ("Гнатюк", "Вікторія", "Ігорівна"), ("Поліщук", "Сергій", "Вікторович")
    };
}
