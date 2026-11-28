// Пакет 3.10 «Платформа»: міграція з TerraLab (FR-TND-040),
// звірка парку приладів (FR-TND-042), боти підтримки Viber/Telegram — екран підтримки (FR-TND-043).
using System.Text;
using Core.Security;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Integ;
using MedLink.LIS.Api.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Controllers;

public sealed class TerraLabRunRequest
{
    public string? FileName { get; set; }
    /// <summary>Вміст файлу: JSON-пакет terralab-export або текстове вивантаження довідника («id|поле|поле»).</summary>
    public string? Content { get; set; }
    /// <summary>Для текстового вивантаження: tubes | methods | analyzerTypes.</summary>
    public string? Kind { get; set; }
    /// <summary>true (типово) — пробний прогін без запису.</summary>
    public bool DryRun { get; set; } = true;
}

/// <summary>Майстер «Міграція з TerraLab» (FR-TND-040): пробний прогін, звіт відповідностей, ідемпотентне застосування.</summary>
[Route("api/v1/lab/migration/terralab")]
public sealed class TerraLabMigrationController : LisControllerBase
{
    private readonly TerraLabMigrationService _svc;
    public TerraLabMigrationController(TerraLabMigrationService svc) => _svc = svc;

    [HttpGet("catalog")]
    [OperationRight(nameof(ApplicationOperations.LegacyMigrationManage))]
    public IActionResult Catalog() => Ok(TerraLabMigrationService.Catalog());

    [HttpGet("reports")]
    [OperationRight(nameof(ApplicationOperations.LegacyMigrationManage))]
    public async Task<IActionResult> Reports(CancellationToken ct) => Ok(await _svc.ListAsync(ct));

    [HttpGet("reports/{id}")]
    [OperationRight(nameof(ApplicationOperations.LegacyMigrationManage))]
    public async Task<IActionResult> Report(string id, CancellationToken ct) => Ok(await _svc.GetAsync(id, ct));

    [HttpPost("runs")]
    [OperationRight(nameof(ApplicationOperations.LegacyMigrationManage))]
    [RequestSizeLimit(64 * 1024 * 1024)]
    public async Task<IActionResult> Run([FromBody] TerraLabRunRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Content)) throw ValidationException.Field("content", "Додайте файл вивантаження TerraLab");
        return Ok(await _svc.RunAsync(req.Content, req.FileName, req.Kind, req.DryRun, ct));
    }
}

public sealed class FleetRunRequest { public string? Name { get; set; } public string? FileName { get; set; } public string? Csv { get; set; } public bool? Save { get; set; } }

/// <summary>Парк приладів замовника (FR-TND-042): звірка з каталогом профілів коннектора, паспорт приладу.</summary>
[Route("api/v1/lab/fleet")]
public sealed class FleetCheckController : LisControllerBase
{
    private readonly FleetCheckService _svc;
    public FleetCheckController(FleetCheckService svc) => _svc = svc;

    [HttpGet("template")]
    [OperationRight(nameof(ApplicationOperations.FleetCheckRun))]
    public IActionResult Template() => Ok(FleetCheckService.Template());

    [HttpGet("profiles")]
    [OperationRight(nameof(ApplicationOperations.FleetCheckRun))]
    public IActionResult Profiles() => Ok(FleetCheckService.Profiles());

    [HttpGet("checks")]
    [OperationRight(nameof(ApplicationOperations.FleetCheckRun))]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await _svc.ListAsync(ct));

    [HttpGet("checks/{id}")]
    [OperationRight(nameof(ApplicationOperations.FleetCheckRun))]
    public async Task<IActionResult> Get(string id, CancellationToken ct) => Ok(await _svc.GetAsync(id, ct));

    [HttpGet("checks/{id}/report.csv")]
    [OperationRight(nameof(ApplicationOperations.FleetCheckRun))]
    public async Task<IActionResult> Csv(string id, CancellationToken ct) => File(new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(await _svc.CsvAsync(id, ct))).ToArray(), "text/csv; charset=utf-8", "fleet-check.csv");

    [HttpPost("checks")]
    [OperationRight(nameof(ApplicationOperations.FleetCheckRun))]
    public async Task<IActionResult> Run([FromBody] FleetRunRequest req, CancellationToken ct) =>
        StatusCode(201, await _svc.RunAsync(new FleetCheckService.RunInput { Name = req.Name, FileName = req.FileName, Csv = req.Csv, Save = req.Save ?? true }, ct));

    /// <summary>Друкований паспорт приладу (HTML) за рядком звірки.</summary>
    [HttpGet("passport")]
    [OperationRight(nameof(ApplicationOperations.FleetCheckRun))]
    public async Task<IActionResult> Passport([FromQuery] string checkId, [FromQuery] int line, CancellationToken ct) =>
        Content(await _svc.PassportHtmlAsync(checkId, line, ct), "text/html; charset=utf-8");
}

/// <summary>Боти підтримки (FR-TND-043) на екрані підтримки: стан каналів, листування за зверненням, відповідь, реєстрація вебхука.</summary>
[Route("api/v1/lab/support")]
public sealed class SupportBotsController : LisControllerBase
{
    private readonly SupportBotService _svc;
    private readonly ITenantContext _tenant;
    public SupportBotsController(SupportBotService svc, ITenantContext tenant) { _svc = svc; _tenant = tenant; }

    [HttpGet("bots")]
    [OperationRight(nameof(ApplicationOperations.SupportManage))]
    public IActionResult Status() => Ok(_svc.Status());

    [HttpPost("bots/{channel}/webhook")]
    [OperationRight(nameof(ApplicationOperations.SupportManage))]
    public async Task<IActionResult> RegisterWebhook(string channel, CancellationToken ct) => Ok(await _svc.RegisterWebhookAsync(channel, _tenant.TenantId!, ct));

    [HttpGet("requests/{id}/messages")]
    [OperationRight(nameof(ApplicationOperations.SupportManage))]
    public async Task<IActionResult> Messages(string id, CancellationToken ct) => Ok(await _svc.MessagesAsync(id, ct));

    [HttpPost("requests/{id}/reply")]
    [OperationRight(nameof(ApplicationOperations.SupportManage))]
    public async Task<IActionResult> Reply(string id, [FromBody] SupportBotService.ReplyInput req, CancellationToken ct) => Ok(await _svc.ReplyAsync(id, req, ct));
}

/// <summary>
/// Вебхуки месенджерів (публічні: викликає Telegram/Viber). Організація — з адреси, справжність — за підписом (Telegram: секрет-заголовок,
/// Viber: HMAC-SHA256 тіла). Невірний підпис і канал «не підключено» відповідають однаково (404).
/// </summary>
[ApiController]
[Route("api/support-bots")]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class SupportBotWebhookController : ControllerBase
{
    private readonly SupportBotService _svc;
    private readonly LisDbContext _db;
    public SupportBotWebhookController(SupportBotService svc, LisDbContext db) { _svc = svc; _db = db; }

    [HttpPost("{channel}/{tenantId}")]
    [RequestSizeLimit(256 * 1024)]
    public async Task<IActionResult> Receive(string channel, string tenantId, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        await Request.Body.CopyToAsync(ms, ct);
        var body = ms.ToArray();
        var headers = Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString());
        // підпис перевіряється до будь-якого звернення до бази
        var chan = _svc.ChannelOf(channel);
        if (chan == null || !chan.IsConnected || !chan.VerifyWebhook(headers, body)) return NotFound();
        if (!Guid.TryParse(tenantId, out _)) return NotFound();
        var known = await _db.RunAsTenantEnumerationAsync(() => _db.Tenants.AsNoTracking().AnyAsync(t => t.Id == tenantId, ct), ct);
        if (!known) return NotFound();
        var handled = await _db.RunAsTenantAsync(tenantId, () => _svc.ReceiveAsync(channel, headers, body, ct), ct);
        return Ok(new { ok = true, handled });
    }
}
