// Атомарний блок платформних операцій (міграція з TerraLab, перевірка відновлення копії): запит уже йде в транзакції організації
// (RunInTenantAsync), тож вкладений блок — точка збереження; поза транзакцією — звичайна транзакція.
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MedLink.LIS.Api.Services.Platform;

public static class PlatformNestedTransactionExtensions
{
    public static async Task<PlatformNestedTransaction> BeginPlatformNestedAsync(this LisDbContext db, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction is { } current)
        {
            var name = "lis_nested_" + Guid.NewGuid().ToString("N")[..8];
            await current.CreateSavepointAsync(name, ct);
            return new PlatformNestedTransaction(current, name, owns: false);
        }
        return new PlatformNestedTransaction(await db.Database.BeginTransactionAsync(ct), null, owns: true);
    }
}

/// <summary>Транзакція або точка збереження (див. BeginPlatformNestedAsync).</summary>
public sealed class PlatformNestedTransaction : IAsyncDisposable
{
    private readonly IDbContextTransaction _tx;
    private readonly string? _savepoint;
    private readonly bool _owns;
    private bool _done;
    internal PlatformNestedTransaction(IDbContextTransaction tx, string? savepoint, bool owns) { _tx = tx; _savepoint = savepoint; _owns = owns; }

    public async Task CommitAsync(CancellationToken ct = default)
    {
        if (_done) return; _done = true;
        if (_owns) await _tx.CommitAsync(ct); else await _tx.ReleaseSavepointAsync(_savepoint!, ct);
    }

    public async Task RollbackAsync(CancellationToken ct = default)
    {
        if (_done) return; _done = true;
        if (_owns) await _tx.RollbackAsync(ct); else await _tx.RollbackToSavepointAsync(_savepoint!, ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (!_done) await RollbackAsync(CancellationToken.None);
        if (_owns) await _tx.DisposeAsync();
    }
}
