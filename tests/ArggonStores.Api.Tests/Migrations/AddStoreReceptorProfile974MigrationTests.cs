using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #1266 Data: Up/Down/Up of <c>20261110002435_AddStoreReceptorProfile974</c> with parent
/// <c>20261109195131_DropRedundantInvoiceAttemptsInvoiceIdIndex1188</c>. CHECKs are NOT VALID
/// then VALIDATE; violations return SqlState 23514. Down drops receptor profiles.
/// </summary>
public sealed class AddStoreReceptorProfile974MigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<AddStoreReceptorProfile974MigrationTests>>
{
    private const string Parent = "20261109195131_DropRedundantInvoiceAttemptsInvoiceIdIndex1188";
    private const string Receptor = "20261110002435_AddStoreReceptorProfile974";

    private static readonly string[] ReceptorStoreColumns =
    [
        "ReceptorCondicionIvaId",
        "ReceptorConditionKey",
        "ReceptorDocNro",
        "ReceptorDocTipo",
        "ReceptorName",
        "ReceptorProfileVersion",
        "ReceptorUpdatedAt",
    ];

    private static readonly string[] CheckConstraints =
    [
        "CK_Stores_ReceptorDocNro_Digits",
        "CK_Stores_ReceptorDocTipo_Positive",
        "CK_Stores_ReceptorCondicionIvaId_Positive",
        "CK_Stores_ReceptorProfileVersion_NonNegative",
        "CK_Stores_ReceptorName_Length",
        "CK_Stores_ReceptorProfile_AllOrNone",
    ];

    private readonly PostgreSqlDatabaseFixture<AddStoreReceptorProfile974MigrationTests> _fixture;

    public AddStoreReceptorProfile974MigrationTests(
        PostgreSqlDatabaseFixture<AddStoreReceptorProfile974MigrationTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task UpDownUp_ReappliesSchema_AndEachCheckRejectsWith23514()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();

        await context.Database.EnsureDeletedAsync();
        await migrator.MigrateAsync(Parent);

        Assert.False(await ColumnExistsAsync("Stores", "ReceptorDocNro"));
        Assert.False(await ColumnExistsAsync("Stores", "ReceptorProfileVersion"));
        Assert.False(await ColumnExistsAsync("SubscriptionInvoiceHooks", "ReceptorRequeuedAt"));
        Assert.False(await ColumnExistsAsync("PlatformSubscriptionInvoices", "CondicionIvaReceptorId"));

        var storeId = Guid.Parse("974e0001-0000-4000-8000-000000000001");
        var now = new DateTime(2026, 11, 10, 0, 24, 0, DateTimeKind.Utc);
        await ExecAsync(
            """
            INSERT INTO "Stores" ("Id", "Name", "Address", "Subdomain", "IsActive", "CreatedAt", "UpdatedAt")
            VALUES ($1, 'Receptor Migrate', '1 Migrate St', 'receptor-mig-974', TRUE, $2, $2)
            """,
            storeId, now);

        await migrator.MigrateAsync(Receptor);

        foreach (var column in ReceptorStoreColumns)
            Assert.True(await ColumnExistsAsync("Stores", column), column);
        Assert.True(await ColumnExistsAsync("SubscriptionInvoiceHooks", "ReceptorRequeuedAt"));
        Assert.True(await ColumnExistsAsync("PlatformSubscriptionInvoices", "CondicionIvaReceptorId"));
        Assert.Equal(0, await ScalarAsync<int>(
            """SELECT "ReceptorProfileVersion" FROM "Stores" WHERE "Id" = $1""", storeId));
        Assert.Equal("integer", await ScalarAsync<string>(
            """
            SELECT data_type FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = 'Stores' AND column_name = 'ReceptorProfileVersion'
            """));
        Assert.Equal("NO", await ScalarAsync<string>(
            """
            SELECT is_nullable FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = 'Stores' AND column_name = 'ReceptorProfileVersion'
            """));

        foreach (var name in CheckConstraints)
        {
            Assert.True(await ConstraintValidatedAsync(name), name);
        }

        // Valid complete profile is accepted.
        await ExecAsync(
            """
            UPDATE "Stores"
            SET "ReceptorConditionKey" = 'ConsumidorFinal',
                "ReceptorCondicionIvaId" = 5,
                "ReceptorDocTipo" = 96,
                "ReceptorDocNro" = '12345678',
                "ReceptorName" = 'Ana Pérez'
            WHERE "Id" = $1
            """,
            storeId);

        await AssertCheck23514Async(
            "CK_Stores_ReceptorDocNro_Digits",
            """
            UPDATE "Stores" SET "ReceptorDocNro" = '12A45678' WHERE "Id" = $1
            """,
            storeId);
        await AssertCheck23514Async(
            "CK_Stores_ReceptorDocTipo_Positive",
            """
            UPDATE "Stores" SET "ReceptorDocTipo" = 0 WHERE "Id" = $1
            """,
            storeId);
        await AssertCheck23514Async(
            "CK_Stores_ReceptorCondicionIvaId_Positive",
            """
            UPDATE "Stores" SET "ReceptorCondicionIvaId" = 0 WHERE "Id" = $1
            """,
            storeId);
        await AssertCheck23514Async(
            "CK_Stores_ReceptorProfileVersion_NonNegative",
            """
            UPDATE "Stores" SET "ReceptorProfileVersion" = -1 WHERE "Id" = $1
            """,
            storeId);
        await AssertCheck23514Async(
            "CK_Stores_ReceptorName_Length",
            """
            UPDATE "Stores" SET "ReceptorName" = '   ' WHERE "Id" = $1
            """,
            storeId);
        await AssertCheck23514Async(
            "CK_Stores_ReceptorProfile_AllOrNone",
            """
            UPDATE "Stores"
            SET "ReceptorConditionKey" = NULL,
                "ReceptorCondicionIvaId" = 5,
                "ReceptorDocTipo" = 96,
                "ReceptorDocNro" = '12345678',
                "ReceptorName" = 'Ana Pérez'
            WHERE "Id" = $1
            """,
            storeId);

        // Down drops receptor PII; it cannot be restored from this migration.
        await migrator.MigrateAsync(Parent);
        Assert.False(await ColumnExistsAsync("Stores", "ReceptorDocNro"));
        Assert.False(await ColumnExistsAsync("Stores", "ReceptorName"));
        Assert.False(await ColumnExistsAsync("Stores", "ReceptorProfileVersion"));
        Assert.False(await ColumnExistsAsync("SubscriptionInvoiceHooks", "ReceptorRequeuedAt"));
        Assert.False(await ColumnExistsAsync("PlatformSubscriptionInvoices", "CondicionIvaReceptorId"));
        Assert.True(await ScalarAsync<bool>(
            """SELECT EXISTS (SELECT 1 FROM "Stores" WHERE "Id" = $1)""", storeId));

        await migrator.MigrateAsync(Receptor);
        foreach (var column in ReceptorStoreColumns)
            Assert.True(await ColumnExistsAsync("Stores", column), column);
        Assert.Equal(0, await ScalarAsync<int>(
            """SELECT "ReceptorProfileVersion" FROM "Stores" WHERE "Id" = $1""", storeId));
        Assert.True(await ScalarAsync<bool>(
            """
            SELECT "ReceptorDocNro" IS NULL AND "ReceptorName" IS NULL
            FROM "Stores" WHERE "Id" = $1
            """,
            storeId));
        foreach (var name in CheckConstraints)
            Assert.True(await ConstraintValidatedAsync(name), name);
    }

    private async Task AssertCheck23514Async(string constraint, string sql, Guid storeId)
    {
        try
        {
            await ExecAsync(sql, storeId);
            Assert.Fail($"Expected SqlState 23514 for {constraint}, but the UPDATE succeeded.");
        }
        catch (PostgresException ex)
        {
            Assert.Equal("23514", ex.SqlState);
            Assert.Equal(constraint, ex.ConstraintName);
        }
    }

    private async Task<bool> ColumnExistsAsync(string table, string column)
    {
        var value = await ScalarAsync<bool?>(
            """
            SELECT EXISTS (
                SELECT 1 FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = $1 AND column_name = $2)
            """,
            table, column);
        return value == true;
    }

    private async Task<bool> ConstraintValidatedAsync(string name)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT convalidated FROM pg_constraint
            WHERE conname = @n AND conrelid = 'public."Stores"'::regclass
            """,
            conn);
        cmd.Parameters.AddWithValue("n", name);
        var result = await cmd.ExecuteScalarAsync();
        return result is true;
    }

    private async Task ExecAsync(string sql, params object[] values)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        for (var i = 0; i < values.Length; i++)
            cmd.Parameters.AddWithValue(values[i]);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<T> ScalarAsync<T>(string sql, params object[] values)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        for (var i = 0; i < values.Length; i++)
            cmd.Parameters.AddWithValue(values[i]);
        var result = await cmd.ExecuteScalarAsync();
        if (result is null or DBNull)
            return default!;
        return (T)result;
    }
}
