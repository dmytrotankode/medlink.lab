// Аналізатори (CRUD, журнал обміну, симулятор, попередній перегляд замовлення), інсталяції коннекторів, API коннектора
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Core.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class AnalyzersController : LisControllerBase
{
    private readonly AnalyzerService _analyzers;
    public AnalyzersController(AnalyzerService analyzers) => _analyzers = analyzers;

    [HttpGet("analyzers")]
    public async Task<IActionResult> List([FromQuery] bool? isActive) => Ok(await _analyzers.ListAsync(isActive));

    [HttpGet("analyzers/{id}")]
    public async Task<IActionResult> Get(string id) => Ok(await _analyzers.GetAsync(id));

    [HttpPost("analyzers")]
    [OperationRight(nameof(ApplicationOperations.AnalyzerCreate))]
    public async Task<IActionResult> Create([FromBody] AnalyzerRequest req) => StatusCode(201, await _analyzers.CreateAsync(req));

    [HttpPut("analyzers/{id}")]
    [OperationRight(nameof(ApplicationOperations.AnalyzerUpdate))]
    public async Task<IActionResult> Update(string id, [FromBody] AnalyzerRequest req) => Ok(await _analyzers.UpdateAsync(id, req));

    [HttpDelete("analyzers/{id}")]
    [OperationRight(nameof(ApplicationOperations.AnalyzerDelete))]
    public async Task<IActionResult> Delete(string id) { await _analyzers.DeleteAsync(id); return NoContent(); }

    /// <summary>Журнал обміну (повний сирий текст повідомлень).</summary>
    [HttpGet("analyzers/{id}/messages")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Messages(string id, [FromQuery] string? direction, [FromQuery] PagingQuery paging) => Ok(await _analyzers.MessagesAsync(id, direction, paging));

    [HttpDelete("analyzers/{id}/messages/{messageId}")]
    [OperationRight(nameof(ApplicationOperations.AnalyzerMessageDelete))]
    public async Task<IActionResult> DeleteMessage(string id, string messageId) { await _analyzers.DeleteMessageAsync(id, messageId); return NoContent(); }

    /// <summary>Парсинг тестового повідомлення (ASTM/HL7) без збереження.</summary>
    [HttpPost("analyzers/{id}/simulate")]
    [OperationRight(nameof(ApplicationOperations.AnalyzersRead))]
    public async Task<IActionResult> Simulate(string id, [FromBody] SimulateRequest req) => Ok(await _analyzers.SimulateAsync(id, req.RawMessage));

    /// <summary>Згенерований текст замовлення для приладу за штрихкодом (налагодження).</summary>
    [HttpGet("analyzers/{id}/order-preview/{barcode}")]
    [OperationRight(nameof(ApplicationOperations.AnalyzersRead))]
    public async Task<IActionResult> OrderPreview(string id, string barcode) => Ok(await _analyzers.OrderPreviewAsync(id, barcode));
}

public sealed class SimulateRequest { public string RawMessage { get; set; } = ""; }

public sealed class ConnectorsController : LisControllerBase
{
    private readonly ConnectorService _connectors;
    private readonly IConfiguration _config;
    public ConnectorsController(ConnectorService connectors, IConfiguration config) { _connectors = connectors; _config = config; }

    [HttpGet("connectors")]
    public async Task<IActionResult> List() => Ok(await _connectors.ListAsync());

    /// <summary>FR-GW-009: бейдж шапки «Шлюз аналізаторів: Онлайн (N/M)» — прилади на зв'язку / активні прилади.</summary>
    [HttpGet("gateway/status")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> GatewayStatus()
    {
        var s = await _connectors.GatewayStatusAsync();
        return Ok(new { s.AnalyzersOnline, s.AnalyzersActive, s.ConnectorsOnline, s.ConnectorsTotal, s.Label, s.Level, s.CheckedAt });
    }

    [HttpGet("connectors/{id}")]
    [OperationRight(nameof(ApplicationOperations.AnalyzersRead))]
    public async Task<IActionResult> Get(string id) => Ok(await _connectors.GetAsync(id));

    /// <summary>Створити інсталяцію → {id, installKey, setupCommand}.</summary>
    [HttpPost("connectors")]
    [OperationRight(nameof(ApplicationOperations.ConnectorCreate))]
    public async Task<IActionResult> Create([FromBody] ConnectorCreateRequest req) => StatusCode(201, await _connectors.CreateAsync(req));

    [HttpPut("connectors/{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] ConnectorCreateRequest req) => Ok(await _connectors.UpdateAsync(id, req));

    [HttpDelete("connectors/{id}")]
    public async Task<IActionResult> Delete(string id) { await _connectors.DeleteAsync(id); return NoContent(); }

    [HttpPost("connectors/{id}/disable")]
    public async Task<IActionResult> Disable(string id) => Ok(await _connectors.TransitionAsync(id, ConnectorActions.Disable));

    [HttpPost("connectors/{id}/enable")]
    public async Task<IActionResult> Enable(string id) => Ok(await _connectors.TransitionAsync(id, ConnectorActions.Enable));

    [HttpPost("connectors/{id}/mark-offline")]
    public async Task<IActionResult> MarkOffline(string id) => Ok(await _connectors.TransitionAsync(id, ConnectorActions.MarkOffline));

    /// <summary>Перевипуск apiKey (повертається один раз).</summary>
    [HttpPost("connectors/{id}/rotate-key")]
    public async Task<IActionResult> RotateKey(string id) => Ok(await _connectors.RotateKeyAsync(id));

    [HttpPost("connectors/{id}/commands")]
    [OperationRight(nameof(ApplicationOperations.ConnectorCommand))]
    public async Task<IActionResult> Command(string id, [FromBody] ConnectorCommandDto cmd) { await _connectors.QueueCommandAsync(id, cmd.Type, cmd.Payload); return Accepted(); }

    /// <summary>ZIP (FR-GW-010): appsettings.json у форматі коннектора (Server.BaseUrl, Server.InstallKey, Local.ConnectorName), README_UA.md, скрипти встановлення; без apiKey.
    /// Містить ключ інсталяції, тому лише з правом створення інсталяції (T-542), а не перегляду.</summary>
    [HttpGet("connectors/{id}/download")]
    [OperationRight(nameof(ApplicationOperations.ConnectorCreate))]
    public async Task<IActionResult> Download(string id)
    {
        var serverUrl = _config["Lab:PublicBaseUrl"] ?? $"{Request.Scheme}://{Request.Host}";
        var bytes = await _connectors.DownloadZipAsync(id, serverUrl.TrimEnd('/'));
        return File(bytes, "application/zip", $"medlink-labconnector-{id}.zip");
    }

    /// <summary>Програми для підключення приладів (Windows/Linux) з каталогу Lab:InstallerDir.</summary>
    [HttpGet("connector-installers")]
    [OperationRight(nameof(ApplicationOperations.ConnectorCreate))]
    public IActionResult Installers() => Ok(ConnectorInstallerCatalog.List(_config));

    [HttpGet("connector-installers/{id}/download")]
    [OperationRight(nameof(ApplicationOperations.ConnectorCreate))]
    public IActionResult InstallerDownload(string id)
    {
        var path = ConnectorInstallerCatalog.FilePath(_config, id, out var item);
        return path == null ? throw NotFoundException.For("Програма для підключення приладів", id) : PhysicalFile(path, "application/octet-stream", item!.FileName);
    }

    [HttpGet("connectors/{id}/logs")]
    [OperationRight(nameof(ApplicationOperations.AnalyzersRead))]
    public async Task<IActionResult> Logs(string id, [FromQuery] PagingQuery paging) => Ok(await _connectors.LogsAsync(id, paging));
}

/// <summary>API коннектора (авторизація X-MedLink-ApiKey; /register — за install key).</summary>
[Microsoft.AspNetCore.Authorization.AllowAnonymous]
[ServiceFilter(typeof(ConnectorApiKeyFilter))]
public sealed class ConnectorApiController : LisControllerBase
{
    private readonly ConnectorService _connectors;
    private readonly IConfiguration _config;
    public ConnectorApiController(ConnectorService connectors, IConfiguration config) { _connectors = connectors; _config = config; }

    [HttpPost("connector/register")]
    [AllowWithoutApiKey]
    public async Task<IActionResult> Register([FromBody] ConnectorRegisterRequest req) => Ok(await _connectors.RegisterAsync(req));

    [HttpGet("connector/config")]
    public async Task<IActionResult> Config() => Ok(await _connectors.ConfigAsync(HttpContext.CurrentConnector()));

    [HttpPost("connector/heartbeat")]
    public async Task<IActionResult> Heartbeat([FromBody] ConnectorHeartbeatRequest req) => Ok(await _connectors.HeartbeatAsync(HttpContext.CurrentConnector(), req));

    [HttpGet("connector/orders/by-barcode/{barcode}")]
    public async Task<IActionResult> OrderByBarcode(string barcode, [FromQuery] string? analyzerId)
        => Ok(await _connectors.OrderByBarcodeAsync(HttpContext.CurrentConnector(), barcode, analyzerId) ?? throw NotFoundException.For("Замовлення для штрихкоду", barcode));

    [HttpGet("connector/orders/pending")]
    public async Task<IActionResult> Pending([FromQuery] string? analyzerId, [FromQuery] bool receivedOnly = false)
        => Ok(await _connectors.PendingOrdersAsync(HttpContext.CurrentConnector(), analyzerId, receivedOnly));

    /// <summary>Активні контрольні матеріали ВКЯ приладу з цілями в одиницях приладу (лоти, якими прилад запускає контроль).</summary>
    [HttpGet("connector/qc/materials")]
    public async Task<IActionResult> QcMaterials([FromQuery] string? analyzerId) => Ok(await _connectors.QcMaterialsAsync(HttpContext.CurrentConnector(), analyzerId));

    /// <summary>FR-TND-034: завдання передано приладу (початок аналітичного процесу).</summary>
    [HttpPost("connector/orders/dispatched")]
    public async Task<IActionResult> Dispatched([FromBody] AnalyzerOrderDispatchedDto dto) => Ok(await _connectors.MarkDispatchedAsync(HttpContext.CurrentConnector(), dto));

    /// <summary>FR-TND-035: маніфест останнього пакета в каналі оновлень (204 — канал порожній).</summary>
    [HttpGet("connector/update/latest")]
    public IActionResult UpdateLatest() { var m = ConnectorUpdateChannel.Latest(_config); return m == null ? NoContent() : Ok(m); }

    /// <summary>FR-TND-035: завантаження пакета оновлення.</summary>
    [HttpGet("connector/update/package/{version}/{fileName}")]
    public IActionResult UpdatePackage(string version, string fileName)
    {
        var path = ConnectorUpdateChannel.PackagePath(_config, version, fileName);
        return path == null ? throw NotFoundException.For("Пакет оновлення", $"{version}/{fileName}") : PhysicalFile(path, "application/zip", fileName);
    }

    /// <summary>Результати з приладу — той самий конвеєр, що й ручне введення; невідомі → unmatched.</summary>
    [HttpPost("connector/results")]
    public async Task<IActionResult> Results([FromBody] AnalyzerResultsBatchDto batch) => Ok(await _connectors.AcceptResultsAsync(HttpContext.CurrentConnector(), batch));

    [HttpPost("connector/messages")]
    public async Task<IActionResult> Messages([FromBody] AnalyzerMessageLogDto dto) { var m = await _connectors.StoreMessageAsync(HttpContext.CurrentConnector(), dto); return Accepted(new { id = m.Id }); }

    [HttpPost("connector/logs")]
    public async Task<IActionResult> Logs([FromBody] ConnectorLogBatchDto batch) { await _connectors.StoreLogsAsync(HttpContext.CurrentConnector(), batch); return Accepted(); }
}
