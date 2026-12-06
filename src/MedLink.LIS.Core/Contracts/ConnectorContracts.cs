// =============================================================================
// MedLink LIS 4.0 — спільні DTO протоколу «Коннектор ⇄ Сервер ЛІС»
// Використовуються MedLink.LIS.Api (сервер) та MedLink.LabConnector (клієнт).
// Джерело істини: docs/API_CONTRACT.md, розділ 3.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
namespace MedLink.LIS.Core.Contracts;

public sealed class ConnectorRegisterRequest
{
    public string InstallKey { get; set; } = "";
    public string HostName { get; set; } = "";
    public string? OsDescription { get; set; }
    public string? Version { get; set; }
}

public sealed class ConnectorRegisterResponse
{
    public string ConnectorId { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public DateTime ServerTimeUtc { get; set; }
}

public sealed class ConnectorConfigDto
{
    public string ConnectorId { get; set; } = "";
    public int ConfigVersion { get; set; }
    public int PollIntervalSec { get; set; } = 30;
    public int HeartbeatIntervalSec { get; set; } = 30;
    public List<AnalyzerConfigDto> Analyzers { get; set; } = new();
}

public sealed class AnalyzerConfigDto
{
    public string AnalyzerId { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Код типу з каталогу (ac_analyzer_type.analyzer_type_code), напр. SYSMEXXN, COBAS411.</summary>
    public string TypeCode { get; set; } = "";
    /// <summary>ASTM | ASTM_ASK | ASTM2 | HL7 | TEXT | HUMA5L | UC1000 | CYAN | JUNIOR | IRIS | RAPID | FUJI | TXT | FILE</summary>
    public string Protocol { get; set; } = "ASTM";
    public AnalyzerConnectionDto Connection { get; set; } = new();
    public AnalyzerFramingDto Framing { get; set; } = new();
    public bool AutoQueryOrders { get; set; } = true;
    /// <summary>Ключ побудовника замовлення (IAnalyzerOrderBuilder), напр. COBAS411, SYSMEX_XN, MINDRAY_HL7.</summary>
    public string OrderTemplate { get; set; } = "ASTM_GENERIC";
    public bool KeepFullBarcode { get; set; }
    /// <summary>FR-TND-032: параметри драйвера «База даних» (Connection.Mode = DB).</summary>
    public AnalyzerDbPollDto? DbPoll { get; set; }
    /// <summary>FR-TND-033: сканер штрихкодів на ПК коннектора для приладів без власного зчитувача.</summary>
    public AnalyzerScannerDto? Scanner { get; set; }
    public List<AnalyzerParameterMapDto> ParameterMap { get; set; } = new();
}

public sealed class AnalyzerConnectionDto
{
    /// <summary>TCP | COM | FILE</summary>
    public string Mode { get; set; } = "TCP";
    public string? Host { get; set; }
    public int? Port { get; set; }
    public bool IsServer { get; set; }
    public string? ComPort { get; set; }
    public int BaudRate { get; set; } = 9600;
    /// <summary>None | Even | Odd | Mark | Space</summary>
    public string Parity { get; set; } = "None";
    public int DataBits { get; set; } = 8;
    /// <summary>One | OneAndHalf | Two</summary>
    public string StopBits { get; set; } = "One";
    /// <summary>None | XonXoff | Hardware</summary>
    public string FlowControl { get; set; } = "None";
    public string? FilePath { get; set; }
    public int FilePollSec { get; set; } = 10;
}

/// <summary>
/// FR-TND-032. Драйвер «База даних»: коннектор опитує таблицю результатів у БД програми приладу (ODBC або нативний драйвер),
/// пише завдання в таблицю завдань, мапить колонки (alias-и в запиті) і позначає прочитане (UPDATE або водяний знак).
/// </summary>
public sealed class AnalyzerDbPollDto
{
    /// <summary>odbc | sqlite | npgsql (нативні драйвери додаються за потреби).</summary>
    public string Provider { get; set; } = "odbc";
    public string ConnectionString { get; set; } = "";
    public int PollSec { get; set; } = 10;
    /// <summary>
    /// SELECT результатів. Обов'язкові колонки (alias): id, barcode, code, value; необов'язкові: unit, flags, measured_at, started_at.
    /// Параметр @lastId — водяний знак (останній оброблений id) для режиму без позначення прочитаного.
    /// </summary>
    public string ResultsQuery { get; set; } = "";
    /// <summary>Назви колонок результату (якщо не збігаються з alias-ами за замовчуванням). Ключі: id, barcode, code, value, unit, flags, measured_at, started_at.</summary>
    public Dictionary<string, string> Columns { get; set; } = new();
    /// <summary>UPDATE «позначити прочитаним» з параметром @id. Порожньо — використовується водяний знак у локальному стані коннектора.</summary>
    public string? MarkReadSql { get; set; }
    /// <summary>INSERT завдання (по одному на тест) з параметрами @barcode, @order_number, @test_code, @analyzer_code, @priority, @patient_name, @sample_type. Порожньо — завдання не пишуться.</summary>
    public string? TasksInsertSql { get; set; }
    public int BatchSize { get; set; } = 200;
}

/// <summary>FR-TND-033. Сканер штрихкодів (COM або HID-«клавіатурний» через сторінку статусу коннектора).</summary>
public sealed class AnalyzerScannerDto
{
    /// <summary>COM | HID</summary>
    public string Mode { get; set; } = "COM";
    public string? ComPort { get; set; }
    public int BaudRate { get; set; } = 9600;
    /// <summary>Перша позиція стійки (зазвичай 1).</summary>
    public int FirstPosition { get; set; } = 1;
    /// <summary>Кількість позицій у стійці; після останньої нумерація починається спочатку.</summary>
    public int MaxPositions { get; set; } = 10;
    /// <summary>Шаблон «ідентифікатора проби» для приладу: {pos} — позиція, {seq} — наскрізний номер.</summary>
    public string SampleIdFormat { get; set; } = "{pos}";
}

public sealed class AnalyzerFramingDto
{
    /// <summary>Початок пакета (base64 байтів), null = ENQ (0x05) для ASTM.</summary>
    public string? BopBase64 { get; set; }
    /// <summary>Кінець пакета (base64 байтів), null = EOT (0x04) для ASTM.</summary>
    public string? EopBase64 { get; set; }
    public bool Checksum { get; set; } = true;
    public int SleepMs { get; set; } = 100;
    public int MaxFrameLen { get; set; } = 240;
    public bool AckAfterRecord { get; set; } = true;
}

public sealed class AnalyzerParameterMapDto
{
    public string AnalyzerCode { get; set; } = "";
    public string TestCode { get; set; } = "";
    public double Factor { get; set; } = 1.0;
    public double Offset { get; set; } = 0.0;
    public string? UnitOverride { get; set; }
}

public sealed class ConnectorHeartbeatRequest
{
    public string? Version { get; set; }
    public long UptimeSec { get; set; }
    public int BufferedCount { get; set; }
    /// <summary>FR-TND-035: результат останнього автооновлення (OK/ROLLED_BACK:…/REJECTED:…), показується на екрані коннекторів.</summary>
    public string? UpdateStatus { get; set; }
    public List<AnalyzerHeartbeatDto> Analyzers { get; set; } = new();
}

public sealed class AnalyzerHeartbeatDto
{
    public string AnalyzerId { get; set; } = "";
    public bool IsConnected { get; set; }
    public DateTime? LastMessageAt { get; set; }
    public string? LastError { get; set; }
}

public sealed class ConnectorHeartbeatResponse
{
    public DateTime ServerTimeUtc { get; set; }
    public int ConfigVersion { get; set; }
    public string? MinVersion { get; set; }
    public bool VersionOutdated { get; set; }
    public string? Warning { get; set; }
    /// <summary>FR-TND-035: остання версія в каналі оновлень сервера (null — канал порожній).</summary>
    public string? LatestVersion { get; set; }
    /// <summary>true — у каналі є новіша версія, ніж у коннектора.</summary>
    public bool UpdateAvailable { get; set; }
    public List<ConnectorCommandDto> Commands { get; set; } = new();
}

public sealed class ConnectorCommandDto
{
    /// <summary>RELOAD_CONFIG | RESTART | SEND_TEST_MESSAGE | UPDATE (FR-TND-035)</summary>
    public string Type { get; set; } = "";
    public string? Payload { get; set; }
}

public sealed class AnalyzerOrderDto
{
    public string Barcode { get; set; } = "";
    public string OrderNumber { get; set; } = "";
    /// <summary>R — routine, S — stat/CITO</summary>
    public string Priority { get; set; } = "R";
    public string SampleType { get; set; } = "Serum";
    public AnalyzerOrderPatientDto Patient { get; set; } = new();
    public List<AnalyzerOrderTestDto> Tests { get; set; } = new();
}

public sealed class AnalyzerOrderPatientDto
{
    public string Id { get; set; } = "";
    public string LastName { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string? LastNameLatin { get; set; }
    public string? FirstNameLatin { get; set; }
    public DateTime? BirthDate { get; set; }
    /// <summary>M | F | U</summary>
    public string Gender { get; set; } = "U";
}

public sealed class AnalyzerOrderTestDto
{
    public string TestCode { get; set; } = "";
    public string AnalyzerCode { get; set; } = "";
    public string? Dilution { get; set; }
}

/// <summary>
/// Активний контрольний матеріал ВКЯ приладу (GET connector/qc/materials): лот, рівень і цілі в одиницях приладу
/// (код каналу з карти параметрів; середнє й SD перераховані назад через Factor/Offset карти). Лоти, які знає ЛІС, —
/// ті самі, що лабораторія завантажує в прилад; емулятор стенду бере їх звідси (--qc-lots lis).
/// </summary>
public sealed class AnalyzerQcMaterialDto
{
    public string Lot { get; set; } = "";
    /// <summary>LEVEL_1_LOW | LEVEL_2_NORMAL | LEVEL_3_HIGH</summary>
    public string Level { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime? ExpiryDate { get; set; }
    public List<AnalyzerQcTargetDto> Targets { get; set; } = new();
}

public sealed class AnalyzerQcTargetDto
{
    /// <summary>Код каналу приладу (AnalyzerCode карти параметрів).</summary>
    public string AnalyzerCode { get; set; } = "";
    public string TestCode { get; set; } = "";
    /// <summary>Цільове середнє в одиницях приладу.</summary>
    public double Mean { get; set; }
    /// <summary>Цільове SD в одиницях приладу.</summary>
    public double Sd { get; set; }
    public string? Unit { get; set; }
}

public sealed class AnalyzerResultsBatchDto
{
    public string AnalyzerId { get; set; } = "";
    public DateTime ReceivedAt { get; set; }
    public string? RawMessageId { get; set; }
    public bool IsQc { get; set; }
    public bool ValuesConverted { get; set; }
    public List<AnalyzerResultItemDto> Results { get; set; } = new();
}

public sealed class AnalyzerResultItemDto
{
    public string Barcode { get; set; } = "";
    public string AnalyzerCode { get; set; } = "";
    public string? AlternateCode { get; set; }
    public string Value { get; set; } = "";
    public string? Unit { get; set; }
    public string? Flags { get; set; }
    public DateTime? MeasuredAt { get; set; }
    /// <summary>FR-TND-034: час початку аналітичного процесу з повідомлення приладу (якщо протокол його передає).</summary>
    public DateTime? StartedAt { get; set; }
    public string? ReferenceText { get; set; }
    public string? QcLotNumber { get; set; }
}

public sealed class AnalyzerResultsAcceptedDto
{
    public int Accepted { get; set; }
    public int Matched { get; set; }
    public int Duplicates { get; set; }
    public List<UnmatchedResultDto> Unmatched { get; set; } = new();
    public List<string> Created { get; set; } = new();
}

public sealed class UnmatchedResultDto
{
    public string Barcode { get; set; } = "";
    public string AnalyzerCode { get; set; } = "";
    public string Reason { get; set; } = "";
}

public sealed class AnalyzerMessageLogDto
{
    public string AnalyzerId { get; set; } = "";
    /// <summary>IN | OUT</summary>
    public string Direction { get; set; } = "IN";
    public string Protocol { get; set; } = "ASTM";
    public string RawText { get; set; } = "";
    public DateTime ReceivedAt { get; set; }
    public bool ParsedOk { get; set; }
    public int ResultsCount { get; set; }
    public string? Error { get; set; }
    /// <summary>Сталий ключ повідомлення (<see cref="MessageKeys.Compute"/>); той самий іде в RawMessageId пакета результатів.</summary>
    public string? MessageKey { get; set; }
}

/// <summary>Сталий ключ сирого повідомлення приладу: перші 16 байт sha256(analyzerId + LF + rawText) як UUID без дефісів (32 hex-символи).</summary>
public static class MessageKeys
{
    public static string Compute(string analyzerId, string rawText)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes((analyzerId ?? "") + "\n" + (rawText ?? ""));
        // перші 16 байт SHA-256 у форматі UUID (32 hex): сумісно з колонками uuid схеми MedLink, як і випадковий GUID попередніх версій коннектора
        return new System.Guid(System.Security.Cryptography.SHA256.HashData(bytes)[..16]).ToString("N");
    }
}

public sealed class ConnectorLogBatchDto
{
    public List<ConnectorLogEntryDto> Entries { get; set; } = new();
}

public sealed class ConnectorLogEntryDto
{
    public DateTime At { get; set; }
    /// <summary>Trace|Debug|Information|Warning|Error|Critical</summary>
    public string Level { get; set; } = "Information";
    public string Message { get; set; } = "";
    public string? AnalyzerId { get; set; }
}

/// <summary>FR-TND-034: коннектор повідомляє, що завдання передано приладу (початок аналітичного процесу).</summary>
public sealed class AnalyzerOrderDispatchedDto
{
    public string AnalyzerId { get; set; } = "";
    public DateTime DispatchedAt { get; set; }
    public List<string> Barcodes { get; set; } = new();
}

/// <summary>Програма для підключення приладів у каталозі сервера (Lab:InstallerDir).</summary>
public sealed class ConnectorInstallerDto
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>Windows | Linux</summary>
    public string Platform { get; set; } = "Windows";
    /// <summary>Вид пакета: exe, zip, deb, tar.gz</summary>
    public string Kind { get; set; } = "";
    public string Version { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public string? Notes { get; set; }
    public DateTime PublishedAt { get; set; }
}

/// <summary>FR-TND-035: маніфест пакета в каналі оновлень сервера.</summary>
public sealed class ConnectorUpdateManifestDto
{
    public string Version { get; set; } = "";
    /// <summary>Ім'я файлу пакета (zip) у каналі.</summary>
    public string FileName { get; set; } = "";
    public string Sha256 { get; set; } = "";
    /// <summary>Підпис RSA-SHA256 (base64) над рядком «version|sha256».</summary>
    public string Signature { get; set; } = "";
    public long SizeBytes { get; set; }
    public string? Notes { get; set; }
    public DateTime PublishedAt { get; set; }
}

/// <summary>Технічний стан приладу, отриманий коннектором із протоколу (HL7 ESU^U01/EQU+INV, ASTM M-запис стану).</summary>
public sealed class ConnectorDeviceStatusDto
{
    public string AnalyzerId { get; set; } = "";
    /// <summary>OK | WARNING | ERROR</summary>
    public string State { get; set; } = "OK";
    public string? Code { get; set; }
    public string? Message { get; set; }
    public List<ConnectorReagentLevelDto>? ReagentLevels { get; set; }
    public DateTime? At { get; set; }
}

public sealed class ConnectorReagentLevelDto
{
    public string Name { get; set; } = "";
    public double? Percent { get; set; }
    public double? Remaining { get; set; }
}
