using System.IdentityModel.Tokens.Jwt;
using ArggonStores.Shared.Products;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Tests.Common;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// PostgreSQL-backed counterpart to <see cref="ProductsControllerTests"/>. Hosts
/// the search tests that exercise <c>EF.Functions.ILike</c>, which EF InMemory
/// does not support. Uses the shared per-class PostgreSQL fixture + factory.
/// </summary>
public class ProductSearchPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<ProductSearchPostgreSqlTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<ProductSearchPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly Guid TestStoreId = Guid.Parse("aaaaaaaa-0000-0000-0000-aaaaaaaaaaaa");
    private static readonly Guid TestUserId = Guid.Parse("aaaaaaaa-0000-0000-0000-aaaaaaaaaaab");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public ProductSearchPostgreSqlTests(PostgreSqlDatabaseFixture<ProductSearchPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStorefrontCatalog(TestStoreId, TestUserId, "products-test")
            .SaveAsync(_fixture.ConnectionString);

        // Add JWT auth header using test token
        var token = GenerateTestToken(TestStoreId, "Test Cashier");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    // ── Tests ────────────────────────────────────────────────────────────────

    [Fact]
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
}
