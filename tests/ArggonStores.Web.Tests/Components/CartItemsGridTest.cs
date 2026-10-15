using Microsoft.Extensions.DependencyInjection;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Components;

public class CartItemsGridTest : BunitContext
{
    private void SetupCartState(params CartItem[] items)
    {
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items.ToList().AsReadOnly());
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);
    }

    [Fact]
    public void SummaryText_IsIdenticalInCartPanelAndCartItemsGrid()
    {
        // Legacy local builders left TaxRate and Barcode unset — the named args
        // keep the built lines byte-identical (task-issue-36).
        var items = new[]
        {
            MakePosItem(name: "Test Weight Product", unitType: CartItem.UnitTypeWeight, price: 20m, weight: 0.5m, taxRate: 0m, barcode: null),
            MakePosItem(name: "Test Unit Product", price: 10m, qty: 3, taxRate: 0m, barcode: null),
        };
        SetupCartState(items);

        var cartPanel = Render<Cart>();
        var grid = Render<CartItemsGrid>();

        Assert.Contains("0.5 kg × $20,00/kg", cartPanel.Markup);
        Assert.Contains("0.5 kg × $20,00/kg", grid.Markup);
        Assert.Contains("×3 @ $10,00", cartPanel.Markup);
        Assert.Contains("×3 @ $10,00", grid.Markup);
    }

    [Fact]
    public async Task UnsubscribesFromOnChange_OnDispose()
    {
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(new List<CartItem>().AsReadOnly());
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

        Services.AddSingleton(cartState.Object);

        Render<CartItemsGrid>();

        cartState.VerifyAdd(m => m.OnChange += It.IsAny<Action>(), Times.Once);

        await DisposeComponentsAsync();

        cartState.VerifyRemove(m => m.OnChange -= It.IsAny<Action>(), Times.Once);
    }
}
