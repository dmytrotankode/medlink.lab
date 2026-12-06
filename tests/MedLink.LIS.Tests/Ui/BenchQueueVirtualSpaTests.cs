// fix/bench-queue-virtual (06.12.2026): ліва черга «За направленнями» / «Верифікація» на стенді ХОКЛ — сотні направлень.
// Перевірка вихідного коду SPA: черга рендерить лише видимі рядки (q-virtual-scroll), контракт DOM для сценаріїв роликів
// (benchQueue, benchQueueItem з номером направлення) збережено; фонове оновлення не накладається і не лишає таймерів.
using Xunit;

namespace MedLink.LIS.Tests.Ui;

public class BenchQueueVirtualSpaTests
{
    private static string Root() =>
        typeof(BenchQueueVirtualSpaTests).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "LabRoot").Value!;

    private static string Src(params string[] parts) => File.ReadAllText(Path.Combine(new[] { Root(), "src", "MedLink.LIS.Web", "src" }.Concat(parts).ToArray()));

    [Fact]
    public void Queue_renders_only_visible_rows_and_keeps_the_dom_contract()
    {
        var list = Src("components", "bench", "OrderQueueList.vue");
        Assert.Contains("<q-virtual-scroll", list);
        Assert.Contains(":scroll-target=\"null\"", list); // прокручує сам benchQueue — фокус і клавіші на ньому
        Assert.Contains("class=\"bq-list scroll-y\"", list);
        Assert.Contains("data-testid=\"benchQueue\"", list);
        Assert.Contains(":data-testid=\"'benchQueueItem'\"", list);
        Assert.Contains("{{ numberOf(it) }}", list); // номер направлення в рядку — за ним клацають сценарії роликів
        Assert.Contains("data-testid=\"benchAccordionBody\"", list);
        Assert.Contains("data-testid=\"benchQueueEmpty\"", list);
        // повний перебір рядків і refs на кожне направлення прибрано
        Assert.DoesNotContain("v-for=\"it in items\"", list);
        Assert.DoesNotContain(":ref=\"'q-' + it.orderId\"", list);
        // вибране направлення показується за індексом, бо рядка може не бути в DOM
        Assert.Contains("this.$refs.vs.scrollTo(i)", list);
        Assert.Contains("clearInterval(this.timer)", list);
    }

    [Fact]
    public void Queue_polling_does_not_overlap_or_outlive_the_workspace()
    {
        var ws = Src("components", "bench", "BenchWorkspace.vue");
        Assert.Contains("this.items = Object.freeze(", ws);
        Assert.Contains("if (seq !== this.queueSeq) return;", ws);
        Assert.Contains("!this.queueBusy) this.loadQueue(true)", ws);
        Assert.Contains("if (key === this.queryKey) return;", ws);
        Assert.Contains("clearTimeout(this._savedTimer);", ws);
        Assert.Contains("window.removeEventListener('keydown', this.onScanKey, true);", ws);
        Assert.Contains("window.removeEventListener('keydown', this.onGlobalKey);", ws);
    }
}
