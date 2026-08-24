using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class CartItemsGridTest : BunitContext
{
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
