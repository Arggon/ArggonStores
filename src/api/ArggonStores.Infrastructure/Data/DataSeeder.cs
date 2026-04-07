using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Infrastructure.Data;

public static class DataSeeder
{
    public static async Task SeedAsync(PosDbContext context)
    {
        await SeedUsersAsync(context);
        await SeedCategoriesAndProductsAsync(context);
        await context.SaveChangesAsync();
    }

    // Overload that accepts IServiceProvider (used from Program.cs)
    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        var context = serviceProvider.GetRequiredService<PosDbContext>();
        await SeedAsync(context);
    }

    private static async Task SeedUsersAsync(PosDbContext context)
    {
        if (await context.Users.AnyAsync()) return;

        var now = DateTime.UtcNow;

        var users = new[]
        {
            new User
            {
                Id = Guid.NewGuid(),
                Username = "manager1",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
                FullName = "Store Manager",
                Role = UserRole.Manager,
                IsActive = true,
                CreatedAt = now
            },
            new User
            {
                Id = Guid.NewGuid(),
                Username = "cashier1",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
                FullName = "Store Cashier",
                Role = UserRole.Cashier,
                IsActive = true,
                CreatedAt = now
            }
        };

        await context.Users.AddRangeAsync(users);
    }

    private static async Task SeedCategoriesAndProductsAsync(PosDbContext context)
    {
        if (await context.Categories.AnyAsync()) return;

        var now = DateTime.UtcNow;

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
        products.Add(NewUnit("7891234567890", "Whole Milk 1L", milk.Id, 3.99m, 150m));
        products.Add(NewUnit("4001234567890", "Skimmed Milk 1L", milk.Id, 3.49m, 120m));
        products.Add(NewUnit("4001234567891", "Semi-Skimmed Milk 2L", milk.Id, 5.99m, 90m));
        products.Add(NewUnit("4001234567892", "Lactose-Free Milk 1L", milk.Id, 4.29m, 60m));
        products.Add(NewUnit("4001234567893", "Oat Milk 1L", milk.Id, 3.79m, 80m));

        // ── Dairy / Cheese ────────────────────────────────────────────────────
        products.Add(NewUnit("4002234567890", "Cheddar Cheese 200g", cheese.Id, 4.99m, 75m));
        products.Add(NewUnit("4002234567891", "Mozzarella 250g", cheese.Id, 3.79m, 85m));
        products.Add(NewUnit("4002234567892", "Parmesan 150g", cheese.Id, 5.49m, 50m));
        products.Add(NewUnit("4002234567893", "Cream Cheese 200g", cheese.Id, 3.29m, 65m));

        // ── Dairy / Yogurt ────────────────────────────────────────────────────
        products.Add(NewUnit("4003234567890", "Greek Yogurt 500g", yogurt.Id, 3.99m, 100m));
        products.Add(NewUnit("4003234567891", "Strawberry Yogurt 150g", yogurt.Id, 1.29m, 120m));
        products.Add(NewUnit("4003234567892", "Plain Yogurt 1kg", yogurt.Id, 4.49m, 70m));

        // ── Produce / Fruits (weighable) ──────────────────────────────────────
        products.Add(NewWeight("2001234567890", "Bananas", fruits.Id, 1.29m, 100.0m));
        products.Add(NewWeight("2001234567891", "Red Apples", fruits.Id, 2.49m, 80.0m));
        products.Add(NewWeight("2001234567892", "Green Grapes", fruits.Id, 3.99m, 50.0m));
        products.Add(NewWeight("2001234567893", "Oranges", fruits.Id, 1.89m, 90.0m));
        products.Add(NewWeight("2001234567894", "Strawberries", fruits.Id, 4.49m, 40.0m));

        // ── Produce / Vegetables (weighable) ─────────────────────────────────
        products.Add(NewWeight("2002234567890", "Tomatoes", vegetables.Id, 1.99m, 80.0m));
        products.Add(NewWeight("2002234567891", "Carrots", vegetables.Id, 1.49m, 70.0m));
        products.Add(NewWeight("2002234567892", "Broccoli", vegetables.Id, 2.29m, 60.0m));
        products.Add(NewWeight("2002234567893", "Spinach", vegetables.Id, 2.99m, 45.0m));
        products.Add(NewUnit("4004234567890", "Iceberg Lettuce", vegetables.Id, 1.99m, 60m));

        // ── Meat & Seafood (weighable) ────────────────────────────────────────
        products.Add(NewWeight("2003234567890", "Chicken Breast", meatSeafood.Id, 8.99m, 50.0m));
        products.Add(NewWeight("2003234567891", "Ground Beef", meatSeafood.Id, 7.99m, 40.0m));
        products.Add(NewWeight("2003234567892", "Salmon Fillet", meatSeafood.Id, 12.99m, 30.0m));
        products.Add(NewWeight("2003234567893", "Pork Chops", meatSeafood.Id, 6.99m, 35.0m));

        // ── Beverages / Juices ────────────────────────────────────────────────
        products.Add(NewUnit("5001234567890", "Orange Juice 1L", juices.Id, 3.49m, 90m));
        products.Add(NewUnit("5001234567891", "Apple Juice 1L", juices.Id, 3.29m, 85m));
        products.Add(NewUnit("5001234567892", "Grape Juice 1L", juices.Id, 3.79m, 70m));
        products.Add(NewUnit("5001234567893", "Tomato Juice 500ml", juices.Id, 2.49m, 60m));

        // ── Beverages / Water ─────────────────────────────────────────────────
        products.Add(NewUnit("5002234567890", "Still Water 1.5L", water.Id, 0.99m, 200m));
        products.Add(NewUnit("5002234567891", "Sparkling Water 1L", water.Id, 1.29m, 150m));
        products.Add(NewUnit("5002234567892", "Mineral Water 500ml", water.Id, 0.79m, 300m));

        // ── Beverages / Soda ──────────────────────────────────────────────────
        products.Add(NewUnit("5003234567890", "Cola 1.5L", soda.Id, 1.99m, 120m));
        products.Add(NewUnit("5003234567891", "Lemon Soda 1L", soda.Id, 1.69m, 100m));
        products.Add(NewUnit("5003234567892", "Orange Soda 330ml", soda.Id, 0.99m, 180m));

        // ── Bakery ────────────────────────────────────────────────────────────
        products.Add(NewUnit("6001234567890", "White Bread 500g", bakery.Id, 2.49m, 50m));
        products.Add(NewUnit("6001234567891", "Whole Wheat Bread 500g", bakery.Id, 2.99m, 45m));
        products.Add(NewUnit("6001234567892", "Sourdough Loaf", bakery.Id, 4.99m, 25m));
        products.Add(NewUnit("6001234567893", "Bagels 4-pack", bakery.Id, 3.49m, 40m));
        products.Add(NewUnit("6001234567894", "Croissants 4-pack", bakery.Id, 3.99m, 35m));
        products.Add(NewUnit("6001234567895", "Baguette", bakery.Id, 1.99m, 30m));

        // ── Snacks ────────────────────────────────────────────────────────────
        products.Add(NewUnit("7001234567890", "Potato Chips 200g", snacks.Id, 2.49m, 80m));
        products.Add(NewUnit("7001234567891", "Tortilla Chips 250g", snacks.Id, 2.99m, 75m));
        products.Add(NewUnit("7001234567892", "Pretzels 150g", snacks.Id, 1.99m, 90m));
        products.Add(NewUnit("7001234567893", "Popcorn 100g", snacks.Id, 1.49m, 100m));
        products.Add(NewUnit("7001234567894", "Peanuts 200g", snacks.Id, 2.29m, 85m));
        products.Add(NewUnit("7001234567895", "Mixed Nuts 200g", snacks.Id, 4.49m, 60m));
        products.Add(NewUnit("7001234567896", "Dark Chocolate 100g", snacks.Id, 2.99m, 70m));
        products.Add(NewUnit("7001234567897", "Milk Chocolate 100g", snacks.Id, 2.49m, 80m));
        products.Add(NewUnit("7001234567898", "Granola Bar 40g", snacks.Id, 1.29m, 120m));
        products.Add(NewUnit("7001234567899", "Rice Cakes 130g", snacks.Id, 2.19m, 65m));

        await context.Products.AddRangeAsync(products);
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
        decimal price, decimal stock, decimal taxRate = 0.10m) =>
        new()
        {
            Id = Guid.NewGuid(),
            Barcode = barcode,
            Name = name,
            CategoryId = categoryId,
            Price = price,
            Stock = stock,
            UnitType = UnitType.Unit,
            TaxRate = taxRate,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

    private static Product NewWeight(string barcode, string name, Guid categoryId,
        decimal pricePerKg, decimal stockKg, decimal taxRate = 0.10m) =>
        new()
        {
            Id = Guid.NewGuid(),
            Barcode = barcode,
            Name = name,
            CategoryId = categoryId,
            Price = pricePerKg,
            Stock = stockKg,
            UnitType = UnitType.Weight,
            TaxRate = taxRate,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
}
