using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class StorefrontNotFoundStateTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IMarketplaceClientService> _marketplaceService;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<IStorefrontCartState> _cartState;

    public StorefrontNotFoundStateTest()
    {
        _marketplaceService = new Mock<IMarketplaceClientService>();
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(
                new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain },
                false, false, null, false));

        _storefrontService = new Mock<IStorefrontService>();
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(
                new List<StorefrontCategoryDto>(), false, false, null, false));

        _cartState = new Mock<IStorefrontCartState>();
        _cartState.Setup(c => c.Items).Returns(new List<CartItem>().AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.GetSubTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTaxTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTotal()).Returns(0m);

        this.RegisterStorefrontServices(_marketplaceService.Object, _storefrontService.Object, _cartState.Object);
    }

    private void SetupProducts(params StorefrontProductDto[] products)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = products.ToList().AsReadOnly(),
                    TotalCount = products.Length,
                    PageSize = 24,
                },
                false, false, null, false));
    }

    private void SetupCategories(params StorefrontCategoryDto[] categories)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(
                categories.ToList(), false, false, null, false));
    }

    private void SetupProductsError(int statusCode) =>
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                null, false, true, "Store not found.", false, 0, statusCode));

    [Fact]
    public void ProductsResult404_RendersNotFoundEmptyState_WithoutGridChipsPagerOrError()
    {
        SetupProductsError(404);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Tienda no encontrada", cut!.Markup));

        Assert.Contains("Tienda no encontrada", cut.Markup);
        Assert.Contains("La tienda que buscás no existe o no está disponible.", cut.Markup);

        Assert.Empty(cut.FindAll("article"));
        Assert.DoesNotContain("Mostrando todos los productos", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid^='category-chip-']"));
        Assert.Empty(cut.FindAll("nav[data-testid='storefront-pagination']"));

        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);
    }

    [Fact]
    public void CategoriesResult404_RendersNotFoundEmptyState_EvenWhenProductsReturnData()
    {
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(
                null, false, true, "Store not found.", false, 0, 404));
        SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Tienda no encontrada", cut!.Markup));

        Assert.Contains("Tienda no encontrada", cut.Markup);
        Assert.Empty(cut.FindAll("article"));
        Assert.DoesNotContain("Manzanas", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid^='category-chip-']"));
        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);
    }

    [Fact]
    public void ValidStore_RendersChipsAndGrid_AsToday()
    {
        var frutas = StorefrontTestFixtures.MakeCategory(name: "Frutas");
        SetupCategories(frutas);
        SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        Assert.NotNull(cut.Find("button[data-testid='category-chip-all']"));
        Assert.NotNull(cut.Find($"button[data-testid='category-chip-{frutas.Id}']"));
        Assert.Single(cut.FindAll("article"));
        Assert.DoesNotContain("Tienda no encontrada", cut.Markup);
    }

    [Fact]
    public void ProductsResult500_RendersRecoverableErrorState_NotNotFoundOrEmptyState()
    {
        SetupProductsError(500);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() =>
            Assert.NotNull(cut!.Find("[data-testid='storefront-retry-products']")));

        Assert.Contains("No se pudieron cargar los productos", cut.Markup);
        Assert.Contains("Reintentar", cut.Markup);

        Assert.DoesNotContain("Tienda no encontrada", cut.Markup);
        Assert.DoesNotContain("Tienda no encontrada", cut.Markup);
        Assert.DoesNotContain("No hay productos disponibles", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='storefront-clear-search']"));
        Assert.NotNull(cut.Find("button[data-testid='category-chip-all']"));
    }

    [Fact]
    public void ProductsLoadException_ErrorIsAnnounced_ListLiveRegionStaysPolite()
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("catálogo no disponible"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='storefront-catalog-error']")));

        var error = cut.Find("[data-testid='storefront-catalog-error']");
        Assert.Equal("alert", error.GetAttribute("role"));
        Assert.Contains("No se pudieron cargar los productos", error.TextContent);

        var liveRegion = cut.Find("[data-testid='product-list-live-region']");
        Assert.Equal("polite", liveRegion.GetAttribute("aria-live"));
        Assert.Equal("true", liveRegion.GetAttribute("aria-atomic"));
    }

    [Fact]
    public void ProductsErrorState_RetryButton_ReloadsProductsAndRestoresGrid()
    {
        SetupProductsError(500);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() =>
            Assert.NotNull(cut!.Find("[data-testid='storefront-retry-products']")));

        SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));
        cut.Find("[data-testid='storefront-retry-products']").Click();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));
        Assert.Empty(cut.FindAll("[data-testid='storefront-retry-products']"));
        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);

        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public void Products404_ThroughRealQueryCachePipeline_RendersNotFoundEmptyState()
    {
        var apiClient = new Mock<IApiClient>();
        apiClient
            .Setup(c => c.PublicGetAsync<PaginatedResponse<StorefrontProductDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(404, "Store not found.", "Not Found"));
        apiClient
            .Setup(c => c.PublicGetAsync<List<StorefrontCategoryDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StorefrontCategoryDto>());

        Services.AddSingleton<IStorefrontService>(new StorefrontService(
            apiClient.Object,
            new QueryCacheService(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance)));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Tienda no encontrada", cut!.Markup), TimeSpan.FromSeconds(5));

        Assert.Contains("Tienda no encontrada", cut.Markup);
        Assert.Empty(cut.FindAll("article"));
        Assert.DoesNotContain("Mostrando todos los productos", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid^='category-chip-']"));
        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);

        apiClient.Verify(
            c => c.PublicGetAsync<PaginatedResponse<StorefrontProductDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void ProductsAndCategoriesBoth404_RendersNotFoundEmptyState_WithSingleAttemptEach()
    {
        var apiClient = new Mock<IApiClient>();
        apiClient
            .Setup(c => c.PublicGetAsync<PaginatedResponse<StorefrontProductDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(404, "Store not found.", "Not Found"));
        apiClient
            .Setup(c => c.PublicGetAsync<List<StorefrontCategoryDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(404, "Store not found.", "Not Found"));

        Services.AddSingleton<IStorefrontService>(new StorefrontService(
            apiClient.Object,
            new QueryCacheService(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance)));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Tienda no encontrada", cut!.Markup), TimeSpan.FromSeconds(5));

        Assert.Contains("Tienda no encontrada", cut.Markup);
        Assert.Empty(cut.FindAll("article"));
        Assert.Empty(cut.FindAll("[data-testid^='category-chip-']"));

        apiClient.Verify(
            c => c.PublicGetAsync<PaginatedResponse<StorefrontProductDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);
        apiClient.Verify(
            c => c.PublicGetAsync<List<StorefrontCategoryDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
