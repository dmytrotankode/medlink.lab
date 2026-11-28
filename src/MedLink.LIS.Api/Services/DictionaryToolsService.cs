// Пакет 3.9 «Довідники-службові»: кошик і відновлення (FR-TND-003), експорт будь-якої таблиці в XLSX/CSV (FR-TND-007),
// нумератори з прикладом наступного номера та перевіркою маски, кольори статусів (FR-TND-013).
// Кошик працює на колонці record_state (2 — активний, 4 — видалений), яка вже є в усіх довідниках (стиль evomis): видалення довідника
// в DictionaryService переводить запис у record_state = 4, а тут його можна переглянути, відновити або остаточно видалити.
// Кольори статусів зберігаються в наявних колонках tn_settings (status_color_markers — статуси замовлення, criticality_color_markers — прапорці).
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

/// <summary>Запит експорту таблиці: колонки (ключ, заголовок, тип number|date|bool|text) і рядки так, як їх бачить користувач (з фільтрами й сортуванням).</summary>
public sealed class TableExportRequest
{
    public string? Title { get; set; }
    /// <summary>xlsx | csv</summary>
    public string Format { get; set; } = "xlsx";
    public List<TableExportColumn> Columns { get; set; } = new();
    public List<Dictionary<string, JsonElement>> Rows { get; set; } = new();
}

public sealed class TableExportColumn
{
    public string Key { get; set; } = "";
    public string? Title { get; set; }
    /// <summary>number | date | bool | text; порожньо — за значенням.</summary>
    public string? Type { get; set; }
}

/// <summary>Запит збереження кольорів статусів: код → #rrggbb (null або порожньо — повернути типовий колір теми).</summary>
public sealed class StatusColorsRequest
{
    public Dictionary<string, string?> Colors { get; set; } = new();
}

public sealed class DictionaryToolsService
{
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;

    public DictionaryToolsService(LisDbContext db, IRolePolicy policy, IAuditService audit) { _db = db; _policy = policy; _audit = audit; }

    // =================================================================================================================
    // FR-TND-003: кошик
    // =================================================================================================================
    private sealed record BinKind(string Code, string Title, Type Type, IDictAdapter? Adapter);

    private static readonly Dictionary<string, (string Title, Type Type)> CoreBin = new()
    {
        ["biomaterials"] = ("Біоматеріали", typeof(LabBiomaterialType)), ["tube-types"] = ("Типи пробірок", typeof(LabTubeType)), ["method-types"] = ("Методики", typeof(LabMethodType)),
        ["analyzer-types"] = ("Типи приладів", typeof(LabAnalyzerType)), ["tests"] = ("Показники", typeof(LabTestDefinition)), ["profiles"] = ("Профілі", typeof(LabTestProfile)),
        ["reflex-rules"] = ("Рефлекс-правила", typeof(LabReflexRule)), ["organisms"] = ("Збудники", typeof(LabMicroOrganism)), ["antibiotics"] = ("Антибіотики", typeof(LabAntibiotic)),
        ["eucast-breakpoints"] = ("EUCAST", typeof(LabEucastBreakpoint)), ["units"] = ("Одиниці виміру", typeof(LabUnit)), ["unit-conversions"] = ("Перерахунок одиниць", typeof(LabUnitConversion)),
        ["age-groups"] = ("Вікові групи", typeof(LabAgeGroup)), ["rejection-reasons"] = ("Причини відхилення", typeof(LabRejectionReason)), ["cancel-reasons"] = ("Причини скасування", typeof(LabCancelReason))
    };

    /// <summary>Тип сутності адаптера простого довідника (SimpleDict&lt;T&gt;).</summary>
    private static Type? EntityTypeOf(IDictAdapter a)
    {
        for (var t = a.GetType(); t != null; t = t.BaseType)
            if (t.IsGenericType && t.GetGenericArguments().Length == 1 && typeof(AuditableEntity).IsAssignableFrom(t.GetGenericArguments()[0])) return t.GetGenericArguments()[0];
        return null;
    }

    private static List<BinKind> Kinds() =>
        CoreBin.Select(kv => new BinKind(kv.Key, kv.Value.Title, kv.Value.Type, null))
            .Concat(DictionaryAdapters.All.Values.Select(a => (a, t: EntityTypeOf(a))).Where(x => x.t != null).Select(x => new BinKind(x.a.Name, x.a.Name, x.t!, x.a))).ToList();

    private static BinKind KindOf(string code) =>
        Kinds().FirstOrDefault(k => string.Equals(k.Code, code, StringComparison.OrdinalIgnoreCase)) ?? throw ValidationException.Field("entity", "Невідомий тип запису кошика: " + code);

    private static string IdOf(object e) => Convert.ToString(e.GetType().GetProperty("Id")!.GetValue(e), CultureInfo.InvariantCulture)!;

    private static string LabelOf(object e)
    {
        foreach (var p in new[] { "Name", "Caption", "Synonym", "Code", "Day" })
        {
            var v = e.GetType().GetProperty(p)?.GetValue(e);
            var s = v is DateTime d ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : v?.ToString();
            if (!string.IsNullOrWhiteSpace(s)) return s!;
        }
        return IdOf(e);
    }

    private static string? CodeOf(object e) => e.GetType().GetProperty("Code")?.GetValue(e)?.ToString();

    private async Task<List<AuditableEntity>> DeletedAsync(BinKind kind, bool tracked)
    {
        var m = typeof(DictionaryToolsService).GetMethod(nameof(DeletedOfAsync), BindingFlags.NonPublic | BindingFlags.Instance)!.MakeGenericMethod(kind.Type);
        return await (Task<List<AuditableEntity>>)m.Invoke(this, new object[] { tracked })!;
    }

    private async Task<List<AuditableEntity>> DeletedOfAsync<T>(bool tracked) where T : AuditableEntity
    {
        IQueryable<T> q = _db.Set<T>().Where(e => e.RecordState == RecordStates.Deleted);
        if (!tracked) q = q.AsNoTracking();
        return (await q.ToListAsync()).Cast<AuditableEntity>().ToList();
    }

    private async Task<List<AuditableEntity>> ActiveOfAsync(BinKind kind)
    {
        var m = typeof(DictionaryToolsService).GetMethod(nameof(ActiveGenericAsync), BindingFlags.NonPublic | BindingFlags.Instance)!.MakeGenericMethod(kind.Type);
        return await (Task<List<AuditableEntity>>)m.Invoke(this, Array.Empty<object>())!;
    }

    private async Task<List<AuditableEntity>> ActiveGenericAsync<T>() where T : AuditableEntity =>
        (await _db.Set<T>().AsNoTracking().Where(e => e.RecordState != RecordStates.Deleted).ToListAsync()).Cast<AuditableEntity>().ToList();

    /// <summary>Типи записів, що потрапляють у кошик, і кількість видалених у кожному.</summary>
    public async Task<object> RecycleBinKindsAsync()
    {
        _policy.Require(nameof(ApplicationOperations.RecycleBinManage));
        var list = new List<object>();
        foreach (var k in Kinds())
            list.Add(new { entity = k.Code, title = k.Title, deleted = (await DeletedAsync(k, false)).Count });
        return list;
    }

    /// <summary>Видалені записи (record_state = 4): усі або одного типу.</summary>
    public async Task<object> RecycleBinAsync(string? entity, string? search)
    {
        _policy.Require(nameof(ApplicationOperations.RecycleBinManage));
        var items = new List<(DateTime On, object Row)>();
        foreach (var k in entity == null ? Kinds() : new List<BinKind> { KindOf(entity) })
            foreach (var e in await DeletedAsync(k, false))
            {
                var label = LabelOf(e);
                if (!string.IsNullOrWhiteSpace(search) && !(label + " " + CodeOf(e)).Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                var on = e.ModifiedOn ?? e.CreatedOn;
                items.Add((on, new { entity = k.Code, entityTitle = k.Title, id = IdOf(e), name = label, label, code = CodeOf(e), deletedAt = on, deletedBy = e.ModifiedBy }));
            }
        return new { total = items.Count, items = items.OrderByDescending(i => i.On).Select(i => i.Row).ToList() };
    }

    private async Task<AuditableEntity> FindDeletedAsync(BinKind kind, string id) =>
        (await DeletedAsync(kind, true)).FirstOrDefault(e => IdOf(e) == id) ?? throw NotFoundException.For("Видалений запис " + kind.Title, id);

    /// <summary>Відновлення запису з кошика (аудит RESTORE). 409, якщо код уже зайнятий активним записом.</summary>
    public async Task<object> RestoreAsync(string entity, string id)
    {
        _policy.Require(nameof(ApplicationOperations.RecycleBinManage));
        var kind = KindOf(entity);
        var e = await FindDeletedAsync(kind, id);
        var code = CodeOf(e);
        if (!string.IsNullOrWhiteSpace(code) && (await ActiveOfAsync(kind)).Any(a => IdOf(a) != id && string.Equals(CodeOf(a), code, StringComparison.OrdinalIgnoreCase)))
            throw new ConflictException($"Код «{code}» уже використовується активним записом — змініть код або видаліть дублікат, потім відновлюйте");
        e.RecordState = RecordStates.Active; e.ModifiedOn = DateTime.UtcNow;
        e.GetType().GetProperty("IsActive")?.SetValue(e, true);
        _audit.Log("RESTORE", TableOf(e), id, null, new { entity = kind.Code, label = LabelOf(e) });
        await _db.SaveChangesAsync();
        return new { id, entity = kind.Code, restored = true, label = LabelOf(e) };
    }

    /// <summary>Остаточне видалення із кошика — окрема дія з окремим правом (аудит PURGE). 409, якщо на запис є посилання.</summary>
    public async Task<object> PurgeAsync(string entity, string id)
    {
        _policy.Require(nameof(ApplicationOperations.RecycleBinPurge));
        var kind = KindOf(entity);
        var e = await FindDeletedAsync(kind, id);
        var label = LabelOf(e);
        var table = TableOf(e);
        _db.Remove(e);
        _audit.Log("PURGE", table, id, new { entity = kind.Code, label }, null);
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException)
        {
            _db.ChangeTracker.Clear();
            throw new ConflictException($"Запис «{label}» має пов'язані дані й не може бути видалений остаточно");
        }
        return new { id, entity = kind.Code, purged = true };
    }

    private string TableOf(object e) => _db.Model.FindEntityType(e.GetType())?.GetTableName() ?? e.GetType().Name;

    // =================================================================================================================
    // FR-TND-007: експорт таблиці
    // =================================================================================================================
    public static (byte[] Content, string ContentType, string FileName) ExportTable(TableExportRequest req)
    {
        if (req.Columns.Count == 0) throw ValidationException.Field("columns", "Вкажіть колонки таблиці");
        if (req.Rows.Count > 100_000) throw new LisException(413, "Забагато даних", "Забагато рядків для експорту (понад 100 000)");
        var fmt = (req.Format ?? "xlsx").Trim().ToLowerInvariant();
        if (fmt is not ("xlsx" or "csv")) throw ValidationException.Field("format", "Формат експорту: xlsx або csv");
        var titles = req.Columns.Select(c => string.IsNullOrWhiteSpace(c.Title) ? c.Key : c.Title!).ToList();
        var rows = req.Rows.Select(r => (IReadOnlyList<object?>)req.Columns.Select(c => r.TryGetValue(c.Key, out var v) ? Cell(v, c.Type) : null).ToList()).ToList();
        var name = Slug(req.Title) + "-" + DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        return fmt == "xlsx"
            ? (Xlsx(req.Title ?? "Таблиця", titles, rows), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name + ".xlsx")
            : (Csv(titles, rows), "text/csv; charset=utf-8", name + ".csv");
    }

    private static string Slug(string? s)
    {
        var t = new string((s ?? "table").Trim().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray()).Trim('-');
        return t.Length == 0 ? "table" : t;
    }

    private static object? Cell(JsonElement v, string? type)
    {
        switch (v.ValueKind)
        {
            case JsonValueKind.Null or JsonValueKind.Undefined: return null;
            case JsonValueKind.Number: return v.GetDouble();
            case JsonValueKind.True: return true;
            case JsonValueKind.False: return false;
            case JsonValueKind.String:
                var s = v.GetString();
                if (string.IsNullOrEmpty(s)) return null;
                if (type == "date" && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d)) return d;
                if (type == "number" && double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return n;
                return s;
            default: return v.GetRawText();
        }
    }

    /// <summary>XLSX: числа, дати й логічні значення — типізованими клітинками; текст, що починається з «=», «+», «@», — як текст (без формул).</summary>
    public static byte[] Xlsx(string sheet, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object?>> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(SafeSheet(sheet));
        for (var c = 0; c < headers.Count; c++) { var h = ws.Cell(1, c + 1); h.Value = headers[c]; h.Style.Font.Bold = true; }
        var r = 2;
        foreach (var row in rows)
        {
            for (var c = 0; c < row.Count; c++)
            {
                var cell = ws.Cell(r, c + 1);
                switch (row[c])
                {
                    case null: break;
                    case double d: cell.Value = d; break;
                    case int i: cell.Value = i; break;
                    case long l: cell.Value = l; break;
                    case decimal m: cell.Value = m; break;
                    case DateTime dt: cell.Value = dt; cell.Style.DateFormat.Format = dt.TimeOfDay == TimeSpan.Zero ? "dd.MM.yyyy" : "dd.MM.yyyy HH:mm"; break;
                    case bool b: cell.Value = b; break;
                    default: cell.SetValue(Convert.ToString(row[c], CultureInfo.InvariantCulture) ?? ""); break;
                }
            }
            r++;
        }
        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(1, Math.Min(r, 200));
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static string SafeSheet(string s)
    {
        var t = new string((s ?? "Таблиця").Where(ch => !"[]:*?/\\".Contains(ch)).ToArray()).Trim();
        return t.Length == 0 ? "Таблиця" : t.Length > 31 ? t[..31] : t;
    }

    /// <summary>CSV «;», UTF-8 з BOM (відкривається в Excel); числа з крапкою; захист від формул.</summary>
    public static byte[] Csv(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object?>> rows)
    {
        const char sep = ';';
        string Q(string s)
        {
            if (s.Length > 0 && (s[0] is '=' or '+' or '@' || (s[0] == '-' && !double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _)))) s = "'" + s;
            return s.IndexOfAny(new[] { sep, '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
        string V(object? o) => o switch
        {
            null => "", double d => d.ToString("0.###############", CultureInfo.InvariantCulture), decimal m => m.ToString(CultureInfo.InvariantCulture),
            DateTime dt => dt.TimeOfDay == TimeSpan.Zero ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : dt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            bool b => b ? "true" : "false", _ => Convert.ToString(o, CultureInfo.InvariantCulture) ?? ""
        };
        var sb = new StringBuilder();
        sb.Append(string.Join(sep, headers.Select(Q))).Append("\r\n");
        foreach (var row in rows) sb.Append(string.Join(sep, row.Select(c => Q(V(c))))).Append("\r\n");
        return new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    // =================================================================================================================
    // FR-TND-013: нумератори й кольори статусів
    // =================================================================================================================
    /// <summary>Нумератори, що їх налаштовує адміністратор, і типова маска (відсутні створюються при першому перегляді, щоб шаблон можна було змінити до першого використання).</summary>
    public static readonly (string Code, string Name, string Mask)[] StandardNumerators =
    {
        (NumeratorService.OrderNumerator, "Номер направлення", "{yyMM}-{000000}"),
        (NumeratorService.ManifestNumerator, "Номер реєстру транспортування", "MAN-{yyMMdd}-{0000}"),
        (NumeratorService.BatchNumerator, "Код партії (робочого списку)", "WL-{yyMMdd}-{000}"),
        (ConfidentialPolicy.AnonymousCodeNumerator, "Код анонімного пацієнта", ConfidentialPolicy.AnonymousCodeMask),
    };

    /// <summary>Перевіряє шаблон номера: має містити рівно один лічильник {00…}; дозволені лише {yy}, {yyyy}, {yyMM}, {yyyyMM}, {yyMMdd}, {yyyyMMdd}.</summary>
    public static void ValidateMask(string mask)
    {
        if (string.IsNullOrWhiteSpace(mask) || mask.Length > 64) throw ValidationException.Field("mask", "Шаблон номера: 1–64 символи");
        if (!System.Text.RegularExpressions.Regex.IsMatch(mask, @"\{0{2,9}\}")) throw ValidationException.Field("mask", "Шаблон має містити лічильник, напр. {000000} (від 2 до 9 нулів)");
        var rest = System.Text.RegularExpressions.Regex.Replace(mask, @"\{(0{2,9}|yy|yyyy|yyMM|yyyyMM|yyMMdd|yyyyMMdd)\}", "");
        if (rest.Contains('{') || rest.Contains('}')) throw ValidationException.Field("mask", "Невідомий маркер у шаблоні. Дозволені: {yy}, {yyyy}, {yyMM}, {yyMMdd}, {000000}");
        if (System.Text.RegularExpressions.Regex.Matches(mask, @"\{0{2,9}\}").Count != 1) throw ValidationException.Field("mask", "У шаблоні має бути рівно один лічильник");
    }

    /// <summary>Нумератори з прикладом наступного номера; відсутні стандартні створюються з типовим шаблоном. Зміна маски — PUT /settings/numerators/{code}.</summary>
    public async Task<object> NumeratorsAsync()
    {
        foreach (var (code, name, mask) in StandardNumerators)
            if (!await _db.Numerators.AnyAsync(n => n.Code == code)) _db.Numerators.Add(new LabNumerator { Code = code, Name = name, Mask = mask, ResetByPeriod = true });
        if (_db.ChangeTracker.HasChanges()) await _db.SaveChangesAsync();
        var list = await _db.Numerators.AsNoTracking().OrderBy(n => n.Code).ToListAsync();
        var now = DateTime.UtcNow;
        var result = new List<object>();
        foreach (var n in list)
        {
            var scope = NumeratorService.ScopeKey(n, now);
            var current = await NumeratorService.CurrentSequenceAsync(_db, n.Code, scope);
            result.Add(new { n.Code, n.Name, title = n.Name, n.Mask, n.ResetByPeriod, currentValue = current, periodKey = scope, example = NumeratorService.ApplyMask(n.Mask, now, current + 1), nextExample = NumeratorService.ApplyMask(n.Mask, now, current + 1), standard = StandardNumerators.Any(s => s.Code == n.Code) });
        }
        return result;
    }

    public static object PreviewMask(string mask, bool resetByPeriod)
    {
        ValidateMask(mask);
        var now = DateTime.UtcNow;
        return new { mask, example = NumeratorService.ApplyMask(mask, now, 1), next = NumeratorService.ApplyMask(mask, now, 2), resetByPeriod };
    }

    /// <summary>Типові кольори статусів замовлення (група ORDER) і прапорців результату (група FLAG); відповідають темі інтерфейсу.</summary>
    public static readonly (string Code, string Group, string Title, string Color)[] StatusDefaults =
    {
        (OrderStatuses.New, "ORDER", "Нове", "#1976d2"), (OrderStatuses.Collected, "ORDER", "Зібрано", "#0288d1"), (OrderStatuses.InTransit, "ORDER", "У дорозі", "#00acc1"),
        (OrderStatuses.Received, "ORDER", "Прийнято", "#5e35b1"), (OrderStatuses.InProgress, "ORDER", "В роботі", "#f9a825"), (OrderStatuses.PartiallyCompleted, "ORDER", "Частково виконано", "#fb8c00"),
        (OrderStatuses.Completed, "ORDER", "Виконано", "#43a047"), (OrderStatuses.Released, "ORDER", "Видано", "#2e7d32"), (OrderStatuses.Cancelled, "ORDER", "Скасовано", "#9e9e9e"), (OrderStatuses.Rejected, "ORDER", "Відхилено", "#c62828"),
        ("NORMAL", "FLAG", "У нормі", "#2e7d32"), ("ABNORMAL", "FLAG", "Поза нормою", "#f9a825"), ("CRITICAL", "FLAG", "Критичний результат", "#c62828"), ("CITO", "FLAG", "CITO", "#d32f2f"),
    };

    private static Dictionary<string, string> ParseColors(string? json)
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(string.IsNullOrWhiteSpace(json) ? "{}" : json) ?? new(); }
        catch (JsonException) { return new(); }
    }

    public async Task<object> StatusColorsAsync()
    {
        var s = await _db.TenantSettings.AsNoTracking().FirstOrDefaultAsync();
        var overrides = ParseColors(s?.StatusColorsJson);
        foreach (var kv in ParseColors(s?.CriticalityColorsJson)) overrides[kv.Key] = kv.Value;
        return new
        {
            items = StatusDefaults.Select(d => new { code = d.Code, group = d.Group, title = d.Title, defaultColor = d.Color, color = overrides.TryGetValue(d.Code, out var c) ? c : d.Color, custom = overrides.ContainsKey(d.Code) }).ToList(),
            overrides
        };
    }

    public async Task<object> SaveStatusColorsAsync(StatusColorsRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.LabSettingsUpdate));
        var s = await _db.TenantSettings.FirstOrDefaultAsync();
        if (s == null) { s = new TnSettings(); _db.TenantSettings.Add(s); }
        var orders = ParseColors(s.StatusColorsJson);
        var flags = ParseColors(s.CriticalityColorsJson);
        var before = new { statusColors = new Dictionary<string, string>(orders), criticalityColors = new Dictionary<string, string>(flags) };
        foreach (var (code, value) in req.Colors ?? new())
        {
            var key = (code ?? "").Trim().ToUpperInvariant();
            var def = StatusDefaults.FirstOrDefault(d => d.Code == key);
            if (def.Code == null) throw ValidationException.Field("colors", $"Невідомий статус «{code}»");
            var target = def.Group == "ORDER" ? orders : flags;
            if (string.IsNullOrWhiteSpace(value) || string.Equals(value, def.Color, StringComparison.OrdinalIgnoreCase)) { target.Remove(key); continue; }
            if (!System.Text.RegularExpressions.Regex.IsMatch(value.Trim(), "^#[0-9a-fA-F]{6}$")) throw ValidationException.Field("colors", $"Колір «{value}» має бути у форматі #rrggbb");
            target[key] = value.Trim().ToLowerInvariant();
        }
        s.StatusColorsJson = JsonSerializer.Serialize(orders);
        s.CriticalityColorsJson = JsonSerializer.Serialize(flags);
        _audit.Log("UPDATE", "tn_settings", s.TenantId, before, new { statusColors = orders, criticalityColors = flags });
        await _db.SaveChangesAsync();
        return await StatusColorsAsync();
    }
}
