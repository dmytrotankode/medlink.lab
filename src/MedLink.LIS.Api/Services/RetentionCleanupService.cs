// Фонове очищення: lab_analyzer_message (Lab:MessageRetentionDays, типово 90) та lab_connector_log (Lab:ConnectorLogRetentionDays, типово 90)
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class RetentionCleanupService : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IConfiguration _config;
    private readonly ILogger<RetentionCleanupService> _logger;

    public RetentionCleanupService(IServiceScopeFactory scopes, IConfiguration config, ILogger<RetentionCleanupService> logger)
    {
        _scopes = scopes; _config = config; _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(Math.Max(5, _config.GetValue<int?>("Lab:RetentionCleanupIntervalMinutes") ?? 360));
        // перший запуск — через хвилину після старту, щоб не конкурувати із сідером
        try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); } catch (OperationCanceledException) { return; }
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (Exception ex) { _logger.LogError(ex, "Помилка очищення журналів за політикою зберігання"); }
            try { await Task.Delay(interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }

    public Task<(int messages, int logs)> RunOnceAsync(CancellationToken ct = default) => RunAsync(null, ct);

    public Task<(int messages, int logs)> RunForTenantAsync(string tenantId, CancellationToken ct = default) => RunAsync(tenantId, ct);

    private async Task<(int messages, int logs)> RunAsync(string? onlyTenantId, CancellationToken ct)
    {
        var messageDays = _config.GetValue<int?>("Lab:MessageRetentionDays") ?? 90;
        var logDays = _config.GetValue<int?>("Lab:ConnectorLogRetentionDays") ?? 90;
        var linkedYears = Math.Max(1, _config.GetValue<int?>("Lab:LinkedMessageRetentionYears") ?? 5);
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var now = DateTime.UtcNow;
        var linkedCutoff = now.AddYears(-linkedYears);
        var messages = 0;
        var logs = 0;
        var tenantIds = onlyTenantId != null ? new List<string> { onlyTenantId } : await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct), ct);
        await Tenancy.TenantPass.SumAsync(tenantIds, _logger, "очищення журналів", async tenantId =>
        {
            await db.RunAsTenantAsync(tenantId, async () =>
            {
                // B5: повідомлення, з яких отримано результати, не видаляються за 90-денним строком — лише після строку зберігання пов'язаних даних
                messages += messageDays > 0 ? await db.AnalyzerMessages.Where(m => m.ReceivedAt < now.AddDays(-messageDays)
                    && (m.MessageKey == null || m.ReceivedAt < linkedCutoff
                        || !(db.Results.Any(r => r.RawMessageId == m.MessageKey) || db.ResultAttempts.Any(a => a.RawMessageId == m.MessageKey) || db.ResultHistory.Any(h => h.RawMessageId == m.MessageKey))))
                    .ExecuteDeleteAsync(ct) : 0;
                logs += logDays > 0 ? await db.ConnectorLogs.Where(l => l.At < now.AddDays(-logDays)).ExecuteDeleteAsync(ct) : 0;
            }, ct);
            return 0;
        }, onlyTenantId == null, ct);
        if (messages + logs > 0) _logger.LogInformation("Очищення журналів: видалено {Messages} повідомлень аналізаторів та {Logs} записів логів коннектора", messages, logs);
        return (messages, logs);
    }
}
