using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Storefront cart line editing (OpenSpec storefront-weight-quantity-selection, task 3.2):
/// QuantityStepper per line with weight lines accepting the 0.01 kg grid on typed input
/// and stepping 0.1 on the +/- buttons, unit lines stepping 1, stock clamping via the
/// line's captured Stock, and 0 removing the line
/// (UpdateQuantity with a non-positive quantity removes — StorefrontCartState behavior).
/// </summary>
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
        var item = MakeItem(quantity: 0.5m);
        var cut = RenderWithItems(item);

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Aumentar cantidad']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 0.6m), Times.Once));
        cut.WaitForAssertion(() => Assert.Contains("$6.78", cut.Find("aside").TextContent));
        Assert.Equal(0.6m, _trackedItems.Single(i => i.ProductId == item.ProductId).Quantity);
    }

    [Fact]
    public void WeightLine_InputEdit_AcceptsTwoDecimals()
    {
        // Typed two-decimal values are on the canonical 0.01 kg grid
        // (CartItem.MinWeightQuantity) and commit unchanged.
        var item = MakeItem(quantity: 0.5m);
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
        // Typed off-grid values (3+ decimals) snap onto the canonical 0.01 kg grid so the
        // committed quantity is always one the server accepts.
        var item = MakeItem(quantity: 0.5m);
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

        cut.Find($"#cart-qty-{item.ProductId}").Input("5");
        cut.Find($"#cart-qty-{item.ProductId}").Blur();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 3m), Times.Once));
    }

    [Fact]
    public void UnitLine_PlusButton_StepsByOne()
    {
        var item = MakeItem(name: "Pan", quantity: 2, unitType: CartItem.UnitTypeUnit);
        var cut = RenderWithItems(item);

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Aumentar cantidad']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 3m), Times.Once));
    }

    [Fact]
    public void UnitLine_Stepper_ShowsWholeUnits_NotForcedDecimals()
    {
        // Post-#203 regression (task-fix-unit-line-quantity-decimal-format-in-cart-lines):
        // the 2-decimal weight alignment leaked into unit lines, rendering "1.0 und".
        var item = MakeItem(name: "Pan", quantity: 2, unitType: CartItem.UnitTypeUnit);
        var cut = RenderWithItems(item);

        Assert.Equal("2", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value"));
        Assert.Contains("und", cut.Find($"div[data-testid='cart-line-{item.ProductId}']").TextContent);
    }

    [Fact]
    public void WeightLine_Stepper_KeepsDecimalDisplay()
    {
        // Weight lines keep the decimal display the unit-line fix must not flatten.
        var item = MakeItem(quantity: 1.37m);
        var cut = RenderWithItems(item);

        cut.WaitForAssertion(() =>
            Assert.Equal("1.37", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value")));
        Assert.Contains("kg", cut.Find($"div[data-testid='cart-line-{item.ProductId}']").TextContent);
    }
}
