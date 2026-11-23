using System.Text;
using MedLink.LIS.Core.Contracts;
using MedLink.LIS.Core.Protocols;
using MedLink.LIS.Core.Protocols.Parsers;

namespace MedLink.LIS.Tests.Protocols;

public class RealWorldAnalyzerMessageTests
{
    private static AnalyzerConfigDto Cfg(string typeCode) => AnalyzerProfileCatalog.Default.CreateDefaultConfig(typeCode, "t");

    private static string Mojibake(string text) => Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(text));

    private const string Hl7Head = "MSH|^~\\&|LabXpert|Mindray|||20261110101500||ORU^R01|42|P|2.3.1||||||UNICODE\rPID|1||^^^^MR\rPV1|1\r";

    private static AnalyzerInboundMessage Hl7(string typeCode, string body)
    {
        var cfg = Cfg(typeCode);
        return ParserFactory.ForConfig(cfg).Parse(cfg, Hl7Head + body);
    }

    [Fact]
    public void Hl7_urine_analyzer_semiquantitative_values_are_kept_verbatim_and_service_obx_are_not_results_without_value()
    {
        var m = Hl7("MINDRAY240",
            "OBR|1||12345678|00001^Automated Count^99MRC|||20261110100000|||||||||||HM|NotValidated\r" +
            "OBX|1|NM|16601^URO^99MRC||norm.(1mg/dL)||norm.|N|||F\r" +
            "OBX|2|NM|16611^PH^99MRC||6.5||5.0-8.0|N|||F\r" +
            "OBX|3|NM|17511^SGP^99MRC||1.013||1.003-1.030|N|||F\r" +
            "OBX|4|NM|16612^KET^99MRC||-(0mg/dL)||-|N|||F\r");
        Assert.Equal(InboundMessageKind.Results, m.Kind);
        Assert.Equal("12345678", m.Barcode);
        Assert.Equal(new[] { "16601", "16611", "17511", "16612" }, m.Results.Select(r => r.AnalyzerCode).ToArray());
        Assert.Equal("norm.(1mg/dL)", m.Results[0].Value);
        Assert.Equal("-(0mg/dL)", m.Results[3].Value);
        Assert.Equal("6.5", m.Results[1].Value);
        Assert.Equal("5.0-8.0", m.Results[1].ReferenceText);
    }

    [Fact]
    public void Hl7_invalid_value_asterisks_is_skipped_with_warning()
    {
        var m = Hl7("MINDRAY240",
            "OBR|1||12345678|00001^Automated Count^99MRC\r" +
            "OBX|1|NM|16611^PH^99MRC||****||5.0-8.0|N|||F\r" +
            "OBX|2|NM|17511^SGP^99MRC||1.013||1.003-1.030|N|||F\r");
        Assert.Single(m.Results);
        Assert.Equal("17511", m.Results[0].AnalyzerCode);
        Assert.Contains(m.Warnings, w => w.Contains("****") && w.Contains("16611"));
    }

    [Fact]
    public void Hl7_double_encoded_cyrillic_value_and_micro_unit_are_repaired()
    {
        var m = Hl7("MINDRAY240",
            "OBR|1||12345678|00001^Automated Count^99MRC\r" +
            "OBX|1|ST|16618^COL^99MRC||" + Mojibake("Общ.") + "|" + Mojibake("μL") + "|||N|||F\r");
        Assert.Single(m.Results);
        Assert.Equal("Общ.", m.Results[0].Value);
        Assert.Equal("μL", m.Results[0].Unit);
    }

    [Fact]
    public void Correct_utf8_text_is_not_touched_by_the_double_encoding_repair()
    {
        Assert.Equal("Прозора", AnalyzerTextRepair.FixDoubleUtf8("Прозора"));
        Assert.Equal("Ñu", AnalyzerTextRepair.FixDoubleUtf8("Ñu"));
        Assert.Equal("5.2", AnalyzerTextRepair.FixDoubleUtf8("5.2"));
        Assert.Equal("", AnalyzerTextRepair.FixDoubleUtf8(null));
    }

    [Fact]
    public void Hl7_coagulometer_without_barcode_keeps_decimal_comma_and_warns_about_missing_barcode()
    {
        var m = Hl7("MINDRAY240",
            "OBR|1|||00001^Automated Count^99MRC|||20261110100000|||HM\r" +
            "OBX|1|NM|14979-9^APTT^LN||22,28|Sec|22,10-28,10||||F\r" +
            "OBX|2|NM|6301-6^PT_INR^LN||1,07|INR|0,80-1,25||||F\r" +
            "OBX|3|NM|3255-7^FIB^LN||4,12|g/L|1,80-3,50|H|||F\r");
        Assert.Equal(InboundMessageKind.Results, m.Kind);
        Assert.Equal(3, m.Results.Count);
        Assert.All(m.Results, r => Assert.Equal("", r.Barcode));
        Assert.Equal("22,28", m.Results[0].Value);
        Assert.Equal("22,10-28,10", m.Results[0].ReferenceText);
        Assert.Equal("H", m.Results[2].Flags);
        Assert.Single(m.Warnings, w => w.Contains("Штрихкод проби відсутній"));
    }

    [Fact]
    public void Astm_hematology_invalid_value_and_escaped_superscript_unit()
    {
        var cfg = Cfg("MINDRAY");
        var raw = "H|\\^&|1||Mindray^LabXpert^||||||Automated Count^00001|P|LIS2-A2|20261110101500\r" +
                  "P|1\r" +
                  "O|1|12345678||||20261110100000|||||||||^|Administrator||||NotValidated|||||F\r" +
                  "R|1|^WBC^^6690-2|8.92|10&S&9/L|4.00^10.00|^^N^^^^\r" +
                  "R|2|^HGB^^718-7|134|g/L|110^160|^^N^^^^\r" +
                  "R|3|^SRBC^^10078|****|10&S&12/L|^|^^N^^^^\r" +
                  "L|1|N\r";
        var m = ParserFactory.ForConfig(cfg).Parse(cfg, raw);
        Assert.Equal(InboundMessageKind.Results, m.Kind);
        Assert.Equal("12345678", m.Barcode);
        Assert.Equal(new[] { "WBC", "HGB" }, m.Results.Select(r => r.AnalyzerCode).ToArray());
        Assert.Equal("10*9/L", m.Results[0].Unit);
        Assert.Contains(m.Warnings, w => w.Contains("SRBC"));
    }

    [Fact]
    public void Astm_immunoassay_codes_values_units_from_record_fields()
    {
        var cfg = Cfg("MINDRAY");
        var raw = "H|\\^&|||Mindray^^|||||||P|LIS2-A2|20261110101500\r" +
                  "P|1\r" +
                  "O|2|25^1^25|12345678|CEA^CEA^1^\\CA19-9^CA19-9^1^|R\r" +
                  "R|4|CEA^CEA^^F|1.53^^^^|ng/mL|^|N||F\r" +
                  "R|5|CA19-9^CA19-9^^F|2.01^^^^|U/mL|^|N||F\r" +
                  "L|1|N\r";
        var m = ParserFactory.ForConfig(cfg).Parse(cfg, raw);
        Assert.Equal(InboundMessageKind.Results, m.Kind);
        Assert.Equal(2, m.Results.Count);
        Assert.Equal("1.53", m.Results[0].Value);
        Assert.Equal("ng/mL", m.Results[0].Unit);
    }

    [Theory]
    [InlineData("****", true)]
    [InlineData("*****", true)]
    [InlineData(" ** ", true)]
    [InlineData("*", false)]
    [InlineData("5*", false)]
    [InlineData("", false)]
    public void Invalid_measurement_detection(string value, bool invalid) => Assert.Equal(invalid, AnalyzerTextRepair.IsInvalidMeasurement(value));

    [Theory]
    [InlineData("10&S&9/L", "10*9/L")]
    [InlineData("10&S&12/L", "10*12/L")]
    [InlineData("g/L", "g/L")]
    public void Escaped_superscript_unit_is_normalised(string unit, string expected) => Assert.Equal(expected, AnalyzerTextRepair.NormalizeUnit(unit));
}
