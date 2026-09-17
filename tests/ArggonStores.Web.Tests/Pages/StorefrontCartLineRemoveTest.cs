using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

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
        // Storefront (task-issue-56) resolves the search-debounce clock from DI.
        Services.AddSingleton(TimeProvider.System);

        JSInterop.Mode = JSRuntimeMode.Loose;

        _cartState = CreateCartState(_trackedItems);
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());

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
