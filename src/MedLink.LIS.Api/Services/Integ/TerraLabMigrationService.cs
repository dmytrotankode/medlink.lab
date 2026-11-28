// FR-TND-040: міграція даних із діючої LIS TerraLab (legacy/simplex_mysql_dump, legacy/aconnectastm_delphi).
// Вхід — пакет вивантаження «terralab-export» v1 (JSON, див. docs/TERRALAB_MIGRATION.md та tools/migration/terralab_export.sql) або текстові
// вивантаження довідників у форматі «id|поле|поле» (tubes.txt, methods.txt, analyzer_types.txt з legacy/simplex_mysql_dump).
// Режим dry-run нічого не пише в базу, але будує повний звіт відповідностей; застосування ідемпотентне: відповідності «ключ TerraLab → запис ЛІС»
// зберігаються в lab_migration_map, повторний запуск знаходить уже перенесене й нічого не дублює.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Platform;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Integ;

public sealed class TerraLabMigrationService
{
    public const string Source = "TERRALAB";
    public const int MaxRowsPerEntity = 50_000;
    private const int KeptReportRows = 1500;

    /// <summary>Порядок перенесення: залежності раніше (довідники → показники → контрагенти → пацієнти → результати).</summary>
    public static readonly string[] Entities = { "biomaterials", "tubes", "methods", "analyzerTypes", "services", "partners", "patients", "results" };

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;

    public TerraLabMigrationService(LisDbContext db, IAuditService audit, ICurrentEmployee current) { _db = db; _audit = audit; _current = current; }

    private sealed class Totals { public int Total { get; set; } public int Created { get; set; } public int Linked { get; set; } public int Skipped { get; set; } public int Errors { get; set; } }
    private sealed record ReportRow(string Entity, string SourceKey, string Action, string? TargetKey, string? Reason);

    private sealed class Context
    {
        public Dictionary<(string Entity, string Key), string> Map = new();
        public Dictionary<string, Totals> Totals = new();
        public List<ReportRow> Report = new();
        public string RunId = "";
        public Dictionary<string, int> NextIds = new();
        public Dictionary<string, string> TestCodeByService = new();
        public List<(Context C, string Entity, string Key, object Row, string Target)> PendingInts = new();
    }

    /// <summary>Опис відповідностей таблиць TerraLab сутностям ЛІС (для екрана майстра й документації).</summary>
    public static object Catalog()
    {
        static string L(string s) => s;
        return new
        {
            format = "terralab-export",
            version = 1,
            entities = new object[]
            {
                new { key = "biomaterials", title = L("Типи біоматеріалу"), source = L("dct_lab_biomaterial_type"), target = L("Довідник «Біоматеріали» (lab_biomaterial_type)"), fields = "id, code, name" },
                new { key = "tubes", title = L("Типи пробірок"), source = L("dct_lab_tube_type"), target = L("Довідник «Типи пробірок» (lab_tube_type)"), fields = "id, code, name, color (Delphi TColor), volume" },
                new { key = "methods", title = L("Методики"), source = L("dct_lab_method_type"), target = L("Довідник «Методики» (lab_method_type)"), fields = "id, code, name" },
                new { key = "analyzerTypes", title = L("Типи аналізаторів"), source = L("ac_analyzer_type"), target = L("Довідник «Типи аналізаторів» (lab_analyzer_type)"), fields = "id, code, name, config" },
                new { key = "services", title = L("Показники (лабораторні послуги)"), source = L("dct_service + dct_service_lab"), target = L("Довідник «Показники» (lab_test_definition)"), fields = "id, code, name, unit, biomaterialId, tubeId, methodId, resultType, category" },
                new { key = "partners", title = L("Контрагенти"), source = L("dct_partner"), target = L("Контрагенти (lab_payer)"), fields = "id, code, name, edrpou, phone, email, kind" },
                new { key = "patients", title = L("Пацієнти"), source = L("пацієнти TerraLab (структура уточнюється за БД замовника)"), target = L("Пацієнти (ord_patient)"), fields = "id, lastName, firstName, middleName, birthDate, gender, phone" },
                new { key = "results", title = L("Історичні результати"), source = L("виконані лабораторні послуги (med_exec_service_lab) і значення атрибутів"), target = L("Замовлення (lab_order) з результатами (lab_test_result), статус «Видано»"), fields = "id, patientId, barcode, serviceId|serviceCode, value, unit, flag, normLow, normHigh, takenAt, resultAt, partnerId" }
            },
            textExtracts = new[] { "biomaterials", "tubes", "methods", "analyzerTypes" },
            notMigrated = new[] { L("Вікові/статеві норми показників (dct_service_lab_norm): переносяться значення норм, що збережені в самих результатах; шари норм налаштовуються в ЛІС вручну"), L("Налаштування приладів (ac_analyzer): COM-порти та параметри зв'язку задаються у LabConnector (див. паспорт приладу)") }
        };
    }

    // ------------------------------------------------------------------ розбір вхідних даних
    /// <summary>Перетворює файл на пакет: JSON-пакет або текстове вивантаження довідника (kind = tubes | methods | analyzerTypes).</summary>
    public static JsonObject ParsePackage(string content, string? kind)
    {
        content = content.TrimStart('﻿', ' ', '\r', '\n', '\t');
        if (content.StartsWith('{'))
        {
            JsonObject? obj;
            try { obj = JsonNode.Parse(content) as JsonObject; }
            catch (JsonException ex) { throw new ValidationException("Файл не є коректним JSON: " + ex.Message); }
            if (obj == null) throw new ValidationException("Очікується JSON-об'єкт пакета terralab-export");
            var format = obj["format"]?.ToString();
            if (!string.Equals(format, "terralab-export", StringComparison.OrdinalIgnoreCase)) throw new ValidationException("Це не пакет terralab-export: поле format має бути \"terralab-export\"");
            if ((obj["version"]?.GetValue<int>() ?? 1) != 1) throw new ValidationException("Підтримується лише версія 1 пакета terralab-export");
            return obj;
        }
        var key = (kind ?? "").Trim();
        if (!new[] { "tubes", "methods", "analyzerTypes", "biomaterials" }.Contains(key)) throw new ValidationException("Текстове вивантаження потребує параметра kind: biomaterials, tubes, methods або analyzerTypes");
        var arr = new JsonArray();
        foreach (var raw in content.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line)) continue;
            var o = new JsonObject();
            if (key == "biomaterials")
            {
                // формат «1: назва» (допускається «1 0 : назва» з пробілами між цифрами)
                var colon = line.IndexOf(':');
                if (colon <= 0 || !int.TryParse(line[..colon].Replace(" ", ""), out var bid)) throw new ValidationException($"Рядок «{Cut(line)}»: очікується «id: назва»");
                o["id"] = bid; o["name"] = line[(colon + 1)..].Trim();
                arr.Add(o);
                continue;
            }
            var p = line.Split('|');
            string? V(int i) => i < p.Length && !string.IsNullOrWhiteSpace(p[i]) && p[i].Trim() != "None" ? p[i].Trim() : null;
            if (!int.TryParse(V(0), out var id)) throw new ValidationException($"Рядок «{Cut(line)}»: перше поле має бути числовим ідентифікатором");
            o["id"] = id;
            switch (key)
            {
                case "tubes": o["code"] = V(1); o["name"] = V(2); o["color"] = V(3); o["volume"] = V(4); break;
                case "methods": o["code"] = V(1); o["name"] = V(2); break;
                default: o["code"] = V(1); o["name"] = V(2); o["config"] = V(3); break;
            }
            arr.Add(o);
        }
        return new JsonObject { ["format"] = "terralab-export", ["version"] = 1, [key] = arr };
    }

    private static string Cut(string s) => s.Length > 60 ? s[..60] + "…" : s;

    private static string? S(JsonObject o, string key) { var v = o[key]; if (v == null) return null; var s = v.ToString().Trim(); return s.Length == 0 || s == "None" ? null : s; }
    private static int? I(JsonObject o, string key) => int.TryParse(S(o, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;
    private static double? D(JsonObject o, string key) => double.TryParse(S(o, key)?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    private static DateTime? Dt(JsonObject o, string key) => DateTime.TryParse(S(o, key), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var v) ? v : null;

    /// <summary>Delphi TColor (BGR) → #RRGGBB; системні (від'ємні) кольори — типовий.</summary>
    public static string DelphiColor(string? raw)
    {
        if (!long.TryParse(raw, out var c) || c < 0) return "#4274A7";
        return $"#{c & 0xFF:X2}{(c >> 8) & 0xFF:X2}{(c >> 16) & 0xFF:X2}";
    }

    // ------------------------------------------------------------------ запуск
    public async Task<object> RunAsync(string content, string? fileName, string? kind, bool dryRun, CancellationToken ct = default)
    {
        var package = ParsePackage(content, kind);
        var started = DateTime.UtcNow;
        var ctx = new Context { RunId = Guid.NewGuid().ToString() };
        ctx.Map = (await _db.MigrationMaps.AsNoTracking().Where(m => m.SourceSystem == Source).ToListAsync(ct)).ToDictionary(m => (m.EntityType, m.SourceKey), m => m.TargetId);
        var status = "DONE";
        await using (var tx = await _db.BeginPlatformNestedAsync(ct))
        {
            try
            {
                foreach (var entity in Entities)
                {
                    if (package[entity] is not JsonArray rows) continue;
                    if (rows.Count > MaxRowsPerEntity) throw new ValidationException($"«{entity}»: {rows.Count} рядків — більше за ліміт {MaxRowsPerEntity}. Розділіть вивантаження на частини");
                    ctx.Totals[entity] = new Totals { Total = rows.Count };
                    switch (entity)
                    {
                        case "biomaterials": await ImportBiomaterialsAsync(rows, ctx, ct); break;
                        case "tubes": await ImportTubesAsync(rows, ctx, ct); break;
                        case "methods": await ImportMethodsAsync(rows, ctx, ct); break;
                        case "analyzerTypes": await ImportAnalyzerTypesAsync(rows, ctx, ct); break;
                        case "services": await ImportServicesAsync(rows, ctx, ct); break;
                        case "partners": await ImportPartnersAsync(rows, ctx, ct); break;
                        case "patients": await ImportPatientsAsync(rows, ctx, ct); break;
                        case "results": await ImportResultsAsync(rows, ctx, ct); break;
                    }
                }
                if (dryRun) await tx.RollbackAsync(ct); else await tx.CommitAsync(ct);
            }
            catch (Exception ex) when (ex is LisException or DbUpdateException)
            {
                await tx.RollbackAsync(ct);
                status = "FAILED";
                ctx.Report.Add(new ReportRow("run", "", "ERROR", null, ex is LisException ? ex.Message : "Помилка запису в базу: " + (ex.InnerException?.Message ?? ex.Message)));
            }
        }
        _db.ChangeTracker.Clear();

        var applied = !dryRun && status == "DONE";
        var errorRows = ctx.Report.Where(r => r.Action == "ERROR").ToList();
        var kept = errorRows.Concat(ctx.Report.Where(r => r.Action != "ERROR").Take(Math.Max(0, KeptReportRows - errorRows.Count))).ToList();
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var totals = ctx.Totals.ToDictionary(t => t.Key, t => new { total = t.Value.Total, created = t.Value.Created, linked = t.Value.Linked, skipped = t.Value.Skipped, errors = t.Value.Errors });
        var run = new LabMigrationRun
        {
            Id = ctx.RunId, SourceSystem = Source, FileName = fileName, SourceSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content))).ToLowerInvariant(),
            Mode = dryRun ? MigrationModes.DryRun : MigrationModes.Apply, Status = status, StartedAt = started, FinishedAt = DateTime.UtcNow, InitiatedBy = _current.IsResolved ? _current.EmployeeId : null,
            TotalsJson = JsonSerializer.Serialize(totals, json), ReportJson = JsonSerializer.Serialize(kept, json)
        };
        _db.MigrationRuns.Add(run);
        _audit.Log(dryRun ? "TERRALAB_DRY_RUN" : "TERRALAB_APPLY", "lab_migration_run", run.Id, null, new { fileName, status, totals });
        await _db.SaveChangesAsync(ct);
        return Map(run, ctx.Report.Count > kept.Count);
    }

    // ------------------------------------------------------------------ допоміжне
    private static void Row(Context c, string entity, string key, string action, string? target = null, string? reason = null)
    {
        var t = c.Totals[entity];
        switch (action) { case "CREATE": t.Created++; break; case "LINK": t.Linked++; break; case "SKIP": t.Skipped++; break; case "ERROR": t.Errors++; break; }
        c.Report.Add(new ReportRow(entity, key, action, target, reason));
    }

    private void Remember(Context c, string entity, string sourceKey, string targetId)
    {
        c.Map[(entity, sourceKey)] = targetId;
        _db.MigrationMaps.Add(new LabMigrationMap { SourceSystem = Source, EntityType = entity, SourceKey = sourceKey, TargetId = targetId, RunId = c.RunId });
    }

    private static bool Mapped(Context c, string entity, string key, out string target) => c.Map.TryGetValue((entity, key), out target!);

    private static string KeyOf(JsonObject o, string? entityHint = null)
    {
        var id = S(o, "id") ?? S(o, "code");
        return id ?? throw new ValidationException("У рядку немає ідентифікатора (id) TerraLab");
    }

    private static string Limit(string s, int max) => s.Length <= max ? s : s[..max];

    /// <summary>Спільний цикл: помилка в рядку не зупиняє міграцію — потрапляє у звіт; збереження після кожної сутності.</summary>
    private async Task EachAsync(JsonArray rows, string entity, Context c, Func<JsonObject, string, Task> import, CancellationToken ct)
    {
        foreach (var node in rows)
        {
            var o = node as JsonObject;
            var key = o == null ? "?" : (S(o, "id") ?? S(o, "code") ?? "?");
            try
            {
                if (o == null) throw new ValidationException("Рядок має бути об'єктом");
                key = KeyOf(o);
                if (Mapped(c, entity, key, out var existing)) { Row(c, entity, key, "SKIP", existing, "Уже перенесено раніше"); continue; }
                await import(o, key);
            }
            catch (LisException ex)
            {
                Row(c, entity, key, "ERROR", null, ex.Message);
            }
        }
        await _db.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------------ довідники
    private async Task ImportBiomaterialsAsync(JsonArray rows, Context c, CancellationToken ct)
    {
        var existing = await _db.BiomaterialTypes.ToListAsync(ct);
        await EachAsync(rows, "biomaterials", c, async (o, key) =>
        {
            var name = S(o, "name") ?? throw new ValidationException("Не вказано назву біоматеріалу (name)");
            var code = Limit(S(o, "code") ?? "TL-B" + key, 64);
            var hit = existing.FirstOrDefault(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
            if (hit != null) { Remember(c, "biomaterials", key, hit.Id.ToString(CultureInfo.InvariantCulture)); Row(c, "biomaterials", key, "LINK", code, "Уже є в довіднику ЛІС із таким кодом"); return; }
            var e = new LabBiomaterialType { Id = await NextDictionaryId(c, "biomaterials", _db.BiomaterialTypes.Select(x => x.Id)),  Code = code, Name = Limit(name, 256) };
            _db.BiomaterialTypes.Add(e); existing.Add(e);
            c.PendingInts.Add((c, "biomaterials", key, e, code));
            return;
        }, ct);
        await FlushIntMapsAsync(c, ct);
    }

    private async Task ImportTubesAsync(JsonArray rows, Context c, CancellationToken ct)
    {
        var existing = await _db.TubeTypes.ToListAsync(ct);
        await EachAsync(rows, "tubes", c, async (o, key) =>
        {
            var name = S(o, "name") ?? S(o, "code") ?? throw new ValidationException("Не вказано назву пробірки (name)");
            var code = Limit("TL-T" + key, 64);
            var hit = existing.FirstOrDefault(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
            if (hit != null) { Remember(c, "tubes", key, hit.Id.ToString(CultureInfo.InvariantCulture)); Row(c, "tubes", key, "LINK", code, "Уже є в довіднику ЛІС із таким кодом"); return; }
            var purpose = S(o, "code");
            var e = new LabTubeType { Id = await NextDictionaryId(c, "tubes", _db.TubeTypes.Select(x => x.Id)),  Code = code, Name = Limit(purpose != null && purpose != name ? $"{purpose} ({name})" : name, 256), ColorCode = DelphiColor(S(o, "color")), VolumeMl = D(o, "volume") ?? 4.0 };
            _db.TubeTypes.Add(e); existing.Add(e);
            c.PendingInts.Add((c, "tubes", key, e, code));
            return;
        }, ct);
        await FlushIntMapsAsync(c, ct);
    }

    private async Task ImportMethodsAsync(JsonArray rows, Context c, CancellationToken ct)
    {
        var existing = await _db.MethodTypes.ToListAsync(ct);
        await EachAsync(rows, "methods", c, async (o, key) =>
        {
            var name = S(o, "name") ?? throw new ValidationException("Не вказано назву методики (name)");
            var code = Limit(S(o, "code") ?? "TL-M" + key, 64);
            var hit = existing.FirstOrDefault(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase) || x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (hit != null) { Remember(c, "methods", key, hit.Id.ToString(CultureInfo.InvariantCulture)); Row(c, "methods", key, "LINK", hit.Code, "Уже є в довіднику ЛІС"); return; }
            var e = new LabMethodType { Id = await NextDictionaryId(c, "methods", _db.MethodTypes.Select(x => x.Id)), Code = code, Name = Limit(name, 256) };
            _db.MethodTypes.Add(e); existing.Add(e);
            c.PendingInts.Add((c, "methods", key, e, code));
            return;
        }, ct);
        await FlushIntMapsAsync(c, ct);
    }

    private async Task ImportAnalyzerTypesAsync(JsonArray rows, Context c, CancellationToken ct)
    {
        var existing = await _db.AnalyzerTypes.ToListAsync(ct);
        var catalog = MedLink.LIS.Core.Protocols.AnalyzerProfileCatalog.Default;
        await EachAsync(rows, "analyzerTypes", c, async (o, key) =>
        {
            var code = Limit(S(o, "code") ?? throw new ValidationException("Не вказано код типу аналізатора (code)"), 64);
            var name = S(o, "name") ?? code;
            var hit = existing.FirstOrDefault(x => MedLink.LIS.Core.Protocols.AnalyzerProfileCatalog.NormalizeCode(x.Code) == MedLink.LIS.Core.Protocols.AnalyzerProfileCatalog.NormalizeCode(code));
            if (hit != null) { Remember(c, "analyzerTypes", key, hit.Id.ToString(CultureInfo.InvariantCulture)); Row(c, "analyzerTypes", key, "LINK", hit.Code, "Тип уже є в довіднику ЛІС"); return; }
            var profile = catalog.GetByCode(code);
            var e = new LabAnalyzerType { Id = await NextDictionaryId(c, "analyzerTypes", _db.AnalyzerTypes.Select(x => x.Id)),  Code = code, Name = Limit(name, 256), Manufacturer = profile?.Manufacturer, Category = profile?.Category ?? "OTHER", ExchType = Limit(profile?.ExchType ?? "ASTM", 16), OrderTemplate = profile?.OrderTemplate ?? "ASTM_GENERIC" };
            _db.AnalyzerTypes.Add(e); existing.Add(e);
            c.PendingInts.Add((c, "analyzerTypes", key, e, code + (profile == null ? " (профілю коннектора немає — див. «Парк приладів»)" : "")));
            return;
        }, ct);
        await FlushIntMapsAsync(c, ct);
    }

    /// <summary>Після SaveChanges відомі int-ідентифікатори нових записів довідників — зберігаємо відповідності й додаємо рядки звіту.</summary>
    /// <summary>
    /// Довідники біоматеріалів, пробірок, методик і типів аналізаторів у моделі Артема — спільні для інсталяції (IntEntity, без tenant_id),
    /// ключ — max(id)+1; лічильник тримаємо в межах запуску, бо нові рядки ще не збережені.
    /// </summary>
    private static async Task<int> NextDictionaryId(Context c, string key, IQueryable<int> ids)
    {
        if (!c.NextIds.TryGetValue(key, out var next)) next = (await ids.AnyAsync() ? await ids.MaxAsync() : 0) + 1;
        c.NextIds[key] = next + 1;
        return next;
    }

    private async Task FlushIntMapsAsync(Context c, CancellationToken ct)
    {
        foreach (var (_, entity, key, row, target) in c.PendingInts)
        {
            var id = row switch { LabBiomaterialType b => b.Id, LabTubeType t => t.Id, LabMethodType m => m.Id, LabAnalyzerType a => a.Id, _ => 0 };
            Remember(c, entity, key, id.ToString(CultureInfo.InvariantCulture));
            Row(c, entity, key, "CREATE", target);
        }
        c.PendingInts.Clear();
        await _db.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------------ показники
    private async Task ImportServicesAsync(JsonArray rows, Context c, CancellationToken ct)
    {
        var tests = await _db.Tests.ToListAsync(ct);
        var section = await _db.Sections.AsNoTracking().OrderBy(s => s.Code).FirstOrDefaultAsync(ct);
        var fallbackBio = await _db.BiomaterialTypes.AsNoTracking().OrderBy(b => b.Id).Select(b => (int?)b.Id).FirstOrDefaultAsync(ct);
        await EachAsync(rows, "services", c, (o, key) =>
        {
            var name = S(o, "name") ?? throw new ValidationException("Не вказано назву показника (name)");
            if (section == null) throw new ValidationException("У ЛІС немає жодної секції лабораторії: створіть секцію перед міграцією показників");
            var code = Limit((S(o, "code") ?? "TL-S" + key).ToUpperInvariant(), 64);
            var hit = tests.FirstOrDefault(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
            if (hit != null) { Remember(c, "services", key, hit.Code); c.TestCodeByService[key] = hit.Code; Row(c, "services", key, "LINK", hit.Code, "Показник із таким кодом уже є в ЛІС"); return Task.CompletedTask; }
            int bio = Mapped(c, "biomaterials", S(o, "biomaterialId") ?? "", out var b) && int.TryParse(b, out var bi) ? bi : fallbackBio ?? throw new ValidationException("У ЛІС немає жодного типу біоматеріалу: перенесіть довідник biomaterials або створіть тип вручну");
            int? tube = Mapped(c, "tubes", S(o, "tubeId") ?? "", out var t) && int.TryParse(t, out var ti) ? ti : null;
            int? method = Mapped(c, "methods", S(o, "methodId") ?? "", out var m) && int.TryParse(m, out var mi) ? mi : null;
            var unit = S(o, "unit") ?? "";
            var resultType = (S(o, "resultType") ?? "NUMERIC").ToUpperInvariant();
            if (resultType is not ("NUMERIC" or "TEXT" or "DROPDOWN" or "CALCULATED")) resultType = "NUMERIC";
            var e = new LabTestDefinition { Code = code, Name = Limit(name, 256), Unit = Limit(unit, 64), ResultType = resultType, Category = Limit(S(o, "category") ?? "BIOCHEM", 64), BiomaterialTypeId = bio, TubeTypeId = tube, MethodId = method, LabSectionId = section.Id, TurnaroundHours = I(o, "days") is { } d && d > 0 ? d * 24 : null };
            _db.Tests.Add(e); tests.Add(e);
            Remember(c, "services", key, code); c.TestCodeByService[key] = code;
            Row(c, "services", key, "CREATE", code);
            return Task.CompletedTask;
        }, ct);
        // відповідності послуг, що вже були перенесені раніше (повторний запуск): ключ послуги → код показника
        foreach (var kv in c.Map.Where(k => k.Key.Entity == "services")) c.TestCodeByService.TryAdd(kv.Key.Key, kv.Value);
    }

    // ------------------------------------------------------------------ контрагенти
    private async Task ImportPartnersAsync(JsonArray rows, Context c, CancellationToken ct)
    {
        var payers = await _db.Payers.ToListAsync(ct);
        await EachAsync(rows, "partners", c, (o, key) =>
        {
            var name = S(o, "name") ?? throw new ValidationException("Не вказано назву контрагента (name)");
            var edrpou = S(o, "edrpou");
            var code = Limit((S(o, "code") ?? "TL-P" + key).ToUpperInvariant(), 32);
            var hit = payers.FirstOrDefault(p => p.RecordState != RecordStates.Deleted && (p.Code.Equals(code, StringComparison.OrdinalIgnoreCase) || (edrpou != null && p.Edrpou == edrpou)));
            if (hit != null) { Remember(c, "partners", key, hit.Id); Row(c, "partners", key, "LINK", hit.Code, "Контрагент із таким кодом або ЄДРПОУ вже є"); return Task.CompletedTask; }
            var kind = (S(o, "kind") ?? PayerKinds.Enterprise).ToUpperInvariant();
            if (!new[] { "PATIENT", "INSURANCE", "ENTERPRISE", "CLINIC", "NSZU", "INTERNAL" }.Contains(kind)) kind = PayerKinds.Enterprise;
            var e = new LabPayer { Code = code, Name = Limit(name, 256), Kind = kind, OrganizationName = Limit(name, 256), Edrpou = edrpou == null ? null : Limit(edrpou, 16), Phone = S(o, "phone"), Email = S(o, "email"), ContactPerson = S(o, "contactPerson") };
            _db.Payers.Add(e); payers.Add(e);
            Remember(c, "partners", key, e.Id);
            Row(c, "partners", key, "CREATE", code);
            return Task.CompletedTask;
        }, ct);
    }

    // ------------------------------------------------------------------ пацієнти
    private async Task ImportPatientsAsync(JsonArray rows, Context c, CancellationToken ct)
    {
        await EachAsync(rows, "patients", c, async (o, key) =>
        {
            var last = S(o, "lastName") ?? throw new ValidationException("Не вказано прізвище (lastName)");
            var first = S(o, "firstName") ?? throw new ValidationException("Не вказано ім'я (firstName)");
            var middle = S(o, "middleName");
            var birth = Dt(o, "birthDate");
            var found = await _db.Patients.FirstOrDefaultAsync(p => p.LastName == last && p.Name == first && p.Birthday == birth && (middle == null || p.MiddleName == middle), ct);
            if (found != null)
            {
                Remember(c, "patients", key, found.Id);
                Row(c, "patients", key, "LINK", found.Id, "Пацієнт із такими ПІБ і датою народження вже є в ЛІС");
                return;
            }
            var sex = (S(o, "gender") ?? "").ToUpperInvariant() switch { "M" or "MALE" or "Ч" => "male", "F" or "FEMALE" or "Ж" => "female", _ => "unknown" };
            var e = new OrdPatient { LastName = Limit(last, 100), Name = Limit(first, 100), MiddleName = middle == null ? null : Limit(middle, 100), Birthday = birth, Sex = sex, Phone = S(o, "phone") };
            e.Caption = CmnPerson.BuildCaption(e.LastName, e.Name, e.MiddleName);
            e.Identifiers.Add(new OrdPatientIdentifier { PatientId = e.Id, System = "TERRALAB", Value = Limit(key, 256) });
            _db.Patients.Add(e);
            Remember(c, "patients", key, e.Id);
            Row(c, "patients", key, "CREATE", e.Id);
        }, ct);
    }

    // ------------------------------------------------------------------ історичні результати
    private async Task ImportResultsAsync(JsonArray rows, Context c, CancellationToken ct)
    {
        var testByCode = await _db.Tests.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t, StringComparer.OrdinalIgnoreCase, ct);
        var department = await _db.Divisions.AsNoTracking().Where(d => d.Type == DivisionTypes.Laboratory).OrderBy(d => d.Code).Select(d => d.Id).FirstOrDefaultAsync(ct);
        var orderByKey = new Dictionary<string, LabOrder>();
        var usedNumbers = new HashSet<string>(await _db.Orders.IgnoreQueryFilters().AsNoTracking().Where(o => o.OrderNumber.StartsWith("TL-")).Select(o => o.OrderNumber).ToListAsync(ct));
        var order = 0;
        await EachAsync(rows, "results", c, async (o, key) =>
        {
            var patientKey = S(o, "patientId") ?? throw new ValidationException("Не вказано пацієнта (patientId)");
            if (!Mapped(c, "patients", patientKey, out var patientId)) throw new ValidationException($"Пацієнта {patientKey} немає серед перенесених: додайте його до розділу patients");
            var serviceKey = S(o, "serviceId");
            var testCode = S(o, "serviceCode") ?? (serviceKey != null && c.TestCodeByService.TryGetValue(serviceKey, out var tc) ? tc : null) ?? throw new ValidationException("Не вказано показник (serviceId або serviceCode)");
            if (!testByCode.TryGetValue(testCode, out var test))
                throw new ValidationException($"Показника «{testCode}» немає в ЛІС: перенесіть розділ services");
            var value = S(o, "value") ?? throw new ValidationException("Не вказано значення (value)");
            var takenAt = Dt(o, "takenAt") ?? Dt(o, "resultAt") ?? throw new ValidationException("Не вказано дату (takenAt або resultAt)");
            var resultAt = Dt(o, "resultAt") ?? takenAt;
            var barcode = S(o, "barcode");
            var orderKey = $"{patientKey}:{barcode ?? takenAt.ToString("yyyyMMdd")}";
            if (!orderByKey.TryGetValue(orderKey, out var ord))
            {
                string? existingOrderId = Mapped(c, "orders", orderKey, out var oid) ? oid : null;
                if (existingOrderId != null) ord = await _db.Orders.FirstOrDefaultAsync(x => x.Id == existingOrderId, ct) ?? throw new ValidationException("Замовлення, перенесене раніше, не знайдено");
                else
                {
                    var number = Limit("TL-" + (barcode ?? patientKey + "-" + takenAt.ToString("yyyyMMdd")), 32);
                    while (!usedNumbers.Add(number) || await _db.Orders.IgnoreQueryFilters().AnyAsync(x => x.OrderNumber == number, ct)) number = Limit("TL-" + (barcode ?? patientKey) + "-" + (++order), 32);
                    ord = new LabOrder
                    {
                        OrderNumber = number, PatientId = patientId, DepartmentId = string.IsNullOrEmpty(department) ? null : department, OrderDatetime = takenAt,
                        Status = OrderStatuses.Released, CompletedAt = resultAt, ReleasedAt = resultAt, PublishedAt = resultAt,
                        ClinicalNotes = "Перенесено з LIS TerraLab", PayerId = Mapped(c, "partners", S(o, "partnerId") ?? "", out var pid) ? pid : null
                    };
                    _db.Orders.Add(ord);
                    Remember(c, "orders", orderKey, ord.Id);
                }
                orderByKey[orderKey] = ord;
            }
            var orderTest = new LabOrderTest { OrderId = ord.Id, TestId = test!.Id, TestCode = test.Code, TestName = test.Name, Status = OrderTestStatuses.Verified, ReleasedAt = resultAt };
            _db.OrderTests.Add(orderTest);
            var numeric = double.TryParse(value.Replace(',', '.').TrimStart('<', '>'), NumberStyles.Float, CultureInfo.InvariantCulture, out var nv) && !value.StartsWith('<') && !value.StartsWith('>') ? nv : (double?)null;
            var low = D(o, "normLow"); var high = D(o, "normHigh");
            var flag = (S(o, "flag") ?? "").ToUpperInvariant() switch { "H" or "HIGH" => "HIGH", "L" or "LOW" => "LOW", "HH" or "CRIT_HIGH" => "CRIT_HIGH", "LL" or "CRIT_LOW" => "CRIT_LOW", "N" or "NORMAL" => "NORMAL", "A" or "ABNORMAL" => "ABNORMAL", _ => "NONE" };
            if (flag == "NONE" && numeric != null) flag = low != null && numeric < low ? "LOW" : high != null && numeric > high ? "HIGH" : low != null || high != null ? "NORMAL" : "NONE";
            _db.Results.Add(new LabTestResult
            {
                OrderTestId = orderTest.Id, NumericValue = numeric, StringValue = Limit(value, 512), Unit = Limit(S(o, "unit") ?? test.Unit ?? "", 64), NormLow = low, NormHigh = high, Flag = flag,
                ReferenceDisplay = low != null && high != null ? $"{low.Value.ToString(CultureInfo.InvariantCulture)} – {high.Value.ToString(CultureInfo.InvariantCulture)}" : (S(o, "reference") ?? ""),
                VerifiedAt = resultAt, EnteredAt = resultAt, MeasuredAt = takenAt, VerificationComment = "Перенесено з LIS TerraLab"
            });
            Remember(c, "results", key, orderTest.Id);
            Row(c, "results", key, "CREATE", ord.OrderNumber);
        }, ct);
    }

    // ------------------------------------------------------------------ запуски
    private static object Map(LabMigrationRun r, bool truncated = false) => new
    {
        id = r.Id, sourceSystem = r.SourceSystem, fileName = r.FileName, sourceSha256 = r.SourceSha256, mode = r.Mode, status = r.Status,
        startedAt = r.StartedAt, finishedAt = r.FinishedAt, initiatedBy = r.InitiatedBy,
        totals = JsonNode.Parse(r.TotalsJson), report = JsonNode.Parse(r.ReportJson), reportTruncated = truncated,
        applied = r.Mode == MigrationModes.Apply && r.Status == "DONE"
    };

    public async Task<object> ListAsync(CancellationToken ct = default)
    {
        var rows = await _db.MigrationRuns.AsNoTracking().OrderByDescending(r => r.StartedAt).Take(100).ToListAsync(ct);
        return new { items = rows.Select(r => new { id = r.Id, fileName = r.FileName, mode = r.Mode, status = r.Status, startedAt = r.StartedAt, finishedAt = r.FinishedAt, totals = JsonNode.Parse(r.TotalsJson) }).ToList() };
    }

    public async Task<object> GetAsync(string id, CancellationToken ct = default) =>
        Map(await _db.MigrationRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw NotFoundException.For("Запуск міграції", id));
}
