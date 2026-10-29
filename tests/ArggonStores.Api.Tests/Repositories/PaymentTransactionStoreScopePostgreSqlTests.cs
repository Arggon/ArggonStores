using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Repositories;

/// <summary>
/// #1036: <c>PaymentTransaction</c> has no <c>StoreId</c> column. Repository reads must
/// scope through the parent order so store A cannot load store B's provider references.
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
            seed.PaymentTransactions.Add(new PaymentTransaction(
                Guid.NewGuid(), orderBId, "MercadoPago", 11m, PaymentStatus.Pending, now, "pref-b-1036"));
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
}
