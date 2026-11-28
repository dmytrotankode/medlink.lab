// Межі норми й критичні межі показника для кабінету пацієнта / застосунку PIS (адитивні nullable-поля refLow/refHigh/criticalLow/criticalHigh).
// Межі — це не значення: критичні межі (межі паніки) самі по собі значення результату не розкривають, тому віддаються і до дзвінка з read-back.
// Беруться з результату (normLow/normHigh/critLow/critHigh), обчислені під конкретного пацієнта каскадом норм (стать/вік/вагітність).
// Якісний/текстовий результат (немає числа) — без меж, лише referenceDisplay як є. Конфіденційний тест — без меж.
using MedLink.LIS.Api.Data.Entities;

namespace MedLink.LIS.Api.Services;

public sealed record PortalBoundsValues(decimal? RefLow, decimal? RefHigh, decimal? CriticalLow, decimal? CriticalHigh)
{
    public static readonly PortalBoundsValues None = new(null, null, null, null);
}

public static class PortalBounds
{
    /// <summary>Межі для числового результату; для якісного (без NumericValue) або відсутнього результату — усі null.</summary>
    public static PortalBoundsValues For(LabTestResult? r) => r?.NumericValue == null ? PortalBoundsValues.None : From(r.NormLow, r.NormHigh, r.CritLow, r.CritHigh);

    public static PortalBoundsValues From(double? normLow, double? normHigh, double? critLow, double? critHigh) => new(D(normLow), D(normHigh), D(critLow), D(critHigh));

    private static decimal? D(double? v) => v.HasValue && double.IsFinite(v.Value) ? (decimal)v.Value : null;
}
