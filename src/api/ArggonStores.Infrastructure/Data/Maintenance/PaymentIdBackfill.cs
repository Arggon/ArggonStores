using System.Data;
using ArggonStores.Domain.Entities;
using Npgsql;

namespace ArggonStores.Infrastructure.Data.Maintenance;

/// <summary>Options for <see cref="PaymentIdBackfill"/>.</summary>
public sealed record PaymentIdBackfillOptions
{
    /// <summary>Only count candidates and run the duplicate check; write nothing.</summary>
    public bool DryRun { get; init; }

    /// <summary>Rows per UPDATE batch (ArggonStores Data: about 5k).</summary>
    public int BatchSize { get; init; } = 5000;

    /// <summary>Applied with SET LOCAL to every batch and SET to the index build.</summary>
    public string LockTimeout { get; init; } = "5s";

    /// <summary>Create the global unique (Provider, ProviderPaymentId) index afterwards.</summary>
    public bool CreateUniqueIndex { get; init; } = true;

    /// <summary>Drop INVALID copies of the AddAttentionAndRestoreIndexes indexes, rebuild and verify.</summary>
    public bool RepairMigrationIndexes { get; init; } = true;

    /// <summary>Re-count rounds when SKIP LOCKED left candidates behind (Security P3-1).</summary>
    public int LockedRowRetries { get; init; } = 5;

    public TimeSpan LockedRowRetryDelay { get; init; } = TimeSpan.FromSeconds(2);
}

/// <summary>A payment id that would end up on more than one PaymentTransactions row.</summary>
public sealed record PaymentIdDuplicate(string Provider, string ProviderPaymentId, IReadOnlyList<Guid> TransactionIds);

public sealed record PaymentIdBackfillResult(
    long Candidates,
    long Updated,
    int Batches,
    IReadOnlyList<PaymentIdDuplicate> Duplicates,
    bool IndexCreated);

/// <summary>Raised when the duplicate check finds any group. Never auto-resolved.</summary>
public sealed class PaymentIdDuplicatesFoundException : Exception
{
    public PaymentIdDuplicatesFoundException(IReadOnlyList<PaymentIdDuplicate> duplicates)
        : base("Duplicate MercadoPago payment ids found; resolve them manually before the unique index can be created: "
            + string.Join("; ", duplicates.Select(d => $"{d.Provider}/{d.ProviderPaymentId}: {string.Join(", ", d.TransactionIds)}")))
    {
        Duplicates = duplicates;
    }

    public IReadOnlyList<PaymentIdDuplicate> Duplicates { get; }
}

/// <summary>
/// #759 backfill (ArggonStores Data), run as the <c>backfill-payment-ids</c> DbScripts job,
/// never as a schema migration and never at API startup (#734):
/// <list type="number">
/// <item>Duplicate check over the effective payment id (ProviderPaymentId, or a numeric
/// ProviderReference) per Provider: any group fails loudly with the row ids.</item>
/// <item>Copies numeric ProviderReference values (MP payment ids; preference ids are not
/// numeric) into the new ProviderPaymentId column, only where it is still NULL, in batches
/// with lock_timeout. Re-runnable. No row is deleted and no existing column is changed.</item>
/// <item>Re-runs the duplicate check, then creates the global partial unique index on
/// (Provider, ProviderPaymentId) CONCURRENTLY, outside a transaction, and verifies it is
/// valid.</item>
/// </list>
/// Dry-run mode only reports the candidate count and the duplicates.
/// </summary>
public static class PaymentIdBackfill
{
    private const string NumericReference = "\"ProviderReference\" ~ '^[0-9]+$'";

    private static readonly string CandidateFilter = $"{NumericReference} AND \"ProviderPaymentId\" IS NULL";

    private static readonly string DuplicateQuery = $"""
        SELECT "Provider", "PaymentId", array_agg("Id" ORDER BY "Id") AS "Ids"
        FROM (
            SELECT "Id", "Provider",
                   COALESCE("ProviderPaymentId", CASE WHEN {NumericReference} THEN "ProviderReference" END) AS "PaymentId"
            FROM "PaymentTransactions"
        ) effective
        WHERE "PaymentId" IS NOT NULL
        GROUP BY "Provider", "PaymentId"
        HAVING count(*) > 1
        ORDER BY "Provider", "PaymentId"
        """;

    public static async Task<PaymentIdBackfillResult> RunAsync(
        NpgsqlConnection connection,
        PaymentIdBackfillOptions options,
        TextWriter? log = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(options);
        if (options.BatchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "BatchSize must be positive.");
        }

        log ??= TextWriter.Null;
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        var candidates = await CountCandidatesAsync(connection, cancellationToken);
        var duplicates = await FindDuplicatesAsync(connection, cancellationToken);
        await log.WriteLineAsync($"Candidates (numeric ProviderReference, ProviderPaymentId NULL): {candidates}");
        await log.WriteLineAsync($"Duplicate payment-id groups: {duplicates.Count}");
        foreach (var d in duplicates)
        {
            await log.WriteLineAsync($"  DUPLICATE {d.Provider}/{d.ProviderPaymentId}: {string.Join(", ", d.TransactionIds)}");
        }

        if (options.DryRun)
        {
            // Data L6: show what would be copied so the operator can sanity-check the shape.
            foreach (var (id, reference) in await SampleCandidatesAsync(connection, 10, cancellationToken))
            {
                await log.WriteLineAsync($"  SAMPLE {id}: ProviderReference={reference}");
            }

            return new PaymentIdBackfillResult(candidates, 0, 0, duplicates, false);
        }

        if (duplicates.Count > 0)
        {
            throw new PaymentIdDuplicatesFoundException(duplicates);
        }

        long updated = 0;
        var batches = 0;
        while (true)
        {
            var affected = await RunBatchAsync(connection, options, cancellationToken);
            if (affected == 0)
            {
                break;
            }

            updated += affected;
            batches++;
            await log.WriteLineAsync($"Batch {batches}: {affected} rows (total {updated}).");
        }

        // Security P3-1: a batch that only met rows the app holds locked (SKIP LOCKED)
        // returns 0 while candidates remain. Re-count and retry before building the index.
        for (var attempt = 1; ; attempt++)
        {
            var remaining = await CountCandidatesAsync(connection, cancellationToken);
            if (remaining == 0)
            {
                break;
            }

            if (attempt > options.LockedRowRetries)
            {
                throw new InvalidOperationException(
                    $"{remaining} candidate rows are still locked by other transactions after {options.LockedRowRetries} retries; re-run the job.");
            }

            await log.WriteLineAsync($"{remaining} candidates were locked; retry {attempt}/{options.LockedRowRetries}.");
            await Task.Delay(options.LockedRowRetryDelay, cancellationToken);
            int affected;
            while ((affected = await RunBatchAsync(connection, options, cancellationToken)) > 0)
            {
                updated += affected;
                batches++;
                await log.WriteLineAsync($"Batch {batches}: {affected} rows (total {updated}).");
            }
        }

        var indexCreated = false;
        if (options.CreateUniqueIndex)
        {
            // Rows written by the app between the first check and now are covered too.
            duplicates = await FindDuplicatesAsync(connection, cancellationToken);
            if (duplicates.Count > 0)
            {
                throw new PaymentIdDuplicatesFoundException(duplicates);
            }

            await PaymentIdIndexes.EnsureAsync(connection, PaymentIdIndexes.ProviderPaymentIdUnique, SanitizeTimeout(options.LockTimeout), cancellationToken);
            indexCreated = true;
            await log.WriteLineAsync($"Unique index {PaymentTransaction.ProviderPaymentIdUniqueIndexName} is valid.");
        }

        if (options.RepairMigrationIndexes)
        {
            // Security P2-1: the migration's CONCURRENTLY indexes can be left INVALID by an
            // interrupted startup; drop such copies, rebuild and verify.
            foreach (var index in PaymentIdIndexes.MigrationIndexes)
            {
                await PaymentIdIndexes.EnsureAsync(connection, index, SanitizeTimeout(options.LockTimeout), cancellationToken);
                await log.WriteLineAsync($"Index {index.Name} is valid.");
            }
        }

        return new PaymentIdBackfillResult(candidates, updated, batches, duplicates, indexCreated);
    }

    public static async Task<IReadOnlyList<(Guid Id, string ProviderReference)>> SampleCandidatesAsync(
        NpgsqlConnection connection, int limit, CancellationToken cancellationToken = default)
    {
        var result = new List<(Guid, string)>();
        await using var command = new NpgsqlCommand(
            $"SELECT \"Id\", \"ProviderReference\" FROM \"PaymentTransactions\" WHERE {CandidateFilter} ORDER BY \"Id\" LIMIT @limit", connection);
        command.Parameters.AddWithValue("limit", limit);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add((reader.GetGuid(0), reader.GetString(1)));
        }

        return result;
    }

    public static async Task<long> CountCandidatesAsync(NpgsqlConnection connection, CancellationToken cancellationToken = default)
    {
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM \"PaymentTransactions\" WHERE {CandidateFilter}", connection);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    public static async Task<IReadOnlyList<PaymentIdDuplicate>> FindDuplicatesAsync(NpgsqlConnection connection, CancellationToken cancellationToken = default)
    {
        var result = new List<PaymentIdDuplicate>();
        await using var command = new NpgsqlCommand(DuplicateQuery, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new PaymentIdDuplicate(reader.GetString(0), reader.GetString(1), reader.GetFieldValue<Guid[]>(2)));
        }

        return result;
    }

    private static async Task<int> RunBatchAsync(NpgsqlConnection connection, PaymentIdBackfillOptions options, CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using (var setTimeout = new NpgsqlCommand($"SET LOCAL lock_timeout = '{SanitizeTimeout(options.LockTimeout)}'", connection, transaction))
        {
            await setTimeout.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var update = new NpgsqlCommand($"""
            UPDATE "PaymentTransactions" SET "ProviderPaymentId" = "ProviderReference"
            WHERE "Id" IN (
                SELECT "Id" FROM "PaymentTransactions"
                WHERE {CandidateFilter}
                ORDER BY "Id"
                LIMIT @batch
                FOR UPDATE SKIP LOCKED)
            """, connection, transaction);
        update.Parameters.AddWithValue("batch", options.BatchSize);
        var affected = await update.ExecuteNonQueryAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return affected;
    }

    private static string SanitizeTimeout(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || !value.All(ch => char.IsAsciiLetterOrDigit(ch)))
        {
            throw new ArgumentException("LockTimeout must look like '5s' or '500ms'.", nameof(value));
        }

        return value;
    }
}
