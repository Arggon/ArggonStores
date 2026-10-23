using ArggonStores.Domain.Entities;
using Npgsql;

namespace ArggonStores.Infrastructure.Data.Maintenance;

/// <summary>One #759 index built CONCURRENTLY outside EF's model diffing.</summary>
public sealed record ConcurrentIndexDefinition(string Name, string Table, string CreateSql)
{
    /// <summary>Drops an INVALID leftover of this index (Security P2-1 / Data L1); no-op when valid or absent.</summary>
    public string DropIfInvalidSql =>
        $"""
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid
                       WHERE c.relname = '{Name}' AND NOT i.indisvalid) THEN
                EXECUTE 'DROP INDEX IF EXISTS "{Name}"';
            END IF;
        END $$;
        """;

    /// <summary>Fails the migration/job loudly when the index is missing or still INVALID.</summary>
    public string AssertValidSql =>
        $"""
        DO $$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid
                           WHERE c.relname = '{Name}' AND i.indisvalid) THEN
                RAISE EXCEPTION 'Index "{Name}" is missing or INVALID after CREATE INDEX CONCURRENTLY';
            END IF;
        END $$;
        """;
}

public enum IndexState
{
    Missing,
    Invalid,
    Valid,
}

/// <summary>
/// Catalog of the #759 indexes that are built CONCURRENTLY. Used by the
/// AddAttentionAndRestoreIndexes migration, the backfill-payment-ids job (repair path)
/// and the payment_indexes health check, so all three agree on names and definitions.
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

    /// <summary>Global MP payment id uniqueness; only built by the backfill job after the duplicate check.</summary>
    public static readonly ConcurrentIndexDefinition ProviderPaymentIdUnique = new(
        PaymentTransaction.ProviderPaymentIdUniqueIndexName,
        "PaymentTransactions",
        $"""CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "{PaymentTransaction.ProviderPaymentIdUniqueIndexName}" ON "PaymentTransactions" ("Provider", "ProviderPaymentId") WHERE "ProviderPaymentId" IS NOT NULL;""");

    /// <summary>The indexes the AddAttentionAndRestoreIndexes migration builds.</summary>
    public static IReadOnlyList<ConcurrentIndexDefinition> MigrationIndexes { get; } =
        [AttentionFilter, AttentionResolvedBy, StockRestoreBackstop];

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
    /// Drops an INVALID copy, (re)builds CONCURRENTLY and verifies indisvalid. Connection
    /// must not be inside a transaction. Idempotent.
    /// </summary>
    public static async Task EnsureAsync(
        NpgsqlConnection connection, ConcurrentIndexDefinition index, string lockTimeout, CancellationToken cancellationToken = default)
    {
        await ExecAsync(connection, $"SET lock_timeout = '{lockTimeout.Replace("'", "''")}'", cancellationToken);
        try
        {
            await ExecAsync(connection, index.DropIfInvalidSql, cancellationToken);
            await ExecAsync(connection, index.CreateSql, cancellationToken);
            await ExecAsync(connection, index.AssertValidSql, cancellationToken);
        }
        finally
        {
            await ExecAsync(connection, "RESET lock_timeout", CancellationToken.None);
        }
    }

    private static async Task ExecAsync(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, connection) { CommandTimeout = 0 };
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
