// Правило B1 (чистий інтерфейс MedLink): службові коди (PROF_*, *_PCT, BLOOD_ABO, коди інтервенцій A33041, коди підрозділів)
// не показуються користувачу — лише назви. Статична перевірка шаблонів SPA без збірки (дефекти сухого прогону роликів 03.12.2026:
// таблиця оплати картки замовлення, «Послуги ЄСОЗ та аналізатори», «Підрозділи лабораторії»).
using System.Text.RegularExpressions;
using Xunit;

namespace MedLink.LIS.Tests.Ui;

public class NoInternalCodesInSpaTests
{
    private static string RepoRoot() =>
        typeof(NoInternalCodesInSpaTests).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "LabRoot").Value!;

    private static string Src() => Path.Combine(RepoRoot(), "src", "MedLink.LIS.Web", "src");

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine(new[] { Src() }.Concat(parts).ToArray()));

    private static string Template(string vue)
    {
        var start = vue.IndexOf("<template", StringComparison.Ordinal);
        var end = vue.LastIndexOf("</template>", StringComparison.Ordinal);
        return start < 0 || end < 0 ? "" : vue[start..end];
    }

    /// <summary>Код поруч із назвою того самого об'єкта: «{{ x.code }} · {{ x.name }}» або «{{ x.name }} ({{ x.code }})» (підказки q-tooltip не враховуються).</summary>
    private static readonly Regex CodeThenName = new(@"\{\{\s*([\w.]+)\.(?:code|\w+Code)\s*\}\}(?:(?!\{\{|<q-tooltip).){0,60}?\{\{\s*\1\.(?:name|\w+Name)\s*\}\}", RegexOptions.Compiled);
    private static readonly Regex NameThenCode = new(@"\{\{\s*([\w.]+)\.(?:name|\w+Name)\s*\}\}(?:(?!\{\{|<q-tooltip).){0,60}?\{\{\s*\1\.(?:code|\w+Code)\s*\}\}", RegexOptions.Compiled);
    /// <summary>Підпис варіанта / колонки з кодом: label: `${x.code} · ${x.name}` (рядки пошуку `${x.code} ${x.name}`.toLowerCase() — не підписи).</summary>
    private static readonly Regex CodeLabel = new(@"(?:label|field)\s*:\s*(?:\w+\s*=>\s*)?`\$\{\s*([\w.]+)\.code\s*\}[^`$]{0,5}\$\{\s*\1\.name", RegexOptions.Compiled);

    /// <summary>
    /// Екрани, де код має значення для користувача: номери СОП, штативи, інвентарні коди обладнання, маршрути кур'єрів,
    /// діагностика зіставлення WHONET, зовнішні коди лабораторії-виконавця, коди МКХ/топографії/морфології,
    /// а також редактори довідників, де код — саме поле, що редагується.
    /// </summary>
    private static readonly string[] Allowed =
    {
        "pages/laboratory/CourierPwaPage.vue", "pages/laboratory/CourierRoutesPage.vue", "pages/laboratory/WorkRacksPage.vue",
        "pages/laboratory/equipment/EquipmentPage.vue", "pages/laboratory/utilization/UtilizationPage.vue",
        "pages/laboratory/microbiology/MicrobiologyExtPage.vue", "pages/laboratory/SendOutPage.vue",
        "pages/laboratory/pathology/PathologyCasePage.vue", "pages/laboratory/route/RouteMapsPage.vue",
        "pages/dictionaries/DictionaryFormDialog.vue", "pages/laboratory/ConclusionTemplatesPage.vue"
    };

    [Fact]
    public void Spa_lists_do_not_render_internal_codes_next_to_names()
    {
        var offenders = new List<string>();
        foreach (var path in Directory.EnumerateFiles(Src(), "*.*", SearchOption.AllDirectories).Where(p => p.EndsWith(".vue") || p.EndsWith(".js")))
        {
            var rel = Path.GetRelativePath(Src(), path).Replace('\\', '/');
            if (Allowed.Contains(rel) || rel.StartsWith("statics/", StringComparison.Ordinal)) continue;
            var n = 0;
            foreach (var line in File.ReadLines(path))
            {
                n++;
                if (CodeThenName.IsMatch(line) || NameThenCode.IsMatch(line) || CodeLabel.IsMatch(line)) offenders.Add($"{rel}:{n}: {line.Trim()[..Math.Min(160, line.Trim().Length)]}");
            }
        }
        Assert.True(offenders.Count == 0, "Службовий код поруч із назвою (показуйте лише назву):\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void Order_billing_shows_service_names_without_codes()
    {
        var t = Template(Read("components", "orders", "OrderBilling.vue"));
        Assert.DoesNotContain("c.code", t);
        Assert.Contains("{{ c.name }}", t);
    }

    [Fact]
    public void Analyzer_services_page_shows_names_of_interventions_profiles_and_indicators()
    {
        var vue = Read("pages", "laboratory", "mis", "AnalyzerServicesPage.vue");
        var t = Template(vue);
        // жодного коду інтервенції/профілю/показника в тексті екрана (у підказці — лише код на приладі для інженера)
        Assert.DoesNotMatch(new Regex(@"\{\{[^}]*\.(?:code|serviceCode|profileCode|interventionCode)\s*\}\}"), t);
        Assert.DoesNotMatch(new Regex(@"\$tr\([^)]*\[[^\]]*\.(?:serviceCode|profileCode|interventionCode)"), t);
        Assert.DoesNotContain("lockouts.join", t);
        Assert.DoesNotContain("unavailable.join", t);
        Assert.DoesNotContain("{{ i.serviceCode }}", t);
        // колонки й підписи вибору
        Assert.DoesNotContain("{ name: 'code', label: _tr('Код')", vue);
        Assert.DoesNotContain("`${p.code} · ${p.name}`", vue);
        Assert.DoesNotContain("r.interventionCode} ${", vue);
        Assert.DoesNotContain("[row.interventionCode", vue);
    }

    [Fact]
    public void Lab_sections_page_has_no_code_column_or_field_and_uses_api_field_names()
    {
        var vue = Read("pages", "laboratory", "sections", "LabSectionsPage.vue");
        Assert.DoesNotContain("name: 'code'", vue);
        Assert.DoesNotContain("form.code", vue);
        Assert.DoesNotContain("props.row.code", vue);
        // імена полів — як в API (SectionRequest / DTO підрозділу)
        foreach (var field in new[] { "sectionType", "journalResetPeriod", "autoReleaseVerified", "workflowTemplateCode", "departmentName" })
            Assert.Contains(field, vue);
    }
}
