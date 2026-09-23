using System.Reflection;

using AngleSharp.Dom;

using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Decimal assertions here ("0.1", "$1.00", etc.) rely on the invariant culture
/// fixed process-wide by <see cref="TestCulture.NormalizeToInvariantCulture"/>.
/// The modal delegates number entry to the shared <c>QuantityStepper</c>: typed
/// values commit on change/blur/Enter (snapped to the canonical 0.01 kg grid — up
/// to 2 decimals — clamped at the available stock), while confirm/cancel stay
/// owned by the modal.
/// </summary>
public class WeightEntryModalTest : BunitContext
{
    private readonly Mock<ICartState> _cartState;

    private readonly Mock<IKeyboardShortcutService> _keyboardShortcutService;

    public WeightEntryModalTest()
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

    private static ProductDto MakeWeightProduct(decimal stock = 5m, decimal price = 5m)
    {
        return new ProductDto
        {
            Id = Guid.NewGuid(),
            Name = "Manzanas",
            Barcode = "123456",
            UnitType = "Weight",
            Price = price,
            Stock = stock,
            MinStock = 5,
        };
    }

    private static CartItem MakeWeightItem(Guid productId, decimal weight, decimal stock)
    {
        return new CartItem
        {
            ProductId = productId,
            ProductName = "Manzanas",
            Barcode = "123456",
            UnitType = "Weight",
            UnitPrice = 5m,
            Quantity = 1,
            Weight = weight,
            LineTotal = 5m * weight,
            Stock = stock,
        };
    }

    private static IElement AddButton(IRenderedComponent<WeightEntryModal> cut) =>
        // Issue #25: robust selectors (data-testid) instead of raw button text,
        // following sibling issues #338 / #318.
        cut.Find("[data-testid='pos-item-modal-confirm']");

    private static IElement CancelButton(IRenderedComponent<WeightEntryModal> cut) =>
        cut.Find("[data-testid='pos-item-modal-cancel']");

    private static IElement Input(IRenderedComponent<WeightEntryModal> cut) =>
        cut.Find("#weight-entry-input");

    // The stepper's +/- buttons carry no test id; locating them by icon text breaks
    // silently when copy changes (spec-test-suite-determinism-129), so resolve them
    // structurally relative to the stable input id: wrapper > [button, input, button].
    private static IReadOnlyList<IElement> StepperButtons(IRenderedComponent<WeightEntryModal> cut)
    {
        var wrapper = Input(cut).ParentElement!.ParentElement!;
        return wrapper.Children.Where(c => c.TagName == "BUTTON").ToList();
    }

    private static IElement IncrementButton(IRenderedComponent<WeightEntryModal> cut) =>
        StepperButtons(cut)[^1];

    private static IElement DecrementButton(IRenderedComponent<WeightEntryModal> cut) =>
        StepperButtons(cut)[0];

    private static void ClickAddToCart(IRenderedComponent<WeightEntryModal> cut) => AddButton(cut).Click();

    // Defensive-path helper (see OverStockDraft_ShowsError_AndDisablesAdd): the
    // stepper clamps committed values at the available stock, so a draft above stock
    // is unreachable through the UI and can only be produced by direct field access.
    private static void SetDraftWeight(IRenderedComponent<WeightEntryModal> cut, decimal value)
    {
        var field = typeof(WeightEntryModal)
            .GetField("draftWeight", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(field);
        field!.SetValue(cut.Instance, value);
        cut.Render();
    }

    private IRenderedComponent<WeightEntryModal> RenderModal(decimal stock = 5m, decimal price = 5m, Action<decimal>? onConfirm = null, Action? onCancel = null)
    {
        return Render<WeightEntryModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, MakeWeightProduct(stock, price))
            .Add(c => c.OnConfirm, EventCallback.Factory.Create<decimal>(this, d => onConfirm?.Invoke(d)))
            .Add(c => c.OnCancel, EventCallback.Factory.Create(this, () => onCancel?.Invoke())));
    }

    [Fact]
    public void Shown_RendersDialogSemantics_WithProductNameAsTitle()
    {
        var cut = RenderModal();

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Manzanas", cut.Find($"#{labelledBy}").TextContent.Trim());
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
    public void ModalMarkup_DoesNotLeakRazorCommentsAsAttributes()
    {
        // Regression (bug-storefront-crash-on-weight-entry-and-checkout): a Razor
        // comment inside the QuantityStepper attribute list compiled into a literal
        // DOM attribute — harmless in bUnit, but the real browser throws
        // InvalidCharacterError on setAttribute and the whole renderer crashes.
        var cut = RenderModal(stock: 5m);

        Assert.DoesNotContain("@*", cut.Markup);
    }

    [Fact]
    public void AvailableStock_IsDisplayed()
    {
        var product = MakeWeightProduct(stock: 5m);

        var cut = Render<WeightEntryModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, product));

        Assert.Contains("Disponible: 5 kg", cut.Markup);
        Assert.Contains("En Stock", cut.Markup);
    }

    [Fact]
    public void StockAlreadyInCart_IsSubtracted()
    {
        var product = MakeWeightProduct(stock: 5m);
        _cartState
            .SetupGet(x => x.Items)
            .Returns(new List<CartItem> { MakeWeightItem(product.Id, weight: 2m, stock: 5m) }.AsReadOnly());

        var cut = Render<WeightEntryModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, product));

        Assert.Contains("Disponible: 3 kg", cut.Markup);
    }

    [Fact]
    public void TypingAboveStock_ClampsAtAvailableStock_OnCommit()
    {
        decimal? confirmed = null;
        var cut = RenderModal(stock: 5m, price: 10m, onConfirm: d => confirmed = d);

        // The stepper clamps the committed value at Max (= available stock), so an
        // over-stock draft never reaches the modal through the real UI.
        Input(cut).Change("6");

        Assert.Contains("value=\"5.0\"", cut.Markup);
        Assert.DoesNotContain("Stock insuficiente", cut.Markup);
        Assert.Null(AddButton(cut).GetAttribute("disabled"));

        ClickAddToCart(cut);

        Assert.Equal(5m, confirmed);
    }

    // The stepper clamps typed/button values at Max, so entering a weight above the
    // available stock is unreachable through the real UI. Reflection is the only way
    // to exercise the defensive validation branch (a maxWeight that shrank after
    // render) — same pattern as StorefrontWeightModalTest.
    [Fact]
    public void OverStockDraft_ShowsError_AndDisablesAdd()
    {
        decimal? confirmed = null;
        var cut = RenderModal(stock: 5m, price: 10m, onConfirm: d => confirmed = d);

        SetDraftWeight(cut, 6m);

        Assert.Contains("Stock insuficiente. Disponible: 5 kg", cut.Markup);
        Assert.NotNull(AddButton(cut).GetAttribute("disabled"));

        ClickAddToCart(cut);

        Assert.Null(confirmed);
    }

    [Fact]
    public void OutOfStock_ShowsSinStockBadge_AndDisablesAdd()
    {
        var product = MakeWeightProduct(stock: 5m);
        _cartState
            .SetupGet(x => x.Items)
            .Returns(new List<CartItem> { MakeWeightItem(product.Id, weight: 5m, stock: 5m) }.AsReadOnly());

        var cut = Render<WeightEntryModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, product));

        Assert.Contains("Sin Stock", cut.Markup);
        Assert.DoesNotContain("En Stock", cut.Markup);
        Assert.NotNull(AddButton(cut).GetAttribute("disabled"));
    }

    [Fact]
    public void Stepper_RespectsStockLimit()
    {
        var product = MakeWeightProduct(stock: 5m);

        var cut = Render<WeightEntryModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, product));

        var incrementBtn = IncrementButton(cut);
        for (int i = 0; i < 100; i++)
        {
            incrementBtn.Click();
        }

        var input = Input(cut);
        Assert.Equal("5.0", input.GetAttribute("value"));
        Assert.Equal("5", input.GetAttribute("max"));
        Assert.NotNull(IncrementButton(cut).GetAttribute("disabled"));
    }

    [Fact]
    public void TypingMultiDigitWeight_PreservesRawText_AndConfirmsWeight()
    {
        decimal? confirmed = null;
        var cut = RenderModal(stock: 100m, price: 10m, onConfirm: d => confirmed = d);

        // Mid-edit: raw text preserved, nothing committed yet.
        Input(cut).Input("15");
        Assert.Contains("value=\"15\"", cut.Markup);
        Assert.Contains("$0.00", cut.Markup);

        // Commit (blur) snaps the draft and updates the subtotal.
        Input(cut).Blur();
        Assert.Contains("$150.00", cut.Markup);

        ClickAddToCart(cut);

        Assert.Equal(15m, confirmed);
    }

    [Fact]
    public void AppendingDigit_KeepsFullNumber()
    {
        decimal? confirmed = null;
        var cut = RenderModal(stock: 100m, price: 10m, onConfirm: d => confirmed = d);

        var input = Input(cut);
        input.Input("8");
        input.Input("81");

        Assert.Contains("value=\"81\"", cut.Markup);

        input.Blur();
        Assert.Contains("$810.00", cut.Markup);

        ClickAddToCart(cut);

        Assert.Equal(81m, confirmed);
    }

    [Fact]
    public void DecimalWeight_ParsesWithInvariantCulture()
    {
        decimal? confirmed = null;
        var cut = RenderModal(stock: 5m, price: 10m, onConfirm: d => confirmed = d);

        Input(cut).Change("1.5");

        Assert.Contains("value=\"1.5\"", cut.Markup);
        Assert.Contains("$15.00", cut.Markup);

        ClickAddToCart(cut);

        Assert.Equal(1.5m, confirmed);
    }

    [Fact]
    public void TypedTwoDecimalWeight_IsAcceptedUnchanged_AndConfirmsExact()
    {
        decimal? confirmed = null;
        var cut = RenderModal(stock: 5m, price: 10m, onConfirm: d => confirmed = d);

        // 1.75 is on the canonical 0.01 kg grid (up to 2 decimals, the rule the server
        // enforces via CartItem.IsWithinDecimalPlaces): committed and confirmed as typed.
        Input(cut).Change("1.75");

        Assert.Contains("value=\"1.75\"", cut.Markup);
        Assert.Contains("$17.50", cut.Markup);

        ClickAddToCart(cut);

        Assert.Equal(1.75m, confirmed);
    }

    [Fact]
    public void TypedOffGridWeight_SnapsToCanonicalGrid_AndConfirmsSnapped()
    {
        decimal? confirmed = null;
        var cut = RenderModal(stock: 5m, price: 10m, onConfirm: d => confirmed = d);

        // 1.555 has 3 decimal places; the stepper snaps midpoints away from zero
        // onto the canonical 0.01 kg grid on commit.
        Input(cut).Change("1.555");

        Assert.Contains("value=\"1.56\"", cut.Markup);
        Assert.Contains("$15.60", cut.Markup);

        ClickAddToCart(cut);

        Assert.Equal(1.56m, confirmed);
    }

    [Fact]
    public void IncrementButton_UpdatesInputText()
    {
        var cut = RenderModal(stock: 5m, price: 10m);

        IncrementButton(cut).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("value=\"0.1\"", cut.Markup);
            Assert.Contains("$1.00", cut.Markup);
        });
    }

    [Fact]
    public void IncrementAfterTyping_SyncsInputText()
    {
        var cut = RenderModal(stock: 5m, price: 10m);

        Input(cut).Change("1");
        IncrementButton(cut).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("value=\"1.1\"", cut.Markup);
            Assert.Contains("$11.00", cut.Markup);
        });
    }

    [Fact]
    public void Decrement_AtZero_IsDisabledAndClamps()
    {
        var cut = RenderModal(stock: 5m, price: 10m);

        var button = DecrementButton(cut);
        Assert.NotNull(button.GetAttribute("disabled"));

        button.Click();

        Assert.Contains("value=\"0.0\"", cut.Markup);
    }

    [Fact]
    public void Cancelar_InvokesOnCancel_WithoutAdding()
    {
        decimal? confirmed = null;
        bool cancelled = false;
        var cut = RenderModal(stock: 5m, price: 10m, onConfirm: d => confirmed = d, onCancel: () => cancelled = true);

        Input(cut).Change("3");

        CancelButton(cut).Click();

        Assert.True(cancelled);
        Assert.Null(confirmed);
    }

    [Fact]
    public void ActionButtons_AreInSameRow()
    {
        var cut = RenderModal(stock: 5m, price: 10m);

        var addBtn = AddButton(cut);
        var cancelBtn = CancelButton(cut);

        var gridParent = addBtn.ParentElement;
        Assert.NotNull(gridParent);
        Assert.Contains("grid", gridParent.GetAttribute("class"));
        Assert.Same(gridParent, cancelBtn.ParentElement);
    }
}
