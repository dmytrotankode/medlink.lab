// Правило B1 (людські назви замість службових кодів) на фронтенді: чисті функції src/MedLink.LIS.Web/src/utils/displayNames.js
// перевіряються через node — без збірки SPA. Якщо node не встановлено, тест пропускається з поясненням.
using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace MedLink.LIS.Tests.Ui;

public class DisplayNamesTests
{
    private readonly ITestOutputHelper _out;
    public DisplayNamesTests(ITestOutputHelper output) => _out = output;

    private static string RepoRoot() =>
        typeof(DisplayNamesTests).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false).Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "LabRoot").Value!;

    private const string Script = """
        import assert from 'node:assert/strict';
        import * as d from './displayNames.mjs';

        // службові коди розпізнаються, звичайні назви — ні
        for (const c of ['PROF_CBC', 'NEUT_PCT', 'BLOOD_ABO', 'HEX_IFCC', 'CRIT_HIGH']) assert.ok(d.isInternalCode(c), c);
        for (const c of ['GLU', 'Глюкоза', 'ЗАК', 'Hb A1c', '']) assert.ok(!d.isInternalCode(c), c);

        const map = d.nameMap([{ code: 'GLU', name: 'Глюкоза' }, { code: 'NEUT_PCT', name: 'Нейтрофіли, %' }, { code: 'GLU', name: 'дубль' }]);
        assert.equal(d.nameOf(map, 'NEUT_PCT'), 'Нейтрофіли, %');
        assert.equal(d.nameOf(map, 'GLU'), 'Глюкоза');
        assert.equal(d.nameOf(map, 'XYZ'), 'XYZ');
        assert.equal(d.testLabel({ testCode: 'NEUT_PCT' }, map), 'Нейтрофіли, %');
        assert.equal(d.testLabel({ testCode: 'NEUT_PCT', testName: 'Нейтрофіли' }, map), 'Нейтрофіли');

        // старі записи журналів «КОД Назва; КОД» → лише назви
        assert.equal(d.testsTextLabel('GLU Глюкоза; NEUT_PCT', map), 'Глюкоза; Нейтрофіли, %');
        assert.equal(d.testsTextLabel('Глюкоза; Креатинін', map), 'Глюкоза; Креатинін');

        // методика: поточна методика поза довідником показується назвою від сервера, а не кодом
        const opts = d.methodOptionsOf([{ code: 'JAFFE', name: 'За Яффе' }], { methodCode: 'HEX_IFCC', methodName: 'Гексокіназний IFCC' });
        assert.deepEqual(opts.map(o => o.label), ['Гексокіназний IFCC', 'За Яффе']);
        assert.ok(opts.every(o => !d.isInternalCode(o.label)));

        assert.equal(d.flagCodesToText('Калій 6.9 [CRIT_HIGH]; Na 120 [LOW]', c => ({ CRIT_HIGH: 'критично високо', LOW: 'нижче норми' })[c]), 'Калій 6.9 [критично високо]; Na 120 [нижче норми]');

        // заголовок посіву: номер замовлення або штрихкод, ніколи службовий id
        assert.equal(d.cultureRef({ id: '3f2a9c1e-0000-4000-8000-000000000001', orderNumber: 'L-2026-000123', barcode: '100200' }), 'L-2026-000123');
        assert.equal(d.cultureRef({ id: '3f2a9c1e-0000-4000-8000-000000000001', barcode: '100200' }), '100200');
        assert.equal(d.cultureRef({ id: '3f2a9c1e-0000-4000-8000-000000000001' }), '');

        // антибіотикограма читається з поля API susceptibilities
        const rows = d.suscRows({ susceptibilities: [{ group: 'Карбапенеми', antibioticName: 'Меропенем' }, { group: 'Бета-лактами', antibioticName: 'Ампіцилін' }, { group: 'Карбапенеми', antibioticName: 'Іміпенем' }] });
        assert.equal(rows.length, 3);
        assert.deepEqual(rows.filter(r => r.group === 'Карбапенеми').map(r => r.antibioticName), ['Іміпенем', 'Меропенем']);
        assert.equal(d.suscRows({}).length, 0);
        console.log('ok');
        """;

    [Fact]
    public void Display_name_helpers_never_show_internal_codes()
    {
        var source = Path.Combine(RepoRoot(), "src", "MedLink.LIS.Web", "src", "utils", "displayNames.js");
        Assert.True(File.Exists(source), "Немає " + source);
        var dir = Path.Combine(Path.GetTempPath(), "lis-display-names-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.Copy(source, Path.Combine(dir, "displayNames.mjs"));
            File.WriteAllText(Path.Combine(dir, "check.mjs"), Script);
            string output;
            int code;
            try
            {
                var psi = new ProcessStartInfo("node", "check.mjs") { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
                using var process = Process.Start(psi)!;
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(60_000)) { try { process.Kill(true); } catch { } throw new TimeoutException("node не завершився за 60 с"); }
                output = stdout.Result + stderr.Result;
                code = process.ExitCode;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                _out.WriteLine("Пропущено: node не встановлено на цій машині");
                return;
            }
            _out.WriteLine(output);
            Assert.True(code == 0, output);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
