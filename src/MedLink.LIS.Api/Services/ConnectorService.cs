// Коннектор: реєстрація за install key → apiKey (SHA-256 hash), конфіг, heartbeat, замовлення для приладів,
// прийом результатів через ResultPipelineService, журнал обміну, логи, ZIP для інсталяції
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Common;
using MedLink.LIS.Core.Contracts;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ConnectorCreateRequest
{
    public string Name { get; set; } = "";
    public int PollIntervalSec { get; set; } = 30;
    public int HeartbeatIntervalSec { get; set; } = 30;
}

public sealed partial class ConnectorService
{
    public const string ApiKeyHeader = "X-MedLink-ApiKey";
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly IRolePolicy _policy;
    private readonly ResultPipelineService _pipeline;
    private readonly QcService _qc;
    private readonly IConfiguration _config;
    private readonly IHttpContextAccessor? _http;
    /// <summary>ЗОЯ: результати службових зразків ЗОЯ за штрихкодом (FR-TL-002).</summary>
    private readonly EqaService? _eqa;

    public ConnectorService(LisDbContext db, IAuditService audit, IRolePolicy policy, ResultPipelineService pipeline, QcService qc, IConfiguration config, IHttpContextAccessor? http = null, EqaService? eqa = null)
    {
        _db = db; _audit = audit; _policy = policy; _pipeline = pipeline; _qc = qc; _config = config; _http = http; _eqa = eqa;
    }

    public static string Hash(string apiKey) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(apiKey))).ToLowerInvariant();

    public static string NewApiKey()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static string NewInstallKey() => "MLK-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToUpperInvariant();

    public async Task<LabConnectorInstallation?> ResolveByApiKeyAsync(string? apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey)) return null;
        var hash = Hash(apiKey);
        var c = await _db.Connectors.FirstOrDefaultAsync(x => x.ApiKeyHash == hash && x.RecordState != RecordStates.Deleted);
        return c == null || c.Status == LisStateMachine.ConnectorDisabled ? null : c;
    }

    // ------------------------------------------------------------------ стан шлюзу (FR-GW-009, FR-GAP-074)

    /// <summary>Коннектор на зв'язку: стан ACTIVE і heartbeat не старший за три інтервали.</summary>
    public static bool IsConnectorOnline(string status, DateTime? lastHeartbeatAt, int heartbeatIntervalSec, DateTime nowUtc)
        => status == LisStateMachine.ConnectorActive && lastHeartbeatAt.HasValue
           && (nowUtc - lastHeartbeatAt.Value).TotalSeconds < Math.Max(10, heartbeatIntervalSec) * 3;

    /// <summary>
    /// S1: чи задано параметри з'єднання приладу, за якими коннектор може до нього під'єднатися: TCP — порт і адреса (або режим сервера),
    /// COM — порт, FILE — тека обміну; інші режими (опитування БД драйвером) — за наявністю конфігурації драйвера.
    /// Прилад, призначений коннектору без параметрів з'єднання, коннектор не відкриває, тож у шлюзі він був би «не на зв'язку» назавжди.
    /// </summary>
    public static bool IsConnectionConfigured(string? mode, string? tcpHost, int? tcpPort, bool isTcpServer, string? comPort, string? filePath, string? driverConfigJson)
        => (string.IsNullOrWhiteSpace(mode) ? "TCP" : mode.Trim().ToUpperInvariant()) switch
        {
            "TCP" => tcpPort is > 0 && (isTcpServer || !string.IsNullOrWhiteSpace(tcpHost)),
            "COM" => !string.IsNullOrWhiteSpace(comPort),
            "FILE" => !string.IsNullOrWhiteSpace(filePath),
            _ => !string.IsNullOrWhiteSpace(driverConfigJson)
        };

    public static bool IsConnectionConfigured(LabAnalyzer a)
        => IsConnectionConfigured(a.ConnectionMode, a.TcpHost, a.TcpPort, a.IsTcpServer, a.ComPort, a.FilePath, a.DriverConfigJson);

    /// <summary>
    /// Бейдж шапки «Шлюз аналізаторів: Онлайн (N/M)»: M — активні прилади (увімкнені, в експлуатації, не «ручна постановка», з призначеним коннектором
    /// і заданими параметрами з'єднання),
    /// N — з них ті, що на зв'язку (прилад підключений за останнім heartbeat і його коннектор на зв'язку).
    /// </summary>
    public async Task<GatewayStatus> GatewayStatusAsync()
    {
        var now = DateTime.UtcNow;
        var connectors = await _db.Connectors.AsNoTracking().Where(c => c.RecordState != RecordStates.Deleted)
            .Select(c => new { c.Id, c.Name, c.Status, c.LastHeartbeatAt, c.HeartbeatIntervalSec, c.BufferedCount }).ToListAsync();
        var analyzers = await _db.Analyzers.AsNoTracking().Where(a => a.RecordState != RecordStates.Deleted)
            .Select(a => new { a.Id, a.Code, a.Name, a.ConnectorId, a.IsActive, a.IsOnline, a.Kind, a.ServiceStatus, a.OfflineSince, a.LastMessageAt, a.LastError,
                a.ConnectionMode, a.TcpHost, a.TcpPort, a.IsTcpServer, a.ComPort, a.FilePath, a.DriverConfigJson }).ToListAsync();
        var conn = connectors.Select(c => new GatewayConnector(c.Id, c.Name, c.Status, IsConnectorOnline(c.Status, c.LastHeartbeatAt, c.HeartbeatIntervalSec, now),
            c.LastHeartbeatAt, c.LastHeartbeatAt.HasValue ? (long)(now - c.LastHeartbeatAt.Value).TotalSeconds : null, c.BufferedCount, c.HeartbeatIntervalSec)).ToList();
        var online = conn.Where(c => c.IsOnline).Select(c => c.Id).ToHashSet();
        var list = analyzers.Select(a =>
        {
            // прилад без коннектора або без параметрів з'єднання (підключення не налаштовано) до шлюзу не належить і не рахується активним
            var active = a.IsActive && a.Kind != AnalyzerKinds.Manual && a.ServiceStatus == AnalyzerServiceStatuses.Active && a.ConnectorId != null
                         && IsConnectionConfigured(a.ConnectionMode, a.TcpHost, a.TcpPort, a.IsTcpServer, a.ComPort, a.FilePath, a.DriverConfigJson);
            return new GatewayAnalyzer(a.Id, a.Code, a.Name, a.ConnectorId, active, active && a.IsOnline && a.ConnectorId != null && online.Contains(a.ConnectorId), a.OfflineSince, a.LastMessageAt, a.LastError);
        }).ToList();
        var activeCount = list.Count(a => a.IsActive);
        var onlineCount = list.Count(a => a.IsOnline);
        return new GatewayStatus(onlineCount, activeCount, conn.Count(c => c.IsOnline), conn.Count(c => c.Status != LisStateMachine.ConnectorDisabled),
            activeCount == 0 ? "Шлюз аналізаторів: не налаштовано" : $"Шлюз аналізаторів: Онлайн ({onlineCount}/{activeCount})",
            activeCount == 0 ? "NONE" : onlineCount == activeCount ? "OK" : onlineCount == 0 ? "DOWN" : "PARTIAL", now, conn, list);
    }

    // ------------------------------------------------------------------ admin CRUD
    public async Task<List<object>> ListAsync()
    {
        var items = await _db.Connectors.AsNoTracking().Include(c => c.Analyzers).Where(c => c.RecordState != RecordStates.Deleted).OrderBy(c => c.Name).ToListAsync();
        return items.Select(c => ToDto(c)).ToList<object>();
    }

    public async Task<object> GetAsync(string id) => ToDto(await LoadAsync(id));

    private async Task<LabConnectorInstallation> LoadAsync(string id) =>
        await _db.Connectors.Include(c => c.Analyzers).ThenInclude(a => a.AnalyzerType).FirstOrDefaultAsync(c => c.Id == id && c.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Коннектор", id);

    private object ToDto(LabConnectorInstallation c, bool revealInstallKey = false) => new
    {
        c.Id, c.Name, c.HostName, c.OsDescription, c.Version, c.Status,
        installKey = revealInstallKey ? c.InstallKey : null, c.InstallKeyUsed, hasApiKey = c.ApiKeyHash != null,
        latestVersion = ConnectorUpdateChannel.Latest(_config)?.Version, updateAvailable = ConnectorUpdateChannel.IsNewer(ConnectorUpdateChannel.Latest(_config)?.Version, c.Version),
        c.UpdateStatus, c.UpdateStatusAt,
        minVersion = MinVersion(), versionOutdated = IsOutdated(c.Version), versionWarning = VersionWarning(c.Version),
        c.LastHeartbeatAt, c.RegisteredAt, c.BufferedCount, c.UptimeSec, c.ConfigVersion, c.PollIntervalSec, c.HeartbeatIntervalSec, c.CreatedOn,
        isOnline = c.LastHeartbeatAt.HasValue && (DateTime.UtcNow - c.LastHeartbeatAt.Value).TotalSeconds < c.HeartbeatIntervalSec * 3,
        setupCommand = revealInstallKey ? SetupCommand(c) : null, analyzers = c.Analyzers.Select(a => new { a.Id, a.Code, a.Name, a.IsOnline, a.LastMessageAt, a.LastError, typeCode = a.AnalyzerType?.Code }),
        allowedActions = _policy.AllowedActions(LisEntities.Connector, c.Status), stateMachine = LisStateMachine.Describe(LisEntities.Connector)
    };

    public string MinVersion() => _config["Lab:MinConnectorVersion"] is { Length: > 0 } v ? v : "4.0.0";

    public bool IsOutdated(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return false;
        return TryParseVersion(version, out var cur) && TryParseVersion(MinVersion(), out var min) && cur < min;
    }

    public string? VersionWarning(string? version) => IsOutdated(version)
        ? $"Версія коннектора {version} застаріла. Мінімально підтримувана — {MinVersion()}. Оновіть коннектор на ПК лабораторії."
        : null;

    private static bool TryParseVersion(string s, out Version v)
    {
        var core = new string(s.Trim().TrimStart('v', 'V').TakeWhile(ch => char.IsDigit(ch) || ch == '.').ToArray()).Trim('.');
        if (core.Length > 0 && !core.Contains('.')) core += ".0";
        return Version.TryParse(core, out v!);
    }

    private string PublicBaseUrl()
    {
        var cfg = _config["Lab:PublicBaseUrl"];
        if (!string.IsNullOrWhiteSpace(cfg)) return cfg.TrimEnd('/');
        var req = _http?.HttpContext?.Request;
        if (req != null && req.Host.HasValue)
        {
            var prefix = req.Headers["X-Forwarded-Prefix"].FirstOrDefault() ?? req.PathBase.Value ?? "";
            return $"{req.Scheme}://{req.Host}{prefix}".TrimEnd('/');
        }
        return "http://localhost:5055";
    }
    private string SetupCommand(LabConnectorInstallation c) => $"MedLink.LabConnector setup --server {PublicBaseUrl()} --install-key {c.InstallKey} --name \"{c.Name}\"";

    public async Task<object> CreateAsync(ConnectorCreateRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Вкажіть назву інсталяції");
        var c = new LabConnectorInstallation { Name = req.Name.Trim(), InstallKey = NewInstallKey(), Status = LisStateMachine.ConnectorPending, PollIntervalSec = req.PollIntervalSec, HeartbeatIntervalSec = req.HeartbeatIntervalSec };
        _db.Connectors.Add(c);
        _audit.Log("CREATE", "lab_connector_installation", c.Id, null, new { c.Name });
        await _db.SaveChangesAsync();
        return new { id = c.Id, installKey = c.InstallKey, setupCommand = SetupCommand(c), connector = ToDto(c, revealInstallKey: true) };
    }

    public async Task<object> UpdateAsync(string id, ConnectorCreateRequest req)
    {
        var c = await LoadAsync(id);
        _policy.Ensure(LisEntities.Connector, ConnectorActions.Edit, c.Status, $"Коннектор {c.Name}");
        var before = new { c.Name, c.PollIntervalSec, c.HeartbeatIntervalSec };
        if (!string.IsNullOrWhiteSpace(req.Name)) c.Name = req.Name.Trim();
        if (req.PollIntervalSec > 0) c.PollIntervalSec = req.PollIntervalSec;
        if (req.HeartbeatIntervalSec > 0) c.HeartbeatIntervalSec = req.HeartbeatIntervalSec;
        c.ConfigVersion++;
        _audit.Log("UPDATE", "lab_connector_installation", c.Id, before, req);
        await _db.SaveChangesAsync();
        return ToDto(c);
    }

    public async Task<object> TransitionAsync(string id, string action)
    {
        var c = await LoadAsync(id);
        var rule = _policy.Ensure(LisEntities.Connector, action, c.Status, $"Коннектор {c.Name}");
        var before = c.Status;
        if (rule.ToStatus != null) c.Status = rule.ToStatus;
        if (action == ConnectorActions.Enable) { c.InstallKey = NewInstallKey(); c.InstallKeyUsed = false; c.ApiKeyHash = null; }
        _audit.Log(action, "lab_connector_installation", c.Id, new { status = before }, new { c.Status });
        await _db.SaveChangesAsync();
        return ToDto(c, revealInstallKey: action == ConnectorActions.Enable && _policy.Can(nameof(ApplicationOperations.ConnectorEnable)));
    }

    /// <summary>Перевипуск apiKey: новий ключ повертається один раз; старий — недійсний.</summary>
    public async Task<object> RotateKeyAsync(string id)
    {
        var c = await LoadAsync(id);
        _policy.Ensure(LisEntities.Connector, ConnectorActions.RotateKey, c.Status, $"Коннектор {c.Name}");
        var apiKey = NewApiKey();
        c.ApiKeyHash = Hash(apiKey);
        c.ConfigVersion++;
        if (c.Status == LisStateMachine.ConnectorDisabled) c.Status = LisStateMachine.ConnectorOffline;
        _db.ConnectorCommands.Add(new LabConnectorCommand { ConnectorId = c.Id, Type = "RELOAD_CONFIG" });
        _audit.Log("ROTATE_KEY", "lab_connector_installation", c.Id, null, new { c.ConfigVersion });
        await _db.SaveChangesAsync();
        return new { connectorId = c.Id, apiKey, serverTimeUtc = DateTime.UtcNow, note = "Збережіть ключ: він показується лише один раз" };
    }

    public async Task DeleteAsync(string id)
    {
        var c = await LoadAsync(id);
        _policy.Ensure(LisEntities.Connector, ConnectorActions.Delete, c.Status, $"Коннектор {c.Name}");
        foreach (var a in c.Analyzers) a.ConnectorId = null;
        _db.Connectors.Remove(c);
        _audit.Log("DELETE", "lab_connector_installation", id, new { c.Name }, null);
        await _db.SaveChangesAsync();
    }

    public async Task<PagedResult<LabConnectorLog>> LogsAsync(string id, PagingQuery paging) =>
        await _db.ConnectorLogs.AsNoTracking().Where(l => l.ConnectorId == id).OrderByDescending(l => l.At).ToPagedAsync(paging);

    public async Task QueueCommandAsync(string id, string type, string? payload)
    {
        await LoadAsync(id);
        _db.ConnectorCommands.Add(new LabConnectorCommand { ConnectorId = id, Type = type, Payload = payload });
        _audit.Log("COMMAND", "lab_connector_installation", id, null, new { type, payload });
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// FR-GW-010: архів для ПК лабораторії — appsettings.json у форматі коннектора (Server.BaseUrl, Server.InstallKey, Local.ConnectorName),
    /// README_UA.md з інструкцією, скрипти встановлення.
    /// apiKey в архіві немає ніколи: його видає сервер лише при реєстрації (команда setup).
    /// </summary>
    public async Task<byte[]> DownloadZipAsync(string id, string serverUrl)
    {
        var c = await LoadAsync(id);
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            var settings = System.Text.Json.JsonSerializer.Serialize(new
            {
                Server = new { BaseUrl = serverUrl, InstallKey = c.InstallKey, ConnectorId = c.Id, TimeoutSec = 30, AllowInvalidCertificate = false },
                Local = new { ConnectorName = c.Name, StatusPort = 5088, DataDir = "data", HeartbeatIntervalSec = c.HeartbeatIntervalSec, PendingOrdersPollSec = c.PollIntervalSec },
                Analyzers = Array.Empty<object>()
            }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            await WriteEntryAsync(zip, "appsettings.json", settings);
            await WriteEntryAsync(zip, "README_UA.md", ReadmeText(c, serverUrl));
            await WriteEntryAsync(zip, "install-windows.cmd",
                $"@echo off\r\nREM MedLink LabConnector — реєстрація та встановлення служби Windows\r\nMedLink.LabConnector.exe setup --server {serverUrl} --install-key {c.InstallKey} --name \"{c.Name}\"\r\nMedLink.LabConnector.exe install-service\r\nsc start MedLinkLabConnector\r\n");
            await WriteEntryAsync(zip, "install-linux.sh",
                $"#!/usr/bin/env bash\nset -e\n# MedLink LabConnector — реєстрація та systemd\n./MedLink.LabConnector setup --server {serverUrl} --install-key {c.InstallKey} --name \"{c.Name}\"\nsudo ./MedLink.LabConnector install-service\nsudo systemctl enable --now medlink-labconnector\n");
        }
        return ms.ToArray();
    }

    private static async Task WriteEntryAsync(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        await using var s = entry.Open();
        var bytes = new UTF8Encoding(false).GetBytes(content);
        await s.WriteAsync(bytes);
    }

    private static string ReadmeText(LabConnectorInstallation c, string serverUrl) =>
$@"# MedLink LabConnector — встановлення (інсталяція «{c.Name}»)

| Параметр | Значення |
|---|---|
| Сервер ЛІС (`Server.BaseUrl`) | {serverUrl} |
| Ключ інсталяції (`Server.InstallKey`) | `{c.InstallKey}` — одноразовий, після реєстрації стає недійсним |
| Назва інсталяції (`Local.ConnectorName`) | {c.Name} |

## 1. Розпакування

Розпакуйте архів у каталог програми коннектора (поруч із `MedLink.LabConnector(.exe)`).
`appsettings.json` з архіву вже містить адресу сервера, ключ інсталяції та назву. Ключа API в архіві немає.

## 2. Реєстрація (один раз, потрібен доступ до сервера)

```
MedLink.LabConnector setup --server {serverUrl} --install-key {c.InstallKey} --name ""{c.Name}""
```

Команда отримає ключ API від сервера і збереже його в `data/appsettings.local.json`.

## 3. Служба

- Windows: `install-windows.cmd` від імені адміністратора (або `MedLink.LabConnector install-service`, потім `sc start MedLinkLabConnector`).
- Linux: `chmod +x install-linux.sh && sudo ./install-linux.sh`.

## 4. Перевірка

- Сторінка статусу: http://localhost:5088/ (`GET /status.json`).
- У ЛІС: Аналізатори → Коннектори → «{c.Name}» має стан ACTIVE і свіжий heartbeat; у шапці — «Шлюз аналізаторів: Онлайн (N/M)».

Мережа: для TCP-серверних приладів відкрийте вхідні порти (напр. 5100 для Sysmex XN),
для TCP-клієнтів — доступ до IP приладу. Для COM — права на /dev/ttyS* (Linux, група dialout).

Офлайн: повідомлення приладів записуються в журнал прийому до підтвердження приладу, результати буферизуються у вбудованій базі PostgreSQL коннектора (каталог data/pgdata, база offline_buffer; встановлювати PostgreSQL не потрібно; ConnectionStrings:OfflineBuffer — лише для наявного сервера PostgreSQL) і досилаються на сервер після відновлення зв'язку.
";

    // ------------------------------------------------------------------ connector protocol
    public async Task<ConnectorRegisterResponse> RegisterAsync(ConnectorRegisterRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.InstallKey)) throw ValidationException.Field("installKey", "Ключ інсталяції обов'язковий");
        var c = await _db.Connectors.FirstOrDefaultAsync(x => x.InstallKey == req.InstallKey.Trim() && x.RecordState != RecordStates.Deleted)
                ?? throw new ForbiddenConnectorException("Невідомий ключ інсталяції");
        if (c.InstallKeyUsed || c.Status != LisStateMachine.ConnectorPending)
            throw new ConflictException($"Ключ інсталяції вже використано (статус {c.Status}). Адміністратор може перевипустити ключ (Enable/Rotate key)");
        new SystemRolePolicy().Ensure(LisEntities.Connector, ConnectorActions.Register, c.Status);
        var claimed = await _db.Connectors.Where(x => x.Id == c.Id && !x.InstallKeyUsed && x.Status == LisStateMachine.ConnectorPending)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.InstallKeyUsed, true));
        if (claimed == 0)
            throw new ConflictException("Ключ інсталяції вже використано. Адміністратор може перевипустити ключ (Enable/Rotate key)");
        var apiKey = NewApiKey();
        c.ApiKeyHash = Hash(apiKey);
        c.InstallKeyUsed = true;
        c.Status = LisStateMachine.ConnectorActive;
        c.HostName = req.HostName; c.OsDescription = req.OsDescription; c.Version = req.Version;
        c.RegisteredAt = DateTime.UtcNow; c.LastHeartbeatAt = DateTime.UtcNow;
        _db.AuditLog.Add(new LabAuditLog { UserId = "CONNECTOR:" + c.Id, UserName = c.Name, Action = "REGISTER", Entity = "lab_connector_installation", EntityId = c.Id, AfterJson = System.Text.Json.JsonSerializer.Serialize(new { req.HostName, req.OsDescription, req.Version }) });
        await _db.SaveChangesAsync();
        return new ConnectorRegisterResponse { ConnectorId = c.Id, ApiKey = apiKey, ServerTimeUtc = DateTime.UtcNow };
    }

    public async Task<ConnectorConfigDto> ConfigAsync(LabConnectorInstallation c)
    {
        var analyzers = await _db.Analyzers.AsNoTracking().Include(a => a.AnalyzerType).Include(a => a.ParameterMap)
            .Where(a => a.ConnectorId == c.Id && a.IsActive && a.RecordState != RecordStates.Deleted).OrderBy(a => a.Code).ToListAsync();
        var keepFullBarcode = (await _db.LabSettingsAsync())?.AcceptLongBarcodes ?? false;
        return new ConnectorConfigDto
        {
            ConnectorId = c.Id, ConfigVersion = c.ConfigVersion, PollIntervalSec = c.PollIntervalSec, HeartbeatIntervalSec = c.HeartbeatIntervalSec,
            Analyzers = analyzers.Select(a => new AnalyzerConfigDto
            {
                AnalyzerId = a.Id, Code = a.Code, Name = a.Name, TypeCode = a.AnalyzerType?.Code ?? "",
                Protocol = a.ConnectionMode == "FILE" ? "FILE" : (a.AnalyzerType?.ExchType ?? "ASTM"),
                Connection = new AnalyzerConnectionDto
                {
                    Mode = a.ConnectionMode, Host = a.TcpHost, Port = a.TcpPort, IsServer = a.IsTcpServer, ComPort = a.ComPort, BaudRate = a.BaudRate, Parity = a.Parity,
                    DataBits = a.DataBits, StopBits = a.StopBits, FlowControl = a.FlowControl, FilePath = a.FilePath, FilePollSec = a.FilePollSec
                },
                Framing = new AnalyzerFramingDto
                {
                    BopBase64 = a.AnalyzerType?.BopBase64, EopBase64 = a.AnalyzerType?.EopBase64, Checksum = a.AnalyzerType?.ControlSum ?? true,
                    SleepMs = a.AnalyzerType?.SleepMs ?? 100, MaxFrameLen = 240, AckAfterRecord = true
                },
                DbPoll = AnalyzerDriverConfig.Parse(a.DriverConfigJson).DbPoll, Scanner = AnalyzerDriverConfig.Parse(a.DriverConfigJson).Scanner,
                AutoQueryOrders = a.AutoQueryOrders, KeepFullBarcode = keepFullBarcode, OrderTemplate = a.AnalyzerType?.OrderTemplate ?? "ASTM_GENERIC",
                ParameterMap = a.ParameterMap.Select(m => new AnalyzerParameterMapDto { AnalyzerCode = m.AnalyzerCode, TestCode = m.TestCode, Factor = m.Factor, Offset = m.Offset, UnitOverride = m.UnitOverride }).ToList()
            }).ToList()
        };
    }

    public async Task<ConnectorHeartbeatResponse> HeartbeatAsync(LabConnectorInstallation c, ConnectorHeartbeatRequest req)
    {
        var now = DateTime.UtcNow;
        c.LastHeartbeatAt = now; c.Version = req.Version ?? c.Version; c.UptimeSec = req.UptimeSec; c.BufferedCount = req.BufferedCount;
        if (!string.IsNullOrWhiteSpace(req.UpdateStatus) && req.UpdateStatus != c.UpdateStatus) { c.UpdateStatus = req.UpdateStatus.Length > 500 ? req.UpdateStatus[..500] : req.UpdateStatus; c.UpdateStatusAt = now; }
        var latest = ConnectorUpdateChannel.Latest(_config);
        if (c.Status == LisStateMachine.ConnectorOffline) c.Status = LisStateMachine.ConnectorActive;
        var ids = req.Analyzers.Select(a => a.AnalyzerId).ToList();
        var analyzers = await _db.Analyzers.Where(a => ids.Contains(a.Id)).ToListAsync();
        foreach (var hb in req.Analyzers)
        {
            var a = analyzers.FirstOrDefault(x => x.Id == hb.AnalyzerId);
            if (a == null) continue;
            if (a.IsOnline && !hb.IsConnected) a.OfflineSince = DateTime.UtcNow; else if (hb.IsConnected) a.OfflineSince = null;
            a.IsOnline = hb.IsConnected; a.LastError = hb.LastError;
            if (hb.LastMessageAt.HasValue) a.LastMessageAt = hb.LastMessageAt;
        }
        var commands = await _db.ConnectorCommands.Where(x => x.ConnectorId == c.Id && !x.IsDelivered).OrderBy(x => x.CreatedOn).ToListAsync();
        foreach (var cmd in commands) { cmd.IsDelivered = true; cmd.DeliveredAt = now; }
        await _db.SaveChangesAsync();
        return new ConnectorHeartbeatResponse { ServerTimeUtc = now, ConfigVersion = c.ConfigVersion, MinVersion = MinVersion(), VersionOutdated = IsOutdated(c.Version), Warning = VersionWarning(c.Version),
            LatestVersion = latest?.Version, UpdateAvailable = latest != null && ConnectorUpdateChannel.IsNewer(latest.Version, c.Version), Commands = commands.Select(x => new ConnectorCommandDto { Type = x.Type, Payload = x.Payload }).ToList() };
    }

    public async Task<AnalyzerOrderDto?> OrderByBarcodeAsync(LabConnectorInstallation c, string barcode, string? analyzerId)
    {
        var sample = await _db.Samples.AsNoTracking().Include(s => s.BiomaterialType)
            .Include(s => s.Order).ThenInclude(o => o!.Patient)
            .Include(s => s.Order).ThenInclude(o => o!.Tests)
            .FirstOrDefaultAsync(s => s.Barcode == barcode);
        if (sample?.Order == null || OrderStatuses.Terminal.Contains(sample.Order.Status)) return null;
        var map = analyzerId == null ? new List<LabAnalyzerParameterMap>() : await _db.AnalyzerParameters.AsNoTracking().Where(m => m.AnalyzerId == analyzerId).ToListAsync();
        return BuildOrderDto(sample, sample.Order, map);
    }

    /// <param name="receivedOnly">лише пробірки, вже прийняті в лабораторії (без зібраних і тих, що в дорозі) — для приладів, які беруть
    /// пробірку в роботу одразу після отримання завдання</param>
    public async Task<List<AnalyzerOrderDto>> PendingOrdersAsync(LabConnectorInstallation c, string? analyzerId, bool receivedOnly = false)
    {
        var map = analyzerId == null ? new List<LabAnalyzerParameterMap>() : await _db.AnalyzerParameters.AsNoTracking().Where(m => m.AnalyzerId == analyzerId).ToListAsync();
        var codes = map.Select(m => m.TestCode).Distinct().ToList();
        var samples = await _db.Samples.AsNoTracking().Include(s => s.BiomaterialType)
            .Include(s => s.Order).ThenInclude(o => o!.Patient)
            .Include(s => s.Order).ThenInclude(o => o!.Tests)
            .Where(s => (((s.Status == SampleStatuses.Collected || s.Status == SampleStatuses.InTransit) && !receivedOnly) || s.Status == SampleStatuses.Received || s.Status == SampleStatuses.Processing)
                        && s.Order!.Status != OrderStatuses.Cancelled && s.Order.Status != OrderStatuses.Rejected
                        && s.Order.Tests.Any(t => t.SampleId == s.Id && (t.Status == OrderTestStatuses.Pending || t.Status == OrderTestStatuses.InAnalysis || t.Status == OrderTestStatuses.Rerun)
                                                  && (analyzerId == null || t.AssignedAnalyzerId == analyzerId || t.AssignedAnalyzerId == null) && (codes.Count == 0 || codes.Contains(t.TestCode))))
            .OrderByDescending(s => s.Order!.IsUrgentCito).ThenBy(s => s.Order!.OrderDatetime).Take(200).ToListAsync();
        return samples.Select(s => BuildOrderDto(s, s.Order!, map)).Where(d => d.Tests.Count > 0).ToList();
    }

    private static AnalyzerOrderDto BuildOrderDto(LabOrderSample sample, LabOrder order, List<LabAnalyzerParameterMap> map)
    {
        var tests = order.Tests.Where(t => t.SampleId == sample.Id && t.Status is OrderTestStatuses.Pending or OrderTestStatuses.InAnalysis or OrderTestStatuses.Rerun).ToList();
        if (map.Count > 0) tests = tests.Where(t => map.Any(m => m.TestCode == t.TestCode)).ToList();
        var p = order.Patient;
        return new AnalyzerOrderDto
        {
            Barcode = sample.Barcode, OrderNumber = order.OrderNumber, Priority = order.IsUrgentCito ? "S" : "R",
            SampleType = SampleTypeCode(sample.BiomaterialType?.Name),
            Patient = new AnalyzerOrderPatientDto
            {
                Id = order.PatientId, LastName = p?.LastName ?? "", FirstName = p?.Name ?? "", BirthDate = p?.Birthday, Gender = p?.Gender ?? "U",
                LastNameLatin = p?.LastNameLatin ?? TransliterationKmu2010.ToLatin(p?.LastName ?? ""), FirstNameLatin = p?.FirstNameLatin ?? TransliterationKmu2010.ToLatin(p?.Name ?? "")
            },
            Tests = tests.Select(t => new AnalyzerOrderTestDto { TestCode = t.TestCode, AnalyzerCode = map.FirstOrDefault(m => m.TestCode == t.TestCode)?.AnalyzerCode ?? t.TestCode }).ToList()
        };
    }

    public static string SampleTypeCode(string? biomaterialName)
    {
        var n = (biomaterialName ?? "").ToLowerInvariant();
        if (n.Contains("сеч")) return "Urine";
        if (n.Contains("сироват")) return "Serum";
        if (n.Contains("плазм")) return "Plasma";
        if (n.Contains("кров")) return "Blood";
        if (n.Contains("лікв")) return "CSF";
        return "Other";
    }

    /// <summary>
    /// FR-TND-034: коннектор передав завдання приладу — це початок аналітичного процесу для тестів проби, що чекають на цьому приладі.
    /// Час із повідомлення приладу (див. AcceptResultsAsync) пізніше має пріоритет; для повтору (RERUN) час перезаписується.
    /// </summary>
    public async Task<object> MarkDispatchedAsync(LabConnectorInstallation c, AnalyzerOrderDispatchedDto dto)
    {
        var analyzer = await _db.Analyzers.Include(a => a.ParameterMap).FirstOrDefaultAsync(a => a.Id == dto.AnalyzerId)
                       ?? throw new ValidationException($"Аналізатор {dto.AnalyzerId} не знайдено");
        if (analyzer.ConnectorId != null && analyzer.ConnectorId != c.Id) throw new ForbiddenConnectorException("Аналізатор належить іншій інсталяції коннектора");
        var at = dto.DispatchedAt == default ? DateTime.UtcNow : dto.DispatchedAt.ToUniversalTime();
        var mapped = analyzer.ParameterMap.Select(m => m.TestCode).ToHashSet();
        int marked = 0;
        foreach (var barcode in dto.Barcodes.Where(b => !string.IsNullOrWhiteSpace(b)).Distinct())
        {
            var sample = await _db.Samples.AsNoTracking().FirstOrDefaultAsync(s => s.Barcode == barcode);
            if (sample == null) continue;
            var tests = await _db.OrderTests.Where(t => t.SampleId == sample.Id
                && (t.Status == OrderTestStatuses.Pending || t.Status == OrderTestStatuses.InAnalysis || t.Status == OrderTestStatuses.Rerun)
                && (t.AssignedAnalyzerId == null || t.AssignedAnalyzerId == analyzer.Id)).ToListAsync();
            foreach (var t in tests.Where(t => mapped.Count == 0 || mapped.Contains(t.TestCode)))
            {
                if (t.AnalysisStartedAt != null && t.Status != OrderTestStatuses.Rerun) continue;
                t.AnalysisStartedAt = at; t.AnalysisStartSource = AnalysisStartSources.Dispatch; marked++;
            }
        }
        await _db.SaveChangesAsync();
        return new { marked, at };
    }

    public async Task<AnalyzerResultsAcceptedDto> AcceptResultsAsync(LabConnectorInstallation c, AnalyzerResultsBatchDto batch)
    {
        var analyzer = await _db.Analyzers.Include(a => a.ParameterMap).Include(a => a.AnalyzerType).FirstOrDefaultAsync(a => a.Id == batch.AnalyzerId)
                       ?? throw new ValidationException($"Аналізатор {batch.AnalyzerId} не знайдено");
        if (analyzer.ConnectorId != null && analyzer.ConnectorId != c.Id) throw new ForbiddenConnectorException("Аналізатор належить іншій інсталяції коннектора");
        analyzer.LastMessageAt = DateTime.UtcNow; analyzer.IsOnline = true; analyzer.OfflineSince = null;
        var since = analyzer.LastMessageAt.Value.AddMinutes(-2);
        if (!await _db.AnalyzerMessages.AnyAsync(m => m.AnalyzerId == analyzer.Id && m.Direction == "IN" && m.ReceivedAt >= since))
            _db.AnalyzerMessages.Add(new LabAnalyzerMessage
            {
                AnalyzerId = analyzer.Id, Direction = "IN", Protocol = "ASTM", ParsedOk = true, ReceivedAt = analyzer.LastMessageAt.Value, ResultsCount = batch.Results.Count,
                RawText = $"Прийнято результатів: {batch.Results.Count}" + (string.IsNullOrEmpty(batch.RawMessageId) ? "" : $" (повідомлення {batch.RawMessageId})")
            });
        var response = new AnalyzerResultsAcceptedDto { Accepted = batch.Results.Count };
        var byAlternate = new List<string>();
        var clinic = await _db.LabSettingsAsync() ?? new LabSettings();

        if (batch.IsQc && !clinic.ModuleQc)
        {
            foreach (var item in batch.Results)
                response.Unmatched.Add(new UnmatchedResultDto { Barcode = item.Barcode, AnalyzerCode = item.AnalyzerCode, Reason = $"Модуль «{LabModules.Label(LabModules.Qc)}» вимкнено в налаштуваннях клініки" });
            await _db.SaveChangesAsync();
            return response;
        }

        if (batch.IsQc)
        {
            foreach (var item in batch.Results)
            {
                var lot = item.QcLotNumber ?? item.Barcode;
                var material = await _db.QcMaterials.Include(m => m.Targets).FirstOrDefaultAsync(m => m.AnalyzerId == analyzer.Id && m.LotNumber == lot && m.IsActive);
                var (testCode, usedCode) = MapTestCode(analyzer, item.AnalyzerCode, item.AlternateCode);
                if (material == null || testCode == null || !material.Targets.Any(t => t.TestCode == testCode) || !TryParse(item.Value, out var qv))
                { response.Unmatched.Add(new UnmatchedResultDto { Barcode = item.Barcode, AnalyzerCode = item.AnalyzerCode, Reason = material == null ? $"Лот ВКЯ '{lot}' не знайдено" : "Немає цільового значення або нечислове значення" }); continue; }
                if (usedCode != item.AnalyzerCode) byAlternate.Add($"{item.AnalyzerCode} → {usedCode} ({testCode})");
                var factor = batch.ValuesConverted ? null : FindMapRow(analyzer, usedCode);
                var value = factor == null ? qv : qv * factor.Factor + factor.Offset;
                var r = await _qc.AddResultAsync(new QcResultRequest { QcMaterialId = material.Id, TestCode = testCode, MeasuredValue = value, RunAt = item.MeasuredAt ?? batch.ReceivedAt }, isSystem: true);
                response.Matched++; response.Created.Add(r.Id);
            }
            LogAlternateMatches(analyzer, batch, byAlternate);
            await _db.SaveChangesAsync();
            return response;
        }

        foreach (var item in batch.Results)
        {
            var (testCode, usedCode) = MapTestCode(analyzer, item.AnalyzerCode, item.AlternateCode);
            if (testCode == null)
            {
                var alt = string.IsNullOrWhiteSpace(item.AlternateCode) ? "" : $" (запасний код '{item.AlternateCode}' теж)";
                await StoreUnmatched(analyzer, batch, item, response, $"Код приладу '{item.AnalyzerCode}'{alt} не зіставлено з тестом"); continue;
            }
            if (usedCode != item.AnalyzerCode) byAlternate.Add($"{item.AnalyzerCode} → {usedCode} ({testCode})");
            var sample = await _db.Samples.AsNoTracking().FirstOrDefaultAsync(s => s.Barcode == item.Barcode);
            if (sample == null && _eqa != null && TryParse(item.Value, out var eqaValue))
            {
                // FR-TL-002: зразок ЗОЯ — службовий, без замовлення пацієнта; результат іде в раунд ЗОЯ
                var eqaRow = batch.ValuesConverted ? null : FindMapRow(analyzer, usedCode);
                if (await _eqa.TryAcceptConnectorResultAsync(analyzer.Id, item.Barcode, testCode, eqaRow == null ? eqaValue : eqaValue * eqaRow.Factor + eqaRow.Offset, item.MeasuredAt ?? batch.ReceivedAt))
                { response.Matched++; continue; }
            }
            if (sample == null) { await StoreUnmatched(analyzer, batch, item, response, $"Штрихкод '{item.Barcode}' не знайдено"); continue; }
            var clinicRule = await ClinicRuleRejectionAsync(clinic, sample.OrderId);
            if (clinicRule != null) { await StoreUnmatched(analyzer, batch, item, response, clinicRule); continue; }
            var test = await _db.OrderTests.Where(t => t.OrderId == sample.OrderId && t.TestCode == testCode && t.Status != OrderTestStatuses.Rejected)
                .OrderBy(t => t.SampleId == sample.Id ? 0 : 1).ThenBy(t => OrderTestStatuses.VerifiedAny.Contains(t.Status) ? 1 : 0).FirstOrDefaultAsync();
            if (test == null) { await StoreUnmatched(analyzer, batch, item, response, $"У замовленні немає тесту {testCode}"); continue; }
            // B2: дублікат — за всією історією тесту (поточний результат, усі спроби, історія подій), а не лише за поточним raw_message_id,
            // який виправлення працівника зберігає, але повторний розбір міг би обійти
            if (!string.IsNullOrEmpty(batch.RawMessageId) && await IsKnownMessageAsync(test.Id, batch.RawMessageId))
            { response.Duplicates++; continue; }
            if (OrderTestStatuses.VerifiedAny.Contains(test.Status)) { await StoreUnmatched(analyzer, batch, item, response, $"Тест {testCode} уже верифіковано — повтор потребує RERUN"); continue; }

            var mapRow = FindMapRow(analyzer, usedCode);
            double? numeric = null; string? text = null;
            if (TryParse(item.Value, out var v)) numeric = mapRow == null || batch.ValuesConverted ? v : v * mapRow.Factor + mapRow.Offset; else text = item.Value;
            try
            {
                var row = await _pipeline.ApplyAsync(new ResultEntry
                {
                    OrderTestId = test.Id, NumericValue = numeric, StringValue = text, Unit = mapRow?.UnitOverride ?? (numeric.HasValue ? null : item.Unit), AnalyzerId = analyzer.Id,
                    AnalyzerFlags = item.Flags, RawMessageId = batch.RawMessageId, MeasuredAt = item.MeasuredAt, IsSystem = true,
                    ValueIsFinal = true, AboveRange = numeric.HasValue && (item.Value ?? "").TrimStart().StartsWith('>')
                });
                response.Matched++; response.Created.Add(row.OrderTestId);
                // FR-TND-034: час початку аналітичного процесу з повідомлення приладу має пріоритет над часом передачі завдання
                if (item.StartedAt.HasValue) { test.AnalysisStartedAt = item.StartedAt.Value; test.AnalysisStartSource = AnalysisStartSources.Instrument; }
            }
            catch (LisException ex) { await StoreUnmatched(analyzer, batch, item, response, ex.Message); }
        }
        LogAlternateMatches(analyzer, batch, byAlternate);
        await _db.SaveChangesAsync();
        return response;
    }

    private async Task<bool> IsKnownMessageAsync(string orderTestId, string messageKey)
        => await _db.Results.AsNoTracking().AnyAsync(r => r.OrderTestId == orderTestId && r.RawMessageId == messageKey)
           || await _db.ResultAttempts.AsNoTracking().AnyAsync(x => x.OrderTestId == orderTestId && x.RawMessageId == messageKey)
           || await _db.ResultHistory.AsNoTracking().AnyAsync(h => h.OrderTestId == orderTestId && h.RawMessageId == messageKey);

    private static LabAnalyzerParameterMap? FindMapRow(LabAnalyzer analyzer, string code)
        => analyzer.ParameterMap.FirstOrDefault(m => m.AnalyzerCode.Equals(code, StringComparison.OrdinalIgnoreCase));

    private (string? TestCode, string UsedCode) MapTestCode(LabAnalyzer analyzer, string analyzerCode, string? alternateCode)
    {
        var primary = MapTestCode(analyzer, analyzerCode);
        if (primary != null || string.IsNullOrWhiteSpace(alternateCode)) return (primary, analyzerCode);
        var alt = MapTestCode(analyzer, alternateCode.Trim());
        return alt != null ? (alt, alternateCode.Trim()) : (null, analyzerCode);
    }

    private void LogAlternateMatches(LabAnalyzer analyzer, AnalyzerResultsBatchDto batch, List<string> byAlternate)
    {
        if (byAlternate.Count == 0) return;
        _db.AnalyzerMessages.Add(new LabAnalyzerMessage
        {
            AnalyzerId = analyzer.Id, Direction = "SYS", Protocol = analyzer.AnalyzerType?.ExchType ?? "ASTM", ParsedOk = true, ReceivedAt = DateTime.UtcNow, ResultsCount = byAlternate.Count,
            RawText = $"Основний код приладу не знайдено в parameterMap — зіставлено за запасною мнемонікою: {string.Join("; ", byAlternate)}"
                      + (string.IsNullOrEmpty(batch.RawMessageId) ? "" : $" (повідомлення {batch.RawMessageId})")
        });
    }

    private async Task<string?> ClinicRuleRejectionAsync(LabSettings clinic, string orderId)
    {
        if (clinic.ResultAcceptWindowDays <= 0 && !clinic.LockClosedOrders) return null;
        var order = await _db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => new { o.OrderNumber, o.OrderDatetime, o.Status }).FirstOrDefaultAsync();
        if (order == null) return null;
        if (clinic.LockClosedOrders && order.Status == OrderStatuses.Released)
            return $"Замовлення {order.OrderNumber} закрите (видане): запис результатів у закриті замовлення заборонено налаштуваннями клініки";
        if (clinic.ResultAcceptWindowDays > 0 && order.OrderDatetime < DateTime.UtcNow.AddDays(-clinic.ResultAcceptWindowDays))
        {
            var timeZone = await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync();
            return $"Замовлення {order.OrderNumber} від {order.OrderDatetime.ToLab(timeZone):dd.MM.yyyy} старше {clinic.ResultAcceptWindowDays} діб: результат приладу поза вікном прийому (налаштування клініки)";
        }
        return null;
    }

    private static bool TryParse(string? s, out double v) =>
        double.TryParse((s ?? "").Trim().Replace(',', '.').TrimStart('<', '>', ' '), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);

    private string? MapTestCode(LabAnalyzer analyzer, string analyzerCode)
    {
        var m = analyzer.ParameterMap.FirstOrDefault(x => x.AnalyzerCode.Equals(analyzerCode, StringComparison.OrdinalIgnoreCase));
        if (m != null) return m.TestCode;
        // fallback: LabReferenceLayer.analyzerCode → LabTestDefinition.code
        var byLayer = _db.ReferenceLayers.AsNoTracking().Where(l => l.AnalyzerCode == analyzerCode && l.IsActive).Select(l => l.TestCode).FirstOrDefault();
        if (byLayer != null) return byLayer;
        var byCode = _db.Tests.AsNoTracking().Where(t => t.Code == analyzerCode.ToUpper() && t.IsActive).Select(t => t.Code).FirstOrDefault();
        return byCode;
    }

    private async Task StoreUnmatched(LabAnalyzer analyzer, AnalyzerResultsBatchDto batch, AnalyzerResultItemDto item, AnalyzerResultsAcceptedDto response, string reason)
    {
        if (!string.IsNullOrEmpty(batch.RawMessageId)
            && await _db.UnmatchedResults.AnyAsync(u => u.AnalyzerId == analyzer.Id && u.RawMessageId == batch.RawMessageId && u.Barcode == item.Barcode && u.AnalyzerCode == item.AnalyzerCode))
        { response.Duplicates++; return; }
        _db.UnmatchedResults.Add(new LabUnmatchedResult
        {
            AnalyzerId = analyzer.Id, Barcode = item.Barcode, AnalyzerCode = item.AnalyzerCode, Value = item.Value, Unit = item.Unit, Flags = item.Flags,
            MeasuredAt = item.MeasuredAt, RawMessageId = batch.RawMessageId, Reason = reason, ReceivedAt = batch.ReceivedAt == default ? DateTime.UtcNow : batch.ReceivedAt
        });
        response.Unmatched.Add(new UnmatchedResultDto { Barcode = item.Barcode, AnalyzerCode = item.AnalyzerCode, Reason = reason });
    }

    public async Task<LabAnalyzerMessage> StoreMessageAsync(LabConnectorInstallation c, AnalyzerMessageLogDto dto)
    {
        var analyzer = await _db.Analyzers.FirstOrDefaultAsync(a => a.Id == dto.AnalyzerId) ?? throw new ValidationException($"Аналізатор {dto.AnalyzerId} не знайдено");
        // B2: повідомлення зі сталим ключем зберігається один раз (відтворення журналу коннектора не створює дублів)
        var key = string.IsNullOrWhiteSpace(dto.MessageKey) ? null : dto.MessageKey.Trim().ToLowerInvariant();
        if (key != null && key.Length > 64) throw ValidationException.Field("messageKey", "Ключ повідомлення задовгий (до 64 символів)");
        if (key != null)
        {
            var known = await _db.AnalyzerMessages.FirstOrDefaultAsync(m => m.AnalyzerId == analyzer.Id && m.MessageKey == key);
            if (known != null) return known;
        }
        var msg = new LabAnalyzerMessage { MessageKey = key, AnalyzerId = analyzer.Id, Direction = dto.Direction, Protocol = dto.Protocol, RawText = dto.RawText, ParsedOk = dto.ParsedOk, ReceivedAt = dto.ReceivedAt == default ? DateTime.UtcNow : dto.ReceivedAt, ResultsCount = dto.ResultsCount, Error = dto.Error };
        analyzer.LastMessageAt = msg.ReceivedAt;
        if (!string.IsNullOrEmpty(dto.Error)) analyzer.LastError = dto.Error;
        _db.AnalyzerMessages.Add(msg);
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException) when (key != null && _db.Database.CurrentTransaction == null)
        {
            // одночасна доставка того самого повідомлення (буфер коннектора + відтворення журналу): перемагає перший запис
            _db.Entry(msg).State = EntityState.Detached;
            var known = await _db.AnalyzerMessages.AsNoTracking().FirstOrDefaultAsync(m => m.AnalyzerId == analyzer.Id && m.MessageKey == key);
            if (known == null) throw;
            return known;
        }
        return msg;
    }

    public async Task StoreLogsAsync(LabConnectorInstallation c, ConnectorLogBatchDto batch)
    {
        foreach (var e in batch.Entries)
            _db.ConnectorLogs.Add(new LabConnectorLog { ConnectorId = c.Id, At = e.At == default ? DateTime.UtcNow : e.At, Level = e.Level, Message = e.Message, AnalyzerId = e.AnalyzerId });
        await _db.SaveChangesAsync();
    }
}

/// <summary>Стан шлюзу аналізаторів поточної організації (FR-GW-009).</summary>
public sealed record GatewayStatus(int AnalyzersOnline, int AnalyzersActive, int ConnectorsOnline, int ConnectorsTotal, string Label, string Level, DateTime CheckedAt,
    List<GatewayConnector> Connectors, List<GatewayAnalyzer> Analyzers);

public sealed record GatewayConnector(string Id, string Name, string Status, bool IsOnline, DateTime? LastHeartbeatAt, long? HeartbeatAgeSec, int BufferedCount, int HeartbeatIntervalSec);

public sealed record GatewayAnalyzer(string Id, string Code, string Name, string? ConnectorId, bool IsActive, bool IsOnline, DateTime? OfflineSince, DateTime? LastMessageAt, string? LastError);
