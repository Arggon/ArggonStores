namespace ArggonStores.Web.Tests.Components;

public class CheckoutPanelTest : TestContext
{
    private static CartItem MakeItem(decimal price = 10m, int qty = 1, decimal taxRate = 0.21m)
    {
        return new CartItem
        {
            ProductId = Guid.NewGuid(),
            ProductName = "Test",
            UnitType = "Unit",
            UnitPrice = price,
            Quantity = qty,
            LineTotal = price * qty,
            TaxRate = taxRate,
        };
    }

    private static Mock<ICartState> SetupCart(List<CartItem> items)
    {
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items.AsReadOnly());
        cartState.Setup(x => x.GetSubTotal()).Returns(items.Sum(i => i.LineTotal));
        cartState.Setup(x => x.GetTaxTotal()).Returns(items.Sum(i => i.LineTotal * i.TaxRate));
        cartState.Setup(x => x.GetTotal()).Returns(items.Sum(i => i.LineTotal + i.LineTotal * i.TaxRate));
        return cartState;
    }

    [Fact]
    public void ShowsTotals_WhenCartHasItems()
    {
        var items = new List<CartItem> { MakeItem(price: 10m, qty: 2) };
        var cartState = SetupCart(items);

        var cut = RenderComponent<CheckoutPanel>(p => p
            .Add(c => c.CartState, cartState.Object));

        Assert.Contains("$20.00", cut.Markup);
        Assert.Contains("$4.20", cut.Markup);
        Assert.Contains("$24.20", cut.Markup);
    }

    [Fact]
    public void ShowsZeroValues_WhenCartEmpty()
    {
        var items = new List<CartItem>();
        var cartState = SetupCart(items);

        var cut = RenderComponent<CheckoutPanel>(p => p
            .Add(c => c.CartState, cartState.Object));

        Assert.Contains("$0.00", cut.Markup);
    }

    [Fact]
    public void CashTenderedSection_Hidden_WhenZero()
    {
        var items = new List<CartItem> { MakeItem() };
        var cartState = SetupCart(items);

        var cut = RenderComponent<CheckoutPanel>(p => p
            .Add(c => c.CartState, cartState.Object)
            .Add(c => c.CashTendered, 0m));

        Assert.DoesNotContain("Recibido", cut.Markup);
    }

    [Fact]
    public void SufficientCash_ShowsChange()
    {
        var items = new List<CartItem> { MakeItem(price: 10m) };
        var cartState = SetupCart(items);

        var cut = RenderComponent<CheckoutPanel>(p => p
            .Add(c => c.CartState, cartState.Object)
            .Add(c => c.CashTendered, 20m));

        Assert.Contains("$7.90", cut.Markup);
    }

    [Fact]
    public void InsufficientCash_ShowsInsuficiente()
    {
        var items = new List<CartItem> { MakeItem(price: 10m) };
        var cartState = SetupCart(items);

        var cut = RenderComponent<CheckoutPanel>(p => p
            .Add(c => c.CartState, cartState.Object)
            .Add(c => c.CashTendered, 5m));

        Assert.Contains("Insuficiente", cut.Markup);
    }

    [Fact]
    public void PayButton_Disabled_WhenCartEmpty()
    {
        var items = new List<CartItem>();
        var cartState = SetupCart(items);

        var cut = RenderComponent<CheckoutPanel>(p => p
            .Add(c => c.CartState, cartState.Object));

        var button = cut.Find("#pos-pay-now");
        Assert.NotNull(button.GetAttribute("disabled"));
    }

    [Fact]
    public void PayButton_Enabled_WhenCartHasItems()
    {
        var items = new List<CartItem> { MakeItem() };
        var cartState = SetupCart(items);

        var cut = RenderComponent<CheckoutPanel>(p => p
            .Add(c => c.CartState, cartState.Object));

        var button = cut.Find("#pos-pay-now");
        Assert.Null(button.GetAttribute("disabled"));
    }

    [Fact]
    public void PayClick_InvokesCallback()
    {
        var payClicked = false;
        var items = new List<CartItem> { MakeItem() };
        var cartState = SetupCart(items);

        var cut = RenderComponent<CheckoutPanel>(p => p
            .Add(c => c.CartState, cartState.Object)
            .Add(c => c.OnPayClick, EventCallback.Factory.Create(this, () => payClicked = true)));

        cut.Find("#pos-pay-now").Click();

        Assert.True(payClicked);
    }

    [Fact]
    public void SubscribesToOnChange_OnInitialized()
    {
        var items = new List<CartItem>();
        var cartState = SetupCart(items);

        var cut = RenderComponent<CheckoutPanel>(p => p
            .Add(c => c.CartState, cartState.Object));

        cartState.VerifyAdd(m => m.OnChange += It.IsAny<Action>(), Times.Once);
    }
}
