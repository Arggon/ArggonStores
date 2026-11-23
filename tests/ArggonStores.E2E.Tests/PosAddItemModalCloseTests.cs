using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;















[Trait("Category", "E2E")]
public sealed class PosAddItemModalCloseTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{


    private const string UnitProductName = "Leche Entera 1L";
    private const string UnitProductCartSummary = "×1 @ $1.290,00";
    private const string WeightProductName = "Bananas";
    private const string WeightProductCartSummary = "0.5 kg × $1.690,00/kg";

    private static float Timeout => (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;

    [Fact]
    public async Task ConfirmUnitProduct_ModalClosesWithoutError_AndCartLineAppears()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();

        await OpenAddItemModalAsync(UnitProductName);


        var quantityInput = Page.Locator("#pos-add-item-quantity");
        await Expect(quantityInput).ToHaveValueAsync("1", new() { Timeout = Timeout });

        await Page.GetByTestId("pos-item-modal-confirm").ClickAsync();

        await Expect(Page.Locator("#pos-add-item-modal")).ToBeHiddenAsync(new() { Timeout = Timeout });
        await ExpectErrorBoundaryHealthyAsync();

        var cartItem = Page.Locator("#pos-cart li").Filter(new() { HasText = UnitProductName });
        await Expect(cartItem).ToBeVisibleAsync(new() { Timeout = Timeout });
        await Expect(cartItem).ToContainTextAsync(UnitProductCartSummary);
    }

    [Fact]
    public async Task ConfirmWeightProduct_ModalClosesWithoutError_AndCartLineAppears()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();

        await OpenAddItemModalAsync(WeightProductName);






        var quantityInput = Page.Locator("#pos-add-item-quantity");
        await Expect(quantityInput).ToHaveValueAsync("1.0", new() { Timeout = Timeout });
        await quantityInput.FillAsync("0.5");
        await quantityInput.PressAsync("Enter");

        await Expect(Page.Locator("#pos-add-item-modal")).ToBeHiddenAsync(new() { Timeout = Timeout });
        await ExpectErrorBoundaryHealthyAsync();

        var cartItem = Page.Locator("#pos-cart li").Filter(new() { HasText = WeightProductName });
        await Expect(cartItem).ToBeVisibleAsync(new() { Timeout = Timeout });
        await Expect(cartItem).ToContainTextAsync(WeightProductCartSummary);
    }



    private async Task OpenAddItemModalAsync(string productName)
    {
        var search = Page.Locator("#pos-product-search");
        await search.FillAsync(productName);

        var result = Page.Locator("button[data-testid^='product-result-']")
            .Filter(new() { HasText = productName });
        await Expect(result).ToBeVisibleAsync(new() { Timeout = Timeout });
        await result.ClickAsync();

        await Expect(Page.Locator("#pos-add-item-modal")).ToBeVisibleAsync(new() { Timeout = Timeout });
    }




    private async Task ExpectErrorBoundaryHealthyAsync()
    {
        await Expect(Page.GetByText("Ocurrió un error inesperado")).ToHaveCountAsync(0);
    }
}
