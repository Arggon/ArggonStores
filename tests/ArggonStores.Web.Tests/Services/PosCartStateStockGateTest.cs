using System.Reflection;
using System.Text.Json;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop.Infrastructure;

namespace ArggonStores.Web.Tests.Services;












public class PosCartStateStockGateTest
{
    private readonly FakeLocalStorageModule _localStorage = new();
    private readonly LocalStorage _storage;
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly PosCartState _cartState;

    public PosCartStateStockGateTest()
    {
        var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(_localStorage.Object);
        _storage = new LocalStorage(jsRuntime.Object);
        _cartState = new PosCartState(_storage, Mock.Of<ILogger<PosCartState>>(), new TestFeatureFlags(), _fakeTime);
    }

    private static ProductDto Unit(decimal stock, Guid? id = null)
        => CatalogTestFixtures.MakeProduct(id, price: 10m, taxRate: 0.21m, stock: stock);

    private static ProductDto Weight(decimal stock, Guid? id = null)
        => CatalogTestFixtures.MakeProduct(id, unitType: "Weight", price: 5m, taxRate: 0.21m, stock: stock);



    private void SetItems(List<CartItem> items)
    {
        typeof(CartStateBase<CartItem>)
            .GetField("_items", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(_cartState, items);
    }

    [Fact]
    public async Task AddItem_ZeroStockUnitProduct_IsRefused_AndAddsNoLine()
    {
        var product = Unit(stock: 0m);

        var outcome = await _cartState.AddItem(product);

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Empty(_cartState.Items);
    }

    [Fact]
    public async Task AddItem_ZeroStockWeightProduct_IsRefused_AndAddsNoLine()
    {
        var product = Weight(stock: 0m);

        var outcome = await _cartState.AddItem(product, 1m);

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Empty(_cartState.Items);
    }

    [Fact]
    public async Task AddItem_UnitProduct_IsAccepted_UpToStock_ThenRefused()
    {
        var product = Unit(stock: 2m);

        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product));
        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product));

        var single = Assert.Single(_cartState.Items);
        Assert.Equal(2, single.Quantity);


        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product));
        Assert.Equal(2, single.Quantity);
    }

    [Fact]
    public async Task AddItem_WeightProduct_ClampsToStock_ThenRefusesOnceFullyReserved()
    {
        var product = Weight(stock: 1m);

        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product, 0.6m));



        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product, 0.6m));
        var single = Assert.Single(_cartState.Items);
        Assert.Equal(1m, single.Weight);

        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product, 1m));
        Assert.Equal(1m, single.Weight);
    }




    [Fact]
    public async Task AddItem_WeightAboveStock_IsStillClampedToStock_AndReportedAsAdded()
    {
        var product = Weight(stock: 0.5m);

        var outcome = await _cartState.AddItem(product, 1m);

        Assert.Equal(CartAddOutcome.Added, outcome);
        var single = Assert.Single(_cartState.Items);
        Assert.Equal(0.5m, single.Weight);
    }




    [Fact]
    public async Task AddItem_RestoredLineAboveStock_CannotKeepGrowing()
    {
        var product = Unit(stock: 2m);
        SetItems(new List<CartItem>
        {
            new()
            {
                ProductId = product.Id, ProductName = "Test Product", UnitType = CartItem.UnitTypeUnit,
                UnitPrice = 10m, Quantity = 5, Stock = 2m, LineTotal = 50m, TaxRate = 0.21m
            }
        });

        var outcome = await _cartState.AddItem(product);

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Equal(5, _cartState.Items[0].Quantity);
    }

    [Fact]
    public async Task AddItem_RestoredWeightLineAboveStock_CannotKeepGrowing()
    {
        var product = Weight(stock: 1m);
        SetItems(new List<CartItem>
        {
            new()
            {
                ProductId = product.Id, ProductName = "Test Product", UnitType = CartItem.UnitTypeWeight,
                UnitPrice = 5m, Quantity = 1, Weight = 3m, Stock = 1m, LineTotal = 15m, TaxRate = 0.21m
            }
        });

        var outcome = await _cartState.AddItem(product, 1m);

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Equal(3m, _cartState.Items[0].Weight);
    }



    [Fact]
    public async Task AddItem_Refused_MutatesNothing_PersistsNothing_AndRaisesNoChange()
    {
        var changes = 0;
        _cartState.OnChange += () => changes++;
        _cartState.AddItem(Unit(stock: 3m));

        var outcome = await _cartState.AddItem(Unit(stock: 0m));

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Single(_cartState.Items);
        Assert.Equal(1, changes);

        _fakeTime.Advance(TimeSpan.FromSeconds(5));
        Assert.Single(_localStorage.SetItemWrites);
    }




    [Fact]
    public async Task AddItem_Merge_WithMaxIntQuantity_SaturatesAtIntMaxValue()
    {
        var product = Unit(stock: decimal.MaxValue);
        SetItems(new List<CartItem>
        {
            new()
            {
                ProductId = product.Id, ProductName = "Test Product", UnitType = CartItem.UnitTypeUnit,
                UnitPrice = 10m, Quantity = 1, Stock = decimal.MaxValue, LineTotal = 10m
            }
        });

        var outcome = await _cartState.AddItem(product, quantity: int.MaxValue);

        Assert.Equal(CartAddOutcome.Added, outcome);
        Assert.Equal(int.MaxValue, _cartState.Items[0].Quantity);
    }










    [Fact]
    public async Task AddItem_RefusedUnitRestoredLine_RefreshesStaleSnapshot_AndCapsAtQuantity()
    {
        var product = Unit(stock: 2m);
        SetItems(new List<CartItem>
        {
            new()
            {
                ProductId = product.Id, ProductName = "Test Product", UnitType = CartItem.UnitTypeUnit,
                UnitPrice = 10m, Quantity = 5, Stock = 185m, LineTotal = 50m, TaxRate = 0.21m
            }
        });

        var outcome = await _cartState.AddItem(product);

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        var line = _cartState.Items[0];
        Assert.Equal(5, line.Quantity);
        Assert.Equal(2m, line.Stock);
        Assert.Equal(5m, _cartState.GetStockCap(line));



        await _cartState.UpdateQuantity(0, 6);
        Assert.Equal(5, line.Quantity);
        await _cartState.UpdateQuantity(0, 3);
        Assert.Equal(3, line.Quantity);
    }

    [Fact]
    public async Task AddItem_RefusedWeightRestoredLine_RefreshesStaleSnapshot_AndCapsAtWeight()
    {
        var product = Weight(stock: 1m);
        SetItems(new List<CartItem>
        {
            new()
            {
                ProductId = product.Id, ProductName = "Test Product", UnitType = CartItem.UnitTypeWeight,
                UnitPrice = 5m, Quantity = 1, Weight = 3m, Stock = 150m, LineTotal = 15m, TaxRate = 0.21m
            }
        });

        var outcome = await _cartState.AddItem(product, 1m);

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        var line = _cartState.Items[0];
        Assert.Equal(3m, line.Weight);
        Assert.Equal(1m, line.Stock);
        Assert.Equal(3m, _cartState.GetStockCap(line));

        await _cartState.UpdateQuantity(0, 5);
        Assert.Equal(3m, line.Weight);
    }





    [Fact]
    public async Task AddItem_Refused_RefreshesSnapshotOnce_ThenIsNoOpAgain()
    {
        var product = Unit(stock: 2m);
        SetItems(new List<CartItem>
        {
            new()
            {
                ProductId = product.Id, ProductName = "Test Product", UnitType = CartItem.UnitTypeUnit,
                UnitPrice = 10m, Quantity = 5, Stock = 185m, LineTotal = 50m, TaxRate = 0.21m
            }
        });

        var changes = 0;
        _cartState.OnChange += () => changes++;

        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product));
        Assert.Equal(1, changes);

        _fakeTime.Advance(TimeSpan.FromSeconds(5));
        Assert.Single(_localStorage.SetItemWrites);
        var write = JsonSerializer.Deserialize<List<CartItem>>(_localStorage.LastSetItemPayload);
        Assert.Equal(2m, Assert.Single(write!).Stock);

        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product));
        Assert.Equal(1, changes);

        _fakeTime.Advance(TimeSpan.FromSeconds(5));
        Assert.Single(_localStorage.SetItemWrites);
    }







    [Fact]
    public void GetStockCap_UnitItem_QuantityAboveStockSnapshot_ReturnsQuantity()
    {
        var item = new CartItem { ProductName = "A", UnitType = CartItem.UnitTypeUnit, Quantity = 5, Stock = 2m };

        Assert.Equal(5m, _cartState.GetStockCap(item));
    }

    [Fact]
    public async Task UpdateQuantity_UnitItem_AboveStockSnapshot_GrowsNoFurther_ButShrinks()
    {
        SetItems(new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitType = CartItem.UnitTypeUnit, UnitPrice = 10m, Quantity = 5, Stock = 2m, LineTotal = 50m }
        });

        await _cartState.UpdateQuantity(0, 8);
        Assert.Equal(5, _cartState.Items[0].Quantity);

        await _cartState.UpdateQuantity(0, 3);
        Assert.Equal(3, _cartState.Items[0].Quantity);
    }










    [Fact]
    public async Task RefreshStockSnapshot_UnitLine_RefreshesStaleSnapshot_AndCapsAtQuantity()
    {
        var product = Unit(stock: 2m);
        SetItems(new List<CartItem>
        {
            new()
            {
                ProductId = product.Id, ProductName = "Test Product", UnitType = CartItem.UnitTypeUnit,
                UnitPrice = 10m, Quantity = 5, Stock = 185m, LineTotal = 50m, TaxRate = 0.21m
            }
        });

        await _cartState.RefreshStockSnapshot(product);

        var line = _cartState.Items[0];
        Assert.Equal(2m, line.Stock);

        Assert.Equal(5, line.Quantity);
        Assert.Equal(50m, line.LineTotal);


        Assert.Equal(5m, _cartState.GetStockCap(line));
        await _cartState.UpdateQuantity(0, 6);
        Assert.Equal(5, line.Quantity);
        await _cartState.UpdateQuantity(0, 3);
        Assert.Equal(3, line.Quantity);
    }

    [Fact]
    public async Task RefreshStockSnapshot_WeightLine_RefreshesStaleSnapshot_AndCapsAtWeight()
    {
        var product = Weight(stock: 1m);
        SetItems(new List<CartItem>
        {
            new()
            {
                ProductId = product.Id, ProductName = "Test Product", UnitType = CartItem.UnitTypeWeight,
                UnitPrice = 5m, Quantity = 1, Weight = 3m, Stock = 150m, LineTotal = 15m, TaxRate = 0.21m
            }
        });

        await _cartState.RefreshStockSnapshot(product);

        var line = _cartState.Items[0];
        Assert.Equal(1m, line.Stock);
        Assert.Equal(3m, line.Weight);
        Assert.Equal(3m, _cartState.GetStockCap(line));

        await _cartState.UpdateQuantity(0, 5);
        Assert.Equal(3m, line.Weight);
    }



    [Fact]
    public async Task RefreshStockSnapshot_LeavesOtherProductsLinesUntouched()
    {
        var product = Unit(stock: 2m);
        var otherId = Guid.NewGuid();
        SetItems(new List<CartItem>
        {
            new()
            {
                ProductId = otherId, ProductName = "Other", UnitType = CartItem.UnitTypeUnit,
                UnitPrice = 10m, Quantity = 4, Stock = 90m, LineTotal = 40m
            },
            new()
            {
                ProductId = product.Id, ProductName = "Test Product", UnitType = CartItem.UnitTypeUnit,
                UnitPrice = 10m, Quantity = 5, Stock = 185m, LineTotal = 50m
            }
        });

        await _cartState.RefreshStockSnapshot(product);

        Assert.Equal(90m, _cartState.Items[0].Stock);
        Assert.Equal(2m, _cartState.Items[1].Stock);
    }


    [Fact]
    public async Task RefreshStockSnapshot_NoLineForProduct_IsNoOp()
    {
        var changes = 0;
        _cartState.OnChange += () => changes++;
        _cartState.AddItem(Unit(stock: 3m));

        await _cartState.RefreshStockSnapshot(Unit(stock: 0m, id: Guid.NewGuid()));

        Assert.Single(_cartState.Items);
        Assert.Equal(1, changes);
        _fakeTime.Advance(TimeSpan.FromSeconds(5));
        Assert.Single(_localStorage.SetItemWrites);
    }



    [Fact]
    public async Task RefreshStockSnapshot_AlreadyFresh_IsNoOp()
    {
        var product = Unit(stock: 2m);
        SetItems(new List<CartItem>
        {
            new()
            {
                ProductId = product.Id, ProductName = "Test Product", UnitType = CartItem.UnitTypeUnit,
                UnitPrice = 10m, Quantity = 5, Stock = 2m, LineTotal = 50m
            }
        });

        var changes = 0;
        _cartState.OnChange += () => changes++;

        await _cartState.RefreshStockSnapshot(product);
        await _cartState.RefreshStockSnapshot(product);

        Assert.Equal(0, changes);
        _fakeTime.Advance(TimeSpan.FromSeconds(5));
        Assert.Empty(_localStorage.SetItemWrites);
    }




    [Fact]
    public async Task RefreshStockSnapshot_RefreshesOnce_ThenIsNoOp()
    {
        var product = Unit(stock: 2m);
        SetItems(new List<CartItem>
        {
            new()
            {
                ProductId = product.Id, ProductName = "Test Product", UnitType = CartItem.UnitTypeUnit,
                UnitPrice = 10m, Quantity = 5, Stock = 185m, LineTotal = 50m, TaxRate = 0.21m
            }
        });

        var changes = 0;
        _cartState.OnChange += () => changes++;

        await _cartState.RefreshStockSnapshot(product);
        Assert.Equal(1, changes);

        _fakeTime.Advance(TimeSpan.FromSeconds(5));
        Assert.Single(_localStorage.SetItemWrites);
        var write = JsonSerializer.Deserialize<List<CartItem>>(_localStorage.LastSetItemPayload);
        Assert.Equal(2m, Assert.Single(write!).Stock);

        await _cartState.RefreshStockSnapshot(product);
        Assert.Equal(1, changes);

        _fakeTime.Advance(TimeSpan.FromSeconds(5));
        Assert.Single(_localStorage.SetItemWrites);
    }
}
