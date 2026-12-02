// =============================================================================
// MedLink LIS 4.0 — технічний стан приладу з протокольних повідомлень.
// HL7 v2.5 (LAB-29 Automation): ESU^U01 — EQU (стан обладнання, рівень тривоги),
// ISD (код і текст стану); INR^U06 / INU^U05 — INV (рівні реагентів).
// ASTM E1394: записи виробника M — «M|n|DEVSTAT|стан|код|текст|час» та
// «M|n|REAGENT|назва|відсоток|залишок тестів».
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Globalization;
using MedLink.LIS.Core.Contracts;

namespace MedLink.LIS.Core.Protocols;

public static class DeviceStatusReader
{
    public const string Ok = "OK", Warning = "WARNING", Error = "ERROR";

    /// <summary>Стан із ASTM-повідомлення (записи M DEVSTAT / REAGENT); null — записів стану немає.</summary>
    public static ConnectorDeviceStatusDto? FromAstm(AstmMessage msg)
    {
        ConnectorDeviceStatusDto? status = null;
        foreach (var m in msg.OfType("M"))
        {
            var kind = m.Component(3, 1).Trim().ToUpperInvariant();
            if (kind == "DEVSTAT")
            {
                status ??= new ConnectorDeviceStatusDto();
                status.State = NormalizeState(m.Field(4));
                status.Code = Empty(m.Field(5));
                status.Message = Empty(m.Field(6));
                status.At = Hl7Parser.ParseInstantUtc(m.Field(7));
            }
            else if (kind == "REAGENT")
            {
                status ??= new ConnectorDeviceStatusDto();
                var name = m.Field(4).Trim();
                if (name.Length == 0) continue;
                (status.ReagentLevels ??= new()).Add(new ConnectorReagentLevelDto { Name = name, Percent = Number(m.Field(5)), Remaining = Number(m.Field(6)) });
            }
        }
        return status;
    }

    /// <summary>Стан із HL7-повідомлення (EQU / ISD / INV); null — сегментів стану немає.</summary>
    public static ConnectorDeviceStatusDto? FromHl7(Hl7Message msg)
    {
        var equ = msg.First("EQU");
        var inv = msg.All("INV").ToList();
        if (equ == null && inv.Count == 0) return null;
        var status = new ConnectorDeviceStatusDto();
        if (equ != null)
        {
            var alert = equ.Component(5, 1).Trim().ToUpperInvariant();
            var equipmentState = equ.Component(3, 1).Trim().ToUpperInvariant();
            status.State = alert switch
            {
                "W" => Warning,
                "S" or "C" or "E" => Error,
                _ => equipmentState is "ES" or "PD" or "ER" ? Error : Ok,
            };
            status.At = Hl7Parser.ParseInstantUtc(equ.Field(2));
            var isd = msg.First("ISD");
            if (isd != null)
            {
                status.Code = Empty(isd.Component(3, 1));
                status.Message = Empty(isd.Component(3, 2));
            }
            status.Message ??= Empty(msg.First("NTE")?.Value(3));
            status.Code ??= equipmentState.Length > 0 && status.State != Ok ? equipmentState : null;
        }
        foreach (var s in inv)
        {
            var name = Parsers.AstmParseHelpers.FirstNonEmpty(s.Component(1, 2), s.Component(1, 1));
            if (name.Length == 0) continue;
            var initial = Number(s.Field(7));
            var remaining = Number(s.Field(9)) ?? Number(s.Field(8));
            double? percent = initial is > 0 && remaining != null ? Math.Round(remaining.Value / initial.Value * 100, 1) : null;
            (status.ReagentLevels ??= new()).Add(new ConnectorReagentLevelDto { Name = name, Remaining = remaining, Percent = percent });
        }
        if (equ == null && status.ReagentLevels is { Count: > 0 } levels && levels.Any(l => l.Percent is < 10)) status.State = Warning;
        return status;
    }

    public static string NormalizeState(string? s) => (s ?? "").Trim().ToUpperInvariant() switch
    {
        "W" or "WARN" or "WARNING" => Warning,
        "E" or "ERR" or "ERROR" or "S" or "C" => Error,
        _ => Ok,
    };

    private static string? Empty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static double? Number(string? s)
        => double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
}
