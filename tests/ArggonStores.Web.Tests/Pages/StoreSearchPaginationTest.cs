using AngleSharp.Dom;
using ArggonStores.Web.Pages.Marketplace;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Pages;

// OpenSpec add-shared-pagernav-component, tasks 4.1/4.2: the marketplace
// StoreSearch page hosts the shared PagerNav (data-testid store-search-pagination)
// in its products tab. All async gating uses TaskCompletionSource — no real
// timing races, mirroring StorefrontPaginationTest.
//
// Busy-state note: StoreSearch swaps its whole products branch (results grid and
// pager included) for skeletons while a search is in flight, so the pager's
// disabled/aria-busy="true" state is never observable here — the nav is
// unmounted. IsBusy is still wired to isSearchingProducts (host-owned contract,
// cf. PagerNavTests) and the in-flight test below pins that behavior end to end.
public class StoreSearchPaginationTest : BunitContext
{
    private const string SearchUri = "http://localhost/marketplace/stores?search=arroz";

    private readonly Mock<IMarketplaceClientService> _marketplaceService;

    public StoreSearchPaginationTest()
    {
        _marketplaceService = new Mock<IMarketplaceClientService>();
        _marketplaceService
            .Setup(s => s.GetPublicStoresAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StoreSummaryDto>>(new List<StoreSummaryDto>(), false, false, null, false));

        Services.AddSingleton(_marketplaceService.Object);
        Services.AddSingleton<ILogger<StoreSearch>>(NullLogger<StoreSearch>.Instance);
    }

    private static SearchResult MakeResult(string name) => new()
    {
        ProductId = Guid.NewGuid(),
        ProductName = name,
        Barcode = "7790001000018",
        Price = 1.5m,
        UnitType = "Unit",
        Stores = [new StoreProductResult
        {
            StoreId = Guid.NewGuid(),
            StoreName = "Mi Tienda",
            Subdomain = "mi-tienda",
            Stock = 10,
            Price = 1.5m,
        }],
    };

    private static QueryResult<PaginatedResponse<SearchResult>> Paged(int totalPages, SearchResult[] items) =>
        new(new PaginatedResponse<SearchResult>
        {
            Items = items.ToList().AsReadOnly(),
            PageSize = 20, // matches StoreSearch's pageSize so TotalPages computes as expected
            TotalCount = totalPages * 20,
        }, false, false, null, false);

    private void SetupPagedSearch(int totalPages, params SearchResult[] items) =>
        _marketplaceService
            .Setup(s => s.SearchMarketplaceAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Paged(totalPages, items));

    // The setup above but only while the requested page matches `page` — lets a test
    // give page 1 and page 2 different (possibly delayed) responses.
    private void SetupPagedSearchForPage(int page, int totalPages, params SearchResult[] items) =>
        _marketplaceService
            .Setup(s => s.SearchMarketplaceAsync(It.IsAny<string>(), It.Is<int>(p => p == page), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Paged(totalPages, items));

    private void SetupDelayedSearchForPage(int page, TaskCompletionSource gate, int totalPages, params SearchResult[] items) =>
        _marketplaceService
            .Setup(s => s.SearchMarketplaceAsync(It.IsAny<string>(), It.Is<int>(p => p == page), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(new Func<string, int, int, CancellationToken, Task<QueryResult<PaginatedResponse<SearchResult>>>>(
                async (_, _, _, _) =>
                {
                    await gate.Task;
                    return Paged(totalPages, items);
                }));

    private void VerifySearchCalledWithPage(int page, Times times) =>
        _marketplaceService.Verify(
            s => s.SearchMarketplaceAsync(It.IsAny<string>(), page, It.IsAny<int>(), It.IsAny<CancellationToken>()),
            times);

    // The page reads its search term from the URL query on init, exactly as a
    // shopper arriving from the marketplace search box would.
    private IRenderedComponent<StoreSearch> RenderSearchPage()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(SearchUri);
        return Render<StoreSearch>();
    }

    private IElement PaginationNav(IRenderedComponent<StoreSearch> cut) =>
        cut.Find("nav[data-testid='store-search-pagination']");

    // ---- Task 4.2: pager presence, page-change wiring, busy state ----

    [Fact]
    public void Pagination_Rendered_WhenMultiplePages_WithCounter()
    {
        SetupPagedSearch(totalPages: 3, MakeResult("Arroz Gallo"));

        var cut = RenderSearchPage();
        cut.WaitForAssertion(() => Assert.Contains("Arroz Gallo", cut!.Markup));

        var nav = PaginationNav(cut);
        Assert.Equal("paginación", nav.GetAttribute("aria-label"));
        Assert.Equal("false", nav.GetAttribute("aria-busy"));
        Assert.Contains("Mostrando página 1 de 3", nav.TextContent);
    }

    [Fact]
    public void Pagination_Hidden_WhenSinglePage()
    {
        SetupPagedSearch(totalPages: 1, MakeResult("Arroz Gallo"));

        var cut = RenderSearchPage();
        cut.WaitForAssertion(() => Assert.Contains("Arroz Gallo", cut!.Markup));

        Assert.Empty(cut.FindAll("nav[data-testid='store-search-pagination']"));
    }

    [Fact]
    public void PageChange_InFlight_PagerUnmountedWithSkeletons_ThenRestoresNotBusy()
    {
        var gate = new TaskCompletionSource();
        SetupPagedSearchForPage(1, totalPages: 2, MakeResult("Arroz Página 1"));
        SetupDelayedSearchForPage(2, gate, totalPages: 2, MakeResult("Arroz Página 2"));

        var cut = RenderSearchPage();
        cut.WaitForAssertion(() => Assert.Contains("Arroz Página 1", cut!.Markup));

        var siguiente = PaginationNav(cut).QuerySelectorAll("button").Last();
        siguiente.Click();

        // While the page-2 search is in flight the results branch — pager included —
        // is replaced by skeletons: isSearchingProducts unmounts the nav instead of
        // disabling it (unlike Storefront, which keeps results visible while loading).
        cut.Render();
        Assert.NotEmpty(cut.FindAll(".animate-shimmer"));
        Assert.Empty(cut.FindAll("nav[data-testid='store-search-pagination']"));

        gate.SetResult();

        // The late completion updates state via the dispatcher queue; re-render on
        // each poll until the page-2 data shows up.
        cut.WaitForAssertion(() =>
        {
            cut.Render();
            Assert.Contains("Arroz Página 2", cut.Markup);
        });
        VerifySearchCalledWithPage(2, Times.Once());

        var restored = PaginationNav(cut);
        Assert.Equal("false", restored.GetAttribute("aria-busy"));
        Assert.Contains("Mostrando página 2 de 2", restored.TextContent);
    }
}
