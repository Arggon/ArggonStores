using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.DTOs;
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

public class CategoriesControllerTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _cashierClient = null!;
    private HttpClient _managerClient = null!;

    private static Guid _rootCategoryId;
    private static Guid _subCategoryId;
    private static Guid _emptyRootId;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public CategoriesControllerTests()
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
                    var dbName = $"CategoriesTestDb_{Guid.NewGuid()}";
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
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Cashier"));
        _managerClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager"));
    }

    public async Task DisposeAsync()
    {
        _cashierClient.Dispose();
        _managerClient.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task GetCategories_Returns200_WithProductCounts()
    {
        var response = await _cashierClient.GetAsync("/api/categories");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<List<CategoryListDto>>(content, JsonOptions);

        Assert.NotNull(result);
        Assert.NotEmpty(result);

        var sub = result.FirstOrDefault(c => c.Id == _subCategoryId);
        Assert.NotNull(sub);
        Assert.True(sub.ProductCount > 0);
    }

    [Fact]
    public async Task PostCategory_WithManagerToken_Returns201()
    {
        var request = new CreateCategoryRequest { Name = "New Category" };

        var response = await _managerClient.PostAsJsonAsync("/api/categories", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var created = JsonSerializer.Deserialize<CategoryListDto>(content, JsonOptions);

        Assert.NotNull(created);
        Assert.Equal("New Category", created.Name);
    }

    [Fact]
    public async Task PostCategory_WithCashierToken_Returns403()
    {
        var request = new CreateCategoryRequest { Name = "Forbidden Category" };

        var response = await _cashierClient.PostAsJsonAsync("/api/categories", request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PutCategory_WithManagerToken_Returns200()
    {
        var request = new UpdateCategoryRequest { Name = "Updated Root" };

        var response = await _managerClient.PutAsJsonAsync($"/api/categories/{_rootCategoryId}", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var updated = JsonSerializer.Deserialize<CategoryListDto>(content, JsonOptions);

        Assert.NotNull(updated);
        Assert.Equal("Updated Root", updated.Name);
    }

    [Fact]
    public async Task DeleteCategory_WithManagerToken_EmptyCategory_Returns204()
    {
        var response = await _managerClient.DeleteAsync($"/api/categories/{_emptyRootId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task DeleteCategory_WithProducts_Returns400_WithErrorMessage()
    {
        var response = await _managerClient.DeleteAsync($"/api/categories/{_subCategoryId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("products", content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DeleteCategory_WithChildren_Returns400_WithErrorMessage()
    {
        var response = await _managerClient.DeleteAsync($"/api/categories/{_rootCategoryId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("subcategor", content, StringComparison.OrdinalIgnoreCase);
    }

    private static string GenerateTestToken(string role = "Cashier")
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var issuer = "ArggonStores";
        var audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim("UserId", Guid.NewGuid().ToString()),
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

        var root = new Category { Id = Guid.NewGuid(), Name = "Food" };
        _rootCategoryId = root.Id;

        var emptyRoot = new Category { Id = Guid.NewGuid(), Name = "EmptyRoot" };
        _emptyRootId = emptyRoot.Id;

        await context.Categories.AddRangeAsync(root, emptyRoot);
        await context.SaveChangesAsync();

        var sub = new Category { Id = Guid.NewGuid(), Name = "Dairy", ParentCategoryId = root.Id };
        _subCategoryId = sub.Id;
        await context.Categories.AddAsync(sub);
        await context.SaveChangesAsync();

        var product = new Product
        {
            Id = Guid.NewGuid(),
            Barcode = "CAT_TEST_001",
            Name = "Whole Milk",
            CategoryId = sub.Id,
            Price = 2.99m,
            UnitType = UnitType.Unit,
            TaxRate = 0.10m,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        await context.Products.AddAsync(product);
        await context.SaveChangesAsync();
    }
}
