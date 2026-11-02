using System.Data;
using System.Threading;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Api.Services;

/// <summary>
/// #1089 P3: cross-replica lease for <see cref="MercadoPagoOrderReconcileService"/> sweeps.
/// Session <c>pg_try_advisory_lock</c> on a dedicated <c>Pooling=false</c> connection held for the
/// sweep duration (work spans many scopes/transactions — transaction advisory locks do not fit).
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
        var baseConnectionString = db.Database.GetConnectionString()
            ?? throw new InvalidOperationException("PosDbContext has no connection string for reconcile sweep lock.");

        // Dedicated non-pooled connection: session locks must not return to the app pool if
        // unlock fails (Reviewer M1 / Architect H1). Multiplexing=false keeps one backend session.
        var csb = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Pooling = false,
            Multiplexing = false,
        };
        var connection = new NpgsqlConnection(csb.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        var acquired = false;
        var transferredToLease = false;
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT pg_try_advisory_lock(@key)";
            cmd.Parameters.AddWithValue("key", AdvisoryLockKey);
            var scalar = await cmd.ExecuteScalarAsync(cancellationToken);
            acquired = scalar is true || (scalar is bool b && b);
            if (!acquired)
            {
                await connection.DisposeAsync();
                return null;
            }

            var lease = new Lease(connection, AdvisoryLockKey);
            transferredToLease = true;
            return lease;
        }
        catch
        {
            // Architect H3: acquired then threw before Lease returned — unlock if possible, then
            // dispose. Pooling=false means dispose ends the backend and drops the session lock.
            if (!transferredToLease)
            {
                if (acquired && connection.State == ConnectionState.Open)
                {
                    try
                    {
                        await using var unlock = connection.CreateCommand();
                        unlock.CommandText = "SELECT pg_advisory_unlock(@key)";
                        unlock.Parameters.AddWithValue("key", AdvisoryLockKey);
                        await unlock.ExecuteScalarAsync(CancellationToken.None);
                    }
                    catch
                    {
                        // Dispose below still ends the backend and releases the session lock.
                    }
                }

                await connection.DisposeAsync();
            }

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
                // Pooling=false: closing the connection ends the backend → session lock gone
                // even if unlock above failed.
                await conn.DisposeAsync();
            }
        }
    }
}
