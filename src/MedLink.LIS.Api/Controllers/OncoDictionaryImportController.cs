// Імпорт лабораторних довідників Онкоцентру (lik_kha_oco): два JSON-вивантаження, попередній перегляд ?dryRun=true.
using Core.Security;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Integ.Onco;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class OncoDictionaryImportController : LisControllerBase
{
    private readonly OncoDictionaryImportService _svc;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    private readonly LisDbContext _db;
    public OncoDictionaryImportController(OncoDictionaryImportService svc, IRolePolicy policy, IAuditService audit, LisDbContext db) { _svc = svc; _policy = policy; _audit = audit; _db = db; }

    /// <summary>
    /// Імпорт довідників Онкоцентру: multipart/form-data, файли «local» (1_local_analyzer_services.json) і/або «ehealth» (2_ehealth_lab_services.json).
    /// За замовчуванням dryRun=true — повний прогін у транзакції з відкотом і звітом. Права: імпорт довідників, спільні довідники, норми.
    /// </summary>
    [HttpPost("dictionaries/import/onco")]
    [OperationRight(nameof(ApplicationOperations.DictionaryImport))]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(40_000_000)]
    public async Task<IActionResult> Import([FromQuery] bool dryRun = true, [FromQuery] bool observationTests = true, CancellationToken ct = default)
    {
        _policy.Require(nameof(ApplicationOperations.SharedDictionaryEntryCreate));
        _policy.Require(nameof(ApplicationOperations.NormsEdit));
        var form = await Request.ReadFormAsync(ct);
        async Task<OncoPackage?> Read(string field, string kind)
        {
            var file = form.Files.GetFile(field);
            if (file == null) return null;
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            return OncoPackage.Parse(kind, ms.ToArray());
        }
        var local = await Read("local", "local");
        var ehealth = await Read("ehealth", "ehealth");
        if (local == null && ehealth == null) throw new ValidationException("Файли не передано (поля form-data «local» і/або «ehealth»)");
        var report = await _svc.RunAsync(local, ehealth, new OncoImportOptions { DryRun = dryRun, ObservationTests = observationTests }, ct);
        _audit.Log(dryRun ? "ONCO_IMPORT_DRY_RUN" : "ONCO_IMPORT_APPLY", "lab_test_definition", null, null, new { report.Status, report.Files, totals = report.Totals });
        await _db.SaveChangesAsync(ct);
        return Ok(report);
    }
}
