using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;





[RequiresUnmigratedDatabase]
public sealed class ArrepentimientoRefund1210MigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<ArrepentimientoRefund1210MigrationTests>>
{
    private const string Before1210 = "20261105120000_ExpandConstanciaDeliveryChannelMiSuscripcion1207";
    private const string Add1210 = "20261105164027_AddSubscriptionChargeRefundAttempts1210";
    private const string LegalFixes = "20261105172728_ArrepentimientoRefundLegalFixes1210";

    private readonly PostgreSqlDatabaseFixture<ArrepentimientoRefund1210MigrationTests> _fixture;

    public ArrepentimientoRefund1210MigrationTests(
        PostgreSqlDatabaseFixture<ArrepentimientoRefund1210MigrationTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task Up_Down_Up_RestoresFreezeWithoutBrokenVersionReference()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();


        NpgsqlConnection.ClearAllPools();
        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();
        Assert.Contains("NEW.\"Version\"", await GetFreezeFunctionDefAsync(), StringComparison.Ordinal);
        Assert.True(await TableExistsAsync("SubscriptionChargeRefundAttempts"));
        Assert.True(await ColumnExistsAsync("SubscriptionConstancias", "Version"));
        Assert.True(await ColumnExistsAsync("SubscriptionCharges", "NcPending"));
        Assert.True(await IndexExistsAsync("IX_SubscriptionCharges_RefundPendingApproved"));


        await migrator.MigrateAsync(Before1210);
        var freezeAfterDown = await GetFreezeFunctionDefAsync();
        Assert.DoesNotContain("NEW.\"Version\"", freezeAfterDown, StringComparison.Ordinal);
        Assert.False(await TableExistsAsync("SubscriptionChargeRefundAttempts"));
        Assert.False(await ColumnExistsAsync("SubscriptionConstancias", "Version"));



        Assert.Contains("subscription_constancia_retention_freeze", freezeAfterDown, StringComparison.Ordinal);


        await context.Database.MigrateAsync();
        Assert.Contains("NEW.\"Version\"", await GetFreezeFunctionDefAsync(), StringComparison.Ordinal);
        Assert.True(await TableExistsAsync("SubscriptionChargeRefundAttempts"));
        Assert.True(await ColumnExistsAsync("SubscriptionConstancias", "Version"));
        Assert.True(await IndexExistsAsync("UQ_SubChargeRefundAtt_Charge_Succeeded"));
        Assert.True(await IndexExistsAsync("IX_SubscriptionCharges_RefundPendingApproved"));


        var applied = await context.Database.GetAppliedMigrationsAsync();
        Assert.Contains(LegalFixes, applied);
        Assert.Contains(Add1210, applied);
    }

    private async Task<string> GetFreezeFunctionDefAsync()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT pg_get_functiondef(p.oid)
            FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.proname = 'subscription_constancia_retention_freeze';
            """,
            conn);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<bool> TableExistsAsync(string table)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
              SELECT 1 FROM information_schema.tables
              WHERE table_schema = 'public' AND table_name = @t);
            """,
            conn);
        cmd.Parameters.AddWithValue("t", table);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<bool> ColumnExistsAsync(string table, string column)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
              SELECT 1 FROM information_schema.columns
              WHERE table_schema = 'public' AND table_name = @t AND column_name = @c);
            """,
            conn);
        cmd.Parameters.AddWithValue("t", table);
        cmd.Parameters.AddWithValue("c", column);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<bool> IndexExistsAsync(string indexName)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """SELECT EXISTS (SELECT 1 FROM pg_indexes WHERE indexname = @n);""",
            conn);
        cmd.Parameters.AddWithValue("n", indexName);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }
}
