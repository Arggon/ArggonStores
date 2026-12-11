using ArggonStores.DbScripts;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArggonStores.Tests.DbScripts;

public sealed class DbScriptsMigrationsPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<DbScriptsMigrationsPostgreSqlTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<DbScriptsMigrationsPostgreSqlTests> _db;
    private readonly List<string> _createdDatabases = [];

    public DbScriptsMigrationsPostgreSqlTests(PostgreSqlDatabaseFixture<DbScriptsMigrationsPostgreSqlTests> db) => _db = db;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var name in _createdDatabases)
            await ExecuteAsync($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)");
    }

    [Fact]
    public async Task Migrate_OnAnEmptyDatabase_RefusesWithoutTheRightExpectations_AndAppliesNothing()
    {
        var empty = await CreateEmptyDatabaseAsync();
        var migrations = await AssemblyMigrationsAsync();

        var (listCode, listOutput, _) = await RunAsync(empty, "list");
        Assert.Equal(0, listCode);
        Assert.Contains("last-applied: none", listOutput, StringComparison.Ordinal);
        Assert.Contains($"pending-count: {migrations.Count}", listOutput, StringComparison.Ordinal);
        Assert.Contains($"head: {migrations[^1]}", listOutput, StringComparison.Ordinal);

        var (wrongCode, _, wrongError) = await RunAsync(empty, "migrate", "--expect-pending", "none", "--expect-last-applied", migrations[0]);
        Assert.Equal(SchemaMigrations.ExpectationFailed, wrongCode);
        Assert.Contains("pending migrations do not match --expect-pending", wrongError, StringComparison.Ordinal);
        Assert.Contains("Nothing was applied.", wrongError, StringComparison.Ordinal);
        Assert.False(await HasHistoryTableAsync(empty));

        var (targetCode, _, targetError) = await RunAsync(empty, "migrate", "--target", "00000000000000_Nothing", "--expect-pending", "none", "--expect-last-applied", "none");
        Assert.Equal(2, targetCode);
        Assert.Contains("--target 00000000000000_Nothing is not a migration of this build", targetError, StringComparison.Ordinal);
        Assert.False(await HasHistoryTableAsync(empty));

        var (verifyCode, _, verifyError) = await RunAsync(empty, "verify", "--expect-last-applied", "none");
        Assert.Equal(SchemaMigrations.ExpectationFailed, verifyCode);
        Assert.Contains("migration(s) are pending", verifyError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyTimeouts_GivesPostgresTheLockTimeoutAsGiven_AndTheStatementTimeoutInSeconds()
    {
        var connectionString = await CreateEmptyDatabaseAsync();

        using var host = DbScriptsHost.Build([], DbScriptsHostTests.UseConnection(connectionString));
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        await SchemaMigrations.ApplyTimeoutsAsync(db, "3s", 7);

        var statementTimeout = await db.Database.SqlQueryRaw<string>("SELECT current_setting('statement_timeout') AS \"Value\"").SingleAsync();
        var lockTimeout = await db.Database.SqlQueryRaw<string>("SELECT current_setting('lock_timeout') AS \"Value\"").SingleAsync();
        Assert.Equal("7s", statementTimeout);
        Assert.Equal("3s", lockTimeout);
        Assert.Equal(7, db.Database.GetCommandTimeout());
    }

    [Fact]
    public async Task Migrate_AppliesUpToTheTarget_AndThenTheRest_AndVerifyChecksTheLastApplied()
    {
        var database = await CreateEmptyDatabaseAsync();
        var migrations = await AssemblyMigrationsAsync();
        var first = migrations[0];
        var rest = migrations.Skip(1).ToList();

        var (targetCode, targetOutput, targetError) = await RunAsync(database, "migrate", "--target", first,
            "--expect-pending", string.Join(',', migrations), "--expect-last-applied", "none");
        Assert.True(targetCode == 0, $"exit {targetCode}; stderr: {targetError}");
        Assert.Contains($"OK: applied 1 migration(s); last applied {first}.", targetOutput, StringComparison.Ordinal);
        Assert.Equal(new[] { first }, await AppliedAsync(database));

        var (listCode, listOutput, _) = await RunAsync(database, "list");
        Assert.Equal(0, listCode);
        Assert.Contains($"pending-count: {rest.Count}", listOutput, StringComparison.Ordinal);

        var (skippedCode, _, skippedError) = await RunAsync(database, "migrate", "--target", first,
            "--expect-pending", string.Join(',', rest), "--expect-last-applied", first);
        Assert.Equal(SchemaMigrations.ExpectationFailed, skippedCode);
        Assert.Contains("migrations are never reverted here", skippedError, StringComparison.Ordinal);
        Assert.Equal(new[] { first }, await AppliedAsync(database));

        var (restCode, restOutput, restError) = await RunAsync(database, "migrate",
            "--expect-pending", string.Join(',', rest), "--expect-last-applied", first, "--lock-timeout", "10s", "--command-timeout", "300");
        Assert.True(restCode == 0, $"exit {restCode}; stderr: {restError}");
        Assert.Contains($"OK: applied {rest.Count} migration(s); last applied {migrations[^1]}.", restOutput, StringComparison.Ordinal);
        Assert.Equal(migrations, await AppliedAsync(database));

        var (alreadyCode, alreadyOutput, alreadyError) = await RunAsync(database, "migrate", "--expect-pending", "none", "--expect-last-applied", migrations[^1]);
        Assert.True(alreadyCode == 0, $"exit {alreadyCode}; stderr: {alreadyError}");
        Assert.Contains("OK: applied 0 migration(s)", alreadyOutput, StringComparison.Ordinal);

        var (verifyCode, _, verifyError) = await RunAsync(database, "verify", "--expect-last-applied", migrations[^1]);
        Assert.True(verifyCode == 0, $"exit {verifyCode}; stderr: {verifyError}");

        var (staleCode, _, staleError) = await RunAsync(database, "verify", "--expect-last-applied", first);
        Assert.Equal(SchemaMigrations.ExpectationFailed, staleCode);
        Assert.Contains($"the last applied migration is {migrations[^1]}, expected {first}", staleError, StringComparison.Ordinal);
    }

    private async Task<string> CreateEmptyDatabaseAsync()
    {
        var name = $"dbscripts_migrate_{Guid.NewGuid():N}";
        await ExecuteAsync($"CREATE DATABASE \"{name}\"");
        _createdDatabases.Add(name);
        return new NpgsqlConnectionStringBuilder(_db.ConnectionString) { Database = name }.ConnectionString;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_db.ConnectionString) { Database = "postgres" }.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<List<string>> AssemblyMigrationsAsync()
    {
        await using var context = _db.CreateContext();
        return context.Database.GetMigrations().ToList();
    }

    private static async Task<List<string>> AppliedAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1""", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var ids = new List<string>();
        while (await reader.ReadAsync())
            ids.Add(reader.GetString(0));
        return ids;
    }

    private static async Task<bool> HasHistoryTableAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = '__EFMigrationsHistory'""", connection);
        return (long)(await command.ExecuteScalarAsync())! > 0;
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(string connectionString, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await DbScriptsHost.RunAsync(args, output, error, DbScriptsHostTests.UseConnection(connectionString));
        return (exitCode, output.ToString(), error.ToString());
    }
}
