// Мікробіологія — розширення (FR-MIC-009…013): WHONET, експертні правила EUCAST, локалізація інфекції, профілі й імпорт мікробіологічних приладів.
// Перегляд — лабораторний персонал; довідники/правила/профілі — MicrobiologySettings; експорт WHONET — MicrobiologyWhonetExport;
// імпорт з приладу — MicrobiologyInstrumentImport; локалізація інфекції й скасування правила — CultureEdit / CultureAddSusceptibility (права посіву).
using System.Text;
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

[LabModule(LabModules.Microbiology)]
public sealed class MicrobiologyExtController : LisControllerBase
{
    private readonly MicrobiologyExtService _svc;
    public MicrobiologyExtController(MicrobiologyExtService svc) => _svc = svc;

    // ------------------------------------------------------------------ локалізація інфекції (FR-MIC-011)
    /// <summary>Локалізація, тип інфекції, дата госпіталізації, час взяття; «внутрішньолікарняна» — авто (&gt; 48 год) або вручну лікарем.</summary>
    [HttpPut("microbiology/cultures/{id}/infection")]
    [OperationRight(nameof(ApplicationOperations.CultureEdit))]
    public async Task<IActionResult> Infection(string id, [FromBody] InfectionRequest req) => Ok(await _svc.SaveInfectionAsync(id, req));

    [HttpGet("microbiology/infection-loci")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Loci() => Ok(await _svc.LociAsync());

    [HttpPost("microbiology/infection-loci")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologySettings))]
    public async Task<IActionResult> CreateLocus([FromBody] InfectionLocusRequest req) => StatusCode(201, await _svc.SaveLocusAsync(null, req));

    [HttpPut("microbiology/infection-loci/{id}")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologySettings))]
    public async Task<IActionResult> UpdateLocus(string id, [FromBody] InfectionLocusRequest req) => Ok(await _svc.SaveLocusAsync(id, req));

    // ------------------------------------------------------------------ експертні правила (FR-MIC-010)
    [HttpGet("microbiology/expert-rules")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Rules() => Ok(await _svc.RulesAsync());

    [HttpPost("microbiology/expert-rules")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologySettings))]
    public async Task<IActionResult> CreateRule([FromBody] ExpertRuleRequest req) => StatusCode(201, await _svc.SaveRuleAsync(null, req));

    [HttpPut("microbiology/expert-rules/{id}")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologySettings))]
    public async Task<IActionResult> UpdateRule(string id, [FromBody] ExpertRuleRequest req) => Ok(await _svc.SaveRuleAsync(id, req));

    [HttpDelete("microbiology/expert-rules/{id}")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologySettings))]
    public async Task<IActionResult> DeleteRule(string id) { await _svc.DeleteRuleAsync(id); return NoContent(); }

    /// <summary>Стартовий набір правил EUCAST (MRSA, природна стійкість Enterobacterales/ентерококів/P. aeruginosa, коментар ESBL).</summary>
    [HttpPost("microbiology/expert-rules/load-eucast-starter")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologySettings))]
    public async Task<IActionResult> LoadStarter() => Ok(await _svc.LoadStarterRulesAsync());

    [HttpPost("microbiology/isolates/{id}/apply-rules")]
    [OperationRight(nameof(ApplicationOperations.CultureAddSusceptibility))]
    public async Task<IActionResult> ApplyRules(string id) => Ok(await _svc.ApplyRulesAsync(id));

    /// <summary>Скасування застосованого експертного правила лікарем (причина обов'язкова).</summary>
    [HttpPost("microbiology/susceptibility/{id}/cancel-rule")]
    [OperationRight(nameof(ApplicationOperations.CultureAddSusceptibility))]
    public async Task<IActionResult> CancelRule(string id, [FromBody] Models.ReasonRequest req) => Ok(await _svc.CancelRuleAsync(id, req.Reason));

    // ------------------------------------------------------------------ зіставлення кодів (WHONET і прилади)
    [HttpGet("microbiology/code-maps")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Maps([FromQuery] string? scope, [FromQuery] string? kind) => Ok(await _svc.CodeMapsAsync(scope, kind));

    [HttpPost("microbiology/code-maps")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologySettings))]
    public async Task<IActionResult> SaveMap([FromBody] CodeMapRequest req) => Ok(await _svc.SaveCodeMapAsync(req));

    [HttpDelete("microbiology/code-maps/{id}")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologySettings))]
    public async Task<IActionResult> DeleteMap(string id) { await _svc.DeleteCodeMapAsync(id); return NoContent(); }

    // ------------------------------------------------------------------ WHONET (FR-MIC-009)
    /// <summary>Попередній перегляд експорту: колонки, рядки, незіставлені коди.</summary>
    [HttpGet("microbiology/whonet/preview")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologyWhonetExport))]
    public async Task<IActionResult> WhonetPreview([FromQuery] WhonetQuery q)
    {
        var e = await _svc.WhonetAsync(q);
        return Ok(new { columns = e.Columns, rows = e.Rows.Take(200), total = e.Rows.Count, unmapped = e.Unmapped });
    }

    /// <summary>Файл для BacLink: UTF-8, TAB або «;», перший рядок — заголовки; ПІБ не вивантажується (псевдонім).</summary>
    [HttpGet("microbiology/whonet/export")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologyWhonetExport))]
    public async Task<IActionResult> WhonetExport([FromQuery] WhonetQuery q)
    {
        var e = await _svc.WhonetAsync(q);
        Response.Headers["X-Whonet-Unmapped"] = e.Unmapped.Count.ToString();
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(e.Text)).ToArray(), "text/plain; charset=utf-8", $"whonet_{q.From:yyyyMMdd}_{q.To:yyyyMMdd}.txt");
    }

    // ------------------------------------------------------------------ прилади (FR-MIC-013)
    [HttpGet("microbiology/instrument-profiles")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Profiles() => Ok(await _svc.ProfilesAsync());

    [HttpPost("microbiology/instrument-profiles")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologySettings))]
    public async Task<IActionResult> CreateProfile([FromBody] InstrumentProfileRequest req) => StatusCode(201, await _svc.SaveProfileAsync(null, req));

    [HttpPut("microbiology/instrument-profiles/{id}")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologySettings))]
    public async Task<IActionResult> UpdateProfile(string id, [FromBody] InstrumentProfileRequest req) => Ok(await _svc.SaveProfileAsync(id, req));

    /// <summary>Імпорт файлу експорту приладу за профілем {profileCode, content}.</summary>
    [HttpPost("microbiology/instrument-import")]
    [OperationRight(nameof(ApplicationOperations.MicrobiologyInstrumentImport))]
    public async Task<IActionResult> Import([FromBody] InstrumentImportRequest req) => Ok(await _svc.ImportAsync(req));
}
