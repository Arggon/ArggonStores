using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

[Trait("Category", "E2E")]
public sealed class SkipLinkAndAnnouncementE2ETests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string StoreSubdomain = "principal";
    private const string OrdersApiPattern = "**/api/storefront/orders**";

    private static float TimeoutMs => (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;

    private string StoreUrl => PosBaseUrl.TrimEnd('/') + $"/storefront/{StoreSubdomain}";

    [Fact]
    public async Task PublicStorefront_SkipLink_IsFirstTabStop_VisibleOnFocus_AndMovesFocusToMain()
    {
        await ConfigureApiBaseUrlAsync();
        await Page.GotoAsync(StoreUrl);
        await WaitForBlazorInteractiveAsync();
        await Expect(Page.GetByTestId("storefront-search")).ToBeVisibleAsync(new() { Timeout = TimeoutMs });

        await AssertSkipLinkContractAsync();
    }

    [Fact]
    public async Task StorefrontWithQueryAndFragment_SkipLink_PreservesPathAndQuery()
    {
        await ConfigureApiBaseUrlAsync();
        await Page.GotoAsync(StoreUrl + "?page=2&q=manzanas#viejo");
        await WaitForBlazorInteractiveAsync();
        await Expect(Page.GetByTestId("storefront-search")).ToBeVisibleAsync(new() { Timeout = TimeoutMs });

        var before = new Uri(Page.Url);
        Assert.Equal("?page=2&q=manzanas", before.Query);
        Assert.Equal("#viejo", before.Fragment);

        await AssertSkipLinkContractAsync();
    }

    [Fact]
    public async Task PosAndManager_SkipLink_ContractHoldsAfterApiSignIn()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();
        await Expect(Page.Locator("#pos-cart")).ToBeVisibleAsync(new() { Timeout = TimeoutMs });
        await AssertSkipLinkContractAsync();

        await HardLoadAuthenticatedPageAsync("/inventory");
        await Expect(Page.Locator("#layout-manager")).ToBeVisibleAsync(new() { Timeout = TimeoutMs });
        await AssertSkipLinkContractAsync();
    }

    [Fact]
    public async Task CheckoutError_AbortedOrderApi_IsAnnouncedOnlyWhenNonEmpty()
    {
        await ConfigureApiBaseUrlAsync();
        await Page.GotoAsync(StoreUrl);
        await WaitForBlazorInteractiveAsync();

        var productCard = Page.Locator("article[data-testid^=\"storefront-product-\"]").First;
        await Expect(productCard).ToBeVisibleAsync(new() { Timeout = TimeoutMs });
        var testId = await productCard.GetAttributeAsync("data-testid");
        Assert.NotNull(testId);
        var productId = testId["storefront-product-".Length..];

        await Page.GetByTestId($"storefront-add-{productId}").ClickAsync();
        await Page.GetByTestId("checkout-open").ClickAsync();
        await Expect(Page.GetByTestId("checkout-form")).ToBeVisibleAsync(new() { Timeout = TimeoutMs });

        Assert.Equal(0, await Page.GetByTestId("checkout-error").CountAsync());
        var emptyAlerts = await Page.EvaluateAsync<string[]>(
            "() => Array.from(document.querySelectorAll('[role=alert]')).filter(e => { const r = e.getBoundingClientRect(); return r.width > 2 && r.height > 2 && !(e.textContent ?? '').trim(); }).map(e => e.outerHTML)");
        Assert.Empty(emptyAlerts);

        await Page.GetByTestId("checkout-customer-name").FillAsync("E2E Comprador");
        await Page.GetByTestId("checkout-customer-email").FillAsync("e2e-comprador@example.com");
        await Page.GetByTestId("checkout-fulfillment").SelectOptionAsync("Pickup");
        await ArmRouteAbortAsync(OrdersApiPattern);
        await AcceptDataTransferConsentAsync();
        await Page.GetByTestId("checkout-confirm").ClickAsync();

        var error = Page.GetByTestId("checkout-error");
        await Expect(error).ToBeVisibleAsync(new() { Timeout = TimeoutMs });
        Assert.Equal("alert", await error.GetAttributeAsync("role"));
        var text = (await error.TextContentAsync())?.Trim() ?? string.Empty;
        Assert.False(string.IsNullOrWhiteSpace(text), "the announced error must contain text");
        Assert.Contains("Error al crear la orden", text);
    }

    private async Task AssertSkipLinkContractAsync()
    {
        var beforeUri = new Uri(Page.Url);
        var expectedHref = $"{beforeUri.AbsolutePath}{beforeUri.Query}#main";

        var skip = Page.GetByTestId("skip-to-main");
        await Expect(skip).ToHaveCountAsync(1);
        var href = await skip.GetAttributeAsync("href");
        Assert.Equal(expectedHref, href);
        Assert.Equal("Saltar al contenido principal", (await skip.TextContentAsync())?.Trim());

        var hiddenPosition = await skip.EvaluateAsync<string>("e => getComputedStyle(e).position");
        var hiddenClip = await skip.EvaluateAsync<string>("e => getComputedStyle(e).clipPath");
        var hiddenBox = await skip.BoundingBoxAsync();
        Assert.Equal("absolute", hiddenPosition);
        Assert.Contains("inset", hiddenClip);
        Assert.True(
            hiddenBox is null || (hiddenBox.Width <= 1 && hiddenBox.Height <= 1),
            $"the skip link must be visually hidden before focus, got {hiddenBox?.Width}x{hiddenBox?.Height}");

        await Page.EvaluateAsync("() => { const b = document.body; b.setAttribute('tabindex', '-1'); b.focus(); b.removeAttribute('tabindex'); }");
        await Page.Keyboard.PressAsync("Tab");
        var focused = await Page.EvaluateAsync<string>(
            "() => { const a = document.activeElement; return a ? `${a.tagName}|${a.getAttribute('data-testid') ?? ''}` : ''; }");
        Assert.Equal("A|skip-to-main", focused);

        var visiblePosition = await skip.EvaluateAsync<string>("e => getComputedStyle(e).position");
        var visibleClip = await skip.EvaluateAsync<string>("e => getComputedStyle(e).clipPath");
        Assert.Equal("fixed", visiblePosition);
        Assert.Equal("none", visibleClip);
        var visibleBox = await skip.BoundingBoxAsync();
        Assert.NotNull(visibleBox);
        Assert.True(
            visibleBox!.Width >= 100 && visibleBox.Height >= 16,
            $"the focused skip link must be visible, got {visibleBox.Width}x{visibleBox.Height}");
        Assert.True(
            visibleBox.X <= 2 && visibleBox.Y <= 2,
            $"the focused skip link must sit at the top-left, got ({visibleBox.X},{visibleBox.Y})");

        var main = Page.Locator("main#main");
        Assert.Equal("-1", await main.GetAttributeAsync("tabindex"));
        await Page.Keyboard.PressAsync("Enter");
        await Expect(main).ToBeFocusedAsync(new() { Timeout = TimeoutMs });

        var afterUri = new Uri(Page.Url);
        Assert.Equal(beforeUri.AbsolutePath, afterUri.AbsolutePath);
        Assert.Equal(beforeUri.Query, afterUri.Query);
        Assert.Equal("#main", afterUri.Fragment);
    }
}
