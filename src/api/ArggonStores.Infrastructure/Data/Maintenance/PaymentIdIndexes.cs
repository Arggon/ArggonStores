using Microsoft.Extensions.Logging;
using ArggonStores.Domain.Entities;
using Npgsql;

namespace ArggonStores.Infrastructure.Data.Maintenance;

/// <summary>One #759 index built CONCURRENTLY outside EF's model diffing.</summary>
public sealed record ConcurrentIndexDefinition(string Name, string Table, string CreateSql)
{
    /// <summary>Top-level (non-DO) concurrent drop; only issued after the index was seen INVALID (Security R2-P2-1).</summary>
    public string DropConcurrentlySql => $"""DROP INDEX CONCURRENTLY IF EXISTS "{Name}";""";
}

public enum IndexState
{
    Missing,
    Invalid,
    Valid,
}

/// <summary>
/// Catalog of the #759 indexes that are built CONCURRENTLY. Used by the
/// AddAttentionAndRestoreIndexes / AddProviderPaymentIdUniqueIndex migrations, the
/// backfill-payment-ids job (repair path) and the payment_indexes health check, so they agree on names and definitions.
/// </summary>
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

    /// <summary>Global MP payment id uniqueness; built by AddProviderPaymentIdUniqueIndex (#782) and by the backfill job after the duplicate check.</summary>
    public static readonly ConcurrentIndexDefinition ProviderPaymentIdUnique = new(
        PaymentTransaction.ProviderPaymentIdUniqueIndexName,
        "PaymentTransactions",
        $"""CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "{PaymentTransaction.ProviderPaymentIdUniqueIndexName}" ON "PaymentTransactions" ("Provider", "ProviderPaymentId") WHERE "ProviderPaymentId" IS NOT NULL;""");

    /// <summary>The indexes the AddAttentionAndRestoreIndexes migration builds (repaired by the backfill job).</summary>
    public static IReadOnlyList<ConcurrentIndexDefinition> MigrationIndexes { get; } =
        [AttentionFilter, AttentionResolvedBy, StockRestoreBackstop];

    /// <summary>The index AddProviderPaymentIdUniqueIndex (#782) builds. Not in <see cref="MigrationIndexes"/> so the backfill job's RepairMigrationIndexes path stays unchanged.</summary>
    public static IReadOnlyList<ConcurrentIndexDefinition> ProviderPaymentIdMigrationIndexes { get; } =
        [ProviderPaymentIdUnique];

    /// <summary>Everything the health check watches.</summary>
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

    /// <summary>
    /// Session advisory lock key shared by the AddAttentionAndRestoreIndexes migration and
    /// the backfill job, so only one of them drops/builds the #759 indexes at a time
    /// (Security R2-P2-1). The migration uses the same literal.
    /// </summary>
    public const long AdvisoryLockKey = 7590001;

    /// <summary>
    /// Under <see cref="AdvisoryLockKey"/> and lock_timeout: skips (throws) when another
    /// CREATE INDEX is in progress on the table (pg_stat_progress_create_index); drops an
    /// INVALID copy with a top-level DROP INDEX CONCURRENTLY; builds CONCURRENTLY; verifies
    /// indisvalid. Connection must not be inside a transaction. Idempotent.
    /// </summary>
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

            // #786 L11: CREATE INDEX CONCURRENTLY waits for older transactions; that wait must not
            // count against the short lock_timeout meant for the advisory lock and the drop.
            await ExecAsync(connection, "SET lock_timeout = 0", cancellationToken);
            await ExecAsync(connection, index.CreateSql, cancellationToken);
            if ((await GetStatesAsync(connection, cancellationToken))[index.Name] != IndexState.Valid)
            {
                throw new InvalidOperationException($"Index \"{index.Name}\" is missing or INVALID after CREATE INDEX CONCURRENTLY.");
            }
        }
        finally
        {
            // #786: cleanup must never mask the original exception (e.g. on a broken connection).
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
        // pg_stat_progress_create_index is cluster-wide: without the datid filter this check
        // matched CREATE INDEX runs in OTHER databases (a parallel test class migrating its own
        // database, for instance) and threw "Another CREATE INDEX is in progress" spuriously.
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
