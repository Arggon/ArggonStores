using Microsoft.JSInterop.Infrastructure;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;
using System.Reflection;
using System.Text.Json;
using ArggonStores.Web.Tests;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Services;




public class CartStateTest
{
    private readonly Mock<IJSInProcessRuntime> _jsRuntime;


    private readonly FakeLocalStorageModule _localStorage = new();
    private readonly LocalStorage _storage;
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly PosCartState _cartState;

    public CartStateTest()
    {
        _jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        _jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(_localStorage.Object);



        _storage = new LocalStorage(_jsRuntime.Object);

        _cartState = new PosCartState(_storage, Mock.Of<ILogger<PosCartState>>(), new TestFeatureFlags(), _fakeTime);
    }



    private static ProductDto MakeProduct(Guid? id = null, string unitType = "Unit", decimal price = 10m, decimal taxRate = 0.21m, decimal stock = 100m)
        => CatalogTestFixtures.MakeProduct(id, unitType: unitType, price: price, taxRate: taxRate, stock: stock);




    private void SetItems(List<CartItem> items)
    {
        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, items);
    }

    [Fact]
    public async Task InitializeAsync_WithStoredData_LoadsItems()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "Item1", UnitPrice = 10m, Quantity = 2, LineTotal = 20m }
        };
        var json = JsonSerializer.Serialize(items);
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();





        await TestWait.UntilAsync(() => _cartState.Items.Count == 1);
        Assert.Single(_cartState.Items);
        Assert.Equal("Item1", _cartState.Items[0].ProductName);
    }

    [Fact]
    public async Task InitializeAsync_EmptyStorage_ReturnsEmptyList()
    {
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync((string?)null);

        await _cartState.InitializeAsync();

        Assert.Empty(_cartState.Items);
    }

    [Fact]
    public async Task InitializeAsync_InvalidJson_HandlesGracefully()
    {
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync("not valid json");

        await _cartState.InitializeAsync();

        Assert.Empty(_cartState.Items);
    }

    [Fact]
    public async Task AddItem_NewUnitProduct_AddsToCart()
    {
        var product = MakeProduct();

        await _cartState.AddItem(product);

        Assert.Single(_cartState.Items);
        Assert.Equal(product.Id, _cartState.Items[0].ProductId);
        Assert.Equal(product.Price, _cartState.Items[0].UnitPrice);
        Assert.Equal(1, _cartState.Items[0].Quantity);
    }

    [Fact]
    public async Task AddItem_ExistingUnitProduct_MergesQuantity()
    {
        var productId = Guid.NewGuid();
        var product = MakeProduct(id: productId);
        await _cartState.AddItem(product);

        await _cartState.AddItem(product);

        Assert.Single(_cartState.Items);
        Assert.Equal(2, _cartState.Items[0].Quantity);
    }

    [Fact]
    public async Task AddItem_WeightProduct_AddsWithWeight()
    {
        var product = MakeProduct(unitType: "Weight", price: 5m);

        await _cartState.AddItem(product, weight: 1.5m);

        Assert.Single(_cartState.Items);
        Assert.Equal(1.5m, _cartState.Items[0].Weight);
        Assert.Equal(1, _cartState.Items[0].Quantity);
        Assert.Equal(7.50m, _cartState.Items[0].LineTotal);
    }

    [Fact]
    public async Task AddItem_WeightProduct_MergesIntoOneLine()
    {
        var product = MakeProduct(unitType: "Weight", price: 5m, stock: 10m);

        await _cartState.AddItem(product, weight: 1m);
        await _cartState.AddItem(product, weight: 2m);

        Assert.Single(_cartState.Items);
        Assert.Equal(3m, _cartState.Items[0].Weight);
    }

    [Fact]
    public async Task AddItem_WeightProducts_DifferentProducts_DoNotMerge()
    {
        var p1 = MakeProduct(id: Guid.NewGuid(), unitType: "Weight", price: 5m);
        var p2 = MakeProduct(id: Guid.NewGuid(), unitType: "Weight", price: 5m);
        await _cartState.AddItem(p1, weight: 1.5m);
        await _cartState.AddItem(p2, weight: 2m);

        Assert.Equal(2, _cartState.Items.Count);
        Assert.Equal(1.5m, _cartState.Items[0].Weight);
        Assert.Equal(2m, _cartState.Items[1].Weight);
    }

    [Fact]
    public async Task AddItem_ExistingWeightProduct_MergeFiresOnChange()
    {
        var changed = 0;
        _cartState.OnChange += () => changed++;
        var product = MakeProduct(unitType: "Weight", price: 5m);
        await _cartState.AddItem(product, weight: 1.5m);
        changed = 0;

        await _cartState.AddItem(product, weight: 0.5m);

        Assert.Equal(2.0m, _cartState.Items[0].Weight);
        Assert.Equal(1, changed);
    }

    [Fact]
    public async Task AddItem_WeightMerge_ClampsToStock()
    {
        var product = MakeProduct(unitType: "Weight", price: 5m, stock: 5m);

        await _cartState.AddItem(product, weight: 3m);
        await _cartState.AddItem(product, weight: 5m);

        Assert.Single(_cartState.Items);
        Assert.Equal(5m, _cartState.Items[0].Weight);
    }

    [Fact]
    public async Task AddItem_WeightNewLine_ClampsToStock()
    {
        var product = MakeProduct(unitType: "Weight", price: 5m, stock: 0.5m);

        await _cartState.AddItem(product, weight: 1m);

        Assert.Single(_cartState.Items);
        Assert.Equal(0.5m, _cartState.Items[0].Weight);
        Assert.Equal(2.50m, _cartState.Items[0].LineTotal);
    }

    [Fact]
    public async Task AddItem_WeightMerge_ExistingWeightExceedsStock_RetainsExistingWeight()
    {
        var productId = Guid.NewGuid();
        var product = MakeProduct(id: productId, unitType: "Weight", price: 5m, stock: 5m);
        await _cartState.AddItem(product, weight: 3m);

        var outOfStock = MakeProduct(id: productId, unitType: "Weight", price: 5m, stock: 0m);

        await _cartState.AddItem(outOfStock, weight: 0.5m);

        Assert.Single(_cartState.Items);
        Assert.Equal(3m, _cartState.Items[0].Weight);
    }

    [Fact]
    public async Task AddItem_WeightMerge_NormalSum_NotClamped()
    {
        var product = MakeProduct(unitType: "Weight", price: 5m, stock: 5m);
        await _cartState.AddItem(product, weight: 1.5m);

        await _cartState.AddItem(product, weight: 0.5m);

        Assert.Single(_cartState.Items);
        Assert.Equal(2.0m, _cartState.Items[0].Weight);
    }

    [Fact]
    public async Task AddItem_WeightMerge_RefreshesStockSnapshot()
    {
        var productId = Guid.NewGuid();
        var first = MakeProduct(id: productId, unitType: "Weight", price: 5m, stock: 3m);
        var restocked = MakeProduct(id: productId, unitType: "Weight", price: 5m, stock: 8m);
        await _cartState.AddItem(first, weight: 1m);

        await _cartState.AddItem(restocked, weight: 1m);

        Assert.Single(_cartState.Items);
        Assert.Equal(2m, _cartState.Items[0].Weight);
        Assert.Equal(8m, _cartState.Items[0].Stock);
    }





    [Theory]
    [InlineData(1, true)]
    [InlineData(0.5, false)]
    [InlineData(0, false)]
    public void HasAvailableStock_UnitProduct_ReflectsWholeUnitsAvailable(decimal stock, bool expected)
    {
        Assert.Equal(expected, _cartState.HasAvailableStock(MakeProduct(stock: stock)));
    }

    [Fact]
    public async Task HasAvailableStock_UnitProduct_AllStockAlreadyInCart_IsFalse()
    {
        var product = MakeProduct(stock: 2m);
        await _cartState.AddItem(product, null, 2);

        Assert.False(_cartState.HasAvailableStock(product));
    }

    [Fact]
    public async Task HasAvailableStock_UnitProduct_StockPartiallyInCart_IsTrue()
    {
        var product = MakeProduct(stock: 2m);
        await _cartState.AddItem(product, null, 1);

        Assert.True(_cartState.HasAvailableStock(product));
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(0, false)]
    public void HasAvailableStock_WeightProduct_ReflectsPositiveRemainder(decimal stock, bool expected)
    {
        Assert.Equal(expected, _cartState.HasAvailableStock(MakeProduct(unitType: "Weight", price: 5m, stock: stock)));
    }

    [Fact]
    public async Task HasAvailableStock_WeightProduct_AllStockReservedInCart_IsFalse()
    {
        var product = MakeProduct(unitType: "Weight", price: 5m, stock: 2m);
        await _cartState.AddItem(product, weight: 2m);

        Assert.False(_cartState.HasAvailableStock(product));
    }

    [Fact]
    public async Task HasAvailableStock_WeightProduct_RemainderReservedInCart_IsTrue()
    {
        var product = MakeProduct(unitType: "Weight", price: 5m, stock: 2m);
        await _cartState.AddItem(product, weight: 1.5m);

        Assert.True(_cartState.HasAvailableStock(product));
    }

    [Fact]
    public async Task UpdateQuantity_WeightItem_ClampsToStock()
    {
        var product = MakeProduct(unitType: "Weight", price: 10m, stock: 5m);
        await _cartState.AddItem(product, weight: 1m);

        await _cartState.UpdateQuantity(0, 10);

        Assert.Equal(5m, _cartState.Items[0].Weight);
        Assert.Equal(50m, _cartState.Items[0].LineTotal);
    }

    [Fact]
    public async Task UpdateQuantity_LegacyZeroStockWeight_BlocksIncreaseOnly()
    {
        var product = MakeProduct(unitType: "Weight", price: 10m, stock: 5m);
        await _cartState.AddItem(product, weight: 3m);
        _cartState.Items[0].Stock = 0;

        await _cartState.UpdateQuantity(0, 5);
        Assert.Equal(3m, _cartState.Items[0].Weight);

        await _cartState.UpdateQuantity(0, 1);
        Assert.Equal(1m, _cartState.Items[0].Weight);
    }

    [Fact]
    public async Task RemoveItem_ValidIndex_RemovesAndPersists()
    {
        var product = MakeProduct();
        await _cartState.AddItem(product);
        Assert.Single(_cartState.Items);

        await _cartState.RemoveItem(0);

        Assert.Empty(_cartState.Items);
    }

    [Fact]
    public async Task RemoveItem_InvalidIndex_DoesNothing()
    {
        var product = MakeProduct();
        await _cartState.AddItem(product);

        await _cartState.RemoveItem(5);

        Assert.Single(_cartState.Items);
    }

    [Fact]
    public async Task RemoveItem_RemovingLastItem_AdjustsSelectedIndex()
    {
        var p1 = MakeProduct(id: Guid.NewGuid());
        var p2 = MakeProduct(id: Guid.NewGuid());
        await _cartState.AddItem(p1);
        await _cartState.AddItem(p2);
        await _cartState.SelectNext();

        await _cartState.RemoveItem(1);

        Assert.Equal(0, _cartState.SelectedIndex);
    }

    [Fact]
    public async Task UpdateQuantity_UnitItem_UpdatesQuantityAndLineTotal()
    {
        var product = MakeProduct(price: 10m);
        await _cartState.AddItem(product);

        await _cartState.UpdateQuantity(0, 5);

        Assert.Equal(5, _cartState.Items[0].Quantity);
        Assert.Equal(50m, _cartState.Items[0].LineTotal);
    }

    [Fact]
    public async Task UpdateQuantity_WeightItem_UpdatesWeightAndLineTotal()
    {
        var product = MakeProduct(unitType: "Weight", price: 10m);
        await _cartState.AddItem(product, weight: 1m);

        await _cartState.UpdateQuantity(0, 2.5m);

        Assert.Equal(2.5m, _cartState.Items[0].Weight);
        Assert.Equal(25m, _cartState.Items[0].LineTotal);
    }

    [Fact]
    public async Task UpdateQuantity_ZeroOrNegative_RemovesItem()
    {
        var product = MakeProduct();
        await _cartState.AddItem(product);

        await _cartState.UpdateQuantity(0, 0);

        Assert.Empty(_cartState.Items);
    }









    [Fact]
    public async Task UpdateQuantity_WeightItem_OffGridTypedValue_Snaps()
    {
        var product = MakeProduct(unitType: "Weight", price: 10m);
        await _cartState.AddItem(product, weight: 1m);

        await _cartState.UpdateQuantity(0, 1.555m);

        Assert.Equal(1.56m, _cartState.Items[0].Weight);
        Assert.Equal(15.6m, _cartState.Items[0].LineTotal);



        await _cartState.UpdateQuantity(0, 1.5m);
        Assert.Equal(1.5m, _cartState.Items[0].Weight);

        await _cartState.UpdateQuantity(0, 1.55m);
        Assert.Equal(1.55m, _cartState.Items[0].Weight);
    }



    [Fact]
    public async Task UpdateQuantity_WeightItem_SubGridValue_RemovesLine()
    {
        var product = MakeProduct(unitType: "Weight", price: 10m);
        await _cartState.AddItem(product, weight: 1m);

        await _cartState.UpdateQuantity(0, 0.004m);

        Assert.Empty(_cartState.Items);
    }




    [Fact]
    public async Task InitializeAsync_OffGridStoredWeight_SnapsToCanonicalGrid()
    {
        var offGrid = new CartItem { ProductId = Guid.NewGuid(), ProductName = "OffGrid", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = 1.555m };
        var onGrid = new CartItem { ProductId = Guid.NewGuid(), ProductName = "OnGrid", UnitPrice = 10m, Quantity = 2 };
        var json = JsonSerializer.Serialize(new List<CartItem> { offGrid, onGrid });
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();

        await TestWait.UntilAsync(() => _cartState.Items.Count == 2);
        Assert.Equal(1.56m, _cartState.Items[0].Weight);
        Assert.Equal(2, _cartState.Items[1].Quantity);
    }




    [Fact]
    public async Task InitializeAsync_SubGridStoredWeight_DropsLine()
    {
        var subGrid = new CartItem { ProductId = Guid.NewGuid(), ProductName = "SubGrid", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = 0.004m };
        var valid = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Valid", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = 0.5m };
        var json = JsonSerializer.Serialize(new List<CartItem> { subGrid, valid });
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();

        await TestWait.UntilAsync(() => _cartState.Items.Count == 1);
        Assert.Equal("Valid", _cartState.Items[0].ProductName);
        Assert.Equal(0.5m, _cartState.Items[0].Weight);
    }









    [Fact]
    public async Task InitializeAsync_NegativeStoredWeight_DropsLine()
    {
        var negative = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Negative", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = -1.5m };
        var valid = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Valid", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = 1.5m };
        var json = JsonSerializer.Serialize(new List<CartItem> { negative, valid });
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();

        await TestWait.UntilAsync(() => _cartState.Items.Count == 1);
        Assert.Equal("Valid", _cartState.Items[0].ProductName);
        Assert.Equal(1.5m, _cartState.Items[0].Weight);
    }



    [Fact]
    public async Task InitializeAsync_ZeroOrNullStoredWeight_DropsLines()
    {
        var zero = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Zero", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = 0m };
        var nullWeight = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Null", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = null };
        var json = JsonSerializer.Serialize(new List<CartItem> { zero, nullWeight });
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();

        await TestWait.UntilAsync(() => _cartState.Items.Count == 0);
        Assert.Empty(_cartState.Items);
    }



    [Fact]
    public async Task InitializeAsync_NegativeStoredQuantity_DropsLine()
    {
        var negative = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Negative", UnitPrice = 10m, Quantity = -2, LineTotal = -20m };
        var valid = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Valid", UnitPrice = 10m, Quantity = 3 };
        var json = JsonSerializer.Serialize(new List<CartItem> { negative, valid });
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();

        await TestWait.UntilAsync(() => _cartState.Items.Count == 1);
        Assert.Equal("Valid", _cartState.Items[0].ProductName);
        Assert.Equal(3, _cartState.Items[0].Quantity);
    }


    [Fact]
    public async Task InitializeAsync_ZeroStoredQuantity_DropsLine()
    {
        var zero = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Zero", UnitPrice = 10m, Quantity = 0 };
        var valid = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Valid", UnitPrice = 10m, Quantity = 2 };
        var json = JsonSerializer.Serialize(new List<CartItem> { zero, valid });
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();

        await TestWait.UntilAsync(() => _cartState.Items.Count == 1);
        Assert.Equal("Valid", _cartState.Items[0].ProductName);
    }



    [Fact]
    public async Task InitializeAsync_NegativeStoredUnitPrice_DropsLine()
    {
        var negativePrice = new CartItem { ProductId = Guid.NewGuid(), ProductName = "NegativePrice", UnitPrice = -5m, Quantity = 2, LineTotal = -10m };
        var valid = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Valid", UnitPrice = 10m, Quantity = 1 };
        var json = JsonSerializer.Serialize(new List<CartItem> { negativePrice, valid });
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();

        await TestWait.UntilAsync(() => _cartState.Items.Count == 1);
        Assert.Equal("Valid", _cartState.Items[0].ProductName);
    }




    [Fact]
    public async Task InitializeAsync_TwoDecimalStoredWeight_KeptAsIs()
    {
        var twoDecimals = new CartItem { ProductId = Guid.NewGuid(), ProductName = "TwoDecimals", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = 1.25m };
        var json = JsonSerializer.Serialize(new List<CartItem> { twoDecimals });
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();

        await TestWait.UntilAsync(() => _cartState.Items.Count == 1);
        Assert.Equal("TwoDecimals", _cartState.Items[0].ProductName);
        Assert.Equal(1.25m, _cartState.Items[0].Weight);
    }














    [Fact]
    public async Task InitializeAsync_NearMaxValueStoredWeight_ClampsLineAndKeepsSiblings()
    {
        var crafted = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Crafted", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = decimal.MaxValue - 1m };
        var validWeight = new CartItem { ProductId = Guid.NewGuid(), ProductName = "ValidWeight", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = 1.5m };
        var validUnit = new CartItem { ProductId = Guid.NewGuid(), ProductName = "ValidUnit", UnitPrice = 10m, Quantity = 3 };
        var json = JsonSerializer.Serialize(new List<CartItem> { crafted, validWeight, validUnit });
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();


        await TestWait.UntilAsync(() => _cartState.Items.Count == 3);
        Assert.Equal("Crafted", _cartState.Items[0].ProductName);
        Assert.Equal(CartLimits.MaxQuantityPerLine, _cartState.Items[0].Weight);
        Assert.Equal("ValidWeight", _cartState.Items[1].ProductName);
        Assert.Equal(1.5m, _cartState.Items[1].Weight);
        Assert.Equal("ValidUnit", _cartState.Items[2].ProductName);
        Assert.Equal(3, _cartState.Items[2].Quantity);
    }




    [Fact]
    public async Task InitializeAsync_AboveCapStoredWeight_ClampsToCap()
    {
        var crafted = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Crafted", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = 50000m };
        var json = JsonSerializer.Serialize(new List<CartItem> { crafted });
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();

        await TestWait.UntilAsync(() => _cartState.Items.Count == 1);
        Assert.Equal(CartLimits.MaxQuantityPerLine, _cartState.Items[0].Weight);
    }



    [Fact]
    public async Task InitializeAsync_NegativeHugeStoredWeight_DropsLine()
    {
        var crafted = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Crafted", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = decimal.MinValue };
        var valid = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Valid", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = 2m };
        var json = JsonSerializer.Serialize(new List<CartItem> { crafted, valid });
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();

        await TestWait.UntilAsync(() => _cartState.Items.Count == 1);
        Assert.Equal("Valid", _cartState.Items[0].ProductName);
        Assert.Equal(2m, _cartState.Items[0].Weight);
    }



    [Fact]
    public async Task InitializeAsync_CraftedMaxValueStoredQuantity_ClampsLine()
    {
        var crafted = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Crafted", UnitPrice = 10m, Quantity = decimal.MaxValue };
        var valid = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Valid", UnitPrice = 10m, Quantity = 2 };
        var json = JsonSerializer.Serialize(new List<CartItem> { crafted, valid });
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();

        await TestWait.UntilAsync(() => _cartState.Items.Count == 2);
        Assert.Equal("Crafted", _cartState.Items[0].ProductName);
        Assert.Equal(CartLimits.MaxQuantityPerLine, _cartState.Items[0].Quantity);
        Assert.Equal("Valid", _cartState.Items[1].ProductName);
        Assert.Equal(2, _cartState.Items[1].Quantity);
    }



    [Fact]
    public async Task InitializeAsync_LegitCartAtAndBelowCap_KeptByteIdentical()
    {
        var weight = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Weight", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = 12.34m };
        var weightAtCap = new CartItem { ProductId = Guid.NewGuid(), ProductName = "WeightAtCap", UnitType = "Weight", UnitPrice = 10m, Quantity = 1, Weight = 9999.99m };
        var unitAtCap = new CartItem { ProductId = Guid.NewGuid(), ProductName = "UnitAtCap", UnitPrice = 10m, Quantity = CartLimits.MaxQuantityPerLine };
        var unit = new CartItem { ProductId = Guid.NewGuid(), ProductName = "Unit", UnitPrice = 10m, Quantity = 5 };
        var json = JsonSerializer.Serialize(new List<CartItem> { weight, weightAtCap, unitAtCap, unit });
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();

        await TestWait.UntilAsync(() => _cartState.Items.Count == 4);
        Assert.Equal(12.34m, _cartState.Items[0].Weight);
        Assert.Equal(9999.99m, _cartState.Items[1].Weight);
        Assert.Equal(CartLimits.MaxQuantityPerLine, _cartState.Items[2].Quantity);
        Assert.Equal(5, _cartState.Items[3].Quantity);
    }

    [Fact]
    public async Task AddItem_SetsStockSnapshot()
    {
        var product = MakeProduct(stock: 5m);

        await _cartState.AddItem(product);

        Assert.Equal(5m, _cartState.Items[0].Stock);
    }

    [Fact]
    public async Task AddItem_Merge_RefreshesStockSnapshot()
    {
        var productId = Guid.NewGuid();
        var first = MakeProduct(id: productId, stock: 5m);
        var restocked = MakeProduct(id: productId, stock: 8m);
        await _cartState.AddItem(first);

        await _cartState.AddItem(restocked);

        Assert.Single(_cartState.Items);
        Assert.Equal(2, _cartState.Items[0].Quantity);
        Assert.Equal(8m, _cartState.Items[0].Stock);
    }

    [Fact]
    public async Task AddItem_Merge_ClampsQuantityToStock()
    {
        var product = MakeProduct(stock: 5m);
        await _cartState.AddItem(product, quantity: 3);

        await _cartState.AddItem(product, quantity: 5);

        Assert.Single(_cartState.Items);
        Assert.Equal(5, _cartState.Items[0].Quantity);
    }

    [Fact]
    public async Task UpdateQuantity_UnitItem_ClampsToStock()
    {
        var product = MakeProduct(stock: 5m);
        await _cartState.AddItem(product);

        await _cartState.UpdateQuantity(0, 10);

        Assert.Equal(5, _cartState.Items[0].Quantity);
        Assert.Equal(50m, _cartState.Items[0].LineTotal);
    }

    [Fact]
    public async Task UpdateQuantity_LegacyZeroStock_BlocksIncreaseOnly()
    {
        var product = MakeProduct(stock: 5m);
        await _cartState.AddItem(product);
        await _cartState.UpdateQuantity(0, 3);
        _cartState.Items[0].Stock = 0;

        await _cartState.UpdateQuantity(0, 5);
        Assert.Equal(3, _cartState.Items[0].Quantity);

        await _cartState.UpdateQuantity(0, 1);
        Assert.Equal(1, _cartState.Items[0].Quantity);
    }

    [Fact]
    public async Task UpdateQuantity_InvalidIndex_DoesNothing()
    {
        var product = MakeProduct();
        await _cartState.AddItem(product);

        await _cartState.UpdateQuantity(5, 10);

        Assert.Single(_cartState.Items);
        Assert.Equal(1, _cartState.Items[0].Quantity);
    }

    [Fact]
    public async Task ClearCart_EmptiesItemsAndResetsSelection()
    {
        var product = MakeProduct();
        await _cartState.AddItem(product);
        _cartState.SelectedIndex = 0;

        await _cartState.ClearCart();

        Assert.Empty(_cartState.Items);
        Assert.Equal(-1, _cartState.SelectedIndex);
    }

    [Fact]
    public async Task SelectNext_IncrementsSelection()
    {
        var p1 = MakeProduct(id: Guid.NewGuid());
        var p2 = MakeProduct(id: Guid.NewGuid());
        await _cartState.AddItem(p1);
        await _cartState.AddItem(p2);
        _cartState.SelectedIndex = 0;

        await _cartState.SelectNext();

        Assert.Equal(1, _cartState.SelectedIndex);
    }

    [Fact]
    public async Task SelectNext_AtLastItem_StaysAtLast()
    {
        var product = MakeProduct();
        await _cartState.AddItem(product);
        _cartState.SelectedIndex = 0;

        await _cartState.SelectNext();

        Assert.Equal(0, _cartState.SelectedIndex);
    }

    [Fact]
    public async Task SelectNext_EmptyCart_StaysMinusOne()
    {
        await _cartState.SelectNext();

        Assert.Equal(-1, _cartState.SelectedIndex);
    }

    [Fact]
    public async Task SelectPrevious_DecrementsSelection()
    {
        var p1 = MakeProduct(id: Guid.NewGuid());
        var p2 = MakeProduct(id: Guid.NewGuid());
        await _cartState.AddItem(p1);
        await _cartState.AddItem(p2);
        _cartState.SelectedIndex = 1;

        await _cartState.SelectPrevious();

        Assert.Equal(0, _cartState.SelectedIndex);
    }

    [Fact]
    public async Task SelectPrevious_AtMinusOne_StaysAtMinusOne()
    {
        var product = MakeProduct();
        await _cartState.AddItem(product);

        await _cartState.SelectPrevious();

        Assert.Equal(-1, _cartState.SelectedIndex);
    }

    [Fact]
    public async Task SelectPrevious_EmptyCart_StaysMinusOne()
    {
        await _cartState.SelectPrevious();

        Assert.Equal(-1, _cartState.SelectedIndex);
    }

    [Fact]
    public async Task RemoveSelected_WithValidSelection_RemovesItem()
    {
        var product = MakeProduct();
        await _cartState.AddItem(product);
        _cartState.SelectedIndex = 0;

        await _cartState.RemoveSelected();

        Assert.Empty(_cartState.Items);
    }

    [Fact]
    public async Task RemoveSelected_WithoutSelection_DoesNothing()
    {
        var product = MakeProduct();
        await _cartState.AddItem(product);

        await _cartState.RemoveSelected();

        Assert.Single(_cartState.Items);
    }

    [Fact]
    public void GetSubTotal_SumsLineTotals()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 10m, Quantity = 2, LineTotal = 20m },
            new() { ProductId = Guid.NewGuid(), ProductName = "B", UnitPrice = 5m, Quantity = 3, LineTotal = 15m },
        };
        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, items);

        var result = _cartState.GetSubTotal();

        Assert.Equal(35m, result);
    }

    [Fact]
    public void GetTaxTotal_SumsLineTaxes()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 10m, Quantity = 2, LineTotal = 20m, TaxRate = 0.21m },
            new() { ProductId = Guid.NewGuid(), ProductName = "B", UnitPrice = 5m, Quantity = 3, LineTotal = 15m, TaxRate = 0.10m },
        };
        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, items);

        var result = _cartState.GetTaxTotal();

        Assert.Equal(5.70m, result);
    }

    [Fact]
    public void GetTotal_ReturnsSubTotalPlusTaxTotal()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 10m, Quantity = 2, LineTotal = 20m, TaxRate = 0.21m },
        };
        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, items);

        var result = _cartState.GetTotal();

        Assert.Equal(24.20m, result);
    }





    [Fact]
    public void GetSubTotal_CraftedLineTotalsNearMaxValue_SaturatesInsteadOfThrowing()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 1m, Quantity = 1, LineTotal = decimal.MaxValue },
            new() { ProductId = Guid.NewGuid(), ProductName = "B", UnitPrice = 1m, Quantity = 1, LineTotal = decimal.MaxValue },
        };
        SetItems(items);

        var result = _cartState.GetSubTotal();

        Assert.Equal(decimal.MaxValue, result);
    }

    [Fact]
    public void GetTaxTotal_CraftedLineTotalAndTaxRate_DoesNotThrow()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 1m, Quantity = 1, LineTotal = decimal.MaxValue, TaxRate = 2m },
        };
        SetItems(items);

        var result = _cartState.GetTaxTotal();

        Assert.Equal(decimal.MaxValue, result);
    }

    [Fact]
    public void GetTotal_SaturatedSubtotalAndTax_DoesNotThrow()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 1m, Quantity = 1, LineTotal = decimal.MaxValue, TaxRate = 1m },
        };
        SetItems(items);

        var result = _cartState.GetTotal();


        Assert.Equal(decimal.MaxValue, result);
    }

    [Fact]
    public void GetSubTotal_NegativeLineTotal_FloorsAtZero()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 1m, Quantity = 1, LineTotal = -5m },
        };
        SetItems(items);

        Assert.Equal(0m, _cartState.GetSubTotal());
    }

    [Fact]
    public async Task GetStockCap_UnitItem_EqualsFlooredStock()
    {
        var product = MakeProduct(stock: 5m);
        await _cartState.AddItem(product);

        var cap = _cartState.GetStockCap(_cartState.Items[0]);

        Assert.Equal(5m, cap);
    }

    [Fact]
    public async Task GetStockCap_UnitItem_FloorsFractionalStock()
    {
        var product = MakeProduct(stock: 5.7m);
        await _cartState.AddItem(product);

        var cap = _cartState.GetStockCap(_cartState.Items[0]);

        Assert.Equal(5m, cap);
    }

    [Fact]
    public void GetStockCap_ZeroStock_ReturnsZero()
    {
        var item = new CartItem { ProductName = "A", UnitType = "Unit", Quantity = 0, Stock = 0m };

        var cap = _cartState.GetStockCap(item);

        Assert.Equal(0m, cap);
    }

    [Fact]
    public async Task GetStockCap_UnitItem_MatchesClampAtCap()
    {
        var product = MakeProduct(stock: 5m);
        await _cartState.AddItem(product, quantity: 3);

        var cap = _cartState.GetStockCap(_cartState.Items[0]);
        Assert.Equal(5m, cap);
        Assert.True(_cartState.Items[0].Quantity < cap);

        await _cartState.UpdateQuantity(0, 10);

        Assert.Equal(5, _cartState.Items[0].Quantity);
        Assert.Equal(cap, _cartState.GetStockCap(_cartState.Items[0]));
    }

    [Fact]
    public async Task GetStockCap_WeightItem_MatchesClampAtCap()
    {
        var product = MakeProduct(unitType: "Weight", price: 5m, stock: 5.7m);
        await _cartState.AddItem(product, weight: 1m);

        var cap = _cartState.GetStockCap(_cartState.Items[0]);
        Assert.Equal(5.7m, cap);
        Assert.True((_cartState.Items[0].Weight ?? 0m) < cap);

        await _cartState.UpdateQuantity(0, 10);

        Assert.Equal(5.7m, _cartState.Items[0].Weight);
        Assert.Equal(cap, _cartState.GetStockCap(_cartState.Items[0]));
    }

    [Fact]
    public async Task GetStockCap_WeightItem_WeightAboveStock_ReturnsWeight()
    {
        var product = MakeProduct(unitType: "Weight", price: 5m, stock: 5m);
        await _cartState.AddItem(product, weight: 3m);
        _cartState.Items[0].Weight = 6m;

        var cap = _cartState.GetStockCap(_cartState.Items[0]);

        Assert.Equal(6m, cap);
    }






    [Fact]
    public void GetStockCap_UnitItem_CraftedStockNearMaxValue_SaturatesAtIntMax()
    {
        var item = new CartItem { ProductName = "A", UnitType = "Unit", Quantity = 1, Stock = decimal.MaxValue };

        var cap = _cartState.GetStockCap(item);

        Assert.Equal(int.MaxValue, cap);
    }

    [Fact]
    public void GetStockCap_UnitItem_NegativeStock_FloorsAtZero()
    {
        var item = new CartItem { ProductName = "A", UnitType = "Unit", Quantity = 0, Stock = -10m };

        var cap = _cartState.GetStockCap(item);

        Assert.Equal(0m, cap);
    }

    [Fact]
    public void GetStockCap_UnitItem_NegativeStock_KeepsExistingQuantityCap()
    {


        var item = new CartItem { ProductName = "A", UnitType = "Unit", Quantity = 3, Stock = -10m };

        var cap = _cartState.GetStockCap(item);

        Assert.Equal(3m, cap);
    }

    [Fact]
    public void GetStockCap_WeightItem_NegativeWeightAndStock_FloorsAtZero()
    {
        var item = new CartItem { ProductName = "A", UnitType = "Weight", Quantity = 1, Weight = -5m, Stock = -2m };

        var cap = _cartState.GetStockCap(item);

        Assert.Equal(0m, cap);
    }



    [Fact]
    public async Task InitializeAsync_CraftedStockNearMaxValue_GetStockCapStaysSane()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "Crafted", UnitPrice = 10m, Quantity = 1, Stock = decimal.MaxValue }
        };
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .ReturnsAsync(JsonSerializer.Serialize(items));

        await _cartState.InitializeAsync();

        Assert.Single(_cartState.Items);
        Assert.Equal(int.MaxValue, _cartState.GetStockCap(_cartState.Items[0]));
    }








    [Fact]
    public async Task AddItem_ExistingUnitProduct_CraftedQuantityNearMaxValue_RefusedWithoutThrowing()
    {
        var product = MakeProduct(stock: decimal.MaxValue);
        SetItems(new List<CartItem>
        {
            new() { ProductId = product.Id, ProductName = "A", UnitType = "Unit", UnitPrice = 10m, Quantity = decimal.MaxValue, Stock = decimal.MaxValue }
        });

        var outcome = await _cartState.AddItem(product);

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Equal(decimal.MaxValue, _cartState.Items[0].Quantity);
    }

    [Fact]
    public async Task AddItem_ExistingWeightProduct_CraftedWeightNearMaxValue_RefusedWithoutThrowing()
    {
        var product = MakeProduct(unitType: "Weight", price: 5m, stock: decimal.MaxValue);
        SetItems(new List<CartItem>
        {
            new() { ProductId = product.Id, ProductName = "A", UnitType = "Weight", UnitPrice = 5m, Quantity = 1, Weight = decimal.MaxValue, Stock = decimal.MaxValue }
        });

        var outcome = await _cartState.AddItem(product, weight: 1m);

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Equal(decimal.MaxValue, _cartState.Items[0].Weight);
    }



    [Fact]
    public async Task UpdateQuantity_UnitItem_CraftedHugeQuantity_ClampsToStockCap()
    {
        var product = MakeProduct(stock: 5m);
        await _cartState.AddItem(product);

        await _cartState.UpdateQuantity(0, decimal.MaxValue);

        Assert.Equal(5, _cartState.Items[0].Quantity);
    }

    [Fact]
    public async Task Mutations_FireOnChange()
    {
        var changed = false;
        _cartState.OnChange += () => changed = true;
        var product = MakeProduct();

        await _cartState.AddItem(product);

        Assert.True(changed);
    }









    [Fact]
    public async Task AddItem_Concurrent_SecondWaitsForFirst_GatesOnSetItem()
    {
        var product = MakeProduct();

        _localStorage.ArmSetItemGate();
        var first = _cartState.AddItem(product);
        var second = _cartState.AddItem(product);
        await Task.WhenAll(first, second);


        Assert.Single(_cartState.Items);
        Assert.Equal(product.Id, _cartState.Items[0].ProductId);
        Assert.Equal(2, _cartState.Items[0].Quantity);
        Assert.Equal(20m, _cartState.GetSubTotal());


        Assert.Empty(_localStorage.SetItemWrites);
        var flush = _cartState.FlushPendingPersistAsync();
        Assert.False(flush.IsCompleted);

        _localStorage.CompleteSetItemGate();
        await flush;


        Assert.Single(_localStorage.SetItemWrites);
        var lastWrite = JsonSerializer.Deserialize<List<CartItem>>(_localStorage.LastSetItemPayload);
        Assert.Single(lastWrite!);
        Assert.Equal(product.Id, lastWrite![0].ProductId);
        Assert.Equal(2, lastWrite[0].Quantity);
    }






    [Fact]
    public async Task AddItem_RapidConcurrentAdds_MergeIntoSingleLine()
    {
        var product = MakeProduct();

        var first = _cartState.AddItem(product);
        var second = _cartState.AddItem(product);
        var third = _cartState.AddItem(product);

        await Task.WhenAll(first, second, third);

        Assert.Single(_cartState.Items);
        Assert.Equal(3, _cartState.Items[0].Quantity);
        Assert.Equal(30m, _cartState.GetSubTotal());




        _fakeTime.Advance(TimeSpan.FromMilliseconds(CartStateBase<CartItem>.DebounceDelayMilliseconds));





        Assert.NotEmpty(_localStorage.SetItemWriteSignals);
        await _localStorage.SetItemWriteSignals[^1];
        Assert.Single(_localStorage.SetItemWrites);
        Assert.Equal(3, JsonSerializer.Deserialize<List<CartItem>>(_localStorage.LastSetItemPayload)![0].Quantity);
    }





    [Fact]
    public async Task AddItem_RapidConcurrentAdds_ClampQuantityToStock()
    {
        var product = MakeProduct(stock: 2m);

        var first = _cartState.AddItem(product);
        var second = _cartState.AddItem(product);
        var third = _cartState.AddItem(product);

        await Task.WhenAll(first, second, third);

        Assert.Single(_cartState.Items);
        Assert.Equal(2, _cartState.Items[0].Quantity);

        await _cartState.FlushPendingPersistAsync();
        Assert.Single(_localStorage.SetItemWrites);
        Assert.Equal(2, JsonSerializer.Deserialize<List<CartItem>>(_localStorage.LastSetItemPayload)![0].Quantity);
    }





    [Fact]
    public async Task AddItem_RapidConcurrentWeightAdds_MergeIntoSingleLine()
    {
        var product = MakeProduct(unitType: "Weight", price: 5m, stock: 5m);

        var first = _cartState.AddItem(product, weight: 0.5m);
        var second = _cartState.AddItem(product, weight: 0.3m);

        await Task.WhenAll(first, second);

        Assert.Single(_cartState.Items);
        Assert.Equal(0.8m, _cartState.Items[0].Weight);
        Assert.Equal(4.00m, _cartState.GetSubTotal());

        await _cartState.FlushPendingPersistAsync();
        Assert.Single(_localStorage.SetItemWrites);
        Assert.Equal(0.8m, JsonSerializer.Deserialize<List<CartItem>>(_localStorage.LastSetItemPayload)![0].Weight);
    }





    [Fact]
    public async Task AddItem_RapidConcurrentWeightAdds_ClampToStock()
    {
        var product = MakeProduct(unitType: "Weight", price: 5m, stock: 0.7m);

        var first = _cartState.AddItem(product, weight: 0.5m);
        var second = _cartState.AddItem(product, weight: 0.3m);

        await Task.WhenAll(first, second);

        Assert.Single(_cartState.Items);
        Assert.Equal(0.7m, _cartState.Items[0].Weight);

        await _cartState.FlushPendingPersistAsync();
        Assert.Single(_localStorage.SetItemWrites);
        Assert.Equal(0.7m, JsonSerializer.Deserialize<List<CartItem>>(_localStorage.LastSetItemPayload)![0].Weight);
    }





    [Fact]
    public async Task Debounce_NoWriteBeforeDelay_ExactlyOneMergedWriteAfter()
    {
        var product = MakeProduct();

        await _cartState.AddItem(product);
        await _cartState.AddItem(product);
        Assert.Empty(_localStorage.SetItemWrites);

        _fakeTime.Advance(TimeSpan.FromMilliseconds(CartStateBase<CartItem>.DebounceDelayMilliseconds - 1));
        Assert.Empty(_localStorage.SetItemWrites);

        _fakeTime.Advance(TimeSpan.FromMilliseconds(1));




        Assert.NotEmpty(_localStorage.SetItemWriteSignals);
        await _localStorage.SetItemWriteSignals[^1];

        Assert.Single(_localStorage.SetItemWrites);
        Assert.Equal(2, JsonSerializer.Deserialize<List<CartItem>>(_localStorage.LastSetItemPayload)![0].Quantity);
    }



    [Fact]
    public async Task DisposeAsync_FlushesPendingDebouncedSave()
    {
        var product = MakeProduct();
        var logger = new Mock<ILogger<PosCartState>>();
        var cart = new PosCartState(_storage, logger.Object, new TestFeatureFlags(), _fakeTime);

        await cart.AddItem(product);
        await cart.AddItem(product);
        Assert.Empty(_localStorage.SetItemWrites);

        await ((IAsyncDisposable)cart).DisposeAsync();

        Assert.Single(_localStorage.SetItemWrites);
        Assert.Equal(2, JsonSerializer.Deserialize<List<CartItem>>(_localStorage.LastSetItemPayload)![0].Quantity);
    }




    [Fact]
    public async Task FlushPendingPersistAsync_WriteFailure_LogsWarningThrowsOnExplicitFlushAndKeepsCartUsable()
    {
        var product = MakeProduct();
        var logger = new Mock<ILogger<PosCartState>>();
        var cart = new PosCartState(_storage, logger.Object, new TestFeatureFlags(), _fakeTime);

        var failuresLeft = 1;
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<IJSVoidResult>("setItem", It.IsAny<object?[]?>()))
            .Returns((string methodName, object?[]? args) =>
            {
                if (Interlocked.Exchange(ref failuresLeft, 0) == 1)
                    return ValueTask.FromException<IJSVoidResult>(new JSException("storage full"));
                return _localStorage.HandleSetItem(args);
            });

        await cart.AddItem(product);



        await Assert.ThrowsAnyAsync<Exception>(() => cart.FlushPendingPersistAsync());

        logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => true),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);


        await cart.AddItem(product);
        await ((IAsyncDisposable)cart).DisposeAsync();

        Assert.Single(_localStorage.SetItemWrites);
        Assert.Equal(2, JsonSerializer.Deserialize<List<CartItem>>(_localStorage.LastSetItemPayload)![0].Quantity);
    }
}
