using MedLink.LabConnector.Emulator;
using MedLink.LabConnector.Logging;
using MedLink.LIS.Core.Contracts;
using MedLink.LIS.Core.Protocols;
using MedLink.LIS.Core.Protocols.Orders;
using MedLink.LIS.Core.Protocols.Parsers;
using Microsoft.Extensions.Logging;

namespace MedLink.LIS.Tests.Connector;

/// <summary>Стан приладу з протоколу, контроль Mindray за MSH-16, нові побудовники замовлень, діалекти емулятора, журнал коннектора.</summary>
public class DeviceProtocolUnitTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 10, 15, 0);

    [Fact]
    public void Astm_device_status_records_become_device_status_with_reagent_levels()
    {
        var msg = AstmParser.Parse("H|\\^&|||XN-1000\rM|1|DEVSTAT|WARNING|R-LOW|Reagent low: CELLPACK|20261201101500\rM|2|REAGENT|CELLPACK|8.5|85\rL|1|N\r");
        var s = DeviceStatusReader.FromAstm(msg)!;
        Assert.Equal("WARNING", s.State);
        Assert.Equal("R-LOW", s.Code);
        Assert.Contains("CELLPACK", s.Message);
        var r = Assert.Single(s.ReagentLevels!);
        Assert.Equal(("CELLPACK", 8.5, 85.0), (r.Name, r.Percent, r.Remaining));
        Assert.Null(DeviceStatusReader.FromAstm(AstmParser.Parse("H|\\^&\rP|1\rL|1|N\r")));
    }

    [Fact]
    public void Hl7_esu_with_equ_isd_and_inv_becomes_device_status()
    {
        var dialect = DeviceDialect.For(DeviceProfiles.MindrayBs);
        var raw = string.Join("\r", dialect.BuildStatus("ERROR", "E12", "Sample probe crash", new[] { new DeviceReagent("GLU R1", 4, 40, 1000) }, 5, Now)) + "\r";
        var s = DeviceStatusReader.FromHl7(Hl7Parser.Parse(raw))!;
        Assert.Equal("ERROR", s.State);
        Assert.Equal("E12", s.Code);
        Assert.Equal("Sample probe crash", s.Message);
        Assert.Equal("GLU R1", Assert.Single(s.ReagentLevels!).Name);

        var cfg = new AnalyzerConfigDto { AnalyzerId = "a1", TypeCode = "MINDRAY240", Protocol = "HL7" };
        var parsed = ParserFactory.ForConfig(cfg).Parse(cfg, raw);
        Assert.NotNull(parsed.DeviceStatus);
        Assert.Empty(parsed.Results);
    }

    [Fact]
    public void Mindray_result_with_msh16_2_is_quality_control_with_lot_from_obr()
    {
        var dialect = DeviceDialect.For(DeviceProfiles.MindrayBs);
        var raw = string.Join("\r", dialect.BuildQc("CCM1-5581", new[] { new DeviceReading("GLU", "4.21", "mmol/L", "N", 3.9, 4.5) }, 9, Now)) + "\r";
        var cfg = new AnalyzerConfigDto { AnalyzerId = "a1", TypeCode = "MINDRAY240", Protocol = "HL7" };
        var parsed = ParserFactory.ForConfig(cfg).Parse(cfg, raw);
        var r = Assert.Single(parsed.Results);
        Assert.True(parsed.IsQc);
        Assert.Equal("CCM1-5581", r.QcLotNumber);
        Assert.Equal("4.21", r.Value);
    }

    [Theory]
    [InlineData("BIOSYSTEMS", "O|1|12345678||^^^GLU\\^^^CREA|R|")]
    [InlineData("IFLASH", "O|1||12345678|^^^GLU\\^^^CREA|R|")]
    [InlineData("ERBA", "O|1|12345678||^^^GLU\\^^^CREA|R|")]
    public void Query_order_builders_put_barcode_and_tests_where_the_device_expects_them(string template, string orderPrefix)
    {
        var order = new AnalyzerOrderDto
        {
            Barcode = "12345678", OrderNumber = "N1", Priority = "R", SampleType = "Serum",
            Patient = new AnalyzerOrderPatientDto { Id = "p1", LastName = "Петренко", FirstName = "Олена", LastNameLatin = "Petrenko", FirstNameLatin = "Olena", Gender = "F", BirthDate = new DateTime(1980, 1, 2) },
            Tests = new() { new AnalyzerOrderTestDto { TestCode = "GLU", AnalyzerCode = "GLU" }, new AnalyzerOrderTestDto { TestCode = "CREAT", AnalyzerCode = "CREA" } }
        };
        var records = OrderBuilderFactory.Create(template).BuildRecords(order, new AnalyzerConfigDto { AnalyzerId = "a1" }, Now, OrderBuildContext.Empty);
        Assert.StartsWith("H|\\^&|", records[0]);
        Assert.StartsWith(orderPrefix, records.Single(r => r.StartsWith("O|")));
        Assert.EndsWith("|Q", records.Single(r => r.StartsWith("O|")));
        Assert.Equal("L|1|N", records[^1]);
    }

    [Fact]
    public void Analyzer_types_that_query_orders_have_an_order_builder()
    {
        foreach (var t in AnalyzerProfileCatalog.Default.All.Where(t => t.SupportsQuery))
        {
            Assert.False(string.Equals(t.OrderTemplate, "NONE", StringComparison.OrdinalIgnoreCase), t.Code);
            Assert.Equal(t.OrderTemplate, OrderBuilderFactory.Create(t.OrderTemplate).Template, StringComparer.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData("sysmex-xn")]
    [InlineData("coag-ca600")]
    [InlineData("cobas-e411")]
    public void Astm_emulator_results_are_parsed_by_the_lis_parser_of_the_same_device_type(string key)
    {
        var profile = DeviceProfiles.Find(key)!;
        var dialect = DeviceDialect.For(profile);
        var codes = profile.Channels.Take(3).Select(c => c.Code).ToList();
        var order = new DeviceOrder("70012345", codes);
        var emulator = new DeviceEmulator(new DeviceEmulatorOptions { Profile = profile, Seed = 1 }, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        var raw = string.Join("\r", dialect.BuildResults(order, codes.Select(emulator.Measure).ToList(), 1, Now)) + "\r";
        var cfg = new AnalyzerConfigDto { AnalyzerId = "a1", TypeCode = profile.TypeCode, Protocol = "ASTM" };
        var parsed = ParserFactory.ForConfig(cfg).Parse(cfg, raw);
        Assert.Equal(codes, parsed.Results.Select(r => r.AnalyzerCode).ToList());
        Assert.All(parsed.Results, r => Assert.Equal("70012345", r.Barcode));
        Assert.False(parsed.IsQc);

        var qc = ParserFactory.ForConfig(cfg).Parse(cfg, string.Join("\r", dialect.BuildQc(profile.QcLevels[0].Lot, new[] { emulator.Measure(codes[0]) }, 2, Now)) + "\r");
        Assert.Single(qc.Results);
        Assert.True(qc.IsQc);
        Assert.Equal(profile.QcLevels[0].Lot, qc.Results[0].QcLotNumber ?? qc.Results[0].Barcode);
    }

    [Fact]
    public void Emulated_values_are_plausible_and_flagged_against_the_channel_range()
    {
        var emulator = new DeviceEmulator(new DeviceEmulatorOptions { Profile = DeviceProfiles.SysmexXn, Seed = 3 }, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        var values = Enumerable.Range(0, 300).Select(_ => emulator.Measure("HGB")).ToList();
        Assert.All(values, v => Assert.InRange(double.Parse(v.Value, System.Globalization.CultureInfo.InvariantCulture), 0, 400));
        Assert.All(values.Where(v => v.Flag == "N"), v => Assert.InRange(double.Parse(v.Value, System.Globalization.CultureInfo.InvariantCulture), 120, 160));
        Assert.Contains(values, v => v.Flag == "H");
        Assert.Contains(values, v => v.Flag == "L");
        Assert.True(values.Count(v => v.Flag == "N") > 200);
    }

    [Fact]
    public void Connector_log_sends_device_sessions_from_information_and_the_rest_from_warning()
    {
        Assert.True(ServerLogQueue.Accepts("Analyzer.SYSMEX-XN-1", LogLevel.Information));
        Assert.False(ServerLogQueue.Accepts("Analyzer.SYSMEX-XN-1", LogLevel.Debug));
        Assert.True(ServerLogQueue.Accepts("MedLink.LabConnector.Pipeline.ResultPipeline", LogLevel.Information));
        Assert.False(ServerLogQueue.Accepts("MedLink.LabConnector.Services.HeartbeatService", LogLevel.Information));
        Assert.True(ServerLogQueue.Accepts("MedLink.LabConnector.Services.HeartbeatService", LogLevel.Warning));
        Assert.False(ServerLogQueue.Accepts(typeof(ServerLogShipper).FullName!, LogLevel.Error));
        Assert.False(ServerLogQueue.Accepts("Microsoft.Hosting.Lifetime", LogLevel.Warning));
        var q = new ServerLogQueue();
        for (var i = 0; i < ServerLogQueue.Capacity + 10; i++) q.Enqueue(new ServerLogEntry(DateTime.UtcNow, "Information", "m" + i, null));
        Assert.Equal(ServerLogQueue.Capacity, q.Count);
        Assert.Equal("m10", q.Take(1)[0].Message);
    }
}
