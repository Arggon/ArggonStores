using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Pages;








public class StorefrontCartEditingTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly List<CartItem> _trackedItems = new();

    public StorefrontCartEditingTest()
    {
        _cartState = CreateCartState(_trackedItems);
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());

        this.RegisterStorefrontServices(cartState: _cartState.Object);
    }

    private IRenderedComponent<Storefront> RenderWithItems(params CartItem[] items)
    {
        _trackedItems.AddRange(items);
        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains(items[0].ProductName, cut.Markup));
        return cut;
    }

    [Fact]
    public void WeightLine_PlusButton_StepsTenthKilo()
    {


        var item = MakeItem(quantity: 0.5m, stock: 3m);
        var cut = RenderWithItems(item);

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Aumentar cantidad']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 0.6m), Times.Once));
        cut.WaitForAssertion(() => Assert.Contains("$6,78", cut.Find("aside").TextContent));
        Assert.Equal(0.6m, _trackedItems.Single(i => i.ProductId == item.ProductId).Quantity);
    }

    [Fact]
    public void WeightLine_InputEdit_AcceptsTwoDecimals()
    {


        var item = MakeItem(quantity: 0.5m, stock: 3m);
        var cut = RenderWithItems(item);

        cut.Find($"#cart-qty-{item.ProductId}").Input("1.75");
        cut.Find($"#cart-qty-{item.ProductId}").Blur();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 1.75m), Times.Once));
        cut.WaitForAssertion(() =>
        {
            Assert.Contains("1.75", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value"));
            Assert.Contains("kg", cut.Find($"div[data-testid='cart-line-{item.ProductId}']").TextContent);
        });
    }

    [Fact]
    public void WeightLine_InputEdit_SnapsBeyondTwoDecimals()
    {


        var item = MakeItem(quantity: 0.5m, stock: 3m);
        var cut = RenderWithItems(item);

        cut.Find($"#cart-qty-{item.ProductId}").Input("1.555");
        cut.Find($"#cart-qty-{item.ProductId}").Blur();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 1.56m), Times.Once));
        cut.WaitForAssertion(() =>
        {
            Assert.Contains("1.56", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value"));
            Assert.Contains("kg", cut.Find($"div[data-testid='cart-line-{item.ProductId}']").TextContent);
        });
    }

    [Fact]
    public void WeightLine_DecrementButton_StepsTenthKilo()
    {


        var item = MakeItem(quantity: 0.5m);
        var cut = RenderWithItems(item);

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Disminuir cantidad']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 0.4m), Times.Once));
        Assert.Equal(0.4m, _trackedItems.Single(i => i.ProductId == item.ProductId).Quantity);
    }

    [Fact]
    public void WeightLine_InputAboveStock_ClampsToStock()
    {


        var item = MakeItem(quantity: 0.5m, stock: 3);
        var cut = RenderWithItems(item);

        Assert.Equal("3", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("max"));

        cut.Find($"#cart-qty-{item.ProductId}").Input("5");
        cut.Find($"#cart-qty-{item.ProductId}").Blur();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 3m), Times.Once));
    }

    [Fact]
    public void UnitLine_PlusButton_StepsByOne()
    {
        var item = MakeItem(name: "Pan", quantity: 2, unitType: CartItem.UnitTypeUnit, stock: 3m);
        var cut = RenderWithItems(item);

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Aumentar cantidad']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 3m), Times.Once));
    }










    [Fact]
    public void ZeroStockUnitLine_CapsAtCurrentQuantity_NoGrowth_StillEditable()
    {
        var item = MakeItem(name: "Pan", quantity: 3, unitType: CartItem.UnitTypeUnit, stock: 0);
        var cut = RenderWithItems(item);
        var line = $"div[data-testid='cart-line-{item.ProductId}']";
        var input = cut.Find($"#cart-qty-{item.ProductId}");

        Assert.Equal("3", input.GetAttribute("max"));
        Assert.True(cut.Find($"{line} button[aria-label='Aumentar cantidad']").HasAttribute("disabled"));

        input.Input("5");
        input.Blur();


        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, It.IsAny<decimal>()), Times.Never));
        Assert.Equal("3", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value"));


        cut.Find($"{line} button[aria-label='Disminuir cantidad']").Click();
        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 2m), Times.Once));
        Assert.NotNull(cut.Find($"{line} button[data-testid='cart-remove-{item.ProductId}']"));
    }

    [Fact]
    public void ZeroStockWeightLine_CapsAtCurrentQuantity_NoGrowth()
    {
        var item = MakeItem(name: "Queso", quantity: 1.5m, stock: 0);
        var cut = RenderWithItems(item);
        var input = cut.Find($"#cart-qty-{item.ProductId}");

        Assert.Equal("1.5", input.GetAttribute("max"));

        input.Input("2.5");
        input.Blur();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, It.IsAny<decimal>()), Times.Never));
        Assert.Equal("1.5", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value"));
    }





    [Fact]
    public void OverStockLine_CapsAtCurrentQuantity_NeverClampedDown()
    {
        var item = MakeItem(name: "Pan", quantity: 7, unitType: CartItem.UnitTypeUnit, stock: 5m);
        var cut = RenderWithItems(item);
        var input = cut.Find($"#cart-qty-{item.ProductId}");

        Assert.Equal("7", input.GetAttribute("max"));
        Assert.True(cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Aumentar cantidad']").HasAttribute("disabled"));



        input.Input("9");
        input.Blur();
        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, It.IsAny<decimal>()), Times.Never));
        Assert.Equal("7", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value"));


        input.Input("3");
        input.Blur();
        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 3m), Times.Once));
    }

    [Fact]
    public void UnitLine_Stepper_ShowsWholeUnits_NotForcedDecimals()
    {


        var item = MakeItem(name: "Pan", quantity: 2, unitType: CartItem.UnitTypeUnit);
        var cut = RenderWithItems(item);

        Assert.Equal("2", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value"));
        Assert.Contains("und", cut.Find($"div[data-testid='cart-line-{item.ProductId}']").TextContent);
    }

    [Fact]
    public void WeightLine_Stepper_KeepsDecimalDisplay()
    {

        var item = MakeItem(quantity: 1.37m);
        var cut = RenderWithItems(item);

        cut.WaitForAssertion(() =>
            Assert.Equal("1.37", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value")));
        Assert.Contains("kg", cut.Find($"div[data-testid='cart-line-{item.ProductId}']").TextContent);
    }
}
