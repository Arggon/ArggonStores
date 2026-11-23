using System.Reflection;
using System.Text.Json;
using ArggonStores.Shared.Cart;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop.Infrastructure;

namespace ArggonStores.Web.Tests.Services;
















public class StorefrontCartStateStockGateTest
{
    private readonly FakeLocalStorageModule _localStorage = new();
    private readonly LocalStorage _storage;
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly List<CreateOrUpdateCartRequest> _syncRequests = new();
    private readonly StorefrontCartState _cartState;

    public StorefrontCartStateStockGateTest()
    {
        var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(_localStorage.Object);
        _storage = new LocalStorage(jsRuntime.Object);

        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns((CreateOrUpdateCartRequest request, string? _, CancellationToken _) =>
            {
                _syncRequests.Add(request);
                return Task.FromResult(new PublicCartDto { Id = Guid.NewGuid() });
            });

        _cartState = new StorefrontCartState(
            _storage, _storefrontService.Object, Mock.Of<ILogger<StorefrontCartState>>(), new TestFeatureFlags(), _fakeTime);
        _cartState.SetSubdomain("test-store");
    }

    private static StorefrontProductDto Unit(decimal stock, Guid? id = null, bool inStock = true)
        => StorefrontTestFixtures.MakeStorefrontProduct(id, unitType: CartItem.UnitTypeUnit, stock: stock, inStock: inStock);

    private static StorefrontProductDto Weight(decimal stock, Guid? id = null, bool inStock = true)
        => StorefrontTestFixtures.MakeStorefrontProduct(id, unitType: CartItem.UnitTypeWeight, stock: stock, inStock: inStock);




    private void SetItems(List<CartItem> items)
    {
        typeof(CartStateBase<CartItem>)
            .GetField("_items", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(_cartState, items);
    }



    [Fact]
    public async Task AddItem_ZeroStockUnitProduct_IsRefused_AndAddsNoLine()
    {
        var outcome = await _cartState.AddItem(Unit(stock: 0m));

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Empty(_cartState.Items);
        Assert.Empty(_syncRequests);
    }

    [Fact]
    public async Task AddItem_ZeroStockWeightProduct_IsRefused_AndAddsNoLine()
    {
        var outcome = await _cartState.AddItem(Weight(stock: 0m), 1m);

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Empty(_cartState.Items);
        Assert.Empty(_syncRequests);
    }



    [Fact]
    public async Task AddItem_InStockFalse_IsRefused_AsOutOfStock()
    {
        var outcome = await _cartState.AddItem(Unit(stock: 100m, inStock: false));

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Empty(_cartState.Items);
    }

    [Fact]
    public async Task AddItem_UnitProduct_IsAccepted_UpToExactStock_ThenRefused()
    {
        var product = Unit(stock: 2m);

        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product));
        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product));

        var single = Assert.Single(_cartState.Items);
        Assert.Equal(2, single.Quantity);



        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product));
        Assert.Equal(2, single.Quantity);
        Assert.Equal(2, _syncRequests.Count);
    }

    [Fact]
    public async Task AddItem_Quantity_AboveRemainingStock_IsRefused_AtTheExactBoundary()
    {
        var product = Unit(stock: 3m);


        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product, 3m));
        var single = Assert.Single(_cartState.Items);
        Assert.Equal(3, single.Quantity);

        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product, 1m));
        Assert.Equal(3, single.Quantity);
    }




    [Fact]
    public async Task AddItem_WeightProduct_RespectsWeightSemantics_AtTheExactBoundary()
    {
        var product = Weight(stock: 1.5m);

        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product, 1m));
        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product, 0.6m));


        var single = Assert.Single(_cartState.Items);
        Assert.Equal(1m, single.Quantity);


        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product, 0.5m));
        Assert.Equal(1.5m, single.Quantity);
    }




    [Fact]
    public async Task AddItem_WeightAboveStock_IsRefused_NotClamped()
    {
        var outcome = await _cartState.AddItem(Weight(stock: 0.5m), 1m);

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Empty(_cartState.Items);
    }




    [Fact]
    public async Task AddItem_RestoredLineAtOrAboveStock_CannotKeepGrowing()
    {
        var product = Unit(stock: 2m);
        SetItems(new List<CartItem>
        {
            new()
            {
                ProductId = product.Id, ProductName = "Test Product", UnitType = CartItem.UnitTypeUnit,
                UnitPrice = 10m, Quantity = 5, Stock = 2m, TaxRate = 0.21m
            }
        });

        var outcome = await _cartState.AddItem(product);

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Equal(5, _cartState.Items[0].Quantity);
        Assert.Empty(_syncRequests);
    }




    [Fact]
    public async Task AddItem_Refused_MutatesNothing_PersistsNothing_KeepsPendingUndo()
    {
        _storefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var product = Unit(stock: 3m);
        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product));
        await _cartState.FlushPendingPersistAsync();
        var writesAfterAdd = _localStorage.SetItemWrites.Count;

        _cartState.RemoveItem(product.Id);
        Assert.NotNull(_cartState.PendingUndo);

        var changes = 0;
        _cartState.OnChange += () => changes++;



        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(Unit(stock: 0m)));

        Assert.NotNull(_cartState.PendingUndo);
        Assert.Equal(0, changes);
        _fakeTime.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(writesAfterAdd, _localStorage.SetItemWrites.Count);
        Assert.Empty(_cartState.Items);
    }







    [Fact]
    public async Task AddItem_RefusedRestoredLine_RefreshesStaleSnapshot()
    {
        var product = Unit(stock: 2m);
        SetItems(new List<CartItem>
        {
            new()
            {
                ProductId = product.Id, ProductName = "Test Product", UnitType = CartItem.UnitTypeUnit,
                UnitPrice = 10m, Quantity = 5, Stock = 185m, TaxRate = 0.21m
            }
        });

        var changes = 0;
        _cartState.OnChange += () => changes++;

        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product));

        var line = _cartState.Items[0];
        Assert.Equal(5, line.Quantity);
        Assert.Equal(2m, line.Stock);
        Assert.Equal(1, changes);

        _fakeTime.Advance(TimeSpan.FromSeconds(5));
        Assert.Single(_localStorage.SetItemWrites);
        using var stored = JsonDocument.Parse(_localStorage.LastSetItemPayload);
        var persisted = stored.RootElement.GetProperty("Items").EnumerateArray().Single();
        Assert.Equal(2m, persisted.GetProperty("Stock").GetDecimal());
        Assert.Equal(5m, persisted.GetProperty("Quantity").GetDecimal());



        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product));
        Assert.Equal(1, changes);
        _fakeTime.Advance(TimeSpan.FromSeconds(5));
        Assert.Single(_localStorage.SetItemWrites);
    }















    [Fact]
    public async Task RefreshStockSnapshot_UnitLine_RefreshesStaleSnapshot_QuantityUntouched()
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





        Assert.Single(_cartState.Items);
    }




    [Fact]
    public async Task RefreshStockSnapshot_WeightLine_RefreshesStaleSnapshot_QuantityUntouched()
    {
        var product = Weight(stock: 1m);
        SetItems(new List<CartItem>
        {
            new()
            {
                ProductId = product.Id, ProductName = "Test Product", UnitType = CartItem.UnitTypeWeight,
                UnitPrice = 5m, Quantity = 5, Stock = 150m, TaxRate = 0.21m
            }
        });

        await _cartState.RefreshStockSnapshot(product);

        var line = Assert.Single(_cartState.Items);
        Assert.Equal(1m, line.Stock);
        Assert.Equal(5, line.Quantity);
        Assert.Equal(CartItem.UnitTypeWeight, line.UnitType);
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
        await _cartState.AddItem(Unit(stock: 3m));
        var changesAfterAdd = changes;

        await _cartState.RefreshStockSnapshot(Unit(stock: 0m, id: Guid.NewGuid()));

        Assert.Single(_cartState.Items);
        Assert.Equal(changesAfterAdd, changes);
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
        using (var stored = JsonDocument.Parse(_localStorage.LastSetItemPayload))
        {
            var persisted = stored.RootElement.GetProperty("Items").EnumerateArray().Single();
            Assert.Equal(2m, persisted.GetProperty("Stock").GetDecimal());
            Assert.Equal(5m, persisted.GetProperty("Quantity").GetDecimal());
        }

        await _cartState.RefreshStockSnapshot(product);
        Assert.Equal(1, changes);

        _fakeTime.Advance(TimeSpan.FromSeconds(5));
        Assert.Single(_localStorage.SetItemWrites);
    }
}
