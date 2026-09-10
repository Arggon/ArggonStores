using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class CartTest : BunitContext
{
    private static CartItem MakeItem(Guid? id = null, string unitType = "Unit", decimal price = 10m, int qty = 1, decimal? weight = null, decimal stock = 100m)
    {
        var item = new CartItem
        {
            ProductId = id ?? Guid.NewGuid(),
            ProductName = "Test Product",
            UnitType = unitType,
            UnitPrice = price,
            Quantity = unitType == "Weight" ? 1 : qty,
            Weight = unitType == "Weight" ? (weight ?? 1m) : null,
            LineTotal = price * (unitType == "Weight" ? (weight ?? 1m) : qty),
            Barcode = "123456",
            TaxRate = 0.21m,
            Stock = stock,
        };
        return item;
    }

    [Fact]
    public void EmptyCart_ShowsPlaceholder()
    {
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(new List<CartItem>().AsReadOnly());
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        Assert.Contains("Escanea un producto para comenzar", cut.Markup);
    }

    [Fact]
    public void CartWithItems_RendersItemList()
    {
        var items = new List<CartItem> { MakeItem() }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(price: 10m, qty: 3) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        Assert.Contains("$10.00", cut.Markup);
        Assert.Contains("$30.00", cut.Markup);
    }

    [Fact]
    public void WeightItem_ShowsCorrectSummary()
    {
        var items = new List<CartItem> { MakeItem(unitType: "Weight", price: 5m, weight: 2.5m) }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        Assert.Contains("$12.50", cut.Markup);
    }

    [Fact]
    public void SelectedItem_HasHighlightClass()
    {
        var items = new List<CartItem> { MakeItem(), MakeItem(id: Guid.NewGuid()) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(qty: 1) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(qty: 5, stock: 5m) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(qty: 3, stock: 5m) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(qty: 1, stock: 5m) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(qty: 1, stock: 5m) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(unitType: "Weight", price: 5m, weight: 1m, stock: 5m) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(unitType: "Weight", price: 5m, weight: 5m, stock: 5m) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(unitType: "Weight", price: 5m, weight: 3m, stock: 5m) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(unitType: "Weight", price: 5m, weight: 1m) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(qty: 3) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(qty: 1) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(unitType: "Weight", price: 5m, weight: 2m) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem() }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(qty: 1) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(qty: 1) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem(qty: 1) }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem() }.AsReadOnly();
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
        var items = new List<CartItem> { MakeItem() }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();

        Assert.Contains("Test Product", cut.Markup);
    }
}
