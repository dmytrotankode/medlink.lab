// S1: контрольне вимірювання Sysmex XN («^^позиція^лот^B», дія Q) — номер проби береться з компонента перед атрибутом (лот ВКЯ),
// а не короткий номер позиції; попередження «Штрихкод проби відсутній» для контролю не з'являється; коннектор знімає застарілу помилку
// приладу після успішної доставки результатів.
using MedLink.LabConnector.Status;
using MedLink.LIS.Core.Contracts;
using MedLink.LIS.Core.Protocols;
using MedLink.LIS.Core.Protocols.Parsers;

namespace MedLink.LIS.Tests.Protocols;

public class SysmexQcSampleNumberTests
{
    private static AnalyzerConfigDto Cfg() => AnalyzerProfileCatalog.Default.CreateDefaultConfig("SYSMEXXN", "t");

    private static string Message(string specimen, string action) =>
        "H|\\^&|||XN-1000^00-26^11001^^^^BA391397||||||||E1394-97\rP|1\r" +
        $"O|1||{specimen}|^^^^WBC\\^^^^HGB|R||||||{action}||||||||||||||F\r" +
        "R|1|^^^^WBC^1|2.95|10*9/L|2.66^3.14|N||F||||20261203184500\rR|2|^^^^HGB^1|61.8|g/L|59^65|N||F||||20261203184500\rL|1|N\r";

    [Theory]
    [InlineData("^^        10^XN1-24091^B")]
    [InlineData("^^         3^XN1-24091^B")]
    public void Qc_message_takes_the_lot_number_not_the_rack_position(string specimen)
    {
        var parsed = new AstmSysmexParser().Parse(Cfg(), Message(specimen, "Q"));
        Assert.True(parsed.IsQc);
        Assert.Equal(new[] { "XN1-24091" }, parsed.Barcodes);
        Assert.All(parsed.Results, r => Assert.Equal("XN1-24091", r.Barcode));
        Assert.DoesNotContain(parsed.Warnings, w => w.Contains("Штрихкод проби відсутній"));
    }

    [Fact]
    public void Patient_sample_keeps_its_barcode()
    {
        var parsed = new AstmSysmexParser().Parse(Cfg(), Message("^^        10^1026004819^B", "N"));
        Assert.False(parsed.IsQc);
        Assert.Equal(new[] { "1026004819" }, parsed.Barcodes);
        Assert.Empty(parsed.Warnings);
    }

    [Theory]
    [InlineData("^^        10^XN1-24091^B", "XN1-24091")]
    [InlineData("^^ 000001^01^ 123456789^B", "123456789")]
    [InlineData("^^        10^^B", "")]
    [InlineData("1026004819", "")]
    [InlineData("", "")]
    public void Sysmex_sample_number_is_the_component_before_the_attribute(string field, string expected)
        => Assert.Equal(expected, AstmParseHelpers.SysmexSampleNumber(field));

    [Fact]
    public void Connector_clears_the_last_error_but_keeps_the_error_counter()
    {
        var status = new StatusState();
        var cfg = Cfg();
        status.Register(cfg);
        status.SetError(cfg.AnalyzerId, "Результати збережено у буфер: Connection refused");
        status.ClearError(cfg.AnalyzerId);
        var a = status.Analyzers.Single(x => x.AnalyzerId == cfg.AnalyzerId);
        Assert.Null(a.LastError);
        Assert.Equal(1, a.Errors);
        Assert.NotNull(a.LastErrorAt);
    }
}
