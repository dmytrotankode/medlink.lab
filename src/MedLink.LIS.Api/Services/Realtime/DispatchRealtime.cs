// Оновлення диспетчерського посту без опитування: хаб SignalR повідомляє підключені екрани організації, що дані змінилися.
// Саме повідомлення не містить даних — екран перечитує табло звичайним запитом (із перевіркою прав). Зміни групуються: не частіше ніж раз на ~1,5 с.
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Tenancy;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MedLink.LIS.Api.Services.Realtime;

public static class DispatchHubInfo
{
    public const string Path = "/api/v1/lab/hubs/dispatch";
    public const string Event = "boardChanged";
    public static string Group(string tenantId) => "tenant:" + tenantId;
}

/// <summary>Хаб табло: підключення можливе лише з вибраним профілем співробітника; з'єднання потрапляє в групу своєї організації.</summary>
[Microsoft.AspNetCore.Authorization.Authorize]
public sealed class DispatchHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var tenant = Context.GetHttpContext()?.RequestServices.GetService<ITenantContext>()?.TenantId;
        if (Context.User?.Identity?.IsAuthenticated != true || string.IsNullOrEmpty(tenant))
        {
            Context.Abort();
            return;
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, DispatchHubInfo.Group(tenant));
        await base.OnConnectedAsync();
    }
}

public interface IDispatchNotifier
{
    void Changed(string tenantId);
}

public sealed class DispatchNotifier : IDispatchNotifier
{
    private static readonly TimeSpan Window = TimeSpan.FromMilliseconds(1500);
    private readonly IHubContext<DispatchHub> _hub;
    private readonly ConcurrentDictionary<string, long> _versions = new();
    private readonly ConcurrentDictionary<string, bool> _scheduled = new();

    public DispatchNotifier(IHubContext<DispatchHub> hub) => _hub = hub;

    public void Changed(string tenantId)
    {
        if (!_scheduled.TryAdd(tenantId, true)) return; // відправка вже заплановано — зміни об'єднуються
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(Window);
                _scheduled.TryRemove(tenantId, out _);
                var version = _versions.AddOrUpdate(tenantId, 1, (_, v) => v + 1);
                await _hub.Clients.Group(DispatchHubInfo.Group(tenantId)).SendAsync(DispatchHubInfo.Event, version);
            }
            catch { _scheduled.TryRemove(tenantId, out _); /* сповіщення необов'язкове: екран оновиться за наступним перепідключенням */ }
        });
    }
}

/// <summary>Після збереження змін, що стосуються табла (направлення, проби, дослідження, результати, критичні значення, прилади, черга, передачі), будить хаб.</summary>
public sealed class DispatchChangeInterceptor : SaveChangesInterceptor
{
    private static readonly HashSet<Type> Watched = new()
    {
        typeof(LabOrder), typeof(LabOrderSample), typeof(LabOrderTest), typeof(LabTestResult), typeof(LabCriticalAlert), typeof(LabAnalyzer), typeof(LabQueueTicket), typeof(LabSampleLogistics)
    };
    private static readonly ConditionalWeakTable<DbContext, object> Pending = new();
    private readonly IDispatchNotifier _notifier;

    public DispatchChangeInterceptor(IDispatchNotifier notifier) => _notifier = notifier;

    private static void Capture(DbContext? ctx)
    {
        if (ctx == null) return;
        var touched = ctx.ChangeTracker.Entries().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && Watched.Contains(e.Entity.GetType()));
        if (touched) Pending.AddOrUpdate(ctx, new object());
    }

    private void Publish(DbContext? ctx)
    {
        if (ctx == null || !Pending.TryGetValue(ctx, out _)) return;
        Pending.Remove(ctx);
        try { if (ctx is LisDbContext lis) _notifier.Changed(lis.CurrentTenantId); } catch { /* контекст без організації (сід, службові операції) */ }
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result) { Capture(eventData.Context); return result; }
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) { Capture(eventData.Context); return new(result); }
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result) { Publish(eventData.Context); return result; }
    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default) { Publish(eventData.Context); return new(result); }
    public override void SaveChangesFailed(DbContextErrorEventData eventData) { if (eventData.Context != null) Pending.Remove(eventData.Context); }
    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default) { if (eventData.Context != null) Pending.Remove(eventData.Context); return Task.CompletedTask; }
}
