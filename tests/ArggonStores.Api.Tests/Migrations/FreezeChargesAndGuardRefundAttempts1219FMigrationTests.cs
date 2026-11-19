using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #1219 follow-up / Security-Data gate on #1231 (remaining money-path flag-on blocker):
/// <c>SubscriptionCharges</c> money/identity columns are frozen after insert and the app only keeps
/// the refund/NC flags + timestamp; a refund attempt must be derived from its parent charge at
/// INSERT time (store/provider/idempotency/amount match, charge Approved + RefundPending).
/// </summary>
[RequiresUnmigratedDatabase]
public sealed class FreezeChargesAndGuardRefundAttempts1219FMigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<FreezeChargesAndGuardRefundAttempts1219FMigrationTests>>
{
    private const string Before1219F = "20261106141253_EmailSendRecordsRetryWindowIndex745";

    private readonly PostgreSqlDatabaseFixture<FreezeChargesAndGuardRefundAttempts1219FMigrationTests> _fixture;

    public FreezeChargesAndGuardRefundAttempts1219FMigrationTests(
        PostgreSqlDatabaseFixture<FreezeChargesAndGuardRefundAttempts1219FMigrationTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task Charge_MoneyAndIdentityColumns_AreFrozen_FlagsUpdateAllowed()
    {
        await _fixture.ResetDatabaseAsync();
        var (chargeId, _, _) = await SeedChargeAsync(refundPending: true);

        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();

        foreach (var assignment in new[]
                 {
                     "\"AmountArs\" = 999.00",
                     "\"Status\" = 'Pending'",
                     "\"StoreId\" = gen_random_uuid()",
                     "\"ProviderPaymentId\" = 'mp-other'",
                     "\"CreatedAt\" = now() - interval '1 day'",
                 })
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, $"""
                UPDATE "SubscriptionCharges" SET {assignment} WHERE "Id" = '{chargeId}'::uuid;
                """));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
            Assert.Contains("immutable after insert", ex.MessageText, StringComparison.Ordinal);
        }

        // The app-writable state columns stay writable (owner path has the same grants as the app).
        await ExecAsync(owner, $"""
            UPDATE "SubscriptionCharges"
            SET "RefundPending" = "RefundPending", "NcPending" = "NcPending", "UpdatedAt" = now()
            WHERE "Id" = '{chargeId}'::uuid;
            """);
    }

    [Fact]
    public async Task RefundAttempt_Insert_MustMatchParentCharge()
    {
        await _fixture.ResetDatabaseAsync();
        var (chargeId, storeId, providerPaymentId) = await SeedChargeAsync(refundPending: true);
        var (notPendingChargeId, notPendingStoreId, notPendingProvider) = await SeedChargeAsync(refundPending: false);
        var idempotencyKey = "arrep-refund:" + chargeId.ToString("N");

        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();

        // A genuine attempt (derived from the charge) is accepted.
        await ExecAsync(owner, AttemptInsertSql(
            Guid.NewGuid(), storeId, chargeId, providerPaymentId, idempotencyKey, 1000m));

        // Missing parent charge fails with 23503 (the guard sees no row before any FK check).
        var missingCharge = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner,
            AttemptInsertSql(Guid.NewGuid(), storeId, Guid.NewGuid(), providerPaymentId, idempotencyKey, 1000m)));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, missingCharge.SqlState);

        // Every mismatch is rejected: amount above the charge, wrong provider, wrong idempotency,
        // wrong store, a charge that is not RefundPending, and non-Pending inserted state (the
        // sweep trusts an existing row, so a Succeeded/Failed-at-cap forgery must be impossible).
        foreach (var sql in new[]
                 {
                     AttemptInsertSql(Guid.NewGuid(), storeId, chargeId, providerPaymentId, idempotencyKey, 1000.01m),
                     AttemptInsertSql(Guid.NewGuid(), storeId, chargeId, "mp-other", idempotencyKey, 999m),
                     AttemptInsertSql(Guid.NewGuid(), storeId, chargeId, providerPaymentId, "arrep-refund:deadbeef", 999m),
                     AttemptInsertSql(Guid.NewGuid(), Guid.NewGuid(), chargeId, providerPaymentId, idempotencyKey, 999m),
                     AttemptInsertSql(Guid.NewGuid(), notPendingStoreId, notPendingChargeId, notPendingProvider,
                         "arrep-refund:" + notPendingChargeId.ToString("N"), 500m),
                     AttemptInsertSql(Guid.NewGuid(), storeId, chargeId, providerPaymentId, idempotencyKey, 0m),
                     AttemptInsertSql(Guid.NewGuid(), storeId, chargeId, providerPaymentId, idempotencyKey, 999m),
                     // Forged initial state: sweep would trust Succeeded (no MP call) or Failed-at-cap.
                     AttemptInsertSql(Guid.NewGuid(), storeId, chargeId, providerPaymentId, idempotencyKey, 1000m,
                         status: 2, mpRefundId: "fake-refund"),
                     AttemptInsertSql(Guid.NewGuid(), storeId, chargeId, providerPaymentId, idempotencyKey, 1000m,
                         status: 3, failureCount: 12),
                     AttemptInsertSql(Guid.NewGuid(), storeId, chargeId, providerPaymentId, idempotencyKey, 1000m,
                         status: 1, requestedAtSet: true),
                 })
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, sql));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
        }
    }

    [Fact]
    public async Task Down_DropsMoneyPathGuards()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();

        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();
        Assert.True(await TriggerExistsAsync("trg_subscription_charge_freeze_columns"));
        Assert.True(await TriggerExistsAsync("trg_subscription_charge_refund_attempt_guard_insert"));

        await migrator.MigrateAsync(Before1219F);
        Assert.False(await TriggerExistsAsync("trg_subscription_charge_freeze_columns"));
        Assert.False(await TriggerExistsAsync("trg_subscription_charge_refund_attempt_guard_insert"));

        await context.Database.MigrateAsync();
        Assert.True(await TriggerExistsAsync("trg_subscription_charge_freeze_columns"));
        Assert.True(await TriggerExistsAsync("trg_subscription_charge_refund_attempt_guard_insert"));
    }

    private async Task<(Guid ChargeId, Guid StoreId, string ProviderPaymentId)> SeedChargeAsync(bool refundPending)
    {
        await using var seed = _fixture.CreateContext();
        var storeId = Guid.NewGuid();
        var now = new DateTime(2026, 11, 6, 14, 0, 0, DateTimeKind.Utc);
        var store = new Store(
            storeId, "Money Store", "1 Test St", null, null, null, null, null, null,
            "money-1219f-" + storeId.ToString("N")[..8], now);
        seed.Stores.Add(store);
        if (!await seed.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
        {
            seed.SubscriptionPlans.Add(SubscriptionPlan.Create(
                SubscriptionPlan.SeedIds.B0, "B0", "Emprendedor", 19999.00m, 0m, 1_500_001m,
                isSelfServe: true, now));
        }
        var subscription = StoreSubscription.CreateTrial(storeId, now.AddDays(-5), SubscriptionPlan.SeedIds.B0);
        seed.StoreSubscriptions.Add(subscription);
        var planId = subscription.PlanId;
        var providerPaymentId = "mp-pay-" + Guid.NewGuid().ToString("N")[..8];
        var charge = SubscriptionCharge.CreateApproved(
            storeId, subscription.Id, planId, 1000m,
            providerPaymentId, now, refundPending: refundPending);
        seed.SubscriptionCharges.Add(charge);
        await seed.SaveChangesAsync();
        return (charge.Id, storeId, providerPaymentId);
    }

    private static string AttemptInsertSql(
        Guid attemptId, Guid storeId, Guid chargeId, string providerPaymentId,
        string idempotencyKey, decimal amountArs, int status = 0, string? mpRefundId = null,
        int failureCount = 0, bool requestedAtSet = false) => $"""
        INSERT INTO "SubscriptionChargeRefundAttempts"
            ("Id", "StoreId", "SubscriptionChargeId", "ProviderPaymentId", "IdempotencyKey",
             "AmountArs", "Status", "MpRefundId", "FailureCount", "RequestedAt", "CreatedAt", "UpdatedAt")
        VALUES
            ('{attemptId}'::uuid, '{storeId}'::uuid, '{chargeId}'::uuid, '{providerPaymentId}',
             '{idempotencyKey}', {amountArs.ToString(System.Globalization.CultureInfo.InvariantCulture)},
             {status}, {(mpRefundId is null ? "NULL" : $"'{mpRefundId}'")}, {failureCount},
             {(requestedAtSet ? "now()" : "NULL")}, now(), now());
        """;

    private async Task<bool> TriggerExistsAsync(string triggerName)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1 FROM pg_trigger t
                JOIN pg_class c ON c.oid = t.tgrelid
                WHERE t.tgname = @name AND t.tgenabled = 'O'
                  AND c.relname IN ('SubscriptionCharges', 'SubscriptionChargeRefundAttempts'));
            """, conn);
        cmd.Parameters.AddWithValue("name", triggerName);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task ExecAsync(NpgsqlConnection connection, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        await cmd.ExecuteNonQueryAsync();
    }
}
