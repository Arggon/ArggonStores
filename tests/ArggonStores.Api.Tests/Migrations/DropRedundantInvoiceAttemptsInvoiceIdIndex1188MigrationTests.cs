using ArggonStores.Domain.Entities;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

[RequiresUnmigratedDatabase]
public sealed class DropRedundantInvoiceAttemptsInvoiceIdIndex1188MigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<DropRedundantInvoiceAttemptsInvoiceIdIndex1188MigrationTests>>
{
    private const string Before1188 = "20261106180058_AddStoreGucGuardToAttemptPurges1189";
    private const string Single = "IX_PlatformSubscriptionInvoiceAttempts_InvoiceId";
    private const string Composite = "IX_PlatformSubscriptionInvoiceAttempts_InvoiceId_StoreId";

    private readonly PostgreSqlDatabaseFixture<DropRedundantInvoiceAttemptsInvoiceIdIndex1188MigrationTests> _fixture;

    public DropRedundantInvoiceAttemptsInvoiceIdIndex1188MigrationTests(
        PostgreSqlDatabaseFixture<DropRedundantInvoiceAttemptsInvoiceIdIndex1188MigrationTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task Up_DropsSingle_BuildsComposite_Down_Restores()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();

        await context.Database.EnsureDeletedAsync();
        await migrator.MigrateAsync(Before1188);
        Assert.True(await IndexIsValidAsync(Single));
        Assert.Null(await IndexIsValidAsync(Composite));

        await context.Database.MigrateAsync();
        Assert.Null(await IndexIsValidAsync(Single));
        Assert.True(await IndexIsValidAsync(Composite));
        Assert.Contains("(\"InvoiceId\", \"StoreId\")", await IndexDefinitionAsync(Composite), StringComparison.Ordinal);
        Assert.True(await IndexIsValidAsync("UQ_PlatformSubInvAtt_Invoice_AttemptKey"));

        await migrator.MigrateAsync(Before1188);
        Assert.True(await IndexIsValidAsync(Single));
        Assert.Contains("(\"InvoiceId\")", await IndexDefinitionAsync(Single), StringComparison.Ordinal);
        Assert.Null(await IndexIsValidAsync(Composite));

        await context.Database.MigrateAsync();
        Assert.Null(await IndexIsValidAsync(Single));
        Assert.True(await IndexIsValidAsync(Composite));
    }

    [Fact]
    public async Task Up_RebuildsAnInvalidLeftoverComposite()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();

        await context.Database.EnsureDeletedAsync();
        await migrator.MigrateAsync(Before1188);

        await ExecAsync($"""CREATE INDEX "{Composite}" ON public."PlatformSubscriptionInvoiceAttempts" ("StoreId");""");
        await ExecAsync($"""UPDATE pg_index SET indisvalid = false WHERE indexrelid = 'public."{Composite}"'::regclass;""");

        await context.Database.MigrateAsync();

        Assert.True(await IndexIsValidAsync(Composite));
        Assert.Contains("(\"InvoiceId\", \"StoreId\")", await IndexDefinitionAsync(Composite), StringComparison.Ordinal);
        Assert.Null(await IndexIsValidAsync(Single));
    }

    [Fact]
    public async Task Down_RebuildsAnInvalidLeftoverSingle()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();

        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();
        Assert.Null(await IndexIsValidAsync(Single));
        Assert.True(await IndexIsValidAsync(Composite));

        await ExecAsync($"""CREATE INDEX "{Single}" ON public."PlatformSubscriptionInvoiceAttempts" ("StoreId");""");
        await ExecAsync($"""UPDATE pg_index SET indisvalid = false WHERE indexrelid = 'public."{Single}"'::regclass;""");
        Assert.False(await IndexIsValidAsync(Single));

        await migrator.MigrateAsync(Before1188);

        Assert.True(await IndexIsValidAsync(Single));
        Assert.Contains("(\"InvoiceId\")", await IndexDefinitionAsync(Single), StringComparison.Ordinal);
        Assert.Null(await IndexIsValidAsync(Composite));
        Assert.Null(await IndexIsValidAsync("PlatSubInvAtt_InvoiceId_inv1188"));
    }

    [Fact]
    public async Task AtHead_EveryModelIndexOnInvoiceAttemptsExistsInDb()
    {
        await using var context = _fixture.CreateContext();
        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();

        var entity = context.Model.FindEntityType(typeof(PlatformSubscriptionInvoiceAttempt))!;
        var names = entity.GetIndexes().Select(i => i.GetDatabaseName()!).ToList();
        Assert.Contains(Composite, names);
        Assert.DoesNotContain(Single, names);
        foreach (var name in names)
        {
            Assert.True(await IndexIsValidAsync(name), $"model index {name} missing or INVALID in DB");
        }
    }

    private async Task ExecAsync(string sql)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<bool?> IndexIsValidAsync(string index)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT i.indisvalid
            FROM pg_index i
            JOIN pg_class c ON c.oid = i.indexrelid
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relname = @i;
            """, conn);
        cmd.Parameters.AddWithValue("i", index);
        return await cmd.ExecuteScalarAsync() as bool?;
    }

    private async Task<string> IndexDefinitionAsync(string index)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT pg_get_indexdef(format('public.%I', @i::text)::regclass);", conn);
        cmd.Parameters.AddWithValue("i", index);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }
}
