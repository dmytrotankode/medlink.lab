using MedLink.LIS.Api.Services.Parsing;
using MedLink.LIS.Core.Contracts;
using MedLink.LIS.Core.Protocols;
using MedLink.LIS.Core.Protocols.Parsers;
using Microsoft.Extensions.Logging.Abstractions;

namespace MedLink.LIS.Tests.Protocols;

public class MindrayCodesAndServerParserTests
{
    private static AnalyzerConfigDto Cfg(string typeCode) => AnalyzerProfileCatalog.Default.CreateDefaultConfig(typeCode, "t");

    private const string Eu5600 =
        "\x0bMSH|^~\\&|LabXpert|Mindray|||20261110101500||ORU^R01|42|P|2.3.1||||||UNICODE\r" +
        "PID|1||^^^^MR\rPV1|1\r" +
        "OBR|1||12345678|00001^Automated Count^99MRC|||20261110100000|||||||||||HM|NotValidated\r" +
        "OBX|1|IS|08001^Take Mode^99MRC||A||||||F\r" +
        "OBX|16|NM|16611^PH^99MRC||6.5||5.0-8.0|N|||F\r" +
        "OBX|17|NM|17511^SGP^99MRC||1.013||1.003-1.030|N|||F\r" +
        "\x1c\r";

    [Fact]
    public void Mindray_hl7_numeric_code_is_primary_and_mnemonic_is_alternate()
    {
        var cfg = Cfg("MINDRAY240");
        var m = ParserFactory.ForConfig(cfg).Parse(cfg, Eu5600);
        Assert.Equal(InboundMessageKind.Results, m.Kind);
        var ph = Assert.Single(m.Results, r => r.AnalyzerCode == "16611");
        Assert.Equal("PH", ph.AlternateCode);
        Assert.Equal("6.5", ph.Value);
        Assert.Equal("SGP", m.Results.Single(r => r.AnalyzerCode == "17511").AlternateCode);
    }

    [Fact]
    public void Mindray_coagulometer_loinc_keeps_mnemonic_primary_and_pt_variants_have_no_alternate()
    {
        var cfg = Cfg("MINDRAY3100");
        var raw = "MSH|^~\\&|MPCoagu|Mindray|||20261110101500||ORU^R01|7|P|2.3.1||||||UNICODE\rPID|1||^^^^MR||^|||\r" +
                  "OBR|1||12345678|00001^Automated Count^99MRC\r" +
                  "OBX|1|NM|14979-9^APTT^LN||22,28|Sec|22,10-28,10||||F\r" +
                  "OBX|3|NM|5902-2^PT^LN||10,15|Sec|9,90-11,80||||F\r";
        var m = ParserFactory.ForConfig(cfg).Parse(cfg, raw);
        var aptt = m.Results.Single(r => r.AnalyzerCode == "APTT");
        Assert.Equal("14979-9", aptt.AlternateCode);
        var pt = m.Results.Single(r => r.AnalyzerCode.StartsWith("PT_"));
        Assert.Null(pt.AlternateCode);
    }

    [Fact]
    public void Mindray_astm_bc780_alternate_code_is_the_loinc_component()
    {
        var cfg = Cfg("MINDRAY");
        var raw = "H|\\^&|1||Mindray^LabXpert^||||||Automated Count^00001|P|LIS2-A2|20261110101500\r" +
                  "P|1\rO|1|12345678||||20261110101500|||||||||^|Administrator||||NotValidated|||||F\r" +
                  "R|15|^WBC^^6690-2|8.92|10&S&9/L|4.00^10.00|^^N^^^^\r" +
                  "R|29|^HGB^^718-7|134|g/L|110^160|^^N^^^^\rL|1|N\r";
        var m = ParserFactory.ForConfig(cfg).Parse(cfg, raw);
        var hgb = m.Results.Single(r => r.AnalyzerCode == "HGB");
        Assert.Equal("718-7", hgb.AlternateCode);
        Assert.Equal("10*9/L", m.Results.Single(r => r.AnalyzerCode == "WBC").Unit);
    }

    [Fact]
    public void Server_parser_uses_core_protocols_and_falls_back_only_with_warning()
    {
        var parser = new CoreAnalyzerMessageParser(new AnalyzerMessageParserFallback(), NullLogger<CoreAnalyzerMessageParser>.Instance);

        var hl7 = parser.Parse(Eu5600, Cfg("MINDRAY240"));
        Assert.Equal("HL7_MINDRAY", hl7.ParserKind);
        Assert.Equal("HL7", hl7.Protocol);
        Assert.Equal("Results", hl7.Kind);
        Assert.Equal("12345678", hl7.Barcode);
        Assert.Equal("LabXpert Mindray", hl7.SenderName);
        Assert.Equal("PH", hl7.Results.Single(r => r.AnalyzerCode == "16611").AlternateCode);
        Assert.DoesNotContain(hl7.Warnings, w => w.Contains("резервним"));

        var records = new[] { "H|\\^&|1||Mindray^LabXpert^", "P|1", "O|1|12345678", "R|1|^HGB^^718-7|134|g/L|110^160|N", "R|2|^SRBC^^10078|****|10&S&12/L|^|N", "L|1|N" };
        var framed = string.Concat(AstmFrameCodec.BuildFrames(records));
        var astm = parser.Parse(framed, Cfg("MINDRAY"));
        Assert.Equal("ASTM_MINDRAY", astm.ParserKind);
        Assert.Equal("ASTM", astm.Protocol);
        var hgb = Assert.Single(astm.Results);
        Assert.Equal("HGB", hgb.AnalyzerCode);
        Assert.Equal("718-7", hgb.AlternateCode);
        Assert.Contains(astm.Warnings, w => w.Contains("****"));
        Assert.DoesNotContain(astm.Warnings, w => w.Contains("контрольна сума"));
        Assert.Equal(6, astm.Records.Count);

        var etx = framed.IndexOf('\x03');
        var wrong = framed.Substring(etx + 1, 2) == "00" ? "01" : "00";
        var broken = framed[..(etx + 1)] + wrong + framed[(etx + 3)..];
        Assert.Contains(parser.Parse(broken, Cfg("MINDRAY")).Warnings, w => w.Contains("контрольна сума"));

        var fb = parser.Parse("H|\\^&|||X\rP|1\rO|1|12345678\rR|1|^^^GLU|5.4|mmol/L||N\rL|1|N\r", Cfg("FUJI"));
        Assert.Equal("FALLBACK", fb.ParserKind);
        Assert.Equal(CoreAnalyzerMessageParser.FallbackWarning, fb.Warnings[0]);
        Assert.Equal("GLU", Assert.Single(fb.Results).AnalyzerCode);
    }
}
