using AngleSharp.Dom;

using Microsoft.Extensions.DependencyInjection;



namespace ArggonStores.Web.Tests.Components;



public class UnitProductModalTest : BunitContext

{

    private readonly Mock<ICartState> _cartState;

    private readonly Mock<IKeyboardShortcutService> _keyboardShortcutService;



    public UnitProductModalTest()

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



    private static ProductDto MakeUnitProduct(int stock = 10, decimal price = 5m, string? barcode = "123456")

    {

        return new ProductDto

        {

            Id = Guid.NewGuid(),

            Name = "Gaseosa 600ml",

            Barcode = barcode,

            UnitType = "Unit",

            Price = price,

            Stock = stock,

            MinStock = 5,

        };

    }



    private static CartItem MakeUnitItem(Guid productId, int qty, int stock)

    {

        return new CartItem

        {

            ProductId = productId,

            ProductName = "Gaseosa 600ml",

            Barcode = "123456",

            UnitType = "Unit",

            UnitPrice = 5m,

            Quantity = qty,

            Weight = null,

            LineTotal = 5m * qty,

            Stock = stock,

        };

    }



    private static IElement AddButton(IRenderedComponent<UnitProductModal> cut) =>

        // Issue #25: robust selectors (data-testid) instead of raw button text,
        // following sibling issues #338 / #318.

        cut.Find("[data-testid='pos-item-modal-confirm']");



    private static IElement CancelButton(IRenderedComponent<UnitProductModal> cut) =>

        cut.Find("[data-testid='pos-item-modal-cancel']");



    private static void ClickAddToCart(IRenderedComponent<UnitProductModal> cut) => AddButton(cut).Click();



    private IRenderedComponent<UnitProductModal> RenderModal(int stock = 10, decimal price = 5m, string? barcode = "123456", Action<int>? onConfirm = null, Action? onCancel = null)

    {

        return Render<UnitProductModal>(p => p

            .Add(c => c.Show, true)

            .Add(c => c.Product, MakeUnitProduct(stock, price, barcode))

            .Add(c => c.OnConfirm, EventCallback.Factory.Create<int>(this, d => onConfirm?.Invoke(d)))

            .Add(c => c.OnCancel, EventCallback.Factory.Create(this, () => onCancel?.Invoke())));

    }



    [Fact]

    public void Input_DoesNotRenderLiteralOnfocusAttribute()

    {

        var cut = RenderModal();



        Assert.DoesNotContain("onfocus=", cut.Markup);

    }



    [Fact]

    public async Task OnShow_FocusFlow_InvokesSelectInterop()

    {

        var cut = RenderModal();



        // Loose mode: assert the inputSelect module was imported and selectText

        // was invoked against the quantity input (same contract as the

        // inventory modals fixed in PR #157).

        var import = JSInterop.Invocations["import"].Single();

        Assert.Equal("./js/inputSelect.js", import.Arguments[0]);

        Assert.Contains(JSInterop.Invocations, i =>

            i.Identifier == "selectText");

    }



    [Fact]

    public void Cancel_InvokesOnCancel_WithoutAdding()

    {

        int? confirmed = null;

        bool cancelled = false;

        var cut = RenderModal(onConfirm: d => confirmed = d, onCancel: () => cancelled = true);



        CancelButton(cut).Click();



        Assert.True(cancelled);

        Assert.Null(confirmed);

    }



    [Fact]

    public void Add_InvokesOnConfirm_WithQuantity()

    {

        int? confirmed = null;

        var cut = RenderModal(stock: 10, onConfirm: d => confirmed = d);



        ClickAddToCart(cut);



        Assert.Equal(1, confirmed);

    }



    [Fact]

    public void OutOfStock_DisablesAdd()

    {

        var cut = RenderModal(stock: 0);



        Assert.Contains("Sin Stock", cut.Markup);

        Assert.NotNull(AddButton(cut).GetAttribute("disabled"));

    }



    [Fact]

    public void SinStockBadge_UsesCorrectTokens()

    {

        var cut = RenderModal(stock: 0);



        var badge = cut.FindAll("span").First(s => s.TextContent.Contains("Sin Stock"));

        var classes = badge.GetAttribute("class") ?? "";

        Assert.Contains("bg-error-container", classes);

        Assert.Contains("text-error", classes);

    }



    [Fact]

    public void QuantityAboveStock_ShowsError()

    {

        var product = MakeUnitProduct(stock: 3);

        _cartState

            .SetupGet(x => x.Items)

            .Returns(new List<CartItem> { MakeUnitItem(product.Id, qty: 2, stock: 3) }.AsReadOnly());



        var cut = Render<UnitProductModal>(p => p

            .Add(c => c.Show, true)

            .Add(c => c.Product, product));



        cut.Find("#unit-product-quantity").Input("5");



        Assert.Contains("Stock insuficiente", cut.Markup);

        Assert.NotNull(AddButton(cut).GetAttribute("disabled"));

    }



    [Fact]

    public void IncrementRespectsStock()

    {

        var cut = RenderModal(stock: 3);



        var input = cut.Find("#unit-product-quantity");

        Assert.Equal("1", input.GetAttribute("value"));



        var incrementBtn = cut.FindAll("button").First(b => b.TextContent.Trim() == "add");

        incrementBtn.Click();

        incrementBtn.Click();

        incrementBtn.Click();

        incrementBtn.Click();



        Assert.Equal("3", input.GetAttribute("value"));

    }



    [Fact]

    public void StockInCart_IsSubtracted()

    {

        var product = MakeUnitProduct(stock: 10);

        _cartState

            .SetupGet(x => x.Items)

            .Returns(new List<CartItem> { MakeUnitItem(product.Id, qty: 4, stock: 10) }.AsReadOnly());



        var cut = Render<UnitProductModal>(p => p

            .Add(c => c.Show, true)

            .Add(c => c.Product, product));



        Assert.Contains("Stock disponible: 6", cut.Markup);

    }



    [Fact]

    public void AvailableStock_ExcludesWeightLines()

    {

        var product = MakeUnitProduct(stock: 10);

        // Weight >= 1 so that the test fails if the unit-type filter is removed

        // (1.5 + 2 would floor to 3, yielding 7 available instead of 8).

        var weightItem = MakeUnitItem(product.Id, qty: 1, stock: 10);

        weightItem.UnitType = CartItem.UnitTypeWeight;

        weightItem.Weight = 1.5m;

        var unitItem = MakeUnitItem(product.Id, qty: 2, stock: 10);

        _cartState

            .SetupGet(x => x.Items)

            .Returns(new List<CartItem> { weightItem, unitItem }.AsReadOnly());



        var cut = Render<UnitProductModal>(p => p

            .Add(c => c.Show, true)

            .Add(c => c.Product, product));



        Assert.Contains("Stock disponible: 8", cut.Markup);

    }



    [Fact]

    public void ActionButtons_AreInSameRow()

    {

        var cut = RenderModal();



        var addBtn = AddButton(cut);

        var cancelBtn = CancelButton(cut);



        var gridParent = addBtn.ParentElement;

        Assert.NotNull(gridParent);

        Assert.Contains("grid", gridParent.GetAttribute("class"));

        Assert.Same(gridParent, cancelBtn.ParentElement);

    }

}

