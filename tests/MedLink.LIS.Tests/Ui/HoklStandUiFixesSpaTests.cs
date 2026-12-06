// fix/hokl-defaults-ui (06.12.2026): перевірка вихідного коду SPA для виправлень, знайдених оглядом інструкції впровадження на стенді ХОКЛ:
//  • «Завідувач КДЛ (кому ескалація)» показує ПІБ, а не GUID (список співробітників завантажується на сторінці налаштувань);
//  • дія «Сповіщення» про критичне значення на екрані «Верифікація» і в деталях робочого столу; «Дзвінок» → «Сповіщення»;
//  • зміна приладу показника в роботі без результату (E1) з картки направлення й робочого столу.
using Xunit;

namespace MedLink.LIS.Tests.Ui;

public class HoklStandUiFixesSpaTests
{
    private static string Root() =>
        typeof(HoklStandUiFixesSpaTests).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "LabRoot").Value!;

    private static string Src(params string[] parts) => File.ReadAllText(Path.Combine(new[] { Root(), "src", "MedLink.LIS.Web", "src" }.Concat(parts).ToArray()));

    [Fact]
    public void Lab_settings_load_employees_so_the_escalation_head_shows_a_name()
    {
        var vue = Src("pages", "admin", "LabSettings.vue");
        Assert.Contains("this.$store.dispatch('context/loadEmployees')", vue);
        Assert.Contains(":options=\"headOptions\"", vue);
        Assert.Contains("Співробітника не знайдено або звільнено", vue);
        Assert.Contains("data-testid=\"settingsProfileApplyHokl\"", vue);
        Assert.Contains("applyProfile('HOKL_TRANSITION')", vue);
    }

    [Fact]
    public void Critical_notice_is_offered_on_bench_and_workstation_detail_rows_without_a_notice()
    {
        var rule = Src("utils", "criticalNotice.js");
        Assert.Contains("row.criticalNoticePending", rule);
        Assert.Contains("CALL_OPERATION", rule);

        var grid = Src("components", "bench", "OrderTestsGrid.vue");
        Assert.Contains("data-testid=\"benchCriticalNotice\"", grid);
        Assert.Contains("$emit('critical-notice', r)", grid);
        var bench = Src("components", "bench", "BenchWorkspace.vue");
        Assert.Contains("<critical-notice-dialog v-model=\"noticeOpen\"", bench);
        Assert.Contains("'critical-notice':", bench);

        var detail = Src("pages", "laboratory", "workstation", "WorklistDetail.vue");
        Assert.Contains("data-testid=\"detailCriticalNotice\"", detail);
        Assert.Contains("<critical-notice-dialog v-model=\"noticeOpen\" :result=\"row\"", detail);

        // anchors of the in-app guide stay in the shared dialog
        var dialog = Src("components", "critical", "CriticalNoticeDialog.vue");
        foreach (var id in new[] { "criticalNoticeDialog", "criticalNoticeMethods", "criticalNoticeRecipient", "criticalNoticeSave" })
            Assert.Contains($"data-testid=\"{id}\"", dialog);
    }

    [Fact]
    public void Old_call_wording_is_renamed_to_notification()
    {
        var panic = Src("pages", "laboratory", "validation", "ValidationPanic.vue");
        var dash = Src("pages", "laboratory", "LabDashboard.vue");
        foreach (var vue in new[] { panic, dash })
        {
            Assert.DoesNotContain("$tr('Журнал дзвінків", vue);
            Assert.DoesNotContain("$tr('Дзвінок')", vue);
        }
        Assert.Contains("$tr('Журнал сповіщень ({0})'", panic);
        Assert.Contains("data-testid=\"tab-calls\"", panic);
        Assert.Contains("data-guide-id=\"validation-call-btn\"", panic);
        Assert.Contains("data-guide-id=\"dashboard-panic-log\"", dash);
    }

    [Fact]
    public void Analyzer_of_a_test_in_work_can_be_changed_with_a_reason()
    {
        var dialog = Src("components", "analyzers", "ChangeAnalyzerDialog.vue");
        Assert.Contains("regNumberApi.reassignTest(this.orderTestId, { analyzerId: this.analyzerId, reason: this.reason.trim(), allowAny:", dialog);
        Assert.Contains("this.reason.trim()", dialog);
        Assert.Contains("regNumberApi.testCandidates(", dialog);

        var rule = Src("utils", "criticalNotice.js");
        Assert.Contains("row.status === 'IN_ANALYSIS' && !hasRowValue(row)", rule);

        var card = Src("pages", "laboratory", "orders", "OrderCard.vue");
        Assert.Contains("data-testid=\"changeAnalyzerTest\"", card);
        Assert.Contains("t.status !== 'IN_ANALYSIS'", card);
        Assert.Contains("<change-analyzer-dialog v-model=\"caOpen\"", card);

        Assert.Contains("data-testid=\"detailChangeAnalyzer\"", Src("pages", "laboratory", "workstation", "WorklistDetail.vue"));
        Assert.Contains("'change-analyzer'", Src("components", "bench", "BenchWorkspace.vue"));
        Assert.Contains("key: 'changeAnalyzer'", Src("components", "bench", "OrderTestsGrid.vue"));
    }
}
