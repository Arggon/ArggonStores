using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>#1003a: retention schema Up/Down smoke on Testcontainers.</summary>
[RequiresUnmigratedDatabase]
public class RetentionSchema1003aMigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<RetentionSchema1003aMigrationTests>>
{
    private const string PreviousMigration = "20261030153556_AddStoreSubscriptionsLifecycleSweepIndex";

    private readonly PostgreSqlDatabaseFixture<RetentionSchema1003aMigrationTests> _fixture;

    public RetentionSchema1003aMigrationTests(
        PostgreSqlDatabaseFixture<RetentionSchema1003aMigrationTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task UpApplies_TablesIndexesLegalHoldAndPurgeEligibilityExist()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        foreach (var table in new[]
                 {
                     "StoreOperationalPurgeStates",
                     "FiscalArchiveBillingCharges",
                     "FiscalArchiveBillingEvents",
                     "FiscalArchiveMpPayments",
                     "StoreLegalHoldEvents",
                 })
        {
            await using var cmd = new NpgsqlCommand(
                """SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = @t;""",
                conn);
            cmd.Parameters.AddWithValue("t", table);
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = 'Stores' AND column_name = 'LegalHold';
            """,
            conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        foreach (var index in new[]
                 {
                     "IX_Stores_LegalHold",
                     "IX_StoreSubscriptions_PurgeEligibility",
                     "IX_StoreOperationalPurgeStates_Status_PurgeEligibleAt",
                     "UQ_FiscalArchiveBillingCharges_SourceChargeId",
                     "UQ_FiscalArchiveBillingEvents_SourceEventId",
                     "UQ_FiscalArchiveMpPayments_SourcePaymentTransactionId",
                     "IX_StoreLegalHoldEvents_StoreId_At",
                 })
        {
            await using var cmd = new NpgsqlCommand(
                """SELECT COUNT(*) FROM pg_indexes WHERE indexname = @i;""",
                conn);
            cmd.Parameters.AddWithValue("i", index);
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT pg_get_expr(i.indpred, i.indrelid)
            FROM pg_index i
            JOIN pg_class c ON c.oid = i.indexrelid
            WHERE c.relname = 'IX_StoreSubscriptions_PurgeEligibility';
            """,
            conn))
        {
            var pred = (string?)await cmd.ExecuteScalarAsync();
            Assert.Contains("Status", pred!, StringComparison.Ordinal);
            Assert.Contains("5", pred!, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Model_StoreOperationalPurgeState_IsITenantScoped_FiscalArchiveIsNot()
    {
        await using var context = _fixture.CreateContext();
        var purge = context.Model.FindEntityType(typeof(StoreOperationalPurgeState));
        Assert.NotNull(purge);
        Assert.True(typeof(ITenantScoped).IsAssignableFrom(typeof(StoreOperationalPurgeState)));
        Assert.True(purge!.GetDeclaredQueryFilters().Any());

        Assert.False(typeof(ITenantScoped).IsAssignableFrom(typeof(FiscalArchiveBillingCharge)));
        Assert.False(typeof(ITenantScoped).IsAssignableFrom(typeof(FiscalArchiveBillingEvent)));
        Assert.False(typeof(ITenantScoped).IsAssignableFrom(typeof(FiscalArchiveMpPayment)));
        Assert.False(typeof(ITenantScoped).IsAssignableFrom(typeof(StoreLegalHoldEvent)));
        Assert.False(context.Model.FindEntityType(typeof(FiscalArchiveBillingCharge))!.GetDeclaredQueryFilters().Any());
    }

    [Fact]
    public async Task PurgeState_RoundTrip_UnderStoreTenant()
    {
        await using var seed = _fixture.CreateContext();
        var storeId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        seed.Stores.Add(new Store(
            storeId, "PurgeStore", "Addr", null, null, null, null, null, null, $"purge-{storeId:N}"[..20], now));
        await seed.SaveChangesAsync();

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var storeCtx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "test-1003a-purge-state"))
        {
            var state = StoreOperationalPurgeState.CreatePending(
                storeId, now.AddDays(-90), now, now);
            storeCtx.StoreOperationalPurgeStates.Add(state);
            await storeCtx.SaveChangesAsync();

            var loaded = await storeCtx.StoreOperationalPurgeStates.SingleAsync(s => s.StoreId == storeId);
            Assert.Equal(OperationalPurgeStatus.Pending, loaded.Status);
            Assert.Null(loaded.ExportCompletedAt);

            // #1143: ExportCompletedAt is DEFINER-only for app; owner SQL seed for schema smoke.
            await storeCtx.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE "StoreOperationalPurgeStates" SET "ExportCompletedAt" = {now}, "UpdatedAt" = {now} WHERE "StoreId" = {storeId};""");
            storeCtx.ChangeTracker.Clear();
            Assert.NotNull((await storeCtx.StoreOperationalPurgeStates.SingleAsync()).ExportCompletedAt);
        }
    }

    [Fact]
    public async Task Store_LegalHold_SetClearReset_WritesEventsAndKeepsSetProvenance()
    {
        await using var context = _fixture.CreateContext();
        var storeId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var setBy1 = Guid.NewGuid();
        var clearedBy = Guid.NewGuid();
        var setBy2 = Guid.NewGuid();
        var store = new Store(
            storeId, "HoldStore", "Addr", null, null, null, null, null, null, $"hold-{storeId:N}"[..20], now);
        context.Stores.Add(store);
        await context.SaveChangesAsync();

        var setEvt = store.SetLegalHold(LegalHoldReasonCode.Litigation, setBy1, now);
        context.StoreLegalHoldEvents.Add(setEvt);
        await context.SaveChangesAsync();

        var reloaded = await context.Stores.AsNoTracking().SingleAsync(s => s.Id == storeId);
        Assert.True(reloaded.LegalHold);
        Assert.Equal(LegalHoldReasonCode.Litigation, reloaded.LegalHoldReasonCode);
        Assert.Equal(setBy1, reloaded.LegalHoldSetBy);
        Assert.NotNull(reloaded.LegalHoldSetAt);
        Assert.Null(reloaded.LegalHoldClearedBy);

        var clearEvt = store.ClearLegalHold(clearedBy, "dispute-resolved", now.AddMinutes(1));
        context.StoreLegalHoldEvents.Add(clearEvt);
        await context.SaveChangesAsync();
        reloaded = await context.Stores.AsNoTracking().SingleAsync(s => s.Id == storeId);
        Assert.False(reloaded.LegalHold);
        Assert.Equal(LegalHoldReasonCode.Litigation, reloaded.LegalHoldReasonCode); // Set* kept
        Assert.Equal(setBy1, reloaded.LegalHoldSetBy);
        Assert.Equal(clearedBy, reloaded.LegalHoldClearedBy);
        Assert.Equal("dispute-resolved", reloaded.LegalHoldClearReason);
        Assert.NotNull(reloaded.LegalHoldClearedAt);

        var resetEvt = store.SetLegalHold(LegalHoldReasonCode.RegulatoryRequest, setBy2, now.AddMinutes(2));
        context.StoreLegalHoldEvents.Add(resetEvt);
        await context.SaveChangesAsync();
        reloaded = await context.Stores.AsNoTracking().SingleAsync(s => s.Id == storeId);
        Assert.True(reloaded.LegalHold);
        Assert.Equal(LegalHoldReasonCode.RegulatoryRequest, reloaded.LegalHoldReasonCode);
        Assert.Equal(setBy2, reloaded.LegalHoldSetBy);
        Assert.Null(reloaded.LegalHoldClearedBy);
        Assert.Null(reloaded.LegalHoldClearedAt);
        Assert.Null(reloaded.LegalHoldClearReason);

        var events = await context.StoreLegalHoldEvents.AsNoTracking()
            .Where(e => e.StoreId == storeId)
            .OrderBy(e => e.At)
            .ToListAsync();
        Assert.Equal(3, events.Count);
        Assert.Equal(LegalHoldAction.Set, events[0].Action);
        Assert.Equal(setBy1, events[0].Actor);
        Assert.Equal(LegalHoldAction.Cleared, events[1].Action);
        Assert.Equal(clearedBy, events[1].Actor);
        Assert.Equal("dispute-resolved", events[1].ClearReason);
        Assert.Equal(LegalHoldAction.Set, events[2].Action);
        Assert.Equal(setBy2, events[2].Actor);
    }


    [Fact]
    public async Task Owner_Truncate_AppendOnlyAndFiscalArchive_IsBlockedByTrigger()
    {
        // #1003b: BEFORE TRUNCATE fires for the table owner too (unless session_replication_role
        // = replica). Test reset uses replica; this proves the guard still exists for origin.
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        foreach (var table in new[]
                 {
                     "FiscalArchiveBillingCharges",
                     "FiscalArchiveBillingEvents",
                     "FiscalArchiveMpPayments",
                     "StoreLegalHoldEvents",
                     "OperationalPurgeStepAudits",
                 })
        {
            await using var cmd = new NpgsqlCommand($"TRUNCATE \"{table}\";", conn);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Equal("42501", ex.SqlState);
            Assert.Contains("append-only", ex.MessageText, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("TRUNCATE", ex.MessageText, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task DownThenUp_ReappliesRetentionSchema()
    {
        await using var context = _fixture.CreateContext();
        await context.Database.MigrateAsync(PreviousMigration);

        await using (var check = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await check.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = 'StoreOperationalPurgeStates';""",
                check);
            Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await context.Database.MigrateAsync();

        await using (var check = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await check.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """SELECT COUNT(*) FROM pg_indexes WHERE indexname = 'IX_StoreSubscriptions_PurgeEligibility';""",
                check);
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }
    }
}
