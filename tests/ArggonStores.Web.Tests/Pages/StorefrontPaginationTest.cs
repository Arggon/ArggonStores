using AngleSharp.Dom;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

// OpenSpec add-storefront-catalog-pagination, task groups 5.1/5.2: pagination UI
// behavior plus request staleness/cancellation semantics of the Storefront page.
// All async gating uses TaskCompletionSource — no real timing races.
public class StorefrontPaginationTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IMarketplaceClientService> _marketplaceService;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<IStorefrontCartState> _cartState;

    public StorefrontPaginationTest()
    {
        // Storefront (task-issue-56) resolves the search-debounce clock from DI.
        Services.AddSingleton(TimeProvider.System);

        JSInterop.Mode = JSRuntimeMode.Loose;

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

        Services.AddSingleton(_marketplaceService.Object);
        Services.AddSingleton(_storefrontService.Object);
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton<ICustomerSessionState>(Mock.Of<ICustomerSessionState>());
        Services.AddSingleton<IAddressService>(Mock.Of<IAddressService>());
        Services.AddSingleton(Mock.Of<IToastService>());
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
    }

    private static StorefrontProductDto MakeProduct(string name)
    {
        return new StorefrontProductDto
        {
            Id = Guid.NewGuid(),
            Name = name,
            Barcode = "123456",
            Price = 2.5m,
            TaxRate = 0.13m,
            UnitType = "Unit",
            CategoryName = "Frutas",
            InStock = true,
            AvailableStock = 50,
        };
    }

    private void SetupPagedProducts(int totalPages, params StorefrontProductDto[] items)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = items.ToList().AsReadOnly(),
                    PageSize = 24,
                    TotalCount = totalPages * 24,
                },
                false, false, null, false));
    }

    // The setup above but only while the requested page matches `page` — lets a test
    // give page 1 and page 2 different (possibly delayed) responses.
    private void SetupPagedProductsForPage(int page, int totalPages, params StorefrontProductDto[] items)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.Is<int>(p => p == page), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = items.ToList().AsReadOnly(),
                    PageSize = 24,
                    TotalCount = totalPages * 24,
                },
                false, false, null, false));
    }

    private void SetupDelayedProductsForPage(int page, TaskCompletionSource gate, int totalPages, params StorefrontProductDto[] items)
        => SetupDelayedProductsForPage(page, gate, () => null!, totalPages, items);

    private void SetupDelayedProductsForPage(int page, TaskCompletionSource gate, Func<Exception> exceptionFactory, int totalPages, params StorefrontProductDto[] items)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.Is<int>(p => p == page), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .Returns(new Func<string?, string?, int, int, Guid?, CancellationToken, Task<QueryResult<PaginatedResponse<StorefrontProductDto>>>>(
                async (_, _, _, _, _, _) =>
                {
                    await gate.Task;
                    if (exceptionFactory() is { } ex)
                    {
                        throw ex;
                    }

                    return new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                        new PaginatedResponse<StorefrontProductDto>
                        {
                            Items = items.ToList().AsReadOnly(),
                            PageSize = 24,
                            TotalCount = totalPages * 24,
                        },
                        false, false, null, false);
                }));
    }

    private void VerifyProductsCalledWithPage(int page, Times times) =>
        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string>(), page, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            times);

    // Task 4.3: LocationChanged is driven through the test NavigationManager,
    // exactly as StorefrontPaymentReturnTest drives its SPA navigations.
    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private IElement PaginationNav() => cut!.Find("nav[data-testid='storefront-pagination']");

    private IRenderedComponent<Storefront>? cut;

    private (IElement anterior, IElement siguiente) PagerButtons()
    {
        var buttons = PaginationNav().QuerySelectorAll("button").ToList();
        return (buttons[0], buttons[^1]);
    }

    // ---- Task 5.1: pagination rendering, navigation, bounds, loading state ----

    [Fact]
    public void Pagination_Hidden_WhenSinglePage()
    {
        SetupPagedProducts(totalPages: 1, MakeProduct("Manzanas"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        Assert.Empty(cut.FindAll("nav[data-testid='storefront-pagination']"));
    }

    [Fact]
    public void Pagination_Hidden_WhenZeroPages()
    {
        SetupPagedProducts(totalPages: 0, MakeProduct("Manzanas"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        Assert.Empty(cut.FindAll("nav[data-testid='storefront-pagination']"));
    }

    [Fact]
    public void Pagination_Rendered_WhenMultiplePages_WithAriaCurrent()
    {
        SetupPagedProducts(totalPages: 3, MakeProduct("Manzanas"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var nav = PaginationNav();
        Assert.Equal("paginación", nav.GetAttribute("aria-label"));

        var counter = nav.QuerySelector("[aria-current='page']");
        Assert.NotNull(counter);
        Assert.Contains("Mostrando página 1 de 3", counter!.TextContent);
    }

    [Fact]
    public void SiguienteClick_RequestsPage2_AndUpdatesCounter()
    {
        SetupPagedProductsForPage(1, totalPages: 3, MakeProduct("Manzanas"));
        SetupPagedProductsForPage(2, totalPages: 3, MakeProduct("Plátanos Página 2"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (_, siguiente) = PagerButtons();
        siguiente.Click();

        cut.WaitForAssertion(() => Assert.Contains("Plátanos Página 2", cut!.Markup));
        VerifyProductsCalledWithPage(2, Times.Once());
        Assert.Contains("Mostrando página 2 de 3", PaginationNav().TextContent);
    }

    [Fact]
    public void AnteriorDisabled_OnFirstPage()
    {
        SetupPagedProducts(totalPages: 3, MakeProduct("Manzanas"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (anterior, siguiente) = PagerButtons();
        Assert.True(anterior.IsDisabled());
        Assert.False(siguiente.IsDisabled());
    }

    [Fact]
    public void SiguienteDisabled_OnLastPage()
    {
        SetupPagedProductsForPage(1, totalPages: 2, MakeProduct("Manzanas"));
        SetupPagedProductsForPage(2, totalPages: 2, MakeProduct("Plátanos Página 2"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (_, siguiente) = PagerButtons();
        siguiente.Click();
        cut.WaitForAssertion(() => Assert.Contains("Plátanos Página 2", cut!.Markup));

        // On the last page Siguiente is disabled (a real browser never dispatches a
        // click on it, so no request beyond the last page can be triggered).
        var (anterior, lastSiguiente) = PagerButtons();
        Assert.False(anterior.IsDisabled());
        Assert.True(lastSiguiente.IsDisabled());
    }

    [Fact]
    public void PagerButtons_DisabledAndNavAriaBusy_WhileTransitionInFlight()
    {
        var gate = new TaskCompletionSource();
        SetupPagedProductsForPage(1, totalPages: 2, MakeProduct("Manzanas"));
        SetupDelayedProductsForPage(2, gate, totalPages: 2, MakeProduct("Plátanos Página 2"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (_, siguiente) = PagerButtons();
        siguiente.Click();

        // Request is now in flight: pager buttons disabled, nav announces busy.
        cut.Render();
        var (anterior, loadingSiguiente) = PagerButtons();
        Assert.True(anterior.IsDisabled());
        Assert.True(loadingSiguiente.IsDisabled());
        Assert.Equal("true", PaginationNav().GetAttribute("aria-busy"));

        gate.SetResult();

        // The late completion updates state via the dispatcher queue; re-render on
        // each poll until the page-2 data shows up.
        cut.WaitForAssertion(() =>
        {
            cut.Render();
            Assert.Contains("Plátanos Página 2", cut.Markup);
        });
        var (doneAnterior, doneSiguiente) = PagerButtons();
        Assert.False(doneAnterior.IsDisabled());
        // Page 2 of 2: Siguiente is disabled again, now by the page bound.
        Assert.True(doneSiguiente.IsDisabled());
        Assert.Equal("false", PaginationNav().GetAttribute("aria-busy"));
    }

    // ---- Task 5.2: stale responses discarded; cancellation not surfaced as error ----
    // Spec scenario "rapid page changes": the shopper pages forward twice in quick
    // succession — the first (page-2) response is still in flight when page 3 is
    // requested, so it must be discarded when it eventually lands.

    [Fact]
    public void StalePageResponse_Discarded_GridShowsNewestPageOnly()
    {
        var page2Gate = new TaskCompletionSource();
        SetupPagedProductsForPage(1, totalPages: 3, MakeProduct("Manzanas"));
        SetupDelayedProductsForPage(2, page2Gate, totalPages: 3, MakeProduct("Viejo Producto Página 2"));
        SetupPagedProductsForPage(3, totalPages: 3, MakeProduct("Nuevo Producto Página 3"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (_, siguiente) = PagerButtons();
        siguiente.Click(); // page 2 — in flight
        siguiente.Click(); // page 3 — supersedes it

        cut.WaitForAssertion(() => Assert.Contains("Nuevo Producto Página 3", cut!.Markup));

        // The superseded page-2 response lands late; it must never reach the grid.
        page2Gate.SetResult();
        cut.WaitForAssertion(() => cut.Render());

        Assert.Contains("Nuevo Producto Página 3", cut.Markup);
        Assert.DoesNotContain("Viejo Producto Página 2", cut.Markup);
        Assert.Contains("Mostrando página 3 de 3", PaginationNav().TextContent);
    }

    [Fact]
    public void CancelledRequest_DoesNotShowProductsLoadError()
    {
        var page2Gate = new TaskCompletionSource();
        SetupPagedProductsForPage(1, totalPages: 3, MakeProduct("Manzanas"));
        SetupDelayedProductsForPage(2, page2Gate, () => new OperationCanceledException(), totalPages: 3, MakeProduct("Producto Página 2"));
        SetupPagedProductsForPage(3, totalPages: 3, MakeProduct("Producto Página 3"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (_, siguiente) = PagerButtons();
        siguiente.Click(); // page 2 — in flight, later observes cancellation
        siguiente.Click(); // page 3 — supersedes and cancels page 2

        cut.WaitForAssertion(() => Assert.Contains("Producto Página 3", cut!.Markup));

        page2Gate.SetResult();
        cut.WaitForAssertion(() => cut.Render());

        Assert.Contains("Producto Página 3", cut.Markup);
        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);
    }

    // OpenSpec update-storefront-init-parallelism-and-filter-feedback, task 4.3
    // (design D6): the back/forward entry point — LocationChanged with a URL whose
    // parsed page differs from the current one — must also discard a superseded
    // in-flight response; the sequence guard is entry-point independent.
    [Fact]
    public void StalePageResponse_Discarded_WhenLocationChangedSupersedesRequest()
    {
        var page2Gate = new TaskCompletionSource();
        SetupPagedProductsForPage(1, totalPages: 3, MakeProduct("Manzanas"));
        SetupDelayedProductsForPage(2, page2Gate, totalPages: 3, MakeProduct("Viejo Producto Página 2"));
        SetupPagedProductsForPage(3, totalPages: 3, MakeProduct("Nuevo Producto Página 3"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        // "Forward": page 2 requested, response held in flight by the gate. The
        // history push from SyncPageToUrl also raises LocationChanged, but the parsed
        // page equals the current one, so it must not trigger a second load.
        var (_, siguiente) = PagerButtons();
        siguiente.Click();
        VerifyProductsCalledWithPage(2, Times.Once());

        // "Back/forward" via the test NavigationManager (the only LocationChanged
        // that reloads): a URL whose page differs from the current one.
        Nav.NavigateTo("/?page=3", forceLoad: false);
        cut.WaitForAssertion(() => Assert.Contains("Nuevo Producto Página 3", cut!.Markup));
        VerifyProductsCalledWithPage(3, Times.Once());

        // The superseded page-2 response lands late; it must never reach the grid,
        // and neither its arrival nor its cancellation may surface as an error.
        page2Gate.SetResult();
        cut.WaitForAssertion(() => cut.Render());

        Assert.Contains("Nuevo Producto Página 3", cut.Markup);
        Assert.DoesNotContain("Viejo Producto Página 2", cut.Markup);
        Assert.Contains("Mostrando página 3 de 3", PaginationNav().TextContent);
        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);
    }
}
