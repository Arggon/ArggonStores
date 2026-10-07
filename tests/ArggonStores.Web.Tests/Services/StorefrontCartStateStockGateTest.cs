using System.Reflection;
using System.Text.Json;
using ArggonStores.Shared.Cart;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop.Infrastructure;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// The stock gate that owns every storefront add (bug-storefront-cart-additem-has-
/// no-stock-gate, spec <c>storefront-cart-quantity-115</c>). Before this change
/// <see cref="StorefrontCartState.AddItem"/> enforced nothing itself: the catalog
/// card's one-click add had no local gate at all, so a fully-reserved product could
/// be grown past its stock locally until the server rejected the upsert. These tests
/// pin the rule at the level that owns it: the state container — the storefront
/// mirror of PosCartStateStockGateTest, with the storefront's deliberate divergence
/// (refuse, never clamp).
/// </summary>
/// <remarks>
/// Deterministic: no sleeps or polling. Persistence is debounced, so the storage
/// assertions advance the fake clock instead of waiting. Server syncs run against a
/// default-success <c>IStorefrontService</c> mock; a refused add must never reach it.
/// </remarks>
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

    // Seeds the in-memory cart directly (the same reflection seam PosCartStateStockGateTest
    // uses) to stand in for a cart restored from storage — hydration itself is owned by
    // bug-crafted-cart-hydration-cap and stays untouched here.
    private void SetItems(List<CartItem> items)
    {
        typeof(CartStateBase<CartItem>)
            .GetField("_items", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(_cartState, items);
    }

    // ── Refusals ────────────────────────────────────────────────────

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

    // InStock=false is the typed refusal (the old silent no-op), so the caller can
    // tell a refused add from a committed one even before looking at the cart.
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

        // Exact stock is the boundary: a further add would exceed it and is refused
        // whole — no clamp, no partial merge, no extra sync.
        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product));
        Assert.Equal(2, single.Quantity);
        Assert.Equal(2, _syncRequests.Count);
    }

    [Fact]
    public async Task AddItem_Quantity_AboveRemainingStock_IsRefused_AtTheExactBoundary()
    {
        var product = Unit(stock: 3m);

        // Exactly the remaining stock is allowed.
        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product, 3m));
        var single = Assert.Single(_cartState.Items);
        Assert.Equal(3, single.Quantity);

        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product, 1m));
        Assert.Equal(3, single.Quantity);
    }

    // Weight semantics: the reservation is the weight carried in Quantity (the
    // storefront cart has no Weight column), summed per unit type via
    // CartQuantityMath — the same computation the weight modal's Disponible renders.
    [Fact]
    public async Task AddItem_WeightProduct_RespectsWeightSemantics_AtTheExactBoundary()
    {
        var product = Weight(stock: 1.5m);

        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product, 1m));
        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product, 0.6m));

        // The refused over-stock add touched nothing...
        var single = Assert.Single(_cartState.Items);
        Assert.Equal(1m, single.Quantity);

        // ...and the exact remaining weight still fits.
        Assert.Equal(CartAddOutcome.Added, await _cartState.AddItem(product, 0.5m));
        Assert.Equal(1.5m, single.Quantity);
    }

    // The deliberate storefront divergence from the POS gate (spec 115): the
    // storefront never clamps quantities client-side, so a weight add beyond the
    // stock is refused whole — the POS gate would clamp it to 0.5 and report Added.
    [Fact]
    public async Task AddItem_WeightAboveStock_IsRefused_NotClamped()
    {
        var outcome = await _cartState.AddItem(Weight(stock: 0.5m), 1m);

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Empty(_cartState.Items);
    }

    // The line restored from storage already reserves the whole stock. Re-adding
    // must not grow it — that was the reachable bypass through the catalog card,
    // which has no local gate (the POS twin is bug-pos-quick-add-bypasses-stock-gate).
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

    // A refused add is a no-op: no line change, no notification of its own, no
    // debounced persistence — and no pending undo offer dismissed (only committed
    // mutations clear the offer, design D4).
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

        // Refuse a DIFFERENT product at zero stock: nothing about the refused add
        // may touch the cart, the undo offer, or storage.
        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(Unit(stock: 0m)));

        Assert.NotNull(_cartState.PendingUndo);
        Assert.Equal(0, changes);
        _fakeTime.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(writesAfterAdd, _localStorage.SetItemWrites.Count);
        Assert.Empty(_cartState.Items); // the removal was the last mutation
    }

    // ── Refused add corrects a stale snapshot (POS parity) ──────────

    // The line's Stock snapshot is recorded at add time; a restored line whose
    // snapshot went stale-high advertised a stepper max far above what the server
    // accepts. The refusal is the one moment fresh stock data exists inside the
    // cart state, so it records it: quantity untouched, cap recomputed.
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

        // A second refusal with nothing left to correct is the pinned no-op again:
        // no write, no notification — the snapshot cannot oscillate.
        Assert.Equal(CartAddOutcome.OutOfStock, await _cartState.AddItem(product));
        Assert.Equal(1, changes);
        _fakeTime.Advance(TimeSpan.FromSeconds(5));
        Assert.Single(_localStorage.SetItemWrites);
    }

    // ── Public refresh seam for the up-front refusal paths (task-storefront-snapshot-upfront-paths) ──

    // The weight-entry modal opening with nothing addable left and the product-detail
    // page loading blocked by stock (Agotado, or the cart reserving everything) refuse
    // BEFORE AddItem, so the refusal-refresh above could not reach a line whose
    // snapshot had gone stale — the stale editing cap (StorefrontCartLines'
    // GetCartLineMax) survived every refusal. Those surfaces hold freshly fetched
    // stock, so they hand it to the public RefreshStockSnapshot, which applies the
    // same core as the refused add. Same contract, same pinned semantics, one owner.
    // (The catalog card's unit add carries no separate correction: its predicted
    // refusal still funnels into AddItem, pinned by
    // AddItem_RefusedRestoredLine_RefreshesStaleSnapshot plus the catalog component
    // pins in StorefrontCartAddFeedbackTest.)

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
        // Quantity, membership and money are untouched — only the snapshot moves.
        Assert.Equal(5, line.Quantity);
        Assert.Equal(50m, line.LineTotal);
        // The aside's editing cap is StorefrontCartLines' GetCartLineMax, a pure
        // function of item.Stock — it recomputes against the fresh snapshot by
        // construction (the POS twin asserts its state-owned GetStockCap; the
        // storefront cap lives on the rendering component, pinned in
        // StorefrontCartLinesLayoutTest's domain).
        Assert.Single(_cartState.Items);
    }

    // Storefront weight lines carry the weight in Quantity (no Weight column) and the
    // cart holds ONE line per product, so the storefront core matches on ProductId
    // only — the divergence from the POS core's (ProductId, UnitType) match.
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

    // Only the addressed product's line converges; a sibling line with its own
    // (even equally stale) snapshot keeps it until its own product is refreshed.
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

    // No line for the product: the pinned no-op — nothing notifies, nothing persists.
    // (The add's own notification count is captured first: unlike the POS add, a
    // storefront add notifies per its sync-status transitions, so the absolute count
    // is not 1 — the no-op pin is that the refresh adds nothing to it.)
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

    // A snapshot that is already fresh is the pinned no-op: no OnChange, no
    // localStorage write — repeated up-front refusals cannot oscillate or re-notify.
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

    // A real correction persists and notifies exactly once, and a second refresh
    // with nothing left to correct is the pinned no-op — the state-level twin of
    // AddItem_RefusedRestoredLine_RefreshesStaleSnapshot.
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
