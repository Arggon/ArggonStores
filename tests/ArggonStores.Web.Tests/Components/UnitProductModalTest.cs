using System.Reflection;

using AngleSharp.Dom;

using Microsoft.Extensions.DependencyInjection;

using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Integer assertions here ("1.0") rely on the invariant culture fixed process-wide
/// by <see cref="TestCulture.NormalizeToInvariantCulture"/>. The modal delegates
/// number entry to the shared <c>QuantityStepper</c> in unit mode: typed values
/// commit on change/blur/Enter (snapped onto the whole-unit grid —
/// <see cref="CartItem.UnitQuantityStep"/> — and clamped at the available stock),
/// Enter still confirms the add (stepper <c>OnEnter</c> → modal confirm), while
/// confirm/cancel and the Escape shortcut stay owned by the modal.
/// </summary>
public class UnitProductModalTest : BunitContext
{
    private readonly Mock<ICartState> _cartState;

    private readonly Mock<IKeyboardShortcutService> _keyboardShortcutService;

    public UnitProductModalTest()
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

    // Adapters over the shared fixtures; this modal's family pins
    // "Gaseosa 600ml" / price 5m and no tax rate (task-issue-36).
    private static ProductDto MakeUnitProduct(int stock = 10, decimal price = 5m, string? barcode = "123456")
        => CatalogTestFixtures.MakeProduct(name: "Gaseosa 600ml", price: price, stock: stock, barcode: barcode);

    private static CartItem MakeUnitItem(Guid productId, int qty, int stock)
        => StorefrontTestFixtures.MakePosItem(id: productId, name: "Gaseosa 600ml", price: 5m, qty: qty, stock: stock, taxRate: 0m);

    private static IElement AddButton(IRenderedComponent<UnitProductModal> cut) =>
        // Issue #25: robust selectors (data-testid) instead of raw button text,
        // following sibling issues #338 / #318.
        cut.Find("[data-testid='pos-item-modal-confirm']");

    private static IElement CancelButton(IRenderedComponent<UnitProductModal> cut) =>
        cut.Find("[data-testid='pos-item-modal-cancel']");

    private static IElement Input(IRenderedComponent<UnitProductModal> cut) =>
        cut.Find("#unit-product-quantity");

    // The stepper's +/- buttons carry no test id; locating them by icon text breaks
    // silently when copy changes (spec-test-suite-determinism-129), so resolve them
    // structurally relative to the stable input id: wrapper > [button, input, button].
    private static IReadOnlyList<IElement> StepperButtons(IRenderedComponent<UnitProductModal> cut)
    {
        var wrapper = Input(cut).ParentElement!.ParentElement!;
        return wrapper.Children.Where(c => c.TagName == "BUTTON").ToList();
    }

    private static IElement IncrementButton(IRenderedComponent<UnitProductModal> cut) =>
        StepperButtons(cut)[^1];

    private static IElement DecrementButton(IRenderedComponent<UnitProductModal> cut) =>
        StepperButtons(cut)[0];

    private static void ClickAddToCart(IRenderedComponent<UnitProductModal> cut) => AddButton(cut).Click();

    // Defensive-path helper (see OverStockDraft_ShowsError_AndDisablesAdd): the
    // stepper clamps committed values at the available stock, so a draft above stock
    // is unreachable through the UI and can only be produced by direct field access.
    private static void SetDraftQuantity(IRenderedComponent<UnitProductModal> cut, int value)
    {
        var field = typeof(UnitProductModal)
            .GetField("quantity", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(field);
        field!.SetValue(cut.Instance, value);
        cut.Render();
    }

    private IRenderedComponent<UnitProductModal> RenderModal(int stock = 10, decimal price = 5m, string? barcode = "123456", Action<int>? onConfirm = null, Action? onCancel = null)
    {
        return Render<UnitProductModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, MakeUnitProduct(stock, price, barcode))
            .Add(c => c.OnConfirm, EventCallback.Factory.Create<int>(this, d => onConfirm?.Invoke(d)))
            .Add(c => c.OnCancel, EventCallback.Factory.Create(this, () => onCancel?.Invoke())));
    }

    [Fact]
    public void Input_DoesNotRenderLiteralOnfocusAttribute()
    {
        var cut = RenderModal();

        // The CSP-forbidden literal inline handler (onfocus="this.select()") must
        // never come back: the production CSP (script-src 'self') would block it.
        // Blazor's own event wiring renders as "blazor:onfocus=<handler id>" (the
        // select-on-focus interop, spec pos-stock-validation-081) — no inline
        // script, and never a literal " onfocus=" attribute.
        Assert.DoesNotContain(" onfocus=", cut.Markup);
        Assert.DoesNotContain("this.select()", cut.Markup);
    }

    [Fact]
    public async Task OnShow_FocusFlow_InvokesSelectInterop()
    {
        var cut = RenderModal();

        // Loose mode: assert the inputSelect module was imported and selectText
        // was invoked against the stepper's rendered quantity input (same contract
        // as the inventory modals fixed in PR #157). The modal focuses the input
        // exposed by the QuantityStepper primitive (InputElement), so typing
        // replaces the default value instead of appending to it. Filter by module
        // path: the dialog primitive imports modalDialog.js on the same render.
        var import = JSInterop.Invocations["import"].Single(i =>
            (string?)i.Arguments[0] == "./js/inputSelect.js");
        Assert.Equal("./js/inputSelect.js", import.Arguments[0]);
        Assert.Contains(JSInterop.Invocations, i =>
            i.Identifier == "selectText");
    }

    // Select-on-focus beyond the open flow (spec pos-stock-validation-081): when
    // the input regains focus — a click or a tab, e.g. after tapping the stepper
    // buttons — its value is re-selected, so typing replaces it. The modal opts
    // the shared stepper in via SelectOnFocus.
    [Fact]
    public void Input_OnFocus_InvokesSelectInterop()
    {
        var cut = RenderModal();

        Input(cut).Focus();

        Assert.Contains(JSInterop.Invocations, i => i.Identifier == "selectText");
    }

    [Fact]
    public void Shown_RendersDialogSemantics_WithProductNameAsTitle()
    {
        var cut = RenderModal();

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Gaseosa 600ml", cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public void Escape_ClosesDialog()
    {
        var cancelled = false;
        var cut = RenderModal(onCancel: () => cancelled = true);

        cut.Find("[role='dialog']").KeyDown("Escape");

        Assert.True(cancelled);
    }

    [Fact]
    public void Cancel_InvokesOnCancel_WithoutAdding()
    {
        int? confirmed = null;
        bool cancelled = false;
        var cut = RenderModal(onConfirm: d => confirmed = d, onCancel: () => cancelled = true);

        CancelButton(cut).Click();

        Assert.True(cancelled);
        Assert.Null(confirmed);
    }

    [Fact]
    public void Add_InvokesOnConfirm_WithQuantity()
    {
        int? confirmed = null;
        var cut = RenderModal(stock: 10, onConfirm: d => confirmed = d);

        ClickAddToCart(cut);

        Assert.Equal(1, confirmed);
    }

    [Fact]
    public void OutOfStock_DisablesAdd()
    {
        var cut = RenderModal(stock: 0);

        Assert.Contains("Sin Stock", cut.Markup);
        Assert.NotNull(AddButton(cut).GetAttribute("disabled"));
    }

    [Fact]
    public void SinStockBadge_UsesCorrectTokens()
    {
        var cut = RenderModal(stock: 0);

        var badge = cut.FindAll("span").First(s => s.TextContent.Contains("Sin Stock"));

        var classes = badge.GetAttribute("class") ?? "";

        Assert.Contains("bg-error-container", classes);
        Assert.Contains("text-error", classes);
    }

    [Fact]
    public void TypingAboveStock_ClampsAtAvailableStock_OnCommit()
    {
        decimal? confirmed = null;
        var product = MakeUnitProduct(stock: 3);
        _cartState
            .SetupGet(x => x.Items)
            .Returns(new List<CartItem> { MakeUnitItem(product.Id, qty: 2, stock: 3) }.AsReadOnly());

        var cut = Render<UnitProductModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, product)
            .Add(c => c.OnConfirm, EventCallback.Factory.Create<int>(this, d => confirmed = d)));

        // The stepper clamps the committed value at Max (= available stock), so an
        // over-stock draft never reaches the modal through the real UI.
        Input(cut).Change("5");

        Assert.Contains("value=\"1.0\"", cut.Markup);
        Assert.DoesNotContain("Stock insuficiente", cut.Markup);
        Assert.Null(AddButton(cut).GetAttribute("disabled"));

        ClickAddToCart(cut);

        Assert.Equal(1, confirmed);
    }

    // The stepper clamps typed/button values at Max, so entering a quantity above the
    // available stock is unreachable through the real UI. Reflection is the only way
    // to exercise the defensive validation branch (a maxQuantity that shrank after
    // render) — same pattern as WeightEntryModalTest / StorefrontWeightModalTest.
    [Fact]
    public void OverStockDraft_ShowsError_AndDisablesAdd()
    {
        decimal? confirmed = null;
        var product = MakeUnitProduct(stock: 3);
        _cartState
            .SetupGet(x => x.Items)
            .Returns(new List<CartItem> { MakeUnitItem(product.Id, qty: 2, stock: 3) }.AsReadOnly());

        var cut = Render<UnitProductModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, product)
            .Add(c => c.OnConfirm, EventCallback.Factory.Create<int>(this, d => confirmed = d)));

        SetDraftQuantity(cut, 3);

        Assert.Contains("Stock insuficiente. Disponible: 1", cut.Markup);
        Assert.NotNull(AddButton(cut).GetAttribute("disabled"));

        ClickAddToCart(cut);

        Assert.Null(confirmed);
    }

    [Fact]
    public void Stepper_RespectsStockLimit()
    {
        var cut = RenderModal(stock: 3);

        var input = Input(cut);
        Assert.Equal("1.0", input.GetAttribute("value"));

        var incrementBtn = IncrementButton(cut);
        for (int i = 0; i < 4; i++)
        {
            incrementBtn.Click();
        }

        Assert.Equal("3.0", input.GetAttribute("value"));
        Assert.Equal("3", input.GetAttribute("max"));
        Assert.NotNull(IncrementButton(cut).GetAttribute("disabled"));
    }

    [Fact]
    public void Decrement_AtOne_IsDisabledAndNoOp()
    {
        var cut = RenderModal(stock: 3);

        var button = DecrementButton(cut);
        Assert.NotNull(button.GetAttribute("disabled"));

        button.Click();

        Assert.Equal("1.0", Input(cut).GetAttribute("value"));
    }

    // Enter-to-confirm is preserved through the migration: the stepper commits the
    // typed value on Enter and then raises OnEnter, wired to the modal's confirm.
    [Fact]
    public void Enter_InInput_ConfirmsQuantity()
    {
        int? confirmed = null;
        var cut = RenderModal(stock: 10, onConfirm: d => confirmed = d);

        Input(cut).Input("4");
        Input(cut).KeyDown("Enter");

        Assert.Equal(4, confirmed);
    }

    [Fact]
    public void StockInCart_IsSubtracted()
    {
        var product = MakeUnitProduct(stock: 10);
        _cartState
            .SetupGet(x => x.Items)
            .Returns(new List<CartItem> { MakeUnitItem(product.Id, qty: 4, stock: 10) }.AsReadOnly());

        var cut = Render<UnitProductModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, product));

        Assert.Contains("Stock disponible: 6", cut.Markup);
    }

    [Fact]
    public void AvailableStock_ExcludesWeightLines()
    {
        var product = MakeUnitProduct(stock: 10);
        // Weight >= 1 so that the test fails if the unit-type filter is removed
        // (1.5 + 2 would floor to 3, yielding 7 available instead of 8).
        var weightItem = MakeUnitItem(product.Id, qty: 1, stock: 10);
        weightItem.UnitType = CartItem.UnitTypeWeight;
        weightItem.Weight = 1.5m;
        var unitItem = MakeUnitItem(product.Id, qty: 2, stock: 10);
        _cartState
            .SetupGet(x => x.Items)
            .Returns(new List<CartItem> { weightItem, unitItem }.AsReadOnly());

        var cut = Render<UnitProductModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, product));

        Assert.Contains("Stock disponible: 8", cut.Markup);
    }

    [Fact]
    public void ActionButtons_AreInSameRow()
    {
        var cut = RenderModal();

        var addBtn = AddButton(cut);
        var cancelBtn = CancelButton(cut);

        var gridParent = addBtn.ParentElement;
        Assert.NotNull(gridParent);
        Assert.Contains("grid", gridParent.GetAttribute("class"));
        Assert.Same(gridParent, cancelBtn.ParentElement);
    }
}
