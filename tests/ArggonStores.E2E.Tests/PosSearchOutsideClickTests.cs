using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

// Regression coverage for the Product Designer P2 on task-pos-search-suggestions-dismiss
// (spec product-search-084): outside-click dismissal used a transparent full-screen
// z-40 overlay that swallowed the cashier's FIRST click on cart/header controls, so
// 'Vaciar carrito' needed two clicks. Dismissal is now a capture-phase document
// pointerdown listener that never stops the event: one click both closes the
// suggestions and activates the control under the pointer. bUnit cannot see this
// (real hit-testing and the JS listener only exist in the browser).
[Trait("Category", "E2E")]
public sealed class PosSearchOutsideClickTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private static float Timeout => (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;

    [Fact]
    public async Task SingleClickOnVaciarCarrito_WhileSuggestionsOpen_ClearsCart_AndDismissesKeepingTerm()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();

        var search = Page.Locator("#pos-product-search");
        await search.ClickAsync();

        // Put a line in the cart through the scanner path (seeded Leche Entera 1L).
        await Page.Keyboard.TypeAsync("7891234567890");
        await Page.Keyboard.PressAsync("Enter");
        var cartItem = Page.Locator("#pos-cart li").Filter(new() { HasText = "Leche Entera 1L" });
        await Expect(cartItem).ToBeVisibleAsync(new() { Timeout = Timeout });

        // Open the suggestions popup.
        await search.PressSequentiallyAsync("leche", new() { Delay = 120 });
        var result = Page.Locator("button[data-testid^='product-result-']").First;
        await Expect(result).ToBeVisibleAsync(new() { Timeout = Timeout });
        await Expect(search).ToHaveAttributeAsync("aria-expanded", "true");

        // No overlay may sit between the pointer and the page any more.
        await Expect(Page.Locator("[data-testid='pos-search-dismiss-overlay']")).ToHaveCountAsync(0);

        // ONE click: the cart clears (the click reached its target) and the popup closes.
        await Page.Locator("#pos-clear-cart").ClickAsync();

        await Expect(Page.Locator("#pos-cart li").Filter(new() { HasText = "Leche Entera 1L" }))
            .ToHaveCountAsync(0, new() { Timeout = Timeout });
        await Expect(search).ToHaveAttributeAsync("aria-expanded", "false", new() { Timeout = Timeout });
        await Expect(Page.Locator("#pos-product-search-listbox")).ToHaveCountAsync(0);
        await Expect(search).ToHaveValueAsync("leche");
    }
}
