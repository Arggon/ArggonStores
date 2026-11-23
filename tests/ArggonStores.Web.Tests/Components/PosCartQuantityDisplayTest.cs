using Microsoft.Extensions.DependencyInjection;
using Moq;

using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Components;



























public class PosCartQuantityDisplayTest : BunitContext
{
    private (IRenderedComponent<Cart> Cut, Mock<ICartState> State, List<CartItem> Items) RenderCart(
        CartItem item,
        decimal stockCap)
    {
        var items = new List<CartItem> { item };
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(() => items.AsReadOnly());
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        cartState.Setup(x => x.GetStockCap(It.IsAny<CartItem>())).Returns(stockCap);
        cartState
            .Setup(x => x.UpdateQuantity(It.IsAny<int>(), It.IsAny<decimal>()))
            .Callback<int, decimal>((index, qty) =>
            {

                var line = items[index];
                if (line.UnitType == CartItem.UnitTypeWeight)
                {
                    line.Weight = Math.Min(CartItem.SnapToGrid(qty, line.UnitType), stockCap);
                }
                else
                {
                    line.Quantity = (int)Math.Min(qty, stockCap);
                }

                cartState.Raise(x => x.OnChange += null);
            })
            .Returns(Task.CompletedTask);

        Services.AddSingleton(cartState.Object);

        return (Render<Cart>(), cartState, items);
    }

    private static string InputValue(IRenderedComponent<Cart> cut) =>
        cut.Find("input[type='number']").GetAttribute("value") ?? "";

    private static string ResetGeneration(IRenderedComponent<Cart> cut) =>
        cut.Find("input[type='number']").GetAttribute("data-qty-reset") ?? "0";





    [Fact]
    public void ClampCommit_AboveCapOnLineAlreadyAtCap_ResetsInputToClampedValue()
    {
        var (cut, state, items) = RenderCart(MakePosItem(qty: 5, stock: 5m), stockCap: 5m);

        Assert.Equal("5", InputValue(cut));
        Assert.Equal("0", ResetGeneration(cut));

        cut.Find("input[type='number']").Change("99");

        Assert.Equal(5, items[0].Quantity);
        Assert.Multiple(
            () => Assert.Equal("5", InputValue(cut)),
            () => Assert.Equal("1", ResetGeneration(cut)));
        state.Verify(x => x.UpdateQuantity(0, 99m), Times.Once);
    }



    [Fact]
    public void Commit_BelowCap_UpdatesValueWithoutDisplayReset()
    {
        var (cut, _, items) = RenderCart(MakePosItem(qty: 2, stock: 5m), stockCap: 5m);

        cut.Find("input[type='number']").Change("4");

        Assert.Equal(4, items[0].Quantity);
        Assert.Multiple(
            () => Assert.Equal("4", InputValue(cut)),
            () => Assert.Equal("0", ResetGeneration(cut)));
    }




    [Fact]
    public void ClampCommit_WeightLineAboveCap_ResetsInputToClampedWeight()
    {
        var (cut, _, items) = RenderCart(
            MakePosItem(unitType: CartItem.UnitTypeWeight, weight: 5m, stock: 5m),
            stockCap: 5m);

        Assert.Equal("5", InputValue(cut));

        cut.Find("input[type='number']").Change("9.5");

        Assert.Equal(5m, items[0].Weight);
        Assert.Multiple(
            () => Assert.Equal("5", InputValue(cut)),
            () => Assert.Equal("1", ResetGeneration(cut)));
    }




    [Fact]
    public void ClearedFieldCommit_KeepsCommittedValue_AndResetsInputToIt()
    {
        var (cut, state, items) = RenderCart(MakePosItem(qty: 5, stock: 5m), stockCap: 5m);

        cut.Find("input[type='number']").Change("");

        Assert.Equal(5, items[0].Quantity);
        Assert.Multiple(
            () => Assert.Equal("5", InputValue(cut)),
            () => Assert.Equal("1", ResetGeneration(cut)));
        state.Verify(x => x.UpdateQuantity(It.IsAny<int>(), It.IsAny<decimal>()), Times.Never);
    }




    [Fact]
    public void ParseRejection_ExplainsInline_WithoutDisplayReset()
    {
        var (cut, state, _) = RenderCart(MakePosItem(qty: 5, stock: 5m), stockCap: 5m);

        cut.Find("input[type='number']").Change("1,5");

        Assert.Multiple(
            () => Assert.Equal("0", ResetGeneration(cut)),
            () => Assert.Equal("true", cut.Find("input[type='number']").GetAttribute("aria-invalid")),
            () => Assert.Single(cut.FindAll("[data-testid='cart-qty-error']")));
        state.Verify(x => x.UpdateQuantity(It.IsAny<int>(), It.IsAny<decimal>()), Times.Never);
    }
}
