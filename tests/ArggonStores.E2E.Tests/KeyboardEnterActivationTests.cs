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
    private const string SkimmedMilkBarcode = "4001234567890";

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
        await TypeScannerBurstAsync(MilkBarcode);

        var cartItem = Page.Locator("#pos-cart li").Filter(new() { HasText = "Whole Milk 1L" });
        await Expect(cartItem).ToBeVisibleAsync(new() { Timeout = Timeout });

        var increaseButton = cartItem.Locator("button[aria-label='Aumentar cantidad']:visible");
        await increaseButton.FocusAsync();
        await Expect(increaseButton).ToBeFocusedAsync(new() { Timeout = Timeout });

        await Page.Keyboard.PressAsync("Enter");

        await Expect(cartItem.Locator("input[type='number']:visible"))
            .ToHaveValueAsync("2", new() { Timeout = Timeout });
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
        await TypeScannerBurstAsync(MilkBarcode);

        var milkItem = Page.Locator("#pos-cart li").Filter(new() { HasText = "Whole Milk 1L" });
        await Expect(milkItem).ToBeVisibleAsync(new() { Timeout = Timeout });

        var increaseButton = milkItem.Locator("button[aria-label='Aumentar cantidad']:visible");
        await increaseButton.FocusAsync();
        await Expect(increaseButton).ToBeFocusedAsync(new() { Timeout = Timeout });

        // Wait for the barcode module to attach its window keydown listener after the
        // POS layout's first render (same guard the mouse-era barcode test uses).
        await Page.WaitForTimeoutAsync(500);

        await TypeScannerBurstAsync(SkimmedMilkBarcode);

        // The burst committed: the second product reached the cart.
        var skimmedMilkItem = Page.Locator("#pos-cart li").Filter(new() { HasText = "Skimmed Milk 1L" });
        await Expect(skimmedMilkItem).ToBeVisibleAsync(new() { Timeout = Timeout });

        // The burst did not activate the focused button: the first line is still quantity 1.
        await Expect(milkItem.Locator("input[type='number']:visible"))
            .ToHaveValueAsync("1", new() { Timeout = Timeout });
    }

    // barcode.js buffers rapid keystrokes (inter-key gap < 50ms) and flushes on Enter.
    private async Task TypeScannerBurstAsync(string barcode)
    {
        await Page.Keyboard.TypeAsync(barcode);
        await Page.Keyboard.PressAsync("Enter");
    }
}
