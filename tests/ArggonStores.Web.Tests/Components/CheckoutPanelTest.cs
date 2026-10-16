using Microsoft.Extensions.DependencyInjection;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Components;

public class CheckoutPanelTest : BunitContext
{
    public CheckoutPanelTest()
    {
        // CheckoutPanel hosts the POS customer picker (story-pos-customer-picker).
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IPosCustomerState>(new PosCustomerState());
        Services.AddSingleton(new Mock<IStoreCustomerService>().Object);
    }

    [Fact]
    public void ShowsConsumidorFinal_ByDefault()
    {
        Services.AddSingleton(SetupCart([]).Object);
        var cut = Render<CheckoutPanel>();
        Assert.Contains("Consumidor Final", cut.Find("[data-testid=pos-customer-current]").TextContent);
    }

    private static Mock<ICartState> SetupCart(List<CartItem> items)
    {
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items.AsReadOnly());
        cartState.Setup(x => x.GetSubTotal()).Returns(items.Sum(i => i.LineTotal));
        cartState.Setup(x => x.GetTaxTotal()).Returns(items.Sum(i => i.LineTotal * i.TaxRate));
        cartState.Setup(x => x.AreTaxesEnabled).Returns(true); cartState.Setup(x => x.GetTaxTotal()).Returns(items.Sum(i => i.LineTotal * i.TaxRate));
        cartState.Setup(x => x.GetTotal()).Returns(items.Sum(i => i.LineTotal + i.LineTotal * i.TaxRate));
        return cartState;
    }

    [Fact]
    public void ShowsTotals_WhenCartHasItems()
    {
        var items = new List<CartItem> { MakePosItem(name: "Test", price: 10m, qty: 2, stock: 0m, barcode: null) };
        var cartState = SetupCart(items);

        Services.AddSingleton(cartState.Object);

        var cut = Render<CheckoutPanel>();

        Assert.Contains("$20,00", cut.Markup);
        Assert.Contains("$4,20", cut.Markup);
        Assert.Contains("$24,20", cut.Markup);
    }

    // Tax kill-switch (task-flag-disable-taxes): with Features:Taxes:Enabled off the
    // "Impuesto" row hides; subtotal and total keep rendering.
    [Fact]
    public void HidesImpuestoRow_WhenTaxesDisabled()
    {
        var items = new List<CartItem> { MakePosItem(name: "Test", price: 10m, qty: 2, stock: 0m, barcode: null) };
        var cartState = SetupCart(items);
        cartState.Setup(x => x.AreTaxesEnabled).Returns(false);

        Services.AddSingleton(cartState.Object);

        var cut = Render<CheckoutPanel>();

        Assert.DoesNotContain("Impuesto", cut.Markup);
        Assert.Contains("Subtotal", cut.Markup);
        Assert.Contains("Total", cut.Markup);
    }

    [Fact]
    public void ShowsZeroValues_WhenCartEmpty()
    {
        var items = new List<CartItem>();
        var cartState = SetupCart(items);

        Services.AddSingleton(cartState.Object);

        var cut = Render<CheckoutPanel>();

        Assert.Contains("$0,00", cut.Markup);
    }

    [Fact]
    public void PayButton_Disabled_WhenCartEmpty()
    {
        var items = new List<CartItem>();
        var cartState = SetupCart(items);

        Services.AddSingleton(cartState.Object);

        var cut = Render<CheckoutPanel>();

        var button = cut.Find("#pos-pay-now");
        Assert.NotNull(button.GetAttribute("disabled"));
    }

    [Fact]
    public void PayButton_Enabled_WhenCartHasItems()
    {
        var items = new List<CartItem> { MakePosItem(name: "Test", stock: 0m, barcode: null) };
        var cartState = SetupCart(items);

        Services.AddSingleton(cartState.Object);

        var cut = Render<CheckoutPanel>();

        var button = cut.Find("#pos-pay-now");
        Assert.Null(button.GetAttribute("disabled"));
    }

    [Fact]
    public void PayClick_InvokesCallback()
    {
        var payClicked = false;
        var items = new List<CartItem> { MakePosItem(name: "Test", stock: 0m, barcode: null) };
        var cartState = SetupCart(items);

        Services.AddSingleton(cartState.Object);

        var cut = Render<CheckoutPanel>(p => p
            .Add(c => c.OnPayClick, EventCallback.Factory.Create(this, () => payClicked = true)));

        cut.Find("#pos-pay-now").Click();

        Assert.True(payClicked);
    }

    [Fact]
    public void SubscribesToOnChange_OnInitialized()
    {
        var items = new List<CartItem>();
        var cartState = SetupCart(items);

        Services.AddSingleton(cartState.Object);

        var cut = Render<CheckoutPanel>();

        cartState.VerifyAdd(m => m.OnChange += It.IsAny<Action>(), Times.Once);
    }

    [Fact]
    public async Task UnsubscribesFromOnChange_OnDispose()
    {
        var items = new List<CartItem>();
        var cartState = SetupCart(items);

        Services.AddSingleton(cartState.Object);

        var cut = Render<CheckoutPanel>();

        await DisposeComponentsAsync();

        cartState.VerifyRemove(m => m.OnChange -= It.IsAny<Action>(), Times.Once);
    }
}
