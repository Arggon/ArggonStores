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

/// <summary>
/// The stock gate that owns every POS add (bug-pos-quick-add-bypasses-stock-gate,
/// spec <c>pos-stock-validation-081</c>). Before this change the rule lived only at
/// the call sites, so <see cref="PosCartState.AddItem"/> — reached by the quick-add
/// hotkeys, which carry no local check — accepted an out-of-stock add silently. These
/// tests pin the rule at the level that owns it: the state container.
/// </summary>
/// <remarks>
/// Deterministic: no sleeps or polling. Persistence is debounced, so the storage
/// assertions advance the fake clock instead of waiting.
/// </remarks>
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
        _cartState = new PosCartState(_storage, Mock.Of<ILogger<PosCartState>>(), _fakeTime);
    }

    private static ProductDto Unit(decimal stock, Guid? id = null)
        => CatalogTestFixtures.MakeProduct(id, price: 10m, taxRate: 0.21m, stock: stock);

    private static ProductDto Weight(decimal stock, Guid? id = null)
        => CatalogTestFixtures.MakeProduct(id, unitType: "Weight", price: 5m, taxRate: 0.21m, stock: stock);

    // Seeds the in-memory cart directly (the same reflection seam CartStateTest uses
    // for crafted-localStorage lines) to stand in for a cart restored from storage.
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

        // The cart now reserves the whole stock: nothing sellable is left.
        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product));
        Assert.Equal(2, single.Quantity);
    }

    [Fact]
    public async Task AddItem_WeightProduct_ClampsToStock_ThenRefusesOnceFullyReserved()
    {
        var product = Weight(stock: 1m);

        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product, 0.6m));

        // Spec pos-stock-validation-081: a merge beyond the stock is clamped to it,
        // not refused — only a fully reserved product has nothing sellable left.
        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product, 0.6m));
        var single = Assert.Single(_cartState.Items);
        Assert.Equal(1m, single.Weight);

        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product, 1m));
        Assert.Equal(1m, single.Weight);
    }

    // Unchanged spec behaviour (pos-stock-validation-081, "New weight line clamped to
    // available stock"): a weight add beyond the available stock is still clamped to
    // it, not refused — the gate only refuses when nothing at all is sellable.
    [Fact]
    public async Task AddItem_WeightAboveStock_IsStillClampedToStock_AndReportedAsAdded()
    {
        var product = Weight(stock: 0.5m);

        var outcome = await _cartState.AddItem(product, 1m);

        Assert.Equal(CartAddOutcome.Added, outcome);
        var single = Assert.Single(_cartState.Items);
        Assert.Equal(0.5m, single.Weight);
    }

    // The line restored from localStorage already reserves more than the store has.
    // Re-adding the product must not grow it any further — that was the reachable
    // bypass through the quick-add hotkeys (it used to be silently accepted).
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

    // A refused add is a no-op, not a silent clamp: no line, no state notification
    // (nothing for the UI to re-render) and no localStorage write.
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

    // The saturating add in the merge path is still reachable: a line below its cap
    // that is asked for an enormous quantity saturates at int.MaxValue instead of
    // overflowing (crafted-localStorage class of bug-issue-48).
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

    // ── Refused add corrects a stale snapshot (bug-pos-cart-stepper-cap-above-stock) ──

    // The + stepper's cap is max(line quantity, stock snapshot). A restored line whose
    // snapshot went stale-high (persisted when the store held more stock) advertised a
    // cap far above what the server accepts — and since the gate began refusing
    // fully-reserved adds, the merge path that used to refresh the snapshot can no
    // longer reach it. The refusal is the one moment fresh stock data exists inside the
    // cart state, so it records it: quantity untouched (the line stays editable and
    // removable), but the cap recomputes and the + stepper disables at the quantity.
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

        // The refreshed cap bounds the stepper and the typed input: no growth past the
        // line's current quantity, downward edits still work.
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

    // The refresh is itself a bounded mutation: it persists and notifies exactly once
    // when the snapshot actually moved, and a second refusal with nothing left to
    // correct is the pinned no-op (no write, no OnChange) — the stale-high snapshot
    // cannot oscillate or re-notify.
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

    // ── Cap semantics for a line above its own snapshot (state level) ──

    // A restored line already above its stock snapshot keeps its CURRENT quantity as
    // the cap: the + stepper must not increment further, while the line stays editable
    // downward. (The weight-side twin is GetStockCap_WeightItem_WeightAboveStock_
    // ReturnsWeight in CartStateTest.)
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
}
