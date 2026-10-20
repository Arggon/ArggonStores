using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

// Regression coverage for the close-after-confirm NRE fixed by the PosAddItemModal
// unification (task-pos-add-item-modal-unify, commit 9771bd2a / PR #517): confirming an
// add makes Checkout clear showAddModal/selectedProduct, and PosAddItemModalLayout used
// to read Product.Name from ModalDialog's deferred child content after that clear —
// ModalDialog invokes the tree's child content during its own render, which can land
// after the new (null) parameters arrive — throwing a NullReferenceException that blew
// up the PosLayout LoggingErrorBoundary. bUnit's synchronous renders and mocked OnChange
// never interleave, so only a real browser reproduces the race (PosAddItemModalTest
// cannot guard it). Both tests drive the real close-after-confirm render through the
// search path — the scanner adds unit products without the modal, so search is the one
// route that opens PosAddItemModal for both modes — and assert the modal closes, the
// cart line lands with the confirmed quantity, and the error boundary's surface
// ("Ocurrió un error inesperado") never appears: with the NRE present the boundary
// replaces the whole POS body, cart included.
[Trait("Category", "E2E")]
public sealed class PosAddItemModalCloseTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    // Seeded demo catalog (DataSeeder): "Leche Entera 1L" unit product at $1.290,00 (es-AR format),
    // stock 150; "Bananas" weight product at $1.690,00/kg, stock 100 kg.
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

        // The modal opens at min(1, available stock): a unit product opens with 1.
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

        // Weight mode: the entry opens at 1 kg on the 0.01 kg grid ("1.0" — the
        // weight display keeps one forced decimal, unlike the unit mode's "1").
        // Typing 0.5 and pressing Enter commits the typed weight and then confirms
        // the add (spec weight-entry-input-138: the stepper commits before raising
        // OnEnter).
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

    // Searches by name and clicks the single matching result row, which routes the
    // product into Checkout.HandleAddItem and opens PosAddItemModal for either mode.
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

    // The NRE's visible failure mode: LoggingErrorBoundary (PosLayout) replaces the
    // whole POS body — cart included — with this surface, so its absence after the
    // close render is the regression signal (count-based, not presence-based).
    private async Task ExpectErrorBoundaryHealthyAsync()
    {
        await Expect(Page.GetByText("Ocurrió un error inesperado")).ToHaveCountAsync(0);
    }
}
