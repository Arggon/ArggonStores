using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// T-mig-1 / T-mig-2 / T-plan-1 (seed): Slice 1 billing migration smoke on Testcontainers.
/// Fixture already ran MigrateAsync once; seed must survive (do not truncate plans away).
/// </summary>
[RequiresUnmigratedDatabase]
public class SubscriptionBillingSlice1MigrationTests : IClassFixture<PostgreSqlDatabaseFixture<SubscriptionBillingSlice1MigrationTests>>
{
    private readonly PostgreSqlDatabaseFixture<SubscriptionBillingSlice1MigrationTests> _fixture;

    public SubscriptionBillingSlice1MigrationTests(PostgreSqlDatabaseFixture<SubscriptionBillingSlice1MigrationTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task T_mig_1_UpApplies_SeedB0ToB4_AndHookUniquesExist()
    {
        await using var context = _fixture.CreateContext();

        var plans = await context.SubscriptionPlans.AsNoTracking()
            .OrderBy(p => p.VolumeMinArs)
            .ToListAsync();
        Assert.Equal(5, plans.Count);
        Assert.Equal("B0", plans[0].Code);
        Assert.Equal(19999.00m, plans[0].AmountArs);
        Assert.Equal(0m, plans[0].VolumeMinArs);
        Assert.Equal(1_500_001m, plans[0].VolumeMaxArs);
        Assert.True(plans[0].IsSelfServe);
        Assert.Equal(SubscriptionPlan.SeedIds.B0, plans[0].Id);
        Assert.Equal("B4", plans[4].Code);
        Assert.Null(plans[4].VolumeMaxArs);
        Assert.False(plans[4].IsSelfServe);
        Assert.Equal(349999.00m, plans[4].AmountArs);
        SubscriptionPlan.AssertPublishedContiguousNonOverlapping(plans);

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_indexes
            WHERE indexname = 'UQ_SubscriptionInvoiceHooks_AuthorizedPaymentId';
            """, conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_indexes
            WHERE indexname = 'IX_SubscriptionInvoiceHooks_Pending';
            """, conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_trigger
            WHERE tgname = 'trg_StoreSubscriptionEvents_append_only';
            """, conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_indexes
            WHERE indexname = 'UQ_SubscriptionCharges_ProviderPaymentId';
            """, conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }
    }

    [Fact]
    public async Task T_mig_2_ChargeProviderPaymentId_FilteredUniqueExists()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT i.indisunique, pg_get_expr(i.indpred, i.indrelid)
            FROM pg_index i
            JOIN pg_class c ON c.oid = i.indexrelid
            WHERE c.relname = 'UQ_SubscriptionCharges_ProviderPaymentId';
            """, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.True(reader.GetBoolean(0));
        Assert.Contains("ProviderPaymentId", reader.GetString(1), StringComparison.Ordinal);
        Assert.Contains("IS NOT NULL", reader.GetString(1), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task T_mig_1_DownThenUp_ReappliesSeed()
    {
        await using var context = _fixture.CreateContext();
        await context.Database.MigrateAsync("20261028020000_AddProviderPaymentIdUniqueIndex");
        await using (var check = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await check.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = 'SubscriptionPlans';""", check);
            Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await context.Database.MigrateAsync();
        Assert.Equal(5, await context.SubscriptionPlans.CountAsync());
    }
}
