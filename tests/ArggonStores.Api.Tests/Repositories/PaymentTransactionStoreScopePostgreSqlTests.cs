using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Repositories;

/// <summary>
/// #1036 S4: <c>PaymentTransaction.StoreId</c> denorm + repository explicit store predicate
/// (ADR-0008 second check beside ambient HasQueryFilter).
/// </summary>
public class PaymentTransactionStoreScopePostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<PaymentTransactionStoreScopePostgreSqlTests>>
{
    private readonly PostgreSqlDatabaseFixture<PaymentTransactionStoreScopePostgreSqlTests> _fixture;

    public PaymentTransactionStoreScopePostgreSqlTests(
        PostgreSqlDatabaseFixture<PaymentTransactionStoreScopePostgreSqlTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task ListAndGetByOrderId_WrongStore_ReturnEmpty()
    {
        await _fixture.ResetDatabaseAsync();

        var storeA = Guid.Parse("a1036000-0000-0000-0000-00000000000a");
        var storeB = Guid.Parse("b1036000-0000-0000-0000-00000000000b");
        var orderBId = Guid.Parse("01036000-0000-0000-0000-0000000000bb");
        var now = DateTime.UtcNow;

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(storeA, "Pay Store A", "1 A St", null, null, null, null, null, null, "pay-a-1036", now));
            seed.Stores.Add(new Store(storeB, "Pay Store B", "1 B St", null, null, null, null, null, null, "pay-b-1036", now));
            seed.EcommerceOrders.Add(new EcommerceOrder(
                orderBId, storeB, Guid.NewGuid(), null, "B Customer", "b@test.com", null,
                FulfillmentMethod.Pickup, null, null, null, null, null, null,
                10m, 1m, 11m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending));
            seed.PaymentTransactions.Add(new PaymentTransaction(Guid.NewGuid(), storeB, orderBId, "MercadoPago", 11m, PaymentStatus.Pending, now, "pref-b-1036"));
            await seed.SaveChangesAsync();
        }

        await using var context = _fixture.CreateContext();
        var repo = new PaymentTransactionRepository(context);

        Assert.Empty(await repo.ListByOrderIdAsync(orderBId, storeA));
        Assert.Null(await repo.GetByOrderIdAsync(orderBId, storeA));

        var own = await repo.ListByOrderIdAsync(orderBId, storeB);
        Assert.Single(own);
        Assert.Equal("pref-b-1036", own[0].ProviderReference);
        Assert.Equal("pref-b-1036", (await repo.GetByOrderIdAsync(orderBId, storeB))!.ProviderReference);
    }

    [Fact]
    public async Task HasQueryFilter_AsStoreA_HidesStoreB_Payment()
    {
        await _fixture.ResetDatabaseAsync();

        var storeA = Guid.Parse("a1036000-0000-0000-0000-00000000001a");
        var storeB = Guid.Parse("b1036000-0000-0000-0000-00000000001b");
        var orderBId = Guid.Parse("01036000-0000-0000-0000-0000000001bb");
        var now = DateTime.UtcNow;

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(storeA, "Filter Store A", "1 A St", null, null, null, null, null, null, "flt-a-1036", now));
            seed.Stores.Add(new Store(storeB, "Filter Store B", "1 B St", null, null, null, null, null, null, "flt-b-1036", now));
            seed.EcommerceOrders.Add(new EcommerceOrder(
                orderBId, storeB, Guid.NewGuid(), null, "B Customer", "b@test.com", null,
                FulfillmentMethod.Pickup, null, null, null, null, null, null,
                10m, 1m, 11m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending));
            seed.PaymentTransactions.Add(new PaymentTransaction(
                Guid.NewGuid(), storeB, orderBId, "MercadoPago", 11m, PaymentStatus.Pending, now, "pref-filter-b"));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var context = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeA, "test-1036-filter-a"))
        {
            Assert.Empty(await context.PaymentTransactions.ToListAsync());
        }

        using (tenant.RunAs(storeB, "test-1036-filter-b"))
        {
            var row = Assert.Single(await context.PaymentTransactions.ToListAsync());
            Assert.Equal(storeB, row.StoreId);
            Assert.Equal("pref-filter-b", row.ProviderReference);
        }
    }

    [Fact]
    public async Task ListByOrderId_ReturnsRow_WithStoreIdColumn()
    {
        await _fixture.ResetDatabaseAsync();

        var storeB = Guid.Parse("b1036000-0000-0000-0000-00000000002b");
        var orderBId = Guid.Parse("01036000-0000-0000-0000-0000000002bb");
        var now = DateTime.UtcNow;

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(storeB, "Col Store B", "1 B St", null, null, null, null, null, null, "col-b-1036", now));
            seed.EcommerceOrders.Add(new EcommerceOrder(
                orderBId, storeB, Guid.NewGuid(), null, "B Customer", "b@test.com", null,
                FulfillmentMethod.Pickup, null, null, null, null, null, null,
                10m, 1m, 11m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending));
            seed.PaymentTransactions.Add(new PaymentTransaction(
                Guid.NewGuid(), storeB, orderBId, "MercadoPago", 11m, PaymentStatus.Pending, now, "pref-col-b"));
            await seed.SaveChangesAsync();
        }

        await using var context = _fixture.CreateContext();
        var repo = new PaymentTransactionRepository(context);
        var row = Assert.Single(await repo.ListByOrderIdAsync(orderBId, storeB));
        Assert.Equal(storeB, row.StoreId);
    }

}
