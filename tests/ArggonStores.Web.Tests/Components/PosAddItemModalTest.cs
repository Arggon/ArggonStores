using System.Reflection;

using AngleSharp.Dom;

using Microsoft.Extensions.DependencyInjection;

using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// One modal for both product unit types (task-pos-add-item-modal-unify): the mode
/// is derived from <c>Product.UnitType</c>, so the shared interaction contract —
/// open focused with the value selected, Enter to confirm, <c>min(1, available)</c>
/// as the opening value, one stock/error copy — is asserted per mode through
/// <c>[Theory]</c>. Only entry semantics stay mode-specific (0.01 kg grid and 0.1 kg
/// buttons vs whole units, kg suffix, per-mode fixtures).
/// Decimal assertions here ("1.0", "$1,00", "5.0") rely on the invariant culture
/// fixed process-wide by <see cref="TestCulture.NormalizeToInvariantCulture"/>.
/// </summary>
public class PosAddItemModalTest : BunitContext
{
    private readonly Mock<ICartState> _cartState;

    private readonly Mock<IKeyboardShortcutService> _keyboardShortcutService;

    public PosAddItemModalTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _cartState = new Mock<ICartState>();
        _cartState.SetupGet(x => x.Items).Returns(new List<CartItem>().AsReadOnly());

        _keyboardShortcutService = new Mock<IKeyboardShortcutService>();
        _keyboardShortcutService
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>?>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());

        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(_keyboardShortcutService.Object);
    }

    // --- Fixtures ------------------------------------------------------------
    // One builder for both modes (the family names are kept so spec references
    // and history stay recognisable); UnitType is the modal's mode switch.
    private static ProductDto MakeProduct(string unitType, decimal stock = 10m, decimal price = 5m)
        => CatalogTestFixtures.MakeProduct(
            name: unitType == CartItem.UnitTypeWeight ? "Manzanas" : "Gaseosa 600ml",
            price: price,
            stock: stock,
            unitType: unitType);

    // A cart line of the product's own unit type reserving the given weight (kg)
    // or quantity (units) — the in-cart stock subtraction both modes gate on.
    private static CartItem MakeCartLine(ProductDto product, decimal reserved)
        => StorefrontTestFixtures.MakePosItem(
            id: product.Id,
            name: product.Name,
            unitType: product.UnitType,
            price: product.Price,
            qty: product.UnitType == CartItem.UnitTypeWeight ? 1 : reserved,
            weight: product.UnitType == CartItem.UnitTypeWeight ? reserved : null,
            stock: product.Stock,
            taxRate: 0m);

    // --- Selectors -----------------------------------------------------------
    private static IElement AddButton(IRenderedComponent<PosAddItemModal> cut) =>
        // Issue #25: robust selectors (data-testid) instead of raw button text,
        // following sibling issues #338 / #318.
        cut.Find("[data-testid='pos-item-modal-confirm']");

    private static IElement CancelButton(IRenderedComponent<PosAddItemModal> cut) =>
        cut.Find("[data-testid='pos-item-modal-cancel']");

    private static IElement Input(IRenderedComponent<PosAddItemModal> cut) =>
        cut.Find("#pos-add-item-quantity");

    // The stepper's +/- buttons carry no test id; locating them by icon text breaks
    // silently when copy changes (spec-test-suite-determinism-129), so resolve them
    // structurally relative to the stable input id: wrapper > [button, input, button].
    private static IReadOnlyList<IElement> StepperButtons(IRenderedComponent<PosAddItemModal> cut)
    {
        var wrapper = Input(cut).ParentElement!.ParentElement!;
        return wrapper.Children.Where(c => c.TagName == "BUTTON").ToList();
    }

    private static IElement IncrementButton(IRenderedComponent<PosAddItemModal> cut) =>
        StepperButtons(cut)[^1];

    private static IElement DecrementButton(IRenderedComponent<PosAddItemModal> cut) =>
        StepperButtons(cut)[0];

    private static void ClickAddToCart(IRenderedComponent<PosAddItemModal> cut) => AddButton(cut).Click();

    // Defensive-path helper (see OverStockDraft_ShowsError_AndDisablesAdd): the
    // stepper clamps committed values at the available stock, so a draft above stock
    // is unreachable through the UI and can only be produced by direct field access.
    private static void SetDraft(IRenderedComponent<PosAddItemModal> cut, decimal value)
    {
        var field = typeof(PosAddItemModal)
            .GetField("draft", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(field);
        field!.SetValue(cut.Instance, value);
        cut.Render();
    }

    // --- Rendering -----------------------------------------------------------
    private IRenderedComponent<PosAddItemModal> RenderModal(
        ProductDto product,
        Action<decimal>? onConfirm = null,
        Action? onCancel = null)
        => Render<PosAddItemModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, product)
            .Add(c => c.OnConfirm, EventCallback.Factory.Create<decimal>(this, d => onConfirm?.Invoke(d)))
            .Add(c => c.OnCancel, EventCallback.Factory.Create(this, () => onCancel?.Invoke())));

    private IRenderedComponent<PosAddItemModal> RenderModal(
        string unitType,
        decimal stock = 10m,
        decimal price = 5m,
        Action<decimal>? onConfirm = null,
        Action? onCancel = null)
        => RenderModal(MakeProduct(unitType, stock, price), onConfirm, onCancel);

    // --- Shared contract (both modes) ----------------------------------------

    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void Shown_RendersDialogSemantics_WithProductNameAsTitle(string unitType)
    {
        var product = MakeProduct(unitType);
        var cut = RenderModal(product);

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal(product.Name, cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void Escape_ClosesDialog(string unitType)
    {
        var cancelled = false;
        var cut = RenderModal(unitType, onCancel: () => cancelled = true);

        cut.Find("[role='dialog']").KeyDown("Escape");

        Assert.True(cancelled);
    }

    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void ModalMarkup_DoesNotLeakRazorCommentsAsAttributes(string unitType)
    {
        // Regression (bug-storefront-crash-on-weight-entry-and-checkout): a Razor
        // comment inside the QuantityStepper attribute list compiled into a literal
        // DOM attribute — harmless in bUnit, but the real browser throws
        // InvalidCharacterError on setAttribute and the whole renderer crashes.
        var cut = RenderModal(unitType);

        Assert.DoesNotContain("@*", cut.Markup);
    }

    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void Input_DoesNotRenderLiteralOnfocusAttribute(string unitType)
    {
        var cut = RenderModal(unitType);

        // The CSP-forbidden literal inline handler (onfocus="this.select()") must
        // never come back: the production CSP (script-src 'self') would block it.
        // Blazor's own event wiring renders as "blazor:onfocus=<handler id>" (the
        // select-on-focus interop, spec pos-stock-validation-081) — no inline
        // script, and never a literal " onfocus=" attribute.
        Assert.DoesNotContain(" onfocus=", cut.Markup);
        Assert.DoesNotContain("this.select()", cut.Markup);
    }

    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void OnShow_FocusFlow_InvokesSelectInterop(string unitType)
    {
        var cut = RenderModal(unitType);

        // Loose mode: assert the inputSelect module was imported and selectText was
        // invoked against the stepper's rendered input, so the first keystroke
        // replaces the default value instead of appending to it. Filter by module
        // path: the dialog primitive imports modalDialog.js on the same render.
        var import = JSInterop.Invocations["import"].Single(i =>
            (string?)i.Arguments[0] == "./js/inputSelect.js");
        Assert.Equal("./js/inputSelect.js", import.Arguments[0]);
        Assert.Contains(JSInterop.Invocations, i => i.Identifier == "selectText");
    }

    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void Input_OnFocus_InvokesSelectInterop(string unitType)
    {
        var cut = RenderModal(unitType);

        Input(cut).Focus();

        Assert.Contains(JSInterop.Invocations, i => i.Identifier == "selectText");
    }

    // The parity this task exists for: both modes open with a ready-to-confirm
    // value (min(1, available)) rendered in the mode's own display format —
    // "1.0" kg for weight, a whole "1" for units, never "1.0" units.
    [Theory]
    [InlineData("Weight", "1.0")]
    [InlineData("Unit", "1")]
    public void OpensAtOneUnit_AddIsReadyAndValueIsSelected(string unitType, string expectedValue)
    {
        var cut = RenderModal(unitType);

        Assert.Equal(expectedValue, Input(cut).GetAttribute("value"));
        Assert.Null(AddButton(cut).GetAttribute("disabled"));
    }

    [Theory]
    [InlineData("Weight", 5, "Disponible: 5 kg")]
    [InlineData("Unit", 10, "Disponible: 10")]
    public void AvailableStock_IsDisplayed(string unitType, decimal stock, string expected)
    {
        var cut = RenderModal(unitType, stock: stock);

        Assert.Contains(expected, cut.Markup);
        Assert.Contains("En stock", cut.Markup);
    }

    [Theory]
    [InlineData("Weight", 5, 2, "Disponible: 3 kg")]
    [InlineData("Unit", 10, 4, "Disponible: 6")]
    public void StockAlreadyInCart_IsSubtracted(string unitType, decimal stock, decimal reserved, string expected)
    {
        var product = MakeProduct(unitType, stock);
        _cartState
            .SetupGet(x => x.Items)
            .Returns(new List<CartItem> { MakeCartLine(product, reserved) }.AsReadOnly());

        var cut = RenderModal(product);

        Assert.Contains(expected, cut.Markup);
    }

    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void OutOfStock_ShowsSinStockBadge_AndDisablesAdd(string unitType)
    {
        var product = MakeProduct(unitType, stock: 5m);
        _cartState
            .SetupGet(x => x.Items)
            .Returns(new List<CartItem> { MakeCartLine(product, reserved: 5m) }.AsReadOnly());

        var cut = RenderModal(product);

        Assert.Contains("Sin stock", cut.Markup);
        Assert.DoesNotContain("En stock", cut.Markup);
        Assert.NotNull(AddButton(cut).GetAttribute("disabled"));
        // Out of stock opens at 0 with no stale over-stock draft, so there is no
        // misleading "Stock insuficiente" on top of the badge.
        Assert.DoesNotContain("Stock insuficiente", cut.Markup);
    }

    // An opening blocked by availability (nothing sellable left after the cart's
    // reservation) is an up-front refusal that never reaches AddItem, so the modal
    // converges the existing line's recorded snapshot with the fresh Product param
    // itself (task-snapshot-refresh-upfront-paths) — exactly once per open: a
    // re-render of the already-open modal (draft edit, cart notification) is not a
    // new open and must not re-trigger it.
    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void OpenBlockedByAvailability_RefreshesLineSnapshot_OncePerOpen(string unitType)
    {
        var product = MakeProduct(unitType, stock: 5m);
        _cartState
            .SetupGet(x => x.Items)
            .Returns(new List<CartItem> { MakeCartLine(product, reserved: 5m) }.AsReadOnly());

        var cut = RenderModal(product);
        Assert.Contains("Sin stock", cut.Markup);
        cut.Render();

        _cartState.Verify(x => x.RefreshStockSnapshot(product), Times.Once);
    }

    // An opening with sellable stock left is not a refusal: the merge add owns the
    // snapshot convergence on that path, so the modal leaves it alone.
    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void OpenWithAvailableStock_DoesNotRefreshLineSnapshot(string unitType)
    {
        var product = MakeProduct(unitType, stock: 10m);

        RenderModal(product);

        _cartState.Verify(x => x.RefreshStockSnapshot(It.IsAny<ProductDto>()), Times.Never);
    }

    [Theory]
    [InlineData("Weight", 5, "5.0", "5")]
    [InlineData("Unit", 3, "3", "3")]
    public void Stepper_RespectsStockLimit(string unitType, decimal stock, string expectedValue, string expectedMax)
    {
        var cut = RenderModal(unitType, stock: stock);

        var incrementBtn = IncrementButton(cut);
        for (int i = 0; i < 100; i++)
        {
            incrementBtn.Click();
        }

        // Both modes open at 1 and are capped at the available stock: weight by
        // 0.1 kg steps ("5.0"), units by whole units ("3").
        cut.WaitForAssertion(() =>
        {
            Assert.Equal(expectedValue, Input(cut).GetAttribute("value"));
            Assert.NotNull(IncrementButton(cut).GetAttribute("disabled"));
        });
        Assert.Equal(expectedMax, Input(cut).GetAttribute("max"));
    }

    [Theory]
    [InlineData("Weight", "1.5", 1.5)]
    [InlineData("Unit", "4", 4)]
    public void Enter_InInput_Confirms(string unitType, string typed, decimal expected)
    {
        decimal? confirmed = null;
        var cut = RenderModal(unitType, stock: 10m, onConfirm: d => confirmed = d);

        // Enter commits the typed value first and then raises the confirm: the
        // modal adds to the cart in both modes (weight included — the parity gap
        // this task closes).
        Input(cut).Input(typed);
        Input(cut).KeyDown("Enter");

        Assert.Equal(expected, confirmed);
    }

    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void Add_InvokesOnConfirm_WithOpeningValue(string unitType)
    {
        decimal? confirmed = null;
        var cut = RenderModal(unitType, stock: 10m, onConfirm: d => confirmed = d);

        ClickAddToCart(cut);

        Assert.Equal(1m, confirmed);
    }

    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void Cancel_InvokesOnCancel_WithoutAdding(string unitType)
    {
        decimal? confirmed = null;
        var cancelled = false;
        var cut = RenderModal(unitType, stock: 10m, onConfirm: d => confirmed = d, onCancel: () => cancelled = true);

        CancelButton(cut).Click();

        Assert.True(cancelled);
        Assert.Null(confirmed);
    }

    // bug-pos-add-item-modal-close: the add-item modal was the only overlay in the
    // repo whose backdrop click did not close it (ProductPicker, ProductFormModal,
    // StorefrontWeightModal, Inventory*Modal all do). Backdrop click is dismiss
    // (OnCancel), never confirm.
    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void BackdropClick_Cancels_WithoutConfirming(string unitType)
    {
        decimal? confirmed = null;
        var cancelled = false;
        var cut = RenderModal(unitType, stock: 10m, onConfirm: d => confirmed = d, onCancel: () => cancelled = true);

        cut.Find("[data-testid='pos-item-modal-backdrop']").Click();

        Assert.True(cancelled);
        Assert.Null(confirmed);
    }

    // The backdrop handler must only see genuine backdrop clicks: ModalDialog stops
    // propagation on the panel, so interacting with the modal body (the stepper's
    // "+" — the real-world case) never dismisses it.
    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void PanelInteraction_DoesNotCancel(string unitType)
    {
        decimal? confirmed = null;
        var cancelled = false;
        var cut = RenderModal(unitType, stock: 10m, onConfirm: d => confirmed = d, onCancel: () => cancelled = true);

        IncrementButton(cut).Click();

        Assert.False(cancelled);
        Assert.Null(confirmed);
    }

    // bug-pos-add-item-modal-close (owner decision): the top-right 'x' duplicated
    // the Cancelar button, so Cancelar + Escape are the only close paths. Pin the
    // 'x' out by both signatures it had — the positional button class and the
    // material-symbols "close" ligature (nothing else in the modal uses it: the
    // stepper renders "add"/"remove", confirm "shopping_cart").
    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void TopRightCloseButton_IsGone(string unitType)
    {
        var cut = RenderModal(unitType);

        Assert.Empty(cut.FindAll("button.top-4.right-4"));
        Assert.DoesNotContain(cut.FindAll(".material-symbols-outlined"), e => e.TextContent.Trim() == "close");
    }

    [Theory]
    [InlineData("Weight")]
    [InlineData("Unit")]
    public void ActionButtons_AreInSameRow(string unitType)
    {
        var cut = RenderModal(unitType);

        var addBtn = AddButton(cut);
        var cancelBtn = CancelButton(cut);

        var gridParent = addBtn.ParentElement;
        Assert.NotNull(gridParent);
        Assert.Contains("grid", gridParent.GetAttribute("class"));
        Assert.Same(gridParent, cancelBtn.ParentElement);
    }

    // --- Weight entry semantics (0.01 kg grid, 0.1 kg buttons) ---------------

    [Fact]
    public void TypingAboveStock_ClampsAtAvailableStock_OnCommit()
    {
        decimal? confirmed = null;
        var cut = RenderModal(CartItem.UnitTypeWeight, stock: 5m, price: 10m, onConfirm: d => confirmed = d);

        // The stepper clamps the committed value at Max (= available stock), so an
        // over-stock draft never reaches the modal through the real UI.
        Input(cut).Change("6");

        Assert.Contains("value=\"5.0\"", cut.Markup);
        Assert.DoesNotContain("Stock insuficiente", cut.Markup);
        Assert.Null(AddButton(cut).GetAttribute("disabled"));

        ClickAddToCart(cut);

        Assert.Equal(5m, confirmed);
    }

    [Fact]
    public void OverStockDraft_ShowsError_AndDisablesAdd()
    {
        decimal? confirmed = null;
        var cut = RenderModal(CartItem.UnitTypeWeight, stock: 5m, price: 10m, onConfirm: d => confirmed = d);

        SetDraft(cut, 6m);

        Assert.Contains("Stock insuficiente. Disponible: 5 kg", cut.Markup);
        Assert.NotNull(AddButton(cut).GetAttribute("disabled"));

        ClickAddToCart(cut);

        Assert.Null(confirmed);
    }

    [Fact]
    public void TypingMultiDigitWeight_PreservesRawText_AndConfirmsWeight()
    {
        decimal? confirmed = null;
        var cut = RenderModal(CartItem.UnitTypeWeight, stock: 100m, price: 10m, onConfirm: d => confirmed = d);

        // Mid-edit: raw text preserved, nothing committed yet — the subtotal
        // still reflects the opening 1 kg draft, not the typed 15.
        Input(cut).Input("15");
        Assert.Contains("value=\"15\"", cut.Markup);
        Assert.DoesNotContain("$150,00", cut.Markup);

        // Commit (blur) snaps the draft and updates the subtotal.
        Input(cut).Blur();
        Assert.Contains("$150,00", cut.Markup);

        ClickAddToCart(cut);

        Assert.Equal(15m, confirmed);
    }

    [Fact]
    public void AppendingDigit_KeepsFullNumber()
    {
        decimal? confirmed = null;
        var cut = RenderModal(CartItem.UnitTypeWeight, stock: 100m, price: 10m, onConfirm: d => confirmed = d);

        var input = Input(cut);
        input.Input("8");
        input.Input("81");

        Assert.Contains("value=\"81\"", cut.Markup);

        input.Blur();
        Assert.Contains("$810,00", cut.Markup);

        ClickAddToCart(cut);

        Assert.Equal(81m, confirmed);
    }

    [Fact]
    public void DecimalWeight_ParsesWithInvariantCulture()
    {
        decimal? confirmed = null;
        var cut = RenderModal(CartItem.UnitTypeWeight, stock: 5m, price: 10m, onConfirm: d => confirmed = d);

        Input(cut).Change("1.5");

        Assert.Contains("value=\"1.5\"", cut.Markup);
        Assert.Contains("$15,00", cut.Markup);

        ClickAddToCart(cut);

        Assert.Equal(1.5m, confirmed);
    }

    [Fact]
    public void TypedTwoDecimalWeight_IsAcceptedUnchanged_AndConfirmsExact()
    {
        decimal? confirmed = null;
        var cut = RenderModal(CartItem.UnitTypeWeight, stock: 5m, price: 10m, onConfirm: d => confirmed = d);

        // 1.75 is on the canonical 0.01 kg grid (up to 2 decimals, the rule the server
        // enforces via CartItem.IsWithinDecimalPlaces): committed and confirmed as typed.
        Input(cut).Change("1.75");

        Assert.Contains("value=\"1.75\"", cut.Markup);
        Assert.Contains("$17,50", cut.Markup);

        ClickAddToCart(cut);

        Assert.Equal(1.75m, confirmed);
    }

    [Fact]
    public void TypedOffGridWeight_SnapsToCanonicalGrid_AndConfirmsSnapped()
    {
        decimal? confirmed = null;
        var cut = RenderModal(CartItem.UnitTypeWeight, stock: 5m, price: 10m, onConfirm: d => confirmed = d);

        // 1.555 has 3 decimal places; the stepper snaps midpoints away from zero
        // onto the canonical 0.01 kg grid on commit.
        Input(cut).Change("1.555");

        Assert.Contains("value=\"1.56\"", cut.Markup);
        Assert.Contains("$15,60", cut.Markup);

        ClickAddToCart(cut);

        Assert.Equal(1.56m, confirmed);
    }

    [Fact]
    public void Increment_FromOpenValue_StepsByPointOne()
    {
        var cut = RenderModal(CartItem.UnitTypeWeight, stock: 5m, price: 10m);

        IncrementButton(cut).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("value=\"1.1\"", cut.Markup);
            Assert.Contains("$11,00", cut.Markup);
        });
    }

    [Fact]
    public void Decrement_FromOpenValue_StepsByPointOne()
    {
        var cut = RenderModal(CartItem.UnitTypeWeight, stock: 5m, price: 10m);

        DecrementButton(cut).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("value=\"0.9\"", cut.Markup);
            Assert.Contains("$9,00", cut.Markup);
        });
    }

    [Fact]
    public void IncrementAfterTyping_SyncsInputText()
    {
        var cut = RenderModal(CartItem.UnitTypeWeight, stock: 5m, price: 10m);

        Input(cut).Change("2");
        IncrementButton(cut).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("value=\"2.1\"", cut.Markup);
            Assert.Contains("$21,00", cut.Markup);
        });
    }

    [Fact]
    public void Decrement_AtZero_IsDisabledAndClamps()
    {
        var cut = RenderModal(CartItem.UnitTypeWeight, stock: 5m, price: 10m);

        // Opens at 1 kg: ten 0.1 kg steps down reach zero, then the control locks.
        var button = DecrementButton(cut);
        for (int i = 0; i < 10; i++)
        {
            button.Click();
        }

        cut.WaitForAssertion(() => Assert.Contains("value=\"0.0\"", cut.Markup));
        Assert.NotNull(DecrementButton(cut).GetAttribute("disabled"));

        DecrementButton(cut).Click();

        Assert.Contains("value=\"0.0\"", cut.Markup);
    }

    // --- Unit entry semantics (whole units, unit-type stock gating) ----------

    [Fact]
    public void Unit_OverStockDraft_ShowsError_AndDisablesAdd()
    {
        decimal? confirmed = null;
        var product = MakeProduct(CartItem.UnitTypeUnit, stock: 3m);
        _cartState
            .SetupGet(x => x.Items)
            .Returns(new List<CartItem> { MakeCartLine(product, reserved: 2m) }.AsReadOnly());

        var cut = RenderModal(product, onConfirm: d => confirmed = d);

        SetDraft(cut, 3m);

        Assert.Contains("Stock insuficiente. Disponible: 1", cut.Markup);
        Assert.NotNull(AddButton(cut).GetAttribute("disabled"));

        ClickAddToCart(cut);

        Assert.Null(confirmed);
    }

    [Fact]
    public void Unit_TypingAboveStock_ClampsAtAvailableStock_OnCommit()
    {
        decimal? confirmed = null;
        var product = MakeProduct(CartItem.UnitTypeUnit, stock: 3m);
        _cartState
            .SetupGet(x => x.Items)
            .Returns(new List<CartItem> { MakeCartLine(product, reserved: 2m) }.AsReadOnly());

        var cut = RenderModal(product, onConfirm: d => confirmed = d);

        // The stepper clamps the committed value at Max (= available stock), so an
        // over-stock draft never reaches the modal through the real UI.
        Input(cut).Change("5");

        Assert.Contains("value=\"1\"", cut.Markup);
        Assert.DoesNotContain("Stock insuficiente", cut.Markup);
        Assert.Null(AddButton(cut).GetAttribute("disabled"));

        ClickAddToCart(cut);

        Assert.Equal(1m, confirmed);
    }

    [Fact]
    public void Unit_AvailableStock_ExcludesWeightLines()
    {
        var product = MakeProduct(CartItem.UnitTypeUnit, stock: 10m);
        // Weight >= 1 so that the test fails if the unit-type filter is removed
        // (1.5 + 2 would floor to 3, yielding 7 available instead of 8).
        var weightItem = StorefrontTestFixtures.MakePosItem(
            id: product.Id,
            name: product.Name,
            unitType: CartItem.UnitTypeWeight,
            price: product.Price,
            weight: 1.5m,
            stock: product.Stock,
            taxRate: 0m);
        var unitItem = MakeCartLine(product, reserved: 2m);
        _cartState
            .SetupGet(x => x.Items)
            .Returns(new List<CartItem> { weightItem, unitItem }.AsReadOnly());

        var cut = RenderModal(product);

        Assert.Contains("Disponible: 8", cut.Markup);
    }

    [Fact]
    public void Unit_DecrementAtOne_IsDisabledAndNoOp()
    {
        var cut = RenderModal(CartItem.UnitTypeUnit, stock: 3m);

        var button = DecrementButton(cut);
        Assert.NotNull(button.GetAttribute("disabled"));

        button.Click();

        Assert.Equal("1", Input(cut).GetAttribute("value"));
    }

    // --- Product image carousel (spec-product-images-147) --------------------

    [Fact]
    public void ProductWithImages_RendersCarousel_InBothImageAreas()
    {
        var images = ProductImageTestFixtures.MakeImages(2);
        var product = MakeProduct(CartItem.UnitTypeUnit) with { Images = images };

        var cut = RenderModal(product);

        // One carousel per image area: the compact mobile header and the desktop column.
        Assert.Equal(2, cut.FindAll("[data-testid='product-carousel']").Count);
        Assert.All(
            cut.FindAll("[data-testid='product-carousel-image']"),
            image => Assert.Equal(images[0].Url, image.GetAttribute("src")));
        Assert.Equal(2, cut.FindAll("[data-testid='product-carousel-next']").Count);
    }

    [Fact]
    public void ProductWithImages_CarouselNavigation_DoesNotDisturbTheStepper()
    {
        var images = ProductImageTestFixtures.MakeImages(2);
        var product = MakeProduct(CartItem.UnitTypeWeight) with { Images = images };
        decimal? confirmed = null;
        var cut = RenderModal(product, onConfirm: d => confirmed = d);

        // Advance the first (compact header) carousel to the second image.
        var nextButtons = cut.FindAll("[data-testid='product-carousel-next']");
        nextButtons[0].Click();
        Assert.Equal(images[1].Url, cut.Find("[data-testid='product-carousel-image']").GetAttribute("src"));
        Assert.Equal("1.0", Input(cut).GetAttribute("value"));

        ClickAddToCart(cut);
        Assert.Equal(1m, confirmed);
    }

    [Fact]
    public void ProductWithoutImages_KeepsInitialLetterPlaceholder_NoCarouselImage()
    {
        var product = MakeProduct(CartItem.UnitTypeUnit);

        var cut = RenderModal(product);

        Assert.Empty(cut.FindAll("[data-testid='product-carousel-image']"));
        // One fallback per image area, each carrying the product's first letter.
        Assert.Equal(2, cut.FindAll("[data-testid='product-carousel']").Count);
        Assert.Contains("G", cut.Markup);
    }

    [Fact]
    public void ProductWithImages_CompactHeader_UsesTheCompactCarouselOverlay()
    {
        var images = ProductImageTestFixtures.MakeImages(2);
        var product = MakeProduct(CartItem.UnitTypeUnit) with { Images = images };

        var cut = RenderModal(product);

        // Two image areas: the compact mobile header (compact overlay) and the desktop
        // column (roomy overlay), so the 256x128 header keeps its navigation usable.
        var carousels = cut.FindAll("[data-testid='product-carousel']");
        Assert.Equal(2, carousels.Count);
        Assert.Contains("w-64", carousels[0].ClassName);
        Assert.Contains("top-1", cut.FindAll("[data-testid='product-carousel-counter']")[0].ClassName);
        Assert.Contains("bottom-2", cut.FindAll("[data-testid='product-carousel-counter']")[1].ClassName);
    }
}
