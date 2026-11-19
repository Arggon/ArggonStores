using System.IdentityModel.Tokens.Jwt;
using ArggonStores.Shared.Products;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// PostgreSQL-backed counterpart to <see cref="ProductsCrudTests"/>. Hosts the
/// barcode search test that exercises <c>EF.Functions.ILike</c>, which EF
/// InMemory does not support. Uses the shared per-class PostgreSQL fixture +
/// factory.
/// </summary>
public class ProductBarcodeSearchPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<ProductBarcodeSearchPostgreSqlTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<ProductBarcodeSearchPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _cashierClient = null!;

    private const string KnownBarcode = "TEST-BARCODE-001";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static Guid _seededStoreId;
    private static Guid _seededCashierUserId;

    public ProductBarcodeSearchPostgreSqlTests(PostgreSqlDatabaseFixture<ProductBarcodeSearchPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _cashierClient = _factory.CreateClient();
        _cashierClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync(_fixture.ConnectionString);

        _cashierClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(_seededCashierUserId, "Cashier", _seededStoreId));
    }

    public async Task DisposeAsync()
    {
        _cashierClient.Dispose();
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

    private async Task SeedTestDataAsync(string connectionString)
    {
        _seededStoreId = Guid.NewGuid();
        _seededCashierUserId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        var productId = Guid.NewGuid();

        var builder = new TestDataBuilder()
            .WithStore(_seededStoreId, "Products Test Store", "123 Test Ave", "products-test")
            .WithCategory(categoryId, "Test Category")
            .WithProduct(productId, KnownBarcode, "Test Product One", UnitType.Unit, 0.10m, categoryId)
            .WithCashier(_seededCashierUserId, _seededStoreId)
            .WithStoreProduct(_seededStoreId, productId);

        await builder.SaveAsync(connectionString);
    }
}
