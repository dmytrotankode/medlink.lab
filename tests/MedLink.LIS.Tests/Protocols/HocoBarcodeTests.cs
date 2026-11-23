using MedLink.LIS.Core.Barcodes;
using MedLink.LIS.Core.Contracts;
using MedLink.LIS.Core.Protocols;
using MedLink.LIS.Core.Protocols.Parsers;

namespace MedLink.LIS.Tests.Protocols;

public class HocoBarcodeTests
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
    public void Hoco_barcode_is_200_plus_id_left_padded_to_nine_digits()
    {
        Assert.Equal("200000012345", HocoBarcode.Format(12345));
        Assert.Equal("200000000000", HocoBarcode.Format(0));
        Assert.Equal("200999999999", HocoBarcode.Format(999_999_999));
        Assert.Throws<ArgumentOutOfRangeException>(() => HocoBarcode.Format(1_000_000_000));
        Assert.Throws<ArgumentOutOfRangeException>(() => HocoBarcode.Format(-1));
        Assert.True(HocoBarcode.IsHoco("200000012345"));
        Assert.False(HocoBarcode.IsHoco("12345678"));
        Assert.False(HocoBarcode.IsHoco("300000012345"));
        Assert.False(HocoBarcode.IsHoco("20000001234"));
        Assert.True(HocoBarcode.TryParse("200000012345", out var id));
        Assert.Equal(12345, id);
        Assert.False(HocoBarcode.TryParse("2000000123AB", out _));
    }

    [Fact]
    public void Long_twelve_digit_barcode_is_kept_only_when_the_setting_is_on()
    {
        Assert.Equal("20000001", HocoBarcode.Truncate("200000012345", 8, keepFull: false));
        Assert.Equal("200000012345", HocoBarcode.Truncate("200000012345", 8, keepFull: true));
        Assert.Equal("123456789012", HocoBarcode.Truncate("123456789012", 8, keepFull: true));
        Assert.Equal("1234567A", HocoBarcode.Truncate("1234567ABCDE", 8, keepFull: true));
        Assert.Equal("10260052", HocoBarcode.Truncate("10260052", 8, keepFull: true));

        var fuji = SampleFiles.Load("12_fuji_results.txt").Replace("10260052     ", "200000012345 ");
        var off = Cfg("FUJI");
        Assert.Equal("20000001", new FujiParser().Parse(off, fuji).Barcode);
        var on = Cfg("FUJI"); on.KeepFullBarcode = true;
        var parsed = new FujiParser().Parse(on, fuji);
        Assert.Equal("200000012345", parsed.Barcode);
        Assert.All(parsed.Results, r => Assert.Equal("200000012345", r.Barcode));

        var mek = "H|\\^&|||MEK\rP|1|||200000012345 0001|&H&&N&\rO|1\rR|1|^^2A0100000019301^WBC^JC10|4.8|10e3/uL^9^1|4.0-9.0||||||||MEK-7300\rL|1|N\r";
        Assert.Equal("20000001", new AstmMek7300Parser().Parse(Cfg("MEK7300"), mek).Barcode);
        var mekOn = Cfg("MEK7300"); mekOn.KeepFullBarcode = true;
        Assert.Equal("200000012345", new AstmMek7300Parser().Parse(mekOn, mek).Barcode);

        var cfg = Cfg("MINDRAY240");
        Assert.Equal("200000012345", ParserFactory.ForConfig(cfg).Parse(cfg, Eu5600.Replace("12345678", "200000012345")).Barcode);
    }
}
