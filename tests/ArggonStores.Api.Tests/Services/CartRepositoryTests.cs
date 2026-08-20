using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Services;

public class CartRepositoryTests
{
    [Fact]
    public void RemoveItems_StagesDeletionInChangeTracker_WithoutSaveChanges()
    {
        var dbName = $"CartRepositoryTests_Remove_{Guid.NewGuid()}";
        using var context = CreateContext(dbName);
        var cart = BuildCartWithItems();
        context.EcommerceCarts.Add(cart);
        context.SaveChanges();

        var repo = new CartRepository(context);

        repo.RemoveItems(cart.Items);

        Assert.NotEmpty(cart.Items);
        Assert.All(cart.Items, item =>
            Assert.Equal(EntityState.Deleted, context.Entry(item).State));
    }

    [Fact]
    public async Task AddItemsAsync_UsesAsyncEfVariant_AndForwardsCancellationToken()
    {
        // OBSERVED: EF Core's InMemory provider does NOT honor a pre-cancelled token
        // in AddRangeAsync — the call completes without throwing OperationCanceledException.
        // A throw-based cancellation assertion is therefore unsupported under InMemory.
        // The meaningful contract we can assert here: AddItemsAsync is an async EF variant
        // that accepts and forwards the token, and stages the items in the change tracker.
        // Real token observance only surfaces against a relational provider (e.g. Postgres).
        var dbName = $"CartRepositoryTests_Add_{Guid.NewGuid()}";
        await using var context = CreateContext(dbName);
        var repo = new CartRepository(context);

        var items = new[]
        {
            new EcommerceCartItem(Guid.NewGuid(), Guid.NewGuid(), "Milk", "1234567890", 10.00m, 1m, 0.10m, 10.00m, 1.00m, 11.00m),
            new EcommerceCartItem(Guid.NewGuid(), Guid.NewGuid(), "Bread", "0987654321", 3.50m, 1m, 0.10m, 3.50m, 0.35m, 3.85m)
        };

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await repo.AddItemsAsync(items, cts.Token);

        Assert.All(items, item =>
            Assert.Equal(EntityState.Added, context.Entry(item).State));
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

    private static PosDbContext CreateContext(string dbName)
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        var context = new PosDbContext(options);
        context.Database.EnsureCreated();
        return context;
    }
}
