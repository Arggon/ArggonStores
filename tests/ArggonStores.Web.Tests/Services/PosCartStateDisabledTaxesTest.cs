using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Services;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;
using Moq;
using static ArggonStores.Web.Tests.Common.CatalogTestFixtures;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Tax kill-switch on the POS cart state (task-flag-disable-taxes): with
/// <c>Features:Taxes:Enabled</c> off, <see cref="PosCartState.GetTaxTotal"/>
/// returns 0 and the total collapses onto the subtotal — matching what the API
/// charges for NEW sales. The default-on regime keeps computing IVA.
/// </summary>
public class PosCartStateDisabledTaxesTest
{
    private static (PosCartState Cart, FakeLocalStorageModule Storage) CreateCart(bool taxesEnabled)
    {
        var localStorage = new FakeLocalStorageModule();
        var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(localStorage.Object);

        var cart = new PosCartState(
            new LocalStorage(jsRuntime.Object),
            NullLogger<PosCartState>.Instance,
            new TestFeatureFlags(taxesEnabled: taxesEnabled),
            new FakeTimeProvider());
        return (cart, localStorage);
    }

    private static ProductDto TaxedProduct() => MakeProduct(price: 10m, stock: 100m, taxRate: 0.21m);

    [Fact]
    public void AreTaxesEnabled_WhenFlagDisabled_ReturnsFalse()
    {
        var (cart, _) = CreateCart(taxesEnabled: false);

        Assert.False(cart.AreTaxesEnabled);
    }

    [Fact]
    public async Task GetTaxTotal_WhenTaxesDisabled_ReturnsZero()
    {
        var (cart, _) = CreateCart(taxesEnabled: false);

        await cart.AddItem(TaxedProduct(), quantity: 2);

        Assert.Equal(0m, cart.GetTaxTotal());
    }

    [Fact]
    public async Task GetTotal_WhenTaxesDisabled_EqualsSubTotal()
    {
        var (cart, _) = CreateCart(taxesEnabled: false);

        await cart.AddItem(TaxedProduct(), quantity: 2);

        Assert.Equal(20m, cart.GetSubTotal());
        Assert.Equal(cart.GetSubTotal(), cart.GetTotal());
    }

    [Fact]
    public async Task GetTaxTotal_WhenTaxesEnabled_StillComputesIva()
    {
        var (cart, _) = CreateCart(taxesEnabled: true);

        await cart.AddItem(TaxedProduct(), quantity: 2);

        // Default-on regression: 20.00 subtotal + 21% IVA.
        Assert.Equal(4.20m, cart.GetTaxTotal());
        Assert.Equal(24.20m, cart.GetTotal());
    }
}
