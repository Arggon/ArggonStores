using ArggonStores.Shared.Products;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// API-relative product-image URL resolution (spec-product-images-147 / ADR-0014):
/// product DTOs carry <c>/api/product-images/{id}</c>, and the Blazor service layer
/// resolves every image URL against the API origin before handing the DTO to the
/// components (which never inject <see cref="IApiClient"/>). Covers every product
/// read path plus the create/update responses and all storefront reads.
/// </summary>
public class ProductImagesResolverTests
{
    private const string ApiOrigin = "https://api.arggon.test";

    private static Mock<IApiClient> ApiClient()
    {
        var api = new Mock<IApiClient>();
        api.Setup(a => a.ResolveApiUrl(It.IsAny<string>()))
            .Returns<string>(path => ApiOrigin + path);
        return api;
    }

    private static ProductService CreateProductService(Mock<IApiClient> api)
    {
        var cache = new QueryCacheService(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.StoreId).Returns((string?)null);
        var version = new Mock<IStockVersionService>();
        version.Setup(v => v.GetAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync("1");
        return new ProductService(api.Object, cache, version.Object, auth.Object, new Mock<IBroadcastChannelService>().Object);
    }

    private static StorefrontService CreateStorefrontService(Mock<IApiClient> api)
    {
        var cache = new QueryCacheService(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);
        return new StorefrontService(api.Object, cache);
    }

    private static ProductImageDto Image(string url) => new() { Id = Guid.NewGuid(), Url = url, IsPrimary = true };

    private static ProductDto ProductWithImages(string url) => new()
    {
        Id = Guid.NewGuid(),
        Name = "Manzanas",
        Images = [Image(url)],
    };

    private static ProductImageDto AssertResolved(IReadOnlyList<ProductImageDto> images)
    {
        var image = Assert.Single(images);
        Assert.StartsWith(ApiOrigin, image.Url, StringComparison.Ordinal);
        return image;
    }

    [Fact]
    public async Task GetProductsAsync_ResolvesImageUrls()
    {
        var api = ApiClient();
        api.Setup(a => a.GetAsync<PaginatedResponse<ProductDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginatedResponse<ProductDto>
            {
                Items = [ProductWithImages("/api/product-images/abc")],
                TotalCount = 1,
                Page = 1,
                PageSize = 20,
            });

        var result = await CreateProductService(api).GetProductsAsync();

        var image = AssertResolved(result.Data!.Items[0].Images);
        Assert.Equal($"{ApiOrigin}/api/product-images/abc", image.Url);
    }

    [Fact]
    public async Task GetProductByBarcodeAsync_ResolvesImageUrls()
    {
        var api = ApiClient();
        api.Setup(a => a.GetAsync<ProductDto>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ProductWithImages("/api/product-images/barcode"));

        var result = await CreateProductService(api).GetProductByBarcodeAsync("123456");

        var image = AssertResolved(result.Data!.Images);
        Assert.Equal($"{ApiOrigin}/api/product-images/barcode", image.Url);
    }

    [Fact]
    public async Task GetProductAsync_ResolvesImageUrls()
    {
        var api = ApiClient();
        api.Setup(a => a.GetAsync<ProductDto>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ProductWithImages("/api/product-images/by-id"));

        var result = await CreateProductService(api).GetProductAsync(Guid.NewGuid());

        var image = AssertResolved(result.Data!.Images);
        Assert.Equal($"{ApiOrigin}/api/product-images/by-id", image.Url);
    }

    [Fact]
    public async Task GetTopSellingAsync_ResolvesImageUrls()
    {
        var api = ApiClient();
        api.Setup(a => a.GetAsync<List<ProductDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([ProductWithImages("/api/product-images/top")]);

        var result = await CreateProductService(api).GetTopSellingAsync();

        var image = AssertResolved(result.Data![0].Images);
        Assert.Equal($"{ApiOrigin}/api/product-images/top", image.Url);
    }

    [Fact]
    public async Task CreateProductAsync_ResolvesImageUrlsOfTheResponse()
    {
        var api = ApiClient();
        api.Setup(a => a.PostAsync<ProductDetailDto>(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProductDetailDto { Id = Guid.NewGuid(), Images = [Image("/api/product-images/created")] });

        var result = await CreateProductService(api).CreateProductAsync(new CreateProductRequest());

        var image = AssertResolved(result.Images);
        Assert.Equal($"{ApiOrigin}/api/product-images/created", image.Url);
    }

    [Fact]
    public async Task UpdateProductAsync_ResolvesImageUrlsOfTheResponse()
    {
        var api = ApiClient();
        api.Setup(a => a.PutAsync<ProductDetailDto>(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProductDetailDto { Id = Guid.NewGuid(), Images = [Image("/api/product-images/updated")] });

        var result = await CreateProductService(api).UpdateProductAsync(Guid.NewGuid(), new UpdateProductRequest());

        var image = AssertResolved(result.Images);
        Assert.Equal($"{ApiOrigin}/api/product-images/updated", image.Url);
    }

    [Fact]
    public async Task ProductsWithoutImages_DoNotResolveAnything()
    {
        // Image-less products (the overwhelming majority of the catalog and every
        // existing test double) stay on the zero-copy path: ResolveApiUrl is never
        // called for them.
        var api = ApiClient();
        api.Setup(a => a.GetAsync<PaginatedResponse<ProductDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginatedResponse<ProductDto>
            {
                Items = [new ProductDto { Id = Guid.NewGuid(), Name = "Sin fotos" }],
                TotalCount = 1,
                Page = 1,
                PageSize = 20,
            });

        var result = await CreateProductService(api).GetProductsAsync();

        Assert.Empty(result.Data!.Items[0].Images);
        api.Verify(a => a.ResolveApiUrl(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task GetStorefrontProductsAsync_ResolvesImageUrls()
    {
        var api = ApiClient();
        api.Setup(a => a.PublicGetAsync<PaginatedResponse<StorefrontProductDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginatedResponse<StorefrontProductDto>
            {
                Items =
                [
                    new StorefrontProductDto
                    {
                        Id = Guid.NewGuid(),
                        Name = "Manzanas",
                        Images = [Image("/api/product-images/storefront-page")],
                    },
                ],
                TotalCount = 1,
                Page = 1,
                PageSize = 24,
            });

        var result = await CreateStorefrontService(api).GetStorefrontProductsAsync(subdomain: "mi-tienda");

        var image = AssertResolved(result.Data!.Items[0].Images);
        Assert.Equal($"{ApiOrigin}/api/product-images/storefront-page", image.Url);
    }

    [Fact]
    public async Task GetStorefrontProductAsync_ResolvesImageUrls()
    {
        var api = ApiClient();
        api.Setup(a => a.PublicGetAsync<StorefrontProductDto>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StorefrontProductDto
            {
                Id = Guid.NewGuid(),
                Name = "Manzanas",
                Images = [Image("/api/product-images/storefront-detail")],
            });

        var result = await CreateStorefrontService(api).GetStorefrontProductAsync(Guid.NewGuid(), "mi-tienda");

        var image = AssertResolved(result.Data!.Images);
        Assert.Equal($"{ApiOrigin}/api/product-images/storefront-detail", image.Url);
    }
}
