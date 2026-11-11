using ArggonStores.DbScripts;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArggonStores.Tests.DbScripts;

/// <summary>
/// DbScripts commands end to end through <see cref="DbScriptsHost.RunAsync"/> on real
/// Postgres, with rows in two stores:
/// <list type="bullet">
/// <item>backfill-payment-ids --dry-run under a SELECT-only role: exit 0, reports every
/// store's candidates, writes nothing (any write would fail with permission denied).</item>
/// <item>backfill-payment-ids (real run): the unset tenant does not hide rows from the raw
/// SQL job, so every store is backfilled.</item>
/// <item>check-missing-store-prices under the SELECT-only role: platform scope sees every
/// store and the report stays read-only.</item>
/// <item>The backfill's unset tenant still fails closed for EF queries on tenant-scoped sets.</item>
/// </list>
/// </summary>
public class DbScriptsHostPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<DbScriptsHostPostgreSqlTests>>, IAsyncLifetime
{
    private const string ReadOnlyPassword = "dbscripts-readonly-test";

    private readonly PostgreSqlDatabaseFixture<DbScriptsHostPostgreSqlTests> _db;

    public DbScriptsHostPostgreSqlTests(PostgreSqlDatabaseFixture<DbScriptsHostPostgreSqlTests> db) => _db = db;

    private string ReadOnlyRole => $"{_db.DatabaseName}_ro";

    public Task InitializeAsync() => _db.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task BackfillPaymentIds_DryRun_ReadOnlyRole_ReportsEveryStore_AndWritesNothing()
    {
        var (storeA, storeB) = await SeedStoresAsync();
        var rowA = await SeedPaymentRowAsync(storeA, "11001");
        var rowB = await SeedPaymentRowAsync(storeB, "11002");
        var readOnly = await CreateReadOnlyConnectionStringAsync();

        var (exitCode, output, error) = await RunAsync(readOnly, "backfill-payment-ids", "--dry-run");

        Assert.True(exitCode == 0, $"exit {exitCode}; stderr: {error}");
        Assert.Contains("DRY RUN: 2 row(s) would be backfilled; 0 duplicate group(s). Nothing was written.", output);
        Assert.Contains($"SAMPLE {rowA}", output);
        Assert.Contains($"SAMPLE {rowB}", output);
        Assert.Equal(0L, await ScalarAsync("""SELECT count(*) FROM "PaymentTransactions" WHERE "ProviderPaymentId" IS NOT NULL"""));
    }

    [Fact]
    public async Task BackfillPaymentIds_RealRun_UnsetTenant_BackfillsEveryStore()
    {
        var (storeA, storeB) = await SeedStoresAsync();
        await SeedPaymentRowAsync(storeA, "12001");
        await SeedPaymentRowAsync(storeB, "12002");

        var (exitCode, output, error) = await RunAsync(_db.ConnectionString, "backfill-payment-ids", "--batch-size", "1");

        Assert.True(exitCode == 0, $"exit {exitCode}; stderr: {error}");
        Assert.Contains("OK: backfilled 2 row(s)", output);
        Assert.Equal(0L, await ScalarAsync("""SELECT count(*) FROM "PaymentTransactions" WHERE "ProviderPaymentId" IS NULL"""));
    }

    [Fact]
    public async Task CheckMissingStorePrices_ReadOnlyRole_ReportsEveryStore()
    {
        var (storeA, storeB) = await SeedStoresAsync();
        await using (var context = _db.CreateContext())
        {
            var now = DateTime.UtcNow;
            var category = new Category { Id = Guid.NewGuid(), Name = "DbScripts" };
            var product = new Product(Guid.NewGuid(), "DBS-1", "Yerba", null, UnitType.Unit, 0.21m, category.Id, now, true);
            context.Categories.Add(category);
            context.Products.Add(product);
            context.StoreProducts.Add(new StoreProduct { Id = Guid.NewGuid(), StoreId = storeA, ProductId = product.Id, AddedAt = now });
            context.StoreProducts.Add(new StoreProduct { Id = Guid.NewGuid(), StoreId = storeB, ProductId = product.Id, AddedAt = now });
            await context.SaveChangesAsync();
        }

        var readOnly = await CreateReadOnlyConnectionStringAsync();

        var (exitCode, output, error) = await RunAsync(readOnly, "check-missing-store-prices");

        Assert.True(exitCode == 0, $"exit {exitCode}; stderr: {error}");
        Assert.Contains("WARNING: 2 active StoreProduct link(s)", output);
        Assert.Contains("dbs-a/Yerba", output);
        Assert.Contains("dbs-b/Yerba", output);
    }

    [Fact]
    public async Task BackfillPaymentIds_DryRun_Duplicates_Returns3_AndWritesNothing()
    {
        var (storeA, storeB) = await SeedStoresAsync();
        var first = await SeedPaymentRowAsync(storeA, "13001");
        var second = await SeedPaymentRowAsync(storeB, "13001");
        await SeedPaymentRowAsync(storeA, "13002");

        var (exitCode, output, error) = await RunAsync(_db.ConnectionString, "backfill-payment-ids", "--dry-run");

        Assert.Equal(3, exitCode);
        Assert.Contains("DRY RUN: 3 row(s) would be backfilled; 1 duplicate group(s). Nothing was written.", output);
        Assert.Contains("DUPLICATE MercadoPago/13001:", output);
        Assert.Contains(first.ToString(), output);
        Assert.Contains(second.ToString(), output);
        Assert.DoesNotContain("FAILED", output);
        Assert.Empty(error);
        Assert.Equal(0L, await ScalarAsync("""SELECT count(*) FROM "PaymentTransactions" WHERE "ProviderPaymentId" IS NOT NULL"""));
    }

    [Fact]
    public async Task BackfillPaymentIds_RealRun_Duplicates_Returns3_WritesNothing_AndUsesErrorWriter()
    {
        var (storeA, storeB) = await SeedStoresAsync();
        var first = await SeedPaymentRowAsync(storeA, "14001");
        var second = await SeedPaymentRowAsync(storeB, "14001");
        await SeedPaymentRowAsync(storeA, "14002");

        var (exitCode, output, error) = await RunAsync(_db.ConnectionString, "backfill-payment-ids");

        Assert.Equal(3, exitCode);
        Assert.StartsWith("FAILED: Duplicate MercadoPago payment ids found", error);
        Assert.Contains(first.ToString(), error);
        Assert.Contains(second.ToString(), error);
        Assert.DoesNotContain("FAILED", output);
        Assert.Equal(0L, await ScalarAsync("""SELECT count(*) FROM "PaymentTransactions" WHERE "ProviderPaymentId" IS NOT NULL"""));
        Assert.Equal(3L, await ScalarAsync("""SELECT count(*) FROM "PaymentTransactions" WHERE "ProviderPaymentId" IS NULL"""));
    }

    [Fact]
    public async Task CheckMissingStorePrices_WithoutPlatformScope_Returns1()
    {
        var command = DbScriptsHost.Commands["check-missing-store-prices"] with { PlatformReason = null };
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await DbScriptsHost.RunCommandAsync(
            "check-missing-store-prices",
            command,
            [],
            output,
            error,
            DbScriptsHostTests.UseConnection(_db.ConnectionString));

        Assert.Equal(1, exitCode);
        Assert.Contains("Command 'check-missing-store-prices' failed: No store tenant is set", error.ToString());
        Assert.Empty(output.ToString());
    }

    [Fact]
    public async Task BackfillScope_EfQueryOnTenantScopedSet_FailsClosed()
    {
        using var host = DbScriptsHost.Build([], DbScriptsHostTests.UseConnection(_db.ConnectionString));
        using var scope = host.Services.CreateScope();
        using var tenantScope = DbScriptsHost.EnterTenantScope(
            scope.ServiceProvider, DbScriptsHost.Commands["backfill-payment-ids"]);
        var dbContext = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => dbContext.PaymentTransactions.CountAsync());
        Assert.Contains("No store tenant is set", ex.Message);
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(string connectionString, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await DbScriptsHost.RunAsync(args, output, error, DbScriptsHostTests.UseConnection(connectionString));
        return (exitCode, output.ToString(), error.ToString());
    }

    private async Task<(Guid StoreA, Guid StoreB)> SeedStoresAsync()
    {
        var storeA = Guid.NewGuid();
        var storeB = Guid.NewGuid();
        await using var context = _db.CreateContext();
        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(storeA, "DbScripts A", "1 Test St", null, null, null, null, null, null, "dbs-a", now));
        context.Stores.Add(new Store(storeB, "DbScripts B", "2 Test St", null, null, null, null, null, null, "dbs-b", now));
        await context.SaveChangesAsync();
        return (storeA, storeB);
    }

    private async Task<Guid> SeedPaymentRowAsync(Guid storeId, string providerReference)
    {
        await using var context = _db.CreateContext();
        var now = DateTime.UtcNow;
        var rowId = Guid.NewGuid();
        context.EcommerceOrders.Add(new EcommerceOrder(Guid.NewGuid(), storeId, Guid.NewGuid(), null!, "Jane", "jane@test.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null, 30m, 0m, 30m, now,
            EcommerceOrderStatus.Paid, PaymentStatus.Paid, now, now)
        {
            Items = [],
            PaymentTransactions =
            [
                new PaymentTransaction(rowId, storeId, "MercadoPago", 30m, PaymentStatus.Paid, now, providerReference, null, now),
            ],
        });
        await context.SaveChangesAsync();
        return rowId;
    }

    /// <summary>LOGIN role with CONNECT + SELECT only: any INSERT/UPDATE/DDL fails.</summary>
    private async Task<string> CreateReadOnlyConnectionStringAsync()
    {
        var role = ReadOnlyRole;
        await using (var connection = new NpgsqlConnection(_db.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"""
                DO $$ BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{role}') THEN
                        CREATE ROLE "{role}" LOGIN PASSWORD '{ReadOnlyPassword}' NOSUPERUSER NOCREATEDB NOCREATEROLE;
                    END IF;
                END $$;
                GRANT CONNECT ON DATABASE "{_db.DatabaseName}" TO "{role}";
                GRANT USAGE ON SCHEMA public TO "{role}";
                GRANT SELECT ON ALL TABLES IN SCHEMA public TO "{role}";
                """, connection);
            await command.ExecuteNonQueryAsync();
        }

        return new NpgsqlConnectionStringBuilder(_db.ConnectionString)
        {
            Username = role,
            Password = ReadOnlyPassword,
            // Fresh pool per role so no owner connection is reused.
            ApplicationName = "dbscripts-readonly-test",
        }.ConnectionString;
    }

    private async Task<long> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_db.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
