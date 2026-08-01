using AngleSharp.Dom;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class WeightEntryModalTest : TestContext
{
    private readonly Mock<ICartState> _cartState;
    private readonly Mock<IKeyboardShortcutService> _keyboardShortcutService;

    public WeightEntryModalTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _cartState = new Mock<ICartState>();
        _cartState.SetupGet(x => x.Items).Returns(new List<CartItem>().AsReadOnly());

        _keyboardShortcutService = new Mock<IKeyboardShortcutService>();
        _keyboardShortcutService
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>?>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());

        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(_keyboardShortcutService.Object);
    }

    private static ProductDto MakeWeightProduct(decimal stock = 5m)
    {
        return new ProductDto
        {
            Id = Guid.NewGuid(),
            Name = "Manzanas",
            Barcode = "123456",
            UnitType = "Weight",
            Price = 5m,
            Stock = stock,
            MinStock = 5,
        };
    }

    private static CartItem MakeWeightItem(Guid productId, decimal weight, decimal stock)
    {
        return new CartItem
        {
            ProductId = productId,
            ProductName = "Manzanas",
            Barcode = "123456",
            UnitType = "Weight",
            UnitPrice = 5m,
            Quantity = 1,
            Weight = weight,
            LineTotal = 5m * weight,
            Stock = stock,
        };
    }

    private static IElement AddButton(IRenderedComponent<WeightEntryModal> cut) =>
        cut.FindAll("button").First(b => b.TextContent.Contains("Agregar al Carrito"));

    [Fact]
    public void AvailableStock_IsDisplayed()
    {
        var product = MakeWeightProduct(stock: 5m);

        var cut = RenderComponent<WeightEntryModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, product));

        Assert.Contains("Stock disponible: 5 kg", cut.Markup);
        Assert.Contains("En Stock", cut.Markup);
    }

    [Fact]
    public void StockAlreadyInCart_IsSubtracted()
    {
        var product = MakeWeightProduct(stock: 5m);
        _cartState
            .SetupGet(x => x.Items)
            .Returns(new List<CartItem> { MakeWeightItem(product.Id, weight: 2m, stock: 5m) }.AsReadOnly());

        var cut = RenderComponent<WeightEntryModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, product));

        Assert.Contains("Stock disponible: 3 kg", cut.Markup);
    }

    [Fact]
    public void WeightAboveStock_ShowsError_AndDisablesAdd()
    {
        var product = MakeWeightProduct(stock: 5m);

        var cut = RenderComponent<WeightEntryModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, product));

        cut.Find("#weight-entry-input").Input("6");

        Assert.Contains("Stock insuficiente. Disponible: 5 kg", cut.Markup);
        Assert.NotNull(AddButton(cut).GetAttribute("disabled"));
    }

    [Fact]
    public void OutOfStock_ShowsSinStockBadge_AndDisablesAdd()
    {
        var product = MakeWeightProduct(stock: 5m);
        _cartState
            .SetupGet(x => x.Items)
            .Returns(new List<CartItem> { MakeWeightItem(product.Id, weight: 5m, stock: 5m) }.AsReadOnly());

        var cut = RenderComponent<WeightEntryModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, product));

        Assert.Contains("Sin Stock", cut.Markup);
        Assert.DoesNotContain("En Stock", cut.Markup);
        Assert.NotNull(AddButton(cut).GetAttribute("disabled"));
    }

    [Fact]
    public void Stepper_RespectsStockLimit()
    {
        var product = MakeWeightProduct(stock: 5m);

        var cut = RenderComponent<WeightEntryModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Product, product));

        var incrementBtn = cut.FindAll("button").First(b => b.TextContent.Trim() == "add");
        for (int i = 0; i < 100; i++)
        {
            incrementBtn.Click();
        }

        var input = cut.Find("#weight-entry-input");
        Assert.Equal("5.0", input.GetAttribute("value"));
        Assert.Equal("5", input.GetAttribute("max"));
    }
}
