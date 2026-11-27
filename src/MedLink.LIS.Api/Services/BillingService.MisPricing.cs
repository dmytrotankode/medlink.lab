// ТЗ 21.8, 23.3 (потік mis): тарифікація направлень МІС — частковий вибір показників послуги (FR-MIS-034) і ціна пакета МІС (FR-PKG-007).
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Core.Billing;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed partial class BillingService
{
    /// <summary>Роздрібна ціна позиції (профілю або показника): прайс за замовчуванням → базова ціна довідника; 0 — ціни немає (null).</summary>
    public async Task<Func<string, decimal?>> RetailPriceAsync()
    {
        var (_, retail) = await TermsAsync(await PatientPayerAsync(), DateTime.UtcNow);
        return id => PriceCalculator.RetailPrice(id, retail) is var p && p > 0 ? p : null;
    }

    /// <summary>
    /// Правило FR-MIS-034: обрано всі показники послуги — ціна послуги (lab_test_profile.price / прайс); частину — сума цін обраних показників;
    /// якщо хоча б для одного обраного показника ціни немає — ціна послуги (Q-15). Без профілю (набір показників) — сума цін показників.
    /// </summary>
    public static (decimal Amount, string Rule) SelectionPrice(string? profileId, IReadOnlyCollection<string> allTestIds, IReadOnlyCollection<string> selectedTestIds, Func<string, decimal?> price)
    {
        var profilePrice = profileId == null ? null : price(profileId);
        if (profileId != null && allTestIds.All(selectedTestIds.Contains)) return (profilePrice ?? 0m, "SERVICE");
        var parts = selectedTestIds.Select(price).ToList();
        if (profileId != null && parts.Any(p => p == null)) return (profilePrice ?? 0m, "SERVICE_FALLBACK");
        return (parts.Sum(p => p ?? 0m), "INDICATORS");
    }

    /// <summary>
    /// Позиції направлення МІС з частковим вибором показників (FR-MIS-034): послуга, у якій замовлено не всі показники складу, тарифікується
    /// сумою цін обраних показників, якщо ціна є для кожного; інакше — як послуга.
    /// </summary>
    private async Task<List<BillableItem>> ApplyMisSelectionRuleAsync(LabOrder order, List<BillableItem> items, RetailTerms retail)
    {
        if (order.MisReferralId == null) return items;
        var profileIds = items.Where(i => i.IsProfile).Select(i => i.Id).ToList();
        if (profileIds.Count == 0) return items;
        var composition = await _db.ProfileItems.AsNoTracking().Where(i => profileIds.Contains(i.ProfileId) && i.Test != null && i.Test.IsActive)
            .Select(i => new { i.ProfileId, i.TestId }).ToListAsync();
        var result = new List<BillableItem>();
        foreach (var item in items)
        {
            if (!item.IsProfile) { result.Add(item); continue; }
            var all = composition.Where(c => c.ProfileId == item.Id).Select(c => c.TestId).ToHashSet();
            var ordered = order.Tests.Where(t => t.ProfileId == item.Id && (t.Status != OrderTestStatuses.Rejected || t.Result != null)).ToList();
            var orderedIds = ordered.Select(t => t.TestId).ToHashSet();
            if (all.Count == 0 || all.All(orderedIds.Contains)) { result.Add(item); continue; }
            var (_, rule) = SelectionPrice(item.Id, all, orderedIds, id => PriceCalculator.RetailPrice(id, retail) is var p && p > 0 ? p : null);
            if (rule != "INDICATORS") { result.Add(item); continue; }
            result.AddRange(ordered.GroupBy(t => t.TestId).Select(g => new BillableItem { Id = g.Key, Code = g.First().TestCode, Name = g.First().TestName, PatientChoice = item.PatientChoice }));
        }
        return result;
    }

    /// <summary>
    /// Ціна пакета МІС (FR-PKG-007): склад пакета не змінено лікарем і в прайсі є пакет із тим самим кодом — уся тарифікація замовлення за ціною пакета;
    /// склад змінено — пакети прайсу не застосовуються, сума цін позицій (Q-32).
    /// </summary>
    private static (PayerTerms Payer, RetailTerms Retail) ApplyMisPackageRule(LabOrder order, IReadOnlyList<BillableItem> items, PayerTerms payer, RetailTerms retail)
    {
        if (string.IsNullOrWhiteSpace(order.PackageCode)) return (payer, retail);
        IReadOnlyList<PricePackageDef> payerPkgs = Array.Empty<PricePackageDef>(), retailPkgs = Array.Empty<PricePackageDef>();
        if (!order.PackageChangedByDoctor)
        {
            var ids = items.Select(i => i.Id).Distinct().ToList();
            PricePackageDef Whole(PricePackageDef p) => new() { Id = p.Id, Code = p.Code, Name = p.Name, Price = p.Price, PriceListId = p.PriceListId, MemberIds = ids };
            var fromPayer = payer.Packages.FirstOrDefault(p => string.Equals(p.Code, order.PackageCode, StringComparison.OrdinalIgnoreCase));
            var fromRetail = retail.Packages.FirstOrDefault(p => string.Equals(p.Code, order.PackageCode, StringComparison.OrdinalIgnoreCase));
            if (fromPayer == null && fromRetail == null) return (payer, retail); // ціни пакета немає — звичайні правила прайсу
            // платник «Пацієнт» оплачує за роздрібним прайсом: пакет застосовується як роздрібний (калькулятор пакети платника для нього не бере)
            if (fromPayer != null && payer.Kind != PayerKinds.Patient) payerPkgs = new[] { Whole(fromPayer) }; else retailPkgs = new[] { Whole(fromRetail ?? fromPayer!) };
        }
        return (new PayerTerms
        {
            PayerId = payer.PayerId, Kind = payer.Kind, PriceListId = payer.PriceListId, Prices = payer.Prices, Packages = payerPkgs, CoveragePct = payer.CoveragePct,
            FranchiseAmount = payer.FranchiseAmount, CoverAllAtRetail = payer.CoverAllAtRetail
        }, new RetailTerms
        {
            PatientPayerId = retail.PatientPayerId, PriceListId = retail.PriceListId, Prices = retail.Prices, Packages = retailPkgs, FallbackPrices = retail.FallbackPrices
        });
    }
}
