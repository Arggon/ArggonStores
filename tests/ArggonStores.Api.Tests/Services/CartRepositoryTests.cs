using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Services;

public class CartRepositoryTests : IClassFixture<PostgreSqlDatabaseFixture<CartRepositoryTests>>
{
    private readonly PostgreSqlDatabaseFixture<CartRepositoryTests> _fixture;

    public CartRepositoryTests(PostgreSqlDatabaseFixture<CartRepositoryTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task RemoveItems_StagesDeletionInChangeTracker_WithoutSaveChanges()
    {
        await using var scope = await _fixture.BeginScopeAsync();
        await using var context = scope.CreateContext();

        var cart = BuildCartWithItems();
        context.EcommerceCarts.Add(cart);
        await context.SaveChangesAsync();

        var repo = new CartRepository(context);

        repo.RemoveItems(cart.Items);

        Assert.NotEmpty(cart.Items);
        Assert.All(cart.Items, item =>
            Assert.Equal(EntityState.Deleted, context.Entry(item).State));
    }

    [Fact]
    public async Task AddItemsAsync_UsesAsyncEfVariant_AndForwardsCancellationToken()
    {
        // STRENGTHENED: EF Core's InMemory provider did NOT honor a pre-cancelled
        // token in AddRangeAsync (the call completed without throwing), so the test
        // could only assert that items get staged in the change tracker. Against a
        // relational provider (PostgreSQL) the pre-cancelled token must abort the
        // operation, so the contract is asserted as a cancellation.
        await using var scope = await _fixture.BeginScopeAsync();
        await using var context = scope.CreateContext();
        var repo = new CartRepository(context);

        var items = new[]
        {
            new EcommerceCartItem(Guid.NewGuid(), Guid.NewGuid(), "Milk", "1234567890", 10.00m, 1m, 0.10m, 10.00m, 1.00m, 11.00m),
            new EcommerceCartItem(Guid.NewGuid(), Guid.NewGuid(), "Bread", "0987654321", 3.50m, 1m, 0.10m, 3.50m, 0.35m, 3.85m)
        };

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repo.AddItemsAsync(items, cts.Token));
    }

    private static EcommerceCart BuildCartWithItems()
    {
        var now = DateTime.UtcNow;
        return new EcommerceCart(Guid.NewGuid(), Guid.NewGuid(), now, "buyer@test.com", 10.00m, 1.00m, 11.00m, now)
        {
            Items =
            [
                new EcommerceCartItem(Guid.NewGuid(), Guid.NewGuid(), "Milk", "1234567890", 10.00m, 1m, 0.10m, 10.00m, 1.00m, 11.00m),
                new EcommerceCartItem(Guid.NewGuid(), Guid.NewGuid(), "Bread", "0987654321", 3.50m, 1m, 0.10m, 3.50m, 0.35m, 3.85m)
            ]
        };
    }
}
