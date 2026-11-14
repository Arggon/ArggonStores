using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// API half of the product-images feature: product create/update persists an ordered set of
/// 1..8 validated images (JPEG/PNG/WebP only, signature-detected), the bytes endpoint serves
/// them anonymously and immutably, and the staff/storefront product responses carry the same
/// ordered set with the first image primary.
/// </summary>
public class ProductImagesTests
    : IClassFixture<PostgreSqlDatabaseFixture<ProductImagesTests>>, IAsyncLifetime
{
    private const string PngContentType = ProductImageRules.PngContentType;
    private const string JpegContentType = ProductImageRules.JpegContentType;
    private const string WebpContentType = ProductImageRules.WebPContentType;
    private const string StoreSubdomain = "productimages-store";
    private const string ImageUrlPrefix = "/api/product-images/";

    private static readonly Guid StoreId = Guid.Parse("e1000000-0000-0000-0000-000000000001");
    private static readonly Guid CategoryId = Guid.Parse("e1000000-0000-0000-0000-000000000002");
    private static readonly Guid ManagerUserId = Guid.Parse("e1000000-0000-0000-0000-000000000003");
    private static readonly Guid CashierUserId = Guid.Parse("e1000000-0000-0000-0000-000000000004");
    private static readonly Guid StorefrontProductId = Guid.Parse("e1000000-0000-0000-0000-000000000005");
    private static readonly Guid StorefrontPrimaryImageId = Guid.Parse("e1000000-0000-0000-0000-000000000006");
    private static readonly Guid StorefrontSecondaryImageId = Guid.Parse("e1000000-0000-0000-0000-000000000007");

    // Signature-valid payloads with distinct tails: the API detects the type from the file
    // signature and must store/serve these exact bytes (no transcoding).
    private static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x11, 0x22, 0x33, 0x44];
    private static readonly byte[] JpegBytes = [0xFF, 0xD8, 0xFF, 0xE0, 0x55, 0x66, 0x77];
    private static readonly byte[] WebpBytes =
        [.. "RIFF"u8, 0x24, 0x00, 0x00, 0x00, .. "WEBP"u8, 0x56, 0x50, 0x38, 0x99, 0x88];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly PostgreSqlDatabaseFixture<ProductImagesTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _managerClient = null!;
    private HttpClient _cashierClient = null!;
    private HttpClient _anonymousClient = null!;

    public ProductImagesTests(PostgreSqlDatabaseFixture<ProductImagesTests> fixture)
    {
        _fixture = fixture;
        // Product browsing tests fetch several image bytes per test; raise the anonymous
        // public-read budget so a 429 can never mask a mapping/serving assertion.
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString, new Dictionary<string, string?>
        {
            ["RateLimiting:PublicRead:PermitLimit"] = "10000",
            ["RateLimiting:PublicRead:WindowSeconds"] = "60",
        }));
    }

    public async Task InitializeAsync()
    {
        _managerClient = _factory.CreateClient();
        _managerClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        _cashierClient = _factory.CreateClient();
        _cashierClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        _anonymousClient = _factory.CreateClient();
        _anonymousClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await SeedAsync();

        _managerClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(ManagerUserId, "Manager", StoreId));
        _cashierClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(CashierUserId, "Cashier", StoreId));
    }

    public async Task DisposeAsync()
    {
        _managerClient.Dispose();
        _cashierClient.Dispose();
        _anonymousClient.Dispose();
    }

    // ── Create ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CreateProduct_WithOneImage_ReturnsItAndServesExactBytesAnonymously()
    {
        var created = await CreateProductWithImagesAsync("IMG-CREATE-ONE", NewImage(PngBytes, PngContentType));

        var image = Assert.Single(created.Images);
        Assert.NotEqual(Guid.Empty, image.Id);
        Assert.Equal($"{ImageUrlPrefix}{image.Id}", image.Url);
        Assert.True(image.IsPrimary);
        Assert.Equal(0, image.SortOrder);

        var response = await _anonymousClient.GetAsync(image.Url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PngContentType, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(PngBytes, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.True(response.Headers.CacheControl?.Public);
        Assert.True(response.Headers.CacheControl?.MaxAge >= TimeSpan.FromDays(364));
    }

    [Fact]
    public async Task CreateProduct_WithoutImages_ReturnsEmptyImageList()
    {
        var created = await CreateProductWithImagesAsync("IMG-CREATE-NONE");

        Assert.Empty(created.Images);
    }

    [Fact]
    public async Task CreateProduct_WithEightImages_AcceptsTheOrderedSet()
    {
        var images = Enumerable.Range(0, ProductImageRules.MaxImagesPerProduct)
            .Select(index => NewImage(index % 2 == 0 ? PngBytes : JpegBytes, index % 2 == 0 ? PngContentType : JpegContentType))
            .ToArray();

        var created = await CreateProductWithImagesAsync("IMG-CREATE-EIGHT", images);

        Assert.Equal(ProductImageRules.MaxImagesPerProduct, created.Images.Count);
        Assert.Equal(
            Enumerable.Range(0, ProductImageRules.MaxImagesPerProduct).ToList(),
            created.Images.Select(image => image.SortOrder).ToList());
        Assert.Single(created.Images, image => image.IsPrimary);
        Assert.True(created.Images[0].IsPrimary);

        // The set survives a read-back (batched read path), in the same order.
        var fetched = await GetProductAsync(created.Id);
        Assert.Equal(created.Images.Select(image => image.Id), fetched.Images.Select(image => image.Id));
    }

    [Fact]
    public async Task CreateProduct_WithNineImages_Returns400AndPersistsNothing()
    {
        const string barcode = "IMG-CREATE-NINE";
        var images = Enumerable.Range(0, ProductImageRules.MaxImagesPerProduct + 1)
            .Select(_ => NewImage(PngBytes, PngContentType))
            .ToArray();

        var response = await _managerClient.PostAsJsonAsync("/api/products", NewProductRequest(barcode, images));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("at most 8 images", await response.Content.ReadAsStringAsync());
        Assert.Equal(0, (await SearchProductsAsync(barcode)).TotalCount);
    }

    [Fact]
    public async Task CreateProduct_WithInvalidBase64_Returns400()
    {
        var image = new ProductImageInputDto
        {
            ContentType = PngContentType,
            DataBase64 = "definitely not base64 !!!"
        };

        var response = await _managerClient.PostAsJsonAsync(
            "/api/products",
            NewProductRequest("IMG-CREATE-BAD-BASE64", image));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("base64", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CreateProduct_WithNonImageData_Returns400()
    {
        var image = NewImage(Encoding.UTF8.GetBytes("this is not an image"), PngContentType);

        var response = await _managerClient.PostAsJsonAsync(
            "/api/products",
            NewProductRequest("IMG-CREATE-NOT-IMAGE", image));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("supported image", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CreateProduct_WithOversizedImage_Returns400()
    {
        // 2 MiB + 1 byte decoded: one byte past the shared per-image ceiling.
        var oversized = new byte[ProductImageRules.MaxImageBytes + 1];
        PngBytes.CopyTo(oversized, 0);
        var image = NewImage(oversized, PngContentType);

        var response = await _managerClient.PostAsJsonAsync(
            "/api/products",
            NewProductRequest("IMG-CREATE-OVERSIZED", image));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("2 MiB", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CreateProduct_WithDeclaredContentTypeMismatch_Returns400()
    {
        // PNG bytes declared as JPEG: the signature wins and the mismatch is refused.
        var image = NewImage(PngBytes, JpegContentType);

        var response = await _managerClient.PostAsJsonAsync(
            "/api/products",
            NewProductRequest("IMG-CREATE-MISMATCH", image));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("does not match", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CreateProduct_WithSvg_Returns400()
    {
        var svg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>");
        var image = NewImage(svg, "image/svg+xml");

        var response = await _managerClient.PostAsJsonAsync(
            "/api/products",
            NewProductRequest("IMG-CREATE-SVG", image));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateProduct_WithExistingImageId_Returns400()
    {
        var image = new ProductImageInputDto { Id = Guid.NewGuid() };

        var response = await _managerClient.PostAsJsonAsync(
            "/api/products",
            NewProductRequest("IMG-CREATE-WITH-ID", image));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("cannot reference existing images", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CreateProduct_WithCashierToken_Returns403Forbidden()
    {
        var request = NewProductRequest("IMG-CREATE-CASHIER", NewImage(PngBytes, PngContentType));

        var response = await _cashierClient.PostAsJsonAsync("/api/products", request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // ── Update: ordered replace ───────────────────────────────────────────────

    [Fact]
    public async Task UpdateProduct_KeepsRemovesReordersAndAddsImages()
    {
        var created = await CreateProductWithImagesAsync(
            "IMG-UPDATE-REPLACE",
            NewImage(PngBytes, PngContentType),
            NewImage(JpegBytes, JpegContentType),
            NewImage(WebpBytes, WebpContentType));

        var png = created.Images[0];
        var jpeg = created.Images[1];
        var webp = created.Images[2];

        var response = await PutImagesAsync(created.Id,
        [
            new ProductImageInputDto { Id = jpeg.Id },
            new ProductImageInputDto { Id = png.Id },
            NewImage(PngBytes, PngContentType),
        ]);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<ProductDetailDto>(JsonOptions))!;

        Assert.Equal(3, updated.Images.Count);
        Assert.Equal(jpeg.Id, updated.Images[0].Id);
        Assert.Equal(png.Id, updated.Images[1].Id);
        Assert.NotEqual(png.Id, updated.Images[2].Id);
        Assert.Equal(new[] { 0, 1, 2 }, updated.Images.Select(image => image.SortOrder).ToList());
        Assert.True(updated.Images[0].IsPrimary);
        Assert.False(updated.Images[1].IsPrimary);

        // Kept images keep their exact bytes; the removed image id is gone (404).
        Assert.Equal(JpegBytes, await GetImageBytesAsync(jpeg.Url));
        Assert.Equal(PngBytes, await GetImageBytesAsync(png.Url));
        Assert.Equal(HttpStatusCode.NotFound, (await _anonymousClient.GetAsync(webp.Url)).StatusCode);
    }

    [Fact]
    public async Task UpdateProduct_WithNullImages_LeavesCurrentImagesUntouched()
    {
        var created = await CreateProductWithImagesAsync(
            "IMG-UPDATE-NULL",
            NewImage(PngBytes, PngContentType),
            NewImage(JpegBytes, JpegContentType));
        var before = created.Images.Select(image => image.Id).ToList();

        var response = await PutImagesAsync(created.Id, images: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<ProductDetailDto>(JsonOptions))!;
        Assert.Equal(before, updated.Images.Select(image => image.Id).ToList());

        // Still served afterwards.
        Assert.Equal(PngBytes, await GetImageBytesAsync(updated.Images[0].Url));
    }

    [Fact]
    public async Task UpdateProduct_WithEmptyImageList_ClearsAllImages()
    {
        var created = await CreateProductWithImagesAsync(
            "IMG-UPDATE-CLEAR",
            NewImage(PngBytes, PngContentType),
            NewImage(JpegBytes, JpegContentType));
        var cleared = created.Images[0];

        var response = await PutImagesAsync(created.Id, []);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<ProductDetailDto>(JsonOptions))!;
        Assert.Empty(updated.Images);
        Assert.Empty((await GetProductAsync(created.Id)).Images);
        Assert.Equal(HttpStatusCode.NotFound, (await _anonymousClient.GetAsync(cleared.Url)).StatusCode);
    }

    [Fact]
    public async Task UpdateProduct_WithUnknownImageId_Returns400AndPersistsNothing()
    {
        var created = await CreateProductWithImagesAsync("IMG-UPDATE-UNKNOWN", NewImage(PngBytes, PngContentType));

        var response = await PutImagesAsync(created.Id, [new ProductImageInputDto { Id = Guid.NewGuid() }]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("does not belong", await response.Content.ReadAsStringAsync());

        var stored = await GetProductAsync(created.Id);
        Assert.Equal(created.Images.Select(image => image.Id), stored.Images.Select(image => image.Id));
    }

    [Fact]
    public async Task UpdateProduct_WithAnotherProductsImageId_Returns400()
    {
        var productA = await CreateProductWithImagesAsync("IMG-UPDATE-OWNER-A", NewImage(PngBytes, PngContentType));
        var productB = await CreateProductWithImagesAsync("IMG-UPDATE-OWNER-B", NewImage(JpegBytes, JpegContentType));

        var foreignImageId = productA.Images[0].Id;
        var response = await PutImagesAsync(productB.Id, [new ProductImageInputDto { Id = foreignImageId }]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var stored = await GetProductAsync(productB.Id);
        var storedImage = Assert.Single(stored.Images);
        Assert.Equal(productB.Images[0].Id, storedImage.Id);
    }

    [Fact]
    public async Task UpdateProduct_WithDuplicateImageIds_Returns400()
    {
        var created = await CreateProductWithImagesAsync(
            "IMG-UPDATE-DUPLICATE",
            NewImage(PngBytes, PngContentType),
            NewImage(JpegBytes, JpegContentType));
        var duplicatedId = created.Images[0].Id;

        var response = await PutImagesAsync(created.Id,
        [
            new ProductImageInputDto { Id = duplicatedId },
            new ProductImageInputDto { Id = duplicatedId },
        ]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("more than once", await response.Content.ReadAsStringAsync());
    }

    // ── Serving ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetImage_WithUnknownId_Returns404()
    {
        var response = await _anonymousClient.GetAsync($"{ImageUrlPrefix}{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ── Staff read paths ──────────────────────────────────────────────────────

    [Fact]
    public async Task StaffProductListAndBarcodeLookup_IncludeImages()
    {
        var created = await CreateProductWithImagesAsync(
            "IMG-READ-STAFF",
            NewImage(PngBytes, PngContentType),
            NewImage(JpegBytes, JpegContentType));

        var list = await SearchProductsAsync("IMG-READ-STAFF");
        var listed = Assert.Single(list.Items);
        Assert.Equal(created.Images.Select(image => image.Id), listed.Images.Select(image => image.Id));
        Assert.True(listed.Images[0].IsPrimary);

        var byBarcodeResponse = await _managerClient.GetAsync("/api/products/barcode/IMG-READ-STAFF");
        Assert.Equal(HttpStatusCode.OK, byBarcodeResponse.StatusCode);
        var byBarcode = (await byBarcodeResponse.Content.ReadFromJsonAsync<ProductDto>(JsonOptions))!;
        Assert.Equal(created.Images.Select(image => image.Id), byBarcode.Images.Select(image => image.Id));
    }

    [Fact]
    public async Task ProductCatalog_DoesNotCarryImages()
    {
        var response = await _managerClient.GetAsync("/api/products/catalog?page=1&pageSize=50");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var items = document.RootElement.GetProperty("items");
        Assert.True(items.GetArrayLength() > 0);
        Assert.All(items.EnumerateArray(), item => Assert.False(item.TryGetProperty("images", out _)));
    }

    // ── Storefront read paths ─────────────────────────────────────────────────

    [Fact]
    public async Task StorefrontProductList_IncludesEachProductsPrimaryImageFirst()
    {
        var response = await _anonymousClient.GetAsync($"/api/storefront/products?subdomain={StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = (await response.Content.ReadFromJsonAsync<PaginatedResponse<StorefrontProductDto>>(JsonOptions))!;

        var product = Assert.Single(page.Items, item => item.Id == StorefrontProductId);
        Assert.Equal(2, product.Images.Count);
        Assert.Equal(StorefrontPrimaryImageId, product.Images[0].Id);
        Assert.True(product.Images[0].IsPrimary);
        Assert.Equal(StorefrontSecondaryImageId, product.Images[1].Id);
        Assert.False(product.Images[1].IsPrimary);
        Assert.Equal($"{ImageUrlPrefix}{StorefrontPrimaryImageId}", product.Images[0].Url);
    }

    [Fact]
    public async Task StorefrontProductDetail_IncludesOrderedImages()
    {
        var response = await _anonymousClient.GetAsync(
            $"/api/storefront/products/{StorefrontProductId}?subdomain={StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var product = (await response.Content.ReadFromJsonAsync<StorefrontProductDto>(JsonOptions))!;

        Assert.Equal(
            new[] { StorefrontPrimaryImageId, StorefrontSecondaryImageId },
            product.Images.Select(image => image.Id).ToList());
        Assert.Equal(new[] { 0, 1 }, product.Images.Select(image => image.SortOrder).ToList());

        // The seeded images serve the exact bytes from the anonymous endpoint.
        Assert.Equal(PngBytes, await GetImageBytesAsync(product.Images[0].Url));
        Assert.Equal(JpegBytes, await GetImageBytesAsync(product.Images[1].Url));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static ProductImageInputDto NewImage(byte[] data, string contentType) => new()
    {
        ContentType = contentType,
        DataBase64 = Convert.ToBase64String(data),
    };

    private static CreateProductRequest NewProductRequest(string barcode, params ProductImageInputDto[] images) => new()
    {
        Barcode = barcode,
        Name = $"Product {barcode}",
        Price = 5m,
        UnitType = "Unit",
        TaxRate = 0.10m,
        CategoryId = CategoryId,
        Images = images.Length == 0 ? null : [.. images],
    };

    private async Task<ProductDetailDto> CreateProductWithImagesAsync(string barcode, params ProductImageInputDto[] images)
    {
        var response = await _managerClient.PostAsJsonAsync("/api/products", NewProductRequest(barcode, images));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<ProductDetailDto>(JsonOptions);
        Assert.NotNull(created);
        return created;
    }

    private async Task<ProductDetailDto> GetProductAsync(Guid productId)
    {
        var response = await _managerClient.GetAsync($"/api/products/{productId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProductDetailDto>(JsonOptions))!;
    }

    /// <summary>
    /// Sends an update carrying the given ordered image set (null = leave untouched) while
    /// keeping every other product field valid.
    /// </summary>
    private async Task<HttpResponseMessage> PutImagesAsync(Guid productId, List<ProductImageInputDto>? images)
    {
        var product = await GetProductAsync(productId);
        var request = new UpdateProductRequest
        {
            Barcode = product.Barcode,
            Name = product.Name,
            Description = product.Description,
            Price = product.Price > 0 ? product.Price : 5m,
            UnitType = product.UnitType,
            TaxRate = product.TaxRate,
            CategoryId = product.CategoryId,
            Images = images,
        };

        return await _managerClient.PutAsJsonAsync($"/api/products/{productId}", request);
    }

    private async Task<PaginatedResponse<ProductDto>> SearchProductsAsync(string search)
    {
        var response = await _managerClient.GetAsync($"/api/products?search={Uri.EscapeDataString(search)}&pageSize=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaginatedResponse<ProductDto>>(JsonOptions))!;
    }

    private async Task<byte[]> GetImageBytesAsync(string url)
    {
        var response = await _anonymousClient.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync();
    }

    private async Task SeedAsync()
    {
        await new TestDataBuilder()
            .WithStore(StoreId, "Product Images Test Store", "1 Image Avenue", StoreSubdomain)
            .WithUser(ManagerUserId, "imagesmanager", "Manager123!", "Image Manager", UserRole.Manager, StoreId)
            .WithUser(CashierUserId, "imagescashier", "Test123!", "Image Cashier", UserRole.Cashier, StoreId)
            .WithCategory(CategoryId, "Image Category")
            // Active, in-stock, priceable product for the anonymous storefront read paths.
            .WithProduct(StorefrontProductId, "IMG-STOREFRONT", "Storefront Image Product", UnitType.Unit, 0.21m, CategoryId, ownerStoreId: StoreId)
            .WithStoreProduct(StoreId, StorefrontProductId)
            .WithInventory(StoreId, StorefrontProductId, stock: 5m)
            .WithPrice(StoreId, StorefrontProductId, price: 9.99m)
            .WithProductImage(StorefrontPrimaryImageId, StorefrontProductId, PngBytes, PngContentType, sortOrder: 0)
            .WithProductImage(StorefrontSecondaryImageId, StorefrontProductId, JpegBytes, JpegContentType, sortOrder: 1)
            .SaveAsync(_fixture.ConnectionString);
    }

    /// <summary>
    /// Generates a staff JWT with the same secret/issuer/audience as the test host config.
    /// </summary>
    private static string GenerateTestToken(Guid userId, string role, Guid? storeId = null)
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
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

        var token = new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: "ArggonStores",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
