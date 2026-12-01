// =============================================================================
// MedLink LIS Analyzer Connector — формати повідомлень емулятора приладу:
// запит замовлення, розбір замовлень від ЛІС, результати, контроль якості, стан.
// Sysmex XN / Sysmex CA-600 / Roche cobas e 411 — ASTM E1394; Mindray BS — HL7 2.3.1.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Globalization;
using MedLink.LIS.Core.Protocols;
using MedLink.LIS.Core.Protocols.Parsers;

namespace MedLink.LabConnector.Emulator;

/// <summary>Замовлення, отримане приладом від ЛІС.</summary>
public sealed record DeviceOrder(string Barcode, IReadOnlyList<string> Codes);

/// <summary>Один виміряний канал.</summary>
public sealed record DeviceReading(string Code, string Value, string Unit, string Flag, double Low, double High);

/// <summary>Рівень реагенту для повідомлення стану.</summary>
public sealed record DeviceReagent(string Name, double Percent, int Remaining, int Initial);

public abstract class DeviceDialect
{
    protected DeviceDialect(DeviceProfile profile) => Profile = profile;
    public DeviceProfile Profile { get; }

    public abstract IReadOnlyList<string> BuildQuery(string barcode, int seq, DateTime now);
    /// <summary>Замовлення з повідомлення ЛІС (порожньо — повідомлення не містить замовлень).</summary>
    public abstract IReadOnlyList<DeviceOrder> ParseOrders(string message);
    public abstract IReadOnlyList<string> BuildResults(DeviceOrder order, IReadOnlyList<DeviceReading> readings, int seq, DateTime now);
    public abstract IReadOnlyList<string> BuildQc(string lot, IReadOnlyList<DeviceReading> readings, int seq, DateTime now);
    public abstract IReadOnlyList<string> BuildStatus(string state, string code, string text, IReadOnlyList<DeviceReagent> reagents, int seq, DateTime now);

    public static DeviceDialect For(DeviceProfile p) => p.Key switch
    {
        "mindray-bs" => new MindrayHl7Dialect(p),
        "sysmex-xn" => new SysmexXnDialect(p),
        "cobas-e411" => new CobasDialect(p),
        _ => new AstmGenericDialect(p),
    };

    protected static string Ts(DateTime dt) => dt.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
    protected static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Запис ASTM з полями за номерами (1 — тип запису).</summary>
    protected static string Rec(string type, params (int Field, string Value)[] fields)
    {
        int max = fields.Length == 0 ? 1 : fields.Max(f => f.Field);
        var arr = new string[max];
        for (int i = 0; i < max; i++) arr[i] = "";
        arr[0] = type;
        foreach (var (f, v) in fields) arr[f - 1] = v;
        return string.Join("|", arr);
    }
}

/// <summary>ASTM E1394, загальний (Sysmex CA-600 та подібні): штрихкод O-3, тест-ID ^^^КОД^.</summary>
public class AstmGenericDialect : DeviceDialect
{
    public AstmGenericDialect(DeviceProfile p) : base(p) { }

    protected virtual string Header(DateTime now, string? processing = null) => $"H|\\^&|||{Profile.Model}^00-11^24946|||||||P|E1394-97|{Ts(now)}";
    protected virtual string TestId(string code) => $"^^^{code}^";
    protected virtual (int Field, string Value) Specimen(string barcode, int seq) => (3, barcode);

    public override IReadOnlyList<string> BuildQuery(string barcode, int seq, DateTime now)
        => new[] { Header(now), $"Q|1|^{barcode}||ALL||||||||O", "L|1|N" };

    public override IReadOnlyList<DeviceOrder> ParseOrders(string message)
    {
        var msg = AstmParser.Parse(message);
        var list = new List<DeviceOrder>();
        foreach (var o in msg.OfType("O"))
        {
            if (o.Field(26).Trim().Equals("Y", StringComparison.OrdinalIgnoreCase)) continue; // «замовлення відсутнє»
            var barcode = AstmParseHelpers.SplitBarcodeToken(o.Field(3)).Barcode;
            if (!AstmParseHelpers.LooksLikeBarcode(barcode)) barcode = AstmParseHelpers.SplitBarcodeToken(o.Field(4)).Barcode;
            var codes = o.Repeats(5).Select(AstmParseHelpers.FirstNonEmptyComponent).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (barcode.Length > 0 && codes.Count > 0) list.Add(new DeviceOrder(barcode, codes));
        }
        return list;
    }

    protected IReadOnlyList<string> BuildMeasurement(string specimen, bool qc, IReadOnlyList<DeviceReading> readings, int seq, DateTime now)
    {
        var records = new List<string> { Header(now), "P|1" };
        var tests = string.Join("\\", readings.Select(r => TestId(r.Code)));
        var spec = Specimen(specimen, seq);
        records.Add(Rec("O", (2, "1"), spec, (5, tests), (6, "R"), (12, qc ? "Q" : "N"), (26, "F")));
        int n = 0;
        foreach (var r in readings)
            records.Add(Rec("R", (2, (++n).ToString(CultureInfo.InvariantCulture)), (3, ResultId(r.Code)), (4, r.Value), (5, r.Unit), (6, $"{Num(r.Low)}^{Num(r.High)}"), (7, r.Flag), (9, "F"), (13, Ts(now))));
        records.Add("L|1|N");
        return records;
    }

    protected virtual string ResultId(string code) => $"^^^{code}^";

    public override IReadOnlyList<string> BuildResults(DeviceOrder order, IReadOnlyList<DeviceReading> readings, int seq, DateTime now)
        => BuildMeasurement(order.Barcode, false, readings, seq, now);

    public override IReadOnlyList<string> BuildQc(string lot, IReadOnlyList<DeviceReading> readings, int seq, DateTime now)
        => BuildMeasurement(lot, true, readings, seq, now);

    /// <summary>Стан: записи виробника M «DEVSTAT» і «REAGENT».</summary>
    public override IReadOnlyList<string> BuildStatus(string state, string code, string text, IReadOnlyList<DeviceReagent> reagents, int seq, DateTime now)
    {
        var records = new List<string> { Header(now), Rec("M", (2, "1"), (3, "DEVSTAT"), (4, state), (5, code), (6, text), (7, Ts(now))) };
        int n = 1;
        foreach (var r in reagents)
            records.Add(Rec("M", (2, (++n).ToString(CultureInfo.InvariantCulture)), (3, "REAGENT"), (4, r.Name), (5, Num(r.Percent)), (6, r.Remaining.ToString(CultureInfo.InvariantCulture))));
        records.Add("L|1|N");
        return records;
    }
}

/// <summary>Sysmex XN: специмен у O-4 як «^^ стійка^позиція^штрихкод^B», тест-ID ^^^^КОД, результат ^^^^КОД^1.</summary>
public sealed class SysmexXnDialect : AstmGenericDialect
{
    public SysmexXnDialect(DeviceProfile p) : base(p) { }
    protected override string Header(DateTime now, string? processing = null) => $"H|\\^&|||{Profile.Model}^00-26^11001^^^^BA391397||||||||E1394-97";
    protected override string TestId(string code) => $"^^^^{code}";
    protected override string ResultId(string code) => $"^^^^{code}^1";
    private static string Token(string barcode, int seq) => $"^^{(seq % 10 + 1).ToString(CultureInfo.InvariantCulture).PadLeft(10)}^{barcode}^B";
    protected override (int Field, string Value) Specimen(string barcode, int seq) => (4, Token(barcode, seq));

    public override IReadOnlyList<string> BuildQuery(string barcode, int seq, DateTime now)
        => new[] { Header(now), $"Q|1|{Token(barcode, seq)}||ALL||||||||O", "L|1|N" };
}

/// <summary>Roche cobas e 411: заголовок host^1 / TSREQ / RSUPL, специмен O-3 + позиція O-4 S1^SC.</summary>
public sealed class CobasDialect : AstmGenericDialect
{
    public CobasDialect(DeviceProfile p) : base(p) { }
    protected override string Header(DateTime now, string? processing = null) => $"H|\\^&|||host^1|||||cobas-e411|{processing ?? "RSUPL^REAL"}|P|1";

    public override IReadOnlyList<string> BuildQuery(string barcode, int seq, DateTime now)
        => new[] { Header(now, "TSREQ^REAL"), $"Q|1|{seq % 30 + 1}^{barcode}^S1^SC||ALL||||||||O", "L|1|N" };
}

/// <summary>Mindray BS-240 / BS-430: HL7 2.3.1 (QRY^Q02 → QCK^Q02 + DSR^Q03; ORU^R01; ESU^U01 з EQU/ISD/INV).</summary>
public sealed class MindrayHl7Dialect : DeviceDialect
{
    public MindrayHl7Dialect(DeviceProfile p) : base(p) { }

    private string Msh(string type, string control, DateTime now, string resultType = "") =>
        $"MSH|^~\\&|Mindray|{Profile.Model}|||{Ts(now)}||{type}|{control}|P|2.3.1||||{resultType}||ASCII|||";

    public override IReadOnlyList<string> BuildQuery(string barcode, int seq, DateTime now) => new[]
    {
        Msh("QRY^Q02", seq.ToString(CultureInfo.InvariantCulture), now),
        $"QRD|{Ts(now)}|R|D|1|||RD|{barcode}|OTH|||T|",
        $"QRF|{Profile.Model}|||||RCT|COR|ALL||",
    };

    public override IReadOnlyList<DeviceOrder> ParseOrders(string message)
    {
        var msg = Hl7Parser.Parse(message);
        if (msg.MessageCode != "DSR") return Array.Empty<DeviceOrder>();
        string barcode = "";
        var codes = new List<string>();
        foreach (var dsp in msg.All("DSP"))
        {
            if (!int.TryParse(dsp.Field(1), out var n)) continue;
            if (n == 21) barcode = dsp.Field(3).Trim();
            else if (n >= 29)
            {
                var code = dsp.Component(3, 2).Trim();
                if (code.Length == 0) code = dsp.Component(3, 1).Trim();
                if (code.Length > 0 && !codes.Contains(code, StringComparer.OrdinalIgnoreCase)) codes.Add(code);
            }
        }
        if (barcode.Length == 0) barcode = msg.First("QRD")?.Component(8, 1).Trim() ?? "";
        return barcode.Length > 0 && codes.Count > 0 ? new[] { new DeviceOrder(barcode, codes) } : Array.Empty<DeviceOrder>();
    }

    /// <summary>Підтвердження приладу на DSR^Q03.</summary>
    public string BuildDsrAck(string message, DateTime now)
    {
        var control = Hl7Parser.Parse(message).MessageControlId;
        return $"{Msh("ACK^Q03", control, now)}\rMSA|AA|{control}|Message accepted|||0|\rERR|0|\r";
    }

    private IReadOnlyList<string> Oru(string specimen, bool qc, IReadOnlyList<DeviceReading> readings, int seq, DateTime now)
    {
        var segs = new List<string>
        {
            Msh("ORU^R01", seq.ToString(CultureInfo.InvariantCulture), now, qc ? "2" : "0"),
            "PID|1||||||||",
            $"OBR|1|{seq}|{specimen}|Mindray^{Profile.Model}|N|{Ts(now)}|{Ts(now)}|||||||{Ts(now)}|serum|||||||||||||||||||||||||",
        };
        int n = 0;
        foreach (var r in readings)
            segs.Add($"OBX|{++n}|NM|{r.Code}||{r.Value}|{r.Unit}|{Num(r.Low)}-{Num(r.High)}|{r.Flag}|||F||{r.Value}|{Ts(now)}|||0|");
        return segs;
    }

    public override IReadOnlyList<string> BuildResults(DeviceOrder order, IReadOnlyList<DeviceReading> readings, int seq, DateTime now) => Oru(order.Barcode, false, readings, seq, now);
    public override IReadOnlyList<string> BuildQc(string lot, IReadOnlyList<DeviceReading> readings, int seq, DateTime now) => Oru(lot, true, readings, seq, now);

    public override IReadOnlyList<string> BuildStatus(string state, string code, string text, IReadOnlyList<DeviceReagent> reagents, int seq, DateTime now)
    {
        var alert = state switch { "WARNING" => "W^Warning", "ERROR" => "S^Serious", _ => "N^Normal" };
        var equipmentState = state == "ERROR" ? "ES^E-stopped" : "OP^Operational";
        var segs = new List<string>
        {
            Msh("ESU^U01", seq.ToString(CultureInfo.InvariantCulture), now),
            $"EQU|{Profile.Model}^Mindray|{Ts(now)}|{equipmentState}|L^Local|{alert}",
            $"ISD|1|0|{code}^{text}",
        };
        foreach (var r in reagents)
            segs.Add($"INV|{r.Name}^{r.Name}|OK^OK|SR^Reagent||||{r.Initial}|{r.Remaining}|{r.Remaining}||tests");
        return segs;
    }
}
