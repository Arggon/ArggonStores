using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class CartItemsGridTest : BunitContext
{
    private static CartItem MakeWeightItem()
    {
        return new CartItem
        {
            ProductId = Guid.NewGuid(),
            ProductName = "Test Weight Product",
            UnitType = "Weight",
            UnitPrice = 20m,
            Quantity = 1,
            Weight = 0.5m,
            LineTotal = 10m,
        };
    }

    private static CartItem MakeUnitItem()
    {
        return new CartItem
        {
            ProductId = Guid.NewGuid(),
            ProductName = "Test Unit Product",
            UnitType = "Unit",
            UnitPrice = 10m,
            Quantity = 3,
            Weight = null,
            LineTotal = 30m,
        };
    }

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
        var items = new[] { MakeWeightItem(), MakeUnitItem() };
        SetupCartState(items);

        var cartPanel = Render<Cart>();
        var grid = Render<CartItemsGrid>();

        Assert.Contains("0.5 kg × $20.00/kg", cartPanel.Markup);
        Assert.Contains("0.5 kg × $20.00/kg", grid.Markup);
        Assert.Contains("×3 @ $10.00", cartPanel.Markup);
        Assert.Contains("×3 @ $10.00", grid.Markup);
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
