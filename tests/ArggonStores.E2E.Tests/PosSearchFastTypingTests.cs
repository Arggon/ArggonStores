using Microsoft.Playwright;
using System.Web;

namespace ArggonStores.E2E.Tests;










[Trait("Category", "E2E")]
public sealed class PosSearchFastTypingTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private static float Timeout => (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;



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
        await Page.WaitForTimeoutAsync(1500);


        await Expect(search).ToHaveValueAsync("leche entera", new() { Timeout = Timeout });


        Assert.Single(searches);
        Assert.Equal("leche entera", searches[0]);

        var result = Page.Locator("button[data-testid^='product-result-']")
            .Filter(new() { HasText = "Leche Entera 1L" });
        await Expect(result).ToBeVisibleAsync(new() { Timeout = Timeout });
    }




    [Fact]
    public async Task ScanIntoFocusedSearchField_AddsProduct_AndRevertsBurstText()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();

        var search = Page.Locator("#pos-product-search");
        await search.ClickAsync();


        await Page.Keyboard.TypeAsync("7891234567890");
        await Page.Keyboard.PressAsync("Enter");

        var cartItem = Page.Locator("#pos-cart li").Filter(new() { HasText = "Leche Entera 1L" });
        await Expect(cartItem).ToBeVisibleAsync(new() { Timeout = Timeout });



        await Expect(search).ToHaveValueAsync(string.Empty, new() { Timeout = Timeout });
    }
}
