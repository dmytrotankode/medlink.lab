// ТЗ 21.3 (FR-MIS-002…004): джерело словника інтервенцій ЕСОЗ — каталог послуг MedLink `ehe_service_catalog_service`
// з категорією `ehe_medical_referral_category`. ЛІС тримає ці таблиці MedLink у власній схемі, тож джерело читає їх через LisDbContext
// (RLS організації, без мережі). Читання таблиць схеми public МІС напряму — окреме джерело етапу інтеграції з MedLink (вимкнене за замовчуванням).
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

/// <summary>Рядок каталогу послуг MedLink: код інтервенції (НК 025:2021), назва, код категорії направлення, код групи послуг.</summary>
public sealed record InterventionSourceRow(string Code, string Name, string? CategoryCode, string? GroupCode, bool IsActive);

/// <summary>Результат читання: джерело (LIS | MEDLINK), розташування для журналу обміну і рядки лабораторних категорій.</summary>
public sealed record InterventionSourceBatch(string Source, string Location, IReadOnlyList<InterventionSourceRow> Rows);

public interface IInterventionCatalogSource
{
    /// <summary>Послуги каталогу лише вказаних категорій (код або код ЕСОЗ категорії, без урахування регістру); порожньо — усі.</summary>
    Task<InterventionSourceBatch> ReadAsync(LisDbContext db, IReadOnlyCollection<string> categories, CancellationToken ct = default);
}

/// <summary>Каталог MedLink у схемі ЛІС (ehe_service_catalog_service + ehe_medical_referral_category).</summary>
public sealed class LisInterventionCatalogSource : IInterventionCatalogSource
{
    public const string SourceLis = "LIS";

    public async Task<InterventionSourceBatch> ReadAsync(LisDbContext db, IReadOnlyCollection<string> categories, CancellationToken ct = default)
    {
        var cats = categories.Select(c => c.Trim().ToLowerInvariant()).Where(c => c != "").Distinct().ToArray();
        var byId = (await db.ReferralCategories.AsNoTracking().Where(c => c.RecordState != RecordStates.Deleted).ToListAsync(ct))
            .Where(c => cats.Length == 0 || cats.Contains((c.Code ?? "").ToLowerInvariant()) || cats.Contains((c.EhealthCode ?? "").ToLowerInvariant()))
            .ToDictionary(c => c.Id, c => string.IsNullOrWhiteSpace(c.EhealthCode) ? c.Code : c.EhealthCode);
        var ids = byId.Keys.ToList();
        var services = await db.ServiceCatalog.AsNoTracking()
            .Where(s => s.RecordState != RecordStates.Deleted && s.Code != null && s.Code != "" && ids.Contains(s.MedicalReferralCategoryId))
            .OrderBy(s => s.Code).ToListAsync(ct);
        var rows = services.Select(s => new InterventionSourceRow(s.Code!.Trim(), string.IsNullOrWhiteSpace(s.Name) ? s.Caption ?? s.Code! : s.Name!, byId[s.MedicalReferralCategoryId], null, s.IsActive)).ToList();
        return new InterventionSourceBatch(SourceLis, "ehe_service_catalog_service", rows);
    }
}
