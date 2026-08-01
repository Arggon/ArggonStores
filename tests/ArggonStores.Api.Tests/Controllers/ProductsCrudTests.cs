using System.IdentityModel.Tokens.Jwt;
using ArggonStores.Shared.Products;
using ArggonStores.Application.Products;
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

public class ProductsCrudTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _cashierClient = null!;
    private HttpClient _managerClient = null!;

    // Known IDs set during SeedTestDataAsync
    private static Guid _seededStoreId;
    private static Guid _seededCategoryId;
    private static Guid _seededProduct1Id;
    private static Guid _seededProduct2Id;
    private static Guid _seededCashierUserId;
    private static Guid _seededManagerUserId;

    private const string KnownBarcode = "TEST-BARCODE-001";
    private const string KnownBarcode2 = "TEST-BARCODE-002";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public ProductsCrudTests()
    {
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((context, config) =>
                {
                    var testConfig = new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test_unused;Username=test;Password=test"
                    };
                    config.AddInMemoryCollection(testConfig);
                });

                builder.ConfigureServices(services =>
                {
                    // Each test class gets its own isolated InMemory database
                    var dbName = $"ProductsCrudTestDb_{Guid.NewGuid()}";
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
        _cashierClient = _factory.CreateClient();
        _managerClient = _factory.CreateClient();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();

        await SeedTestDataAsync(context);

        _cashierClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(_seededCashierUserId, "Cashier"));
        _managerClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(_seededManagerUserId, "Manager"));
    }

    public async Task DisposeAsync()
    {
        _cashierClient.Dispose();
        _managerClient.Dispose();
        await _factory.DisposeAsync();
    }

    // ── POST /api/products ────────────────────────────────────────────────────

    [Fact]
    public async Task CreateProduct_WithManagerToken_Returns201Created()
    {
        var request = new CreateProductRequest
        {
            Barcode = "NEW-BARCODE-001",
            Name = "New Product",
            Description = "A fresh product",
            Price = 5.99m,
            UnitType = "Unit",
            TaxRate = 0.10m,
            CategoryId = _seededCategoryId
        };

        var response = await _managerClient.PostAsJsonAsync("/api/products", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var created = JsonSerializer.Deserialize<ProductDetailDto>(content, JsonOptions);

        Assert.NotNull(created);
        Assert.Equal("New Product", created.Name);
        Assert.Equal("NEW-BARCODE-001", created.Barcode);
        Assert.Equal(_seededCategoryId, created.CategoryId);
        Assert.True(created.IsActive);
    }

    [Fact]
    public async Task CreateProduct_WithCashierToken_Returns403Forbidden()
    {
        var request = new CreateProductRequest
        {
            Barcode = "CASHIER-BARCODE-001",
            Name = "Cashier Attempt",
            Price = 2.99m,
            UnitType = "Unit",
            TaxRate = 0.10m,
            CategoryId = _seededCategoryId
        };

        var response = await _cashierClient.PostAsJsonAsync("/api/products", request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CreateProduct_WithMissingName_Returns400BadRequest()
    {
        var request = new CreateProductRequest
        {
            Barcode = "NO-NAME-BARCODE",
            Name = "",  // empty name
            Price = 3.99m,
            UnitType = "Unit",
            TaxRate = 0.10m,
            CategoryId = _seededCategoryId
        };

        var response = await _managerClient.PostAsJsonAsync("/api/products", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("name", content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateProduct_WithNonexistentCategoryId_Returns400BadRequest()
    {
        var request = new CreateProductRequest
        {
            Barcode = "BOGUS-CAT-BARCODE",
            Name = "Product With Bad Category",
            Price = 4.99m,
            UnitType = "Unit",
            TaxRate = 0.10m,
            CategoryId = Guid.NewGuid() // guaranteed not seeded
        };

        var response = await _managerClient.PostAsJsonAsync("/api/products", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("Category", content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateProduct_WithInvalidPrice_Returns400BadRequest()
    {
        var request = new CreateProductRequest
        {
            Barcode = "ZERO-PRICE-BARCODE",
            Name = "Zero Price Product",
            Price = 0m, // invalid price
            UnitType = "Unit",
            TaxRate = 0.10m,
            CategoryId = _seededCategoryId
        };

        var response = await _managerClient.PostAsJsonAsync("/api/products", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("Price", content, StringComparison.OrdinalIgnoreCase);
    }

    // ── GET /api/products/{id} ────────────────────────────────────────────────

    [Fact]
    public async Task GetProductById_WithValidId_Returns200WithProduct()
    {
        var response = await _cashierClient.GetAsync($"/api/products/{_seededProduct1Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var product = JsonSerializer.Deserialize<ProductDetailDto>(content, JsonOptions);

        Assert.NotNull(product);
        Assert.Equal(_seededProduct1Id, product.Id);
        Assert.Equal(KnownBarcode, product.Barcode);
    }

    [Fact]
    public async Task GetProductById_WithNonexistentId_Returns404NotFound()
    {
        var response = await _cashierClient.GetAsync($"/api/products/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ── PUT /api/products/{id} ────────────────────────────────────────────────

    [Fact]
    public async Task UpdateProduct_WithManagerToken_Returns200WithUpdatedProduct()
    {
        var request = new UpdateProductRequest
        {
            Barcode = KnownBarcode, // keep same barcode
            Name = "Updated Product Name",
            Description = "Updated description",
            Price = 9.99m,
            UnitType = "Unit",
            TaxRate = 0.18m,
            CategoryId = _seededCategoryId
        };

        var response = await _managerClient.PutAsJsonAsync($"/api/products/{_seededProduct1Id}", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var updated = JsonSerializer.Deserialize<ProductDetailDto>(content, JsonOptions);

        Assert.NotNull(updated);
        Assert.Equal("Updated Product Name", updated.Name);
        Assert.Equal(9.99m, updated.Price);
    }

    [Fact]
    public async Task UpdateProduct_WithCashierToken_Returns403Forbidden()
    {
        var request = new UpdateProductRequest
        {
            Barcode = KnownBarcode,
            Name = "Cashier Update Attempt",
            Price = 1.00m,
            UnitType = "Unit",
            TaxRate = 0.10m,
            CategoryId = _seededCategoryId
        };

        var response = await _cashierClient.PutAsJsonAsync($"/api/products/{_seededProduct1Id}", request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UpdateProduct_WithNonexistentId_Returns404NotFound()
    {
        var request = new UpdateProductRequest
        {
            Barcode = "GHOST-BARCODE",
            Name = "Ghost Product",
            Price = 2.00m,
            UnitType = "Unit",
            TaxRate = 0.10m,
            CategoryId = _seededCategoryId
        };

        var response = await _managerClient.PutAsJsonAsync($"/api/products/{Guid.NewGuid()}", request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ── DELETE /api/products/{id} ─────────────────────────────────────────────

    [Fact]
    public async Task DeleteProduct_WithManagerToken_Returns204NoContent()
    {
        var response = await _managerClient.DeleteAsync($"/api/products/{_seededProduct2Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task DeleteProduct_WithCashierToken_Returns403Forbidden()
    {
        var response = await _cashierClient.DeleteAsync($"/api/products/{_seededProduct1Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DeleteProduct_ThenGetById_ReturnsProductWithIsActiveFalse()
    {
        // First DELETE the product
        var deleteResponse = await _managerClient.DeleteAsync($"/api/products/{_seededProduct1Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        // Then GET it — soft delete means it still exists but IsActive=false
        var getResponse = await _managerClient.GetAsync($"/api/products/{_seededProduct1Id}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        var content = await getResponse.Content.ReadAsStringAsync();
        var product = JsonSerializer.Deserialize<ProductDetailDto>(content, JsonOptions);

        Assert.NotNull(product);
        Assert.False(product.IsActive);
    }

    // ── GET /api/products?categoryId= (filter) ────────────────────────────────

    [Fact]
    public async Task GetProducts_ByCategoryId_ReturnsOnlyProductsInCategory()
    {
        var response = await _cashierClient.GetAsync($"/api/products?categoryId={_seededCategoryId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<PaginatedResponse<ProductDto>>(content, JsonOptions);

        Assert.NotNull(result);
        Assert.NotEmpty(result.Items);
        Assert.All(result.Items, p => Assert.Equal(_seededCategoryId, p.CategoryId));
    }

    // ── GET /api/products?search= (barcode search) ────────────────────────────

    [Fact(Skip = "InMemory provider does not support EF.Functions.ILike (PostgreSQL-specific)")]
    public async Task GetProducts_SearchByBarcode_ReturnsMatchingProduct()
    {
        // KnownBarcode = "TEST-BARCODE-001", search for partial "TEST-BARCODE"
        var response = await _cashierClient.GetAsync("/api/products?search=TEST-BARCODE");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<PaginatedResponse<ProductDto>>(content, JsonOptions);

        Assert.NotNull(result);
        Assert.NotEmpty(result.Items);
        // At least one result should have a barcode containing "TEST-BARCODE"
        Assert.Contains(result.Items, p =>
            p.Barcode.Contains("TEST-BARCODE", StringComparison.OrdinalIgnoreCase));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Generates a JWT test token for the given role.
    /// Uses the same secret/issuer/audience as the test config above.
    /// </summary>
    private static string GenerateTestToken(Guid userId, string role)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var issuer = "ArggonStores";
        var audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim("UserId", userId.ToString()),
            new Claim("Username", $"test{role.ToLower()}"),
            new Claim(ClaimTypes.Role, role),
            new Claim(JwtRegisteredClaimNames.Sub, $"test{role.ToLower()}"),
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
        if (await context.Categories.AnyAsync()) return;

        var now = DateTime.UtcNow;

        _seededStoreId = Guid.NewGuid();
        _seededCashierUserId = Guid.NewGuid();
        _seededManagerUserId = Guid.NewGuid();

        var store = new Store
        {
            Id = _seededStoreId,
            Name = "Products Test Store",
            Address = "123 Test Ave",
            Subdomain = "products-test",
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        var cashier = new User
        {
            Id = _seededCashierUserId,
            Username = $"cashier_{Guid.NewGuid():N}"[..24],
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
            FullName = "Test Cashier",
            Role = UserRole.Cashier,
            StoreId = _seededStoreId,
            IsActive = true,
            CreatedAt = now
        };

        var manager = new User
        {
            Id = _seededManagerUserId,
            Username = $"manager_{Guid.NewGuid():N}"[..24],
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Test Manager",
            Role = UserRole.Manager,
            StoreId = _seededStoreId,
            IsActive = true,
            CreatedAt = now
        };

        await context.Stores.AddAsync(store);
        await context.Users.AddRangeAsync(cashier, manager);

        // Seed one category used for create/update/filter tests
        var testCategory = new Category { Id = Guid.NewGuid(), Name = "Test Category" };
        _seededCategoryId = testCategory.Id;
        await context.Categories.AddAsync(testCategory);
        await context.SaveChangesAsync();

        // Seed 2 products in that category
        // Product 1: known barcode for barcode search + GET/{id} + DELETE tests
        var product1 = new Product
        {
            Id = Guid.NewGuid(),
            Barcode = KnownBarcode,       // "TEST-BARCODE-001"
            Name = "Test Product One",
            Description = "Seeded test product 1",
            CategoryId = testCategory.Id,
            Price = 3.99m,
            UnitType = UnitType.Unit,
            TaxRate = 0.10m,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
        _seededProduct1Id = product1.Id;

        // Product 2: another product in the same category
        var product2 = new Product
        {
            Id = Guid.NewGuid(),
            Barcode = KnownBarcode2,      // "TEST-BARCODE-002"
            Name = "Test Product Two",
            Description = "Seeded test product 2",
            CategoryId = testCategory.Id,
            Price = 6.49m,
            UnitType = UnitType.Unit,
            TaxRate = 0.10m,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
        _seededProduct2Id = product2.Id;

        await context.Products.AddRangeAsync(product1, product2);
        await context.SaveChangesAsync();

        await context.StoreProducts.AddAsync(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = _seededStoreId,
            ProductId = product1.Id,
            IsActive = true,
            AddedAt = now
        });
        await context.StoreProducts.AddAsync(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = _seededStoreId,
            ProductId = product2.Id,
            IsActive = true,
            AddedAt = now
        });
        await context.SaveChangesAsync();
    }
}
