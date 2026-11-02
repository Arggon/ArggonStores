using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Infrastructure.Data;

public static class DataSeeder
{
    // Fixed demo storefront customer: gives every seeded environment a known
    // storefront login alongside the staff seed login (see root AGENTS.md).
    public const string DemoCustomerEmail = "cliente@test.com";
    public const string DemoCustomerPassword = "Cliente123";
    public const string DemoCustomerFullName = "Cliente Demo";

    public static async Task SeedAsync(PosDbContext context)
    {
        var defaultStore = await SeedDefaultStoreAsync(context);
        await SeedUsersAsync(context, defaultStore.Id);
        await SeedCategoriesAndProductsAsync(context, defaultStore.Id);
        await SeedDemoCustomerAsync(context);
        await context.SaveChangesAsync();
    }

    // Overload that accepts IServiceProvider (used from Program.cs).
    // ADR-0008 / #1006 S2: startup has no middleware tenant. This seeder only
    // queries non-tenant sets (Stores, Users, Categories, Products, Customers)
    // and Adds ITenantScoped rows (StoreSettings / StoreProduct / inventory /
    // prices). Adds do not evaluate HasQueryFilter; do not introduce a
    // RunAsPlatform here without Security allowlist review (#1019).
    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        var context = serviceProvider.GetRequiredService<PosDbContext>();
        await SeedAsync(context);
    }

    private static async Task<Store> SeedDefaultStoreAsync(PosDbContext context)
    {
        var store = await context.Stores.FirstOrDefaultAsync(s => s.Subdomain == "principal");
        if (store is not null) return store;

        store = new Store(
            Guid.NewGuid(),
            "Tienda Principal",
            string.Empty,
            null,
            null,
            null,
            null,
            null,
            null,
            "principal",
            DateTime.UtcNow);

        await context.Stores.AddAsync(store);
        context.StoreSettings.Add(new StoreSettings(Guid.NewGuid(), store.Id));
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
                // Was hard-coded "Default User", so the header (FullName) and sidebar
                // (Username) named the same account differently.
                FullName = string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SEED_DEFAULT_FULLNAME"))
                    ? defaultUsername
                    : Environment.GetEnvironmentVariable("SEED_DEFAULT_FULLNAME")!,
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
            ["Leche Entera 1L"] = 150m,
            ["Leche Descremada 1L"] = 120m,
            ["Leche Parcialmente Descremada 2L"] = 90m,
            ["Leche Deslactosada 1L"] = 60m,
            ["Bebida de Avena 1L"] = 80m,
            ["Queso en Fetas 200g"] = 75m,
            ["Muzzarella 250g"] = 85m,
            ["Queso Rallado 150g"] = 50m,
            ["Queso Crema 200g"] = 65m,
            ["Yogur Griego 500g"] = 100m,
            ["Yogur de Frutilla 150g"] = 120m,
            ["Yogur Natural 1kg"] = 70m,
            ["Bananas"] = 100m,
            ["Manzanas Rojas"] = 80m,
            ["Uvas Blancas"] = 50m,
            ["Naranjas"] = 90m,
            ["Frutillas"] = 40m,
            ["Tomates"] = 80m,
            ["Zanahorias"] = 70m,
            ["Brócoli"] = 60m,
            ["Espinaca"] = 45m,
            ["Lechuga Capuchina"] = 60m,
            ["Pechuga de Pollo"] = 50m,
            ["Carne Picada Común"] = 40m,
            ["Filet de Merluza"] = 30m,
            ["Bondiola de Cerdo"] = 35m,
            ["Jugo de Naranja 1L"] = 90m,
            ["Jugo de Manzana 1L"] = 85m,
            ["Jugo de Uva 1L"] = 70m,
            ["Puré de Tomate 520g"] = 60m,
            ["Agua sin Gas 1,5L"] = 200m,
            ["Agua con Gas 1L"] = 150m,
            ["Agua Mineral 500ml"] = 300m,
            ["Gaseosa Cola 1,5L"] = 120m,
            ["Gaseosa Lima-Limón 1L"] = 100m,
            ["Gaseosa Naranja Lata 354ml"] = 180m,
            ["Pan Lactal Blanco 500g"] = 50m,
            ["Pan Lactal Integral 500g"] = 45m,
            ["Pan de Campo"] = 25m,
            ["Facturas x 6"] = 40m,
            ["Medialunas x 6"] = 35m,
            ["Flauta"] = 30m,
            ["Papas Fritas 200g"] = 80m,
            ["Palitos Salados 250g"] = 75m,
            ["Chizitos 150g"] = 90m,
            ["Pochoclo 100g"] = 100m,
            ["Maní Salado 200g"] = 85m,
            ["Mix de Frutos Secos 200g"] = 60m,
            ["Chocolate Amargo 100g"] = 70m,
            ["Chocolate con Leche 100g"] = 80m,
            ["Barra de Cereal 25g"] = 120m,
            ["Galletas de Arroz 130g"] = 65m
        };

        // ── Root categories ───────────────────────────────────────────────────
        var dairy = NewCat("Lácteos");
        var produce = NewCat("Frutas y Verduras");
        var beverages = NewCat("Bebidas");
        var bakery = NewCat("Panadería");
        var snacks = NewCat("Snacks");
        var meatSeafood = NewCat("Carnes y Pescados");

        await context.Categories.AddRangeAsync(dairy, produce, beverages, bakery, snacks, meatSeafood);

        // ── Sub-categories ────────────────────────────────────────────────────
        // Dairy
        var milk = NewCat("Leches", dairy.Id);
        var cheese = NewCat("Quesos", dairy.Id);
        var yogurt = NewCat("Yogures", dairy.Id);
        // Produce
        var fruits = NewCat("Frutas", produce.Id);
        var vegetables = NewCat("Verduras", produce.Id);
        // Beverages
        var juices = NewCat("Jugos", beverages.Id);
        var water = NewCat("Aguas", beverages.Id);
        var soda = NewCat("Gaseosas", beverages.Id);

        await context.Categories.AddRangeAsync(milk, cheese, yogurt, fruits, vegetables, juices, water, soda);

        // ── Products ──────────────────────────────────────────────────────────
        var priceByProductName = new Dictionary<string, decimal>();

        Product NewUnit(string barcode, string name, Guid categoryId, decimal price, decimal taxRate = 0.21m)
        {
            priceByProductName[name] = price;
            return new Product(
                Guid.NewGuid(),
                barcode,
                name,
                null,
                UnitType.Unit,
                taxRate,
                categoryId,
                DateTime.UtcNow);
        }

        Product NewWeight(string barcode, string name, Guid categoryId, decimal pricePerKg, decimal taxRate = 0.21m)
        {
            priceByProductName[name] = pricePerKg;
            return new Product(
                Guid.NewGuid(),
                barcode,
                name,
                null,
                UnitType.Weight,
                taxRate,
                categoryId,
                DateTime.UtcNow);
        }

        var products = new List<Product>();

        // ── Dairy / Milk ──────────────────────────────────────────────────────
        products.Add(NewUnit("7891234567890", "Leche Entera 1L", milk.Id, 1290m));
        products.Add(NewUnit("4001234567890", "Leche Descremada 1L", milk.Id, 1250m));
        products.Add(NewUnit("4001234567891", "Leche Parcialmente Descremada 2L", milk.Id, 2390m));
        products.Add(NewUnit("4001234567892", "Leche Deslactosada 1L", milk.Id, 1690m));
        products.Add(NewUnit("4001234567893", "Bebida de Avena 1L", milk.Id, 2890m));

        // ── Dairy / Cheese ────────────────────────────────────────────────────
        products.Add(NewUnit("4002234567890", "Queso en Fetas 200g", cheese.Id, 3490m));
        products.Add(NewUnit("4002234567891", "Muzzarella 250g", cheese.Id, 2990m));
        products.Add(NewUnit("4002234567892", "Queso Rallado 150g", cheese.Id, 3190m));
        products.Add(NewUnit("4002234567893", "Queso Crema 200g", cheese.Id, 2190m));

        // ── Dairy / Yogurt ────────────────────────────────────────────────────
        products.Add(NewUnit("4003234567890", "Yogur Griego 500g", yogurt.Id, 3290m));
        products.Add(NewUnit("4003234567891", "Yogur de Frutilla 150g", yogurt.Id, 890m));
        products.Add(NewUnit("4003234567892", "Yogur Natural 1kg", yogurt.Id, 2790m));

        // ── Produce / Fruits (weighable) ──────────────────────────────────────
        products.Add(NewWeight("2001234567890", "Bananas", fruits.Id, 1690m));
        products.Add(NewWeight("2001234567891", "Manzanas Rojas", fruits.Id, 1990m));
        products.Add(NewWeight("2001234567892", "Uvas Blancas", fruits.Id, 3490m));
        products.Add(NewWeight("2001234567893", "Naranjas", fruits.Id, 1290m));
        products.Add(NewWeight("2001234567894", "Frutillas", fruits.Id, 4990m));

        // ── Produce / Vegetables (weighable) ─────────────────────────────────
        products.Add(NewWeight("2002234567890", "Tomates", vegetables.Id, 1890m));
        products.Add(NewWeight("2002234567891", "Zanahorias", vegetables.Id, 990m));
        products.Add(NewWeight("2002234567892", "Brócoli", vegetables.Id, 2490m));
        products.Add(NewWeight("2002234567893", "Espinaca", vegetables.Id, 2290m));
        products.Add(NewUnit("4004234567890", "Lechuga Capuchina", vegetables.Id, 1190m));

        // ── Meat & Seafood (weighable) ────────────────────────────────────────
        products.Add(NewWeight("2003234567890", "Pechuga de Pollo", meatSeafood.Id, 6490m));
        products.Add(NewWeight("2003234567891", "Carne Picada Común", meatSeafood.Id, 7990m));
        products.Add(NewWeight("2003234567892", "Filet de Merluza", meatSeafood.Id, 8490m));
        products.Add(NewWeight("2003234567893", "Bondiola de Cerdo", meatSeafood.Id, 9290m));

        // ── Beverages / Juices ────────────────────────────────────────────────
        products.Add(NewUnit("5001234567890", "Jugo de Naranja 1L", juices.Id, 2190m));
        products.Add(NewUnit("5001234567891", "Jugo de Manzana 1L", juices.Id, 2190m));
        products.Add(NewUnit("5001234567892", "Jugo de Uva 1L", juices.Id, 2290m));
        products.Add(NewUnit("5001234567893", "Puré de Tomate 520g", juices.Id, 990m));

        // ── Beverages / Water ─────────────────────────────────────────────────
        products.Add(NewUnit("5002234567890", "Agua sin Gas 1,5L", water.Id, 990m));
        products.Add(NewUnit("5002234567891", "Agua con Gas 1L", water.Id, 890m));
        products.Add(NewUnit("5002234567892", "Agua Mineral 500ml", water.Id, 690m));

        // ── Beverages / Soda ──────────────────────────────────────────────────
        products.Add(NewUnit("5003234567890", "Gaseosa Cola 1,5L", soda.Id, 2490m));
        products.Add(NewUnit("5003234567891", "Gaseosa Lima-Limón 1L", soda.Id, 1790m));
        products.Add(NewUnit("5003234567892", "Gaseosa Naranja Lata 354ml", soda.Id, 1190m));

        // ── Bakery ────────────────────────────────────────────────────────────
        products.Add(NewUnit("6001234567890", "Pan Lactal Blanco 500g", bakery.Id, 2390m));
        products.Add(NewUnit("6001234567891", "Pan Lactal Integral 500g", bakery.Id, 2690m));
        products.Add(NewUnit("6001234567892", "Pan de Campo", bakery.Id, 2990m));
        products.Add(NewUnit("6001234567893", "Facturas x 6", bakery.Id, 3600m));
        products.Add(NewUnit("6001234567894", "Medialunas x 6", bakery.Id, 3300m));
        products.Add(NewUnit("6001234567895", "Flauta", bakery.Id, 1100m));

        // ── Snacks ────────────────────────────────────────────────────────────
        products.Add(NewUnit("7001234567890", "Papas Fritas 200g", snacks.Id, 2790m));
        products.Add(NewUnit("7001234567891", "Palitos Salados 250g", snacks.Id, 1990m));
        products.Add(NewUnit("7001234567892", "Chizitos 150g", snacks.Id, 1590m));
        products.Add(NewUnit("7001234567893", "Pochoclo 100g", snacks.Id, 1290m));
        products.Add(NewUnit("7001234567894", "Maní Salado 200g", snacks.Id, 1690m));
        products.Add(NewUnit("7001234567895", "Mix de Frutos Secos 200g", snacks.Id, 4490m));
        products.Add(NewUnit("7001234567896", "Chocolate Amargo 100g", snacks.Id, 2890m));
        products.Add(NewUnit("7001234567897", "Chocolate con Leche 100g", snacks.Id, 2690m));
        products.Add(NewUnit("7001234567898", "Barra de Cereal 25g", snacks.Id, 590m));
        products.Add(NewUnit("7001234567899", "Galletas de Arroz 130g", snacks.Id, 1390m));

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

            context.StoreInventories.Add(new StoreInventory(
                Guid.NewGuid(),
                storeId,
                product.Id,
                stockByProductName[product.Name],
                10,
                now));

            context.StoreProductPrices.Add(new StoreProductPrice
            {
                Id = Guid.NewGuid(),
                StoreId = storeId,
                ProductId = product.Id,
                Price = priceByProductName[product.Name],
                UpdatedAt = now
            });
        }
    }

    private static async Task SeedDemoCustomerAsync(PosDbContext context)
    {
        // Idempotent: skip when the demo customer already exists. The Customer
        // ctor trims and lowercases the email, so the constant stays lowercase.
        var exists = await context.Customers
            .AnyAsync(c => c.Email == DemoCustomerEmail);
        if (exists) return;

        await context.Customers.AddAsync(new Customer(
            Guid.NewGuid(),
            DemoCustomerEmail,
            BCrypt.Net.BCrypt.HashPassword(DemoCustomerPassword),
            DemoCustomerFullName));
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static Category NewCat(string name, Guid? parentId = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            ParentCategoryId = parentId
        };
}
