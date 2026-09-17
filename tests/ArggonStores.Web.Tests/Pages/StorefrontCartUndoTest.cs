using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ArggonStores.Web.Tests.Common;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Storefront undo-bar component behavior (OpenSpec add-storefront-cart-line-remove-
/// undo, tasks 3.1/3.2): both removal paths (delete button and quantity → 0) surface
/// the offer, undo restores the line and dismisses the bar, a newer removal replaces
/// the offer, another cart mutation dismisses it, and the controls are keyboard-
/// operable buttons with >=48px touch targets. The state container's snapshot
/// lifecycle rules themselves are unit-tested in StorefrontCartStateTest (task 1.3).
/// </summary>
public class StorefrontCartUndoTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly List<CartItem> _trackedItems = new();
    private StorefrontRemovedLineSnapshot? _pendingUndo;

    public StorefrontCartUndoTest()
    {
        // Storefront (task-issue-56) resolves the search-debounce clock from DI.
        Services.AddTimeProvider(); // issue #25: shared TimeProvider registration helper

        JSInterop.Mode = JSRuntimeMode.Loose;

        _cartState = CreateCartState(_trackedItems);
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.PendingUndo).Returns(() => _pendingUndo);

        // Both removal paths capture the snapshot and announce it (mirrors the real
        // RemoveItemCoreAsync, which covers delete-button and quantity → 0 alike).
        _cartState.Setup(c => c.RemoveItem(It.IsAny<Guid>()))
            .Callback<Guid>(productId =>
            {
                var item = _trackedItems.FirstOrDefault(i => i.ProductId == productId);
                if (item is null)
                    return;
                _trackedItems.Remove(item);
                CaptureSnapshot(item);
            })
            .Returns(Task.CompletedTask);

        _cartState.Setup(c => c.UpdateQuantity(It.IsAny<Guid>(), It.IsAny<decimal>()))
            .Callback<Guid, decimal>((productId, _) =>
            {
                var item = _trackedItems.FirstOrDefault(i => i.ProductId == productId);
                if (item is null)
                    return;
                _trackedItems.Remove(item);
                CaptureSnapshot(item);
            })
            .Returns(Task.CompletedTask);

        // Undo restores through the ordinary mutation pipeline and clears the offer.
        _cartState.Setup(c => c.UndoRemoveAsync())
            .Callback(() =>
            {
                if (_pendingUndo is not { } snapshot)
                    return;
                _trackedItems.Add(new CartItem
                {
                    ProductId = snapshot.ProductId,
                    ProductName = snapshot.ProductName,
                    UnitPrice = snapshot.UnitPrice,
                    TaxRate = snapshot.TaxRate,
                    Quantity = snapshot.Quantity,
                    UnitType = snapshot.UnitType
                });
                _pendingUndo = null;
                _cartState.Raise(c => c.OnChange += null);
                _cartState.Raise(c => c.OnPendingUndoChanged += null);
            })
            .Returns(Task.CompletedTask);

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

    private void CaptureSnapshot(CartItem item)
    {
        _pendingUndo = new StorefrontRemovedLineSnapshot(
            item.ProductId, item.ProductName, item.Quantity, item.UnitType, item.UnitPrice, item.TaxRate);
        _cartState.Raise(c => c.OnChange += null);
        _cartState.Raise(c => c.OnPendingUndoChanged += null);
    }

    private IRenderedComponent<Storefront> RenderWithItems(params CartItem[] items)
    {
        _trackedItems.AddRange(items);
        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains(items[0].ProductName, cut.Markup));
        return cut;
    }

    // ---- Task 3.1 ----

    [Fact]
    public void DeleteButtonRemoval_ShowsUndoBar_NamingProduct()
    {
        var item = MakeItem(name: "Peras");
        var cut = RenderWithItems(item);

        cut.Find($"button[data-testid='cart-remove-{item.ProductId}']").Click();

        cut.WaitForAssertion(() =>
        {
            var bar = cut.Find("[data-testid='cart-undo-bar']");
            Assert.Contains("Producto eliminado del carrito", bar.TextContent);
            Assert.Contains("Peras", bar.TextContent);
        });
        Assert.DoesNotContain($"cart-line-{item.ProductId}", cut.Markup);
    }

    [Fact]
    public void QuantityToZeroRemoval_ShowsUndoBar()
    {
        var item = MakeItem(name: "Pan", quantity: 0.1m);
        var cut = RenderWithItems(item);

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Decrement']").Click();

        cut.WaitForAssertion(() =>
        {
            var bar = cut.Find("[data-testid='cart-undo-bar']");
            Assert.Contains("Pan", bar.TextContent);
            Assert.Contains("Deshacer", bar.TextContent);
        });
        Assert.DoesNotContain($"cart-line-{item.ProductId}", cut.Markup);
    }

    [Fact]
    public void Undo_RestoresLine_AndDismissesBar()
    {
        var item = MakeItem(name: "Manzanas");
        var cut = RenderWithItems(item);
        cut.Find($"button[data-testid='cart-remove-{item.ProductId}']").Click();
        cut.WaitForAssertion(() => Assert.Contains("cart-undo-bar", cut.Markup));

        cut.Find("[data-testid='cart-undo-restore']").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains($"cart-line-{item.ProductId}", cut.Markup);
            Assert.DoesNotContain("cart-undo-bar", cut.Markup);
            Assert.Contains("Manzanas", cut.Find("aside").TextContent);
        });
        _cartState.Verify(c => c.UndoRemoveAsync(), Times.Once);
        Assert.Single(_trackedItems, i => i.ProductId == item.ProductId);
    }

    // ---- Task 3.2 ----

    [Fact]
    public void ExplicitDismiss_HidesBar_AndKeepsLineRemoved()
    {
        var item = MakeItem(name: "Manzanas");
        var cut = RenderWithItems(item);
        cut.Find($"button[data-testid='cart-remove-{item.ProductId}']").Click();
        cut.WaitForAssertion(() => Assert.Contains("cart-undo-bar", cut.Markup));

        cut.Find("[data-testid='cart-undo-dismiss']").Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("cart-undo-bar", cut.Markup));
        _cartState.Verify(c => c.DismissPendingUndo(), Times.Once);
        Assert.DoesNotContain($"cart-line-{item.ProductId}", cut.Markup);
        Assert.Empty(_trackedItems);
    }

    [Fact]
    public void NewerRemoval_ReplacesOffer_WithNewSnapshot()
    {
        var apples = MakeItem(name: "Manzanas");
        var cut = RenderWithItems(apples, MakeItem(name: "Pan"));

        cut.Find($"button[data-testid='cart-remove-{apples.ProductId}']").Click();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Find("[data-testid='cart-undo-bar']").TextContent));

        var bread = _trackedItems.Single(i => i.ProductName == "Pan");
        cut.Find($"button[data-testid='cart-remove-{bread.ProductId}']").Click();

        cut.WaitForAssertion(() =>
        {
            var bar = cut.Find("[data-testid='cart-undo-bar']");
            Assert.Contains("Pan", bar.TextContent);
            Assert.DoesNotContain("Manzanas", bar.TextContent);
        });
        // Only one offer is pending: undoing now targets the newest snapshot.
        _cartState.Verify(c => c.UndoRemoveAsync(), Times.Never);
    }

    [Fact]
    public void OtherCartMutation_DismissesOffer()
    {
        var item = MakeItem(name: "Manzanas");
        var cut = RenderWithItems(item);
        cut.Find($"button[data-testid='cart-remove-{item.ProductId}']").Click();
        cut.WaitForAssertion(() => Assert.Contains("cart-undo-bar", cut.Markup));

        // Any other cart mutation (here: an add through the ordinary pipeline)
        // invalidates the snapshot in the state container, which raises
        // OnPendingUndoChanged with a null snapshot — the bar hides.
        _pendingUndo = null;
        _cartState.Raise(c => c.OnPendingUndoChanged += null);

        cut.WaitForAssertion(() => Assert.DoesNotContain("cart-undo-bar", cut.Markup));
    }

    [Fact]
    public void UndoAndDismiss_ControlsAreButtons_With48pxTouchTargets()
    {
        var item = MakeItem(name: "Manzanas");
        _trackedItems.Add(item);
        _pendingUndo = new StorefrontRemovedLineSnapshot(
            item.ProductId, item.ProductName, item.Quantity, item.UnitType, item.UnitPrice, item.TaxRate);
        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("cart-undo-bar", cut.Markup));

        var restore = cut.Find("button[data-testid='cart-undo-restore']");
        var dismiss = cut.Find("button[data-testid='cart-undo-dismiss']");

        // Native button elements are keyboard-operable (Enter/Space) with no
        // tabindex overrides; the >=48x48px touch-target rule is enforced by
        // utility classes (see DESIGN.md sizing tokens).
        Assert.Equal("BUTTON", restore.TagName);
        Assert.Equal("BUTTON", dismiss.TagName);
        Assert.Null(restore.GetAttribute("tabindex"));
        Assert.Null(dismiss.GetAttribute("tabindex"));
        Assert.NotNull(dismiss.GetAttribute("aria-label"));

        Assert.Contains("min-h-[48px]", restore.GetAttribute("class"));
        Assert.Contains("min-w-[48px]", restore.GetAttribute("class"));
        Assert.Contains("min-h-[48px]", dismiss.GetAttribute("class"));
        Assert.Contains("min-w-[48px]", dismiss.GetAttribute("class"));
    }
}
