using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Repositories;

/// <summary>
/// #1035: <c>LockStatusForUpdateAsync</c> is raw SQL (<see cref="Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.SqlQuery{TResult}"/>),
/// so EF <c>HasQueryFilter</c> never applies. Store A must not lock store B's order
/// when it passes its own store id — the <c>StoreId</c> predicate has to live in the SQL.
/// </summary>
public class OrderLockStatusStoreScopePostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<OrderLockStatusStoreScopePostgreSqlTests>>
{
    private readonly PostgreSqlDatabaseFixture<OrderLockStatusStoreScopePostgreSqlTests> _fixture;

    public OrderLockStatusStoreScopePostgreSqlTests(
        PostgreSqlDatabaseFixture<OrderLockStatusStoreScopePostgreSqlTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task LockStatusForUpdateAsync_WrongStore_ReturnsNullAndDoesNotLockRow()
    {
        await _fixture.ResetDatabaseAsync();

        var storeA = Guid.Parse("a1035000-0000-0000-0000-00000000000a");
        var storeB = Guid.Parse("b1035000-0000-0000-0000-00000000000b");
        var orderBId = Guid.Parse("01035000-0000-0000-0000-0000000000bb");
        var now = DateTime.UtcNow;

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(storeA, "Lock Store A", "1 A St", null, null, null, null, null, null, "lock-a-1035", now));
            seed.Stores.Add(new Store(storeB, "Lock Store B", "1 B St", null, null, null, null, null, null, "lock-b-1035", now));
            seed.EcommerceOrders.Add(new EcommerceOrder(
                orderBId, storeB, Guid.NewGuid(), null, "B Customer", "b@test.com", null,
                FulfillmentMethod.Pickup, null, null, null, null, null, null,
                10m, 1m, 11m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending));
            await seed.SaveChangesAsync();
        }

        await using var locker = _fixture.CreateContext();
        await using var lockerTx = await locker.Database.BeginTransactionAsync();
        var repo = new OrderRepository(locker);

        // Store A asks to lock store B's order — must miss (null) and must not take FOR UPDATE.
        var wrongStore = await repo.LockStatusForUpdateAsync(orderBId, storeA);
        Assert.Null(wrongStore);

        // While lockerTxn is still open, another connection must be able to FOR UPDATE
        // the same row immediately. A missing StoreId predicate would leave the row locked
        // and this SELECT would hit lock_timeout.
        await using (var probe = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await probe.OpenAsync();
            await using var probeTx = await probe.BeginTransactionAsync();
            await using (var setTimeout = probe.CreateCommand())
            {
                setTimeout.Transaction = (NpgsqlTransaction)probeTx;
                setTimeout.CommandText = "SET LOCAL lock_timeout = '250ms'";
                await setTimeout.ExecuteNonQueryAsync();
            }

            await using var cmd = probe.CreateCommand();
            cmd.Transaction = (NpgsqlTransaction)probeTx;
            cmd.CommandText = """SELECT "Status" FROM "EcommerceOrders" WHERE "Id" = @id FOR UPDATE""";
            cmd.Parameters.AddWithValue("id", orderBId);
            var status = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert.Equal((int)EcommerceOrderStatus.PendingPayment, status);
            await probeTx.RollbackAsync();
        }

        // Same-store lock still works and returns the committed status.
        var rightStore = await repo.LockStatusForUpdateAsync(orderBId, storeB);
        Assert.Equal(EcommerceOrderStatus.PendingPayment, rightStore);

        await lockerTx.RollbackAsync();
    }
}
