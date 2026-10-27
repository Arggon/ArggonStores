using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

// E2E coverage for the storefront pagination URL-sync browser-history semantics
// (issue #430, automating the manual smoke that validated #311). The real browser
// popstate traversal cannot be simulated in bUnit — the fake NavigationManager
// never walks a history stack — so back/forward, replace-on-reset and the
// out-of-range deep-link clamp are proven here against the full stack: real
// Chromium history, real WASM NavigationManager, real API pagination.
//
// All three scenarios are anonymous (no login, no LoginPolicy pressure) and rely
// only on the deterministic seed: store `principal`, ~51 products at pageSize 24
// → exactly 3 pages.
[Trait("Category", "E2E")]
public sealed class StorefrontPaginationHistoryTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string StoreSubdomain = "principal";

    // Storefront pageSize (Storefront.razor.cs `pageSize = 24`): pages 1 and 2 of
    // the seed are full; page 3 is the remainder (fewer cards than a full page).
    private const int FullPageProductCount = 24;

    private const int SeededTotalPages = 3;

    // Unique seeded product name for the search-reset scenario (matches a small
    // subset of the catalog, never a full page, so the filtered grid is clearly
    // distinguishable from any paginated one).
    private const string SearchTerm = "Leche Entera 1L";

    // After a popstate that must NOT trigger a reload (replace-semantics Back),
    // wait this long before asserting nothing changed, so a regressed late load
    // has time to surface.
    private static readonly TimeSpan NoReloadSettleWindow = TimeSpan.FromMilliseconds(800);

    private string StoreUrl => PosBaseUrl.TrimEnd('/') + $"/storefront/{StoreSubdomain}";

    private ILocator Pager => Page.GetByTestId("storefront-pagination");

    private ILocator ProductCards => Page.Locator("article[data-testid^=\"storefront-product-\"]");

    // Scenario 1 (task Tarea 1): Back/forward between ?page=2 and ?page=3 restores
    // the grid with a single load per traversal. Forward navigation (Siguiente)
    // pushes a history entry per page; each popstate traversal must swap the grid
    // to the exact product set of the target page and never issue a second fetch
    // for it (the LocationChanged guard + query cache mean one load per page per
    // visit — a doubled request would be the double-load regression).
    [Fact]
    public async Task PageNavigation_BackForwardRestoresGrid_SingleLoadPerTraversal()
    {
        await ConfigureApiBaseUrlAsync();

        var productPageRequests = TrackStorefrontProductPageRequests();

        await Page.GotoAsync(StoreUrl);
        await WaitForBlazorInteractiveAsync();

        // Initial page-1 grid: the pager only renders once the first load revealed
        // totalPages > 1, so its visibility gates the initial swap.
        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        await Expect(Pager).ToBeVisibleAsync(new() { Timeout = timeout });
        var page1Products = await WaitForProductSetChangedFromAsync([]);

        await Pager.GetByRole(AriaRole.Button, new() { Name = "Siguiente" }).ClickAsync();
        await Page.WaitForURLAsync(url => url.Contains("page=2"), new() { Timeout = timeout });
        var page2Products = await WaitForProductSetChangedFromAsync(page1Products);
        await Expect(Pager).ToContainTextAsync($"Mostrando página 2 de {SeededTotalPages}", new() { Timeout = timeout });

        await Pager.GetByRole(AriaRole.Button, new() { Name = "Siguiente" }).ClickAsync();
        await Page.WaitForURLAsync(url => url.Contains("page=3"), new() { Timeout = timeout });
        var page3Products = await WaitForProductSetChangedFromAsync(page2Products);
        await Expect(Pager).ToContainTextAsync($"Mostrando página 3 de {SeededTotalPages}", new() { Timeout = timeout });

        // Forward navigation fetched each page exactly once.
        Assert.Equal(1, ProductRequestCount(productPageRequests, 1));
        Assert.Equal(1, ProductRequestCount(productPageRequests, 2));
        Assert.Equal(1, ProductRequestCount(productPageRequests, 3));

        // Back: popstate to ?page=2 — the address bar and the grid both restore,
        // and no additional products fetch fires (single load per traversal; the
        // restore is served by the app's query pipeline).
        await Page.GoBackAsync();
        await Page.WaitForURLAsync(url => url.Contains("page=2"), new() { Timeout = timeout });
        await Expect(Pager).ToContainTextAsync($"Mostrando página 2 de {SeededTotalPages}", new() { Timeout = timeout });
        await WaitForProductSetAsync(page2Products);
        Assert.Equal(1, ProductRequestCount(productPageRequests, 2));

        // Forward: popstate to ?page=3 — same contract.
        await Page.GoForwardAsync();
        await Page.WaitForURLAsync(url => url.Contains("page=3"), new() { Timeout = timeout });
        await Expect(Pager).ToContainTextAsync($"Mostrando página 3 de {SeededTotalPages}", new() { Timeout = timeout });
        await WaitForProductSetAsync(page3Products);
        Assert.Equal(1, ProductRequestCount(productPageRequests, 3));

        // The initial page never re-fetched either: exactly one request per page
        // for the whole journey.
        Assert.Equal(1, ProductRequestCount(productPageRequests, 1));
    }

    // Scenario 2 (task Tarea 2): replace semantics visible in the real history.
    // Typing a search from ?page=2 resets the page to 1 and REPLACES the current
    // history entry (the ?page=2 entry is rewritten in place, no page param), so
    // Back from the reset URL must land on the pre-search entry (page 1, no
    // param) — never back on the pre-reset ?page=2 — and must not reload the
    // grid (parsed page 1 == current page 1 short-circuits the handler).
    [Fact]
    public async Task SearchReset_ReplaceSemantics_BackSkipsPreResetPage()
    {
        await ConfigureApiBaseUrlAsync();

        var productPageRequests = TrackStorefrontProductPageRequests();
        var searchRequests = TrackStorefrontSearchRequests();

        await Page.GotoAsync(StoreUrl);
        await WaitForBlazorInteractiveAsync();

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        await Expect(Pager).ToBeVisibleAsync(new() { Timeout = timeout });
        var page1Products = await WaitForProductSetChangedFromAsync([]);

        await Pager.GetByRole(AriaRole.Button, new() { Name = "Siguiente" }).ClickAsync();
        await Page.WaitForURLAsync(url => url.Contains("page=2"), new() { Timeout = timeout });
        var preResetProducts = await WaitForProductSetChangedFromAsync(page1Products);

        // The URL reset is synchronous with the first keystroke; the filtered load
        // follows after the 500 ms debounce — both watched before typing.
        var resetUrlTask = Page.WaitForURLAsync(url => !url.Contains("page="), new() { Timeout = timeout });
        var searchResponseTask = Page.WaitForResponseAsync(
            r => r.Url.Contains("/api/storefront/products") && r.Url.Contains("search="),
            new() { Timeout = timeout });
        await Page.GetByTestId("storefront-search").PressSequentiallyAsync(SearchTerm);
        await resetUrlTask;
        await searchResponseTask;

        var searchProducts = await WaitForProductSetChangedFromAsync(preResetProducts);
        Assert.Multiple(
            () => Assert.True(searchProducts.Count < FullPageProductCount, "search should filter the grid"),
            () => Assert.DoesNotContain("page=", Page.Url));

        // Back from the reset URL: the replaced entry means the pre-reset
        // ?page=2 is gone — Back lands on the page-1 entry with no page param,
        // the handler skips the load, and the filtered grid (plus the search
        // text) survives untouched.
        await Page.GoBackAsync();
        Assert.DoesNotContain("page=", Page.Url);

        // Settle window: a regressed reload (stale ?page=2 restored, or a page-1
        // unfiltered reload) would swap the grid or clear the input within it.
        await Page.WaitForTimeoutAsync((float)NoReloadSettleWindow.TotalMilliseconds);

        Assert.DoesNotContain("page=", Page.Url);
        Assert.DoesNotContain("page=2", Page.Url);
        await Expect(Page.GetByTestId("storefront-search"))
            .ToHaveValueAsync(SearchTerm, new() { Timeout = timeout });
        await WaitForProductSetAsync(searchProducts);

        // No reload happened across the traversal: still exactly one request for
        // the pre-reset page and one for the search.
        Assert.Equal(1, ProductRequestCount(productPageRequests, 2));
        Assert.Single(searchRequests);
    }

    // Scenario 3 (task Tarea 3): a deep link beyond the last page clamps to the
    // last real page — the address bar is rewritten from ?page=999 to ?page=3
    // exactly once (no clamp loop), and the grid shows the last page.
    [Fact]
    public async Task DeepLink_OutOfRange_ClampedInAddressBar()
    {
        await ConfigureApiBaseUrlAsync();

        var productPageRequests = TrackStorefrontProductPageRequests();

        await Page.GotoAsync(StoreUrl + "?page=999");
        await WaitForBlazorInteractiveAsync();

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;
        await Page.WaitForURLAsync(url => url.Contains("page=3") && !url.Contains("page=999"), new() { Timeout = timeout });
        await Expect(Pager).ToContainTextAsync($"Mostrando página 3 de {SeededTotalPages}", new() { Timeout = timeout });

        var lastPageProducts = await WaitForProductSetChangedFromAsync([]);
        Assert.Multiple(
            () => Assert.True(lastPageProducts.Count > 0, "last page should render products"),
            () => Assert.True(lastPageProducts.Count < FullPageProductCount, "last page is the remainder of the seed"),
            () => Assert.EndsWith($"page={SeededTotalPages}", Page.Url));

        // The out-of-range load and the clamped reload each fetched exactly once:
        // the clamp cannot loop.
        Assert.Equal(1, ProductRequestCount(productPageRequests, 999));
        Assert.Equal(1, ProductRequestCount(productPageRequests, SeededTotalPages));
    }

    // Counts storefront product-list requests per requested `page` value from the
    // moment of the call (the listener must be attached before the first
    // navigation). Single-load assertions read this map.
    private Dictionary<int, int> TrackStorefrontProductPageRequests()
    {
        var counts = new Dictionary<int, int>();
        Page.Request += (_, request) =>
        {
            if (!request.Url.Contains("/api/storefront/products?"))
            {
                return;
            }

            var match = Regex.Match(request.Url, "[?&]page=(\\d+)");
            if (!match.Success)
            {
                return;
            }

            var page = int.Parse(match.Groups[1].Value);
            counts[page] = counts.GetValueOrDefault(page) + 1;
        };
        return counts;
    }

    private List<string> TrackStorefrontSearchRequests()
    {
        var urls = new List<string>();
        Page.Request += (_, request) =>
        {
            if (request.Url.Contains("/api/storefront/products?") && request.Url.Contains("search="))
            {
                urls.Add(request.Url);
            }
        };
        return urls;
    }

    private static int ProductRequestCount(Dictionary<int, int> counts, int page) =>
        counts.GetValueOrDefault(page);

    private async Task<IReadOnlyList<string>> CaptureProductIdsAsync() =>
        await ProductCards.EvaluateAllAsync<string[]>(
            "elements => elements.map(e => e.getAttribute('data-testid'))");

    // Polls until the grid renders a NON-EMPTY product set different from
    // `previous`, and returns it. Consecutive pages/searches of the fixed seed
    // always render distinct sets, so the swap-in of the new page is the exact
    // completion signal (the old set stays rendered while the new one loads).
    private async Task<IReadOnlyList<string>> WaitForProductSetChangedFromAsync(
        IReadOnlyList<string> previous)
    {
        var deadline = DateTime.UtcNow + E2EAppHostFixture.AssertionTimeout;
        while (DateTime.UtcNow < deadline)
        {
            var current = await CaptureProductIdsAsync();
            if (current.Count > 0 && !current.SequenceEqual(previous))
            {
                return current;
            }

            await Page.WaitForTimeoutAsync(100);
        }

        Assert.Fail(
            $"Grid did not swap from {previous.Count} product(s) to a different set within " +
            $"{E2EAppHostFixture.AssertionTimeout}; current: {string.Join(",", await CaptureProductIdsAsync())}");
        return [];
    }

    // Polls until the grid renders exactly `expected` (back/forward restores).
    private async Task WaitForProductSetAsync(IReadOnlyList<string> expected)
    {
        var deadline = DateTime.UtcNow + E2EAppHostFixture.AssertionTimeout;
        while (DateTime.UtcNow < deadline)
        {
            var current = await CaptureProductIdsAsync();
            if (current.Count > 0 && current.SequenceEqual(expected))
            {
                return;
            }

            await Page.WaitForTimeoutAsync(100);
        }

        Assert.Fail(
            $"Grid did not restore the expected {expected.Count} product(s) within " +
            $"{E2EAppHostFixture.AssertionTimeout}; current: {string.Join(",", await CaptureProductIdsAsync())}");
    }
}
