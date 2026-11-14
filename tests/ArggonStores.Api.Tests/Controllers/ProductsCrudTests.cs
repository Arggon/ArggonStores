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
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class ProductsCrudTests : IClassFixture<PostgreSqlDatabaseFixture<ProductsCrudTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<ProductsCrudTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _cashierClient = null!;
    private HttpClient _managerClient = null!;

    // Known IDs seeded via TestDataBuilder
    private static readonly Guid _seededStoreId = Guid.Parse("e0000000-0000-0000-0000-000000000001");
    private static readonly Guid _seededCategoryId = Guid.Parse("e0000000-0000-0000-0000-000000000002");
    private static readonly Guid _seededProduct1Id = Guid.Parse("e0000000-0000-0000-0000-000000000003");
    private static readonly Guid _seededProduct2Id = Guid.Parse("e0000000-0000-0000-0000-000000000004");
    private static readonly Guid _seededCashierUserId = Guid.Parse("e0000000-0000-0000-0000-000000000005");
    private static readonly Guid _seededManagerUserId = Guid.Parse("e0000000-0000-0000-0000-000000000006");

    private const string KnownBarcode = "TEST-BARCODE-001";
    private const string KnownBarcode2 = "TEST-BARCODE-002";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public ProductsCrudTests(PostgreSqlDatabaseFixture<ProductsCrudTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _cashierClient = _factory.CreateClient();
        _cashierClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        _managerClient = _factory.CreateClient();
        _managerClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync();

        _cashierClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(_seededCashierUserId, "Cashier", _seededStoreId));
        _managerClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(_seededManagerUserId, "Manager", _seededStoreId));
    }

    public async Task DisposeAsync()
    {
        _cashierClient.Dispose();
        _managerClient.Dispose();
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
        // #854: the shared ProductValidator copy (plain-text 400 body).
        Assert.Equal("Ingresá el nombre del producto.", content);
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

    [Fact]
    public async Task CreateProduct_WithOutOfRangeTaxRate_Returns400BadRequest()
    {
        // The reported trap: a manager types "10" meaning 10% while the API stores a
        // fraction, so 10 means 1000%. The API now rejects any rate outside [0,1].
        var request = new CreateProductRequest
        {
            Barcode = "TAX-RATE-BARCODE",
            Name = "Tax Trap Product",
            Price = 50m,
            UnitType = "Unit",
            TaxRate = 10m,
            CategoryId = _seededCategoryId
        };

        var response = await _managerClient.PostAsJsonAsync("/api/products", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("Tax rate", content, StringComparison.OrdinalIgnoreCase);

        // product-tax-rate-input-141 "Create with a percent-typed rate is rejected":
        // the refusal lands before any persistence, so no trace of the product remains.
        Assert.DoesNotContain(await ListProductBarcodesAsync(), b => b == request.Barcode);
    }

    [Fact]
    public async Task GetProductById_WithStoredFractionTaxRate_ReturnsTheFractionNeverThePercent()
    {
        // product-tax-rate-input-141 "Response carries the fraction": a product stored
        // with TaxRate 0.21 reads back 0.21 (never 21) — the API never converts to the
        // human percentage; only the POS form renders the percent value.
        var request = new CreateProductRequest
        {
            Barcode = "TAX-FRACTION-READBACK",
            Name = "Fraction Read Back",
            Price = 5m,
            UnitType = "Unit",
            TaxRate = 0.21m,
            CategoryId = _seededCategoryId
        };

        var createResponse = await _managerClient.PostAsJsonAsync("/api/products", request);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var created = JsonSerializer.Deserialize<ProductDetailDto>(
            await createResponse.Content.ReadAsStringAsync(), JsonOptions);
        Assert.NotNull(created);

        var fetched = await _managerClient.GetAsync($"/api/products/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);

        var stored = JsonSerializer.Deserialize<ProductDetailDto>(
            await fetched.Content.ReadAsStringAsync(), JsonOptions);
        Assert.NotNull(stored);
        Assert.Equal(0.21m, stored.TaxRate);
    }

    private async Task<List<string?>> ListProductBarcodesAsync()
    {
        var listResponse = await _managerClient.GetAsync("/api/products");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);

        var list = JsonSerializer.Deserialize<PaginatedResponse<ProductDto>>(
            await listResponse.Content.ReadAsStringAsync(), JsonOptions);
        Assert.NotNull(list);
        return list.Items.Select(p => p.Barcode).ToList();
    }

    [Fact]
    public async Task UpdateProduct_WithTaxRateAboveOne_Returns400BadRequest()
    {
        var request = new UpdateProductRequest
        {
            Barcode = KnownBarcode,
            Name = "Updated Product Name",
            Price = 9.99m,
            UnitType = "Unit",
            TaxRate = 1.01m,
            CategoryId = _seededCategoryId
        };

        var response = await _managerClient.PutAsJsonAsync($"/api/products/{_seededProduct1Id}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("Tax rate", content, StringComparison.OrdinalIgnoreCase);

        // product-tax-rate-input-141 "Update above the fraction ceiling is rejected":
        // the change is not persisted — the stored row keeps its seeded fraction.
        var fetched = await _managerClient.GetAsync($"/api/products/{_seededProduct1Id}");
        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);

        var stored = JsonSerializer.Deserialize<ProductDetailDto>(
            await fetched.Content.ReadAsStringAsync(), JsonOptions);
        Assert.NotNull(stored);
        Assert.Equal(0.10m, stored.TaxRate);
        Assert.Equal("Test Product One", stored.Name);
    }

    [Fact]
    public async Task CreateProduct_WithBoundaryTaxRates_PersistsFraction()
    {
        // product-tax-rate-input-141 "Boundary percentages are accepted": the POS form
        // converts 0% / 100% into the stored fractions 0 / 1, and both bounds are valid.
        var boundaryRates = new[] { 0m, 1m };

        foreach (var (boundaryRate, index) in boundaryRates.Select((rate, i) => (rate, i)))
        {
            var request = new CreateProductRequest
            {
                Barcode = $"TAX-BOUNDARY-{index}",
                Name = $"Boundary Tax Rate {boundaryRate}",
                Price = 5m,
                UnitType = "Unit",
                TaxRate = boundaryRate,
                CategoryId = _seededCategoryId
            };

            var response = await _managerClient.PostAsJsonAsync("/api/products", request);

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);

            var content = await response.Content.ReadAsStringAsync();
            var created = JsonSerializer.Deserialize<ProductDetailDto>(content, JsonOptions);

            Assert.NotNull(created);
            Assert.Equal(boundaryRate, created.TaxRate);
        }
    }

    [Fact]
    public async Task CreateProduct_WithSubPercentTaxRate_PersistsExactly()
    {
        // product-tax-rate-input-141 "Sub-percent rates are preserved exactly at the
        // supported scale": 0.5% enters as the fraction 0.005 and must survive the
        // decimal(18,4) column unrounded — the old decimal(18,2) silently stored 0.01
        // (bug-tax-rate-column-precision-silently-rounds-sub-percent-inputs).
        var request = new CreateProductRequest
        {
            Barcode = "TAX-SUBPERCENT",
            Name = "Sub Percent Tax Rate",
            Price = 5m,
            UnitType = "Unit",
            TaxRate = 0.005m,
            CategoryId = _seededCategoryId
        };

        var response = await _managerClient.PostAsJsonAsync("/api/products", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var created = JsonSerializer.Deserialize<ProductDetailDto>(content, JsonOptions);

        Assert.NotNull(created);
        Assert.Equal(0.005m, created.TaxRate);

        // Round-trip: storage returns the fraction the client sent, not a rounded one.
        var fetched = await _managerClient.GetAsync($"/api/products/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);

        var fetchedContent = await fetched.Content.ReadAsStringAsync();
        var stored = JsonSerializer.Deserialize<ProductDetailDto>(fetchedContent, JsonOptions);
        Assert.Equal(0.005m, stored!.TaxRate);
    }

    [Fact]
    public async Task CreateProduct_WithFractionBeyondSupportedScale_Returns400BadRequest()
    {
        // product-tax-rate-input-141 "API rejects fractions beyond the stored scale":
        // 0.00005 cannot survive the decimal(18,4) column without rounding, so the API
        // refuses it instead of silently persisting 0.0001 (or 0.00).
        var request = new CreateProductRequest
        {
            Barcode = "TAX-SCALE-BARCODE",
            Name = "Beyond Scale Tax Rate",
            Price = 50m,
            UnitType = "Unit",
            TaxRate = 0.00005m,
            CategoryId = _seededCategoryId
        };

        var response = await _managerClient.PostAsJsonAsync("/api/products", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("Tax rate", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("decimal places", content, StringComparison.OrdinalIgnoreCase);

        // product-tax-rate-input-141 "API rejects fractions beyond the stored scale":
        // the finer-than-scale value is refused before persistence, so the product
        // never lands in the catalog.
        Assert.DoesNotContain(await ListProductBarcodesAsync(), b => b == request.Barcode);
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

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Generates a JWT test token for the given role.
    /// Uses the same secret/issuer/audience as the test config above.
    /// </summary>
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

    private async Task SeedTestDataAsync()
    {
        await new TestDataBuilder()
            .WithStore(_seededStoreId, "Products Test Store", "123 Test Ave", "products-test")
            .WithUser(_seededCashierUserId, "cashier", "Test123!", "Test Cashier", UserRole.Cashier, _seededStoreId)
            .WithUser(_seededManagerUserId, "manager", "Manager123!", "Test Manager", UserRole.Manager, _seededStoreId)
            .WithCategory(_seededCategoryId, "Test Category")
            .WithProduct(_seededProduct1Id, KnownBarcode, "Test Product One", UnitType.Unit, 0.10m, _seededCategoryId, ownerStoreId: _seededStoreId)
            .WithProduct(_seededProduct2Id, KnownBarcode2, "Test Product Two", UnitType.Unit, 0.10m, _seededCategoryId, ownerStoreId: _seededStoreId)
            .WithStoreProduct(_seededStoreId, _seededProduct1Id)
            .WithStoreProduct(_seededStoreId, _seededProduct2Id)
            .SaveAsync(_fixture.ConnectionString);
    }
}
