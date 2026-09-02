using Microsoft.JSInterop.Infrastructure;
using ArggonStores.Shared.Products;
using System.Reflection;
using System.Text.Json;

namespace ArggonStores.Web.Tests.Services;

// Shares the static LocalStorage module cache with StorefrontCartStateTest — must not run in parallel with it.
[Collection("LocalStorage")]
public class CartStateTest
{
    private readonly Mock<IJSInProcessRuntime> _jsRuntime;
    private readonly Mock<IJSObjectReference> _module;
    private readonly PosCartState _cartState;

    // Concurrency seam (OpenSpec 227, task 2.1): when armed via ArmSetItemGate(), the
    // FIRST setItem write does not complete until the test releases the TCS — the same
    // pattern as PosQuickAddServiceTest.AddByIndexAsync_ConcurrentTriggers_ShareSingleFetch.
    // TaskCreationOptions.RunContinuationsAsynchronously (see QueryCacheServiceRefreshTest)
    // keeps releasing the gate from inlining the parked mutation's continuation on the
    // releasing thread, so every interleaving below is deterministic — no Task.Delay.
    private TaskCompletionSource? _setItemGate;
    private bool _setItemGateConsumed;

    // Every setItem invocation in call order: args = [key, serializedPayload].
    private readonly List<object?[]?> _setItemWrites = new();

    public CartStateTest()
    {
        ResetLocalStorageModule();

        _module = new Mock<IJSObjectReference>();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .ReturnsAsync((string?)null);
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("setItem", It.IsAny<object?[]?>()))
            .Returns((string methodName, object?[]? args) => HandleSetItem(args));

        _jsRuntime = new Mock<IJSInProcessRuntime>();
        _jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(_module.Object);

        _cartState = new PosCartState(_jsRuntime.Object);
    }

    private static void ResetLocalStorageModule()
    {
        var field = typeof(LocalStorage).GetField("_module",
            BindingFlags.Static | BindingFlags.NonPublic);
        field?.SetValue(null, null);
    }

    // Arms the storage seam for the current test: the next setItem call freezes until
    // SetResult() is called on the gate. Only the FIRST write is gated, so a caller that
    // reaches storage while the gate is still closed is proof it bypassed the mutation
    // gate — that is what makes the concurrency tests fail without serialization.
    private void ArmSetItemGate()
    {
        _setItemGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _setItemGateConsumed = false;
    }

    private ValueTask<IJSVoidResult> HandleSetItem(object?[]? args)
    {
        _setItemWrites.Add(args);

        if (_setItemGate is { Task.IsCompleted: false } && !_setItemGateConsumed)
        {
            _setItemGateConsumed = true;
            var gate = _setItemGate;
            return new ValueTask<IJSVoidResult>(
                gate.Task.ContinueWith<IJSVoidResult>(_ => Mock.Of<IJSVoidResult>(), TaskScheduler.Default));
        }

        return new ValueTask<IJSVoidResult>();
    }

    private static string PayloadOf(object?[]? setItemArgs) => setItemArgs![1]!.ToString()!;

    private static ProductDto MakeProduct(Guid? id = null, string unitType = "Unit", decimal price = 10m, decimal taxRate = 0.21m, decimal stock = 100m)
    {
        return new ProductDto
        {
            Id = id ?? Guid.NewGuid(),
            Name = "Test Product",
            Barcode = "123456",
            UnitType = unitType,
            Price = price,
            TaxRate = taxRate,
            Stock = stock,
            MinStock = 5,
        };
    }

    [Fact]
    public async Task InitializeAsync_WithStoredData_LoadsItems()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "Item1", UnitPrice = 10m, Quantity = 2, LineTotal = 20m }
        };
        var json = JsonSerializer.Serialize(items);
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .ReturnsAsync(json);

        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cartState, new List<CartItem>());

        await _cartState.InitializeAsync();

        Assert.Single(_cartState.Items);
        Assert.Equal("Item1", _cartState.Items[0].ProductName);
    }

    [Fact]
    public async Task InitializeAsync_EmptyStorage_ReturnsEmptyList()
    {
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "pos_cart" }))
            .ReturnsAsync((string?)null);

        await _cartState.InitializeAsync();

        Assert.Empty(_cartState.Items);
    }

    [Fact]
    public async Task InitializeAsync_InvalidJson_HandlesGracefully()
    {
        _module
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
    public async Task Mutations_FireOnChange()
    {
        var changed = false;
        _cartState.OnChange += () => changed = true;
        var product = MakeProduct();

        await _cartState.AddItem(product);

        Assert.True(changed);
    }

    // ── Concurrent mutations (OpenSpec 227) ────────────────────────

    // Spec: "Cart mutations execute one at a time → Add arrives while persistence is in
    // flight" + "Persistence matches the final mutation state → Rapid adds produce a
    // correct stored cart". The second AddItem must stay incomplete while the first is
    // parked on its storage write. Without the mutation gate the second caller would run
    // straight through (the seam gates only the first write), failing the IsCompleted
    // assertion; the recorded write order then proves the persisted sequence.
    [Fact]
    public async Task AddItem_Concurrent_SecondWaitsForFirst_GatesOnSetItem()
    {
        var product = MakeProduct();

        ArmSetItemGate();
        var first = _cartState.AddItem(product);
        var second = _cartState.AddItem(product);

        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);

        _setItemGate!.SetResult();
        await Task.WhenAll(first, second);

        // One write per mutation, in mutation order, and the last write matches the
        // merged state — no stale snapshot overwrites it.
        Assert.Equal(2, _setItemWrites.Count);
        var firstWrite = JsonSerializer.Deserialize<List<CartItem>>(PayloadOf(_setItemWrites[0]));
        var lastWrite = JsonSerializer.Deserialize<List<CartItem>>(PayloadOf(_setItemWrites[^1]));
        Assert.Single(firstWrite!);
        Assert.Equal(1, firstWrite![0].Quantity);
        Assert.Single(lastWrite!);
        Assert.Equal(product.Id, lastWrite![0].ProductId);
        Assert.Equal(2, lastWrite[0].Quantity);

        Assert.Single(_cartState.Items);
        Assert.Equal(product.Id, _cartState.Items[0].ProductId);
        Assert.Equal(2, _cartState.Items[0].Quantity);
        Assert.Equal(20m, _cartState.GetSubTotal());
    }

    // Spec: "Repeated adds merge into a single cart line → Rapid repeated adds of the
    // same unit product" + "Same product added from different entry paths". In a unit
    // test the two entry paths are concurrent AddItem callers racing on the same state
    // container; serialization forces each add to merge into the single existing line.
    [Fact]
    public async Task AddItem_RapidConcurrentAdds_MergeIntoSingleLine()
    {
        var product = MakeProduct();

        ArmSetItemGate();
        var first = _cartState.AddItem(product);
        var second = _cartState.AddItem(product);
        var third = _cartState.AddItem(product);
        _setItemGate!.SetResult();

        await Task.WhenAll(first, second, third);

        Assert.Single(_cartState.Items);
        Assert.Equal(3, _cartState.Items[0].Quantity);
        Assert.Equal(30m, _cartState.GetSubTotal());
        Assert.Equal(3, _setItemWrites.Count);
        Assert.Equal(3, JsonSerializer.Deserialize<List<CartItem>>(PayloadOf(_setItemWrites[^1]))![0].Quantity);
    }

    // Spec: "Repeated adds merge into a single cart line → Rapid repeated adds of the
    // same unit product": the merged quantity stays capped by the stock snapshot even
    // when the adds arrive concurrently.
    [Fact]
    public async Task AddItem_RapidConcurrentAdds_ClampQuantityToStock()
    {
        var product = MakeProduct(stock: 2m);

        ArmSetItemGate();
        var first = _cartState.AddItem(product);
        var second = _cartState.AddItem(product);
        var third = _cartState.AddItem(product);
        _setItemGate!.SetResult();

        await Task.WhenAll(first, second, third);

        Assert.Single(_cartState.Items);
        Assert.Equal(2, _cartState.Items[0].Quantity);
        Assert.Equal(2, JsonSerializer.Deserialize<List<CartItem>>(PayloadOf(_setItemWrites[^1]))![0].Quantity);
    }

    // Spec: "Repeated adds merge into a single cart line → Rapid repeated adds of the
    // same weight product" (the "different entry paths" scenario again, as two
    // concurrent callers): concurrent weight adds accumulate into one weight line.
    [Fact]
    public async Task AddItem_RapidConcurrentWeightAdds_MergeIntoSingleLine()
    {
        var product = MakeProduct(unitType: "Weight", price: 5m, stock: 5m);

        ArmSetItemGate();
        var first = _cartState.AddItem(product, weight: 0.5m);
        var second = _cartState.AddItem(product, weight: 0.3m);
        _setItemGate!.SetResult();

        await Task.WhenAll(first, second);

        Assert.Single(_cartState.Items);
        Assert.Equal(0.8m, _cartState.Items[0].Weight);
        Assert.Equal(4.00m, _cartState.GetSubTotal());
        Assert.Equal(2, _setItemWrites.Count);
        Assert.Equal(0.8m, JsonSerializer.Deserialize<List<CartItem>>(PayloadOf(_setItemWrites[^1]))![0].Weight);
    }

    // Spec: "Repeated adds merge into a single cart line → Rapid repeated adds of the
    // same weight product": the accumulated weight is clamped by available stock even
    // when the adds arrive concurrently.
    [Fact]
    public async Task AddItem_RapidConcurrentWeightAdds_ClampToStock()
    {
        var product = MakeProduct(unitType: "Weight", price: 5m, stock: 0.7m);

        ArmSetItemGate();
        var first = _cartState.AddItem(product, weight: 0.5m);
        var second = _cartState.AddItem(product, weight: 0.3m);
        _setItemGate!.SetResult();

        await Task.WhenAll(first, second);

        Assert.Single(_cartState.Items);
        Assert.Equal(0.7m, _cartState.Items[0].Weight);
        Assert.Equal(2, _setItemWrites.Count);
        Assert.Equal(0.7m, JsonSerializer.Deserialize<List<CartItem>>(PayloadOf(_setItemWrites[^1]))![0].Weight);
    }
}
