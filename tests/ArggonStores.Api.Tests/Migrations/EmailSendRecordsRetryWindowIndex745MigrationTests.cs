using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;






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


        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();

        await context.Database.EnsureDeletedAsync();
        await migrator.MigrateAsync(Before745);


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
