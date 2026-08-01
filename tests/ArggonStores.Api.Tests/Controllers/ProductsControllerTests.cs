using System.IdentityModel.Tokens.Jwt;
using ArggonStores.Shared.Products;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class ProductsControllerTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    // Known test barcode seeded in InitializeAsync
    private const string KnownBarcode = "7891234567890";
    private static readonly Guid TestStoreId = Guid.Parse("aaaaaaaa-0000-0000-0000-aaaaaaaaaaaa");
    private static readonly Guid TestUserId = Guid.Parse("aaaaaaaa-0000-0000-0000-aaaaaaaaaaab");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public ProductsControllerTests()
    {
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((context, config) =>
                {
                    // Provide JWT config for tests (same secret used in GenerateTestToken)
                    var testConfig = new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_Minimum",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test_unused;Username=test;Password=test"
                    };
                    config.AddInMemoryCollection(testConfig);
                });

                builder.ConfigureServices(services =>
                {
                    // In Testing env, AddInfrastructure skips Npgsql — just register InMemory
                    var dbName = $"ProductsTestDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));
                    services.AddScoped<IStoreRepository, StoreRepository>();
                    services.AddScoped<IUserRepository, UserRepository>();
                    services.AddScoped<IProductRepository, ProductRepository>();
                    services.AddScoped<ICategoryRepository, CategoryRepository>();
                    services.AddScoped<ISaleRepository, SaleRepository>();
                    services.AddScoped<IOrderRepository, OrderRepository>();
                    services.AddScoped<IStoreInventoryRepository, StoreInventoryRepository>();
                    services.AddScoped<IStockMovementRepository, StockMovementRepository>();
                    services.AddScoped<ICartRepository, CartRepository>();
                    services.AddScoped<IStoreProductRepository, StoreProductRepository>();
                    services.AddScoped<IStoreProductPriceRepository, StoreProductPriceRepository>();
                    services.AddScoped<IStorefrontProductRepository, StorefrontProductRepository>();
                    services.AddScoped<IPaymentTransactionRepository, PaymentTransactionRepository>();
                    services.AddScoped<IUnitOfWork, UnitOfWork>();
                    services.AddScoped<IStoreProductPriceResolver, StoreProductPriceResolver>();
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        // Seed test data
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();

        await SeedTestDataAsync(context);

        // Add JWT auth header using test token
        var token = GenerateTestToken();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    // ── Tests ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetProducts_Returns200_WithItems()
    {
        var response = await _client.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<PaginatedResponse<ProductDto>>(content, JsonOptions);

        Assert.NotNull(result);
        Assert.NotEmpty(result.Items);
    }

    [Fact(Skip = "InMemory provider does not support EF.Functions.ILike (PostgreSQL-specific)")]
    public async Task GetProducts_SearchMilk_ReturnsProductsWithMilkInName()
    {
        var response = await _client.GetAsync("/api/products?search=milk");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<PaginatedResponse<ProductDto>>(content, JsonOptions);

        Assert.NotNull(result);
        Assert.NotEmpty(result.Items);
        Assert.All(result.Items, p => Assert.Contains("milk", p.Name, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetProducts_ByKnownBarcode_Returns200_WithMatchingBarcode()
    {
        var response = await _client.GetAsync($"/api/products/barcode/{KnownBarcode}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var product = JsonSerializer.Deserialize<ProductDto>(content, JsonOptions);

        Assert.NotNull(product);
        Assert.Equal(KnownBarcode, product.Barcode);
    }

    [Fact]
    public async Task GetProducts_ByInvalidBarcode_Returns404()
    {
        var response = await _client.GetAsync("/api/products/barcode/INVALID_BARCODE_XYZ");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetProducts_Pagination_Returns_CorrectPage()
    {
        // With pageSize=2 and page=1, should return exactly 2 items
        var response = await _client.GetAsync("/api/products?page=1&pageSize=2");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<PaginatedResponse<ProductDto>>(content, JsonOptions);

        Assert.NotNull(result);
        Assert.Equal(2, result.Items.Count);
        Assert.Equal(1, result.Page);
        Assert.Equal(2, result.PageSize);
        Assert.True(result.TotalCount >= 5);
    }

    [Fact(Skip = "InMemory provider does not support EF.Functions.ILike (PostgreSQL-specific)")]
    public async Task GetProducts_WeighableProduct_HasWeightUnitType()
    {
        var response = await _client.GetAsync("/api/products?search=Bananas");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<PaginatedResponse<ProductDto>>(content, JsonOptions);

        Assert.NotNull(result);
        Assert.NotEmpty(result.Items);
        var bananas = result.Items.First();
        Assert.Equal("Weight", bananas.UnitType);
    }

    [Fact]
    public async Task GetProducts_WithoutAuth_Returns401()
    {
        using var unauthClient = _factory.CreateClient();

        var response = await unauthClient.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static string GenerateTestToken()
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_Minimum";
        var issuer = "ArggonStores";
        var audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim("UserId", TestUserId.ToString()),
            new Claim("Username", "testcashier"),
            new Claim(ClaimTypes.Role, "Cashier"),
            new Claim(JwtRegisteredClaimNames.Sub, "testcashier"),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        if (await context.Products.AnyAsync()) return;

        var now = DateTime.UtcNow;

        var store = new Store
        {
            Id = TestStoreId,
            Name = "Products Test Store",
            Address = "789 Test Blvd",
            Subdomain = "products-test",
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        var user = new User
        {
            Id = TestUserId,
            Username = $"testcashier_{Guid.NewGuid():N}"[..24],
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
            FullName = "Test Cashier",
            Role = UserRole.Cashier,
            StoreId = TestStoreId,
            IsActive = true,
            CreatedAt = now
        };

        await context.Stores.AddAsync(store);
        await context.Users.AddAsync(user);

        // Root category
        var dairy = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
        var produce = new Category { Id = Guid.NewGuid(), Name = "Produce" };
        await context.Categories.AddRangeAsync(dairy, produce);

        // Sub-categories
        var milk = new Category { Id = Guid.NewGuid(), Name = "Milk", ParentCategoryId = dairy.Id };
        var fruits = new Category { Id = Guid.NewGuid(), Name = "Fruits", ParentCategoryId = produce.Id };
        await context.Categories.AddRangeAsync(milk, fruits);

        // Products
        var products = new[]
        {
            new Product
            {
                Id = Guid.NewGuid(),
                Barcode = KnownBarcode,
                Name = "Whole Milk 1L",
                CategoryId = milk.Id,
                Price = 3.99m,
                UnitType = UnitType.Unit,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new Product
            {
                Id = Guid.NewGuid(),
                Barcode = "4001234567890",
                Name = "Skimmed Milk 1L",
                CategoryId = milk.Id,
                Price = 3.49m,
                UnitType = UnitType.Unit,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new Product
            {
                Id = Guid.NewGuid(),
                Barcode = "4001234567891",
                Name = "Semi-Skimmed Milk 2L",
                CategoryId = milk.Id,
                Price = 5.99m,
                UnitType = UnitType.Unit,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new Product
            {
                Id = Guid.NewGuid(),
                Barcode = "2001234567890",
                Name = "Bananas",
                CategoryId = fruits.Id,
                Price = 1.29m,
                UnitType = UnitType.Weight,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new Product
            {
                Id = Guid.NewGuid(),
                Barcode = "2001234567891",
                Name = "Red Apples",
                CategoryId = fruits.Id,
                Price = 2.49m,
                UnitType = UnitType.Weight,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new Product
            {
                Id = Guid.NewGuid(),
                Barcode = "2001234567892",
                Name = "Green Grapes",
                CategoryId = fruits.Id,
                Price = 3.99m,
                UnitType = UnitType.Weight,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            }
        };

        await context.Products.AddRangeAsync(products);
        await context.SaveChangesAsync();

        var storeProducts = products.Select(p => new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = TestStoreId,
            ProductId = p.Id,
            IsActive = true,
            AddedAt = now
        }).ToList();

        await context.StoreProducts.AddRangeAsync(storeProducts);
        await context.SaveChangesAsync();
    }
}
