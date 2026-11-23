using Microsoft.Extensions.Logging;
using ArggonStores.Domain.Entities;
using Npgsql;

namespace ArggonStores.Infrastructure.Data.Maintenance;


public sealed record ConcurrentIndexDefinition(string Name, string Table, string CreateSql)
{

    public string DropConcurrentlySql => $"""DROP INDEX CONCURRENTLY IF EXISTS "{Name}";""";
}

public enum IndexState
{
    Missing,
    Invalid,
    Valid,
}






public static class PaymentIdIndexes
{
    public static readonly ConcurrentIndexDefinition AttentionFilter = new(
        "IX_EcommerceOrders_StoreId_AttentionReason",
        "EcommerceOrders",
        """CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_EcommerceOrders_StoreId_AttentionReason" ON "EcommerceOrders" ("StoreId", "AttentionReason") WHERE "AttentionReason" <> 0;""");

    public static readonly ConcurrentIndexDefinition AttentionResolvedBy = new(
        "IX_EcommerceOrders_AttentionResolvedBy",
        "EcommerceOrders",
        """CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_EcommerceOrders_AttentionResolvedBy" ON "EcommerceOrders" ("AttentionResolvedBy");""");

    public static readonly ConcurrentIndexDefinition StockRestoreBackstop = new(
        StockMovement.OrderStockRestoreUniqueIndexName,
        "StockMovements",
        $"""CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "{StockMovement.OrderStockRestoreUniqueIndexName}" ON "StockMovements" ("EcommerceOrderId", "ProductId", "Reason") WHERE "Reason" = 1;""");


    public static readonly ConcurrentIndexDefinition ProviderPaymentIdUnique = new(
        PaymentTransaction.ProviderPaymentIdUniqueIndexName,
        "PaymentTransactions",
        $"""CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "{PaymentTransaction.ProviderPaymentIdUniqueIndexName}" ON "PaymentTransactions" ("Provider", "ProviderPaymentId") WHERE "ProviderPaymentId" IS NOT NULL;""");


    public static IReadOnlyList<ConcurrentIndexDefinition> MigrationIndexes { get; } =
        [AttentionFilter, AttentionResolvedBy, StockRestoreBackstop];


    public static IReadOnlyList<ConcurrentIndexDefinition> ProviderPaymentIdMigrationIndexes { get; } =
        [ProviderPaymentIdUnique];


    public static IReadOnlyList<ConcurrentIndexDefinition> All { get; } =
        [AttentionFilter, AttentionResolvedBy, StockRestoreBackstop, ProviderPaymentIdUnique];

    public static async Task<IReadOnlyDictionary<string, IndexState>> GetStatesAsync(
        NpgsqlConnection connection, CancellationToken cancellationToken = default)
    {
        var states = All.ToDictionary(i => i.Name, _ => IndexState.Missing);
        await using var cmd = new NpgsqlCommand(
            "SELECT c.relname, i.indisvalid FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid WHERE c.relname = ANY(@names)",
            connection);
        cmd.Parameters.AddWithValue("names", All.Select(i => i.Name).ToArray());
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            states[reader.GetString(0)] = reader.GetBoolean(1) ? IndexState.Valid : IndexState.Invalid;
        }

        return states;
    }






    public const long AdvisoryLockKey = 7590001;







    public static async Task EnsureAsync(
        NpgsqlConnection connection, ConcurrentIndexDefinition index, string lockTimeout, CancellationToken cancellationToken = default, ILogger? logger = null)
    {
        await ExecAsync(connection, $"SET lock_timeout = '{lockTimeout.Replace("'", "''")}'", cancellationToken);
        await ExecAsync(connection, $"SELECT pg_advisory_lock({AdvisoryLockKey})", cancellationToken);
        try
        {
            if (await IsIndexBuildInProgressAsync(connection, index.Table, cancellationToken))
            {
                throw new InvalidOperationException(
                    $"Another CREATE INDEX is in progress on \"{index.Table}\"; not touching \"{index.Name}\". Re-run once it finishes.");
            }

            var state = (await GetStatesAsync(connection, cancellationToken))[index.Name];
            if (state == IndexState.Invalid)
            {
                await ExecAsync(connection, index.DropConcurrentlySql, cancellationToken);
            }



            await ExecAsync(connection, "SET lock_timeout = 0", cancellationToken);
            await ExecAsync(connection, index.CreateSql, cancellationToken);
            if ((await GetStatesAsync(connection, cancellationToken))[index.Name] != IndexState.Valid)
            {
                throw new InvalidOperationException($"Index \"{index.Name}\" is missing or INVALID after CREATE INDEX CONCURRENTLY.");
            }
        }
        finally
        {

            await TryCleanupAsync(connection, $"SELECT pg_advisory_unlock({AdvisoryLockKey})", logger);
            await TryCleanupAsync(connection, "RESET lock_timeout", logger);
        }
    }

    public static async Task<bool> TryCleanupAsync(NpgsqlConnection connection, string sql, ILogger? logger)
    {
        try
        {
            await ExecAsync(connection, sql, CancellationToken.None);
            return true;
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or ObjectDisposedException)
        {
            logger?.LogWarning(ex, "Payment-id index cleanup step failed; the session lock is released when the connection closes.");
            return false;
        }
    }

    private static async Task<bool> IsIndexBuildInProgressAsync(NpgsqlConnection connection, string table, CancellationToken ct)
    {



        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1
                FROM pg_stat_progress_create_index p
                JOIN pg_class c ON c.oid = p.relid
                WHERE p.datid = (SELECT oid FROM pg_database WHERE datname = current_database())
                  AND c.relname = @relname
                  AND p.pid <> pg_backend_pid())
            """,
            connection);
        cmd.Parameters.AddWithValue("relname", table);
        return (bool)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private static async Task ExecAsync(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, connection) { CommandTimeout = 0 };
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
