// FR-DIC-005: п'ять типів приладів системи-джерела, яких бракувало в каталозі (DOCUREADER, MINDRAYBS430, HumaCombilyzer, URISED, ERBAEC90):
// каталог → парсер за типом, розбір зразкових повідомлень із коментарів процедури parse_lab_message.
using MedLink.LIS.Core.Contracts;
using MedLink.LIS.Core.Protocols;
using MedLink.LIS.Core.Protocols.Parsers;

namespace MedLink.LIS.Tests.Protocols;

public class HocoExtraParserTests
{
    private static AnalyzerConfigDto Cfg(string typeCode) => AnalyzerProfileCatalog.Default.CreateDefaultConfig(typeCode, "t");

    private static AnalyzerInboundMessage Parse(string typeCode, string raw) => ParserFactory.ForConfig(Cfg(typeCode)).Parse(Cfg(typeCode), raw);

    [Theory]
    [InlineData(35, "DOCUREADER", "ASTM_COBAS")]
    [InlineData(66, "MINDRAYBS430", "HL7_MINDRAY")]
    [InlineData(67, "HumaCombilyzer", "TEXT_COMBILYZER")]
    [InlineData(68, "URISED", "HL7_URISED")]
    [InlineData(69, "ERBAEC90", "HL7_ERBAEC90")]
    public void Missing_source_types_are_in_catalog_with_their_parser(int id, string code, string parserKind)
    {
        var p = AnalyzerProfileCatalog.Default.GetByCode(code)!;
        Assert.NotNull(p);
        Assert.Equal(id, p.Id);
        Assert.Equal(parserKind, p.ParserKind);
        Assert.Equal(parserKind, ParserFactory.ForConfig(Cfg(code)).Kind);
        Assert.False(string.IsNullOrWhiteSpace(p.Manufacturer));
    }

    [Fact]
    public void Mindray_bs430_query_and_results()
    {
        var q = Parse("MINDRAYBS430", "MSH|^~\\&|||||20260202160245||QRY^Q02|7|P|2.3.1||||||ASCII|||\rQRD|20260202160245|R|D|1|||RD|14338762|OTH|||T|\rQRF||||||RCT|COR|ALL||\r");
        Assert.Equal(InboundMessageKind.Query, q.Kind);
        Assert.Contains("14338762", q.Barcodes);

        var r = Parse("MINDRAYBS430", "MSH|^~\\&|||||20260202160245||ORU^R01|310|P|2.3.1||||0||ASCII|||\rPID|75|1212|||Тест^Пацієнт||19370205000000|F\r"
            + "OBR|75|14338762|123|^|N|20260202145817\rOBX|1|NM|T-Bil-V|Bilirubin Total|9.942648|umol/L|-|N|||F\rOBX|2|NM|CREA-S|Creatinine|60.916177|umol/L|-|N|||F\r");
        Assert.Equal(InboundMessageKind.Results, r.Kind);
        Assert.Contains(r.Results, x => x.AnalyzerCode == "CREA-S" && x.Value.StartsWith("60.91"));
    }

    [Fact]
    public void Urised_takes_barcode_from_spm_or_orc_and_code_from_second_component()
    {
        var spm = Parse("URISED", "MSH|^~\\&|URISED|77|||20260710||ORU^R01|1|P|2.5\rORC|RE||10207406^LAB\rSPM|1|10207406\r"
            + "OBX|1|NM|1^RBC^LOCAL||12.5|p/uL|||||F\rOBX|2|NM|2^WBC^LOCAL||3|p/uL|||||F\r");
        Assert.Equal(InboundMessageKind.Results, spm.Kind);
        Assert.Equal(new[] { "10207406" }, spm.Barcodes);
        Assert.Equal(new[] { "RBC", "WBC" }, spm.Results.Select(x => x.AnalyzerCode).ToArray());
        Assert.Equal("12.5", spm.Results[0].Value);
        Assert.Equal("p/uL", spm.Results[0].Unit);

        var orc = Parse("URISED", "MSH|^~\\&|URISED|77|||20260710||ORU^R01|2|P|2.5\rORC|RE||10207407^LAB\rOBX|1|NM|1^EC^LOCAL||5|p/uL|||||F\r");
        Assert.Contains("10207407", orc.Barcodes);
        Assert.Equal("EC", orc.Results.Single().AnalyzerCode);
    }

    [Fact]
    public void Erba_ec90_uses_obr3_barcode_and_obx4_code()
    {
        var r = Parse("ERBAEC90", "MSH|^~\\&|EC90|ERBA|||20260301||ORU^R01|5|P|2.3.1\rOBR|1||10300555|||20260301\r"
            + "OBX|1|NM||Na|141.2|mmol/L|||||F\rOBX|2|NM||K|4.31|mmol/L|||||F\rOBX|3|NM||Cl|103|mmol/L|||||F\r");
        Assert.Equal(InboundMessageKind.Results, r.Kind);
        Assert.Equal(new[] { "10300555" }, r.Barcodes);
        Assert.Equal(new[] { "Na", "K", "Cl" }, r.Results.Select(x => x.AnalyzerCode).ToArray());
        Assert.Equal("4.31", r.Results[1].Value);
    }

    [Fact]
    public void Combilyzer_reads_date_time_barcode_then_tab_separated_results()
    {
        var raw = "2026-07-10\r\n13:24:38\r\n10207406\r\n\r\nUBG\t3.4 umol/L \r\nBIL\tNeg.       \r\nKET\tNeg.\r\nSG\t<=1.000\r\nPH\t6.0\r\nA:C\t3.4~33.9mg/mmol, Abnormal\r\n";
        var r = Parse("HumaCombilyzer", raw);
        Assert.Equal(InboundMessageKind.Results, r.Kind);
        Assert.Equal(new[] { "10207406" }, r.Barcodes);
        Assert.Equal(new[] { "UBG", "BIL", "KET", "SG", "PH", "A:C" }, r.Results.Select(x => x.AnalyzerCode).ToArray());
        Assert.Equal("3.4", r.Results[0].Value);
        Assert.Equal("umol/L", r.Results[0].Unit);
        Assert.Equal("Neg.", r.Results[1].Value);
        Assert.Equal("<=1.000", r.Results[3].Value);

        var noBarcode = Parse("HumaCombilyzer", "2026-07-10\r\n13:24:38\r\n");
        Assert.NotEqual(InboundMessageKind.Results, noBarcode.Kind);
        Assert.NotEmpty(noBarcode.Warnings);
    }

    [Fact]
    public void Docureader_astm_in_cobas_format()
    {
        var raw = "H|\\^&|||DocUReader2|||||||P|1\rP|1\rO|1|1^10207408^1^1||^^^ALL|R\rR|1|^^^GLU/1|Neg!|mg/dL||N||F\rR|2|^^^PRO/1|30!|mg/dL||A||F\rL|1|N\r";
        var r = Parse("DOCUREADER", raw);
        Assert.Equal(InboundMessageKind.Results, r.Kind);
        Assert.Contains("10207408", r.Barcodes);
        Assert.Contains(r.Results, x => x.AnalyzerCode == "GLU");
        Assert.Contains(r.Results, x => x.AnalyzerCode == "PRO" && x.Value.StartsWith("30"));
    }
}
