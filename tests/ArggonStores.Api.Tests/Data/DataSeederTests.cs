using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Auth;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Data;

/// <summary>
/// PostgreSQL-backed tests for the production <see cref="DataSeeder"/>: the seed
/// is run against a real <see cref="PosDbContext"/> on the shared per-class
/// fixture, and every test asserts on the committed seed output.
/// </summary>
public class DataSeederTests : IClassFixture<PostgreSqlDatabaseFixture<DataSeederTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<DataSeederTests> _fixture;
    private PosDbContext _context = null!;

    public DataSeederTests(PostgreSqlDatabaseFixture<DataSeederTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        _context = _fixture.CreateContext();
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
    public async Task SeedAsync_Creates_Zero_Users_By_Default()
    {
        var count = await _context.Users.CountAsync();
        Assert.Equal(0, count);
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
        Assert.Equal("Leche Entera 1L", product.Name);
        Assert.Equal(UnitType.Unit, product.UnitType);

        var store = await _context.Stores.FirstOrDefaultAsync(s => s.Subdomain == "principal");
        Assert.NotNull(store);
        var inventory = await _context.StoreInventories
            .FirstOrDefaultAsync(si => si.StoreId == store!.Id && si.ProductId == product!.Id);
        Assert.NotNull(inventory);
        Assert.Equal(150m, inventory.Stock);
        var storePrice = await _context.StoreProductPrices
            .FirstOrDefaultAsync(sp => sp.StoreId == store!.Id && sp.ProductId == product!.Id);
        Assert.NotNull(storePrice);
        Assert.Equal(1290m, storePrice!.Price);
    }

    [Fact]
    public async Task SeedAsync_Creates_Default_Store_And_Linked_Inventory()
    {
        var store = await _context.Stores.FirstOrDefaultAsync(s => s.Subdomain == "principal");
        Assert.NotNull(store);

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
        Assert.Equal("Leches", product.Category.Name);
    }

    [Fact]
    public async Task SeedAsync_Creates_Root_Categories_With_Expected_Names()
    {
        var rootCategories = await _context.Categories
            .Where(c => c.ParentCategoryId == null)
            .Select(c => c.Name)
            .ToListAsync();

        Assert.Contains("Lácteos", rootCategories);
        Assert.Contains("Frutas y Verduras", rootCategories);
        Assert.Contains("Bebidas", rootCategories);
        Assert.Contains("Panadería", rootCategories);
        Assert.Contains("Snacks", rootCategories);
        Assert.Contains("Carnes y Pescados", rootCategories);
    }

    [Fact]
    public async Task SeedAsync_Creates_SubCategories_Under_Dairy()
    {
        var dairy = await _context.Categories
            .FirstOrDefaultAsync(c => c.Name == "Lácteos" && c.ParentCategoryId == null);
        Assert.NotNull(dairy);

        var dairySubCategories = await _context.Categories
            .Where(c => c.ParentCategoryId == dairy.Id)
            .Select(c => c.Name)
            .ToListAsync();

        Assert.Contains("Leches", dairySubCategories);
        Assert.Contains("Quesos", dairySubCategories);
        Assert.Contains("Yogures", dairySubCategories);
    }

    [Fact]
    public async Task SeedAsync_Creates_SubCategories_Under_Produce()
    {
        var produce = await _context.Categories
            .FirstOrDefaultAsync(c => c.Name == "Frutas y Verduras" && c.ParentCategoryId == null);
        Assert.NotNull(produce);

        var subCategories = await _context.Categories
            .Where(c => c.ParentCategoryId == produce.Id)
            .Select(c => c.Name)
            .ToListAsync();

        Assert.Contains("Frutas", subCategories);
        Assert.Contains("Verduras", subCategories);
    }

    [Fact]
    public async Task SeedAsync_Creates_SubCategories_Under_Beverages()
    {
        var beverages = await _context.Categories
            .FirstOrDefaultAsync(c => c.Name == "Bebidas" && c.ParentCategoryId == null);
        Assert.NotNull(beverages);

        var subCategories = await _context.Categories
            .Where(c => c.ParentCategoryId == beverages.Id)
            .Select(c => c.Name)
            .ToListAsync();

        Assert.Contains("Jugos", subCategories);
        Assert.Contains("Aguas", subCategories);
        Assert.Contains("Gaseosas", subCategories);
    }

    [Fact]
    public async Task SeedAsync_Is_Idempotent_WhenCalledTwice()
    {
        await DataSeeder.SeedAsync(_context);

        var userCount = await _context.Users.CountAsync();
        Assert.Equal(0, userCount);

        var productCount = await _context.Products.CountAsync();
        Assert.True(productCount >= 50);
    }

    [Fact]
    public async Task SeedAsync_Creates_Default_StoreSettings_For_Default_Store()
    {
        var store = await _context.Stores.FirstOrDefaultAsync(s => s.Subdomain == "principal");
        Assert.NotNull(store);

        var settingsCount = await _context.StoreSettings.CountAsync(ss => ss.StoreId == store!.Id);
        Assert.Equal(1, settingsCount);

        var settings = await _context.StoreSettings.SingleAsync(ss => ss.StoreId == store!.Id);
        Assert.True(settings.RequireIndependentApprover);
    }

    [Fact]
    public async Task SeedAsync_StoreSettings_Not_Duplicated_When_CalledTwice()
    {
        await DataSeeder.SeedAsync(_context);

        var store = await _context.Stores.FirstOrDefaultAsync(s => s.Subdomain == "principal");
        Assert.NotNull(store);

        var settingsCount = await _context.StoreSettings.CountAsync(ss => ss.StoreId == store!.Id);
        Assert.Equal(1, settingsCount);
    }

    [Fact]
    public async Task SeedAsync_Weighable_Products_Include_Expected_Items()
    {
        var weighableNames = await _context.Products
            .Where(p => p.UnitType == UnitType.Weight)
            .Select(p => p.Name)
            .ToListAsync();

        Assert.Contains("Bananas", weighableNames);
        Assert.Contains("Manzanas Rojas", weighableNames);
        Assert.Contains("Tomates", weighableNames);
        Assert.Contains("Pechuga de Pollo", weighableNames);
        Assert.Contains("Carne Picada Común", weighableNames);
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

    [Fact]
    public async Task SeedAsync_Creates_Demo_Customer_With_Expected_Email_And_Name()
    {
        var customer = await _context.Customers
            .SingleOrDefaultAsync(c => c.Email == DataSeeder.DemoCustomerEmail);
        Assert.NotNull(customer);
        Assert.Equal(DataSeeder.DemoCustomerFullName, customer.FullName);
        Assert.True(customer.IsActive);
    }

    [Fact]
    public async Task SeedAsync_Demo_Customer_Password_Verifies_With_BcryptPasswordHasher()
    {
        var customer = await _context.Customers
            .SingleAsync(c => c.Email == DataSeeder.DemoCustomerEmail);
        var hasher = new BcryptPasswordHasher();
        Assert.True(hasher.Verify(DataSeeder.DemoCustomerPassword, customer.PasswordHash));
    }

    [Fact]
    public async Task SeedAsync_Demo_Customer_Is_Idempotent()
    {
        var customersBefore = await _context.Customers.CountAsync();
        var demoBefore = await _context.Customers
            .CountAsync(c => c.Email == DataSeeder.DemoCustomerEmail);
        Assert.Equal(1, demoBefore);

        await DataSeeder.SeedAsync(_context);

        var demoAfter = await _context.Customers
            .CountAsync(c => c.Email == DataSeeder.DemoCustomerEmail);
        Assert.Equal(1, demoAfter);

        var customersAfter = await _context.Customers.CountAsync();
        Assert.Equal(customersBefore, customersAfter);
    }
}
