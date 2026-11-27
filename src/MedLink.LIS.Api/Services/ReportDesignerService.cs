// Конструктор звітів (FR-TL-019, FR-TND-018): адміністратор створює звіт без розробника — набір даних, поля, фільтри-параметри, групування,
// агрегати (кількість, сума, середнє, медіана, мін, макс), сортування; звіт має власні ролі доступу; формування фіксується в lab_report_run.
// Набори даних: orders (направлення), tests (дослідження), samples (проби), qc (контроль якості), finance (нарахування).
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed record DesignerField(string Key, string Label, bool Numeric = false);

public sealed class DesignerFilter
{
    public string Field { get; set; } = "";
    /// <summary>eq | neq | contains | gt | gte | lt | lte | in</summary>
    public string Op { get; set; } = "eq";
    public string? Value { get; set; }
}

public sealed class DesignerAggregate
{
    public string? Field { get; set; }
    /// <summary>count | sum | avg | median | min | max</summary>
    public string Fn { get; set; } = "count";
    public string? As { get; set; }
}

public sealed class DesignerSort
{
    public string Field { get; set; } = "";
    public string Dir { get; set; } = "asc";
}

public sealed class DesignerDefinition
{
    public List<string> Columns { get; set; } = new();
    public List<DesignerFilter> Filters { get; set; } = new();
    public List<string> GroupBy { get; set; } = new();
    public List<DesignerAggregate> Aggregates { get; set; } = new();
    public List<DesignerSort> Sort { get; set; } = new();
}

public sealed class ReportDefinitionRequest
{
    public string Name { get; set; } = "";
    public string Dataset { get; set; } = "orders";
    public DesignerDefinition Definition { get; set; } = new();
    /// <summary>Ролі через кому (LAB_ADMIN, LAB_DOCTOR, REGISTRAR…): кому звіт показується в меню звітів. Порожньо — лише автору й адміністратору.</summary>
    public string? Roles { get; set; }
    public string? Description { get; set; }
}

public sealed class ReportRunRequest
{
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    /// <summary>Додаткові фільтри-параметри на момент формування (додаються до збережених).</summary>
    public List<DesignerFilter>? Filters { get; set; }
}

public sealed class ReportDesignerService
{
    public const int MaxRows = 50000;
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public ReportDesignerService(LisDbContext db, IRolePolicy policy, IAuditService audit, ICurrentEmployee current) { _db = db; _policy = policy; _audit = audit; _current = current; }

    // ------------------------------------------------------------------ каталог полів

    public static readonly Dictionary<string, (string Title, DesignerField[] Fields)> Datasets = new()
    {
        ["orders"] = ("Направлення", new DesignerField[]
        {
            new("orderNumber", "Направлення"), new("orderDate", "Дата"), new("month", "Місяць"), new("status", "Статус"), new("department", "Відділення / пункт"),
            new("doctor", "Направляючий лікар"), new("referrerOrganization", "Направляюча організація"), new("payer", "Платник / клієнт"), new("payerKind", "Тип платника"),
            new("isCito", "Терміново"), new("testsCount", "Досліджень", true), new("totalPrice", "Сума", true), new("payerAmount", "Сума платника", true), new("patientAmount", "Сума пацієнта", true),
            new("tatHours", "Час до видачі, год", true), new("count", "Кількість", true)
        }),
        ["tests"] = ("Дослідження", new DesignerField[]
        {
            new("orderNumber", "Направлення"), new("date", "Дата"), new("month", "Місяць"), new("testCode", "Код"), new("testName", "Дослідження"), new("profile", "Пакет"),
            new("status", "Статус"), new("department", "Відділення / пункт"), new("doctor", "Направляючий лікар"), new("payer", "Платник / клієнт"), new("analyzer", "Прилад"),
            new("performer", "Виконавець"), new("flag", "Позначка"), new("isAbnormal", "Поза нормою"), new("value", "Значення (числове)", true), new("count", "Кількість", true)
        }),
        ["samples"] = ("Проби", new DesignerField[]
        {
            new("barcode", "Штрихкод"), new("orderNumber", "Направлення"), new("date", "Дата"), new("month", "Місяць"), new("status", "Статус"), new("stage", "Етап"),
            new("department", "Відділення / пункт"), new("collectedAt", "Забір"), new("receivedAt", "Прийом"), new("transportMinutes", "Доставка, хв", true), new("volumeMl", "Об'єм, мл", true), new("count", "Кількість", true)
        }),
        ["qc"] = ("Контроль якості", new DesignerField[]
        {
            new("date", "Дата"), new("month", "Місяць"), new("analyzer", "Прилад"), new("testCode", "Показник"), new("material", "Матеріал"), new("lot", "Лот"),
            new("measured", "Виміряно", true), new("zScore", "Z-оцінка", true), new("isWarning", "Попередження"), new("isRejection", "Відхилення"), new("count", "Кількість", true)
        }),
        ["finance"] = ("Нарахування", new DesignerField[]
        {
            new("orderNumber", "Направлення"), new("date", "Дата"), new("month", "Місяць"), new("code", "Код послуги"), new("name", "Послуга"), new("payer", "Платник / клієнт"),
            new("payerKind", "Тип платника"), new("amount", "Сума", true), new("payerAmount", "Сума платника", true), new("patientAmount", "Сума пацієнта", true), new("notCovered", "Поза покриттям"), new("count", "Кількість", true)
        })
    };

    public object Catalog() => Datasets.Select(d => new { dataset = d.Key, title = d.Value.Title, fields = d.Value.Fields.Select(f => new { key = f.Key, label = f.Label, numeric = f.Numeric }) });

    // ------------------------------------------------------------------ CRUD

    private bool IsDesigner => _policy.Can(nameof(ApplicationOperations.ReportDesigner));

    private bool Visible(LabReportDefinition d)
    {
        if (IsDesigner || d.OwnerId == _current.EmployeeId) return true;
        var roles = (d.Roles ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return _current.LabRoles.Any(r => roles.Contains(r, StringComparer.OrdinalIgnoreCase));
    }

    private static object Dto(LabReportDefinition d) => new
    {
        d.Id, d.Name, d.Dataset, datasetTitle = Datasets.GetValueOrDefault(d.Dataset).Title, definition = Parse(d.DefinitionJson), d.Roles, d.Description, d.OwnerId, createdOn = d.CreatedOn, type = "custom:" + d.Id
    };

    private static DesignerDefinition Parse(string json) { try { return JsonSerializer.Deserialize<DesignerDefinition>(json, Json) ?? new(); } catch (JsonException) { return new(); } }

    /// <summary>Звіти конструктора, доступні поточному користувачеві (для меню звітів): за ролями або право ReportDesigner.</summary>
    public async Task<object> ListAsync()
    {
        var all = await _db.ReportDefinitions.AsNoTracking().Where(d => d.RecordState != RecordStates.Deleted).OrderBy(d => d.Name).ToListAsync();
        return all.Where(Visible).Select(Dto).ToList();
    }

    public async Task<object> GetAsync(string id)
    {
        var d = await LoadAsync(id);
        return Dto(d);
    }

    private async Task<LabReportDefinition> LoadAsync(string id)
    {
        var d = await _db.ReportDefinitions.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Звіт конструктора", id);
        if (!Visible(d)) throw new ForbiddenException("Цей звіт недоступний вашій ролі");
        return d;
    }

    private static void Validate(ReportDefinitionRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) throw ValidationException.Field("name", "Вкажіть назву звіту");
        if (!Datasets.TryGetValue(r.Dataset ?? "", out var ds)) throw ValidationException.Field("dataset", "Набір даних: " + string.Join(", ", Datasets.Keys));
        var keys = ds.Fields.Select(f => f.Key).ToHashSet();
        var def = r.Definition ?? new();
        foreach (var k in def.Columns.Concat(def.GroupBy).Concat(def.Filters.Select(f => f.Field)).Concat(def.Aggregates.Where(a => a.Field != null).Select(a => a.Field!)))
            if (!keys.Contains(k)) throw ValidationException.Field("definition", $"Невідоме поле «{k}» для набору «{r.Dataset}»");
        foreach (var a in def.Aggregates)
        {
            if (!new[] { "count", "sum", "avg", "median", "min", "max" }.Contains((a.Fn ?? "").ToLowerInvariant())) throw ValidationException.Field("definition", $"Невідома агрегатна функція «{a.Fn}»");
            if (a.Fn != "count" && (a.Field == null || !ds.Fields.First(f => f.Key == a.Field).Numeric)) throw ValidationException.Field("definition", $"Функція «{a.Fn}» потребує числового поля");
        }
        foreach (var f in def.Filters)
            if (!new[] { "eq", "neq", "contains", "gt", "gte", "lt", "lte", "in" }.Contains(f.Op)) throw ValidationException.Field("definition", $"Невідомий оператор фільтра «{f.Op}»");
        if (def.Columns.Count == 0 && def.GroupBy.Count == 0 && def.Aggregates.Count == 0) throw ValidationException.Field("definition", "Оберіть хоча б одне поле, групування або агрегат");
    }

    public async Task<object> SaveAsync(string? id, ReportDefinitionRequest r)
    {
        _policy.Require(nameof(ApplicationOperations.ReportDesigner));
        Validate(r);
        LabReportDefinition d;
        if (id == null) { d = new LabReportDefinition { OwnerId = _current.EmployeeId }; _db.ReportDefinitions.Add(d); }
        else d = await _db.ReportDefinitions.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Звіт конструктора", id);
        d.Name = r.Name.Trim(); d.Dataset = r.Dataset; d.DefinitionJson = JsonSerializer.Serialize(r.Definition, Json); d.Roles = string.IsNullOrWhiteSpace(r.Roles) ? null : r.Roles.Trim().ToUpperInvariant(); d.Description = r.Description;
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_report_definition", d.Id, null, new { d.Name, d.Dataset, d.Roles });
        await _db.SaveChangesAsync();
        return Dto(d);
    }

    public async Task DeleteAsync(string id)
    {
        _policy.Require(nameof(ApplicationOperations.ReportDesigner));
        var d = await _db.ReportDefinitions.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Звіт конструктора", id);
        d.RecordState = RecordStates.Deleted;
        _audit.Log("DELETE", "lab_report_definition", d.Id, null, null);
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ виконання

    public async Task<ReportTable> RunAsync(string id, ReportRunRequest req, string format = "json")
    {
        var d = await LoadAsync(id);
        var table = await BuildAsync(d, req);
        _db.ReportRuns.Add(new LabReportRun { ReportType = "custom", ParamsJson = JsonSerializer.Serialize(new { definitionId = d.Id, name = d.Name, req.From, req.To, req.Filters }, Json), RunBy = _current.EmployeeId, Format = format, Rows = table.Rows.Count });
        await _db.SaveChangesAsync();
        return table;
    }

    /// <summary>Для розсилок за розкладом (без перевірки ролей — виконує фоновий процес за збереженим розкладом).</summary>
    public async Task<ReportTable> RunForScheduleAsync(string definitionId, ReportRunRequest req)
    {
        var d = await _db.ReportDefinitions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == definitionId && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Звіт конструктора", definitionId);
        return await BuildAsync(d, req);
    }

    private async Task<ReportTable> BuildAsync(LabReportDefinition d, ReportRunRequest req)
    {
        var def = Parse(d.DefinitionJson);
        var to = req.To.HasValue ? (req.To.Value.TimeOfDay == TimeSpan.Zero ? req.To.Value.Date.AddDays(1) : req.To.Value) : DateTime.UtcNow.AddMinutes(1);
        var from = req.From ?? to.Date.AddDays(-31);
        var fields = Datasets[d.Dataset].Fields;
        var rows = await LoadRowsAsync(d.Dataset, from, to);
        foreach (var f in def.Filters.Concat(req.Filters ?? new())) rows = rows.Where(r => Match(r.GetValueOrDefault(f.Field), f)).ToList();
        if (rows.Count > MaxRows) rows = rows.Take(MaxRows).ToList();
        var table = new ReportTable { Type = "custom:" + d.Id, Title = $"{d.Name} · {from:dd.MM.yyyy}–{to.AddTicks(-1):dd.MM.yyyy}" };
        var grouped = def.GroupBy.Count > 0 || def.Aggregates.Count > 0;
        if (!grouped)
        {
            foreach (var c in def.Columns) { var f = FieldOf(fields, c); table.Columns.Add(new(f.Key, f.Label, f.Numeric)); }
            table.Rows = rows.Select(r => def.Columns.ToDictionary(c => c, c => (object?)Cell(r.GetValueOrDefault(c)))).ToList();
        }
        else
        {
            foreach (var g in def.GroupBy) { var f = FieldOf(fields, g); table.Columns.Add(new(f.Key, f.Label)); }
            var aggs = def.Aggregates.Count > 0 ? def.Aggregates : new List<DesignerAggregate> { new() { Fn = "count" } };
            var aggKeys = aggs.Select((a, i) => (Key: a.As is { Length: > 0 } ? a.As : $"{a.Fn}_{a.Field ?? "all"}", a)).ToList();
            foreach (var (key, a) in aggKeys)
                table.Columns.Add(new(key, (a.As is { Length: > 0 } ? a.As : a.Fn switch { "count" => "Кількість", "sum" => "Сума", "avg" => "Середнє", "median" => "Медіана", "min" => "Мін", _ => "Макс" } + (a.Field != null ? ": " + FieldOf(fields, a.Field).Label : "")), true));
            var groups = rows.GroupBy(r => string.Join("\u001f", def.GroupBy.Select(g => Cell(r.GetValueOrDefault(g))?.ToString() ?? "")));
            foreach (var g in groups)
            {
                var first = g.First();
                var row = new Dictionary<string, object?>();
                foreach (var gb in def.GroupBy) row[gb] = Cell(first.GetValueOrDefault(gb));
                foreach (var (key, a) in aggKeys) row[key] = Aggregate(g.ToList(), a);
                table.Rows.Add(row);
            }
        }
        foreach (var s in def.Sort.AsEnumerable().Reverse())
        {
            if (!table.Columns.Any(c => c.Key == s.Field)) continue;
            var desc = s.Dir.Equals("desc", StringComparison.OrdinalIgnoreCase);
            table.Rows = (desc ? table.Rows.OrderByDescending(r => Key(r.GetValueOrDefault(s.Field))) : table.Rows.OrderBy(r => Key(r.GetValueOrDefault(s.Field)))).ToList();
        }
        table.Note = $"Звіт конструктора · набір «{Datasets[d.Dataset].Title}» · рядків: {table.Rows.Count}{(rows.Count >= MaxRows ? $" (оброблено перші {MaxRows} записів — звузьте період)" : "")}. Анонімні/конфіденційні значення приховані.";
        return table;
    }

    private static DesignerField FieldOf(DesignerField[] fields, string key, bool noThrow = false)
        => fields.FirstOrDefault(f => f.Key == key) ?? (noThrow ? new(key, key) : throw ValidationException.Field("definition", $"Невідоме поле «{key}»"));

    private static object? Cell(object? v) => v is DateTime dt ? dt.ToString("dd.MM.yyyy HH:mm") : v is double d ? Math.Round(d, 3) : v is decimal m ? Math.Round(m, 2) : v;

    private static object Key(object? v) => v switch { null => "", double d => d, decimal m => (double)m, int i => (double)i, long l => (double)l, _ => v.ToString() ?? "" };

    private static bool Match(object? v, DesignerFilter f)
    {
        var s = v?.ToString() ?? "";
        var val = f.Value ?? "";
        bool Num(Func<double, double, bool> cmp) => double.TryParse(s.Replace(',', '.'), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var a)
            && double.TryParse(val.Replace(',', '.'), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var b) && cmp(a, b);
        return f.Op switch
        {
            "eq" => string.Equals(s, val, StringComparison.OrdinalIgnoreCase),
            "neq" => !string.Equals(s, val, StringComparison.OrdinalIgnoreCase),
            "contains" => s.Contains(val, StringComparison.OrdinalIgnoreCase),
            "in" => val.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(s, StringComparer.OrdinalIgnoreCase),
            "gt" => Num((a, b) => a > b), "gte" => Num((a, b) => a >= b), "lt" => Num((a, b) => a < b), "lte" => Num((a, b) => a <= b),
            _ => true
        };
    }

    private static object? Aggregate(List<Dictionary<string, object?>> rows, DesignerAggregate a)
    {
        var fn = a.Fn.ToLowerInvariant();
        if (fn == "count") return a.Field == null ? rows.Count : rows.Count(r => r.GetValueOrDefault(a.Field) != null);
        var nums = rows.Select(r => r.GetValueOrDefault(a.Field!)).Where(v => v != null).Select(v => Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture)).OrderBy(x => x).ToList();
        if (nums.Count == 0) return null;
        return fn switch
        {
            "sum" => Math.Round(nums.Sum(), 3), "avg" => Math.Round(nums.Average(), 3), "min" => nums[0], "max" => nums[^1],
            "median" => Math.Round(nums.Count % 2 == 1 ? nums[nums.Count / 2] : (nums[nums.Count / 2 - 1] + nums[nums.Count / 2]) / 2, 3),
            _ => null
        };
    }

    // ------------------------------------------------------------------ набори даних

    private static double? Hours(DateTime? a, DateTime? b) => a.HasValue && b.HasValue ? Math.Round((b.Value - a.Value).TotalHours, 2) : null;
    private TimeZoneInfo _zone = LabClock.Zone(null);
    private string Month(DateTime d) => d.ToLab(_zone).ToString("yyyy-MM");

    private async Task<List<Dictionary<string, object?>>> LoadRowsAsync(string dataset, DateTime from, DateTime to)
    {
        _zone = LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());
        var doctors = await _db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        var divisions = await _db.Divisions.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name);
        var payers = await _db.Payers.AsNoTracking().ToDictionaryAsync(p => p.Id, p => (p.Name, p.Kind));
        string? Doc(string? id) => id == null ? null : doctors.GetValueOrDefault(id);
        string? Dep(string? id) => id == null ? null : divisions.GetValueOrDefault(id);
        string? Pay(string? id) => id == null ? null : payers.GetValueOrDefault(id).Name;
        switch (dataset)
        {
            case "orders":
            {
                var orders = await _db.Orders.AsNoTracking().Include(o => o.Tests).Where(o => o.OrderDatetime >= from && o.OrderDatetime < to && o.RecordState != RecordStates.Deleted).Take(MaxRows + 1).ToListAsync();
                return orders.Select(o => new Dictionary<string, object?>
                {
                    ["orderNumber"] = o.OrderNumber, ["orderDate"] = o.OrderDatetime.ToLab(_zone).ToString("dd.MM.yyyy"), ["month"] = Month(o.OrderDatetime), ["status"] = UkLabels.Status(LisEntities.Order, o.Status),
                    ["department"] = Dep(o.DepartmentId), ["doctor"] = Doc(o.DoctorId) ?? o.ReferrerDoctorName, ["referrerOrganization"] = o.ReferrerOrganizationName, ["payer"] = Pay(o.PayerId),
                    ["payerKind"] = o.PayerId == null ? null : payers.GetValueOrDefault(o.PayerId).Kind, ["isCito"] = o.IsUrgentCito ? "так" : "ні", ["testsCount"] = o.Tests.Count, ["totalPrice"] = o.TotalPrice,
                    ["payerAmount"] = o.PayerAmount, ["patientAmount"] = o.PatientAmount, ["tatHours"] = o.ReleasedAt == null ? null : Hours(o.OrderDatetime, o.ReleasedAt), ["count"] = 1
                }).ToList();
            }
            case "tests":
            {
                var tests = await _db.OrderTests.AsNoTracking().Include(t => t.Order).Include(t => t.Profile).Include(t => t.Test).Include(t => t.Result).Include(t => t.AssignedAnalyzer).Include(t => t.Performer)
                    .Where(t => t.Order!.OrderDatetime >= from && t.Order.OrderDatetime < to && t.Order.RecordState != RecordStates.Deleted).Take(MaxRows + 1).ToListAsync();
                return tests.Select(t =>
                {
                    var conf = ConfidentialPolicy.IsConfidential(t, t.Order);
                    return new Dictionary<string, object?>
                    {
                        ["orderNumber"] = t.Order!.OrderNumber, ["date"] = t.Order.OrderDatetime.ToLab(_zone).ToString("dd.MM.yyyy"), ["month"] = Month(t.Order.OrderDatetime), ["testCode"] = t.TestCode, ["testName"] = t.TestName,
                        ["profile"] = t.Profile?.Name, ["status"] = UkLabels.Status(LisEntities.OrderTest, t.Status), ["department"] = Dep(t.Order.DepartmentId), ["doctor"] = Doc(t.Order.DoctorId) ?? t.Order.ReferrerDoctorName,
                        ["payer"] = Pay(t.Order.PayerId), ["analyzer"] = t.AssignedAnalyzer?.Name, ["performer"] = t.Performer?.Name,
                        // FR-GAP-004.7: значення й позначки конфіденційних показників у конструкторі не виводяться
                        ["flag"] = conf ? null : t.Result?.Flag, ["isAbnormal"] = conf ? null : t.Result == null ? null : (Core.Clinical.ResultFlags.IsAbnormal(t.Result.Flag) ? "так" : "ні"),
                        ["value"] = conf ? null : t.Result?.NumericValue, ["count"] = 1
                    };
                }).ToList();
            }
            case "samples":
            {
                var samples = await _db.Samples.AsNoTracking().Include(s => s.Order).Where(s => s.Order!.OrderDatetime >= from && s.Order.OrderDatetime < to && s.Order.RecordState != RecordStates.Deleted).Take(MaxRows + 1).ToListAsync();
                return samples.Select(s => new Dictionary<string, object?>
                {
                    ["barcode"] = s.Barcode, ["orderNumber"] = s.Order!.OrderNumber, ["date"] = s.Order.OrderDatetime.ToLab(_zone).ToString("dd.MM.yyyy"), ["month"] = Month(s.Order.OrderDatetime), ["status"] = s.Status, ["stage"] = s.CurrentStage,
                    ["department"] = Dep(s.Order.DepartmentId), ["collectedAt"] = s.CollectedAt?.ToLab(_zone).ToString("dd.MM.yyyy HH:mm"), ["receivedAt"] = s.ReceivedAt?.ToLab(_zone).ToString("dd.MM.yyyy HH:mm"),
                    ["transportMinutes"] = s.CollectedAt.HasValue && s.ReceivedAt.HasValue ? Math.Round((s.ReceivedAt.Value - s.CollectedAt.Value).TotalMinutes, 1) : null, ["volumeMl"] = s.VolumeMl, ["count"] = 1
                }).ToList();
            }
            case "qc":
            {
                var qc = await _db.QcResults.AsNoTracking().Include(r => r.Material).Where(r => r.RunAt >= from && r.RunAt < to).Take(MaxRows + 1).ToListAsync();
                var an = await _db.Analyzers.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Name);
                return qc.Select(r => new Dictionary<string, object?>
                {
                    ["date"] = r.RunAt.ToLab(_zone).ToString("dd.MM.yyyy"), ["month"] = Month(r.RunAt), ["analyzer"] = an.GetValueOrDefault(r.AnalyzerId), ["testCode"] = r.TestCode, ["material"] = r.Material?.Name,
                    ["lot"] = r.Material?.LotNumber, ["measured"] = r.MeasuredValue, ["zScore"] = r.ZScore, ["isWarning"] = r.IsWarning ? "так" : "ні", ["isRejection"] = r.IsRejection ? "так" : "ні", ["count"] = 1
                }).ToList();
            }
            case "finance":
            {
                var ch = await _db.Set<LabOrderCharge>().AsNoTracking().Include(c => c.Order).Where(c => c.Order!.OrderDatetime >= from && c.Order.OrderDatetime < to && c.Order.RecordState != RecordStates.Deleted).Take(MaxRows + 1).ToListAsync();
                return ch.Select(c => new Dictionary<string, object?>
                {
                    ["orderNumber"] = c.Order!.OrderNumber, ["date"] = c.Order.OrderDatetime.ToLab(_zone).ToString("dd.MM.yyyy"), ["month"] = Month(c.Order.OrderDatetime), ["code"] = c.Code, ["name"] = c.Name,
                    ["payer"] = Pay(c.PayerId), ["payerKind"] = c.PayerKind, ["amount"] = c.Amount, ["payerAmount"] = c.PayerAmount, ["patientAmount"] = c.PatientAmount, ["notCovered"] = c.IsNotCovered ? "так" : "ні", ["count"] = 1
                }).ToList();
            }
            default: throw ValidationException.Field("dataset", "Невідомий набір даних");
        }
    }
}
