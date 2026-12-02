// Відображення одиниць вимірювання: степінь у записі «10^9/л» показується верхнім індексом «10⁹/л» (екрани, бланки).
// Довідник і результати зберігають одиницю як є — перетворення лише для показу.
using System.Text;
using System.Text.RegularExpressions;

namespace MedLink.LIS.Api.Infrastructure;

public static class UnitText
{
    private static readonly Regex Power = new(@"\^\s*([+\-−]?\d+)", RegexOptions.Compiled);
    private const string Digits = "⁰¹²³⁴⁵⁶⁷⁸⁹";

    /// <summary>«10^9/л» → «10⁹/л», «10^-3» → «10⁻³»; рядок без «^» повертається без змін.</summary>
    public static string? Pretty(string? unit)
    {
        if (string.IsNullOrEmpty(unit) || !unit.Contains('^')) return unit;
        return Power.Replace(unit, m =>
        {
            var sb = new StringBuilder();
            foreach (var ch in m.Groups[1].Value)
                sb.Append(ch switch { '+' => '⁺', '-' or '−' => '⁻', _ => Digits[ch - '0'] });
            return sb.ToString();
        });
    }
}
