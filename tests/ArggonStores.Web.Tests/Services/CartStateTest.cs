using Microsoft.JSInterop.Infrastructure;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using ArggonStores.Shared.Products;
using System.Reflection;
using System.Text.Json;
using ArggonStores.Web.Tests;

namespace ArggonStores.Web.Tests.Services;

// Shares the static LocalStorage module cache with StorefrontCartStateTest — must not run in parallel with it.
[Collection(nameof(LocalStorageCollection))]
public class CartStateTest
{
    private readonly Mock<IJSInProcessRuntime> _jsRuntime;
    private readonly Mock<IJSObjectReference> _module;
    // Issue #295: getItem and setItem are backed by ONE in-memory store, so a value
    // written via setItem is always visible to a later getItem — the mock can never
    // diverge from real localStorage semantics. Strict mode fails fast on any
    // un-interoped call instead of silently returning default mock values.
    private readonly Dictionary<string, string?> _storage = new();
    private readonly FakeTimeProvider _fakeTime = new();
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

    // One completion signal per setItem invocation, appended when the write is invoked
    // and completed when the (possibly gated) write finishes. After advancing the fake
    // clock, tests await the newest signal so post-Advance assertions observe the write
    // AFTER the timer-callback-initiated flush has fully completed — without relying on
    // the mocked JS runtime completing synchronously.
    private readonly List<Task> _setItemWriteSignals = new();

    public CartStateTest()
    {
        LocalStorageTestReset.Reset();

        _module = new Mock<IJSObjectReference>(MockBehavior.Strict);
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .Returns((string methodName, object?[]? args) =>
            {
                var key = args is [{ } k, ..] ? k.ToString() : null;
                return ValueTask.FromResult(_storage.TryGetValue(key ?? string.Empty, out var value) ? value : null);
            });
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("setItem", It.IsAny<object?[]?>()))
            .Returns((string methodName, object?[]? args) => HandleSetItem(args));

        _jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        _jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(_module.Object);

        _cartState = new PosCartState(_jsRuntime.Object, Mock.Of<ILogger<PosCartState>>(), _fakeTime);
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
        // Back the store FIRST: even a gated (in-flight) write must become readable by
        // getItem once it completes, mirroring real localStorage write-then-read semantics.
        if (args is [{ } key, { } payload, ..])
            _storage[key.ToString() ?? string.Empty] = payload.ToString();
        var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _setItemWriteSignals.Add(signal.Task);

        if (_setItemGate is { Task.IsCompleted: false } && !_setItemGateConsumed)
        {
            _setItemGateConsumed = true;
            var gate = _setItemGate;
            return new ValueTask<IJSVoidResult>(
                gate.Task.ContinueWith<IJSVoidResult>(
                    _ =>
                    {
                        signal.SetResult();
                        return Mock.Of<IJSVoidResult>();
                    },
                    TaskScheduler.Default));
        }

        signal.SetResult();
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

        // Issue #295: synchronize on the loaded state instead of asserting immediately —
        // the awaited InitializeAsync is the completion signal, and the bounded poll
        // (TestWait.UntilAsync) makes the assertion deterministic even if loading ever
        // becomes fire-and-forget.
        await TestWait.UntilAsync(() => _cartState.Items.Count == 1);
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
    public async Task AddItem_WeightMerge_ExistingWeightExceedsStock_RetainsExistingWeight()
    {
        var productId = Guid.NewGuid();
        var product = MakeProduct(id: productId, unitType: "Weight", price: 5m, stock: 5m);
        await _cartState.AddItem(product, weight: 3m);
        // Stock drops to 0 after the first add; the refreshed snapshot carries it into the merge.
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
    // correct stored cart". Local persistence is debounced (design D3, OpenSpec 231):
    // the mutation gate still serializes the in-memory mutations, and their storage
    // writes coalesce into ONE write that lands on flush. The gated write seam below
    // proves the flush itself respects the mutation gate.
    [Fact]
    public async Task AddItem_Concurrent_SecondWaitsForFirst_GatesOnSetItem()
    {
        var product = MakeProduct();

        ArmSetItemGate();
        var first = _cartState.AddItem(product);
        var second = _cartState.AddItem(product);
        await Task.WhenAll(first, second);

        // Merged in-memory state after the serialized mutations.
        Assert.Single(_cartState.Items);
        Assert.Equal(product.Id, _cartState.Items[0].ProductId);
        Assert.Equal(2, _cartState.Items[0].Quantity);
        Assert.Equal(20m, _cartState.GetSubTotal());

        // No write happened yet (debounced), and the flush parks on the gated write.
        Assert.Empty(_setItemWrites);
        var flush = _cartState.FlushPendingPersistAsync();
        Assert.False(flush.IsCompleted);

        _setItemGate!.SetResult();
        await flush;

        // The two rapid mutations coalesced into a single write of the final state.
        Assert.Single(_setItemWrites);
        var lastWrite = JsonSerializer.Deserialize<List<CartItem>>(PayloadOf(_setItemWrites[^1]));
        Assert.Single(lastWrite!);
        Assert.Equal(product.Id, lastWrite![0].ProductId);
        Assert.Equal(2, lastWrite[0].Quantity);
    }

    // Spec: "Repeated adds merge into a single cart line → Rapid repeated adds of the
    // same unit product" + "Same product added from different entry paths". In a unit
    // test the two entry paths are concurrent AddItem callers racing on the same state
    // container; serialization forces each add to merge into the single existing line.
    // The debounced storage write coalesces all of them into one final-state write.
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

        // Drive the debounce deterministically: advance the fake clock past the debounce
        // delay (the timer callback fires the flush), then await the flush so the write
        // is guaranteed complete — no wall-clock timing anywhere in the assertion path.
        _fakeTime.Advance(TimeSpan.FromMilliseconds(CartStateBase<CartItem>.DebounceDelayMilliseconds));
        // Await the write signal (not just FlushPendingPersistAsync, which may return
        // before the callback-initiated flush finishes): deterministically order the
        // assertions after the timer-triggered flush has fully completed.
        // The debounce is driven via _fakeTime, so the write signal list is guaranteed
        // non-empty here — but state that invariant explicitly before indexing it.
        Assert.NotEmpty(_setItemWriteSignals);
        await _setItemWriteSignals[^1];
        Assert.Single(_setItemWrites);
        Assert.Equal(3, JsonSerializer.Deserialize<List<CartItem>>(PayloadOf(_setItemWrites[^1]))![0].Quantity);
    }

    // Spec: "Repeated adds merge into a single cart line → Rapid repeated adds of the
    // same unit product": the merged quantity stays capped by the stock snapshot even
    // when the adds arrive concurrently — and the single debounced write stores the
    // clamped value.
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
        Assert.Single(_setItemWrites);
        Assert.Equal(2, JsonSerializer.Deserialize<List<CartItem>>(PayloadOf(_setItemWrites[^1]))![0].Quantity);
    }

    // Spec: "Repeated adds merge into a single cart line → Rapid repeated adds of the
    // same weight product" (the "different entry paths" scenario again, as two
    // concurrent callers): concurrent weight adds accumulate into one weight line, and
    // the single debounced write stores the merged weight.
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
        Assert.Single(_setItemWrites);
        Assert.Equal(0.8m, JsonSerializer.Deserialize<List<CartItem>>(PayloadOf(_setItemWrites[^1]))![0].Weight);
    }

    // Spec: "Repeated adds merge into a single cart line → Rapid repeated adds of the
    // same weight product": the accumulated weight is clamped by available stock even
    // when the adds arrive concurrently — and the single debounced write stores the
    // clamped value.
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
        Assert.Single(_setItemWrites);
        Assert.Equal(0.7m, JsonSerializer.Deserialize<List<CartItem>>(PayloadOf(_setItemWrites[^1]))![0].Weight);
    }

    // Design D2/D3 (issue #248), debounce boundary: the debounced write must not fire
    // before the debounce window elapses, and must fire exactly once — as a single
    // merged write — the moment it does. Driven entirely through the FakeTimeProvider,
    // so no real timer or wall-clock delay is involved.
    [Fact]
    public async Task Debounce_NoWriteBeforeDelay_ExactlyOneMergedWriteAfter()
    {
        var product = MakeProduct();

        await _cartState.AddItem(product);
        await _cartState.AddItem(product);
        Assert.Empty(_setItemWrites); // scheduled, but the window has not elapsed

        _fakeTime.Advance(TimeSpan.FromMilliseconds(CartStateBase<CartItem>.DebounceDelayMilliseconds - 1));
        Assert.Empty(_setItemWrites); // 1 ms short of the boundary: still no write

        _fakeTime.Advance(TimeSpan.FromMilliseconds(1));
        // Await the write signal so the assertions happen after the timer-callback
        // flush has fully completed — deterministically, not via sync-JS coincidence.
        // The debounce is driven via _fakeTime, so the write signal list is guaranteed
        // non-empty here — but state that invariant explicitly before indexing it.
        Assert.NotEmpty(_setItemWriteSignals);
        await _setItemWriteSignals[^1];

        Assert.Single(_setItemWrites); // exactly one write of the merged final state
        Assert.Equal(2, JsonSerializer.Deserialize<List<CartItem>>(PayloadOf(_setItemWrites[^1]))![0].Quantity);
    }

    // Design D3 (OpenSpec 231), flush-on-dispose: a debounced save still pending when the
    // state container is disposed must execute — the last mutation is never lost.
    [Fact]
    public async Task DisposeAsync_FlushesPendingDebouncedSave()
    {
        var product = MakeProduct();
        var logger = new Mock<ILogger<PosCartState>>();
        var cart = new PosCartState(_jsRuntime.Object, logger.Object, _fakeTime);

        await cart.AddItem(product);
        await cart.AddItem(product);
        Assert.Empty(_setItemWrites); // debounced: nothing written yet

        await ((IAsyncDisposable)cart).DisposeAsync();

        Assert.Single(_setItemWrites); // coalesced into the single dispose flush
        Assert.Equal(2, JsonSerializer.Deserialize<List<CartItem>>(PayloadOf(_setItemWrites[^1]))![0].Quantity);
    }

    // Design D3 + issue #260: the debounced write itself still logs-and-continues, but an
    // awaited explicit flush now surfaces the persistence failure to the caller (after the
    // warning log). The in-memory cart stays usable either way.
    [Fact]
    public async Task FlushPendingPersistAsync_WriteFailure_LogsWarningThrowsOnExplicitFlushAndKeepsCartUsable()
    {
        var product = MakeProduct();
        var logger = new Mock<ILogger<PosCartState>>();
        var cart = new PosCartState(_jsRuntime.Object, logger.Object, _fakeTime);

        var failuresLeft = 1;
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("setItem", It.IsAny<object?[]?>()))
            .Returns((string methodName, object?[]? args) =>
            {
                if (Interlocked.Exchange(ref failuresLeft, 0) == 1)
                    return ValueTask.FromException<IJSVoidResult>(new JSException("storage full"));
                return HandleSetItem(args);
            });

        await cart.AddItem(product);

        // Issue #260: the explicit awaited flush rethrows the persistence failure
        // (JSException wrapped as JSException/AggregateException by interop) to the caller.
        await Assert.ThrowsAnyAsync<Exception>(() => cart.FlushPendingPersistAsync());

        logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => true),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);

        // In-memory cart remains usable; a later mutation still schedules and writes.
        await cart.AddItem(product);
        await ((IAsyncDisposable)cart).DisposeAsync();

        Assert.Single(_setItemWrites);
        Assert.Equal(2, JsonSerializer.Deserialize<List<CartItem>>(PayloadOf(_setItemWrites[^1]))![0].Quantity);
    }
}
