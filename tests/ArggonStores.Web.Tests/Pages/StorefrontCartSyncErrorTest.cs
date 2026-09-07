using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Storefront inline sync-error feedback (OpenSpec add-storefront-cart-line-remove-
/// and-sync-errors, tasks 3.1-3.3): per-line error banner with recovery actions,
/// other lines stay editable while an error is visible, and the cart live region
/// announces removals politely (status) and line errors assertively (alert).
/// </summary>
public class StorefrontCartSyncErrorTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly List<CartItem> _trackedItems = new();
    private readonly Dictionary<Guid, CartLineError> _lineErrors = new();
    private CartLineError? _cartError;
    private int _syncCartCalls;

    public StorefrontCartSyncErrorTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _cartState = new Mock<IStorefrontCartState>();
        _cartState.Setup(c => c.Items).Returns(_trackedItems.AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(_lineErrors);
        _cartState.Setup(c => c.CartError).Returns(() => _cartError);
        _cartState.Setup(c => c.SyncCartWithServer())
            .Callback(() =>
            {
                _syncCartCalls++;
                // Mirror the real state: a successful sync clears the cart-level error.
                _cartError = null;
                _cartState.Raise(c => c.OnChange += null);
            })
            .Returns(Task.CompletedTask);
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
                _lineErrors.Remove(productId);
                _cartState.Raise(c => c.OnChange += null);
            })
            .Returns(Task.CompletedTask);

        // Mirror the real StorefrontCartState: absolute set; a quantity change clears
        // the line error; ApplyServerQuantity sets the server quantity and clears it.
        _cartState.Setup(c => c.UpdateQuantity(It.IsAny<Guid>(), It.IsAny<decimal>()))
            .Callback<Guid, decimal>((productId, quantity) =>
            {
                var item = _trackedItems.FirstOrDefault(i => i.ProductId == productId);
                if (item is null)
                    return;
                if (quantity <= 0)
                {
                    _trackedItems.Remove(item);
                    _lineErrors.Remove(productId);
                }
                else
                {
                    item.Quantity = quantity;
                    _lineErrors.Remove(productId);
                }
                _cartState.Raise(c => c.OnChange += null);
            })
            .Returns(Task.CompletedTask);

        _cartState.Setup(c => c.ApplyServerQuantity(It.IsAny<Guid>()))
            .Callback<Guid>(productId =>
            {
                if (!_lineErrors.TryGetValue(productId, out var error))
                    return;
                var item = _trackedItems.FirstOrDefault(i => i.ProductId == productId);
                if (item is null)
                {
                    _lineErrors.Remove(productId);
                    return;
                }
                if (error.ServerQuantity is { } quantity)
                    item.Quantity = quantity;
                _lineErrors.Remove(productId);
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

    private static CartLineError InsufficientStock(decimal? serverQuantity = null) =>
        new(Code: "insufficient-stock",
            DisplayMessage: "No hay suficiente stock disponible para este producto.",
            ServerQuantity: serverQuantity);

    private static CartLineError GenericCartError() =>
        new(Code: "cart-sync-failed",
            DisplayMessage: "No pudimos guardar tu carrito. Inténtalo de nuevo.",
            ServerQuantity: null);

    [Fact]
    public void LineError_RendersBanner_WithMessageAndActions()
    {
        var item = MakeItem(name: "Manzanas", stock: 2m);
        var cut = RenderWithItems(item);
        _lineErrors[item.ProductId] = InsufficientStock(serverQuantity: 2m);
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
        {
            var banner = cut.Find($"div[data-testid='cart-line-error-{item.ProductId}']");
            Assert.Contains("No hay suficiente stock", banner.TextContent);
            Assert.Contains("Ajustar a cantidad disponible", banner.TextContent);
            Assert.Contains("Eliminar artículo", banner.TextContent);
        });
    }

    [Fact]
    public void LineError_AdjustAction_CallsApplyServerQuantity_AndClearsError()
    {
        var item = MakeItem(name: "Manzanas", stock: 2m);
        var cut = RenderWithItems(item);
        _lineErrors[item.ProductId] = InsufficientStock(serverQuantity: 2m);
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
            cut.Find($"button[data-testid='cart-error-adjust-{item.ProductId}']").Click());

        cut.WaitForAssertion(() =>
        {
            _cartState.Verify(c => c.ApplyServerQuantity(item.ProductId), Times.Once);
            Assert.Empty(_lineErrors);
            Assert.DoesNotContain($"cart-line-error-{item.ProductId}", cut.Markup);
            Assert.Equal(2m, item.Quantity);
        });
    }

    [Fact]
    public void LineError_AdjustHidden_WhenNoQuantityKnown()
    {
        var item = MakeItem(name: "Manzanas");
        var cut = RenderWithItems(item);
        _lineErrors[item.ProductId] = new CartLineError(
            Code: "cart-sync-failed",
            DisplayMessage: "No se pudo guardar el carrito. Vuelve a intentarlo.",
            ServerQuantity: null);
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
            Assert.Contains($"cart-line-error-{item.ProductId}", cut.Markup));

        Assert.DoesNotContain($"cart-error-adjust-{item.ProductId}", cut.Markup);
        // Remove action stays available regardless.
        cut.Find($"button[data-testid='cart-error-remove-{item.ProductId}']").Click();
        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.RemoveItem(item.ProductId), Times.Once));
        Assert.Empty(_trackedItems);
    }

    [Fact]
    public void LineError_RemoveAction_CallsRemoveItem()
    {
        var item = MakeItem(name: "Manzanas");
        var cut = RenderWithItems(item);
        _lineErrors[item.ProductId] = InsufficientStock();
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
            cut.Find($"button[data-testid='cart-error-remove-{item.ProductId}']").Click());

        cut.WaitForAssertion(() =>
        {
            _cartState.Verify(c => c.RemoveItem(item.ProductId), Times.Once);
            Assert.DoesNotContain($"cart-line-{item.ProductId}", cut.Markup);
        });
        Assert.Empty(_trackedItems);
    }

    [Fact]
    public void LineError_OtherLinesRemainEditable_AndErrorPersists()
    {
        var errored = MakeItem(name: "Manzanas");
        var other = MakeItem(name: "Pan", price: 5m, quantity: 2, unitType: CartItem.UnitTypeUnit);
        var cut = RenderWithItems(errored, other);
        _lineErrors[errored.ProductId] = InsufficientStock();
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
            Assert.Contains($"cart-line-error-{errored.ProductId}", cut.Markup));

        // Edit the OTHER line while the error banner is visible.
        cut.Find($"div[data-testid='cart-line-{other.ProductId}'] button[aria-label='Increment']").Click();

        cut.WaitForAssertion(() =>
        {
            _cartState.Verify(c => c.UpdateQuantity(other.ProductId, 3m), Times.Once);
            // The unrelated error persists until resolved.
            Assert.Contains($"cart-line-error-{errored.ProductId}", cut.Markup);
            Assert.Single(_lineErrors, e => e.Key == errored.ProductId);
        });
    }

    [Fact]
    public void LiveRegion_ExistsOnFirstRender_Empty()
    {
        var item = MakeItem();
        var cut = RenderWithItems(item);

        var region = cut.Find("[data-testid='cart-live-region']");
        Assert.Equal("polite", region.GetAttribute("aria-live"));
        var status = region.QuerySelector("span[role='status']");
        var alert = region.QuerySelector("span[role='alert']");
        Assert.NotNull(status);
        Assert.NotNull(alert);
        Assert.Equal(string.Empty, status!.TextContent);
        Assert.Equal(string.Empty, alert!.TextContent);
    }

    [Fact]
    public void LiveRegion_AnnouncesRemoval_Politely()
    {
        var item = MakeItem(name: "Manzanas");
        var cut = RenderWithItems(item);

        cut.Find($"button[data-testid='cart-remove-{item.ProductId}']").Click();

        cut.WaitForAssertion(() =>
        {
            var status = cut.Find("[data-testid='cart-live-region'] span[role='status']");
            Assert.Contains("Artículo eliminado", status.TextContent);
        });
    }

    [Fact]
    public void LiveRegion_AnnouncesLineError_Assertively()
    {
        var item = MakeItem(name: "Manzanas");
        var cut = RenderWithItems(item);

        _lineErrors[item.ProductId] = InsufficientStock();
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[data-testid='cart-live-region'] span[role='alert']");
            Assert.Contains("No hay suficiente stock", alert.TextContent);
        });
    }

    // Spec: "Generic sync failure" — when no single line applies, the cart shows a
    // cart-level banner above the line list, with a "Reintentar" recovery action that
    // triggers a resync (a successful sync clears the error inside the state).
    [Fact]
    public void CartLevelError_RendersBannerWithRetry_AboveLineList()
    {
        var item = MakeItem(name: "Manzanas");
        var cut = RenderWithItems(item);

        _cartError = GenericCartError();
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
        {
            var banner = cut.Find("[data-testid='cart-level-error']");
            Assert.Contains("No pudimos guardar tu carrito", banner.TextContent);

            var line = cut.Find($"[data-testid='cart-line-{item.ProductId}']");
            Assert.True(
                cut.Markup.IndexOf("cart-level-error", StringComparison.Ordinal) <
                cut.Markup.IndexOf($"cart-line-{item.ProductId}", StringComparison.Ordinal));

            var retry = cut.Find("button[data-testid='cart-retry-sync']");
            Assert.Contains("Reintentar", retry.TextContent);
        });
    }

    [Fact]
    public void CartLevelError_RetryButton_TriggersResyncAndBannerClears()
    {
        var item = MakeItem(name: "Manzanas");
        var cut = RenderWithItems(item);

        _cartError = GenericCartError();
        _cartState.Raise(c => c.OnChange += null);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='cart-level-error']")));

        cut.Find("button[data-testid='cart-retry-sync']").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, _syncCartCalls);
            Assert.Throws<ElementNotFoundException>(() => cut.Find("[data-testid='cart-level-error']"));
        });
    }
}
