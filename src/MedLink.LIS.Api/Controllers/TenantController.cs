using Core.Security;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Controllers;

public sealed class TenantController : LisControllerBase
{
    private readonly LisDbContext _db;
    public TenantController(LisDbContext db) => _db = db;

    [HttpGet("context/tenant")]
    [OperationRight(nameof(ApplicationOperations.TenantContextRead))]
    public async Task<IActionResult> Current()
    {
        var tenant = await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => new { t.Name, t.Type, t.TimeZone }).FirstOrDefaultAsync();
        return Ok(new { tenantId = _db.CurrentTenantId, tenantName = tenant?.Name, tenantType = tenant?.Type, timeZone = tenant?.TimeZone });
    }
}
