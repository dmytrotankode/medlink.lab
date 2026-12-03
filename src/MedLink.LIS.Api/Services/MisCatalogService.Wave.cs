// ТЗ 21.3–21.5, 21.8, 23.2 (потік mis): синхронізація словника інтервенцій з каталогу MedLink (FR-MIS-002…006), підказка й перевірки
// співставлення (FR-MIS-013, 015), звіт покриття з CSV (FR-MIS-016), задачі «Співставити інтервенцію» (FR-MIS-023),
// подія CATALOG_CHANGED (FR-SVA-011) і вікно «Показники послуги» з живим підсумком (FR-MIS-030…034).
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class SelectionPreviewRequest
{
    public string InterventionCode { get; set; } = "";
    /// <summary>Обрані лікарем показники; порожньо — «типовий набір» (обов'язкові + типові).</summary>
    public List<string> Indicators { get; set; } = new();
}

public sealed class ProposalDecision
{
    /// <summary>Режим вибору показників для створюваного співставлення (типово SELECTABLE).</summary>
    public string? Mode { get; set; }
    public string? Note { get; set; }
}

public sealed partial class MisCatalogService
{
    /// <summary>Префікс демо-кодів (FR-MIS-002): синхронізація їх не деактивує — вони не походять із каталогу MedLink.</summary>
    public const string DemoPrefix = "DEMO-";

    private static readonly SemaphoreSlim SyncGate = new(1, 1);

    // ------------------------------------------------------------------ синхронізація словника (FR-MIS-002…006)
    /// <summary>Категорії інтервенцій, що потрапляють у ЛІС (FR-MIS-004): lab_settings.intervention_categories, через кому.</summary>
    public static List<string> Categories(LabSettings settings) =>
        (settings.InterventionCategories ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(c => c.Trim()).Where(c => c != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Каталог послуг МІС недоступний: синхронізацію не виконано, спроба записана в lab_ehealth_exchange_log (HTTP 503).</summary>
    public sealed record InterventionSyncFailure(string Error, string ExchangeLogId);

    /// <summary>Оновлення словника з каталогу послуг MedLink (кнопка «Оновити зі словника»; право — на дії контролера).</summary>
    public Task<object> SyncAsync() => SyncCoreAsync("MANUAL");

    /// <summary>
    /// Синхронізація (вручну або за розкладом lab_settings.intervention_sync_cron): нові коди — «Не співставлено», зміни назви/категорії — оновлюються,
    /// відсутні в каталозі — is_active=false (лишаються в наявних замовленнях і співставленнях). Кожен прохід — запис у lab_ehealth_exchange_log і аудит.
    /// </summary>
    public async Task<object> SyncCoreAsync(string trigger)
    {
        await SyncGate.WaitAsync();
        try
        {
            var settings = await _db.Settings.AsNoTracking().FirstOrDefaultAsync() ?? new LabSettings();
            var categories = Categories(settings);
            var now = DateTime.UtcNow;
            var sw = Stopwatch.StartNew();
            InterventionSourceBatch batch;
            try { batch = await _source.ReadAsync(_db, categories); }
            catch (Exception ex) when (ex is Npgsql.NpgsqlException or InvalidOperationException or TimeoutException)
            {
                // Без винятку: запис журналу обміну має зберегтися (виняток відкотив би транзакцію запиту)
                var failed = new LabEhealthExchangeLog
                {
                    Mode = "SYNC", Method = "SYNC", Url = "ehe_service_catalog_service", StatusCode = 503, DurationMs = (int)sw.ElapsedMilliseconds, At = now,
                    RequestJson = JsonSerializer.Serialize(new { trigger, categories }, JsonDefaults.Options), ResponseJson = JsonSerializer.Serialize(new { error = ex.Message }, JsonDefaults.Options)
                };
                _db.EhealthExchangeLog.Add(failed);
                _audit.Log("INTERVENTIONS_SYNC_FAILED", "lab_ehealth_intervention", null, null, new { trigger, error = ex.Message });
                await _db.SaveChangesAsync();
                return new InterventionSyncFailure($"Не вдалося прочитати каталог послуг MedLink: {ex.Message}", failed.Id);
            }
            var allowed = categories.Select(c => c.ToLowerInvariant()).ToHashSet();
            var rows = batch.Rows.Where(r => allowed.Count == 0 || (r.CategoryCode != null && allowed.Contains(r.CategoryCode.ToLowerInvariant())))
                .GroupBy(r => r.Code, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
            var version = batch.Source.ToLowerInvariant() + "-" + now.ToString("yyyyMMddHHmm");
            var existing = await _db.Interventions.ToListAsync();
            var byCode = existing.GroupBy(i => i.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            int added = 0, updated = 0, deactivated = 0, reactivated = 0;
            foreach (var r in rows)
            {
                var name = r.Name.Length > 512 ? r.Name[..512] : r.Name;
                var category = (r.CategoryCode ?? categories.FirstOrDefault() ?? "laboratory_procedure");
                if (!byCode.TryGetValue(r.Code, out var iv))
                {
                    iv = new LabEhealthIntervention { Code = r.Code, Name = name, Category = category, ServiceGroup = r.GroupCode, IsActive = r.IsActive, SourceVersion = version, SyncedOn = now };
                    _db.Interventions.Add(iv);
                    byCode[r.Code] = iv;
                    added++;
                    continue;
                }
                var changed = iv.Name != name || iv.Category != category || (r.GroupCode != null && iv.ServiceGroup != r.GroupCode) || iv.IsActive != r.IsActive;
                if (!iv.IsActive && r.IsActive) reactivated++;
                if (iv.IsActive && !r.IsActive) deactivated++;
                iv.Name = name; iv.Category = category; if (r.GroupCode != null) iv.ServiceGroup = r.GroupCode; iv.IsActive = r.IsActive;
                iv.SourceVersion = version; iv.SyncedOn = now;
                if (changed) updated++;
            }
            var present = rows.Select(r => r.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // S1: порожня відповідь каталогу (немає послуг категорій організації) — це не «усі послуги зникли»: словник не деактивується,
            // інакше нічна синхронізація за розкладом вимикала б увесь словник і каталог МІС організації ставав порожнім
            var emptySource = rows.Count == 0;
            if (!emptySource)
                foreach (var iv in existing.Where(i => i.IsActive && !present.Contains(i.Code) && !i.Code.StartsWith(DemoPrefix, StringComparison.OrdinalIgnoreCase)))
                {
                    iv.IsActive = false; iv.SyncedOn = now;
                    deactivated++;
                }
            sw.Stop();
            var summary = new { total = rows.Count, added, updated, deactivated, reactivated, emptySource };
            var log = new LabEhealthExchangeLog
            {
                Mode = "SYNC", Method = "SYNC", Url = batch.Location.Length > 512 ? batch.Location[..512] : batch.Location, StatusCode = 200, DurationMs = (int)sw.ElapsedMilliseconds, At = now,
                RequestJson = JsonSerializer.Serialize(new { trigger, source = batch.Source, categories }, JsonDefaults.Options),
                ResponseJson = JsonSerializer.Serialize(summary, JsonDefaults.Options)
            };
            _db.EhealthExchangeLog.Add(log);
            _audit.Log("INTERVENTIONS_SYNC", "lab_ehealth_intervention", null, null, new { trigger, source = batch.Source, categories, summary.total, added, updated, deactivated, reactivated, emptySource });
            await _db.SaveChangesAsync();
            await RecomputeReadinessAsync();
            return new { synced = rows.Count, added, created = added, updated, deactivated, reactivated, emptySource, at = now, source = batch.Source, location = batch.Location, categories, sourceVersion = version, exchangeLogId = log.Id };
        }
        finally { SyncGate.Release(); }
    }

    /// <summary>Остання успішна синхронізація організації (для розкладу).</summary>
    public async Task<DateTime?> LastSyncAsync() =>
        await _db.EhealthExchangeLog.AsNoTracking().Where(l => l.Method == "SYNC" && l.StatusCode == 200).OrderByDescending(l => l.At).Select(l => (DateTime?)l.At).FirstOrDefaultAsync();

    // ------------------------------------------------------------------ пошук е-направлення (FR-MIS-020)
    /// <summary>
    /// Інтервенції е-направлення для пошуку (`GET referrals/ehealth/lookup`): код інтервенції (код послуги НК 025 у направленні), послуга ЛІС зі
    /// співставлення, готовність (21.4) і показники; показники, обрані лікарем, — з позицій замовлень, створених МІС за цим е-направленням.
    /// </summary>
    public async Task<List<object>> LookupInterventionsAsync(string? serviceCode, string? serviceName, string? ehealthReferralId)
    {
        var result = new List<object>();
        if (string.IsNullOrWhiteSpace(serviceCode)) return result;
        var code = serviceCode.Trim();
        var iv = await _db.Interventions.AsNoTracking().FirstOrDefaultAsync(i => i.Code == code);
        var map = iv == null ? null : await _db.InterventionMaps.AsNoTracking().Include(m => m.Profile).Include(m => m.Tests)
            .FirstOrDefaultAsync(m => m.InterventionId == iv.Id && m.IsActive);
        var doctor = new List<string>();
        if (ehealthReferralId != null)
        {
            var items = await _db.OrderItems.AsNoTracking().Where(i => i.Order!.EhealthReferralId == ehealthReferralId && i.Status != "CANCELLED" && i.InterventionCode == code)
                .Select(i => i.Id).ToListAsync();
            doctor = await _db.OrderItemIndicators.AsNoTracking().Where(x => items.Contains(x.ItemId) && x.IsSelected && x.SelectedBy == SelectionSources.ReferringDoctor)
                .Select(x => x.TestCode).Distinct().ToListAsync();
        }
        if (map == null)
        {
            result.Add(new
            {
                interventionCode = code, interventionName = iv?.Name ?? serviceName, inDictionary = iv != null, interventionActive = iv?.IsActive ?? false,
                readiness = Readiness.Unmapped, readinessName = "Не співставлено", profileId = (string?)null, profileCode = (string?)null, profileName = (string?)null,
                mode = (string?)null, indicators = new List<object>(), doctorSelected = doctor
            });
            return result;
        }
        var s = await _routing.SnapshotAsync();
        var ind = await IndicatorsAsync(map);
        var readiness = ComputeReadiness(map, ind, s);
        result.Add(new
        {
            interventionCode = code, interventionName = iv!.Name, inDictionary = true, interventionActive = iv.IsActive,
            readiness, readinessName = Readiness.Label(readiness), profileId = map.ProfileId, profileCode = map.Profile?.Code, profileName = map.Profile?.Name,
            mode = map.IndicatorSelectionMode,
            indicators = ind.Select(i => (object)new { code = i.Test.Code, name = i.Test.Name, isRequired = i.IsRequired, isDefault = i.IsDefault, doctorSelected = doctor.Contains(i.Test.Code) }).ToList(),
            doctorSelected = doctor
        });
        return result;
    }

    // ------------------------------------------------------------------ подія CATALOG_CHANGED (FR-SVA-011)
    /// <summary>Порівнює версію каталогу з останньою опублікованою подією CATALOG_CHANGED; змінилась — нова подія для МІС (МІС перечитує каталог).</summary>
    public async Task<bool> PublishCatalogVersionAsync()
    {
        var (_, version) = await CatalogAsync();
        var lastPayload = await _db.MisEvents.AsNoTracking().Where(e => e.Event == MisEvents.CatalogChanged).OrderByDescending(e => e.At).Select(e => e.Payload).FirstOrDefaultAsync();
        string? previous = null;
        if (lastPayload != null)
            try { using var doc = JsonDocument.Parse(lastPayload); if (doc.RootElement.TryGetProperty("catalogVersion", out var v)) previous = v.GetString(); }
            catch (JsonException) { }
        if (previous == version) return false;
        _db.MisEvents.Add(new LabMisEventLog { Event = MisEvents.CatalogChanged, Payload = JsonSerializer.Serialize(new { catalogVersion = version, previousVersion = previous }, JsonDefaults.Options) });
        await _db.SaveChangesAsync();
        return true;
    }

    // ------------------------------------------------------------------ перевірки співставлення (FR-MIS-015)
    private async Task<List<string>> MapWarningsAsync(LabInterventionMap map, IReadOnlyList<ServiceIndicator> indicators, RoutingService.Snapshot s)
    {
        var warnings = new List<string>();
        if (map.IsPathology) return warnings;
        if (map.ProfileId != null)
        {
            var profile = await _db.Profiles.AsNoTracking().Include(p => p.Items).ThenInclude(i => i.Test).FirstAsync(p => p.Id == map.ProfileId);
            if (!profile.IsActive) warnings.Add($"Послуга ЛІС {profile.Code} неактивна — призначення за інтервенцією неможливі, доки її не активовано");
            var missing = profile.Items.Where(i => i.IsRequired && (i.Test == null || !i.Test.IsActive)).Select(i => i.Test?.Code ?? i.TestId).ToList();
            if (missing.Count > 0) warnings.Add($"Обов'язкові показники послуги відсутні або неактивні: {string.Join(", ", missing)}");
        }
        var uncovered = indicators.Where(i => RoutingService.Candidates(s, i.Test.Code, map.ProfileId).Count == 0 && !s.SendOutTests.Contains(i.Test.Code)).Select(i => i.Test.Code).ToList();
        if (indicators.Count > 0 && uncovered.Count == indicators.Count)
            warnings.Add("Жоден показник не виконує прилад і немає маршруту send-out — готовність «Немає обладнання» (розд. 21.5, 20.3.3)");
        else if (uncovered.Count > 0)
            warnings.Add($"Без обладнання й маршруту send-out: {string.Join(", ", uncovered)} — готовність «Частково»");
        return warnings;
    }

    // ------------------------------------------------------------------ підказка співставлення (FR-MIS-013)
    /// <summary>Пропозиції послуги ЛІС: код НК 025:2021 (каталог послуг профілю або код профілю), LOINC показника, подібність назви. Нічого не зберігає.</summary>
    public async Task<object> SuggestAsync(string interventionId)
    {
        var iv = await _db.Interventions.AsNoTracking().FirstOrDefaultAsync(i => i.Id == interventionId || i.Code == interventionId) ?? throw NotFoundException.For("Інтервенція", interventionId);
        static HashSet<string> Words(string s) => s.ToLowerInvariant().Split(new[] { ' ', '(', ')', ',', ';', '.', '-', '/' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 3).Select(w => w.Length > 6 ? w[..6] : w).ToHashSet();
        var target = Words(iv.Name);
        var profiles = await _db.Profiles.AsNoTracking().Include(p => p.EhealthService).Include(p => p.Items).ThenInclude(i => i.Test).Where(p => p.IsActive).ToListAsync();
        var loincTests = await _db.Tests.AsNoTracking().Where(t => t.IsActive && t.LoincCode != null && t.LoincCode != "").ToListAsync();
        var matchedLoinc = loincTests.Where(t => string.Equals(t.LoincCode, iv.Code, StringComparison.OrdinalIgnoreCase) || iv.Name.Contains(t.LoincCode!, StringComparison.OrdinalIgnoreCase)).ToList();
        var rows = new List<(LabTestProfile P, int Score, List<string> Reasons)>();
        foreach (var p in profiles)
        {
            var score = 0; var reasons = new List<string>();
            if (string.Equals(p.EhealthService?.Code, iv.Code, StringComparison.OrdinalIgnoreCase) || string.Equals(p.Code, iv.Code, StringComparison.OrdinalIgnoreCase))
            { score += 100; reasons.Add($"код НК 025:2021 {iv.Code}"); }
            var loinc = p.Items.Where(i => i.Test != null && matchedLoinc.Any(t => t.Id == i.TestId)).Select(i => i.Test!.LoincCode!).Distinct().ToList();
            if (loinc.Count > 0) { score += 60; reasons.Add("LOINC " + string.Join(", ", loinc)); }
            var words = Words(p.Name).Intersect(target).Count();
            if (words > 0) { score += 10 * words; reasons.Add($"подібність назви ({words} сл.)"); }
            if (score > 0) rows.Add((p, score, reasons));
        }
        var result = rows.OrderByDescending(r => r.Score).ThenBy(r => r.P.Code).Take(5)
            .Select(r => (object)new { kind = "PROFILE", r.P.Id, r.P.Code, r.P.Name, score = r.Score, reasons = r.Reasons, testIds = Array.Empty<string>() }).ToList();
        // Набір показників за LOINC без профілю (FR-MIS-010: 1 інтервенція → кілька окремих показників)
        if (matchedLoinc.Count > 0 && !rows.Any(r => r.Reasons.Any(x => x.StartsWith("LOINC"))))
            result.Add(new { kind = "TESTS", Id = (string?)null, Code = string.Join("+", matchedLoinc.Select(t => t.Code)), Name = string.Join(", ", matchedLoinc.Select(t => t.Name)), score = 60,
                reasons = new List<string> { "LOINC " + string.Join(", ", matchedLoinc.Select(t => t.LoincCode)) }, testIds = matchedLoinc.Select(t => t.Id).ToArray() });
        return result;
    }

    // ------------------------------------------------------------------ звіт покриття (FR-MIS-016, T-421)
    public async Task<object> CoverageAsync()
    {
        var ivs = await _db.Interventions.AsNoTracking().Where(i => i.RecordState != RecordStates.Deleted).ToListAsync();
        var maps = await _db.InterventionMaps.AsNoTracking().Include(m => m.Profile).Where(m => m.IsActive).ToListAsync();
        var rows = ivs.Select(i =>
        {
            var m = maps.FirstOrDefault(x => x.InterventionId == i.Id);
            return new { i.Code, i.Name, i.IsActive, readiness = m?.Readiness ?? Readiness.Unmapped, profileCode = m?.Profile?.Code, profileName = m?.Profile?.Name };
        }).ToList();
        // Прилади без жодної інтервенції: жоден активний показник приладу не входить до складу співставлених послуг
        var mapCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in maps.Where(m => !m.IsPathology)) foreach (var i in await IndicatorsAsync(m)) mapCodes.Add(i.Test.Code);
        var analyzers = await _db.Analyzers.AsNoTracking().Include(a => a.ParameterMap)
            .Where(a => a.IsActive && a.RecordState != RecordStates.Deleted && a.ServiceStatus != AnalyzerServiceStatuses.Retired).OrderBy(a => a.Name).ToListAsync();
        var idle = analyzers.Where(a => !a.ParameterMap.Any(p => p.IsEnabled && mapCodes.Contains(p.TestCode)))
            .Select(a => new { a.Id, a.Code, a.Name, a.Kind, parameters = a.ParameterMap.Count(p => p.IsEnabled) }).ToList();
        return new
        {
            total = rows.Count,
            byReadiness = rows.GroupBy(r => r.readiness).ToDictionary(g => g.Key, g => g.Count()),
            problems = rows.Where(r => r.readiness != Readiness.Ready).OrderBy(r => r.readiness).ThenBy(r => r.Code),
            unmapped = rows.Where(r => r.readiness == Readiness.Unmapped && r.IsActive).OrderBy(r => r.Code).Select(r => new { r.Code, r.Name }),
            noEquipment = rows.Where(r => r.readiness == Readiness.NoEquipment).OrderBy(r => r.Code).Select(r => new { r.Code, r.Name, r.profileCode }),
            partial = rows.Where(r => r.readiness == Readiness.Partial).OrderBy(r => r.Code).Select(r => new { r.Code, r.Name, r.profileCode }),
            analyzersWithoutInterventions = idle
        };
    }

    /// <summary>CSV звіту покриття (FR-MIS-016): розділ; код; назва; деталі.</summary>
    public async Task<string> CoverageCsvAsync()
    {
        var c = JsonSerializer.SerializeToElement(await CoverageAsync(), JsonDefaults.Options);
        static string Q(string? v) => (v ?? "").Replace(';', ',').Replace('\n', ' ');
        var sb = new StringBuilder("section;code;name;detail\n");
        foreach (var r in c.GetProperty("unmapped").EnumerateArray()) sb.Append($"Не співставлено;{Q(r.GetProperty("code").GetString())};{Q(r.GetProperty("name").GetString())};\n");
        foreach (var r in c.GetProperty("noEquipment").EnumerateArray()) sb.Append($"Немає обладнання;{Q(r.GetProperty("code").GetString())};{Q(r.GetProperty("name").GetString())};{Q(r.GetProperty("profileCode").GetString())}\n");
        foreach (var r in c.GetProperty("partial").EnumerateArray()) sb.Append($"Частково;{Q(r.GetProperty("code").GetString())};{Q(r.GetProperty("name").GetString())};{Q(r.GetProperty("profileCode").GetString())}\n");
        foreach (var r in c.GetProperty("analyzersWithoutInterventions").EnumerateArray()) sb.Append($"Прилад без інтервенції;{Q(r.GetProperty("code").GetString())};{Q(r.GetProperty("name").GetString())};показників: {r.GetProperty("parameters").GetInt32()}\n");
        return sb.ToString();
    }

    // ------------------------------------------------------------------ задачі «Співставити інтервенцію» (FR-MIS-023)
    public async Task<object> ProposalsAsync(string? status)
    {
        var q = _db.InterventionMapProposals.AsNoTracking().Include(p => p.Profile).AsQueryable();
        var st = string.IsNullOrWhiteSpace(status) ? MapProposalStatuses.Open : status.Trim().ToUpperInvariant();
        if (st != "ALL") q = q.Where(p => p.Status == st);
        var rows = await q.OrderByDescending(p => p.ProposedAt).Take(500).ToListAsync();
        var orders = rows.Where(r => r.OrderId != null).Select(r => r.OrderId!).Distinct().ToList();
        var numbers = await _db.Orders.AsNoTracking().Where(o => orders.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.OrderNumber);
        return new
        {
            total = rows.Count, open = rows.Count(r => r.Status == MapProposalStatuses.Open),
            items = rows.Select(p => new
            {
                p.Id, p.InterventionId, p.InterventionCode, p.InterventionName, p.ProfileId, profileCode = p.Profile?.Code, profileName = p.Profile?.Name,
                testCodes = p.TestCodesJson == null ? new List<string>() : JsonSerializer.Deserialize<List<string>>(p.TestCodesJson) ?? new(),
                p.OrderId, orderNumber = p.OrderId == null ? null : numbers.GetValueOrDefault(p.OrderId), p.OrderItemId, p.ProposedById, p.ProposedAt,
                p.Status, statusLabel = MapProposalStatuses.Label(p.Status), p.ResolvedById, p.ResolvedAt, p.MapId, p.ResolutionNote, assignee = LabRoles.Admin
            })
        };
    }

    /// <summary>LAB_ADMIN приймає пропозицію: створюється співставлення з обраною реєстратором послугою; решта задач цієї інтервенції закриваються.</summary>
    public async Task<object> AcceptProposalAsync(string id, ProposalDecision decision)
    {
        var p = await _db.InterventionMapProposals.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Пропозиція співставлення", id);
        if (p.Status != MapProposalStatuses.Open) throw new ConflictException($"Пропозицію вже розглянуто ({MapProposalStatuses.Label(p.Status)})");
        if (p.ProfileId == null) throw new ConflictException("Реєстратор ще не обрав послугу — співставте інтервенцію вручну на сторінці «Послуги ЄСОЗ та аналізатори»");
        var iv = await _db.Interventions.AsNoTracking().FirstOrDefaultAsync(i => i.Code == p.InterventionCode)
                 ?? throw new ConflictException($"Інтервенції {p.InterventionCode} немає у словнику — спершу оновіть словник з каталогу МІС");
        if (decision.Mode != null && !SelectionModes.All.Contains(decision.Mode)) throw ValidationException.Field("mode", $"Режим: {string.Join(", ", SelectionModes.All)}");
        p.ResolutionNote = decision.Note;
        var res = await SaveMapAsync(null, new InterventionMapRequest { InterventionId = iv.Id, ProfileId = p.ProfileId, IndicatorSelectionMode = decision.Mode ?? SelectionModes.Selectable, Note = decision.Note ?? "Прийнято з пропозиції реєстратора" });
        return res;
    }

    public async Task<object> RejectProposalAsync(string id, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину відхилення пропозиції");
        var p = await _db.InterventionMapProposals.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Пропозиція співставлення", id);
        if (p.Status != MapProposalStatuses.Open) throw new ConflictException($"Пропозицію вже розглянуто ({MapProposalStatuses.Label(p.Status)})");
        p.Status = MapProposalStatuses.Rejected; p.ResolvedAt = DateTime.UtcNow; p.ResolvedById = _db.CurrentUserId; p.ResolutionNote = reason.Trim();
        _audit.Log("MAP_PROPOSAL_REJECT", "lab_intervention_map_proposal", p.Id, null, new { p.InterventionCode, reason });
        await _db.SaveChangesAsync();
        return new { p.Id, p.Status, statusLabel = MapProposalStatuses.Label(p.Status), p.ResolutionNote };
    }

    /// <summary>Після збереження співставлення інтервенції її відкриті задачі закриваються як виконані.</summary>
    private async Task ResolveProposalsAsync(string interventionId, string mapId)
    {
        var code = await _db.Interventions.AsNoTracking().Where(i => i.Id == interventionId).Select(i => i.Code).FirstOrDefaultAsync();
        var open = await _db.InterventionMapProposals.Where(p => p.Status == MapProposalStatuses.Open && (p.InterventionId == interventionId || p.InterventionCode == code)).ToListAsync();
        if (open.Count == 0) return;
        var now = DateTime.UtcNow;
        foreach (var p in open) { p.Status = MapProposalStatuses.Accepted; p.ResolvedAt = now; p.ResolvedById = _db.CurrentUserId; p.MapId = mapId; }
        _audit.Log("MAP_PROPOSAL_RESOLVE", "lab_intervention_map_proposal", null, null, new { code, mapId, count = open.Count });
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ вікно «Показники послуги» (FR-MIS-030…034)
    /// <summary>Складові розрахункового показника в межах послуги (FR-MIS-032).</summary>
    public static List<string> DependsOn(ServiceIndicator i, IReadOnlyList<ServiceIndicator> all) =>
        string.IsNullOrWhiteSpace(i.Test.Formula) ? new List<string>()
            : all.Where(x => x.Test.Code != i.Test.Code && System.Text.RegularExpressions.Regex.IsMatch(i.Test.Formula!, $@"\b{System.Text.RegularExpressions.Regex.Escape(x.Test.Code)}\b")).Select(x => x.Test.Code).ToList();

    /// <summary>
    /// Перелік показників послуги з ознаками (обов'язковий — замок, типовий — за замовчуванням, складові розрахункових) і живий підсумок вибору:
    /// кількість, пробірки (планувальник розд. 20.1 лише для обраних), орієнтовна вартість за правилом FR-MIS-034, підготовка (натще).
    /// Помилки вибору (мінімум, обов'язкові, невідомі) повертаються в errors, а не винятком — вікно показує їх лікарю.
    /// </summary>
    public async Task<object> SelectionPreviewAsync(SelectionPreviewRequest req)
    {
        var code = req.InterventionCode?.Trim() ?? "";
        var iv = await _db.Interventions.AsNoTracking().FirstOrDefaultAsync(i => i.Code == code) ?? throw NotFoundException.For("Інтервенція", code);
        var map = await _db.InterventionMaps.AsNoTracking().Include(m => m.Profile).FirstOrDefaultAsync(m => m.InterventionId == iv.Id && m.IsActive && !m.IsPathology)
                  ?? throw new LisException(422, "Інтервенцію не співставлено", $"{code}: інтервенцію ЕСОЗ не співставлено з послугою ЛІС") { Code = "intervention-unmapped" };
        var defs = await IndicatorsAsync(map);
        var requested = req.Indicators.Count == 0 ? defs.Where(d => d.IsDefault || d.IsRequired).Select(d => d.Test.Code).ToList() : req.Indicators;
        var errors = new List<object>();
        List<ServiceIndicator> selected; List<string> auto;
        try { (selected, auto) = MisReferralService.Validate(map, defs, requested, code); }
        catch (LisException ex) when (ex.Code != null)
        {
            errors.Add(new { code = ex.Code, message = ex.Message });
            var known = requested.Select(c => c.Trim().ToUpperInvariant()).ToHashSet();
            selected = defs.Where(d => known.Contains(d.Test.Code.ToUpperInvariant())).ToList(); auto = new();
        }
        var tubes = selected.Count == 0 ? new TubePlanDto() : await _tubes.PreviewAsync(new TubePlanRequest { TestIds = selected.Select(s => s.Test.Id).ToList() });
        var prices = await _billing.RetailPriceAsync();
        var (amount, rule) = BillingService.SelectionPrice(map.ProfileId, defs.Select(d => d.Test.Id).ToList(), selected.Select(s => s.Test.Id).ToList(), prices);
        var materials = await _db.BiomaterialTypes.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name);
        var fasting = map.Profile?.FastingRequired ?? false;
        return new
        {
            interventionCode = iv.Code, name = iv.Name, map.ProfileId, profileName = map.Profile?.Name, mode = map.IndicatorSelectionMode, modeLabel = SelectionModes.Label(map.IndicatorSelectionMode),
            showWindow = map.IndicatorSelectionMode != SelectionModes.Fixed, minSelected = Math.Max(1, map.MinSelected), readiness = map.Readiness,
            indicators = defs.Select(d => new
            {
                code = d.Test.Code, name = d.Test.Name, unit = d.Test.Unit, biomaterial = materials.GetValueOrDefault(d.Test.BiomaterialTypeId), d.IsRequired, d.IsDefault,
                locked = d.IsRequired || map.IndicatorSelectionMode == SelectionModes.Fixed || auto.Contains(d.Test.Code) && selected.Any(x => DependsOn(x, defs).Contains(d.Test.Code)),
                selected = selected.Contains(d), autoAdded = auto.Contains(d.Test.Code), autoAddedLabel = auto.Contains(d.Test.Code) ? "додано автоматично" : null, dependsOn = DependsOn(d, defs)
            }),
            summary = new
            {
                count = selected.Count, fasting, preparation = fasting ? "Натще (8–12 год без їжі)" : null,
                tubes = tubes.Tubes.Select(t => new { t.TubeName, t.ColorCode, t.BiomaterialName, tests = t.Tests.Select(x => x.Code) }), newTubes = tubes.NewTubesCount,
                price = amount, priceRule = rule, priceRuleLabel = rule switch { "SERVICE" => "ціна послуги (обрано всі показники)", "SERVICE_FALLBACK" => "ціна послуги (не для всіх обраних показників є ціна)", _ => "сума цін обраних показників" }
            },
            valid = errors.Count == 0, errors
        };
    }
}
