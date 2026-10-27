using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

// task-issue-7 (follow-up of #305 / PR #421 review): the two storefront routes
// (`/storefront/{subdomain}` and `/marketplace/stores/{subdomain}`) reuse the same
// component instance across same-template SPA navigations, so per-store state used to
// leak between stores (and storeNotFound could never reset). The page now detects a
// changed Subdomain in OnParametersSetAsync and runs a fresh-visit reload.
//
// The tests simulate the same-component parameter change directly (bUnit
// cut.Render with a new Subdomain parameter — the same mechanism
// MarketplaceRouteGuardTest uses), because no production links navigate between
// stores today: the invariant is enforced against the component contract, not the
// router. Mocks key their responses on the subdomain, so "renders B's data" can
// only come from a reload that actually queried store B.
public class StorefrontSubdomainChangeTest : BunitContext
{
    private const string StoreA = "tienda-alfa";
    private const string StoreB = "tienda-beta";

    private readonly Mock<IMarketplaceClientService> _marketplaceService;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<IStorefrontCartState> _cartState;

    public StorefrontSubdomainChangeTest()
    {
        _marketplaceService = new Mock<IMarketplaceClientService>();
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(StoreA, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(
                new PublicStoreDto { Id = Guid.NewGuid(), Name = "Tienda Alfa", Subdomain = StoreA },
                false, false, null, false));
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(StoreB, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(
                new PublicStoreDto { Id = Guid.NewGuid(), Name = "Tienda Beta", Subdomain = StoreB },
                false, false, null, false));

        _storefrontService = new Mock<IStorefrontService>();
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(StoreA, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(
                new List<StorefrontCategoryDto> { StorefrontTestFixtures.MakeCategory(name: "Frutas") },
                false, false, null, false));
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(StoreB, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(
                new List<StorefrontCategoryDto> { StorefrontTestFixtures.MakeCategory(name: "Verduras") },
                false, false, null, false));
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(StoreA, It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ProductsPage(StorefrontTestFixtures.MakeProduct(name: "Manzanas")));
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(StoreB, It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ProductsPage(StorefrontTestFixtures.MakeProduct(name: "Zanahorias")));

        _cartState = new Mock<IStorefrontCartState>();
        _cartState.Setup(c => c.Items).Returns(new List<CartItem>().AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.GetSubTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTaxTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTotal()).Returns(0m);

        this.RegisterStorefrontServices(_marketplaceService.Object, _storefrontService.Object, _cartState.Object);
    }

    private static QueryResult<PaginatedResponse<StorefrontProductDto>> ProductsPage(params StorefrontProductDto[] products) =>
        new(new PaginatedResponse<StorefrontProductDto>
        {
            Items = products.ToList().AsReadOnly(),
            TotalCount = products.Length,
            PageSize = 24,
        }, false, false, null, false);

    // 404 at the real result contract (QueryCacheService exhausted): IsError + the
    // last HTTP status, per the uniform unknown-store contract from #305.
    private void SetupStoreANotFound()
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(StoreA, It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                null, false, true, "Store not found.", false, 0, 404));
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(StoreA, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(
                null, false, true, "Store not found.", false, 0, 404));
    }

    private IRenderedComponent<Storefront> RenderStoreA() =>
        Render<Storefront>(p => p.Add(s => s.Subdomain, StoreA));

    // Acceptance 1: a same-component SPA navigation A → B (instance reuse) must
    // render store B's branding, categories and products — none of store A's data
    // may survive — and re-bind the cart to the new tenant.
    [Fact]
    public void SameComponentNavigation_StoreAToStoreB_RendersStoreBData()
    {
        var cut = RenderStoreA();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));
        Assert.Contains("Tienda Alfa", cut.Markup);
        Assert.Contains("Frutas", cut.Markup);

        // Same-template SPA navigation: the router reuses the instance, only the
        // Subdomain parameter changes.
        cut.Render(p => p.Add(s => s.Subdomain, StoreB));

        cut.WaitForAssertion(() => Assert.Contains("Zanahorias", cut.Markup));

        // Store B's branding, categories and products replaced store A's entirely.
        Assert.Contains("Tienda Beta", cut.Markup);
        Assert.DoesNotContain("Tienda Alfa", cut.Markup);
        Assert.DoesNotContain("Manzanas", cut.Markup);
        Assert.Contains("Verduras", cut.Markup);
        Assert.DoesNotContain("Frutas", cut.Markup);

        // The reload queried store B's catalog with the fresh-visit defaults
        // (page 1, no filters) rather than reusing the previous visit's state.
        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                StoreB, It.IsAny<string?>(), 1, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);

        // The cart was re-bound to the new tenant (SetSubdomain + InitializeAsync,
        // the documented re-initialization contract) — exactly one extra init.
        _cartState.Verify(c => c.SetSubdomain(StoreB), Times.Once);
        _cartState.Verify(c => c.InitializeAsync(), Times.Exactly(2));
    }

    // Acceptance 2: storeNotFound (from #305) is part of the reset — a navigation
    // from a not-found store to a valid one must render the catalog again, never
    // the sticky "Tienda no encontrada" state.
    [Fact]
    public void NavigationFromNotFoundStoreToValidStore_DoesNotShowNotFoundState()
    {
        SetupStoreANotFound();

        var cut = RenderStoreA();
        cut.WaitForAssertion(() => Assert.Contains("Tienda no encontrada", cut!.Markup));

        cut.Render(p => p.Add(s => s.Subdomain, StoreB));

        cut.WaitForAssertion(() => Assert.Contains("Zanahorias", cut.Markup));

        Assert.DoesNotContain("Tienda no encontrada", cut.Markup);
        Assert.DoesNotContain("Tienda no encontrada", cut.Markup);
        Assert.Contains("Tienda Beta", cut.Markup);
        Assert.NotNull(cut.Find("button[data-testid='category-chip-all']"));
        Assert.Single(cut.FindAll("article"));
    }

    // Per-store filter state (search) is part of the reset: a term typed on store A
    // must not query store B's catalog, and the search box must come back empty.
    [Fact]
    public void SubdomainChange_ResetsSearchTerm_AndLoadsStoreBWithoutFilters()
    {
        var cut = RenderStoreA();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        cut.Find("[data-testid='storefront-search']").Input("limon");

        cut.Render(p => p.Add(s => s.Subdomain, StoreB));

        cut.WaitForAssertion(() => Assert.Contains("Zanahorias", cut.Markup));

        // Store B's load ran with the reset (empty) search, never with A's term,
        // and the search input no longer carries the previous store's text.
        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                StoreB, "", 1, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
        Assert.Equal(string.Empty, cut.Find("[data-testid='storefront-search']").GetAttribute("value"));
    }

    // Payment-return coexistence (bug-issue-66 / design D3 regression guard): a
    // same-subdomain SPA navigation carrying a fresh return pair keeps processing
    // exactly as before — the subdomain-change reload must stay out of the way when
    // the subdomain did not change.
    [Fact]
    public void SameSubdomainNavigation_WithReturnParams_StillProcessesPaymentReturn()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-123");
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto { Id = orderId, OrderToken = "tok-123", PaymentStatus = "approved" },
                false, false, null, false));

        var cut = RenderStoreA();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/?orderId={orderId}&paymentStatus=approved", forceLoad: false);

        cut.WaitForAssertion(() => Assert.Contains("Estado del pedido", cut.Markup));
        _cartState.Verify(c => c.InitializeAsync(), Times.Once);
    }
}
