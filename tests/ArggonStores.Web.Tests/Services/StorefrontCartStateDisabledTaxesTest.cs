using System.Reflection;
using ArggonStores.Shared.Cart;
using ArggonStores.Web.Services;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;
using Moq;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Tax kill-switch on the storefront cart state (task-flag-disable-taxes): with
/// <c>Features:Taxes:Enabled</c> off, <see cref="StorefrontCartState.GetTaxTotal"/>
/// returns 0, <see cref="StorefrontCartState.GetTotal"/> collapses onto the
/// subtotal and <see cref="StorefrontCartState.GetEffectiveLineAmount"/> drops the
/// tax term from the per-line display price — matching what the API charges for
/// NEW carts. The default-on regime keeps computing IVA.
/// </summary>
public class StorefrontCartStateDisabledTaxesTest
{
    // Seeds the in-memory cart directly (the PosQuickAddServiceTest reflection seam):
    // the assertions below are pure totals computations over MutableItems, so the
    // server-sync pipeline is deliberately kept out of scope here.
    private static StorefrontCartState CreateCart(bool taxesEnabled, params CartItem[] items)
    {
        var localStorage = new FakeLocalStorageModule();
        var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(localStorage.Object);

        var cart = new StorefrontCartState(
            new LocalStorage(jsRuntime.Object),
            Mock.Of<IStorefrontService>(),
            NullLogger<StorefrontCartState>.Instance,
            new TestFeatureFlags(taxesEnabled: taxesEnabled),
            new FakeTimeProvider());

        typeof(CartStateBase<CartItem>)
            .GetField("_items", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(cart, new List<CartItem>(items));

        return cart;
    }

    private static CartItem TaxedLine(decimal quantity = 2m) => MakeItem(
        name: "Manzanas", price: 10m, quantity: quantity, unitType: CartItem.UnitTypeUnit, taxRate: 0.21m);

    [Fact]
    public void AreTaxesEnabled_WhenFlagDisabled_ReturnsFalse()
    {
        var cart = CreateCart(taxesEnabled: false, TaxedLine());

        Assert.False(cart.AreTaxesEnabled);
    }

    [Fact]
    public void GetTaxTotal_WhenTaxesDisabled_ReturnsZero()
    {
        var cart = CreateCart(taxesEnabled: false, TaxedLine());

        Assert.Equal(0m, cart.GetTaxTotal());
    }

    [Fact]
    public void GetTotal_WhenTaxesDisabled_EqualsSubTotal()
    {
        var cart = CreateCart(taxesEnabled: false, TaxedLine());

        Assert.Equal(20m, cart.GetSubTotal());
        Assert.Equal(cart.GetSubTotal(), cart.GetTotal());
    }

    [Fact]
    public void GetEffectiveLineAmount_WhenTaxesDisabled_DropsTaxTerm()
    {
        var line = TaxedLine();
        var cart = CreateCart(taxesEnabled: false, line);

        Assert.Equal(20m, cart.GetEffectiveLineAmount(line));
    }

    [Fact]
    public void GetTaxTotal_WhenTaxesEnabled_StillComputesIva()
    {
        var line = TaxedLine();
        var cart = CreateCart(taxesEnabled: true, line);

        // Default-on regression: 20.00 subtotal + 21% IVA.
        Assert.Equal(4.20m, cart.GetTaxTotal());
        Assert.Equal(24.20m, cart.GetTotal());
        Assert.Equal(24.20m, cart.GetEffectiveLineAmount(line));
    }
}
