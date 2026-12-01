// Відповідність послуг е-направлення ЄСОЗ профілям і показникам ЛІС.
// Е-направлення несе код послуги каталогу MedLink (ehe_service_catalog_service.code). Щоб пошук е-направлення показував послугу ЛІС і готовність,
// кожна лабораторна послуга каталогу має бути у словнику інтервенцій і мати співставлення з профілем ЛІС.
// Автозіставлення: (1) профіль, прив'язаний до послуги каталогу (lab_test_profile.ehealth_service_catalog_service_id);
// (2) код профілю збігається з кодом послуги; (3) однакова назва (без урахування регістру й розділових знаків). Наявні співставлення не змінюються.
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed partial class MisCatalogService
{
    private static string NormName(string? s) => Regex.Replace((s ?? "").ToLowerInvariant(), @"[^\p{L}\p{Nd}]+", " ").Trim();

    /// <summary>
    /// Додає до словника інтервенцій лабораторні послуги каталогу MedLink, яких ще немає (без деактивації наявних), і зіставляє неспівставлені інтервенції
    /// з профілями ЛІС. Повертає кількість доданих інтервенцій і створених співставлень та перелік тих, що лишились без пари.
    /// </summary>
    public async Task<object> AutoMapAsync()
    {
        var labCategoryIds = (await _db.ReferralCategories.AsNoTracking().Where(c => c.RecordState != RecordStates.Deleted).ToListAsync())
            .Where(c => string.Equals(c.Code, MedLinkDefaults.ReferralCategoryLaboratoryCode, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(c.EhealthCode, MedLinkDefaults.ReferralCategoryLaboratoryCode, StringComparison.OrdinalIgnoreCase))
            .Select(c => c.Id).ToHashSet();
        var catalog = await _db.ServiceCatalog.AsNoTracking()
            .Where(s => s.RecordState != RecordStates.Deleted && s.Code != null && s.Code != "" && s.Code != MedLinkDefaults.GenericLabServiceCode).ToListAsync();
        catalog = catalog.Where(s => labCategoryIds.Contains(s.MedicalReferralCategoryId)).ToList();

        var interventions = await _db.Interventions.ToListAsync();
        var byCode = interventions.GroupBy(i => i.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var now = DateTime.UtcNow;
        var added = 0;
        foreach (var s in catalog)
        {
            if (byCode.ContainsKey(s.Code!)) continue;
            var name = string.IsNullOrWhiteSpace(s.Name) ? s.Caption ?? s.Code! : s.Name!;
            var iv = new LabEhealthIntervention { Code = s.Code!.Trim(), Name = name.Length > 512 ? name[..512] : name, Category = MedLinkDefaults.ReferralCategoryLaboratoryCode, IsActive = s.IsActive, SourceVersion = "catalog", SyncedOn = now };
            _db.Interventions.Add(iv);
            byCode[iv.Code] = iv;
            added++;
        }
        await _db.SaveChangesAsync();

        var mapped = (await _db.InterventionMaps.AsNoTracking().Where(m => m.IsActive && m.RecordState != RecordStates.Deleted).Select(m => m.InterventionId).ToListAsync()).ToHashSet();
        var profiles = await _db.Profiles.AsNoTracking().Include(p => p.EhealthService).Where(p => p.IsActive && p.RecordState != RecordStates.Deleted).ToListAsync();
        var created = new List<object>();
        var unmatched = new List<object>();
        foreach (var iv in byCode.Values.Where(i => i.IsActive && !mapped.Contains(i.Id)).OrderBy(i => i.Code))
        {
            if (iv.Category.Contains("pathology", StringComparison.OrdinalIgnoreCase)) continue;
            var (profile, rule) = MatchProfile(iv, profiles);
            if (profile == null) { unmatched.Add(new { iv.Code, iv.Name }); continue; }
            var res = await SaveMapAsync(null, new InterventionMapRequest { InterventionId = iv.Id, ProfileId = profile.Id, IndicatorSelectionMode = SelectionModes.Selectable, Note = "Автозіставлення: " + rule });
            mapped.Add(iv.Id);
            created.Add(new { interventionCode = iv.Code, profileCode = profile.Code, profileName = profile.Name, rule });
        }
        _audit.Log("INTERVENTIONS_AUTOMAP", "lab_intervention_map", null, null, new { added, mapped = created.Count, unmatched = unmatched.Count });
        await _db.SaveChangesAsync();
        return new { addedInterventions = added, mapped = created.Count, items = created, unmatched };
    }

    /// <summary>Початкове заповнення відповідності для організації (один раз; далі — кнопкою або вручну).</summary>
    public async Task AutoMapOnceAsync()
    {
        var marker = Data.Seed.SeedService.MarkerCode("intervention-automap:v1");
        if (await _db.SeedMarkers.AnyAsync(m => m.Code == marker)) return;
        await AutoMapAsync();
        _db.SeedMarkers.Add(new LabSeedMarker { Code = marker, Note = "Відповідність послуг е-направлення профілям ЛІС", AppliedOn = DateTime.UtcNow });
        await _db.SaveChangesAsync();
    }

    private static (LabTestProfile? Profile, string Rule) MatchProfile(LabEhealthIntervention iv, List<LabTestProfile> profiles)
    {
        var byService = profiles.Where(p => string.Equals(p.EhealthService?.Code, iv.Code, StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.Code).FirstOrDefault();
        if (byService != null) return (byService, "послуга каталогу профілю");
        var byCode = profiles.FirstOrDefault(p => string.Equals(p.Code, iv.Code, StringComparison.OrdinalIgnoreCase));
        if (byCode != null) return (byCode, "код профілю");
        var name = NormName(iv.Name);
        var byName = name.Length == 0 ? null : profiles.Where(p => NormName(p.Name) == name).ToList();
        return byName is { Count: 1 } ? (byName[0], "назва") : (null, "");
    }
}
