using System.IdentityModel.Tokens.Jwt;
using ArggonStores.Shared.Products;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class ProductsControllerTests : IClassFixture<PostgreSqlDatabaseFixture<ProductsControllerTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<ProductsControllerTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    // Known test barcode seeded in InitializeAsync
    private const string KnownBarcode = "7891234567890";
    private static readonly Guid TestStoreId = Guid.Parse("aaaaaaaa-0000-0000-0000-aaaaaaaaaaaa");
    private static readonly Guid TestUserId = Guid.Parse("aaaaaaaa-0000-0000-0000-aaaaaaaaaaab");

    private static readonly Guid DairyCategoryId = Guid.Parse("bbbbbbbb-0000-0000-0000-bbbbbbbbbbb1");
    private static readonly Guid ProduceCategoryId = Guid.Parse("bbbbbbbb-0000-0000-0000-bbbbbbbbbbb2");
    private static readonly Guid MilkCategoryId = Guid.Parse("bbbbbbbb-0000-0000-0000-bbbbbbbbbbb3");
    private static readonly Guid FruitsCategoryId = Guid.Parse("bbbbbbbb-0000-0000-0000-bbbbbbbbbbb4");
    private static readonly Guid MilkProductId = Guid.Parse("dddddddd-0000-0000-0000-ddddddddddd1");
    private static readonly Guid SkimMilkProductId = Guid.Parse("dddddddd-0000-0000-0000-ddddddddddd2");
    private static readonly Guid SemiSkimMilkProductId = Guid.Parse("dddddddd-0000-0000-0000-ddddddddddd3");
    private static readonly Guid BananasProductId = Guid.Parse("dddddddd-0000-0000-0000-ddddddddddd4");
    private static readonly Guid RedApplesProductId = Guid.Parse("dddddddd-0000-0000-0000-ddddddddddd5");
    private static readonly Guid GreenGrapesProductId = Guid.Parse("dddddddd-0000-0000-0000-ddddddddddd6");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public ProductsControllerTests(PostgreSqlDatabaseFixture<ProductsControllerTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString);
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync();

        // Add JWT auth header using test token
        var token = GenerateTestToken(TestStoreId, "Test Cashier");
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

    [Fact]
    public async Task GetProducts_WithoutAuth_Returns401()
    {
        using var unauthClient = _factory.CreateClient();

        var response = await unauthClient.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static string GenerateTestToken(Guid? storeId = null, string? fullName = null)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var issuer = "ArggonStores";
        var audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", TestUserId.ToString()),
            new("Username", "testcashier"),
            new(ClaimTypes.Role, "Cashier"),
            new(JwtRegisteredClaimNames.Sub, "testcashier"),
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

    private async Task SeedTestDataAsync()
    {
        var builder = new TestDataBuilder()
            .WithStore(TestStoreId, "Products Test Store", "789 Test Blvd", "products-test")
            .WithUser(TestUserId, "testcashier", "Test123!", "Test Cashier", UserRole.Cashier, TestStoreId)
            .WithCategory(DairyCategoryId, "Dairy")
            .WithCategory(ProduceCategoryId, "Produce")
            .WithCategory(MilkCategoryId, "Milk", DairyCategoryId)
            .WithCategory(FruitsCategoryId, "Fruits", ProduceCategoryId)
            .WithProduct(MilkProductId, KnownBarcode, "Whole Milk 1L", UnitType.Unit, 0.10m, MilkCategoryId)
            .WithProduct(SkimMilkProductId, "4001234567890", "Skimmed Milk 1L", UnitType.Unit, 0.10m, MilkCategoryId)
            .WithProduct(SemiSkimMilkProductId, "4001234567891", "Semi-Skimmed Milk 2L", UnitType.Unit, 0.10m, MilkCategoryId)
            .WithProduct(BananasProductId, "2001234567890", "Bananas", UnitType.Weight, 0.10m, FruitsCategoryId)
            .WithProduct(RedApplesProductId, "2001234567891", "Red Apples", UnitType.Weight, 0.10m, FruitsCategoryId)
            .WithProduct(GreenGrapesProductId, "2001234567892", "Green Grapes", UnitType.Weight, 0.10m, FruitsCategoryId);

        foreach (var productId in new[]
                 {
                     MilkProductId, SkimMilkProductId, SemiSkimMilkProductId,
                     BananasProductId, RedApplesProductId, GreenGrapesProductId
                 })
        {
            builder.WithStoreProduct(TestStoreId, productId);
        }

        await builder.SaveAsync(_fixture.ConnectionString);
    }
}
