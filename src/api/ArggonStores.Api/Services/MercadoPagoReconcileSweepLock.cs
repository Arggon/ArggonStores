using System.Data;
using System.Threading;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Api.Services;

/// <summary>
/// #1089 P3: cross-replica lease for <see cref="MercadoPagoOrderReconcileService"/> sweeps.
/// Session <c>pg_try_advisory_lock</c> on a dedicated connection held for the sweep duration.
/// </summary>
public interface IMercadoPagoReconcileSweepLock
{
    /// <summary>
    /// Try to acquire the sweep lease. Returns a handle that releases the lock on dispose,
    /// or <c>null</c> when another replica already holds it.
    /// </summary>
    Task<IAsyncDisposable?> TryAcquireAsync(CancellationToken cancellationToken);
}

/// <summary>Postgres session advisory lock for MP order reconcile sweeps (#1089 P3).</summary>
public sealed class PostgresMercadoPagoReconcileSweepLock(IServiceScopeFactory scopeFactory)
    : IMercadoPagoReconcileSweepLock
{
    /// <summary>
    /// Stable key distinct from migration locks (759xxxx). 748 = reconcile job, 1089 = Security P3.
    /// </summary>
    public const long AdvisoryLockKey = 748_1089L;

    public async Task<IAsyncDisposable?> TryAcquireAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var connectionString = db.Database.GetConnectionString()
            ?? throw new InvalidOperationException("PosDbContext has no connection string for reconcile sweep lock.");

        // Dedicated connection: work scopes open their own connections; the lease must stay
        // on this session until the sweep finishes (session-level advisory lock).
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT pg_try_advisory_lock(@key)";
            cmd.Parameters.AddWithValue("key", AdvisoryLockKey);
            var scalar = await cmd.ExecuteScalarAsync(cancellationToken);
            var acquired = scalar is true || (scalar is bool b && b);
            if (!acquired)
            {
                await connection.DisposeAsync();
                return null;
            }

            return new Lease(connection, AdvisoryLockKey);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private sealed class Lease(NpgsqlConnection connection, long key) : IAsyncDisposable
    {
        private NpgsqlConnection? _connection = connection;

        public async ValueTask DisposeAsync()
        {
            var conn = Interlocked.Exchange(ref _connection, null);
            if (conn is null)
            {
                return;
            }

            try
            {
                if (conn.State == ConnectionState.Open)
                {
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT pg_advisory_unlock(@key)";
                    cmd.Parameters.AddWithValue("key", key);
                    await cmd.ExecuteScalarAsync();
                }
            }
            finally
            {
                await conn.DisposeAsync();
            }
        }
    }
}
