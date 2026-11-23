using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;











[Trait("Category", "E2E")]
public sealed class StorefrontPaginationHistoryTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string StoreSubdomain = "principal";



    private const int FullPageProductCount = 24;

    private const int SeededTotalPages = 3;




    private const string SearchTerm = "Leche Entera 1L";




    private static readonly TimeSpan NoReloadSettleWindow = TimeSpan.FromMilliseconds(800);

    private string StoreUrl => PosBaseUrl.TrimEnd('/') + $"/storefront/{StoreSubdomain}";

    private ILocator Pager => Page.GetByTestId("storefront-pagination");

    private ILocator ProductCards => Page.Locator("article[data-testid^=\"storefront-product-\"]");







    [Fact]
    public async Task PageNavigation_BackForwardRestoresGrid_SingleLoadPerTraversal()
    {
        await ConfigureApiBaseUrlAsync();

        var productPageRequests = TrackStorefrontProductPageRequests();

        await Page.GotoAsync(StoreUrl);
        await WaitForBlazorInteractiveAsync();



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


        Assert.Equal(1, ProductRequestCount(productPageRequests, 1));
        Assert.Equal(1, ProductRequestCount(productPageRequests, 2));
        Assert.Equal(1, ProductRequestCount(productPageRequests, 3));




        await Page.GoBackAsync();
        await Page.WaitForURLAsync(url => url.Contains("page=2"), new() { Timeout = timeout });
        await Expect(Pager).ToContainTextAsync($"Mostrando página 2 de {SeededTotalPages}", new() { Timeout = timeout });
        await WaitForProductSetAsync(page2Products);
        Assert.Equal(1, ProductRequestCount(productPageRequests, 2));


        await Page.GoForwardAsync();
        await Page.WaitForURLAsync(url => url.Contains("page=3"), new() { Timeout = timeout });
        await Expect(Pager).ToContainTextAsync($"Mostrando página 3 de {SeededTotalPages}", new() { Timeout = timeout });
        await WaitForProductSetAsync(page3Products);
        Assert.Equal(1, ProductRequestCount(productPageRequests, 3));



        Assert.Equal(1, ProductRequestCount(productPageRequests, 1));
    }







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





        await Page.GoBackAsync();
        Assert.DoesNotContain("page=", Page.Url);



        await Page.WaitForTimeoutAsync((float)NoReloadSettleWindow.TotalMilliseconds);

        Assert.DoesNotContain("page=", Page.Url);
        Assert.DoesNotContain("page=2", Page.Url);
        await Expect(Page.GetByTestId("storefront-search"))
            .ToHaveValueAsync(SearchTerm, new() { Timeout = timeout });
        await WaitForProductSetAsync(searchProducts);



        Assert.Equal(1, ProductRequestCount(productPageRequests, 2));
        Assert.Single(searchRequests);
    }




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



        Assert.Equal(1, ProductRequestCount(productPageRequests, 999));
        Assert.Equal(1, ProductRequestCount(productPageRequests, SeededTotalPages));
    }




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
