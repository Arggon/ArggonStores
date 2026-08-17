using System.IdentityModel.Tokens.Jwt;
using ArggonStores.Shared.Products;
using System.Net;
using System.Net.Http.Headers;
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

/// <summary>
/// PostgreSQL-backed counterpart to <see cref="ProductsCrudTests"/>. Hosts the
/// barcode search test that exercises <c>EF.Functions.ILike</c>, which EF
/// InMemory does not support. Shares the "postgres" collection fixture with the
/// other PostgreSQL-backed test classes.
/// </summary>
[Collection(PostgreSqlContainerFixture.CollectionName)]
public class ProductBarcodeSearchPostgreSqlTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly string _connectionString;
    private HttpClient _cashierClient = null!;

    private const string KnownBarcode = "TEST-BARCODE-001";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public ProductBarcodeSearchPostgreSqlTests(PostgreSqlContainerFixture fixture)
    {
        _connectionString = fixture.GetConnectionString($"products_barcode_search_{Guid.NewGuid():N}");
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
                        ["ConnectionStrings:DefaultConnection"] = _connectionString
                    };
                    config.AddInMemoryCollection(testConfig);
                });

                builder.ConfigureServices(services =>
                {
                    // In Testing env, AddInfrastructure skips the Npgsql DbContext — register it against the shared PostgreSQL container
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseNpgsql(_connectionString));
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

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.MigrateAsync();

        await SeedTestDataAsync(context);

        _cashierClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(_seededCashierUserId, "Cashier", _seededStoreId));
    }

    public async Task DisposeAsync()
    {
        _cashierClient.Dispose();
        await _factory.DisposeAsync();
    }

    // ── Tests ────────────────────────────────────────────────────────────────

    [Fact]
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

    private static Guid _seededStoreId;
    private static Guid _seededCashierUserId;

    private static string GenerateTestToken(Guid userId, string role, Guid? storeId = null, string? fullName = null)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var issuer = "ArggonStores";
        var audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"test{role.ToLower()}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"test{role.ToLower()}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (storeId.HasValue)
            claims.Add(new Claim("StoreId", storeId.Value.ToString()));

        if (fullName is not null)
            claims.Add(new Claim("FullName", fullName));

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

        var store = new Store(_seededStoreId, "Products Test Store", "123 Test Ave", null, null, null, null, null, null, "products-test", now);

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

        await context.Stores.AddAsync(store);
        await context.Users.AddAsync(cashier);

        // Seed one category used for barcode search tests
        var testCategory = new Category { Id = Guid.NewGuid(), Name = "Test Category" };
        await context.Categories.AddAsync(testCategory);
        await context.SaveChangesAsync();

        // Product 1: known barcode for barcode search
        var product1 = new Product(Guid.NewGuid(), KnownBarcode, "Test Product One", "Seeded test product 1", UnitType.Unit, 0.10m, testCategory.Id, now, true);

        await context.Products.AddAsync(product1);
        await context.SaveChangesAsync();

        await context.StoreProducts.AddAsync(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = _seededStoreId,
            ProductId = product1.Id,
            IsActive = true,
            AddedAt = now
        });
        await context.SaveChangesAsync();
    }
}
