using System.Text.RegularExpressions;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.DbScripts;

internal sealed record SchemaState(IReadOnlyList<string> Assembly, IReadOnlyList<string> Applied, IReadOnlyList<string> Pending)
{
    public string? LastApplied => Applied.Count == 0 ? null : Applied[^1];

    public string Head => Assembly.Count == 0 ? "none" : Assembly[^1];
}

internal sealed partial class SchemaMigrations
{
    internal const int ExpectationFailed = 3;

    internal const string Usage =
        "Usage: <command> [--target <migration>] [--expect-pending <id,...|none>] [--expect-last-applied <id|none>]"
        + " [--lock-timeout 5s] [--command-timeout 900] [--allow-pending]";

    private sealed record Options(
        string? Target,
        List<string>? ExpectPending,
        string? ExpectLastApplied,
        string LockTimeout,
        int CommandTimeoutSeconds,
        bool AllowPending);

    internal static async Task<int> ListAsync(PosDbContext db, string[] args, TextWriter output, TextWriter error)
    {
        if (Parse(args, requireExpectations: false, error) is not { } options)
            return 2;

        Write(output, await ReadAsync(db));
        return 0;
    }

    internal static async Task<int> VerifyAsync(PosDbContext db, string[] args, TextWriter output, TextWriter error)
    {
        if (Parse(args, requireExpectations: false, error) is not { } options)
            return 2;

        var state = await ReadAsync(db);
        Write(output, state);
        var failures = Compare(state, options);
        if (failures.Count == 0)
        {
            output.WriteLine("OK: schema verified; nothing was changed.");
            return 0;
        }

        WriteFailures(error, failures, "Nothing was changed.");
        return ExpectationFailed;
    }

    internal static async Task<int> MigrateAsync(PosDbContext db, string[] args, TextWriter output, TextWriter error)
    {
        if (Parse(args, requireExpectations: true, error) is not { } options)
            return 2;

        var before = await ReadAsync(db);
        Write(output, before);

        if (options.Target is { } unknown && !before.Assembly.Contains(unknown))
        {
            error.WriteLine($"FAILED: --target {unknown} is not a migration of this build (head: {before.Head}).");
            error.WriteLine("Nothing was applied.");
            return 2;
        }

        var failures = Compare(before, options);
        if (options.Target is { } target && !before.Pending.Contains(target))
        {
            failures.Add($"--target {target} is not a pending migration: it is already applied, and migrations are never reverted here (last applied: {before.LastApplied ?? "none"}).");
        }

        if (failures.Count > 0)
        {
            WriteFailures(error, failures, "Nothing was applied.");
            return ExpectationFailed;
        }

        var toApply = options.Target is null
            ? before.Pending.ToList()
            : before.Pending.TakeWhile(id => id != options.Target).Append(options.Target).ToList();
        if (toApply.Count == 0)
        {
            output.WriteLine($"OK: applied 0 migration(s); last applied {before.LastApplied ?? "none"}.");
            return 0;
        }

        output.WriteLine($"Applying {toApply.Count} migration(s), each in its own transaction (lock timeout {options.LockTimeout}, command timeout {options.CommandTimeoutSeconds}s)...");

        await ApplyTimeoutsAsync(db, options.LockTimeout, options.CommandTimeoutSeconds);
        await db.Database.MigrateAsync(options.Target);

        var after = await ReadAsync(db);
        Write(output, after);

        var expectedLast = toApply[^1];
        if (after.LastApplied != expectedLast || !after.Pending.SequenceEqual(before.Pending.Skip(toApply.Count)))
        {
            error.WriteLine($"FAILED: the migrations were applied but the schema does not end at {expectedLast} (last applied: {after.LastApplied ?? "none"}). Inspect the database before retrying.");
            return ExpectationFailed;
        }

        output.WriteLine($"OK: applied {toApply.Count} migration(s); last applied {after.LastApplied}.");
        return 0;
    }

    internal static async Task ApplyTimeoutsAsync(PosDbContext db, string lockTimeout, int commandTimeoutSeconds)
    {
        db.Database.SetCommandTimeout(TimeSpan.FromSeconds(commandTimeoutSeconds));
        await db.Database.OpenConnectionAsync();
        var statementTimeout = commandTimeoutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture) + "s";
        await db.Database.ExecuteSqlAsync(
            $"SELECT set_config('lock_timeout', {lockTimeout}, false), set_config('statement_timeout', {statementTimeout}, false)");
    }

    internal static async Task<SchemaState> ReadAsync(PosDbContext db)
    {
        var assembly = db.Database.GetMigrations().ToList();
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        return new SchemaState(assembly, applied, pending);
    }

    internal static void Write(TextWriter output, SchemaState state)
    {
        output.WriteLine($"head: {state.Head}");
        output.WriteLine($"last-applied: {state.LastApplied ?? "none"}");
        foreach (var id in state.Applied)
            output.WriteLine($"applied: {id}");
        if (state.Pending.Count == 0)
            output.WriteLine("pending: none");
        foreach (var id in state.Pending)
            output.WriteLine($"pending: {id}");
        output.WriteLine($"pending-count: {state.Pending.Count}");
    }

    private static List<string> Compare(SchemaState state, Options options)
    {
        var failures = new List<string>();
        if (options.ExpectPending is { } expectedPending)
        {
            if (!Order(expectedPending).SequenceEqual(Order(state.Pending)))
            {
                failures.Add(
                    $"pending migrations do not match --expect-pending: database has [{string.Join(", ", state.Pending)}],"
                    + $" expected [{string.Join(", ", expectedPending)}].");
            }
        }
        else if (!options.AllowPending && state.Pending.Count > 0)
        {
            failures.Add($"{state.Pending.Count} migration(s) are pending: {string.Join(", ", state.Pending)}.");
        }

        if (options.ExpectLastApplied is { } expectedLast)
        {
            var actual = state.LastApplied ?? "none";
            if (!string.Equals(actual, expectedLast, StringComparison.Ordinal))
                failures.Add($"the last applied migration is {actual}, expected {expectedLast}.");
        }

        return failures;
    }

    private static void WriteFailures(TextWriter error, List<string> failures, string closing)
    {
        foreach (var failure in failures)
            error.WriteLine($"FAILED: {failure}");
        error.WriteLine(closing);
    }

    private static List<string> Order(IEnumerable<string> ids) => ids.Order(StringComparer.Ordinal).ToList();

    private static Options? Parse(string[] args, bool requireExpectations, TextWriter error)
    {
        var failures = new List<string>();
        string? target = null, expectPending = null, expectLastApplied = null, lockTimeout = null, commandTimeout = null;
        var allowPending = false;

        string? Value(int index)
        {
            if (index + 1 >= args.Length)
            {
                failures.Add($"{args[index]} needs a value.");
                return null;
            }

            return args[index + 1];
        }

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--help":
                    error.WriteLine(Usage);
                    return null;
                case "--target":
                    target = Value(i);
                    i++;
                    break;
                case "--expect-pending":
                    expectPending = Value(i);
                    i++;
                    break;
                case "--expect-last-applied":
                    expectLastApplied = Value(i);
                    i++;
                    break;
                case "--lock-timeout":
                    lockTimeout = Value(i);
                    i++;
                    break;
                case "--command-timeout":
                    commandTimeout = Value(i);
                    i++;
                    break;
                case "--allow-pending":
                    allowPending = true;
                    break;
                default:
                    failures.Add(args[i].StartsWith("--", StringComparison.Ordinal) ? $"unknown option: {args[i]}" : $"unexpected argument: {args[i]}");
                    break;
            }
        }

        lockTimeout ??= "5s";
        if (target is not null && !MigrationId().IsMatch(target))
            failures.Add("--target must be a migration id such as 20261201151754_AddFederatedStoresAndSettings.");
        if (requireExpectations && expectPending is null)
            failures.Add("migrate requires --expect-pending: the ids the database is missing, or none.");
        if (requireExpectations && expectLastApplied is null)
            failures.Add("migrate requires --expect-last-applied: the last migration the database already has, or none.");
        if (requireExpectations && allowPending)
            failures.Add("--allow-pending is only valid for verify.");
        if (!PostgresInterval().IsMatch(lockTimeout))
            failures.Add("--lock-timeout must be a PostgreSQL interval such as 5s or 1min.");
        if (!int.TryParse(commandTimeout ?? "900", out var seconds) || seconds is < 1 or > 7200)
            failures.Add("--command-timeout must be a number of seconds between 1 and 7200.");

        List<string>? pendingIds = null;
        if (expectPending is not null)
        {
            if (expectPending == "none")
            {
                pendingIds = [];
            }
            else
            {
                pendingIds = expectPending.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries).ToList();
                if (pendingIds.Count == 0 || pendingIds.Any(id => !MigrationId().IsMatch(id)))
                    failures.Add("--expect-pending must be a comma-separated list of migration ids, or none.");
            }
        }

        if (expectLastApplied is not null && expectLastApplied != "none" && !MigrationId().IsMatch(expectLastApplied))
            failures.Add("--expect-last-applied must be a migration id, or none.");

        if (failures.Count > 0)
        {
            WriteFailures(error, failures, Usage);
            return null;
        }

        return new Options(target, pendingIds, expectLastApplied, lockTimeout, seconds, allowPending);
    }

    [GeneratedRegex(@"^\d{14}_[A-Za-z0-9]+$")]
    private static partial Regex MigrationId();

    [GeneratedRegex(@"^\d+(ms|s|min|h)$")]
    private static partial Regex PostgresInterval();
}
