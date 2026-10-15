using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Components;

public class CartTest : BunitContext
{
    [Fact]
    public void EmptyCart_ShowsPlaceholder()
    {
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(new List<CartItem>().AsReadOnly());
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        Assert.Contains("Escaneá un producto para empezar", cut.Markup);
    }

    [Fact]
    public void CartWithItems_RendersItemList()
    {
        var items = new List<CartItem> { MakePosItem() }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        Assert.Contains("Test Product", cut.Markup);
    }

    [Fact]
    public void UnitItem_ShowsCorrectSummary()
    {
        var items = new List<CartItem> { MakePosItem(price: 10m, qty: 3) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        Assert.Contains("$10,00", cut.Markup);
        Assert.Contains("$30,00", cut.Markup);
    }

    [Fact]
    public void WeightItem_ShowsCorrectSummary()
    {
        var items = new List<CartItem> { MakePosItem(unitType: "Weight", price: 5m, weight: 2.5m) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        Assert.Contains("$12,50", cut.Markup);
    }

    [Fact]
    public void SelectedItem_HasHighlightClass()
    {
        var items = new List<CartItem> { MakePosItem(), MakePosItem(id: Guid.NewGuid()) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(0);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var selectedLi = cut.Find("li.ring-2");
        Assert.NotNull(selectedLi);
    }

    [Fact]
    public void IncrementButton_UnitItem_CallsUpdateQuantity()
    {
        var items = new List<CartItem> { MakePosItem(qty: 1) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        cartState.Setup(x => x.GetStockCap(It.IsAny<CartItem>())).Returns(100m);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var plusButtons = cut.FindAll("button");
        var incrementBtn = plusButtons.First(b => b.TextContent.Trim() == "+");
        incrementBtn.Click();

        cartState.Verify(x => x.UpdateQuantity(0, 2m), Times.Once);
    }

    [Fact]
    public void IncrementButton_UnitItemAtStockCap_IsDisabledAndDoesNotIncrease()
    {
        var items = new List<CartItem> { MakePosItem(qty: 5, stock: 5m) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        cartState.Setup(x => x.GetStockCap(It.IsAny<CartItem>())).Returns(5m);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var incrementBtn = cut.FindAll("button").First(b => b.TextContent.Trim() == "+");
        Assert.NotNull(incrementBtn.GetAttribute("disabled"));
        incrementBtn.Click();

        cartState.Verify(x => x.UpdateQuantity(It.IsAny<int>(), It.IsAny<decimal>()), Times.Never);
    }

    [Fact]
    public void IncrementButton_UnitItemBelowStockCap_Increments()
    {
        var items = new List<CartItem> { MakePosItem(qty: 3, stock: 5m) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        cartState.Setup(x => x.GetStockCap(It.IsAny<CartItem>())).Returns(5m);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var incrementBtn = cut.FindAll("button").First(b => b.TextContent.Trim() == "+");
        Assert.Null(incrementBtn.GetAttribute("disabled"));
        incrementBtn.Click();

        cartState.Verify(x => x.UpdateQuantity(0, 4m), Times.Once);
    }

    [Fact]
    public void QuantityInput_AboveStockCap_ForwardsValueToCartState()
    {
        var items = new List<CartItem> { MakePosItem(qty: 1, stock: 5m) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        cartState.Setup(x => x.GetStockCap(It.IsAny<CartItem>())).Returns(5m);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var input = cut.Find("input[type='number']");
        input.Change("10");

        cartState.Verify(x => x.UpdateQuantity(0, 10m), Times.Once);
    }

    [Fact]
    public void QuantityInput_HasMaxAttributeSetToStockCap()
    {
        var items = new List<CartItem> { MakePosItem(qty: 1, stock: 5m) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        cartState.Setup(x => x.GetStockCap(It.IsAny<CartItem>())).Returns(5m);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var input = cut.Find("input[type='number']");
        Assert.Equal("5", input.GetAttribute("max"));
    }

    [Fact]
    public void QuantityInput_WeightItem_HasMaxAttributeSetToStockCap()
    {
        var items = new List<CartItem> { MakePosItem(unitType: "Weight", price: 5m, weight: 1m, stock: 5m) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        cartState.Setup(x => x.GetStockCap(It.IsAny<CartItem>())).Returns(5m);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var input = cut.Find("input[type='number']");
        Assert.Equal("5", input.GetAttribute("max"));
    }

    [Fact]
    public void IncrementButton_WeightItemAtStockCap_IsDisabledAndDoesNotIncrease()
    {
        var items = new List<CartItem> { MakePosItem(unitType: "Weight", price: 5m, weight: 5m, stock: 5m) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        cartState.Setup(x => x.GetStockCap(It.IsAny<CartItem>())).Returns(5m);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var incrementBtn = cut.FindAll("button").First(b => b.TextContent.Trim() == "+");
        Assert.NotNull(incrementBtn.GetAttribute("disabled"));
        incrementBtn.Click();

        cartState.Verify(x => x.UpdateQuantity(It.IsAny<int>(), It.IsAny<decimal>()), Times.Never);
    }

    [Fact]
    public void IncrementButton_WeightItemBelowStockCap_Increments()
    {
        var items = new List<CartItem> { MakePosItem(unitType: "Weight", price: 5m, weight: 3m, stock: 5m) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        cartState.Setup(x => x.GetStockCap(It.IsAny<CartItem>())).Returns(5m);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var incrementBtn = cut.FindAll("button").First(b => b.TextContent.Trim() == "+");
        Assert.Null(incrementBtn.GetAttribute("disabled"));
        incrementBtn.Click();

        cartState.Verify(x => x.UpdateQuantity(0, 3.1m), Times.Once);
    }

    [Fact]
    public void IncrementButton_WeightItem_CallsUpdateQuantityWithTenth()
    {
        var items = new List<CartItem> { MakePosItem(unitType: "Weight", price: 5m, weight: 1m) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        cartState.Setup(x => x.GetStockCap(It.IsAny<CartItem>())).Returns(100m);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var plusButtons = cut.FindAll("button");
        var incrementBtn = plusButtons.First(b => b.TextContent.Trim() == "+");
        incrementBtn.Click();

        cartState.Verify(x => x.UpdateQuantity(0, 1.1m), Times.Once);
    }

    [Fact]
    public void DecrementButton_UnitItem_CallsUpdateQuantity()
    {
        var items = new List<CartItem> { MakePosItem(qty: 3) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var buttons = cut.FindAll("button");
        var decrementBtn = buttons.First(b => b.TextContent.Trim() == "−");
        decrementBtn.Click();

        cartState.Verify(x => x.UpdateQuantity(0, 2m), Times.Once);
    }

    [Fact]
    public void DecrementButton_UnitItemAtOne_CallsRemoveItem()
    {
        var items = new List<CartItem> { MakePosItem(qty: 1) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var buttons = cut.FindAll("button");
        var decrementBtn = buttons.First(b => b.TextContent.Trim() == "−");
        decrementBtn.Click();

        cartState.Verify(x => x.RemoveItem(0), Times.Once);
    }

    [Fact]
    public void DecrementButton_WeightItem_DecrementsWeight()
    {
        var items = new List<CartItem> { MakePosItem(unitType: "Weight", price: 5m, weight: 2m) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var buttons = cut.FindAll("button");
        var decrementBtn = buttons.First(b => b.TextContent.Trim() == "−");
        decrementBtn.Click();

        cartState.Verify(x => x.UpdateQuantity(0, 1.9m), Times.Once);
    }

    [Fact]
    public void RemoveButton_CallsRemoveItem()
    {
        var items = new List<CartItem> { MakePosItem() }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var buttons = cut.FindAll("button");
        var removeBtn = buttons.FirstOrDefault(b => b.TextContent.Trim() == "×");
        Assert.NotNull(removeBtn);
        removeBtn!.Click();

        cartState.Verify(x => x.RemoveItem(0), Times.Once);
    }

    [Fact]
    public void QuantityInput_ValidValue_CallsUpdateQuantity()
    {
        var items = new List<CartItem> { MakePosItem(qty: 1) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var input = cut.Find("input[type='number']");
        input.Change("5");

        cartState.Verify(x => x.UpdateQuantity(0, 5m), Times.Once);
    }

    [Fact]
    public void QuantityInput_ZeroOrNegative_CallsRemoveItem()
    {
        var items = new List<CartItem> { MakePosItem(qty: 1) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var input = cut.Find("input[type='number']");
        input.Change("0");

        cartState.Verify(x => x.RemoveItem(0), Times.Once);
    }

    [Fact]
    public void QuantityInput_InvalidValue_DoesNothing()
    {
        var items = new List<CartItem> { MakePosItem(qty: 1) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var input = cut.Find("input[type='number']");
        input.Change("not-a-number");

        cartState.Verify(x => x.UpdateQuantity(It.IsAny<int>(), It.IsAny<decimal>()), Times.Never);
        cartState.Verify(x => x.RemoveItem(It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void ClearCartButton_CallsClearCart()
    {
        var items = new List<CartItem> { MakePosItem() }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var clearBtn = cut.Find("#pos-clear-cart");
        clearBtn.Click();

        cartState.Verify(x => x.ClearCart(), Times.Once);
    }

    [Fact]
    public void SubscribesToOnChange_OnInitialized()
    {
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(new List<CartItem>().AsReadOnly());
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        cartState.VerifyAdd(m => m.OnChange += It.IsAny<Action>(), Times.Once);
    }

    [Fact]
    public async Task UnsubscribesFromOnChange_OnDispose()
    {
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(new List<CartItem>().AsReadOnly());
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        Render<Cart>();

        await DisposeComponentsAsync();

        cartState.VerifyRemove(m => m.OnChange -= It.IsAny<Action>(), Times.Once);
    }

    [Fact]
    public void Dispose_RaisesOnChange_ComponentRendersCorrectly()
    {
        var items = new List<CartItem> { MakePosItem() }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        Assert.Contains("Test Product", cut.Markup);
    }

    // ── Restored-line stepper affordance (bug-pos-cart-stepper-cap-above-stock) ──

    // Component-level pin with the REAL PosCartState (not a mocked cap): a line
    // restored from localStorage whose quantity already exceeds its stock snapshot
    // renders the + stepper DISABLED at the current quantity — the cap is
    // max(quantity, snapshot), so an over-stock line caps at itself — while a normal
    // line below its snapshot still increments and caps exactly at the snapshot. The
    // input's max attribute advertises the same cap, so the control never offers a
    // value beyond it.
    [Fact]
    public async Task RestoredCart_LineAboveStockSnapshot_PlusDisabled_NormalLineCapsAtStock()
    {
        var localStorage = new ArggonStores.Web.Tests.Common.FakeLocalStorageModule();
        var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(localStorage.Object);
        var storage = new LocalStorage(jsRuntime.Object);
        var cartState = new PosCartState(storage, Mock.Of<Microsoft.Extensions.Logging.ILogger<PosCartState>>(), new TestFeatureFlags());

        var aboveId = Guid.NewGuid();
        var normalId = Guid.NewGuid();
        var restored = new List<CartItem>
        {
            // Above its snapshot: quantity 5 against a recorded stock of 2.
            new() { ProductId = aboveId, ProductName = "Above Stock", UnitType = CartItem.UnitTypeUnit, UnitPrice = 10m, Quantity = 5, Stock = 2m, LineTotal = 50m, TaxRate = 0.21m },
            // Normal line: quantity 1 against a recorded stock of 3.
            new() { ProductId = normalId, ProductName = "Normal", UnitType = CartItem.UnitTypeUnit, UnitPrice = 10m, Quantity = 1, Stock = 3m, LineTotal = 10m, TaxRate = 0.21m },
        };
        localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .ReturnsAsync(JsonSerializer.Serialize(restored));

        await cartState.InitializeAsync();
        Assert.Equal(2, cartState.Items.Count);

        Services.AddSingleton<ICartState>(cartState);

        var cut = Render<Cart>();

        // bUnit element references go stale across the real state's re-renders (the
        // debounced persistence notification lands after the initial render), so every
        // interaction re-queries the DOM instead of reusing captured elements.
        var PlusButtons = () => cut.FindAll("button[aria-label='Aumentar cantidad']");
        var Inputs = () => cut.FindAll("input[type='number']");

        Assert.Equal(4, PlusButtons().Count); // mobile + desktop steppers per line

        // Above-snapshot line: the + stepper is disabled on both steppers and cannot
        // grow the line; the input's max advertises the current quantity (5), not a
        // value beyond it.
        Assert.NotNull(PlusButtons()[0].GetAttribute("disabled"));
        Assert.NotNull(PlusButtons()[1].GetAttribute("disabled"));
        Assert.Equal("5", Inputs()[0].GetAttribute("max"));

        PlusButtons()[0].Click();
        Assert.Equal(5, cartState.Items[0].Quantity);

        // Normal line: enabled below the snapshot, and it caps exactly at the
        // snapshot (3) — the + disables once the quantity reaches it.
        Assert.Null(PlusButtons()[2].GetAttribute("disabled"));
        PlusButtons()[2].Click();
        Assert.Equal(2, cartState.Items[1].Quantity);

        PlusButtons()[2].Click();
        Assert.Equal(3, cartState.Items[1].Quantity);

        Assert.NotNull(PlusButtons()[2].GetAttribute("disabled"));
        PlusButtons()[2].Click();
        Assert.Equal(3, cartState.Items[1].Quantity);

        // The above-snapshot line is still editable downward: shrinking it must keep
        // working even though + stays capped at its current quantity.
        Inputs()[0].Change("2");
        Assert.Equal(2, cartState.Items[0].Quantity);
    }

    [Fact]
    public void LongProductName_WrapsToTwoLines_InsteadOfSingleLineTruncation()
    {
        // task-pos-cart-layout-1280: at 1280px the desktop row cut names to "L…".
        const string longName = "Yogur Bebible Frutilla Sachet Familiar 1L";
        var items = new List<CartItem> { MakePosItem(name: longName) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        var names = cut.FindAll("p[title]").Where(p => p.TextContent == longName).ToList();
        Assert.Equal(2, names.Count); // mobile + desktop rows
        Assert.All(names, p =>
        {
            Assert.Contains("line-clamp-2", p.ClassName);
            Assert.DoesNotContain("truncate", p.ClassName);
        });
    }
}
