using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #745 B2 / #1184 flag-on blocker 8: the retry-window range index
/// (<c>MessageType, CreatedAt DESC, Id DESC</c>) must be created valid by the migration, repaired
/// when an interrupted CONCURRENTLY build left an INVALID copy, and dropped by Down.
/// </summary>
[RequiresUnmigratedDatabase]
public sealed class EmailSendRecordsRetryWindowIndex745MigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<EmailSendRecordsRetryWindowIndex745MigrationTests>>
{
    private const string Before745 = "20261106004816_ConstanciaDecidedNullable745";

    private readonly PostgreSqlDatabaseFixture<EmailSendRecordsRetryWindowIndex745MigrationTests> _fixture;

    public EmailSendRecordsRetryWindowIndex745MigrationTests(
        PostgreSqlDatabaseFixture<EmailSendRecordsRetryWindowIndex745MigrationTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task Up_CreatesIndex_Down_DropsIt()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();

        await context.Database.EnsureDeletedAsync();
        await migrator.MigrateAsync(Before745);
        Assert.False(await IndexExistsAsync());

        await context.Database.MigrateAsync();
        Assert.True(await IndexExistsAsync());
        Assert.True(await IndexIsValidAsync());
        Assert.Contains("\"MessageType\", \"CreatedAt\" DESC, \"Id\" DESC", await IndexDefinitionAsync(), StringComparison.Ordinal);

        await migrator.MigrateAsync(Before745);
        Assert.False(await IndexExistsAsync());

        await context.Database.MigrateAsync();
        Assert.True(await IndexExistsAsync());
    }

    [Fact]
    public async Task Up_RebuildsAnInvalidLeftoverIndex()
    {
        // Repo #786/#1080 precedent: an interrupted CONCURRENTLY build leaves an INVALID index;
        // CREATE ... IF NOT EXISTS would skip it and the fail-closed guard would wedge re-runs.
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();

        await context.Database.EnsureDeletedAsync();
        await migrator.MigrateAsync(Before745);

        // Simulate the interrupted build: create a same-named index, then mark it INVALID.
        await using (var conn = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using (var create = new NpgsqlCommand(
                """CREATE INDEX "IX_EmailSendRecords_RetryWindow" ON public."EmailSendRecords" ("MessageType");""", conn))
            {
                await create.ExecuteNonQueryAsync();
            }
            await using (var invalidate = new NpgsqlCommand(
                """UPDATE pg_index SET indisvalid = false WHERE indexrelid = 'public."IX_EmailSendRecords_RetryWindow"'::regclass;""", conn))
            {
                await invalidate.ExecuteNonQueryAsync();
            }
        }

        await context.Database.MigrateAsync();

        Assert.True(await IndexExistsAsync());
        Assert.True(await IndexIsValidAsync());
        Assert.Contains("\"MessageType\", \"CreatedAt\" DESC, \"Id\" DESC", await IndexDefinitionAsync(), StringComparison.Ordinal);
    }

    private async Task<bool> IndexIsValidAsync()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT i.indisvalid
            FROM pg_index i
            JOIN pg_class c ON c.oid = i.indexrelid
            WHERE c.relname = 'IX_EmailSendRecords_RetryWindow';
            """, conn);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<string> IndexDefinitionAsync()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """SELECT pg_get_indexdef('public."IX_EmailSendRecords_RetryWindow"'::regclass);""", conn);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<bool> IndexExistsAsync()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1 FROM pg_indexes
                WHERE schemaname = 'public'
                  AND tablename = 'EmailSendRecords'
                  AND indexname = 'IX_EmailSendRecords_RetryWindow');
            """, conn);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }
}
