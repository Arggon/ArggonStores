using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Infrastructure.Data;

public static class DataSeeder
{
    public static async Task SeedAsync(PosDbContext context)
    {
        var defaultStore = await SeedDefaultStoreAsync(context);
        await SeedUsersAsync(context, defaultStore.Id);
        await SeedCategoriesAndProductsAsync(context, defaultStore.Id);
        await context.SaveChangesAsync();
    }

    // Overload that accepts IServiceProvider (used from Program.cs)
    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        var context = serviceProvider.GetRequiredService<PosDbContext>();
        await SeedAsync(context);
    }

    private static async Task<Store> SeedDefaultStoreAsync(PosDbContext context)
    {
        var store = await context.Stores.FirstOrDefaultAsync(s => s.Subdomain == "principal");
        if (store is not null) return store;

        store = new Store
        {
            Id = Guid.NewGuid(),
            Name = "Tienda Principal",
            Address = string.Empty,
            Subdomain = "principal",
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        await context.Stores.AddAsync(store);
        return store;
    }

    private static async Task SeedUsersAsync(PosDbContext context, Guid storeId)
    {
        if (await context.Users.AnyAsync()) return;

        var now = DateTime.UtcNow;

        var defaultUsername = Environment.GetEnvironmentVariable("SEED_DEFAULT_USERNAME");
        var defaultPassword = Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD");
        var defaultRole = Environment.GetEnvironmentVariable("SEED_DEFAULT_ROLE");

        if (string.IsNullOrWhiteSpace(defaultUsername) || string.IsNullOrWhiteSpace(defaultPassword))
        {
            return;
        }

        var role = defaultRole?.ToLowerInvariant() switch
        {
            "manager" => UserRole.Manager,
            _ => UserRole.Cashier
        };

        var users = new[]
        {
            new User
            {
                Id = Guid.NewGuid(),
                Username = defaultUsername,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(defaultPassword),
                FullName = "Default User",
                Role = role,
                StoreId = storeId,
                IsActive = true,
                CreatedAt = now
            }
        };

        await context.Users.AddRangeAsync(users);
    }

    private static async Task SeedCategoriesAndProductsAsync(PosDbContext context, Guid storeId)
    {
        if (await context.Categories.AnyAsync()) return;

        var now = DateTime.UtcNow;
        var stockByProductName = new Dictionary<string, decimal>
        {
            ["Whole Milk 1L"] = 150m,
            ["Skimmed Milk 1L"] = 120m,
            ["Semi-Skimmed Milk 2L"] = 90m,
            ["Lactose-Free Milk 1L"] = 60m,
            ["Oat Milk 1L"] = 80m,
            ["Cheddar Cheese 200g"] = 75m,
            ["Mozzarella 250g"] = 85m,
            ["Parmesan 150g"] = 50m,
            ["Cream Cheese 200g"] = 65m,
            ["Greek Yogurt 500g"] = 100m,
            ["Strawberry Yogurt 150g"] = 120m,
            ["Plain Yogurt 1kg"] = 70m,
            ["Bananas"] = 100m,
            ["Red Apples"] = 80m,
            ["Green Grapes"] = 50m,
            ["Oranges"] = 90m,
            ["Strawberries"] = 40m,
            ["Tomatoes"] = 80m,
            ["Carrots"] = 70m,
            ["Broccoli"] = 60m,
            ["Spinach"] = 45m,
            ["Iceberg Lettuce"] = 60m,
            ["Chicken Breast"] = 50m,
            ["Ground Beef"] = 40m,
            ["Salmon Fillet"] = 30m,
            ["Pork Chops"] = 35m,
            ["Orange Juice 1L"] = 90m,
            ["Apple Juice 1L"] = 85m,
            ["Grape Juice 1L"] = 70m,
            ["Tomato Juice 500ml"] = 60m,
            ["Still Water 1.5L"] = 200m,
            ["Sparkling Water 1L"] = 150m,
            ["Mineral Water 500ml"] = 300m,
            ["Cola 1.5L"] = 120m,
            ["Lemon Soda 1L"] = 100m,
            ["Orange Soda 330ml"] = 180m,
            ["White Bread 500g"] = 50m,
            ["Whole Wheat Bread 500g"] = 45m,
            ["Sourdough Loaf"] = 25m,
            ["Bagels 4-pack"] = 40m,
            ["Croissants 4-pack"] = 35m,
            ["Baguette"] = 30m,
            ["Potato Chips 200g"] = 80m,
            ["Tortilla Chips 250g"] = 75m,
            ["Pretzels 150g"] = 90m,
            ["Popcorn 100g"] = 100m,
            ["Peanuts 200g"] = 85m,
            ["Mixed Nuts 200g"] = 60m,
            ["Dark Chocolate 100g"] = 70m,
            ["Milk Chocolate 100g"] = 80m,
            ["Granola Bar 40g"] = 120m,
            ["Rice Cakes 130g"] = 65m
        };

        // ── Root categories ───────────────────────────────────────────────────
        var dairy = NewCat("Dairy");
        var produce = NewCat("Produce");
        var beverages = NewCat("Beverages");
        var bakery = NewCat("Bakery");
        var snacks = NewCat("Snacks");
        var meatSeafood = NewCat("Meat & Seafood");

        await context.Categories.AddRangeAsync(dairy, produce, beverages, bakery, snacks, meatSeafood);

        // ── Sub-categories ────────────────────────────────────────────────────
        // Dairy
        var milk = NewCat("Milk", dairy.Id);
        var cheese = NewCat("Cheese", dairy.Id);
        var yogurt = NewCat("Yogurt", dairy.Id);
        // Produce
        var fruits = NewCat("Fruits", produce.Id);
        var vegetables = NewCat("Vegetables", produce.Id);
        // Beverages
        var juices = NewCat("Juices", beverages.Id);
        var water = NewCat("Water", beverages.Id);
        var soda = NewCat("Soda", beverages.Id);

        await context.Categories.AddRangeAsync(milk, cheese, yogurt, fruits, vegetables, juices, water, soda);

        // ── Products ──────────────────────────────────────────────────────────
        var products = new List<Product>();

        // ── Dairy / Milk ──────────────────────────────────────────────────────
        products.Add(NewUnit("7891234567890", "Whole Milk 1L", milk.Id, 3.99m));
        products.Add(NewUnit("4001234567890", "Skimmed Milk 1L", milk.Id, 3.49m));
        products.Add(NewUnit("4001234567891", "Semi-Skimmed Milk 2L", milk.Id, 5.99m));
        products.Add(NewUnit("4001234567892", "Lactose-Free Milk 1L", milk.Id, 4.29m));
        products.Add(NewUnit("4001234567893", "Oat Milk 1L", milk.Id, 3.79m));

        // ── Dairy / Cheese ────────────────────────────────────────────────────
        products.Add(NewUnit("4002234567890", "Cheddar Cheese 200g", cheese.Id, 4.99m));
        products.Add(NewUnit("4002234567891", "Mozzarella 250g", cheese.Id, 3.79m));
        products.Add(NewUnit("4002234567892", "Parmesan 150g", cheese.Id, 5.49m));
        products.Add(NewUnit("4002234567893", "Cream Cheese 200g", cheese.Id, 3.29m));

        // ── Dairy / Yogurt ────────────────────────────────────────────────────
        products.Add(NewUnit("4003234567890", "Greek Yogurt 500g", yogurt.Id, 3.99m));
        products.Add(NewUnit("4003234567891", "Strawberry Yogurt 150g", yogurt.Id, 1.29m));
        products.Add(NewUnit("4003234567892", "Plain Yogurt 1kg", yogurt.Id, 4.49m));

        // ── Produce / Fruits (weighable) ──────────────────────────────────────
        products.Add(NewWeight("2001234567890", "Bananas", fruits.Id, 1.29m));
        products.Add(NewWeight("2001234567891", "Red Apples", fruits.Id, 2.49m));
        products.Add(NewWeight("2001234567892", "Green Grapes", fruits.Id, 3.99m));
        products.Add(NewWeight("2001234567893", "Oranges", fruits.Id, 1.89m));
        products.Add(NewWeight("2001234567894", "Strawberries", fruits.Id, 4.49m));

        // ── Produce / Vegetables (weighable) ─────────────────────────────────
        products.Add(NewWeight("2002234567890", "Tomatoes", vegetables.Id, 1.99m));
        products.Add(NewWeight("2002234567891", "Carrots", vegetables.Id, 1.49m));
        products.Add(NewWeight("2002234567892", "Broccoli", vegetables.Id, 2.29m));
        products.Add(NewWeight("2002234567893", "Spinach", vegetables.Id, 2.99m));
        products.Add(NewUnit("4004234567890", "Iceberg Lettuce", vegetables.Id, 1.99m));

        // ── Meat & Seafood (weighable) ────────────────────────────────────────
        products.Add(NewWeight("2003234567890", "Chicken Breast", meatSeafood.Id, 8.99m));
        products.Add(NewWeight("2003234567891", "Ground Beef", meatSeafood.Id, 7.99m));
        products.Add(NewWeight("2003234567892", "Salmon Fillet", meatSeafood.Id, 12.99m));
        products.Add(NewWeight("2003234567893", "Pork Chops", meatSeafood.Id, 6.99m));

        // ── Beverages / Juices ────────────────────────────────────────────────
        products.Add(NewUnit("5001234567890", "Orange Juice 1L", juices.Id, 3.49m));
        products.Add(NewUnit("5001234567891", "Apple Juice 1L", juices.Id, 3.29m));
        products.Add(NewUnit("5001234567892", "Grape Juice 1L", juices.Id, 3.79m));
        products.Add(NewUnit("5001234567893", "Tomato Juice 500ml", juices.Id, 2.49m));

        // ── Beverages / Water ─────────────────────────────────────────────────
        products.Add(NewUnit("5002234567890", "Still Water 1.5L", water.Id, 0.99m));
        products.Add(NewUnit("5002234567891", "Sparkling Water 1L", water.Id, 1.29m));
        products.Add(NewUnit("5002234567892", "Mineral Water 500ml", water.Id, 0.79m));

        // ── Beverages / Soda ──────────────────────────────────────────────────
        products.Add(NewUnit("5003234567890", "Cola 1.5L", soda.Id, 1.99m));
        products.Add(NewUnit("5003234567891", "Lemon Soda 1L", soda.Id, 1.69m));
        products.Add(NewUnit("5003234567892", "Orange Soda 330ml", soda.Id, 0.99m));

        // ── Bakery ────────────────────────────────────────────────────────────
        products.Add(NewUnit("6001234567890", "White Bread 500g", bakery.Id, 2.49m));
        products.Add(NewUnit("6001234567891", "Whole Wheat Bread 500g", bakery.Id, 2.99m));
        products.Add(NewUnit("6001234567892", "Sourdough Loaf", bakery.Id, 4.99m));
        products.Add(NewUnit("6001234567893", "Bagels 4-pack", bakery.Id, 3.49m));
        products.Add(NewUnit("6001234567894", "Croissants 4-pack", bakery.Id, 3.99m));
        products.Add(NewUnit("6001234567895", "Baguette", bakery.Id, 1.99m));

        // ── Snacks ────────────────────────────────────────────────────────────
        products.Add(NewUnit("7001234567890", "Potato Chips 200g", snacks.Id, 2.49m));
        products.Add(NewUnit("7001234567891", "Tortilla Chips 250g", snacks.Id, 2.99m));
        products.Add(NewUnit("7001234567892", "Pretzels 150g", snacks.Id, 1.99m));
        products.Add(NewUnit("7001234567893", "Popcorn 100g", snacks.Id, 1.49m));
        products.Add(NewUnit("7001234567894", "Peanuts 200g", snacks.Id, 2.29m));
        products.Add(NewUnit("7001234567895", "Mixed Nuts 200g", snacks.Id, 4.49m));
        products.Add(NewUnit("7001234567896", "Dark Chocolate 100g", snacks.Id, 2.99m));
        products.Add(NewUnit("7001234567897", "Milk Chocolate 100g", snacks.Id, 2.49m));
        products.Add(NewUnit("7001234567898", "Granola Bar 40g", snacks.Id, 1.29m));
        products.Add(NewUnit("7001234567899", "Rice Cakes 130g", snacks.Id, 2.19m));

        await context.Products.AddRangeAsync(products);

        foreach (var product in products)
        {
            context.StoreProducts.Add(new StoreProduct
            {
                Id = Guid.NewGuid(),
                StoreId = storeId,
                ProductId = product.Id,
                AddedAt = now,
                IsActive = true
            });

            context.StoreInventories.Add(new StoreInventory
            {
                Id = Guid.NewGuid(),
                StoreId = storeId,
                ProductId = product.Id,
                Stock = stockByProductName[product.Name],
                MinStock = 10,
                UpdatedAt = now
            });

            context.StoreProductPrices.Add(new StoreProductPrice
            {
                Id = Guid.NewGuid(),
                StoreId = storeId,
                ProductId = product.Id,
                Price = product.Price,
                UpdatedAt = now
            });
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static Category NewCat(string name, Guid? parentId = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            ParentCategoryId = parentId
        };

    private static Product NewUnit(string barcode, string name, Guid categoryId,
        decimal price, decimal taxRate = 0.08m) =>
        new()
        {
            Id = Guid.NewGuid(),
            Barcode = barcode,
            Name = name,
            CategoryId = categoryId,
            Price = price,
            UnitType = UnitType.Unit,
            TaxRate = taxRate,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

    private static Product NewWeight(string barcode, string name, Guid categoryId,
        decimal pricePerKg, decimal taxRate = 0.08m) =>
        new()
        {
            Id = Guid.NewGuid(),
            Barcode = barcode,
            Name = name,
            CategoryId = categoryId,
            Price = pricePerKg,
            UnitType = UnitType.Weight,
            TaxRate = taxRate,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
}
