using ArggonStores.Tests.Common;
using Npgsql;

namespace ArggonStores.Tests.Migrations;








[RequiresUnmigratedDatabase]
public class RefundAttemptFreeze1219MigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<RefundAttemptFreeze1219MigrationTests>>
{
    private readonly PostgreSqlDatabaseFixture<RefundAttemptFreeze1219MigrationTests> _fixture;

    public RefundAttemptFreeze1219MigrationTests(
        PostgreSqlDatabaseFixture<RefundAttemptFreeze1219MigrationTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Trigger_RejectsMoneyAndIdentityRewrites_AllowsStateMachineUpdate()
    {
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();

        var id = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        var chargeId = Guid.NewGuid();




        await ExecAsync(owner, "SET session_replication_role = replica;");
        try
        {
            await ExecAsync(owner, $"""
                INSERT INTO "SubscriptionChargeRefundAttempts"
                    ("Id", "StoreId", "SubscriptionChargeId", "ProviderPaymentId", "IdempotencyKey",
                     "AmountArs", "Status", "CreatedAt", "UpdatedAt", "FailureCount")
                VALUES
                    ('{id}'::uuid, '{storeId}'::uuid, '{chargeId}'::uuid, 'mp-1',
                     'arrep-refund:{chargeId:N}', 1000.00, 0, now(), now(), 0);
                """);
        }
        finally
        {
            await ExecAsync(owner, "SET session_replication_role = origin;");
        }


        await ExecAsync(owner, $"""
            UPDATE "SubscriptionChargeRefundAttempts"
            SET "Status" = 1, "RequestedAt" = now(), "UpdatedAt" = now()
            WHERE "Id" = '{id}'::uuid;
            """);

        foreach (var assignment in new[]
                 {
                     "\"AmountArs\" = 999.00",
                     "\"IdempotencyKey\" = 'arrep-refund:other'",
                     "\"StoreId\" = gen_random_uuid()",
                     "\"ProviderPaymentId\" = 'mp-2'",
                     "\"CreatedAt\" = now() - interval '1 day'",
                 })
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, $"""
                UPDATE "SubscriptionChargeRefundAttempts" SET {assignment} WHERE "Id" = '{id}'::uuid;
                """));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
            Assert.Contains("immutable after insert", ex.MessageText, StringComparison.Ordinal);
        }


        await ExecAsync(owner, $"""DELETE FROM "SubscriptionChargeRefundAttempts" WHERE "Id" = '{id}'::uuid;""");
    }

    [Fact]
    public async Task Trigger_Exists_AsBeforeUpdateRowTrigger()
    {
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();

        var count = await ScalarAsync<long>(owner, """
            SELECT count(*)
            FROM pg_trigger t
            JOIN pg_class c ON c.oid = t.tgrelid
            WHERE c.relname = 'SubscriptionChargeRefundAttempts'
              AND t.tgname = 'trg_subscription_charge_refund_attempts_freeze_columns'
              AND t.tgtype::int & 2 = 2       -- BEFORE
              AND t.tgtype::int & 16 = 16     -- UPDATE
              AND t.tgtype::int & 1 = 1;      -- FOR EACH ROW
            """);

        Assert.Equal(1, count);
    }

    private static async Task ExecAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }
}
