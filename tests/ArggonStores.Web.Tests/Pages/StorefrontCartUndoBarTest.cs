using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Storefront inline undo bar (OpenSpec add-storefront-cart-line-remove-undo,
/// tasks 2.1-2.3 minimal verification; dedicated component tests come in task
/// group 3): the bar renders when a pending-undo snapshot exists, "Deshacer"
/// restores through UndoRemoveAsync, the dismiss control clears the offer, and
/// the offer is announced politely through the cart live region.
/// </summary>
public class StorefrontCartUndoBarTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly List<CartItem> _trackedItems = new();
    private StorefrontRemovedLineSnapshot? _pendingUndo;

    public StorefrontCartUndoBarTest()
    {
        // Storefront (task-issue-56) resolves the search-debounce clock from DI.
        Services.AddSingleton(TimeProvider.System);

        JSInterop.Mode = JSRuntimeMode.Loose;

        _cartState = CreateCartState(_trackedItems);
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.PendingUndo).Returns(() => _pendingUndo);
        _cartState.Setup(c => c.UndoRemoveAsync()).Returns(Task.CompletedTask);
        _cartState.Setup(c => c.DismissPendingUndo()).Callback(() =>
        {
            _pendingUndo = null;
            _cartState.Raise(c => c.OnPendingUndoChanged += null);
        });

        Services.AddSingleton(Mock.Of<IMarketplaceClientService>());
        Services.AddSingleton(Mock.Of<IStorefrontService>());
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(Mock.Of<ICustomerSessionState>());
        Services.AddSingleton(Mock.Of<IAddressService>());
        Services.AddSingleton(Mock.Of<IToastService>());
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
    }

    private IRenderedComponent<Storefront> RenderWithUndo()
    {
        var item = MakeItem(name: "Manzanas");
        _trackedItems.Add(item);
        _pendingUndo = new StorefrontRemovedLineSnapshot(
            item.ProductId, item.ProductName, item.Quantity, item.UnitType, item.UnitPrice, item.TaxRate);
        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("cart-undo-bar", cut.Markup));
        return cut;
    }

    [Fact]
    public void UndoBar_NamesRemovedProduct_WithControls()
    {
        var cut = RenderWithUndo();

        Assert.Contains("Producto eliminado del carrito", cut.Find("[data-testid='cart-undo-bar']").TextContent);
        Assert.Contains("Manzanas", cut.Find("[data-testid='cart-undo-bar']").TextContent);
        Assert.NotNull(cut.Find("[data-testid='cart-undo-restore']"));
        Assert.NotNull(cut.Find("[data-testid='cart-undo-dismiss']"));
    }

    [Fact]
    public void UndoButton_CallsUndoRemove()
    {
        var cut = RenderWithUndo();

        cut.Find("[data-testid='cart-undo-restore']").Click();

        _cartState.Verify(c => c.UndoRemoveAsync(), Times.Once);
    }

    [Fact]
    public void DismissButton_ClearsPendingUndo_AndHidesBar()
    {
        var cut = RenderWithUndo();

        cut.Find("[data-testid='cart-undo-dismiss']").Click();

        _cartState.Verify(c => c.DismissPendingUndo(), Times.Once);
        cut.WaitForAssertion(() => Assert.DoesNotContain("cart-undo-bar", cut.Markup));
    }

    [Fact]
    public void PendingUndo_IsAnnouncedPolitely_ThroughLiveRegion()
    {
        var cut = RenderWithUndo();

        var liveRegion = cut.Find("[data-testid='cart-live-region']");
        Assert.Contains("Manzanas eliminado del carrito. Deshacer disponible.", liveRegion.TextContent);
        Assert.Contains("role=\"status\"", cut.Markup);
    }
}
