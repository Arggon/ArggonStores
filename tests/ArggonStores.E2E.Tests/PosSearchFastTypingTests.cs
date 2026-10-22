using Microsoft.Playwright;
using System.Web;

namespace ArggonStores.E2E.Tests;

// Regression coverage for task-pos-input-edge-polish (I2): fast human typing into the
// focused POS search input must never be truncated. barcode.js classifies key bursts
// by cadence (inter-key gap < 50 ms) and used to preventDefault every burst character
// from the third one on — the keydowns kept arriving, but no input event fired, so the
// field (and the debounced query behind it) kept only the prefix typed before the run
// of sub-50 ms gaps ("who" out of "leche entera"). bUnit cannot see this: the classifier
// is browser JS. The fix never suppresses burst characters; a valid scan instead
// reverts the WHOLE burst on its terminating Enter, so a scan into a focused field
// still adds the product and leaves no scan text behind (spec barcode-scanning-010).
[Trait("Category", "E2E")]
public sealed class PosSearchFastTypingTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private static float Timeout => (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;

    // 40 ms between keys is scanner cadence (well under the 50 ms key gap): the old
    // classifier truncated exactly such a burst after its first two characters.
    [Fact]
    public async Task FastTypingAtScannerCadence_FullTermReachesField_AndSingleFinalQueryReflectsIt()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();

        var search = Page.Locator("#pos-product-search");
        await search.ClickAsync();

        var searches = new List<string>();
        Page.Request += (_, request) =>
        {
            var uri = new Uri(request.Url);
            if (uri.AbsolutePath == "/api/products")
            {
                searches.Add(HttpUtility.ParseQueryString(uri.Query).Get("search") ?? "");
            }
        };

        await search.PressSequentiallyAsync("leche entera", new() { Delay = 40 });
        await Page.WaitForTimeoutAsync(1500); // 300 ms quiet period + fetch + render

        // Every keystroke landed: the field holds the full term, not a truncated prefix.
        await Expect(search).ToHaveValueAsync("leche entera", new() { Timeout = Timeout });

        // Exactly one debounced query ran, and it carried the LAST typed value.
        Assert.Single(searches);
        Assert.Equal("leche entera", searches[0]);

        var result = Page.Locator("button[data-testid^='product-result-']")
            .Filter(new() { HasText = "Leche Entera 1L" });
        await Expect(result).ToBeVisibleAsync(new() { Timeout = Timeout });
    }

    // The scanner contract over the same burst path (spec barcode-scanning-010): a
    // rapid burst + Enter into the focused field adds the product directly and the
    // whole burst is reverted — no scan text stays in the field.
    [Fact]
    public async Task ScanIntoFocusedSearchField_AddsProduct_AndRevertsBurstText()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();

        var search = Page.Locator("#pos-product-search");
        await search.ClickAsync();

        // Whole Milk 1L (seeded demo catalog) scans at hardware cadence: no delay.
        await Page.Keyboard.TypeAsync("7891234567890");
        await Page.Keyboard.PressAsync("Enter");

        var cartItem = Page.Locator("#pos-cart li").Filter(new() { HasText = "Leche Entera 1L" });
        await Expect(cartItem).ToBeVisibleAsync(new() { Timeout = Timeout });

        // The burst never stays in the field: the terminating Enter dispatched the
        // scan and reverted every burst character (the field was empty before it).
        await Expect(search).ToHaveValueAsync(string.Empty, new() { Timeout = Timeout });
    }
}
