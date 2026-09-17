using AngleSharp.Dom;

using Microsoft.Extensions.DependencyInjection;



namespace ArggonStores.Web.Tests.Components;



/// <summary>
/// Decimal assertions here ("0.1", "$1.00", etc.) rely on the invariant culture
/// fixed process-wide by <see cref="TestCulture.NormalizeToInvariantCulture"/>.
/// </summary>
public class WeightEntryModalTest : BunitContext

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



    private static ProductDto MakeWeightProduct(decimal stock = 5m, decimal price = 5m)

    {

        return new ProductDto

        {

            Id = Guid.NewGuid(),

            Name = "Manzanas",

            Barcode = "123456",

            UnitType = "Weight",

            Price = price,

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

        // Issue #25: robust selectors (data-testid) instead of raw button text,
        // following sibling issues #338 / #318.

        cut.Find("[data-testid='pos-item-modal-confirm']");



    private static IElement CancelButton(IRenderedComponent<WeightEntryModal> cut) =>

        cut.Find("[data-testid='pos-item-modal-cancel']");



    private static void ClickAddToCart(IRenderedComponent<WeightEntryModal> cut) => AddButton(cut).Click();



    private IRenderedComponent<WeightEntryModal> RenderModal(decimal stock = 5m, decimal price = 5m, Action<decimal>? onConfirm = null, Action? onCancel = null)

    {

        return Render<WeightEntryModal>(p => p

            .Add(c => c.Show, true)

            .Add(c => c.Product, MakeWeightProduct(stock, price))

            .Add(c => c.OnConfirm, EventCallback.Factory.Create<decimal>(this, d => onConfirm?.Invoke(d)))

            .Add(c => c.OnCancel, EventCallback.Factory.Create(this, () => onCancel?.Invoke())));

    }



    [Fact]

    public void AvailableStock_IsDisplayed()

    {

        var product = MakeWeightProduct(stock: 5m);



        var cut = Render<WeightEntryModal>(p => p

            .Add(c => c.Show, true)

            .Add(c => c.Product, product));



        Assert.Contains("Disponible: 5 kg", cut.Markup);

        Assert.Contains("En Stock", cut.Markup);

    }



    [Fact]

    public void StockAlreadyInCart_IsSubtracted()

    {

        var product = MakeWeightProduct(stock: 5m);

        _cartState

            .SetupGet(x => x.Items)

            .Returns(new List<CartItem> { MakeWeightItem(product.Id, weight: 2m, stock: 5m) }.AsReadOnly());



        var cut = Render<WeightEntryModal>(p => p

            .Add(c => c.Show, true)

            .Add(c => c.Product, product));



        Assert.Contains("Disponible: 3 kg", cut.Markup);

    }



    [Fact]

    public void WeightAboveStock_ShowsError_AndDisablesAdd()

    {

        var product = MakeWeightProduct(stock: 5m);



        var cut = Render<WeightEntryModal>(p => p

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



        var cut = Render<WeightEntryModal>(p => p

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



        var cut = Render<WeightEntryModal>(p => p

            .Add(c => c.Show, true)

            .Add(c => c.Product, product));



        var incrementBtn = cut.Find("button[data-testid='weight-entry-increment']");

        for (int i = 0; i < 100; i++)

        {

            incrementBtn.Click();

        }



        var input = cut.Find("#weight-entry-input");

        Assert.Equal("5.0", input.GetAttribute("value"));

        Assert.Equal("5", input.GetAttribute("max"));

    }



    [Fact]

    public void TypingMultiDigitWeight_PreservesRawText_AndConfirmsWeight()

    {

        decimal? confirmed = null;

        var cut = RenderModal(stock: 100m, price: 10m, onConfirm: d => confirmed = d);



        cut.Find("#weight-entry-input").Input("15");



        Assert.Contains("value=\"15\"", cut.Markup);

        Assert.Contains("$150.00", cut.Markup);



        ClickAddToCart(cut);



        Assert.Equal(15m, confirmed);

    }



    [Fact]

    public void AppendingDigit_KeepsFullNumber()

    {

        decimal? confirmed = null;

        var cut = RenderModal(stock: 100m, price: 10m, onConfirm: d => confirmed = d);



        var input = cut.Find("#weight-entry-input");

        input.Input("8");

        input.Input("81");



        Assert.Contains("value=\"81\"", cut.Markup);

        Assert.Contains("$810.00", cut.Markup);



        ClickAddToCart(cut);



        Assert.Equal(81m, confirmed);

    }



    [Fact]

    public void DecimalWeight_ParsesWithInvariantCulture()

    {

        decimal? confirmed = null;

        var cut = RenderModal(stock: 5m, price: 10m, onConfirm: d => confirmed = d);



        cut.Find("#weight-entry-input").Input("1.5");



        Assert.Contains("value=\"1.5\"", cut.Markup);

        Assert.Contains("$15.00", cut.Markup);



        ClickAddToCart(cut);



        Assert.Equal(1.5m, confirmed);

    }



    [Fact]

    public void IncrementButton_UpdatesInputText()

    {

        var cut = RenderModal(stock: 5m, price: 10m);



        cut.Find("button[data-testid='weight-entry-increment']").Click();



        cut.WaitForAssertion(() =>

        {

            Assert.Contains("value=\"0.1\"", cut.Markup);

            Assert.Contains("$1.00", cut.Markup);

        });

    }



    [Fact]

    public void IncrementAfterTyping_SyncsInputText()

    {

        var cut = RenderModal(stock: 5m, price: 10m);



        cut.Find("#weight-entry-input").Input("1");

        cut.Find("button[data-testid='weight-entry-increment']").Click();



        cut.WaitForAssertion(() =>

        {

            Assert.Contains("value=\"1.1\"", cut.Markup);

            Assert.Contains("$11.00", cut.Markup);

        });

    }



    [Fact]

    public void Cancelar_InvokesOnCancel_WithoutAdding()

    {

        decimal? confirmed = null;

        bool cancelled = false;

        var cut = RenderModal(stock: 5m, price: 10m, onConfirm: d => confirmed = d, onCancel: () => cancelled = true);



        cut.Find("#weight-entry-input").Input("3");



        CancelButton(cut).Click();



        Assert.True(cancelled);

        Assert.Null(confirmed);

    }



    [Fact]

    public void ActionButtons_AreInSameRow()

    {

        var cut = RenderModal(stock: 5m, price: 10m);



        var addBtn = AddButton(cut);

        var cancelBtn = CancelButton(cut);



        var gridParent = addBtn.ParentElement;

        Assert.NotNull(gridParent);

        Assert.Contains("grid", gridParent.GetAttribute("class"));

        Assert.Same(gridParent, cancelBtn.ParentElement);

    }

}

