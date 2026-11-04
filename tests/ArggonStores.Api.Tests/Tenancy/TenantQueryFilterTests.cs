using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Tenancy;

/// <summary>
/// ADR-0008 / #1006 S2: EF HasQueryFilter on ITenantScoped with Testcontainers.
/// </summary>
public class TenantQueryFilterTests : IClassFixture<PostgreSqlDatabaseFixture<TenantQueryFilterTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<TenantQueryFilterTests> _fixture;

    private static readonly Guid StoreAId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid StoreBId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private static readonly Guid ProductId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");

    public TenantQueryFilterTests(PostgreSqlDatabaseFixture<TenantQueryFilterTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var ctx = _fixture.CreateContext();
        await SeedAsync(ctx);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task AsStoreA_FilteredSets_HideStoreB_Rows()
    {
        var tenant = NewTenant();
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(StoreAId, "test-store-a"))
        {
            Assert.Equal(1, await ctx.StoreInventories.CountAsync());
            Assert.Equal(StoreAId, (await ctx.StoreInventories.SingleAsync()).StoreId);

            Assert.Equal(1, await ctx.StoreProducts.CountAsync());
            Assert.Equal(1, await ctx.StoreProductPrices.CountAsync());
            Assert.Equal(1, await ctx.StoreSettings.CountAsync());
            Assert.Equal(1, await ctx.EcommerceOrders.CountAsync());
            Assert.Equal(1, await ctx.EcommerceCarts.CountAsync());
            Assert.Empty(await ctx.StoreInventories.Where(i => i.StoreId == StoreBId).ToListAsync());
        }
    }

    [Fact]
    public async Task UnsetTenant_QueryFilteredSet_Throws()
    {
        var tenant = NewTenant();
        await using var ctx = _fixture.CreateContext(tenant);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ctx.StoreInventories.CountAsync());
        Assert.Contains("No store tenant is set", ex.Message);
    }

    [Fact]
    public async Task RunAsPlatform_SeesAllStores_Inventory()
    {
        var tenant = NewTenant();
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAsPlatform("test-platform"))
        {
            Assert.Equal(2, await ctx.StoreInventories.CountAsync());
        }
    }

    [Fact]
    public async Task ExecuteUpdate_AsStoreA_DoesNotChangeStoreB_Stock()
    {
        var tenant = NewTenant();
        await using var ctx = _fixture.CreateContext(tenant);
        var repo = new StoreInventoryRepository(ctx);

        using (tenant.RunAs(StoreAId, "test-deduct-a"))
        {
            var ok = await repo.TryDeductStockAtomicallyAsync(StoreAId, ProductId, 1m);
            Assert.True(ok);
        }

        using (tenant.RunAs(StoreBId, "test-read-b"))
        {
            var b = await ctx.StoreInventories.SingleAsync(i => i.ProductId == ProductId);
            Assert.Equal(100m, b.Stock);
        }

        using (tenant.RunAs(StoreAId, "test-read-a"))
        {
            var a = await ctx.StoreInventories.SingleAsync(i => i.ProductId == ProductId);
            Assert.Equal(9m, a.Stock);
        }
    }

    [Fact]
    public async Task ExecuteDelete_AsStoreA_DoesNotDeleteStoreB_Cart()
    {
        var tenant = NewTenant();
        await using var ctx = _fixture.CreateContext(tenant);

        using (tenant.RunAs(StoreAId, "test-delete-a-carts"))
        {
            var deleted = await ctx.EcommerceCarts.ExecuteDeleteAsync();
            Assert.Equal(1, deleted);
        }

        using (tenant.RunAs(StoreBId, "test-read-b-carts"))
        {
            Assert.Equal(1, await ctx.EcommerceCarts.CountAsync());
        }
    }

    [Fact]
    public async Task GetStockForProductIdsAsync_AsStoreA_DoesNotReturnStoreB_Rows()
    {
        // Documents #1034: explicit StoreId + ambient filter = only store A rows.
        var tenant = NewTenant();
        await using var ctx = _fixture.CreateContext(tenant);
        var repo = new StoreInventoryRepository(ctx);

        using (tenant.RunAs(StoreAId, "test-stock-ids"))
        {
            var rows = await repo.GetStockForProductIdsAsync(StoreAId, [ProductId]);
            Assert.Single(rows);
            Assert.Equal(StoreAId, rows[0].StoreId);
        }
    }

    [Fact]
    public void Model_AppliesTenantFilter_ToAllITenantScopedEntities()
    {
        var tenant = NewTenant();
        using var ctx = _fixture.CreateContext(tenant);
        var filtered = ctx.Model.GetEntityTypes()
            .Where(e => typeof(ITenantScoped).IsAssignableFrom(e.ClrType))
            .Select(e => e.ClrType.Name)
            .OrderBy(n => n)
            .ToList();

        Assert.Contains("StoreInventory", filtered);
        Assert.Contains("StoreProduct", filtered);
        Assert.Contains("StoreProductPrice", filtered);
        Assert.Contains("StoreSettings", filtered);
        Assert.Contains("StoreCustomer", filtered);
        Assert.Contains("CashShift", filtered);
        Assert.Contains("EcommerceOrder", filtered);
        Assert.Contains("EcommerceCart", filtered);
        Assert.Contains("OrderAttentionHistory", filtered);
        Assert.Contains("StoreSubscription", filtered);
        Assert.Contains("StoreSubscriptionEvent", filtered);
        Assert.Contains("SubscriptionCharge", filtered);
        Assert.Contains("SubscriptionInvoiceHook", filtered);
        Assert.Contains("MerchantAgreementAcceptance", filtered);
        Assert.Contains("StoreOperationalPurgeState", filtered);
        Assert.Contains("PaymentTransaction", filtered);
        Assert.Contains("SubscriptionCancellationRequest", filtered);
        Assert.Contains("SubscriptionConstancia", filtered);
        Assert.Contains("SubscriptionConstanciaDelivery", filtered);
        Assert.Contains("EmailSendRecord", filtered);
        Assert.Contains("PlatformSubscriptionInvoice", filtered);
        Assert.Contains("PlatformSubscriptionCreditNote", filtered);
        Assert.Contains("PlatformSubscriptionInvoiceAttempt", filtered);
        Assert.Contains("PlatformSubscriptionCreditNoteAttempt", filtered);

        foreach (var name in filtered)
        {
            var et = ctx.Model.GetEntityTypes().Single(e => e.ClrType.Name == name);
            Assert.True(et.GetDeclaredQueryFilters().Any(), $"{name} missing HasQueryFilter");
        }

        foreach (var exempt in new[] { "MercadoPagoOAuthState", "Product", "Category", "Store", "Customer", "SubscriptionPlan", "MerchantAgreementDocument", "FiscalArchiveBillingCharge", "FiscalArchiveBillingEvent", "FiscalArchiveMpPayment", "StoreLegalHoldEvent" })
        {
            var et = ctx.Model.GetEntityTypes().Single(e => e.ClrType.Name == exempt);
            Assert.False(et.GetDeclaredQueryFilters().Any(), $"{exempt} must not have a tenant HasQueryFilter");
        }
    }


    [Fact]
    public async Task EmailSendRecords_AsStoreA_HideStoreB()
    {
        // Architect H4
        var tenant = NewTenant();
        await using var ctx = _fixture.CreateContext(tenant);
        var now = DateTime.UtcNow;

        using (tenant.RunAsPlatform("seed-email-h4"))
        {
            ctx.EmailSendRecords.Add(EmailSendRecord.Create(
                StoreAId, "acuse:tramite-a:baja", "acuse-cancelacion", "a***@x.com",
                EmailSendRecord.StatusSucceeded, now, "op-a"));
            ctx.EmailSendRecords.Add(EmailSendRecord.Create(
                StoreBId, "acuse:tramite-b:baja", "acuse-cancelacion", "b***@x.com",
                EmailSendRecord.StatusSucceeded, now, "op-b"));
            await ctx.SaveChangesAsync();
        }

        using (tenant.RunAs(StoreAId, "read-email-a"))
        {
            Assert.Equal(1, await ctx.EmailSendRecords.CountAsync());
            Assert.Equal(StoreAId, (await ctx.EmailSendRecords.SingleAsync()).StoreId);
            Assert.Empty(await ctx.EmailSendRecords.Where(r => r.StoreId == StoreBId).ToListAsync());
        }
    }

    private static TenantContext NewTenant() => new(NullLogger<TenantContext>.Instance);

    private static async Task SeedAsync(PosDbContext ctx)
    {
        var now = DateTime.UtcNow;
        ctx.Stores.AddRange(
            new Store(StoreAId, "Store A", "1 A St", null, null, null, null, null, null, "tenant-a", now),
            new Store(StoreBId, "Store B", "1 B St", null, null, null, null, null, null, "tenant-b", now));

        var categoryId = Guid.Parse("dddddddd-dddd-dddd-dddd-ddddddddddd1");
        ctx.Categories.Add(new Category { Id = categoryId, Name = "Cat" });
        ctx.Products.Add(new Product(ProductId, "1001", "Shared", null, UnitType.Unit, 0m, categoryId, now, true));

        foreach (var storeId in new[] { StoreAId, StoreBId })
        {
            ctx.StoreProducts.Add(new StoreProduct
            {
                Id = Guid.NewGuid(),
                StoreId = storeId,
                ProductId = ProductId,
                AddedAt = now,
                IsActive = true
            });
            ctx.StoreProductPrices.Add(new StoreProductPrice
            {
                Id = Guid.NewGuid(),
                StoreId = storeId,
                ProductId = ProductId,
                Price = 10m,
                UpdatedAt = now
            });
            ctx.StoreInventories.Add(new StoreInventory(
                Guid.NewGuid(),
                storeId,
                ProductId,
                storeId == StoreAId ? 10m : 100m,
                0,
                now));
            ctx.StoreSettings.Add(new StoreSettings(Guid.NewGuid(), storeId));

            var cartId = Guid.NewGuid();
            ctx.EcommerceCarts.Add(new EcommerceCart(cartId, storeId, now));
            ctx.EcommerceOrders.Add(new EcommerceOrder(
                Guid.NewGuid(),
                storeId,
                cartId,
                "tok-" + storeId.ToString("N")[..8],
                "Cust",
                "c@example.com",
                null,
                FulfillmentMethod.Pickup,
                null,
                null,
                null,
                null,
                null,
                null,
                10m,
                0m,
                10m,
                now,
                paymentMethod: PaymentMethod.Cash));
        }

        await ctx.SaveChangesAsync();
    }
}
