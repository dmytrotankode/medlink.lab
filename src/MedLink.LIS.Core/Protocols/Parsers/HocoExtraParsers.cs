// =============================================================================
// MedLink LIS 4.0 — парсери п'яти типів приладів системи-джерела, яких бракувало в каталозі (FR-DIC-005, id 35, 66–69):
// URISED (HL7: штрихкод SPM-2 / ORC-3, код OBX-3 компонент 2), ERBA EC90 (HL7: штрихкод OBR-3, код OBX-4),
// HumaCombilyzer (текст: дата, час, штрихкод; після порожнього рядка «КОД<TAB>значення одиниця»).
// DOCUREADER — ASTM у форматі Cobas (ASTM_COBAS), MINDRAY BS-430 — HL7 Mindray (HL7_MINDRAY). Порт гілок parse_lab_message.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Text.RegularExpressions;
using MedLink.LIS.Core.Contracts;

namespace MedLink.LIS.Core.Protocols.Parsers;

/// <summary>77 Elektronika UriSed (HL7 ORU): штрихкод — SPM-2, інакше ORC-3 (до «^»); код — OBX-3 компонент 2 (якщо є), значення OBX-5, одиниця OBX-6.</summary>
public sealed class Hl7UrisedParser : Hl7OruParser
{
    public override string Kind => "HL7_URISED";

    protected override string BarcodeFromObr(Hl7Segment obr, Hl7Message msg)
    {
        var spm = msg.First("SPM");
        var b = spm?.Component(2, 1).Trim() ?? "";
        if (b.Length > 0) return b;
        var orc = msg.First("ORC");
        b = orc?.Component(3, 1).Trim() ?? "";
        return b.Length > 0 ? b : base.BarcodeFromObr(obr, msg);
    }

    protected override string FallbackBarcode(Hl7Message msg)
    {
        var spm = msg.First("SPM")?.Component(2, 1).Trim() ?? "";
        if (spm.Length > 0) return spm;
        var orc = msg.First("ORC")?.Component(3, 1).Trim() ?? "";
        return orc.Length > 0 ? orc : base.FallbackBarcode(msg);
    }

    protected override string Code(Hl7Segment obx)
    {
        var c2 = obx.Component(3, 2).Trim();
        return c2.Length > 0 ? c2 : obx.Component(3, 1).Trim();
    }
}

/// <summary>Erba EC90 (HL7 ORU, електроліти): штрихкод — OBR-3; код показника — OBX-4 (sub-ID), значення — OBX-5.</summary>
public sealed class Hl7ErbaEc90Parser : Hl7OruParser
{
    public override string Kind => "HL7_ERBAEC90";

    protected override string Code(Hl7Segment obx)
    {
        var sub = obx.Component(4, 1).Trim();
        return sub.Length > 0 ? sub : base.Code(obx);
    }
}

/// <summary>
/// Human HumaCombilyzer (аналізатор сечі, текст): рядки «дата», «час», «штрихкод», порожній рядок, далі «КОД&lt;TAB&gt;значення [одиниця]».
/// Значення — перше слово після табуляції (як у системі-джерелі), решта рядка — одиниця.
/// </summary>
public sealed class CombilyzerParser : TextParserBase
{
    public override string Kind => "TEXT_COMBILYZER";
    private static readonly Regex DateLine = new(@"^\d{4}-\d{2}-\d{2}$|^\d{2}[./]\d{2}[./]\d{4}$", RegexOptions.Compiled);
    private static readonly Regex TimeLine = new(@"^\d{1,2}:\d{2}(:\d{2})?$", RegexOptions.Compiled);

    protected override void ParseCore(AnalyzerConfigDto cfg, string raw, AnalyzerInboundMessage result)
    {
        var lines = Lines(StripControl(raw)).Select(l => l.TrimEnd()).ToList();
        string barcode = "";
        var headerDone = false;
        foreach (var line in lines)
        {
            var t = line.Trim();
            if (!headerDone)
            {
                if (t.Length == 0) { if (barcode.Length > 0) headerDone = true; continue; }
                if (DateLine.IsMatch(t) || TimeLine.IsMatch(t)) continue;
                if (barcode.Length == 0 && !t.Contains('\t')) { barcode = t; continue; }
                headerDone = true; // результати без порожнього рядка-роздільника
            }
            if (t.Length == 0) continue;
            var tab = line.IndexOf('\t');
            if (tab <= 0) continue;
            var code = line[..tab].Trim();
            var valUnit = line[(tab + 1)..].Trim();
            if (code.Length == 0 || valUnit.Length == 0) continue;
            var sp = valUnit.IndexOf(' ');
            var value = sp > 0 ? valUnit[..sp].Trim() : valUnit;
            var unit = sp > 0 ? valUnit[(sp + 1)..].Trim() : null;
            if (barcode.Length > 0) result.AddResult(barcode, code, value, unit);
        }
        if (barcode.Length == 0) { result.Kind = InboundMessageKind.Other; result.Warnings.Add("Штрихкод (третій рядок) не знайдено"); return; }
        result.Kind = InboundMessageKind.Results;
        result.Barcodes.Add(barcode);
        if (result.Results.Count == 0) result.Warnings.Add("Рядки результатів «КОД<TAB>значення» не знайдено");
    }
}
