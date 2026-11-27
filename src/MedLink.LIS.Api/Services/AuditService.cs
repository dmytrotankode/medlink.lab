// Аудит: кожна мутація пише lab_audit_log (userId, action, entity, entityId, before/after JSON, at, ip)
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;

namespace MedLink.LIS.Api.Services;

public interface IAuditService
{
    void Log(string action, string entity, string? entityId, object? before = null, object? after = null, string? comment = null);
    /// <summary>
    /// Журнал доступу до результатів (FR-GAP-005, 004.6): перегляд, друк, експорт, видача за кодом. Хто, коли, з якої адреси, яке замовлення.
    /// Якщо в контексті немає інших незбережених змін — зберігає одразу (GET-запити); інакше — разом з основною транзакцією.
    /// </summary>
    Task LogAccessAsync(string action, string channel, string? orderId, IEnumerable<string>? testCodes = null, bool confidential = false, string? comment = null);
}

public sealed class AuditService : IAuditService
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        MaxDepth = 8
    };

    private readonly LisDbContext _db;
    private readonly ICurrentEmployee _current;

    public AuditService(LisDbContext db, ICurrentEmployee current)
    {
        _db = db;
        _current = current;
    }

    /// <summary>Додає запис аудиту до ChangeTracker; збереження — разом із основною транзакцією.</summary>
    public void Log(string action, string entity, string? entityId, object? before = null, object? after = null, string? comment = null)
    {
        _db.AuditLog.Add(new LabAuditLog
        {
            UserId = _current.EmployeeId,
            UserName = _current.FullName,
            Action = action,
            Entity = entity,
            EntityId = entityId,
            BeforeJson = before == null ? null : Safe(before),
            AfterJson = after == null ? null : Safe(after),
            At = DateTime.UtcNow,
            Ip = _current.Ip,
            Comment = comment
        });
    }

    public async Task LogAccessAsync(string action, string channel, string? orderId, IEnumerable<string>? testCodes = null, bool confidential = false, string? comment = null)
    {
        var saveNow = !_db.ChangeTracker.HasChanges();
        var order = orderId == null ? null : await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
            Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsNoTracking(_db.Orders).Where(o => o.Id == orderId).Select(o => new { o.OrderNumber, o.PatientId, o.IsAnonymous, o.AnonymousCode }));
        var codes = testCodes == null ? null : string.Join(",", testCodes.Distinct());
        _db.ResultAccessLog.Add(new LabResultAccessLog
        {
            At = DateTime.UtcNow, EmployeeId = string.IsNullOrEmpty(_current.EmployeeId) ? null : _current.EmployeeId, EmployeeName = _current.FullName,
            OrderId = orderId, OrderNumber = order?.OrderNumber, PatientId = order?.PatientId, Action = action, Channel = channel.Length > 32 ? channel[..32] : channel,
            TestCodes = codes == null ? null : codes.Length > 1024 ? codes[..1024] : codes, IsConfidential = confidential || order?.IsAnonymous == true,
            AnonymousCode = order?.AnonymousCode, Ip = _current.Ip, Comment = comment == null ? null : comment.Length > 512 ? comment[..512] : comment
        });
        if (saveNow) await _db.SaveChangesAsync();
    }

    private static string Safe(object o)
    {
        try { return JsonSerializer.Serialize(o, Options); }
        catch { return o.ToString() ?? ""; }
    }
}
