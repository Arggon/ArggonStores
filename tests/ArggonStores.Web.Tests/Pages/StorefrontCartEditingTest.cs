using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Storefront cart line editing (OpenSpec storefront-weight-quantity-selection, task 3.2):
/// QuantityStepper per line with weight lines stepping 0.1 (input and buttons), unit lines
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
        // Storefront (task-issue-56) resolves the search-debounce clock from DI.
        Services.AddSingleton(TimeProvider.System);

        JSInterop.Mode = JSRuntimeMode.Loose;

        _cartState = CreateCartState(_trackedItems);
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());

        Services.AddSingleton(Mock.Of<IMarketplaceClientService>());
        Services.AddSingleton(Mock.Of<IStorefrontService>());
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(Mock.Of<ICustomerSessionState>());
        Services.AddSingleton(Mock.Of<IAddressService>());
        Services.AddSingleton(Mock.Of<IToastService>());
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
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

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Increment']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 0.6m), Times.Once));
        cut.WaitForAssertion(() => Assert.Contains("$6.78", cut.Find("aside").TextContent));
        Assert.Equal(0.6m, _trackedItems.Single(i => i.ProductId == item.ProductId).Quantity);
    }

    [Fact]
    public void WeightLine_InputEdit_SnapsToCanonicalStep()
    {
        // Typed off-step values snap onto the shared 0.1 kg step (CartItem.WeightQuantityStep)
        // so the committed quantity is always one the server accepts.
        var item = MakeItem(quantity: 0.5m);
        var cut = RenderWithItems(item);

        cut.Find($"#cart-qty-{item.ProductId}").Input("1.75");
        cut.Find($"#cart-qty-{item.ProductId}").Blur();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 1.8m), Times.Once));
        cut.WaitForAssertion(() =>
        {
            Assert.Contains("1.8", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value"));
            Assert.Contains("kg", cut.Find($"div[data-testid='cart-line-{item.ProductId}']").TextContent);
        });
    }

    [Fact]
    public void WeightLine_DecrementButton_StepsTenthKilo()
    {
        var item = MakeItem(quantity: 0.5m);
        var cut = RenderWithItems(item);

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Decrement']").Click();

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

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Increment']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 3m), Times.Once));
    }
}
