using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Storefront cart line editing (OpenSpec storefront-weight-quantity-selection, task 3.2):
/// QuantityStepper per line with weight lines stepping 0.1 input / 0.5 buttons, unit lines
/// stepping 1, stock clamping via the line's captured Stock, and 0 removing the line
/// (UpdateQuantity with a non-positive quantity removes — StorefrontCartState behavior).
/// </summary>
public class StorefrontCartEditingTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly List<CartItem> _trackedItems = new();

    public StorefrontCartEditingTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _cartState = new Mock<IStorefrontCartState>();
        _cartState.Setup(c => c.Items).Returns(_trackedItems.AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.GetSubTotal()).Returns(() => _trackedItems.Sum(i => i.UnitPrice * i.Quantity));
        _cartState.Setup(c => c.GetTaxTotal()).Returns(() => _trackedItems.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate));
        _cartState.Setup(c => c.GetTotal()).Returns(() =>
            _trackedItems.Sum(i => i.UnitPrice * i.Quantity) +
            _trackedItems.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate));

        // Mirror the real StorefrontCartState semantics: absolute set; <= 0 removes the line.
        _cartState.Setup(c => c.UpdateQuantity(It.IsAny<Guid>(), It.IsAny<decimal>()))
            .Callback<Guid, decimal>((productId, quantity) =>
            {
                var item = _trackedItems.FirstOrDefault(i => i.ProductId == productId);
                if (item is null)
                    return;
                if (quantity <= 0)
                    _trackedItems.Remove(item);
                else
                    item.Quantity = quantity;
                _cartState.Raise(c => c.OnChange += null);
            })
            .Returns(Task.CompletedTask);

        Services.AddSingleton(Mock.Of<IMarketplaceClientService>());
        Services.AddSingleton(Mock.Of<IStorefrontService>());
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(Mock.Of<ICustomerSessionState>());
        Services.AddSingleton(Mock.Of<IAddressService>());
        Services.AddSingleton(Mock.Of<IToastService>());
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
    }

    private static CartItem MakeItem(Guid? id = null, string name = "Manzanas", decimal price = 10m,
        decimal quantity = 0.5m, string unitType = "Weight", decimal stock = 0)
    {
        return new CartItem
        {
            ProductId = id ?? Guid.NewGuid(),
            ProductName = name,
            UnitPrice = price,
            TaxRate = 0.13m,
            Quantity = quantity,
            UnitType = unitType,
            Stock = stock
        };
    }

    private IRenderedComponent<Storefront> RenderWithItems(params CartItem[] items)
    {
        _trackedItems.AddRange(items);
        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains(items[0].ProductName, cut.Markup));
        return cut;
    }

    [Fact]
    public void WeightLine_PlusButton_StepsHalfKilo()
    {
        var item = MakeItem(quantity: 0.5m);
        var cut = RenderWithItems(item);

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Increment']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 1.0m), Times.Once));
        cut.WaitForAssertion(() => Assert.Contains("$11.30", cut.Find("aside").TextContent));
        Assert.Equal(1.0m, _trackedItems.Single(i => i.ProductId == item.ProductId).Quantity);
    }

    [Fact]
    public void WeightLine_InputEdit_CommitsExactDecimal()
    {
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
    public void WeightLine_QuantityZero_RemovesLine()
    {
        var item = MakeItem(quantity: 0.5m);
        var cut = RenderWithItems(item);

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Decrement']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 0m), Times.Once));
        cut.WaitForAssertion(() => Assert.DoesNotContain($"cart-line-{item.ProductId}", cut.Markup));
        Assert.Empty(_trackedItems);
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

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Increment']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 3m), Times.Once));
    }
}
