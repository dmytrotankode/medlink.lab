// =============================================================================
// Блокування прогонів стенду: прокрутка вперед, «Повернути до вихідного стану» і «Підготовка стенду» не перетинаються.
// PostgreSQL — сеансове pg_try_advisory_lock(hashtext('lis-stand-roll-forward')) на окремому з'єднанні (діє між процесами й екземплярами),
// SQLite (розробка й тести) — семафор процесу. Друга спроба отримує 409 STAND_RUN_IN_PROGRESS.
// =============================================================================
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MedLink.LIS.Api.Services.Stand;

public sealed class StandRunLock : IAsyncDisposable
{
    public const string LockName = "lis-stand-roll-forward";
    public const string BusyCode = "STAND_RUN_IN_PROGRESS";

    private static readonly SemaphoreSlim Local = new(1, 1);
    private readonly NpgsqlConnection? _connection;
    private bool _released;

    private StandRunLock(NpgsqlConnection? connection) => _connection = connection;

    public static LisException Busy() =>
        new(409, "Стенд зайнятий", "Уже виконується прокрутка, підготовка або скидання стенду — дочекайтеся завершення") { Code = BusyCode };

    /// <summary>Спроба взяти блокування без очікування; null — зайнято.</summary>
    public static async Task<StandRunLock?> TryAcquireAsync(LisDbContext db, CancellationToken ct = default)
    {
        if (!await Local.WaitAsync(0, ct)) return null;
        if (!db.Database.IsNpgsql()) return new StandRunLock(null);
        NpgsqlConnection? connection = null;
        try
        {
            connection = new NpgsqlConnection(db.Database.GetConnectionString());
            await connection.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(hashtext(@name))", connection);
            cmd.Parameters.AddWithValue("name", LockName);
            if (await cmd.ExecuteScalarAsync(ct) is true) return new StandRunLock(connection);
            await connection.DisposeAsync();
            Local.Release();
            return null;
        }
        catch
        {
            if (connection != null) await connection.DisposeAsync();
            Local.Release();
            throw;
        }
    }

    /// <summary>Взяти блокування або 409 STAND_RUN_IN_PROGRESS.</summary>
    public static async Task<StandRunLock> AcquireOrThrowAsync(LisDbContext db, CancellationToken ct = default) =>
        await TryAcquireAsync(db, ct) ?? throw Busy();

    public async ValueTask DisposeAsync()
    {
        if (_released) return;
        _released = true;
        try
        {
            if (_connection != null)
            {
                await using (var cmd = new NpgsqlCommand("SELECT pg_advisory_unlock(hashtext(@name))", _connection))
                {
                    cmd.Parameters.AddWithValue("name", LockName);
                    await cmd.ExecuteScalarAsync();
                }
                await _connection.DisposeAsync();
            }
        }
        finally { Local.Release(); }
    }
}
