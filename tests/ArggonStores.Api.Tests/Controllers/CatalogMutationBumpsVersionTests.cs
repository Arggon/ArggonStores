using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Inventory;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class CatalogMutationBumpsVersionTests : IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ManagerUserId = Guid.Parse("11111111-aaaa-aaaa-aaaa-111111111111");
    private static readonly Guid CategoryId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid LinkedProductId = Guid.Parse("44444444-aaaa-aaaa-aaaa-444444444444");
    private static readonly Guid PriceProductId = Guid.Parse("55555555-aaaa-aaaa-aaaa-555555555555");
    private static readonly Guid UnlinkedProductId = Guid.Parse("77777777-aaaa-aaaa-aaaa-777777777777");

    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public CatalogMutationBumpsVersionTests()
    {
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"CatalogMutationVersionTestDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        SetManagerAuth();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();
        await SeedTestDataAsync(context);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task UpdateProduct_BumpsStockVersion()
    {
        var before = await GetStockVersionAsync();

        var response = await _client.PutAsJsonAsync($"/api/products/{LinkedProductId}", new UpdateProductRequest
        {
            Barcode = "7891234567890",
            Name = "Updated Catalog Product",
            Description = "Edited",
            Price = 12.50m,
            UnitType = "unit",
            TaxRate = 0.10m,
            CategoryId = CategoryId
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var after = await GetStockVersionAsync();
        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task CreateProduct_BumpsStockVersion()
    {
        var before = await GetStockVersionAsync();

        var response = await _client.PostAsJsonAsync("/api/products", new CreateProductRequest
        {
            Barcode = Guid.NewGuid().ToString("N")[..13],
            Name = "Brand New Catalog Product",
            Description = null,
            Price = 5.00m,
            UnitType = "unit",
            TaxRate = 0.16m,
            CategoryId = CategoryId
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var after = await GetStockVersionAsync();
        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task DeleteProduct_BumpsStockVersion()
    {
        var before = await GetStockVersionAsync();

        var response = await _client.DeleteAsync($"/api/products/{LinkedProductId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var after = await GetStockVersionAsync();
        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task SelectProducts_AddProductToStore_BumpsStockVersion()
    {
        var before = await GetStockVersionAsync();

        var response = await _client.PostAsJsonAsync($"/api/stores/{StoreId}/products", new SelectProductsRequest
        {
            ProductIds = [UnlinkedProductId]
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var after = await GetStockVersionAsync();
        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task RemoveProductFromStore_BumpsStockVersion()
    {
        var before = await GetStockVersionAsync();

        var response = await _client.DeleteAsync($"/api/stores/{StoreId}/products/{LinkedProductId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var after = await GetStockVersionAsync();
        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task UpdateStoreProductPrice_BumpsStockVersion()
    {
        var before = await GetStockVersionAsync();

        var response = await _client.PutAsJsonAsync(
            $"/api/stores/{StoreId}/products/{PriceProductId}/price",
            new UpdateStoreProductPriceRequest { Price = 9.50m });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var after = await GetStockVersionAsync();
        Assert.NotEqual(before, after);
    }

    private async Task<string> GetStockVersionAsync()
    {
        var response = await _client.GetAsync($"/api/stores/{StoreId}/version");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<StockVersionResponse>(JsonOptions);
        Assert.NotNull(body);
        return body!.StockVersion;
    }

    private void SetManagerAuth()
    {
        var token = GenerateTestToken(ManagerUserId, "Manager");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static string GenerateTestToken(Guid userId, string role)
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        const string issuer = "ArggonStores";
        const string audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"test-{userId:N}"),
            new(ClaimTypes.Role, role),
            new("StoreId", StoreId.ToString()),
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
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
        if (await context.Stores.AnyAsync())
        {
            return;
        }

        var now = DateTime.UtcNow;

        var category = new Category
        {
            Id = CategoryId,
            Name = "Catalog Version Category"
        };

        var store = new Store(StoreId, "Catalog Version Test Store", "456 Catalog Ave", null, null, null, null, null, null, "catalog-version-store", now);

        var manager = new User
        {
            Id = ManagerUserId,
            Username = "catalog-version-manager",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Catalog Version Manager",
            Role = UserRole.Manager,
            StoreId = StoreId,
            IsActive = true,
            CreatedAt = now
        };

        var linkedProduct = new Product(LinkedProductId, "7891234567890", "Linked Catalog Product", null, UnitType.Unit, 0.10m, CategoryId, now, true);

        var linkedStoreProduct = new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = LinkedProductId,
            AddedAt = now,
            IsActive = true
        };

        var linkedInventory = new StoreInventory(Guid.NewGuid(), StoreId, LinkedProductId, 100m, 10, now);

        var linkedPrice = new StoreProductPrice
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = LinkedProductId,
            Price = 10.00m,
            UpdatedAt = now
        };

        var priceProduct = new Product(PriceProductId, "7891234567891", "Price Catalog Product", null, UnitType.Unit, 0.10m, CategoryId, now, true);

        var priceStoreProduct = new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = PriceProductId,
            AddedAt = now,
            IsActive = true
        };

        var priceInventory = new StoreInventory(Guid.NewGuid(), StoreId, PriceProductId, 50m, 5, now);

        var pricePrice = new StoreProductPrice
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = PriceProductId,
            Price = 8.00m,
            UpdatedAt = now
        };

        var unlinkedProduct = new Product(UnlinkedProductId, "7891234567892", "Unlinked Catalog Product", null, UnitType.Unit, 0.10m, CategoryId, now, true);

        await context.Categories.AddAsync(category);
        await context.Stores.AddAsync(store);
        await context.Users.AddAsync(manager);
        await context.Products.AddAsync(linkedProduct);
        await context.StoreProducts.AddAsync(linkedStoreProduct);
        await context.StoreInventories.AddAsync(linkedInventory);
        await context.StoreProductPrices.AddAsync(linkedPrice);
        await context.Products.AddAsync(priceProduct);
        await context.StoreProducts.AddAsync(priceStoreProduct);
        await context.StoreInventories.AddAsync(priceInventory);
        await context.StoreProductPrices.AddAsync(pricePrice);
        await context.Products.AddAsync(unlinkedProduct);
        await context.SaveChangesAsync();
    }

    private sealed class StockVersionResponse
    {
        public string StockVersion { get; set; } = null!;
    }
}
