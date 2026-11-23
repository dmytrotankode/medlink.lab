using Core.Security;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Controllers;

[LabModule(LabModules.BloodGroupJournal)]
public sealed class BloodGroupJournalController : LisControllerBase
{
    private readonly BloodGroupJournalService _svc;
    public BloodGroupJournalController(BloodGroupJournalService svc) => _svc = svc;

    [HttpGet("reports/blood-group-journal")]
    [OperationRight(nameof(ApplicationOperations.BloodGroupJournalRead))]
    public async Task<IActionResult> Journal([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string format = "json")
    {
        var fmt = (format ?? "json").ToLowerInvariant();
        if (fmt is not ("json" or "csv" or "pdf")) throw ValidationException.Field("format", "Формат: json, csv або pdf");
        var j = await _svc.BuildAsync(from, to, fmt);
        var stamp = $"{j.From:yyyyMMdd}-{j.To:yyyyMMdd}";
        return fmt switch
        {
            "csv" => File(BloodGroupJournalService.ToCsv(j), "text/csv; charset=utf-8", $"blood-group-journal-{stamp}.csv"),
            "pdf" => File(BloodGroupJournalService.ToPdf(j), "application/pdf", $"blood-group-journal-{stamp}.pdf"),
            _ => Ok(j)
        };
    }
}

public sealed class MisLinkController : LisControllerBase
{
    private readonly LisDbContext _db;
    public MisLinkController(LisDbContext db) => _db = db;

    [HttpGet("orders/{id}/mis-link")]
    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    public async Task<IActionResult> Link(string id)
    {
        var template = await _db.Settings.AsNoTracking().Select(s => s.MisOpenUrlTemplate).FirstOrDefaultAsync();
        var o = await _db.Orders.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Id, x.PatientId, x.MisHospitalizationId, x.MisReferralId }).FirstOrDefaultAsync()
            ?? throw NotFoundException.For("Замовлення", id);
        var r = MisOpenUrl.Build(template, o.PatientId, o.Id, o.MisHospitalizationId ?? o.MisReferralId);
        return Ok(new { enabled = r.Enabled, available = r.Available, url = r.Url, reason = r.Reason, missing = r.Missing });
    }
}
