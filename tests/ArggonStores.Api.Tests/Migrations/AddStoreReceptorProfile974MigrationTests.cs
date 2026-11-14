using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #1266 Data: Up/Down/Up of <c>20261110002435_AddStoreReceptorProfile974</c> with parent
/// <c>20261109202237_AddMonotributoTripwireAudits974</c>. CHECKs are NOT VALID
/// then VALIDATE; violations return SqlState 23514. Down drops receptor profiles.
/// </summary>
[RequiresUnmigratedDatabase]
public sealed class AddStoreReceptorProfile974MigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<AddStoreReceptorProfile974MigrationTests>>
{
    private const string Parent = "20261109202237_AddMonotributoTripwireAudits974";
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
        Assert.True(await ConstraintValidatedAsync(
            "CK_PlatformSubscriptionInvoices_CondicionIvaReceptorId_Positive",
            "PlatformSubscriptionInvoices"));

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
        Assert.True(await ConstraintValidatedAsync(
            "CK_PlatformSubscriptionInvoices_CondicionIvaReceptorId_Positive",
            "PlatformSubscriptionInvoices"));
    }

    [Fact]
    public async Task Down_WhenNeedsReceptorHookExists_Raises55000_AndKeepsSchema()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();

        await context.Database.EnsureDeletedAsync();
        await migrator.MigrateAsync(Parent);
        var storeId = Guid.Parse("974e0002-0000-4000-8000-000000000002");
        var now = new DateTime(2026, 11, 10, 0, 24, 0, DateTimeKind.Utc);
        await ExecAsync(
            """
            INSERT INTO "Stores" ("Id", "Name", "Address", "Subdomain", "IsActive", "CreatedAt", "UpdatedAt")
            VALUES ($1, 'Receptor Hook Guard', '2 Migrate St', 'receptor-mig-974-hook', TRUE, $2, $2)
            """,
            storeId, now);
        await migrator.MigrateAsync(Receptor);
        await SeedSubscriptionAndHookAsync(storeId, now, status: 3);

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync(Parent));
        var pg = FindPostgresException(ex);
        Assert.NotNull(pg);
        Assert.Equal("55000", pg.SqlState);
        Assert.Contains("NeedsReceptor hooks (Status=3)", pg.Message, StringComparison.Ordinal);
        Assert.Contains("keep the migration and roll back only the app", pg.Message, StringComparison.Ordinal);
        Assert.Contains("Gonzalo's explicit OK", pg.Message, StringComparison.Ordinal);
        Assert.Contains("FECompConsultar", pg.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("clear invoice receptor-condition snapshots", pg.Message, StringComparison.Ordinal);
        Assert.Contains(
            "docs/runbooks/migrate-before-deploy.md#974-receptor-profile-and-invoice-snapshot",
            pg.Message,
            StringComparison.Ordinal);
        Assert.True(await ColumnExistsAsync("Stores", "ReceptorDocNro"));
        Assert.True(await ColumnExistsAsync("PlatformSubscriptionInvoices", "CondicionIvaReceptorId"));
        Assert.True(await ScalarAsync<bool>(
            """SELECT EXISTS (SELECT 1 FROM "SubscriptionInvoiceHooks" WHERE "Status" = 3)"""));
    }

    [Fact]
    public async Task Down_WhenInvoiceSnapshotExists_Raises55000_AndCheckRejectsZero()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();

        await context.Database.EnsureDeletedAsync();
        await migrator.MigrateAsync(Parent);
        var storeId = Guid.Parse("974e0003-0000-4000-8000-000000000003");
        var now = new DateTime(2026, 11, 10, 0, 24, 0, DateTimeKind.Utc);
        await ExecAsync(
            """
            INSERT INTO "Stores" ("Id", "Name", "Address", "Subdomain", "IsActive", "CreatedAt", "UpdatedAt")
            VALUES ($1, 'Receptor Invoice Guard', '3 Migrate St', 'receptor-mig-974-inv', TRUE, $2, $2)
            """,
            storeId, now);
        await migrator.MigrateAsync(Receptor);
        var invoiceId = await SeedInvoiceSnapshotAsync(storeId, now, condicionIvaReceptorId: 5);

        try
        {
            await ExecAsync(
                """UPDATE "PlatformSubscriptionInvoices" SET "CondicionIvaReceptorId" = 0 WHERE "Id" = $1""",
                invoiceId);
            Assert.Fail("Expected SqlState 23514 for CK_PlatformSubscriptionInvoices_CondicionIvaReceptorId_Positive.");
        }
        catch (PostgresException ex23514)
        {
            Assert.Equal("23514", ex23514.SqlState);
            Assert.Equal("CK_PlatformSubscriptionInvoices_CondicionIvaReceptorId_Positive", ex23514.ConstraintName);
        }

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync(Parent));
        var pg = FindPostgresException(ex);
        Assert.NotNull(pg);
        Assert.Equal("55000", pg.SqlState);
        Assert.Contains("CondicionIvaReceptorId snapshots exist", pg.Message, StringComparison.Ordinal);
        Assert.Contains("keep the migration and roll back only the app", pg.Message, StringComparison.Ordinal);
        Assert.Contains("Gonzalo's explicit OK", pg.Message, StringComparison.Ordinal);
        Assert.Contains("FECompConsultar", pg.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("clear invoice receptor-condition snapshots", pg.Message, StringComparison.Ordinal);
        Assert.Contains(
            "docs/runbooks/migrate-before-deploy.md#974-receptor-profile-and-invoice-snapshot",
            pg.Message,
            StringComparison.Ordinal);
        Assert.True(await ColumnExistsAsync("PlatformSubscriptionInvoices", "CondicionIvaReceptorId"));
        Assert.Equal(5, await ScalarAsync<int>(
            """SELECT "CondicionIvaReceptorId" FROM "PlatformSubscriptionInvoices" WHERE "Id" = $1""", invoiceId));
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

    private async Task<bool> ConstraintValidatedAsync(string name, string table = "Stores")
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT convalidated FROM pg_constraint
            WHERE conname = @n AND conrelid = ('public."' || @t || '"')::regclass
            """,
            conn);
        cmd.Parameters.AddWithValue("n", name);
        cmd.Parameters.AddWithValue("t", table);
        var result = await cmd.ExecuteScalarAsync();
        return result is true;
    }

    private static PostgresException? FindPostgresException(Exception? ex)
    {
        while (ex is not null)
        {
            if (ex is PostgresException pg)
                return pg;
            ex = ex.InnerException;
        }

        return null;
    }

    private async Task SeedSubscriptionAndHookAsync(Guid storeId, DateTime now, int status)
    {
        var subId = Guid.Parse("974e1001-0000-4000-8000-000000000001");
        var hookId = Guid.Parse("974e1002-0000-4000-8000-000000000002");
        var planId = Guid.Parse("a9730000-0000-4000-8000-0000000000b0");
        var trialEnd = now.AddMonths(3);
        var externalRef = "store:" + storeId.ToString();
        await ExecAsync(
            """
            INSERT INTO "StoreSubscriptions"
                ("Id", "StoreId", "PlanId", "Status", "ExternalReference",
                 "TrialStartedAt", "TrialEndsAt", "BandDowngradeStreak", "CreatedAt", "UpdatedAt")
            VALUES ($1, $2, $3, 0, $4, $5, $6, 0, $5, $5)
            """,
            subId, storeId, planId, externalRef, now, trialEnd);
        await ExecAsync(
            """
            INSERT INTO "SubscriptionInvoiceHooks"
                ("Id", "StoreId", "StoreSubscriptionId", "AuthorizedPaymentId",
                 "AmountArs", "Status", "CreatedAt", "UpdatedAt")
            VALUES ($1, $2, $3, 'pay-974-down-hook', 19999.00, $4, $5, $5)
            """,
            hookId, storeId, subId, status, now);
    }

    private async Task<Guid> SeedInvoiceSnapshotAsync(Guid storeId, DateTime now, int condicionIvaReceptorId)
    {
        var subId = Guid.Parse("974e2001-0000-4000-8000-000000000001");
        var hookId = Guid.Parse("974e2002-0000-4000-8000-000000000002");
        var chargeId = Guid.Parse("974e2003-0000-4000-8000-000000000003");
        var issuerId = Guid.Parse("974e2004-0000-4000-8000-000000000004");
        var invoiceId = Guid.Parse("974e2005-0000-4000-8000-000000000005");
        var planId = Guid.Parse("a9730000-0000-4000-8000-0000000000b0");
        var trialEnd = now.AddMonths(3);
        var externalRef = "store:" + storeId.ToString();
        await ExecAsync(
            """
            INSERT INTO "StoreSubscriptions"
                ("Id", "StoreId", "PlanId", "Status", "ExternalReference",
                 "TrialStartedAt", "TrialEndsAt", "BandDowngradeStreak", "CreatedAt", "UpdatedAt")
            VALUES ($1, $2, $3, 0, $4, $5, $6, 0, $5, $5)
            """,
            subId, storeId, planId, externalRef, now, trialEnd);
        await ExecAsync(
            """
            INSERT INTO "SubscriptionInvoiceHooks"
                ("Id", "StoreId", "StoreSubscriptionId", "AuthorizedPaymentId",
                 "AmountArs", "Status", "CreatedAt", "UpdatedAt")
            VALUES ($1, $2, $3, 'pay-974-down-inv', 19999.00, 1, $4, $4)
            """,
            hookId, storeId, subId, now);
        await ExecAsync(
            """
            INSERT INTO "SubscriptionCharges"
                ("Id", "StoreId", "StoreSubscriptionId", "PlanId", "AmountArs", "Currency",
                 "Status", "RefundPending", "ProviderPaymentId", "CreatedAt", "UpdatedAt")
            VALUES ($1, $2, $3, $4, 19999.00, 'ARS', 'Approved', FALSE, 'pay-974-down-inv', $5, $5)
            """,
            chargeId, storeId, subId, planId, now);
        await ExecAsync(
            """
            INSERT INTO "PlatformFiscalIssuers"
                ("Id", "Code", "Cuit", "LegalName", "IvaCondition", "DefaultInvoiceLetter",
                 "DefaultCbteTipo", "DefaultCreditNoteCbteTipo", "ManualPointOfSale",
                 "AutomatedRecePointOfSale", "Environment", "IssuingMode", "IsActive",
                 "CreatedAt", "UpdatedAt")
            VALUES ($1, 'receptor-mig-issuer', '20111111112', 'Migrate Issuer', 'Monotributo',
                    'C', 11, 13, 1, 2, 'Production', 'ManualComprobantesEnLinea', TRUE, $2, $2)
            """,
            issuerId, now);
        await ExecAsync(
            """
            INSERT INTO "PlatformSubscriptionInvoices"
                ("Id", "StoreId", "StoreSubscriptionId", "SubscriptionChargeId",
                 "SubscriptionInvoiceHookId", "AuthorizedPaymentId", "IssuerId", "Environment",
                 "ReceiverDocTipo", "ReceiverDocNro", "ReceiverName", "ReceiverIvaCondition",
                 "AmountArs", "Currency", "Status", "IssuingMode", "CreatedAt", "UpdatedAt",
                 "FiscalYearEnd", "RetainUntil", "CondicionIvaReceptorId")
            VALUES ($1, $2, $3, $4, $5, 'pay-974-down-inv', $6, 'Production',
                    '80', '20111111112', 'Ana Pérez', 'Monotributo',
                    19999.00, 'ARS', 0, 'ManualComprobantesEnLinea', $7, $7,
                    DATE '2026-12-31', DATE '2031-12-31', $8)
            """,
            invoiceId, storeId, subId, chargeId, hookId, issuerId, now, condicionIvaReceptorId);
        return invoiceId;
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
