using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

[Trait("Category", "E2E")]
public sealed class StorefrontJourneyTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string StoreSubdomain = "principal";

    [Fact]
    public async Task Visitor_SearchesProduct_AndSeesItInCartDrawer()
    {
        await ConfigureApiBaseUrlAsync();
        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + $"/storefront/{StoreSubdomain}");
        await WaitForBlazorInteractiveAsync();

        var timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;

        var productCard = Page.Locator("article[data-testid^=\"storefront-product-\"]").First;
        await Expect(productCard).ToBeVisibleAsync(new() { Timeout = timeout });

        var testId = await productCard.GetAttributeAsync("data-testid");
        Assert.NotNull(testId);
        var productId = testId["storefront-product-".Length..];

        var productName = (await productCard.Locator("h2").InnerTextAsync()).Trim();

        await Page.GetByTestId("storefront-search").PressSequentiallyAsync(productName);

        await Page.WaitForResponseAsync(
            r => r.Url.Contains("/api/storefront/products") && r.Url.Contains("search="),
            new() { Timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds });

        await Expect(productCard).ToBeVisibleAsync(new() { Timeout = timeout });

        await Page.GetByTestId($"storefront-add-{productId}").ClickAsync();

        var cartDrawer = Page.Locator("#page-storefront aside").Filter(new() { HasText = "Tu Carrito" });
        await Expect(cartDrawer.GetByText(productName, new() { Exact = true }))
            .ToBeVisibleAsync(new() { Timeout = timeout });
    }
}
