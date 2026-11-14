using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Fluent, idempotent builder for the duplicated integration-test seed data. It
/// consolidates the "storefront/cart catalog" and "milk/bananas catalog" seed blocks
/// (Store / Category / Product / StoreProduct / StoreInventory / StoreProductPrice /
/// cashier User) that were previously copy-pasted across ~23-27 test files.
/// </summary>
/// <remarks>
/// <para>
/// Every <c>With*</c> method registers an idempotent seed action guarded by
/// <see cref="AnyAsync"/> / <see cref="SingleOrDefaultAsync"/> checks against the
/// entity's primary key or its unique natural key (e.g. <c>Product.Barcode</c>,
/// <c>StoreProduct(StoreId, ProductId)</c>, <c>User.Username</c>). Calling
/// <see cref="SaveAsync(PosDbContext)"/> runs each action once and saves the result, so
/// the same builder can be run repeatedly against the same database without
/// duplicate-primary-key or unique-violation failures.
/// </para>
/// <para>
/// The canonical static Guids and subdomain (<see cref="ProductMilkId"/>,
/// <see cref="StoreSubdomain"/>, …) match the values the existing test classes already
/// use, so migrated classes produce identical entities. Where the original seeds vary
/// (store/cashier identity, subdomain, or product/category identity for the
/// milk/bananas catalog), the corresponding methods accept those as parameters with
/// canonical defaults.
/// </para>
/// </remarks>
public sealed class TestDataBuilder
{
    // ── Canonical static Guids / subdomain (storefront/cart catalog) ──────────
    public static readonly Guid ProductMilkId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid ProductBananasId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid ProductBreadId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    public static readonly Guid ProductInactiveId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    public static readonly Guid ProductOutOfStockId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    public static readonly Guid CashierUserId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    public static readonly Guid StoreId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    public const string StoreSubdomain = "newstore1777320395";

    public static readonly Guid DairyCategoryId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    public static readonly Guid ProduceCategoryId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    public static readonly Guid BakeryCategoryId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    private readonly List<Func<PosDbContext, DateTime, Task>> _seedActions = new();

    /// <summary>
    /// Registers a <see cref="Store"/> with the given identity and subdomain.
    /// </summary>
    public TestDataBuilder WithStore(Guid id, string name, string address, string subdomain)
    {
        _seedActions.Add(async (context, now) =>
        {
            if (await context.Stores.AnyAsync(s => s.Id == id)) return;
            context.Stores.Add(new Store(id, name, address, null, null, null, null, null, null, subdomain, now));
        });
        return this;
    }

    /// <summary>
    /// Registers a <see cref="Store"/> with the given identity and subdomain,
    /// seeded inactive (<c>IsActive = false</c>) — storefront endpoints must treat
    /// it like an unknown store.
    /// </summary>
    public TestDataBuilder WithInactiveStore(Guid id, string name, string address, string subdomain)
    {
        _seedActions.Add(async (context, now) =>
        {
            if (await context.Stores.AnyAsync(s => s.Id == id)) return;
            var store = new Store(id, name, address, null, null, null, null, null, null, subdomain, now);
            store.Deactivate();
            context.Stores.Add(store);
        });
        return this;
    }

    /// <summary>
    /// Registers a <see cref="Category"/>, optionally nested under a parent.
    /// </summary>
    public TestDataBuilder WithCategory(Guid id, string name, Guid? parentCategoryId = null, Guid? ownerStoreId = null)
    {
        _seedActions.Add(async (context, _) =>
        {
            if (await context.Categories.AnyAsync(c => c.Id == id || (c.Name == name && c.ParentCategoryId == parentCategoryId))) return;
            context.Categories.Add(new Category { Id = id, Name = name, ParentCategoryId = parentCategoryId, OwnerType = ownerStoreId is null ? OwnerType.Platform : OwnerType.Store, OwnerStoreId = ownerStoreId });
        });
        return this;
    }

    /// <summary>
    /// Registers a <see cref="Product"/> under the given category.
    /// </summary>
    public TestDataBuilder WithProduct(Guid id, string barcode, string name, UnitType unitType, decimal taxRate, Guid categoryId, bool isActive = true, Guid? ownerStoreId = null)
    {
        _seedActions.Add(async (context, now) =>
        {
            if (await context.Products.AnyAsync(p => p.Id == id || p.Barcode == barcode)) return;
            var product = new Product(id, barcode, name, null, unitType, taxRate, categoryId, now, isActive);
            if (ownerStoreId is { } owner)
                product.AssignOwner(owner);
            context.Products.Add(product);
        });
        return this;
    }

    /// <summary>
    /// Registers a <see cref="StoreProduct"/> link, guarded by the unique
    /// <c>(StoreId, ProductId)</c> index.
    /// </summary>
    public TestDataBuilder WithStoreProduct(Guid storeId, Guid productId, bool isActive = true)
    {
        _seedActions.Add(async (context, now) =>
        {
            if (await context.StoreProducts.AnyAsync(sp => sp.StoreId == storeId && sp.ProductId == productId)) return;
            context.StoreProducts.Add(new StoreProduct { Id = Guid.NewGuid(), StoreId = storeId, ProductId = productId, AddedAt = now, IsActive = isActive });
        });
        return this;
    }

    /// <summary>
    /// Registers a <see cref="StoreInventory"/> row, guarded by the unique
    /// <c>(StoreId, ProductId)</c> index.
    /// </summary>
    public TestDataBuilder WithInventory(Guid storeId, Guid productId, decimal stock, int minStock = 10)
    {
        _seedActions.Add(async (context, now) =>
        {
            if (await context.StoreInventories.AnyAsync(si => si.StoreId == storeId && si.ProductId == productId)) return;
            context.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), storeId, productId, stock, minStock, now));
        });
        return this;
    }

    /// <summary>
    /// Registers a <see cref="StoreProductPrice"/> row, guarded by the unique
    /// <c>(StoreId, ProductId)</c> index.
    /// </summary>
    public TestDataBuilder WithPrice(Guid storeId, Guid productId, decimal price)
    {
        _seedActions.Add(async (context, now) =>
        {
            if (await context.StoreProductPrices.AnyAsync(sp => sp.StoreId == storeId && sp.ProductId == productId)) return;
            context.StoreProductPrices.Add(new StoreProductPrice { Id = Guid.NewGuid(), StoreId = storeId, ProductId = productId, Price = price, UpdatedAt = now });
        });
        return this;
    }

    /// <summary>
    /// Registers a <see cref="User"/> with an arbitrary role, guarded by Id/Username.
    /// </summary>
    public TestDataBuilder WithUser(Guid id, string username, string password, string fullName, UserRole role, Guid? storeId, bool isActive = true)
    {
        _seedActions.Add(async (context, now) =>
        {
            if (await context.Users.AnyAsync(u => u.Id == id || u.Username == username)) return;
            context.Users.Add(new User
            {
                Id = id,
                Username = username,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                FullName = fullName,
                Role = role,
                StoreId = storeId,
                IsActive = isActive,
                CreatedAt = now
            });
        });
        return this;
    }

    /// <summary>
    /// Registers a <see cref="ProductImage"/> row, guarded by the image id. The bytes are
    /// stored as given (the API validates uploads before persisting; seeds bypass the form).
    /// </summary>
    public TestDataBuilder WithProductImage(
        Guid id,
        Guid productId,
        byte[] data,
        string contentType,
        int sortOrder = 0)
    {
        _seedActions.Add(async (context, now) =>
        {
            if (await context.ProductImages.AnyAsync(pi => pi.Id == id)) return;
            context.ProductImages.Add(new ProductImage(id, productId, data, contentType, sortOrder, now));
        });
        return this;
    }

    /// <summary>
    /// Registers a cashier <see cref="User"/> (username <c>cashier1</c>, password
    /// <c>Test123!</c>), the identity used by the duplicated seeds.
    /// </summary>
    public TestDataBuilder WithCashier(Guid userId, Guid storeId, string username = "cashier1", string password = "Test123!", string fullName = "Cashier One")
        => WithUser(userId, username, password, fullName, UserRole.Cashier, storeId);

    // ── Catalog shapes ─────────────────────────────────────────────────────────

    /// <summary>
    /// Seeds the "storefront catalog" shape: 3 root categories (Dairy/Produce/Bakery),
    /// a store, 5 products (3 active/in-stock, 1 inactive, 1 out-of-stock), a cashier,
    /// and the store links / inventories / prices. Matches
    /// <c>StorefrontProductServiceTests</c>.
    /// </summary>
    public TestDataBuilder WithStorefrontCatalog(
        Guid? storeId = null,
        Guid? cashierUserId = null,
        string subdomain = StoreSubdomain)
    {
        var effectiveStoreId = storeId ?? StoreId;
        var effectiveCashierUserId = cashierUserId ?? CashierUserId;

        WithCategory(DairyCategoryId, "Dairy");
        WithCategory(ProduceCategoryId, "Produce");
        WithCategory(BakeryCategoryId, "Bakery");

        WithStore(effectiveStoreId, "Storefront Test Store", "789 Marketplace Blvd", subdomain);

        WithProduct(ProductMilkId, "7891234567890", "Whole Milk 1L", UnitType.Unit, 0.10m, DairyCategoryId, true);
        WithProduct(ProductBananasId, "2001234567890", "Bananas", UnitType.Weight, 0.10m, ProduceCategoryId, true);
        WithProduct(ProductBreadId, "3001234567890", "Sourdough Bread", UnitType.Unit, 0.05m, BakeryCategoryId, true);
        WithProduct(ProductInactiveId, "4001234567890", "Discontinued Cheese", UnitType.Unit, 0.10m, DairyCategoryId, false);
        WithProduct(ProductOutOfStockId, "5001234567890", "Organic Apples", UnitType.Weight, 0.05m, ProduceCategoryId, true);

        WithCashier(effectiveCashierUserId, effectiveStoreId);

        WithStoreProduct(effectiveStoreId, ProductMilkId);
        WithStoreProduct(effectiveStoreId, ProductBananasId);
        WithStoreProduct(effectiveStoreId, ProductBreadId);
        WithStoreProduct(effectiveStoreId, ProductOutOfStockId);

        WithInventory(effectiveStoreId, ProductMilkId, 150m, 0);
        WithInventory(effectiveStoreId, ProductBananasId, 100m, 0);
        WithInventory(effectiveStoreId, ProductBreadId, 30m, 0);
        WithInventory(effectiveStoreId, ProductOutOfStockId, 0m, 0);

        WithPrice(effectiveStoreId, ProductMilkId, 3.99m);
        WithPrice(effectiveStoreId, ProductBananasId, 1.29m);
        WithPrice(effectiveStoreId, ProductBreadId, 4.50m);

        return this;
    }

    /// <summary>
    /// Seeds the "cart catalog" shape: the same 3 categories and 5 products as
    /// <see cref="WithStorefrontCatalog"/>, but only milk/bread are linked to the store
    /// with their own inventories and prices, and no cashier is seeded. Matches
    /// <c>CartServiceTests</c>.
    /// </summary>
    public TestDataBuilder WithCartCatalog(
        Guid? storeId = null,
        string subdomain = StoreSubdomain)
    {
        var effectiveStoreId = storeId ?? StoreId;

        WithCategory(DairyCategoryId, "Dairy");
        WithCategory(ProduceCategoryId, "Produce");
        WithCategory(BakeryCategoryId, "Bakery");

        WithStore(effectiveStoreId, "New Store", "123 Storefront Ave", subdomain);

        WithProduct(ProductMilkId, "7891234567890", "Whole Milk 1L", UnitType.Unit, 0.10m, DairyCategoryId, true);
        WithProduct(ProductBananasId, "2001234567890", "Bananas", UnitType.Weight, 0.10m, ProduceCategoryId, true);
        WithProduct(ProductBreadId, "3001234567890", "Sourdough Bread", UnitType.Unit, 0.05m, BakeryCategoryId, true);
        WithProduct(ProductInactiveId, "4001234567890", "Discontinued Cheese", UnitType.Unit, 0.10m, DairyCategoryId, false);
        WithProduct(ProductOutOfStockId, "5001234567890", "Organic Apples", UnitType.Weight, 0.05m, ProduceCategoryId, true);

        WithStoreProduct(effectiveStoreId, ProductMilkId);
        WithStoreProduct(effectiveStoreId, ProductBreadId);

        WithInventory(effectiveStoreId, ProductMilkId, 5m, 10);
        WithInventory(effectiveStoreId, ProductBreadId, 100m, 10);

        WithPrice(effectiveStoreId, ProductMilkId, 3.99m);
        WithPrice(effectiveStoreId, ProductBreadId, 4.50m);

        return this;
    }

    /// <summary>
    /// Seeds the "milk/bananas catalog" shape: Dairy/Produce root categories with
    /// Milk/Fruit sub-categories, Whole Milk + Bananas products, store links,
    /// inventories and prices, plus a cashier. Matches <c>SalesControllerTests</c>.
    /// </summary>
    public TestDataBuilder WithMilkBananasCatalog(
        Guid storeId,
        Guid cashierUserId,
        string subdomain = "sales-test",
        Guid? unitProductId = null,
        Guid? weighableProductId = null)
    {
        var dairyId = Guid.NewGuid();
        var produceId = Guid.NewGuid();
        var milkId = Guid.NewGuid();
        var fruitId = Guid.NewGuid();

        var milkProductId = unitProductId ?? ProductMilkId;
        var bananasProductId = weighableProductId ?? ProductBananasId;

        WithStore(storeId, "Sales Test Store", "123 Sales St", subdomain);

        WithCategory(dairyId, "Dairy");
        WithCategory(produceId, "Produce");
        WithCategory(milkId, "Milk", dairyId);
        WithCategory(fruitId, "Fruit", produceId);

        WithProduct(milkProductId, "7891234567890", "Whole Milk 1L", UnitType.Unit, 0.10m, milkId, true);
        WithProduct(bananasProductId, "2001234567890", "Bananas", UnitType.Weight, 0.10m, milkId, true);

        WithCashier(cashierUserId, storeId);

        WithStoreProduct(storeId, milkProductId);
        WithStoreProduct(storeId, bananasProductId);

        WithInventory(storeId, milkProductId, 150m, 10);
        WithInventory(storeId, bananasProductId, 100m, 10);

        WithPrice(storeId, milkProductId, 3.99m);
        WithPrice(storeId, bananasProductId, 1.29m);

        return this;
    }

    // ── Save ───────────────────────────────────────────────────────────────────

    /// <summary>
    /// Runs every registered seed action against <paramref name="context"/> using a
    /// single <see cref="DateTime.UtcNow"/> timestamp, then saves. Idempotent: existing
    /// entities are skipped, so re-running is safe.
    /// </summary>
    public async Task SaveAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;
        foreach (var action in _seedActions)
        {
            await action(context, now);
        }

        await context.SaveChangesAsync();
    }

    /// <summary>
    /// Runs every registered seed action against a <see cref="PosDbContext"/> created
    /// from <paramref name="connectionString"/> (Npgsql), then saves.
    /// </summary>
    public async Task SaveAsync(string connectionString)
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        await using var context = new PosDbContext(options);
        await SaveAsync(context);
    }
}
