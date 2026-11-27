// FR-ADM-006: кольорові маркери прапорців результату й статусів — єдина мова за ТЗ розд. 9.3.
// Тест читає константи теми з фронтенду (src/MedLink.LIS.Web/src/utils/statuses.js) і звіряє їх із таблицею ТЗ.
using System.Text.RegularExpressions;

namespace MedLink.LIS.Tests.Api;

public class ColorMarkersTests
{
    private static string Root() =>
        typeof(ColorMarkersTests).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false).Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "LabRoot").Value!;

    private static string Block(string js, string name)
    {
        var m = Regex.Match(js, @"export const " + name + @" = \{(.*?)\n\};", RegexOptions.Singleline);
        Assert.True(m.Success, $"Немає константи {name}");
        return m.Groups[1].Value;
    }

    private static Dictionary<string, string> Colors(string js, string name) =>
        Regex.Matches(Block(js, name), @"^\s*([A-Z_]+): \{[^}]*?color: '([^']+)'", RegexOptions.Multiline)
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);

    private static string Js() => File.ReadAllText(Path.Combine(Root(), "src", "MedLink.LIS.Web", "src", "utils", "statuses.js"));

    [Fact]
    public void Result_flag_colors_follow_tz_9_3()
    {
        var f = Colors(Js(), "FLAG");
        Assert.Equal("positive", f["NORMAL"]);                       // зелений
        Assert.Equal("warning", f["LOW"]); Assert.Equal("warning", f["HIGH"]);   // жовтий
        Assert.Equal("negative", f["CRIT_LOW"]); Assert.Equal("negative", f["CRIT_HIGH"]); // червоний
        Assert.StartsWith("orange", f["ABNORMAL"]);                  // помаранчевий
        Assert.StartsWith("grey", f["NONE"]);                        // сірий
    }

    [Fact]
    public void Status_colors_are_defined_for_every_status_and_distinguish_critical_ones()
    {
        var js = Js();
        var test = Colors(js, "TEST_STATUS");
        foreach (var s in new[] { "PENDING", "IN_ANALYSIS", "RESULTED", "NEEDS_REVIEW", "AUTO_VERIFIED", "VERIFIED", "REJECTED", "RERUN" }) Assert.True(test.ContainsKey(s), "TEST_STATUS." + s);
        Assert.Equal("warning", test["NEEDS_REVIEW"]);
        Assert.Equal("positive", test["AUTO_VERIFIED"]);
        Assert.Equal("negative", test["REJECTED"]);
        Assert.StartsWith("purple", test["RERUN"]);
        var order = Colors(js, "ORDER_STATUS");
        foreach (var s in new[] { "NEW", "COLLECTED", "IN_TRANSIT", "RECEIVED", "IN_PROGRESS", "COMPLETED", "RELEASED", "CANCELLED", "REJECTED" }) Assert.True(order.ContainsKey(s), "ORDER_STATUS." + s);
        Assert.StartsWith("grey", order["CANCELLED"]);
        Assert.Equal("negative", order["REJECTED"]);
    }
}
