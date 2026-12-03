// =============================================================================
// MedLink LIS 4.0 — результат розбору вхідного повідомлення аналізатора
// (незалежно від протоколу) та контракт парсера.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using MedLink.LIS.Core.Contracts;

namespace MedLink.LIS.Core.Protocols;

/// <summary>Вид вхідного повідомлення аналізатора.</summary>
public enum InboundMessageKind
{
    /// <summary>Невідоме / службове повідомлення (без результатів і запитів).</summary>
    Other = 0,
    /// <summary>Запит замовлення за штрихкодом (Q-запис, QRD/QRY^Q02, SMP_NEW_AV тощо).</summary>
    Query = 1,
    /// <summary>Результати вимірювань.</summary>
    Results = 2,
    /// <summary>Підтвердження (ACK/MSA) від приладу.</summary>
    Ack = 3,
    /// <summary>Повідомлення, що потребує лише протокольної відповіді (напр. RAPID SYS_READY → ACK-кадр, PAT_DEMOG_REQ).</summary>
    ProtocolReply = 4,
}

/// <summary>Дані пацієнта, витягнуті з повідомлення (P-запис / PID), якщо є.</summary>
public sealed class InboundPatientInfo
{
    public string? Id { get; set; }
    public string? LastName { get; set; }
    public string? FirstName { get; set; }
    public string? MiddleName { get; set; }
    public DateTime? BirthDate { get; set; }
    /// <summary>M | F | U</summary>
    public string? Gender { get; set; }
}

/// <summary>Уніфікований результат розбору повідомлення приладу.</summary>
public sealed class AnalyzerInboundMessage
{
    public InboundMessageKind Kind { get; set; } = InboundMessageKind.Other;
    /// <summary>Штрихкоди проб, згадані у повідомленні (для Query — ті, за якими треба знайти замовлення).</summary>
    public List<string> Barcodes { get; set; } = new();
    /// <summary>Перший штрихкод або порожній рядок.</summary>
    public string Barcode => Barcodes.Count > 0 ? Barcodes[0] : "";
    /// <summary>«Сирий» токен штрихкоду із запиту (напр. Cobas "^^S1^SC" або Sysmex "^^^^barcode^"), потрібен побудовникам замовлень.</summary>
    public string? RawQueryToken { get; set; }
    /// <summary>Позиція проби (стійка/позиція) із запиту, якщо прилад її передає (Mindray BS-240 HL7: MSH-10; Cobas: rack^pos).</summary>
    public string? SamplePosition { get; set; }
    public InboundPatientInfo? Patient { get; set; }
    public List<AnalyzerResultItemDto> Results { get; set; } = new();
    /// <summary>Результати контролю якості (прилад позначив пробу як QC).</summary>
    public bool IsQc { get; set; }
    /// <summary>Готова відповідь протоколу (байти як рядок Latin-1), яку треба негайно відправити приладу (RAPID ACK-кадр, PAT_DEMOG_DATA, HL7 ACK…).</summary>
    public string? ImmediateReply { get; set; }
    /// <summary>Попередження парсера (не фатальні).</summary>
    public List<string> Warnings { get; set; } = new();
    /// <summary>Повідомлення у вигляді тексту (після зняття кадрування).</summary>
    public string Raw { get; set; } = "";
    /// <summary>Ідентифікатор повідомлення (MSH-10 для HL7), якщо є.</summary>
    public string? MessageControlId { get; set; }
    /// <summary>Технічний стан приладу з повідомлення (HL7 ESU^U01 / INR^U06, ASTM M-запис DEVSTAT), якщо є.</summary>
    public ConnectorDeviceStatusDto? DeviceStatus { get; set; }

    public static AnalyzerInboundMessage Other(string raw, string? warning = null)
    {
        var m = new AnalyzerInboundMessage { Kind = InboundMessageKind.Other, Raw = raw };
        if (warning != null) m.Warnings.Add(warning);
        return m;
    }

    private bool _warnedMissingBarcode;

    public void AddResult(string barcode, string code, string value, string? unit = null, string? flags = null, string? referenceText = null, DateTime? measuredAt = null, string? alternateCode = null)
    {
        code = AnalyzerTextRepair.FixDoubleUtf8((code ?? "").Trim());
        if (code.Length == 0) return;
        value = AnalyzerTextRepair.FixDoubleUtf8((value ?? "").Trim());
        if (AnalyzerTextRepair.IsInvalidMeasurement(value))
        {
            Warnings.Add($"Недійсне значення приладу ({value}) для показника {code}: результат пропущено");
            return;
        }
        barcode = (barcode ?? "").Trim();
        // контрольне вимірювання (ВКЯ) зіставляється за лотом, а не із замовленням пацієнта — попередження про штрихкод тут хибне
        if (barcode.Length == 0 && !IsQc && !_warnedMissingBarcode)
        {
            _warnedMissingBarcode = true;
            Warnings.Add("Штрихкод проби відсутній у повідомленні приладу: результат не можна зіставити із замовленням (потрібне ручне зіставлення)");
        }
        unit = string.IsNullOrWhiteSpace(unit) ? null : AnalyzerTextRepair.NormalizeUnit(AnalyzerTextRepair.FixDoubleUtf8(unit.Trim()));
        Results.Add(new AnalyzerResultItemDto
        {
            Barcode = barcode,
            AnalyzerCode = code,
            AlternateCode = AlternateOrNull(code, alternateCode),
            Value = value,
            Unit = unit,
            Flags = string.IsNullOrWhiteSpace(flags) ? null : AnalyzerTextRepair.FixDoubleUtf8(flags.Trim()),
            ReferenceText = string.IsNullOrWhiteSpace(referenceText) ? null : AnalyzerTextRepair.FixDoubleUtf8(referenceText.Trim()),
            MeasuredAt = ToUtc(measuredAt),
        });
    }

    /// <summary>FR-CON-006: час вимірювання — лише UTC; мітка без зони вважається місцевим часом ПК коннектора.</summary>
    public static DateTime? ToUtc(DateTime? value)
    {
        if (value is not { } v) return null;
        if (v.Kind == DateTimeKind.Utc) return v;
        if (v.Kind == DateTimeKind.Local) return v.ToUniversalTime();
        try { return TimeZoneInfo.ConvertTimeToUtc(v, TimeZoneInfo.Local); }
        catch (ArgumentException) { return DateTime.SpecifyKind(v - TimeZoneInfo.Local.GetUtcOffset(v), DateTimeKind.Utc); }
    }

    private static string? AlternateOrNull(string code, string? alternate)
    {
        var alt = AnalyzerTextRepair.FixDoubleUtf8((alternate ?? "").Trim());
        return alt.Length == 0 || string.Equals(alt, code, StringComparison.OrdinalIgnoreCase) ? null : alt;
    }
}

/// <summary>Парсер повідомлень конкретного сімейства приладів (parserKind профілю).</summary>
public interface IAnalyzerMessageParser
{
    /// <summary>Код виду парсера (ASTM_GENERIC, ASTM_COBAS, HL7_ORU, TEXT_RAPID …).</summary>
    string Kind { get; }

    /// <summary>Розбирає повідомлення. Не кидає виключень: проблеми — у Warnings, Kind = Other.</summary>
    AnalyzerInboundMessage Parse(AnalyzerConfigDto cfg, string raw);
}
