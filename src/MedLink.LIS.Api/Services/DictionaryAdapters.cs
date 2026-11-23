using System.Globalization;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public interface IDictAdapter
{
    string Name { get; }
    string Table { get; }
    bool ArchiveOnly { get; }
    Task<List<object>> ListAsync(LisDbContext db);
    Task<object?> FindAsync(LisDbContext db, string idOrKey, bool tracked);
    object FromJson(JsonElement body, JsonSerializerOptions json);
    Task ValidateAsync(LisDbContext db, object entity, bool isNew);
    void Add(LisDbContext db, object entity);
    Task<int> DependenciesAsync(LisDbContext db, object entity);
    string Search(object entity);
    string? KeyOf(object entity);
}

public sealed class SimpleDict<T> : IDictAdapter where T : GuidEntity, new()
{
    public string Name { get; }
    public string Table { get; }
    public bool ArchiveOnly { get; }
    private readonly Func<LisDbContext, IQueryable<T>> _set;
    private readonly Func<T, string?> _key;
    private readonly Func<T, string> _search;
    private readonly Func<LisDbContext, T, bool, Task>? _validate;
    private readonly Func<LisDbContext, T, Task<int>>? _deps;
    private readonly string _keyLabel;

    public SimpleDict(string name, string table, Func<LisDbContext, IQueryable<T>> set, Func<T, string?> key, Func<T, string> search, string keyLabel = "Код",
        Func<LisDbContext, T, bool, Task>? validate = null, Func<LisDbContext, T, Task<int>>? deps = null, bool archiveOnly = true)
    { Name = name; Table = table; _set = set; _key = key; _search = search; _keyLabel = keyLabel; _validate = validate; _deps = deps; ArchiveOnly = archiveOnly; }

    public async Task<List<object>> ListAsync(LisDbContext db) =>
        (await _set(db).AsNoTracking().Where(x => x.RecordState != RecordStates.Deleted).ToListAsync()).OrderBy(x => _key(x), StringComparer.OrdinalIgnoreCase).Cast<object>().ToList();

    public async Task<object?> FindAsync(LisDbContext db, string idOrKey, bool tracked)
    {
        var q = _set(db).Where(x => x.RecordState != RecordStates.Deleted);
        if (!tracked) q = q.AsNoTracking();
        var all = await q.ToListAsync();
        return all.FirstOrDefault(x => x.Id == idOrKey) ?? all.FirstOrDefault(x => string.Equals(_key(x), idOrKey, StringComparison.OrdinalIgnoreCase));
    }

    public object FromJson(JsonElement body, JsonSerializerOptions json) => JsonSerializer.Deserialize<T>(body.GetRawText(), json) ?? new T();

    public async Task ValidateAsync(LisDbContext db, object entity, bool isNew)
    {
        var e = (T)entity;
        if (_validate != null) await _validate(db, e, isNew);
        var key = _key(e);
        if (string.IsNullOrWhiteSpace(key)) throw ValidationException.Field("code", $"{_keyLabel} обов'язковий");
        var all = await _set(db).AsNoTracking().Where(x => x.RecordState != RecordStates.Deleted).ToListAsync();
        if (all.Any(x => x.Id != e.Id && string.Equals(_key(x), key, StringComparison.OrdinalIgnoreCase))) throw new ConflictException($"Запис «{key}» вже існує");
    }

    public void Add(LisDbContext db, object entity) => db.Set<T>().Add((T)entity);
    public Task<int> DependenciesAsync(LisDbContext db, object entity) => _deps == null ? Task.FromResult(0) : _deps(db, (T)entity);
    public string Search(object entity) => _search((T)entity);
    public string? KeyOf(object entity) => _key((T)entity);
}

public static class DictionaryAdapters
{
    private static string D(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static readonly IReadOnlyDictionary<string, IDictAdapter> All = Build();

    private static Dictionary<string, IDictAdapter> Build()
    {
        var list = new IDictAdapter[]
        {
            new SimpleDict<LabTestSynonym>("test-synonyms", "lab_test_synonym", db => db.TestSynonyms, x => $"{x.TestCode}|{x.Synonym}".ToLowerInvariant(), x => $"{x.TestCode} {x.Synonym}", keyLabel: "Показник і синонім",
                validate: async (db, x, isNew) =>
                {
                    x.TestCode = (x.TestCode ?? "").Trim().ToUpperInvariant(); x.Synonym = (x.Synonym ?? "").Trim();
                    if (x.Synonym.Length == 0) throw ValidationException.Field("synonym", "Вкажіть синонім");
                    if (!await db.Tests.AnyAsync(t => t.Code == x.TestCode)) throw ValidationException.Field("testCode", "Показник не знайдено у довіднику показників");
                }),
            new SimpleDict<LabWorkCalendarDay>("work-calendar", "lab_work_calendar", db => db.WorkCalendar, x => D(x.Day), x => $"{D(x.Day)} {x.Name} {CalendarDayKinds.Label(x.Kind)}", keyLabel: "Дата",
                validate: (db, x, isNew) =>
                {
                    if (x.Day == default) throw ValidationException.Field("day", "Вкажіть дату");
                    x.Day = DateTime.SpecifyKind(x.Day.Date, DateTimeKind.Utc);
                    if (!CalendarDayKinds.All.Contains(x.Kind)) throw ValidationException.Field("kind", "Вид дня: вихідний або робочий (перенесення)");
                    var weekend = x.Day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
                    if (x.Kind == CalendarDayKinds.Workday && !weekend) throw ValidationException.Field("kind", "Робочий день-виняток має припадати на суботу або неділю");
                    if (x.Kind == CalendarDayKinds.Holiday && weekend) throw ValidationException.Field("kind", "Субота й неділя вже вихідні; додавайте лише святкові дні в будні");
                    return Task.CompletedTask;
                }, archiveOnly: false),
            new SimpleDict<LabReagentItem>("reagent-items", "lab_reagent_item", db => db.ReagentItems, x => x.Code, x => $"{x.Code} {x.Name} {x.Manufacturer} {x.CatalogNumber} {x.TestCode}",
                validate: (db, x, isNew) =>
                {
                    if (string.IsNullOrWhiteSpace(x.Name)) throw ValidationException.Field("name", "Назва обов'язкова");
                    if (x.MinimumTests < 0) throw ValidationException.Field("minimumTests", "Мінімальний запас не може бути від'ємним");
                    return Task.CompletedTask;
                }, deps: (db, x) => db.ReagentLots.CountAsync(l => l.ReagentItemId == x.Id), archiveOnly: false)
        };
        return list.ToDictionary(a => a.Name);
    }
}
