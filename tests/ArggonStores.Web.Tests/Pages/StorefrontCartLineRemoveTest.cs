using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Storefront cart explicit line removal (OpenSpec add-storefront-cart-line-remove-
/// and-sync-errors, tasks 2.1/2.2): per-line remove button calls RemoveItem, totals
/// update, removing the last line shows the empty state, and the quantity-to-zero
/// path keeps removing lines.
/// </summary>
public class StorefrontCartLineRemoveTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly List<CartItem> _trackedItems = new();

    public StorefrontCartLineRemoveTest()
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

        _cartState.Setup(c => c.RemoveItem(It.IsAny<Guid>()))
            .Callback<Guid>(productId =>
            {
                var item = _trackedItems.FirstOrDefault(i => i.ProductId == productId);
                if (item is null)
                    return;
                _trackedItems.Remove(item);
                _cartState.Raise(c => c.OnChange += null);
            })
            .Returns(Task.CompletedTask);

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
    public void RemoveButton_CallsRemoveItem_UpdatesTotals()
    {
        var apples = MakeItem(name: "Manzanas", price: 10m);
        var bread = MakeItem(name: "Pan", price: 5m, quantity: 2, unitType: CartItem.UnitTypeUnit);
        var cut = RenderWithItems(apples, bread);

        cut.Find($"button[data-testid='cart-remove-{apples.ProductId}']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.RemoveItem(apples.ProductId), Times.Once));
        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain($"cart-line-{apples.ProductId}", cut.Markup);
            Assert.Contains($"cart-line-{bread.ProductId}", cut.Markup);
            // Remaining line: 5 * 2 = 10, plus the generic IVA row (no fixed %) => 11.30
            Assert.Contains("$11.30", cut.Find("aside").TextContent);
        });
        Assert.Single(_trackedItems, i => i.ProductId == bread.ProductId);
    }

    [Fact]
    public void RemoveButton_RemoveButtonHasAccessibleName()
    {
        var item = MakeItem(name: "Manzanas");
        var cut = RenderWithItems(item);

        var button = cut.Find($"button[data-testid='cart-remove-{item.ProductId}']");
        Assert.Equal("Eliminar Manzanas", button.GetAttribute("aria-label"));
    }

    [Fact]
    public void RemoveLastLine_ShowsEmptyState()
    {
        var item = MakeItem();
        var cut = RenderWithItems(item);

        cut.Find($"button[data-testid='cart-remove-{item.ProductId}']").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain($"cart-line-{item.ProductId}", cut.Markup);
            Assert.Contains("Tu carrito está vacío", cut.Find("aside").TextContent);
        });
        Assert.Empty(_trackedItems);
    }

    [Fact]
    public void DecrementToZero_StillRemovesLine()
    {
        var item = MakeItem(quantity: 0.1m);
        var cut = RenderWithItems(item);

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Decrement']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 0m), Times.Once));
        cut.WaitForAssertion(() => Assert.DoesNotContain($"cart-line-{item.ProductId}", cut.Markup));
        Assert.Empty(_trackedItems);
    }
}
