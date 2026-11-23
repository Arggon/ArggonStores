using System.Data;
using ArggonStores.Domain.Entities;
using Npgsql;

namespace ArggonStores.Infrastructure.Data.Maintenance;


public sealed record PaymentIdBackfillOptions
{

    public bool DryRun { get; init; }


    public int BatchSize { get; init; } = 5000;


    public string LockTimeout { get; init; } = "5s";


    public bool CreateUniqueIndex { get; init; } = true;


    public bool RepairMigrationIndexes { get; init; } = true;


    public int LockedRowRetries { get; init; } = 5;

    public TimeSpan LockedRowRetryDelay { get; init; } = TimeSpan.FromSeconds(2);
}


public sealed record PaymentIdDuplicate(string Provider, string ProviderPaymentId, IReadOnlyList<Guid> TransactionIds);

public sealed record PaymentIdBackfillResult(
    long Candidates,
    long Updated,
    int Batches,
    IReadOnlyList<PaymentIdDuplicate> Duplicates,
    bool IndexCreated);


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
