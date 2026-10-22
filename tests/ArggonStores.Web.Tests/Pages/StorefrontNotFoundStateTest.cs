using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

// OpenSpec storefront-public-read-hardening, task group 4 (design D4): after the
// uniform unknown-store contract, a 404 from the products or categories call means
// the subdomain does not resolve to an active store. The page must then render the
// same "Tienda no encontrada" EmptyState as StoreDetail.razor instead of an empty
// product grid that reads as a store without products; a valid store keeps the
// catalog + chips behavior, and transient (non-404) failures render the recoverable
// load-error state (message + retry, task-storefront-queryresult-blank-grid).
//
// Contract under test: QueryCacheService never re-throws past its retry loop —
// a failed fetch surfaces as QueryResult{IsError=true, StatusCode=<last HTTP
// status>}. Tests 1/2/4 therefore mock IStorefrontService at that real result
// contract; the production-path test wires the REAL StorefrontService + REAL
// QueryCacheService with only IApiClient mocked throwing, proving the status
// survives the retry loop end to end.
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

    // Failed catalog fetch at the real service contract: IsError + the last HTTP
    // status (what QueryCacheService produces after its retries are exhausted).
    private void SetupProductsError(int statusCode) =>
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                null, false, true, "Store not found.", false, 0, statusCode));

    // Task 4.2 (a): a products 404 (uniform unknown-store contract) must render the
    // not-found empty state — no product grid, no chips, no pager, no zero-count
    // message, and not the transient-failure error either.
    [Fact]
    public void ProductsResult404_RendersNotFoundEmptyState_WithoutGridChipsPagerOrError()
    {
        SetupProductsError(404);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Tienda no encontrada", cut!.Markup));

        // The same EmptyState presentation StoreDetail.razor uses (design D4).
        Assert.Contains("Tienda no encontrada", cut.Markup);
        Assert.Contains("La tienda que buscás no existe o no está disponible.", cut.Markup);

        // "SHALL NOT render an empty product grid as if the store simply had no products".
        Assert.Empty(cut.FindAll("article"));
        Assert.DoesNotContain("Mostrando todos los productos", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid^='category-chip-']"));
        Assert.Empty(cut.FindAll("nav[data-testid='storefront-pagination']"));

        // The 404 maps to not-found, not to the generic load error.
        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);
    }

    // Spec scenario triggers on "the products or categories request": a categories
    // 404 is the same store-resolution failure and must flip the same state, even
    // when a (cached) products response still returns data.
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

    // Task 4.2 (b): a valid store keeps today's behavior — catalog grid and
    // category chips render, and no not-found state appears.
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

    // Only 404 maps to the not-found state: a transient catalog failure (e.g. a 500
    // after the client's retries) renders the recoverable error state — explicit
    // message + "Reintentar" (task-storefront-queryresult-blank-grid) — never the
    // not-found state and never the zero-result empty state. Chips stay, so the
    // page remains usable.
    [Fact]
    public void ProductsResult500_RendersRecoverableErrorState_NotNotFoundOrEmptyState()
    {
        SetupProductsError(500);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() =>
            Assert.NotNull(cut!.Find("[data-testid='storefront-retry-products']")));

        // The recoverable error state: explicit copy + retry affordance.
        Assert.Contains("No se pudieron cargar los productos", cut.Markup);
        Assert.Contains("Reintentar", cut.Markup);

        // Not the not-found state — a transient 500 is not an unknown store.
        Assert.DoesNotContain("Tienda no encontrada", cut.Markup);
        Assert.DoesNotContain("Tienda no encontrada", cut.Markup);
        // Zero-result empty state gate (bug-storefront-zero-result-search-no-message):
        // a failed load must never claim the store has no products — the empty
        // state's !ProductsLoadFailed gate stays, and the error state replaces the
        // old degraded blank rendering.
        Assert.DoesNotContain("No hay productos disponibles", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='storefront-clear-search']"));
        // The page itself is still usable: the category chips area remains.
        Assert.NotNull(cut.Find("button[data-testid='category-chip-all']"));
    }

    // The retry affordance re-runs LoadProducts: after a failed load renders the
    // error state, a successful re-fetch restores the grid, clears the error state,
    // and hits the products endpoint again (task-storefront-queryresult-blank-grid).
    [Fact]
    public void ProductsErrorState_RetryButton_ReloadsProductsAndRestoresGrid()
    {
        SetupProductsError(500);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() =>
            Assert.NotNull(cut!.Find("[data-testid='storefront-retry-products']")));

        // The next load succeeds — the failed result was never cached (the query
        // cache only caches successes), so the retry genuinely re-fetches.
        SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));
        cut.Find("[data-testid='storefront-retry-products']").Click();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));
        Assert.Empty(cut.FindAll("[data-testid='storefront-retry-products']"));
        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);

        // The retry went through LoadProducts: exactly one more products request.
        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    // Production path: only IApiClient is mocked to throw ApiException(404); the
    // REAL StorefrontService and REAL QueryCacheService (IMemoryCache as in the app
    // registration) run the request through ExecuteWithRetryAsync, which must carry
    // the status into QueryResult{IsError, StatusCode=404} so the page renders the
    // not-found state — proving the result-path contract end to end.
    // task-issue-8: 404 is a deterministic 4xx, so it is NOT retried — the first
    // failure surfaces immediately (1 call, no 1s/2s backoff), and the same applies
    // when products AND categories both 404 (issue #8 gap scenario).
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
        // No backoff waits: a deterministic 404 short-circuits the retry loop.
        cut.WaitForAssertion(() => Assert.Contains("Tienda no encontrada", cut!.Markup), TimeSpan.FromSeconds(5));

        Assert.Contains("Tienda no encontrada", cut.Markup);
        Assert.Empty(cut.FindAll("article"));
        Assert.DoesNotContain("Mostrando todos los productos", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid^='category-chip-']"));
        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);

        // Exactly ONE attempt: the deterministic 404 was not retried and the
        // status still reached the page — the failure was never re-thrown.
        apiClient.Verify(
            c => c.PublicGetAsync<PaginatedResponse<StorefrontProductDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // task-issue-8 acceptance gap: products AND categories both 404 — the unknown-
    // store contract fires from both requests and the not-found state must render,
    // with neither request retried.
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

        // Both deterministic 404s surfaced on the first attempt — no retries.
        apiClient.Verify(
            c => c.PublicGetAsync<PaginatedResponse<StorefrontProductDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);
        apiClient.Verify(
            c => c.PublicGetAsync<List<StorefrontCategoryDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
