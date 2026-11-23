using System.Data;
using System.Threading;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Api.Services;






public interface IMercadoPagoReconcileSweepLock
{




    Task<IAsyncDisposable?> TryAcquireAsync(CancellationToken cancellationToken);
}


public sealed class PostgresMercadoPagoReconcileSweepLock(IServiceScopeFactory scopeFactory)
    : IMercadoPagoReconcileSweepLock
{



    public const long AdvisoryLockKey = 748_1089L;

    public async Task<IAsyncDisposable?> TryAcquireAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var baseConnectionString = db.Database.GetConnectionString()
            ?? throw new InvalidOperationException("PosDbContext has no connection string for reconcile sweep lock.");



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


                await conn.DisposeAsync();
            }
        }
    }
}
