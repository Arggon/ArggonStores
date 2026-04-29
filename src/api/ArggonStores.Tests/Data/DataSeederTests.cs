using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Data;

public class DataSeederTests : IAsyncLifetime
{
    private PosDbContext _context = null!;

    public async Task InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseInMemoryDatabase(databaseName: $"TestDb_{Guid.NewGuid()}")
            .Options;

        _context = new PosDbContext(options);
        await _context.Database.EnsureCreatedAsync();
        await DataSeeder.SeedAsync(_context);
    }

    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
    }

    [Fact]
    public async Task SeedAsync_Creates_AtLeast_50_Products()
    {
        var count = await _context.Products.CountAsync();
        Assert.True(count >= 50, $"Expected at least 50 products, but got {count}");
    }

    [Fact]
    public async Task SeedAsync_Creates_AtLeast_6_Root_Categories()
    {
        var count = await _context.Categories
            .Where(c => c.ParentCategoryId == null)
            .CountAsync();
        Assert.True(count >= 6, $"Expected at least 6 root categories, but got {count}");
    }

    [Fact]
    public async Task SeedAsync_Creates_Exactly_2_Users()
    {
        var count = await _context.Users.CountAsync();
        Assert.Equal(2, count);
    }

    [Fact]
    public async Task SeedAsync_Creates_Manager_User()
    {
        var manager = await _context.Users
            .FirstOrDefaultAsync(u => u.Username == "manager1");
        Assert.NotNull(manager);
        Assert.Equal(UserRole.Manager, manager.Role);
        Assert.True(manager.IsActive);
        Assert.NotEmpty(manager.PasswordHash);
    }

    [Fact]
    public async Task SeedAsync_Creates_Cashier_User()
    {
        var cashier = await _context.Users
            .FirstOrDefaultAsync(u => u.Username == "cashier1");
        Assert.NotNull(cashier);
        Assert.Equal(UserRole.Cashier, cashier.Role);
        Assert.True(cashier.IsActive);
        Assert.NotEmpty(cashier.PasswordHash);
    }

    [Fact]
    public async Task SeedAsync_Creates_AtLeast_5_Weighable_Products()
    {
        var count = await _context.Products
            .Where(p => p.UnitType == UnitType.Weight)
            .CountAsync();
        Assert.True(count >= 5, $"Expected at least 5 weighable products, but got {count}");
    }

    [Fact]
    public async Task SeedAsync_Creates_WholeMilk_With_Correct_Barcode()
    {
        var product = await _context.Products
            .FirstOrDefaultAsync(p => p.Barcode == "7891234567890");
        Assert.NotNull(product);
        Assert.Equal("Whole Milk 1L", product.Name);
        Assert.Equal(3.99m, product.Price);
        Assert.Equal(UnitType.Unit, product.UnitType);

        // Verify stock is in StoreInventory, not Product
        var store = await _context.Stores.FirstOrDefaultAsync(s => s.Subdomain == "principal");
        Assert.NotNull(store);
        var inventory = await _context.StoreInventories
            .FirstOrDefaultAsync(si => si.StoreId == store!.Id && si.ProductId == product!.Id);
        Assert.NotNull(inventory);
        Assert.Equal(150m, inventory.Stock);
    }

    [Fact]
    public async Task SeedAsync_Creates_Default_Store_And_Linked_Inventory()
    {
        var store = await _context.Stores.FirstOrDefaultAsync(s => s.Subdomain == "principal");
        Assert.NotNull(store);

        var manager = await _context.Users.FirstOrDefaultAsync(u => u.Username == "manager1");
        var cashier = await _context.Users.FirstOrDefaultAsync(u => u.Username == "cashier1");
        Assert.Equal(store!.Id, manager!.StoreId);
        Assert.Equal(store.Id, cashier!.StoreId);

        var storeProductCount = await _context.StoreProducts.CountAsync(sp => sp.StoreId == store.Id && sp.IsActive);
        var inventoryCount = await _context.StoreInventories.CountAsync(si => si.StoreId == store.Id);
        Assert.Equal(await _context.Products.CountAsync(), storeProductCount);
        Assert.Equal(await _context.Products.CountAsync(), inventoryCount);
    }

    [Fact]
    public async Task SeedAsync_WholeMilk_Is_In_Milk_Category()
    {
        var product = await _context.Products
            .Include(p => p.Category)
            .FirstOrDefaultAsync(p => p.Barcode == "7891234567890");
        Assert.NotNull(product);
        Assert.NotNull(product.Category);
        Assert.Equal("Milk", product.Category.Name);
    }

    [Fact]
    public async Task SeedAsync_Creates_Root_Categories_With_Expected_Names()
    {
        var rootCategories = await _context.Categories
            .Where(c => c.ParentCategoryId == null)
            .Select(c => c.Name)
            .ToListAsync();

        Assert.Contains("Dairy", rootCategories);
        Assert.Contains("Produce", rootCategories);
        Assert.Contains("Beverages", rootCategories);
        Assert.Contains("Bakery", rootCategories);
        Assert.Contains("Snacks", rootCategories);
        Assert.Contains("Meat & Seafood", rootCategories);
    }

    [Fact]
    public async Task SeedAsync_Creates_SubCategories_Under_Dairy()
    {
        var dairy = await _context.Categories
            .FirstOrDefaultAsync(c => c.Name == "Dairy" && c.ParentCategoryId == null);
        Assert.NotNull(dairy);

        var dairySubCategories = await _context.Categories
            .Where(c => c.ParentCategoryId == dairy.Id)
            .Select(c => c.Name)
            .ToListAsync();

        Assert.Contains("Milk", dairySubCategories);
        Assert.Contains("Cheese", dairySubCategories);
        Assert.Contains("Yogurt", dairySubCategories);
    }

    [Fact]
    public async Task SeedAsync_Creates_SubCategories_Under_Produce()
    {
        var produce = await _context.Categories
            .FirstOrDefaultAsync(c => c.Name == "Produce" && c.ParentCategoryId == null);
        Assert.NotNull(produce);

        var subCategories = await _context.Categories
            .Where(c => c.ParentCategoryId == produce.Id)
            .Select(c => c.Name)
            .ToListAsync();

        Assert.Contains("Fruits", subCategories);
        Assert.Contains("Vegetables", subCategories);
    }

    [Fact]
    public async Task SeedAsync_Creates_SubCategories_Under_Beverages()
    {
        var beverages = await _context.Categories
            .FirstOrDefaultAsync(c => c.Name == "Beverages" && c.ParentCategoryId == null);
        Assert.NotNull(beverages);

        var subCategories = await _context.Categories
            .Where(c => c.ParentCategoryId == beverages.Id)
            .Select(c => c.Name)
            .ToListAsync();

        Assert.Contains("Juices", subCategories);
        Assert.Contains("Water", subCategories);
        Assert.Contains("Soda", subCategories);
    }

    [Fact]
    public async Task SeedAsync_Is_Idempotent_WhenCalledTwice()
    {
        // Call seeder a second time — should not throw and should not duplicate data
        await DataSeeder.SeedAsync(_context);

        var userCount = await _context.Users.CountAsync();
        Assert.Equal(2, userCount);

        var productCount = await _context.Products.CountAsync();
        Assert.True(productCount >= 50);
    }

    [Fact]
    public async Task SeedAsync_Weighable_Products_Include_Expected_Items()
    {
        var weighableNames = await _context.Products
            .Where(p => p.UnitType == UnitType.Weight)
            .Select(p => p.Name)
            .ToListAsync();

        Assert.Contains("Bananas", weighableNames);
        Assert.Contains("Red Apples", weighableNames);
        Assert.Contains("Tomatoes", weighableNames);
        Assert.Contains("Chicken Breast", weighableNames);
        Assert.Contains("Ground Beef", weighableNames);
    }

    [Fact]
    public async Task SeedAsync_All_Products_Have_CategoryId()
    {
        var productsWithoutCategory = await _context.Products
            .Where(p => p.CategoryId == Guid.Empty)
            .CountAsync();
        Assert.Equal(0, productsWithoutCategory);
    }

    [Fact]
    public async Task SeedAsync_All_Products_Are_Active()
    {
        var inactiveCount = await _context.Products
            .Where(p => !p.IsActive)
            .CountAsync();
        Assert.Equal(0, inactiveCount);
    }
}
