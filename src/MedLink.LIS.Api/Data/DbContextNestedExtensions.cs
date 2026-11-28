// Вкладена транзакція для демо-сидерів пакета 3.8: у межах RunAsTenantAsync — точка збереження, інакше власна транзакція.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MedLink.LIS.Api.Data;

public static class DbContextNestedExtensions
{
    public static async Task<NestedTransaction> BeginNestedAsync(this LisDbContext db, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction is { } current)
        {
            var name = "lis_nested_" + Guid.NewGuid().ToString("N")[..8];
            await current.CreateSavepointAsync(name, ct);
            return new NestedTransaction(current, name, owns: false);
        }
        return new NestedTransaction(await db.Database.BeginTransactionAsync(ct), null, owns: true);
    }
}

/// <summary>Транзакція або точка збереження (див. BeginNestedAsync).</summary>
public sealed class NestedTransaction : IAsyncDisposable
{
    private readonly IDbContextTransaction _tx;
    private readonly string? _savepoint;
    private readonly bool _owns;
    private bool _done;
    internal NestedTransaction(IDbContextTransaction tx, string? savepoint, bool owns) { _tx = tx; _savepoint = savepoint; _owns = owns; }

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
