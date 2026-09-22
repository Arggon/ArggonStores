using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

// Regression coverage for bug-app-enter-key-activation-blocked: barcode.js used to
// preventDefault() every Enter outside editable elements before the browser could run
// its default activation, so a focused button/link never responded to Enter in the POS
// and Manager layouts (Space still worked). The activation tests below drive the
// keyboard only — focus the control, press Enter — because the rest of the suite clicks
// with the mouse and could not catch this. The scanner test pins the other half of the
// rule: a scanner burst's Enter still commits the scan and must not activate the
// focused control.
[Trait("Category", "E2E")]
public sealed class KeyboardEnterActivationTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string MilkBarcode = "7891234567890";
    private const string MilkName = "Whole Milk 1L";
    private const string SkimmedMilkBarcode = "4001234567890";
    private const string SkimmedMilkName = "Skimmed Milk 1L";

    // barcode.js classifies a burst by real inter-key timing (< 50 ms gaps): a stalled
    // keystroke under load splits it and only the tail is dispatched (observed: a 73 ms
    // gap during WASM boot dispatched "7890" instead of the full barcode). The burst
    // stays real keyboard input; the helper just retries a burst that produced no
    // product, and the module resets its buffer after 150 ms of silence so a retry
    // starts clean.
    private const int BurstAttempts = 3;
    private const float BurstAttemptTimeoutMs = 5_000;

    private static float Timeout => (float)E2EAppHostFixture.DefaultTimeout.TotalMilliseconds;

    [Fact]
    public async Task EnterOnFocusedPosHeaderLink_NavigatesToManager()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();

        var inventoryLink = Page.GetByLabel("Gestión de Inventario");
        await Expect(inventoryLink).ToBeVisibleAsync();
        await inventoryLink.FocusAsync();
        await Expect(inventoryLink).ToBeFocusedAsync(new() { Timeout = Timeout });

        await Page.Keyboard.PressAsync("Enter");

        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Panel de Inventario" }))
            .ToBeVisibleAsync(new() { Timeout = Timeout });
    }

    [Fact]
    public async Task EnterOnFocusedCartIncreaseButton_IncrementsQuantity()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();
        await ScanBurstForProductAsync(MilkBarcode, MilkName);

        var cartItem = Page.Locator("#pos-cart li").Filter(new() { HasText = MilkName });
        var quantityInput = cartItem.Locator("input[type='number']:visible");
        var quantityBefore = int.Parse(await quantityInput.InputValueAsync());

        var increaseButton = cartItem.Locator("button[aria-label='Aumentar cantidad']:visible");
        await increaseButton.FocusAsync();
        await Expect(increaseButton).ToBeFocusedAsync(new() { Timeout = Timeout });

        await Page.Keyboard.PressAsync("Enter");

        await Expect(quantityInput)
            .ToHaveValueAsync((quantityBefore + 1).ToString(), new() { Timeout = Timeout });
    }

    [Fact]
    public async Task EnterOnFocusedManagerAddProductButton_OpensProductPicker()
    {
        await ConfigureApiBaseUrlAsync();
        await HardLoadAuthenticatedPageAsync("/inventory/products");

        var addProductButton = Page.GetByRole(AriaRole.Button, new() { Name = "Agregar Producto" });
        await Expect(addProductButton).ToBeVisibleAsync(new() { Timeout = Timeout });
        await addProductButton.FocusAsync();
        await Expect(addProductButton).ToBeFocusedAsync(new() { Timeout = Timeout });

        await Page.Keyboard.PressAsync("Enter");

        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Catálogo Global de Productos" }))
            .ToBeVisibleAsync(new() { Timeout = Timeout });
    }

    // A scanner burst must stay a scan even when a button happens to hold focus: Enter
    // commits the buffered barcode and is swallowed so the focused control is NOT
    // activated. Without this, a naive "never preventDefault Enter" fix would click the
    // focused control on every scan.
    [Fact]
    public async Task ScanBurst_WithButtonFocused_CommitsScanWithoutActivatingTheButton()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();
        await ScanBurstForProductAsync(MilkBarcode, MilkName);

        var milkItem = Page.Locator("#pos-cart li").Filter(new() { HasText = MilkName });
        var milkQuantity = milkItem.Locator("input[type='number']:visible");
        var milkQuantityBefore = int.Parse(await milkQuantity.InputValueAsync());

        var increaseButton = milkItem.Locator("button[aria-label='Aumentar cantidad']:visible");
        await increaseButton.FocusAsync();
        await Expect(increaseButton).ToBeFocusedAsync(new() { Timeout = Timeout });

        await ScanBurstForProductAsync(SkimmedMilkBarcode, SkimmedMilkName);

        // The burst committed: the second product reached the cart.
        await Expect(Page.Locator("#pos-cart li").Filter(new() { HasText = SkimmedMilkName }))
            .ToBeVisibleAsync(new() { Timeout = Timeout });

        // The burst did not activate the focused button: the first line kept its quantity.
        await Expect(milkQuantity)
            .ToHaveValueAsync(milkQuantityBefore.ToString(), new() { Timeout = Timeout });
    }

    // Types a barcode burst (rapid keystrokes flushed by Enter) until the product
    // shows up in the cart. The 500 ms settle mirrors the mouse-era barcode test: the
    // module attaches its window keydown listener after the POS layout's first render.
    private async Task ScanBurstForProductAsync(string barcode, string productName)
    {
        var cartItem = Page.Locator("#pos-cart li").Filter(new() { HasText = productName });

        for (var attempt = 1; attempt <= BurstAttempts; attempt++)
        {
            await Page.WaitForTimeoutAsync(500);
            await Page.Keyboard.TypeAsync(barcode);
            await Page.Keyboard.PressAsync("Enter");

            var timeout = attempt < BurstAttempts ? BurstAttemptTimeoutMs : Timeout;
            try
            {
                await Expect(cartItem).ToBeVisibleAsync(new() { Timeout = timeout });
                return;
            }
            catch (PlaywrightException) when (attempt < BurstAttempts)
            {
                // Burst cadence missed (split/stalled keys) — retry with a fresh burst.
            }
        }
    }
}
