// FR-REF-001: е-направлення (пошук і придатність), журнал направлень за типами
using Core.Security;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.EntityFrameworkCore;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class ReferralsController : LisControllerBase
{
    private readonly ReferralService _svc;
    private readonly LisDbContext _db;
    private readonly EhealthOptions _ehealth;
    public ReferralsController(ReferralService svc, LisDbContext db, EhealthOptions ehealth) { _svc = svc; _db = db; _ehealth = ehealth; }

    /// <summary>Журнал обміну з ЕСОЗ (запити API eHealth і відповіді; режим MOCK або LIVE).</summary>
    [HttpGet("ehealth/exchange-log")]
    public async Task<IActionResult> ExchangeLog([FromQuery] int take = 200) => Ok(new
    {
        mode = _ehealth.ModeName, baseUrl = _ehealth.BaseUrl,
        items = await _db.EhealthExchangeLog.AsNoTracking().OrderByDescending(l => l.At).Take(Math.Clamp(take, 1, 1000))
            .Select(l => new { l.Id, l.At, l.Mode, l.Method, l.Url, l.StatusCode, l.DurationMs, l.RequestJson, l.ResponseJson }).ToListAsync()
    });

    /// <summary>Пошук е-направлення за номером: дані, статус, придатність (активне, не погашене, не прострочене, не використане), профілі ЛІС для послуги.</summary>
    [HttpGet("referrals/ehealth/lookup")]
    [OperationRight(nameof(ApplicationOperations.ReferralsRead))]
    public async Task<IActionResult> Lookup([FromQuery] string number, [FromQuery] string? patientId, [FromServices] MisCatalogService catalog, [FromServices] EhealthPartyService parties)
    {
        if (string.IsNullOrWhiteSpace(number)) throw ValidationException.Field("number", "Вкажіть номер е-направлення");
        var res = await _svc.LookupAsync(number, patientId);
        // FR-MIS-020: коди інтервенцій, послуги ЛІС, готовність і показники, обрані лікарем
        var node = System.Text.Json.JsonSerializer.SerializeToNode(res, JsonDefaults.Options)!.AsObject();
        var interventions = await catalog.LookupInterventionsAsync(node["serviceCode"]?.GetValue<string>(), node["serviceName"]?.GetValue<string>(), node["id"]?.GetValue<string>());
        node["interventions"] = System.Text.Json.JsonSerializer.SerializeToNode(interventions, JsonDefaults.Options);
        // FR-TND-037: лікар-направник із е-направлення зіставляється з довідником ЛІС (збережене ручне зіставлення діє автоматично).
        // Ідентифікатор беремо з дзеркала направлення (RequesterId); без збігу з довідником відповідь matched=false, оператор зіставляє вручну.
        var requesterId = await _db.Referrals.AsNoTracking().Where(r => r.Id == node["id"]!.GetValue<string>()).Select(r => r.RequesterId).FirstOrDefaultAsync();
        node["requester"] = System.Text.Json.JsonSerializer.SerializeToNode(await parties.ResolveAsync(MedLink.LIS.Api.Data.Entities.PartyKinds.Doctor, requesterId), JsonDefaults.Options);
        return Ok(node);
    }

    /// <summary>Журнал направлень: замовлення з типом/номером направлення, направником, статусом ЕСОЗ; підсумок за типами.</summary>
    [HttpGet("referrals/journal")]
    [OperationRight(nameof(ApplicationOperations.ReferralsRead))]
    public async Task<IActionResult> Journal([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? type, [FromQuery] string? search)
        => Ok(await _svc.JournalAsync(from, to, type, search));
}
