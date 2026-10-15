using ArggonStores.Shared.Products;
using ArggonStores.Shared.Cart;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop.Infrastructure;
using System.Reflection;
using System.Text.Json;
using ArggonStores.Web.Tests;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Services;

// Owns a fresh LocalStorage instance per test (instance-scoped JS module cache), so
// it no longer shares module state with CartStateTest and needs no collection
// serialization.
public class StorefrontCartStateTest : IDisposable
{
    private readonly Mock<IJSInProcessRuntime> _jsRuntime;
    private readonly Mock<IJSObjectReference> _module;
    private readonly Mock<IStorefrontService> _mockStorefrontService;
    private readonly Mock<ILogger<StorefrontCartState>> _logger;
    // Injected for uniformity with CartStateTest — keeps debounced persistence fully
    // deterministic instead of falling back to TimeProvider.System.
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly StorefrontCartState _cart;

    // Concurrency seam (OpenSpec 227, task 2.1): when armed, the FIRST CreateOrUpdateCartAsync
    // call does not complete until the test releases its TCS — the same pattern as
    // PosQuickAddServiceTest.AddByIndexAsync_ConcurrentTriggers_ShareSingleFetch.
    // TaskCreationOptions.RunContinuationsAsynchronously (see QueryCacheServiceRefreshTest)
    // keeps releasing a gate from inlining the parked mutation's continuation on the
    // releasing thread, so interleavings stay deterministic — no Task.Delay anywhere.
    private TaskCompletionSource? _syncGate;
    private bool _syncGateConsumed;

    // Completes as soon as the gated CreateOrUpdateCartAsync call is reached, giving the
    // test a delay-free signal that the server sync of a mutation is in flight.
    private readonly TaskCompletionSource _syncStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly PublicCartDto _serverCart;

    // Observations, in call order: setItem args = [key, serializedPayload].
    private readonly List<object?[]?> _setItemWrites = new();
    private readonly List<CreateOrUpdateCartRequest> _syncRequests = new();

    public StorefrontCartStateTest()
    {
        _serverCart = new PublicCartDto { Id = Guid.NewGuid() };

        _module = new Mock<IJSObjectReference>();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .ReturnsAsync((string?)null);
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("setItem", It.IsAny<object?[]?>()))
            .Returns((string methodName, object?[]? args) => HandleSetItem(args));
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("removeItem", It.IsAny<object?[]?>()))
            .Returns(new ValueTask<IJSVoidResult>());

        _jsRuntime = new Mock<IJSInProcessRuntime>();
        _jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(_module.Object);

        _mockStorefrontService = new Mock<IStorefrontService>();
        _mockStorefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns((CreateOrUpdateCartRequest request, string? subdomain, CancellationToken ct) =>
                HandleCreateOrUpdateCartAsync(request));

        // The customer-token upsert mirrors the guest handler exactly (same recording,
        // same concurrency seam): the token-armed bare syncs below ride the customer
        // method, which is precisely the production sequence they pin (the catalog's
        // post-login resync carries the bearer).
        _mockStorefrontService
            .Setup(s => s.CreateOrUpdateCartAsCustomerAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns((CreateOrUpdateCartRequest request, string accessToken, string? subdomain, CancellationToken ct) =>
                HandleCreateOrUpdateCartAsync(request));

        // Default product lookup: an unknown product (no data). Individual tests override
        // this when they need the catalog to resolve a product.
        _mockStorefrontService
            .Setup(s => s.GetStorefrontProductAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StorefrontProductDto>(null, false, false, null, false));

        _logger = new Mock<ILogger<StorefrontCartState>>();
        _cart = new StorefrontCartState(new LocalStorage(_jsRuntime.Object), _mockStorefrontService.Object, _logger.Object, new TestFeatureFlags(), _fakeTime);
        _cart.SetSubdomain("test-store");
    }

    public void Dispose()
    {
        _cart.Dispose();
    }

    // Arms the server-sync seam: the next CreateOrUpdateCartAsync call freezes until
    // SetResult() is called on the gate (first call only); _syncStarted completes as
    // soon as that call is reached.
    private void ArmSyncGate()
    {
        _syncGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _syncGateConsumed = false;
    }

    private ValueTask<IJSVoidResult> HandleSetItem(object?[]? args)
    {
        _setItemWrites.Add(args);

        return new ValueTask<IJSVoidResult>();
    }

    private Task<PublicCartDto> HandleCreateOrUpdateCartAsync(CreateOrUpdateCartRequest request)
    {
        _syncRequests.Add(request);
        _syncStarted.TrySetResult();

        if (_syncGate is { Task.IsCompleted: false } && !_syncGateConsumed)
        {
            _syncGateConsumed = true;
            var gate = _syncGate;
            return gate.Task.ContinueWith(_ => _serverCart, TaskScheduler.Default);
        }

        return Task.FromResult(_serverCart);
    }

    private static string PayloadOf(object?[]? setItemArgs) => setItemArgs![1]!.ToString()!;

    // Builds a stored-cart JSON payload in the private StorefrontCartData serialization
    // shape, the same shape the existing Initialize tests seed inline.
    private static string StoredPayload(params (Guid Id, string Name, decimal Quantity, string UnitType)[] lines)
    {
        var data = new
        {
            Items = lines.Select(l => new
            {
                ProductId = l.Id.ToString(),
                ProductName = l.Name,
                Barcode = "111",
                UnitPrice = 10m,
                TaxRate = 0.21m,
                UnitType = l.UnitType,
                Quantity = l.Quantity
            }).ToArray()
        };
        return System.Text.Json.JsonSerializer.Serialize(data);
    }

    private static string StoredPayload(params (Guid Id, string Name, decimal Quantity)[] lines) =>
        StoredPayload(lines.Select(l => (l.Id, l.Name, l.Quantity, "Unit")).ToArray());

    // Storage read-back for tests that must read what a mutation persisted: serves the
    // most recent setItem payload for the requested key (null if never written) — a
    // deterministic stand-in for real localStorage, no timers involved.
    private ValueTask<string?> HandleGetItem(object?[]? args)
    {
        var key = args?.Length > 0 ? args[0] as string : null;

        for (var i = _setItemWrites.Count - 1; i >= 0; i--)
        {
            var write = _setItemWrites[i];
            if (write != null && (write[0] as string) == key)
                return new ValueTask<string?>(PayloadOf(write));
        }

        return new ValueTask<string?>((string?)null);
    }

    // Seeds the in-memory cart directly (bypasses InitializeAsync) — the same
    // reflection seam the existing totals tests use, as a helper for the
    // crafted-localStorage data tests.
    private void SetItems(List<CartItem> items)
    {
        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cart, items);
    }

    // ── Initialization ─────────────────────────────────────────────

    [Fact]
    public async Task InitializeAsync_WithStoredData_LoadsItems()
    {
        var productId = Guid.NewGuid();
        var data = new
        {
            Items = new[]
            {
                new
                {
                    ProductId = productId.ToString(),
                    ProductName = "Item1",
                    Barcode = "111",
                    UnitPrice = 10m,
                    TaxRate = 0.21m,
                    UnitType = "Unit",
                    Quantity = 2m
                }
            }
        };
        var json = System.Text.Json.JsonSerializer.Serialize(data);
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(json);

        await _cart.InitializeAsync();

        Assert.Single(_cart.Items);
        Assert.Equal(productId, _cart.Items[0].ProductId);
        Assert.Equal("Item1", _cart.Items[0].ProductName);
        Assert.Equal(2, _cart.Items[0].Quantity);
    }

    // Spec: "Reload restores fractions" — a stored weight line of 0.5 must come back
    // as exactly 0.5 decimal (no integer truncation on load).
    [Fact]
    public async Task InitializeAsync_WithStoredFractionalQuantity_RestoresExactValue()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload(new[] { (productId, "WeightItem", 0.5m, "Weight") }));

        await _cart.InitializeAsync();

        Assert.Single(_cart.Items);
        Assert.Equal(0.5m, _cart.Items[0].Quantity);
    }

    // Spec (F4, defense in depth): localStorage is untrusted input — a corrupted line
    // with a non-positive quantity must be dropped on load, not restored into the cart.
    [Fact]
    public async Task InitializeAsync_WithInvalidStoredQuantity_DropsLineAndKeepsValidOne()
    {
        var invalidProductId = Guid.NewGuid();
        var validProductId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload(
                (invalidProductId, "CorruptItem", -5m),
                (validProductId, "ValidItem", 2m)));

        await _cart.InitializeAsync();

        Assert.Single(_cart.Items);
        Assert.Equal(validProductId, _cart.Items[0].ProductId);
        Assert.Equal("ValidItem", _cart.Items[0].ProductName);
        Assert.Equal(2m, _cart.Items[0].Quantity);
    }

    // ── Crafted-localStorage hydration clamp (bug-crafted-cart-hydration-cap) ──────

    // A hand-edited localStorage quantity beyond the server's accepted per-line bound
    // (CartLimits.MaxQuantityPerLine) must hydrate clamped to that bound, not verbatim —
    // the crafted line used to render absurd totals (the $3,78B render) until the next
    // mutation's server sync corrected it.
    [Fact]
    public async Task InitializeAsync_CraftedUnitQuantityBeyondServerCap_ClampsToServerCap()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload(new[] { (productId, "CraftedItem", 9_999_999m, "Unit") }));

        await _cart.InitializeAsync();

        var line = Assert.Single(_cart.Items);
        Assert.Equal(CartLimits.MaxQuantityPerLine, line.Quantity);
    }

    // A line at the server cap exactly is inside the accepted bound: it hydrates
    // unchanged (the clamp's upper boundary).
    [Fact]
    public async Task InitializeAsync_QuantityAtServerCap_HydratesUnchanged()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload(new[] { (productId, "AtCapItem", CartLimits.MaxQuantityPerLine, "Unit") }));

        await _cart.InitializeAsync();

        var line = Assert.Single(_cart.Items);
        Assert.Equal(CartLimits.MaxQuantityPerLine, line.Quantity);
    }

    // A crafted near-decimal.MaxValue quantity must neither throw nor abort the whole
    // cart load: the clamp is a plain decimal Min, so the line survives at the cap and
    // valid co-lines still load.
    [Fact]
    public async Task InitializeAsync_CraftedNearMaxValueQuantity_ClampsWithoutAbortingCartLoad()
    {
        var craftedId = Guid.NewGuid();
        var validId = Guid.NewGuid();
        var data = new
        {
            Items = new[]
            {
                new
                {
                    ProductId = craftedId.ToString(),
                    ProductName = "Crafted",
                    Barcode = "111",
                    UnitPrice = 10m,
                    TaxRate = 0.21m,
                    UnitType = "Unit",
                    Quantity = 7.9e26m
                },
                new
                {
                    ProductId = validId.ToString(),
                    ProductName = "Valid",
                    Barcode = "112",
                    UnitPrice = 10m,
                    TaxRate = 0.21m,
                    UnitType = "Unit",
                    Quantity = 2m
                }
            }
        };
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(System.Text.Json.JsonSerializer.Serialize(data));

        await _cart.InitializeAsync();

        Assert.Equal(2, _cart.Items.Count);
        Assert.Equal(CartLimits.MaxQuantityPerLine, _cart.Items.Single(i => i.ProductId == craftedId).Quantity);
        Assert.Equal(2m, _cart.Items.Single(i => i.ProductId == validId).Quantity);
    }

    // A crafted weight quantity beyond the cap clamps to the cap too — the server
    // applies the same per-line cap to weight lines. Quantities within the cap keep
    // the restore-exactly-as-saved contract (the off-grid rule stays owned by the
    // sync-boundary snap, not by hydration).
    [Fact]
    public async Task InitializeAsync_CraftedWeightQuantityBeyondCap_ClampsToServerCap()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload(new[] { (productId, "CraftedWeight", 99_999.995m, "Weight") }));

        await _cart.InitializeAsync();

        var line = Assert.Single(_cart.Items);
        Assert.Equal(CartLimits.MaxQuantityPerLine, line.Quantity);
        Assert.Equal(CartItem.UnitTypeWeight, line.UnitType);
    }

    // The persisted Stock snapshot is untrusted too and feeds the editing cap
    // (StorefrontCartLines' GetCartLineMax): a crafted snapshot clamps into int range,
    // a negative one floors at 0.
    [Fact]
    public async Task InitializeAsync_CraftedStockSnapshot_ClampsIntoIntRange()
    {
        var craftedStockId = Guid.NewGuid();
        var negativeStockId = Guid.NewGuid();
        var data = new
        {
            Items = new[]
            {
                new
                {
                    ProductId = craftedStockId.ToString(),
                    ProductName = "HugeStock",
                    Barcode = "111",
                    UnitPrice = 10m,
                    TaxRate = 0.21m,
                    UnitType = "Unit",
                    Quantity = 2m,
                    Stock = 5_000_000_000m
                },
                new
                {
                    ProductId = negativeStockId.ToString(),
                    ProductName = "NegativeStock",
                    Barcode = "112",
                    UnitPrice = 10m,
                    TaxRate = 0.21m,
                    UnitType = "Unit",
                    Quantity = 1m,
                    Stock = -50m
                }
            }
        };
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(System.Text.Json.JsonSerializer.Serialize(data));

        await _cart.InitializeAsync();

        Assert.Equal(2, _cart.Items.Count);
        Assert.Equal(int.MaxValue, _cart.Items.Single(i => i.ProductId == craftedStockId).Stock);
        Assert.Equal(0m, _cart.Items.Single(i => i.ProductId == negativeStockId).Stock);
    }

    // Legit carts hydrate unchanged through the clamp: an on-grid quantity within the
    // cap and a real stock snapshot pass untouched (the two existing load pins above —
    // unit 2m, weight 0.5m — cover the quantity path; this one pins the stock
    // passthrough too).
    [Fact]
    public async Task InitializeAsync_LegitLine_KeepsQuantityGridAndStock()
    {
        var productId = Guid.NewGuid();
        var data = new
        {
            Items = new[]
            {
                new
                {
                    ProductId = productId.ToString(),
                    ProductName = "RealItem",
                    Barcode = "111",
                    UnitPrice = 10m,
                    TaxRate = 0.21m,
                    UnitType = "Weight",
                    Quantity = 1.5m,
                    Stock = 40m
                }
            }
        };
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(System.Text.Json.JsonSerializer.Serialize(data));

        await _cart.InitializeAsync();

        var line = Assert.Single(_cart.Items);
        Assert.Equal(1.5m, line.Quantity);
        Assert.Equal(40m, line.Stock);
    }

    [Fact]
    public async Task InitializeAsync_EmptyStorage_ReturnsEmptyList()
    {
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync((string?)null);

        await _cart.InitializeAsync();

        Assert.Empty(_cart.Items);
    }

    // Spec: "Two components initialize the same cart instance" — two consumers of the same
    // scoped instance both run SetSubdomain + InitializeAsync (Storefront.razor.cs:100-101
    // pattern); the second call must skip re-reading instead of re-appending the
    // stored lines (design D4). Regression test for the duplicate-line defect.
    [Fact]
    public async Task InitializeAsync_Twice_LinesNotDuplicated()
    {
        var productA = Guid.NewGuid();
        var productB = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload(
                (productA, "Item1", 2),
                (productB, "Item2", 3)));

        var notifications = 0;
        _cart.OnChange += () => notifications++;

        await _cart.InitializeAsync(); // Storefront.razor.cs:100-101
        await _cart.InitializeAsync(); // second consumer of the same scoped instance

        Assert.Equal(2, _cart.Items.Count);
        var lineA = _cart.Items.Single(i => i.ProductId == productA);
        var lineB = _cart.Items.Single(i => i.ProductId == productB);
        Assert.Equal("Item1", lineA.ProductName);
        Assert.Equal(2, lineA.Quantity);
        Assert.Equal(10m, lineA.UnitPrice);
        Assert.Equal(0.21m, lineA.TaxRate);
        Assert.Equal(CartItem.UnitTypeUnit, lineA.UnitType);
        Assert.Equal("Item2", lineB.ProductName);
        Assert.Equal(3, lineB.Quantity);

        // Storage was read exactly once: the re-initialization for the active key is a
        // full no-op (no re-read, no append).
        _module.Verify(
            m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }),
            Times.Once);

        // Only the first initialization notifies; the second is a silent no-op.
        Assert.Equal(1, notifications);
    }

    // Regression guard for the re-initialization semantics (design D4): changing the
    // subdomain invalidates prior initialization, so the next InitializeAsync re-reads
    // the NEW storage key and replaces the in-memory cart — no residue from the
    // previous storefront.
    [Fact]
    public async Task InitializeAsync_AfterSubdomainChange_ReReadsStorage()
    {
        var productA = Guid.NewGuid();
        var productB = Guid.NewGuid();

        _cart.SetSubdomain("store-a");
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_store-a" }))
            .ReturnsAsync(StoredPayload((productA, "StoreALine", 2)));

        await _cart.InitializeAsync();
        Assert.Single(_cart.Items);
        Assert.Equal(productA, _cart.Items[0].ProductId);

        _cart.SetSubdomain("store-b");
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_store-b" }))
            .ReturnsAsync(StoredPayload((productB, "StoreBLine", 3)));

        await _cart.InitializeAsync();

        Assert.Single(_cart.Items);
        Assert.Equal(productB, _cart.Items[0].ProductId);
        Assert.Equal("StoreBLine", _cart.Items[0].ProductName);
        Assert.Equal(3, _cart.Items[0].Quantity);
    }

    // Spec: "Initialization runs while a mutation is in progress" — initialization must
    // queue on the shared mutation gate, apply only after the in-flight mutation
    // completes, and leave the cart consistent with storage. Deterministic via the
    // group-2 sync gate (persistence itself is debounced, design D3, so the mutation
    // parks on its server sync instead of a storage write).
    [Fact]
    public async Task InitializeAsync_WhileMutationInProgress_WaitsAndMatchesStorage()
    {
        var product = MakeStorefrontProduct();

        // Storage reads serve back what mutations persisted (last setItem payload per key).
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .Returns((string methodName, object?[]? args) => HandleGetItem(args));

        ArmSyncGate();

        // Mutation in progress: AddItem parks on the gated CreateOrUpdateCartAsync.
        var mutation = _cart.AddItem(product);
        await _syncStarted.Task;

        // Initialization arrives mid-mutation and must queue behind it on the gate
        // (its flush-before-read and its storage read both serialize on the gate).
        var init = _cart.InitializeAsync();
        Assert.False(init.IsCompleted);

        _syncGate!.SetResult();
        await Task.WhenAll(mutation, init);

        // Cart is consistent with storage: the persisted line, exactly once.
        Assert.Single(_cart.Items);
        Assert.Equal(product.Id, _cart.Items[0].ProductId);
        Assert.Equal(product.Name, _cart.Items[0].ProductName);
        Assert.Equal(1, _cart.Items[0].Quantity);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);
    }

    // Task 1.3, spec: corrupted stored value → empty cart + warning logged (no crash, the
    // swallowed read failure must surface through the injected ILogger instead).
    [Fact]
    public async Task InitializeAsync_CorruptedStoredValue_EmptyCartAndLogsWarning()
    {
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync("{ this is not valid json");

        await _cart.InitializeAsync();

        Assert.Empty(_cart.Items);
        _logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => true),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    // Task 1.3, spec: missing value → empty cart, no warning (absence of a stored cart is
    // a normal first-visit condition, not an error).
    [Fact]
    public async Task InitializeAsync_MissingStoredValue_EmptyCartAndNoWarning()
    {
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync((string?)null);

        await _cart.InitializeAsync();

        Assert.Empty(_cart.Items);
        _logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => true),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Never);
    }

    // ── AddItem ────────────────────────────────────────────────────

    [Fact]
    public async Task AddItem_NewProduct_AddsToCart()
    {
        var product = MakeStorefrontProduct();

        await _cart.AddItem(product);

        Assert.Single(_cart.Items);
        Assert.Equal(product.Id, _cart.Items[0].ProductId);
        Assert.Equal(product.Price, _cart.Items[0].UnitPrice);
        Assert.Equal(1, _cart.Items[0].Quantity);
    }

    [Fact]
    public async Task AddItem_ExistingProduct_MergesQuantity()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);

        await _cart.AddItem(product);
        await _cart.AddItem(product);

        Assert.Single(_cart.Items);
        Assert.Equal(2, _cart.Items[0].Quantity);
    }

    [Fact]
    public async Task AddItem_WeightProduct_UsesGridMinimum()
    {
        var product = MakeStorefrontProduct(unitType: "Weight");

        await _cart.AddItem(product);

        Assert.Single(_cart.Items);
        Assert.Equal(CartItem.UnitTypeWeight, _cart.Items[0].UnitType);
        Assert.Equal(CartItem.MinWeightQuantity, _cart.Items[0].Quantity);
    }

    // Spec: "Fractional quantities for weight-based products" — the default add quantity
    // is the canonical grid minimum; repeated adds accumulate by it (0.01 → 0.02 → 0.03).
    [Fact]
    public async Task AddItem_WeightProduct_RepeatedAddsStepByGridUnit()
    {
        var product = MakeStorefrontProduct(id: Guid.NewGuid(), unitType: "Weight");

        await _cart.AddItem(product);
        Assert.Equal(0.01m, _cart.Items[0].Quantity);

        await _cart.AddItem(product);
        Assert.Equal(0.02m, _cart.Items[0].Quantity);

        await _cart.AddItem(product);
        Assert.Equal(0.03m, _cart.Items[0].Quantity);
    }

    // Spec: "Checkout sends exact quantities" — the upsert payload for a weight line
    // carries the exact decimal quantity (0.03), not a truncated integer.
    [Fact]
    public async Task AddItem_WeightProduct_SyncPayloadCarriesExactFraction()
    {
        var product = MakeStorefrontProduct(id: Guid.NewGuid(), unitType: "Weight");

        await _cart.AddItem(product);
        await _cart.AddItem(product);
        await _cart.AddItem(product);

        var lastRequest = _syncRequests[^1];
        Assert.Single(lastRequest.Items);
        Assert.Equal(product.Id, lastRequest.Items[0].ProductId);
        Assert.Equal(0.03m, lastRequest.Items[0].Quantity);
    }

    // ── AddItem(product, quantity) — single-mutation weight confirm ──
    // OpenSpec add-storefront-additem-quantity-overload, task 3.1: the exact-quantity
    // overload creates or merges the line in ONE mutation with one server sync and one
    // debounced local persistence — no intermediate default-grid quantity (0.01) anywhere.

    [Fact]
    public async Task AddItem_Quantity_NewWeightLine_ExactQuantity_SingleMutation()
    {
        var product = MakeStorefrontProduct(id: Guid.NewGuid(), unitType: "Weight");

        await _cart.AddItem(product, 1.5m);

        // One line, exact confirmed quantity — never an intermediate 0.01.
        Assert.Single(_cart.Items);
        Assert.Equal(product.Id, _cart.Items[0].ProductId);
        Assert.Equal(CartItem.UnitTypeWeight, _cart.Items[0].UnitType);
        Assert.Equal(1.5m, _cart.Items[0].Quantity);

        // Exactly one server sync carrying the confirmed quantity.
        Assert.Single(_syncRequests);
        Assert.Null(_syncRequests[0].CartId);
        Assert.Single(_syncRequests[0].Items);
        Assert.Equal(product.Id, _syncRequests[0].Items[0].ProductId);
        Assert.Equal(1.5m, _syncRequests[0].Items[0].Quantity);

        // Exactly one debounced local persistence, of the final state.
        Assert.Empty(_setItemWrites); // debounced write has not landed yet
        await _cart.FlushPendingPersistAsync();
        Assert.Single(_setItemWrites);
        using var stored = System.Text.Json.JsonDocument.Parse(PayloadOf(_setItemWrites[^1]));
        var line = stored.RootElement.GetProperty("Items").EnumerateArray().Single();
        Assert.Equal(1.5m, line.GetProperty("Quantity").GetDecimal());
    }

    [Fact]
    public async Task AddItem_Quantity_MergesIntoExistingWeightLine_SingleMutation()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload((productId, "Manzanas", 0.5m, "Weight")));
        await _cart.InitializeAsync();

        var product = MakeStorefrontProduct(id: productId, unitType: "Weight");
        await _cart.AddItem(product, 1.5m);

        // 0.5 + 1.5 = 2.0 on a single line, one mutation.
        Assert.Single(_cart.Items);
        Assert.Equal(2.0m, _cart.Items[0].Quantity);
        Assert.Single(_syncRequests);
        Assert.Single(_syncRequests[0].Items);
        Assert.Equal(2.0m, _syncRequests[0].Items[0].Quantity);

        await _cart.FlushPendingPersistAsync();
        Assert.Single(_setItemWrites);
        using var stored = System.Text.Json.JsonDocument.Parse(PayloadOf(_setItemWrites[^1]));
        var line = stored.RootElement.GetProperty("Items").EnumerateArray().Single();
        Assert.Equal(2.0m, line.GetProperty("Quantity").GetDecimal());
    }

    // The pending-add delta for the overload is the CONFIRMED quantity (never the whole
    // line, never the default grid quantity): a 409 mid-sync re-applies exactly what this call
    // added. Case 1 — the server cart lacks the product, so the delta lands as 1.5.
    [Fact]
    public async Task AddItem_Quantity_NewLine_ConflictRetryCarriesConfirmedDelta()
    {
        var existingProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(existingProduct); // successful sync establishes the cart identity
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var weightProduct = MakeStorefrontProduct(id: Guid.NewGuid(), unitType: "Weight");
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = existingProduct.Id, ProductName = existingProduct.Name, Quantity = 1 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        await _cart.AddItem(weightProduct, 1.5m);

        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Equal(1.5m, retryRequest.Items.Single(l => l.ProductId == weightProduct.Id).Quantity);
        Assert.Single(_cart.Items, i => i.ProductId == weightProduct.Id);
        Assert.Equal(1.5m, _cart.Items.Single(i => i.ProductId == weightProduct.Id).Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }

    // Case 2 — the server already holds 0.5 for the product; the confirmed delta 1.5 is
    // re-applied once on top: 0.5 + 1.5 = 2.0 in the retried payload.
    [Fact]
    public async Task AddItem_Quantity_ExistingLine_ConflictRetryReappliesConfirmedDeltaOnce()
    {
        var weightProduct = MakeStorefrontProduct(id: Guid.NewGuid(), unitType: "Weight");
        var existingProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(existingProduct); // successful sync establishes the cart identity
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = existingProduct.Id, ProductName = existingProduct.Name, Quantity = 1 },
                // Concurrent server writer added the same product: 0.5 on the server.
                new EcommerceCartItemDto { ProductId = weightProduct.Id, ProductName = weightProduct.Name, Quantity = 0.5m }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        await _cart.AddItem(weightProduct, 1.5m);

        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Equal(2.0m, retryRequest.Items.Single(l => l.ProductId == weightProduct.Id).Quantity);
        Assert.Equal(2.0m, _cart.Items.Single(i => i.ProductId == weightProduct.Id).Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }

    // Task 3.2: one AddItem(product, quantity) call → exactly one scheduled persist and
    // exactly one server sync.
    [Fact]
    public async Task AddItem_Quantity_SingleCall_TriggersExactlyOnePersistAndOneSync()
    {
        var product = MakeStorefrontProduct(id: Guid.NewGuid(), unitType: "Weight");

        await _cart.AddItem(product, 1.5m);

        Assert.Single(_syncRequests);
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.Once);

        await _cart.FlushPendingPersistAsync();
        Assert.Single(_setItemWrites);
    }

    // Spec: "Default-grid confirmation remains single mutation" — confirming the default
    // grid quantity (0.01) goes through the same single-mutation path: one sync, one persist.
    [Fact]
    public async Task AddItem_DefaultStepWeight_SingleMutationSingleSyncSinglePersist()
    {
        var product = MakeStorefrontProduct(id: Guid.NewGuid(), unitType: "Weight");

        await _cart.AddItem(product); // wrapper → AddItem(product, 0.01)

        Assert.Single(_cart.Items);
        Assert.Equal(0.01m, _cart.Items[0].Quantity);
        Assert.Single(_syncRequests);
        Assert.Equal(0.01m, _syncRequests[0].Items[0].Quantity);

        await _cart.FlushPendingPersistAsync();
        Assert.Single(_setItemWrites);
    }

    [Fact]
    public async Task AddItem_InStockFalse_DoesNotAdd()
    {
        var product = MakeStorefrontProduct(inStock: false);

        // The gate is owned by the state container (spec storefront-cart-quantity-115,
        // bug-storefront-cart-additem-has-no-stock-gate): the old silent no-op reports
        // the typed refusal so callers can render it instead of guessing from the cart.
        var outcome = await _cart.AddItem(product);

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Empty(_cart.Items);
    }

    // Spec: "Cart mutations execute one at a time → Storefront add arrives while server
    // sync is in flight": the second AddItem waits for the first one's full ordered
    // sequence (server sync → server cart identity tracking) before it reads or modifies
    // cart state. Local persistence is debounced (design D3, OpenSpec 231) and lands via
    // an explicit flush at the end. Deterministic via the group-2 sync gate.
    [Fact]
    public async Task AddItem_Concurrent_SecondWaitsForServerSync()
    {
        var product = MakeStorefrontProduct();

        ArmSyncGate();

        // First add: parks on the gated CreateOrUpdateCartAsync before we continue.
        var first = _cart.AddItem(product);
        await _syncStarted.Task;

        // Second add arrives while the server sync of the first is in flight;
        // without the mutation gate it would complete here.
        var second = _cart.AddItem(product);
        Assert.False(second.IsCompleted);

        _syncGate!.SetResult();
        await Task.WhenAll(first, second);

        // Server sync ran once per mutation, in order: quantity 1 first, then quantity 2
        // after the merge — and only the first call creates the server cart identity.
        Assert.Equal(2, _syncRequests.Count);
        Assert.Null(_syncRequests[0].CartId);
        Assert.Single(_syncRequests[0].Items);
        Assert.Equal(product.Id, _syncRequests[0].Items[0].ProductId);
        Assert.Equal(1m, _syncRequests[0].Items[0].Quantity);
        Assert.Equal(_serverCart.Id, _syncRequests[1].CartId);
        Assert.Single(_syncRequests[1].Items);
        Assert.Equal(2m, _syncRequests[1].Items[0].Quantity);

        // Server cart identity tracking completes inside the same ordered sequence.
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        Assert.Single(_cart.Items);
        Assert.Equal(2, _cart.Items[0].Quantity);

        // Local storage ends on a single debounced write of the final merged state —
        // the two mutations coalesced, no stale snapshot overwrites it.
        await _cart.FlushPendingPersistAsync();
        Assert.Single(_setItemWrites);
        using var stored = System.Text.Json.JsonDocument.Parse(PayloadOf(_setItemWrites[^1]));
        var line = stored.RootElement.GetProperty("Items").EnumerateArray().Single();
        Assert.Equal(2m, line.GetProperty("Quantity").GetDecimal());
    }

    // ── RemoveItem ─────────────────────────────────────────────────

    // Issue #260 regression: when the persist seam throws, an awaited explicit
    // FlushPendingPersistAsync must surface the failure to the caller (after the
    // warning log) instead of silently consuming the pending flag with no write —
    // the previously undiagnosable "flush succeeded with zero writes" scenario.
    [Fact]
    public async Task FlushPendingPersistAsync_PersistThrows_SurfacesFailureToCaller()
    {
        var product = MakeStorefrontProduct();
        await _cart.AddItem(product);
        Assert.Empty(_setItemWrites); // debounced write has not landed yet

        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("setItem", It.IsAny<object?[]?>()))
            .Throws(new JSException("storage unavailable"));

        await Assert.ThrowsAnyAsync<Exception>(() => _cart.FlushPendingPersistAsync());

        // The warning was logged before rethrowing (issue #260 keeps log semantics).
        _logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => true),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);

        // The in-memory cart stays usable; the pending flag was consumed, so the
        // dispose-time flush does not write either.
        Assert.Single(_cart.Items);
        await _cart.FlushPendingPersistAsync(); // no pending write → no throw
        Assert.Empty(_setItemWrites);
    }

    [Fact]
    public async Task RemoveItem_ExistingItem_RemovesFromCart()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);
        Assert.Single(_cart.Items);

        await _cart.RemoveItem(productId);

        Assert.Empty(_cart.Items);
    }

    [Fact]
    public async Task RemoveItem_NonexistentId_DoesNothing()
    {
        var product = MakeStorefrontProduct();
        await _cart.AddItem(product);

        await _cart.RemoveItem(Guid.NewGuid());

        Assert.Single(_cart.Items);
    }

    // ── UpdateQuantity ─────────────────────────────────────────────

    [Fact]
    public async Task UpdateQuantity_ValidProduct_UpdatesQuantity()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);

        await _cart.UpdateQuantity(productId, 5);

        Assert.Equal(5, _cart.Items[0].Quantity);
    }

    [Fact]
    public async Task UpdateQuantity_ZeroOrNegative_RemovesItem()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);

        await _cart.UpdateQuantity(productId, 0);

        Assert.Empty(_cart.Items);
    }

    // ── Client-side grid pre-validation at the sync boundary (task-client-side-quantity-step-pre-validation-in-cart) ──
    // Quantities that bypass the stepping controls (persisted localStorage lines restored on
    // load, or any non-stepper entry) can be off the canonical grid (CartItem.QuantityGridFor);
    // the server rejects such upserts outright, so the sync core snaps lines to the nearest
    // grid point BEFORE the upsert. The server's validation stays authoritative and its detail
    // remains the fallback for anything still rejected.

    // Spec (storefront-cart-quantity-115): "Persisted off-grid weight line syncs snapped" —
    // a restored 1.555 kg line (3 decimal places, off the 0.01 kg grid) upserts as 1.56 kg
    // (away from zero, the stepper convention), locally and in the payload.
    [Fact]
    public async Task SyncCore_OffGridPersistedWeightLine_UpsertsSnappedQuantity()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload((productId, "Queso", 1.555m, "Weight")));

        await _cart.InitializeAsync();
        // Load semantics unchanged: the raw persisted value renders until the first sync.
        Assert.Single(_cart.Items);
        Assert.Equal(1.555m, _cart.Items[0].Quantity);

        await _cart.UpdateQuantity(productId, 1.555m);

        var request = Assert.Single(_syncRequests);
        Assert.Single(request.Items);
        Assert.Equal(productId, request.Items[0].ProductId);
        Assert.Equal(1.56m, request.Items[0].Quantity);
        Assert.Equal(1.56m, _cart.Items[0].Quantity);
        // The payload was on-grid, so no rejection path ran.
        Assert.Empty(_cart.LineErrors);
    }

    // Spec: "Two-decimal weight line syncs unchanged" — 1.55 kg is on the canonical 0.01 kg
    // grid (task-align-weight-quantities-to-two-decimals) and must sync exactly as stored.
    [Fact]
    public async Task SyncCore_TwoDecimalPersistedWeightLine_SyncsUnchanged()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload((productId, "Queso", 1.55m, "Weight")));

        await _cart.InitializeAsync();
        await _cart.UpdateQuantity(productId, 1.55m);

        var request = Assert.Single(_syncRequests);
        Assert.Single(request.Items);
        Assert.Equal(1.55m, request.Items[0].Quantity);
        Assert.Equal(1.55m, _cart.Items[0].Quantity);
        Assert.Empty(_cart.LineErrors);
    }

    // Spec: "On-step line syncs unchanged" — the snap is a no-op for quantities the
    // server already accepts (restored 0.5 kg syncs as exactly 0.5).
    [Fact]
    public async Task SyncCore_OnStepPersistedWeightLine_IsSyncedUnchanged()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload((productId, "Queso", 0.5m, "Weight")));

        await _cart.InitializeAsync();
        await _cart.UpdateQuantity(productId, 0.5m);

        var request = Assert.Single(_syncRequests);
        Assert.Single(request.Items);
        Assert.Equal(0.5m, request.Items[0].Quantity);
        Assert.Equal(0.5m, _cart.Items[0].Quantity);
    }

    // Spec: "Sub-grid line is dropped instead of synced" — a quantity below half the grid
    // unit (0.005 kg) has no on-grid representation: the line is removed locally (mirroring
    // the qty ≤ 0 removal convention), and the collapsed cart performs no upsert at all.
    [Fact]
    public async Task SyncCore_SubGridPersistedLine_IsDroppedWithoutServerUpsert()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload((productId, "Migas", 0.004m, "Weight")));

        await _cart.InitializeAsync();
        Assert.Single(_cart.Items);

        await _cart.UpdateQuantity(productId, 0.004m);

        Assert.Empty(_cart.Items);
        Assert.Empty(_syncRequests);
        Assert.Empty(_cart.LineErrors);
    }

    // The dropped line's removal must survive persistence: the debounced write stores the
    // post-snap cart (the persisted snapshot never re-seeds an off-grid line).
    [Fact]
    public async Task SyncCore_OffGridPersistedWeightLine_PersistsSnappedValue()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload((productId, "Queso", 1.555m, "Weight")));

        await _cart.InitializeAsync();
        await _cart.UpdateQuantity(productId, 1.555m);
        await _cart.FlushPendingPersistAsync();

        using var stored = System.Text.Json.JsonDocument.Parse(PayloadOf(_setItemWrites[^1]));
        var line = stored.RootElement.GetProperty("Items").EnumerateArray().Single();
        Assert.Equal(1.56m, line.GetProperty("Quantity").GetDecimal());
    }

    // ── ClearCart ──────────────────────────────────────────────────

    [Fact]
    public async Task ClearCart_EmptiesItems()
    {
        await _cart.AddItem(MakeStorefrontProduct());
        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));
        Assert.Equal(2, _cart.Items.Count);

        await _cart.ClearCart();

        Assert.Empty(_cart.Items);
    }

    // bug-issue-58: order creation removes the server cart itself, so the post-order
    // cleanup must clear local state and identity WITHOUT issuing a DELETE — the
    // server cart no longer exists and the call could only 404.
    [Fact]
    public async Task ClearCartAfterOrder_EmptiesItems_ReleasesIdentity_AndNeverCallsDelete()
    {
        await _cart.AddItem(MakeStorefrontProduct());
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        await _cart.ClearCartAfterOrder();

        Assert.Empty(_cart.Items);
        Assert.Null(_cart.CurrentCartId);
        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);

        // The next mutation starts a fresh cart: the upsert creates (no stale CartId).
        PublicCartDto? revived = null;
        _mockStorefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => revived = new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));
        Assert.NotNull(revived);
        Assert.Equal(revived!.Id, _cart.CurrentCartId);
    }

    // ── Totals ─────────────────────────────────────────────────────

    [Fact]
    public void GetSubTotal_SumsLineTotals()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 10m, Quantity = 2 },
            new() { ProductId = Guid.NewGuid(), ProductName = "B", UnitPrice = 5m, Quantity = 3 },
        };
        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cart, items);

        var result = _cart.GetSubTotal();

        Assert.Equal(35m, result);
    }

    [Fact]
    public void GetTaxTotal_SumsLineTaxes()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 10m, Quantity = 2, TaxRate = 0.21m },
            new() { ProductId = Guid.NewGuid(), ProductName = "B", UnitPrice = 5m, Quantity = 3, TaxRate = 0.10m },
        };
        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cart, items);

        var result = _cart.GetTaxTotal();

        // 10*2*0.21 = 4.20, 5*3*0.10 = 1.50 → 5.70
        Assert.Equal(5.70m, result);
    }

    [Fact]
    public void GetTotal_ReturnsSubTotalPlusTax()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 10m, Quantity = 2, TaxRate = 0.21m },
        };
        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cart, items);

        var result = _cart.GetTotal();

        // sub = 20, tax = 20*0.21 = 4.20 → 24.20
        Assert.Equal(24.20m, result);
    }

    // ── Crafted-localStorage money sums (bug-issue-48 class) ──────

    // The load filter drops non-positive quantities and negative prices but not
    // extreme magnitudes, so crafted UnitPrice/Quantity must saturate the money
    // sums instead of throwing OverflowException, and negative results floor at 0.
    [Fact]
    public void GetSubTotal_CraftedLinesNearMaxValue_SaturatesInsteadOfThrowing()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = decimal.MaxValue, Quantity = 2m },
            new() { ProductId = Guid.NewGuid(), ProductName = "B", UnitPrice = decimal.MaxValue, Quantity = 2m },
        };
        SetItems(items);

        var result = _cart.GetSubTotal();

        Assert.Equal(decimal.MaxValue, result);
    }

    [Fact]
    public void GetTaxTotal_CraftedMagnitudes_SaturatesInsteadOfThrowing()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = decimal.MaxValue, Quantity = 3m, TaxRate = 2m },
        };
        SetItems(items);

        var result = _cart.GetTaxTotal();

        Assert.Equal(decimal.MaxValue, result);
    }

    [Fact]
    public void GetTotal_SaturatedSubtotalAndTax_DoesNotThrow()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = decimal.MaxValue, Quantity = 1m, TaxRate = 1m },
        };
        SetItems(items);

        // SubTotal and TaxTotal each saturate at MaxValue; their sum must not throw.
        Assert.Equal(decimal.MaxValue, _cart.GetTotal());
    }

    [Fact]
    public void GetTaxTotal_NegativeCraftedTaxRate_FloorsAtZero()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 10m, Quantity = 2m, TaxRate = -1m },
        };
        SetItems(items);

        Assert.Equal(0m, _cart.GetTaxTotal());
        // SubTotal is unaffected by the crafted tax rate.
        Assert.Equal(20m, _cart.GetSubTotal());
    }

    // A crafted near-MaxValue stored quantity merged by an Add must saturate the
    // addition instead of throwing (the storefront deliberately does not clamp
    // quantities client-side — the server stays authoritative).
    [Fact]
    public async Task AddItem_ExistingLine_CraftedQuantityNearMaxValue_SaturatesWithoutThrowing()
    {
        var product = MakeStorefrontProduct();
        SetItems(new List<CartItem>
        {
            new() { ProductId = product.Id, ProductName = product.Name, UnitType = product.UnitType, UnitPrice = product.Price, Quantity = decimal.MaxValue }
        });

        await _cart.AddItem(product, 1m);

        Assert.Equal(decimal.MaxValue, _cart.Items[0].Quantity);
    }

    // ── OnChange ───────────────────────────────────────────────────

    [Fact]
    public async Task OnChange_FiresOnMutation()
    {
        var changed = false;
        _cart.OnChange += () => changed = true;

        await _cart.AddItem(MakeStorefrontProduct());

        Assert.True(changed);
    }

    // ── SyncCartWithServer ─────────────────────────────────────────

    [Fact]
    public async Task SyncCartWithServer_CallsCreateOrUpdate()
    {
        var product = MakeStorefrontProduct();

        await _cart.AddItem(product);

        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
    }

    [Fact]
    public async Task SyncCartWithServer_EmptyCart_CallsDelete()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);

        // Reset the mock to clear the call counts from AddItem
        _mockStorefrontService.Reset();
        _mockStorefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicCartDto { Id = Guid.NewGuid() });

        // Establish the server identity through a REAL mutation (coalescing, task-
        // coalesce-storefront-cart-sync-upserts-on-add: a bare sync of an already-
        // aligned cart skips the upsert, so identity is established by an add).
        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.NotNull(_cart.CurrentCartId);

        // Now clear and sync — should call DeleteCartAsync
        await _cart.ClearCart();

        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>()),
            Times.AtLeastOnce);
    }

    // ── SyncCartWithServer — server error resolution ──────────────

    private static ApiException ConflictError() => new(
        (int)System.Net.HttpStatusCode.Conflict,
        "The cart was modified by another operation. Please try again.",
        "POST /api/storefront/carts failed");

    private static ApiException NotFoundError() => new(
        (int)System.Net.HttpStatusCode.NotFound,
        string.Empty,
        "POST /api/storefront/carts failed");

    private readonly Queue<Task<PublicCartDto>> _upsertOutcomes = new();

    private void EnqueueUpsertSuccess(PublicCartDto cart) => _upsertOutcomes.Enqueue(Task.FromResult(cart));

    private void EnqueueUpsertConflict() => _upsertOutcomes.Enqueue(Task.FromException<PublicCartDto>(ConflictError()));

    private void EnqueueUpsertNotFound() => _upsertOutcomes.Enqueue(Task.FromException<PublicCartDto>(NotFoundError()));

    // Replaces the constructor's default upsert handler with one that consumes the queued
    // outcomes in call order (conflict/re-create tests) while still recording every request
    // in _syncRequests, exactly like the default handler does. Mirrored on the customer-
    // token method: the token-armed bare syncs ride it (post-login resync sequence).
    private void InstallQueuedUpsertHandler()
    {
        _mockStorefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns((CreateOrUpdateCartRequest request, string? subdomain, CancellationToken ct) =>
            {
                _syncRequests.Add(request);
                return _upsertOutcomes.Dequeue();
            });
        _mockStorefrontService
            .Setup(s => s.CreateOrUpdateCartAsCustomerAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns((CreateOrUpdateCartRequest request, string accessToken, string? subdomain, CancellationToken ct) =>
            {
                _syncRequests.Add(request);
                return _upsertOutcomes.Dequeue();
            });
    }

    // Queues the server carts served by GetCartAsync, consumed per call in order — used to
    // distinguish the conflict refresh read from the fresh adoption read (task 4.1).
    private void SetupServerCartReads(params PublicCartDto[] carts)
    {
        var remaining = new Queue<PublicCartDto>(carts);
        _mockStorefrontService
            .Setup(s => s.GetCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid cartId, string? subdomain, CancellationToken ct) => new QueryResult<PublicCartDto>(
                remaining.Dequeue(), false, false, null, false));
    }

    // Spec: "Conflict during cart update" + "No duplicate lines after a conflict". The first
    // upsert after the visitor's mutation 409s (server xmin moved); the state refreshes the
    // server cart, re-applies the visitor's pending line on top, and the retried sync
    // succeeds. The visitor's line survives exactly once, server-only lines are kept, and
    // the retried payload is exactly the list the visitor now sees.
    [Fact]
    public async Task SyncCartWithServer_ConflictThenSuccess_KeepsVisitorLineOnce()
    {
        var existingProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(existingProduct); // successful sync establishes the cart identity
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var serverOnlyProduct = Guid.NewGuid();
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = serverOnlyProduct, ProductName = "ServerLine", Quantity = 1 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        var visitorProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(visitorProduct);

        // Merged local view: the server's current line plus the visitor's pending line and
        // the previously synced line — each product exactly once, no duplicates.
        Assert.Equal(3, _cart.Items.Count);
        Assert.Single(_cart.Items, i => i.ProductId == serverOnlyProduct);
        Assert.Single(_cart.Items, i => i.ProductId == existingProduct.Id);
        var visitorLine = _cart.Items.Single(i => i.ProductId == visitorProduct.Id);
        Assert.Equal(1, visitorLine.Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);

        // The retry went to the cart identity held before the conflict and carried exactly
        // the merged list; the identity afterwards comes from the retry response.
        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Equal(3, retryRequest.Items.Count);
        Assert.Single(retryRequest.Items, l => l.ProductId == serverOnlyProduct);
        Assert.Single(retryRequest.Items, l => l.ProductId == existingProduct.Id);
        Assert.Single(retryRequest.Items, l => l.ProductId == visitorProduct.Id);

        // Exactly one server refresh read resolved the conflict.
        _mockStorefrontService.Verify(
            s => s.GetCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // Spec: "Conflict persists after retry" + "No duplicate lines after a conflict". Both
    // the original and the retried upsert conflict; the cart adopts the server's current
    // state — read fresh after the second conflict — and the cart identity from that last
    // server response. The visitor's unsynced line is discarded, and each product appears
    // exactly once in both the cart and storage.
    [Fact]
    public async Task SyncCartWithServer_ConflictPersists_AdoptsServerState()
    {
        var existingProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(existingProduct);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var serverProduct = Guid.NewGuid();
        var adoptedProduct = Guid.NewGuid();
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = serverProduct, ProductName = "ServerLine", Quantity = 2 }
            ]
        };
        var adoptedCart = new PublicCartDto
        {
            Id = Guid.NewGuid(),
            Items =
            [
                new EcommerceCartItemDto { ProductId = serverProduct, ProductName = "ServerLine", Quantity = 5 },
                new EcommerceCartItemDto { ProductId = adoptedProduct, ProductName = "OtherWriter", Quantity = 1 }
            ]
        };

        EnqueueUpsertConflict();
        EnqueueUpsertConflict();
        SetupServerCartReads(refreshedCart, adoptedCart);
        InstallQueuedUpsertHandler();

        var visitorProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(visitorProduct);

        // Adopted wholesale: exactly the server's current lines, no residue of the
        // visitor's pending line or of the first-conflict merge, no duplicates.
        Assert.Equal(2, _cart.Items.Count);
        Assert.Equal(5, _cart.Items.Single(i => i.ProductId == serverProduct).Quantity);
        Assert.Equal(1, _cart.Items.Single(i => i.ProductId == adoptedProduct).Quantity);
        Assert.DoesNotContain(_cart.Items, i => i.ProductId == visitorProduct.Id);

        // Identity tracks the last server response (the adopted cart).
        Assert.Equal(adoptedCart.Id, _cart.CurrentCartId);

        await _cart.FlushPendingPersistAsync(); // debounced write lands (design D3)

        // Storage ends on the adopted snapshot.
        using var stored = System.Text.Json.JsonDocument.Parse(PayloadOf(_setItemWrites[^1]));
        var storedLines = stored.RootElement.GetProperty("Items").EnumerateArray().ToList();
        Assert.Equal(2, storedLines.Count);
        Assert.Equal(5m, storedLines.Single(l => l.GetProperty("ProductId").GetString() == serverProduct.ToString())
            .GetProperty("Quantity").GetDecimal());
        Assert.Single(storedLines, l => l.GetProperty("ProductId").GetString() == adoptedProduct.ToString());

        // Two reads: the conflict refresh, then the fresh adoption read after the retry.
        _mockStorefrontService.Verify(
            s => s.GetCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    // Task 4.2, spec: server sync preserved — a cart deleted elsewhere (e.g. checked out
    // from another tab) makes CreateOrUpdateCartAsync 404; the identity clears and the
    // core re-runs once, re-creating the cart with CartId=null. The visitor's lines stay
    // exactly once and the identity tracks the re-created cart.
    [Fact]
    public async Task SyncCartWithServer_CartDeletedElsewhere_RecreatesCart()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var recreatedCart = new PublicCartDto { Id = Guid.NewGuid() };
        EnqueueUpsertNotFound();
        EnqueueUpsertSuccess(recreatedCart);
        InstallQueuedUpsertHandler();

        var extraProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(extraProduct);

        Assert.Equal(recreatedCart.Id, _cart.CurrentCartId);
        Assert.Equal(2, _cart.Items.Count);
        Assert.Single(_cart.Items, i => i.ProductId == productId);
        Assert.Single(_cart.Items, i => i.ProductId == extraProduct.Id);

        // First attempt updated the (now deleted) cart; the re-create ran without identity.
        Assert.Equal(_serverCart.Id, _syncRequests[^2].CartId);
        Assert.Null(_syncRequests[^1].CartId);
    }

    // Task 3.1, spec: "Conflict during cart update" (absolute intent). The first upsert
    // after UpdateQuantity 409s; the refreshed server cart holds a different (stale)
    // quantity for the same product. Update is absolute: the retried payload must carry
    // the visitor's intended quantity exactly once — no additive re-apply, so no
    // server+local sum.
    [Fact]
    public async Task SyncCartWithServer_ConflictDuringUpdateQuantity_RetryCarriesIntendedQuantityOnce()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product); // successful sync establishes the cart identity
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        // The concurrent server writer set the SAME product to quantity 1.
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = productId, ProductName = product.Name, Quantity = 1 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        await _cart.UpdateQuantity(productId, 5);

        // Retry payload: the visitor's intended quantity 5, exactly once — not 6 (1+5).
        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Single(retryRequest.Items);
        Assert.Equal(productId, retryRequest.Items[0].ProductId);
        Assert.Equal(5m, retryRequest.Items[0].Quantity);

        // The visitor sees exactly what was sent.
        Assert.Single(_cart.Items);
        Assert.Equal(5, _cart.Items[0].Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);

        // Exactly one conflict-refresh read resolved the conflict.
        _mockStorefrontService.Verify(
            s => s.GetCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // Task 3.2, spec: "Conflict during cart update" (absolute intent). The first upsert
    // after RemoveItem 409s; the refreshed server cart still contains the removed line
    // (plus a server-only line). Remove is absolute: the removed line must NOT be
    // resurrected in the retried payload.
    [Fact]
    public async Task SyncCartWithServer_ConflictDuringRemoveItem_RetryDoesNotResurrectRemovedLine()
    {
        var removedProductId = Guid.NewGuid();
        var keptProductId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: removedProductId));
        await _cart.AddItem(MakeStorefrontProduct(id: keptProductId)); // establishes identity
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        // Concurrent server state still holds the removed line, plus its own line.
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = removedProductId, ProductName = "RemovedLine", Quantity = 3 },
                new EcommerceCartItemDto { ProductId = Guid.NewGuid(), ProductName = "ServerLine", Quantity = 1 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        await _cart.RemoveItem(removedProductId);

        // Retry payload: only the visitor's kept line — the removed line is not resurrected.
        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Single(retryRequest.Items);
        Assert.Equal(keptProductId, retryRequest.Items[0].ProductId);
        Assert.DoesNotContain(retryRequest.Items, l => l.ProductId == removedProductId);

        // Displayed cart matches the retried payload, and the identity tracks the retry.
        Assert.Single(_cart.Items);
        Assert.Equal(keptProductId, _cart.Items[0].ProductId);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }

    // Task 3.3, spec: "Conflict during add" with a concurrent server add of the SAME
    // product. Add re-applies only its own delta on top of the refreshed server cart:
    // server 1 + visitor delta 1 = 2 in the retried payload — never 3 (the old whole-line
    // additive merge double-counted). Other concurrent server-only lines survive.
    [Fact]
    public async Task SyncCartWithServer_ConflictDuringAdd_ConcurrentServerAddOfSameProduct_MergesDeltaOnce()
    {
        var visitorProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(visitorProduct); // successful sync establishes the cart identity
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var serverOnlyProduct = Guid.NewGuid();
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                // Another writer concurrently added the same product: quantity 1 on the server.
                new EcommerceCartItemDto { ProductId = visitorProduct.Id, ProductName = visitorProduct.Name, Quantity = 1 },
                new EcommerceCartItemDto { ProductId = serverOnlyProduct, ProductName = "ServerLine", Quantity = 2 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        // Visitor's second add (local line would show 2): delta is +1.
        await _cart.AddItem(visitorProduct);

        // Retry payload: 1 (server) + 1 (delta) = 2, not 3 (old additive merge would
        // re-apply the whole local line of 2 on top of the server's 1).
        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Equal(2, retryRequest.Items.Count);
        Assert.Equal(2m, retryRequest.Items.Single(l => l.ProductId == visitorProduct.Id).Quantity);
        Assert.Equal(2m, retryRequest.Items.Single(l => l.ProductId == serverOnlyProduct).Quantity);

        // Displayed cart matches the retried payload: the concurrent server-only line
        // survives and no product line is duplicated.
        Assert.Equal(2, _cart.Items.Count);
        Assert.Equal(2, _cart.Items.Single(i => i.ProductId == visitorProduct.Id).Quantity);
        Assert.Single(_cart.Items, i => i.ProductId == serverOnlyProduct);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }

    // Task 3.3, complementary case: the server snapshot lacks the added product, so the
    // visitor's line is appended exactly once in the retried payload.
    [Fact]
    public async Task SyncCartWithServer_ConflictDuringAdd_ServerLacksProduct_AppendsOnce()
    {
        var existingProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(existingProduct); // successful sync establishes the cart identity
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = existingProduct.Id, ProductName = existingProduct.Name, Quantity = 1 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        var newProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(newProduct);

        var retryRequest = _syncRequests[^1];
        Assert.Equal(2, retryRequest.Items.Count);
        Assert.Equal(1m, retryRequest.Items.Single(l => l.ProductId == newProduct.Id).Quantity);
        Assert.Single(retryRequest.Items, l => l.ProductId == newProduct.Id);

        Assert.Single(_cart.Items, i => i.ProductId == newProduct.Id);
        Assert.Equal(1, _cart.Items.Single(i => i.ProductId == newProduct.Id).Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }

    // Task 3.4, spec: "Conflict persists after retry" for an ABSOLUTE intent (update).
    // Both upserts 409; the cart adopts the server's fresh state wholesale, the identity
    // comes from the adopted cart response, and no further upsert runs after the retry.
    [Fact]
    public async Task SyncCartWithServer_SecondConflictDuringUpdate_AdoptsServerState()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var serverProduct = Guid.NewGuid();
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = serverProduct, ProductName = "ServerLine", Quantity = 1 }
            ]
        };
        var adoptedCart = new PublicCartDto
        {
            Id = Guid.NewGuid(),
            Items =
            [
                new EcommerceCartItemDto { ProductId = serverProduct, ProductName = "ServerLine", Quantity = 7 },
                new EcommerceCartItemDto { ProductId = productId, ProductName = product.Name, Quantity = 4 }
            ]
        };

        EnqueueUpsertConflict();
        EnqueueUpsertConflict();
        SetupServerCartReads(refreshedCart, adoptedCart);
        InstallQueuedUpsertHandler();

        await _cart.UpdateQuantity(productId, 5);

        // Adopted wholesale: exactly the server's fresh lines, no trace of the visitor's
        // quantity 5 as retried, each product exactly once.
        Assert.Equal(2, _cart.Items.Count);
        Assert.Equal(7, _cart.Items.Single(i => i.ProductId == serverProduct).Quantity);
        Assert.Equal(4, _cart.Items.Single(i => i.ProductId == productId).Quantity);

        // Identity tracks the adopted cart, and the mutation stopped after the retried
        // upsert: only the initial AddItem sync plus the two conflicted upserts ran,
        // no third attempt after adoption. (_syncRequests[0] is the setup AddItem.)
        Assert.Equal(adoptedCart.Id, _cart.CurrentCartId);
        Assert.Equal(3, _syncRequests.Count);
        Assert.Equal(_serverCart.Id, _syncRequests[1].CartId);
        Assert.Equal(_serverCart.Id, _syncRequests[2].CartId);

        // Two reads: the conflict refresh, then the fresh adoption read.
        _mockStorefrontService.Verify(
            s => s.GetCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    // Task (241 follow-up): pin the intent-LESS conflict path. The public
    // SyncCartWithServer() enters the sync core with CartMutationKind.None, so a 409
    // resolution must take the ABSOLUTE branch: the retried payload is exactly the local
    // list verbatim — local-only quantities as-is (no server+local sums) and the
    // local-only line kept — while server-only lines are dropped. None deliberately
    // adopts local state: a bare sync carries no mutation intent, so there is nothing to
    // re-apply additively.
    [Fact]
    public async Task SyncCartWithServer_ConflictDuringBareSync_AdoptsLocalStateVerbatim()
    {
        var localProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(localProduct); // successful sync establishes the cart identity
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        // The concurrent server writer added a line the local cart does not have.
        var serverOnlyProduct = Guid.NewGuid();
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = serverOnlyProduct, ProductName = "ServerLine", Quantity = 4 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        // Arm an intent-less sync under the coalescing contract (task-coalesce-
        // storefront-cart-sync-upserts-on-add): a bare sync only reaches the core when
        // the cart is unsynced, and the guest→customer token transition is exactly the
        // real production sequence that arms it WITHOUT a pending mutation (the catalog's
        // post-login resync). The local list is still exactly the one AddItem synced
        // above, so the null-intent path is exercised faithfully.
        _cart.SetCustomerToken("customer-token");
        await _cart.SyncCartWithServer();

        // Retry payload = the LOCAL list verbatim: the local-only line survives with its
        // quantity as-is, the server-only line is NOT merged in (absolute branch).
        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Single(retryRequest.Items);
        Assert.Equal(localProduct.Id, retryRequest.Items[0].ProductId);
        Assert.Equal(1m, retryRequest.Items[0].Quantity);
        Assert.DoesNotContain(retryRequest.Items, l => l.ProductId == serverOnlyProduct);

        // Displayed cart matches the retried payload.
        Assert.Single(_cart.Items);
        Assert.Equal(localProduct.Id, _cart.Items[0].ProductId);
        Assert.Equal(1, _cart.Items[0].Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }

    // Task (241 follow-up): pin Add-merge precedence for PRE-EXISTING modified lines.
    // During an AddItem conflict, the refreshed server snapshot holds a DIFFERENT
    // product that also exists locally with a DIFFERENT quantity (a prior UpdateQuantity
    // sync was lost). The merge keeps the SERVER quantity for that pre-existing line —
    // server lines are authoritative; only the delta product gets the delta.
    [Fact]
    public async Task SyncCartWithServer_ConflictDuringAdd_PreExistingModifiedLine_KeepsServerQuantity()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product); // establishes the cart identity
        // A prior local UpdateQuantity to 3 — its server sync succeeds in this mock, but
        // the scenario models that write being lost to the conflict, so the refreshed
        // server snapshot below deliberately carries a different quantity for it.
        await _cart.UpdateQuantity(productId, 3);
        Assert.Equal(3, _cart.Items.Single(i => i.ProductId == productId).Quantity);

        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                // Server truth: the pre-existing line at quantity 5 — NOT the local 3.
                new EcommerceCartItemDto { ProductId = productId, ProductName = product.Name, Quantity = 5 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        var newProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(newProduct); // conflicts; delta = +1 for newProduct only

        // Retry payload: the pre-existing line keeps the SERVER quantity 5 (not the
        // local 3, not 3+5); the delta product gets exactly its delta, appended once.
        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Equal(2, retryRequest.Items.Count);
        Assert.Equal(5m, retryRequest.Items.Single(l => l.ProductId == productId).Quantity);
        Assert.Equal(1m, retryRequest.Items.Single(l => l.ProductId == newProduct.Id).Quantity);

        // Displayed cart matches the retried payload.
        Assert.Equal(2, _cart.Items.Count);
        Assert.Equal(5, _cart.Items.Single(i => i.ProductId == productId).Quantity);
        Assert.Equal(1, _cart.Items.Single(i => i.ProductId == newProduct.Id).Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }

    // Spec: "Conflict merge accumulates fractions" — during an Add conflict on a weight
    // product, the refreshed server line (1.0) plus the local add delta (0.01) must merge
    // to exactly 1.01 in both the retried payload and the displayed cart.
    [Fact]
    public async Task SyncCartWithServer_ConflictDuringAdd_WeightProduct_MergesFractionalDelta()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, unitType: "Weight");
        await _cart.AddItem(product); // local 0.01; successful sync establishes the identity
        Assert.Equal(0.01m, _cart.Items.Single(i => i.ProductId == productId).Quantity);

        // Server truth moved on: the same weight product is now at quantity 1.0.
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = productId, ProductName = product.Name, Quantity = 1m }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        await _cart.AddItem(product); // conflicts; delta = +0.01 for the weight product

        // Merged line: server 1.0 + delta 0.01 = 1.01, exact decimals, no truncation.
        var retryRequest = _syncRequests[^1];
        Assert.Single(retryRequest.Items);
        Assert.Equal(1.01m, retryRequest.Items.Single(l => l.ProductId == productId).Quantity);
        Assert.Equal(1.01m, _cart.Items.Single(i => i.ProductId == productId).Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }

    // ── Empty-cart delete failure / retry (OpenSpec 241/F4, tasks 4.1–4.4) ──

    // Queued DeleteCartAsync outcomes, consumed per call in order — mirrors the
    // _upsertOutcomes seam above for the empty-cart delete path.
    private readonly Queue<Func<Guid, Task>> _deleteOutcomes = new();

    private void InstallQueuedDeleteHandler()
    {
        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns((Guid cartId, string? subdomain, CancellationToken ct) =>
                _deleteOutcomes.Dequeue()(cartId));
    }

    private void EnqueueDeleteSuccess() =>
        _deleteOutcomes.Enqueue(_ => Task.CompletedTask);

    private void EnqueueDeleteFailure(Exception ex) =>
        _deleteOutcomes.Enqueue(_ => Task.FromException(ex));

    // Shared arrangement for the failed-empty-cart-delete tests (tasks 4.1–4.4): arms the
    // queued delete handler with the given failure and clears the cart, leaving the
    // identity retained as the retry handle.
    private async Task ClearCartWithFailedDelete(Exception exception)
    {
        InstallQueuedDeleteHandler();
        EnqueueDeleteFailure(exception);
        await _cart.ClearCart(); // delete fails, identity retained
    }

    private static ApiException ServerError() => new(
        (int)System.Net.HttpStatusCode.InternalServerError,
        string.Empty,
        "DELETE /api/storefront/carts failed");

    // Task 4.1, spec: "Failed delete retains the server cart identity" — the gated
    // ClearCart must not let the failing delete escape, must keep the server cart
    // identity (the retry handle), and must leave the cart usable.
    [Fact]
    public async Task ClearCart_FailingDelete_DoesNotThrowAndRetainsIdentity()
    {
        await _cart.AddItem(MakeStorefrontProduct());
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        await ClearCartWithFailedDelete(new HttpRequestException("network down"));

        // No exception escapes the gated clear despite the failing delete.
        var exception = await Record.ExceptionAsync(() => _cart.ClearCart());
        Assert.Null(exception);

        // Identity retained as the retry handle; local cart is still usable (emptied).
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);
        Assert.Empty(_cart.Items);
    }

    // Task 4.2, spec: "Delete is retried on the next empty-cart sync" + "Identity is
    // released only after a confirmed delete outcome" — the next sync observing an empty
    // cart re-attempts the SAME delete; success clears the identity.
    [Fact]
    public async Task EmptyCartSync_AfterFailedDelete_RetriesSameIdAndClearsIdentityOnSuccess()
    {
        await _cart.AddItem(MakeStorefrontProduct());

        await ClearCartWithFailedDelete(new HttpRequestException("network down"));
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);
        EnqueueDeleteSuccess();

        await _cart.ClearCart(); // next empty-cart sync retries the delete

        // Both attempts used the SAME retained identity; success released it.
        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(_serverCart.Id, "test-store", It.IsAny<CancellationToken>()),
            Times.Exactly(2));
        Assert.Null(_cart.CurrentCartId);

        // The retry is logged as an expected Information (task 2.1), not a warning.
        _logger.Verify(
            l => l.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => state.ToString().Contains("Retrying pending server-cart delete")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    // Task 4.3, spec: "Identity is released only after a confirmed delete outcome" — a
    // 404 means the cart no longer exists server-side; the identity is released and no
    // further delete attempts run for that (dead) identity.
    [Fact]
    public async Task DeleteResponding404_ClearsIdentityAndStopsRetrying()
    {
        await _cart.AddItem(MakeStorefrontProduct());

        InstallQueuedDeleteHandler();

        await ClearCartWithFailedDelete(ServerError());
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        EnqueueDeleteFailure(NotFoundError());
        await _cart.ClearCart(); // 404: confirmed outcome, identity released

        Assert.Null(_cart.CurrentCartId);

        // A third empty-cart sync must NOT re-attempt the delete for the released id.
        await _cart.ClearCart();

        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    // Task 4.4, spec: "Adding after a failed delete reuses the same server cart" — the
    // upsert after a failed empty-cart delete carries the retained identity (no orphaned
    // new cart), and the pending-delete flag no longer fires a spurious retry while the
    // cart is active again.
    [Fact]
    public async Task AddItem_AfterFailedDelete_UpsertsSameServerCartAndNoSpuriousDelete()
    {
        await _cart.AddItem(MakeStorefrontProduct());

        await ClearCartWithFailedDelete(new HttpRequestException("network down"));

        var syncRequestsBefore = _syncRequests.Count;
        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));

        // The add upserted the SAME server cart by its retained identity.
        var upsertRequest = _syncRequests[syncRequestsBefore];
        Assert.Equal(_serverCart.Id, upsertRequest.CartId);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);
        Assert.Single(_cart.Items);

        // Cart is active again (non-empty) after the add's successful upsert — and
        // coalesced (task-coalesce-storefront-cart-sync-upserts-on-add): a bare sync of
        // the just-synced cart is now a no-op, so no further server call and no delete
        // attempt either.
        var syncRequestsBeforeBareSync = _syncRequests.Count;
        await _cart.SyncCartWithServer();

        // The bare sync added nothing: the add's upsert was the only post-failure
        // request, still against the same cart id.
        Assert.Equal(syncRequestsBeforeBareSync, _syncRequests.Count);
        Assert.All(_syncRequests.Skip(syncRequestsBefore), r => Assert.Equal(_serverCart.Id, r.CartId));

        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // ── Server-cart mapping: unit type from the DTO (issue #282, tasks 3.1–3.2) ──

    // Arrangement shared by the server-cart unit-type tests: an identity is established,
    // the next Add conflicts, and the refreshed server cart serves the given lines —
    // so MapServerCartItems maps the refreshed snapshot's lines.
    private void ArrangeConflictServingServerCart(PublicCartDto refreshedCart)
    {
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();
    }

    // Task 3.2, spec: "Weight line restored from the server" — a server cart line whose
    // DTO carries UnitType "Weight" (even with the product absent from the client's
    // catalog: no storefront product setup) restores with UnitType Weight: quantity 1.5
    // preserved exactly, formatted as "1.5 kg" (never "×2"), and the line snaps by the
    // canonical weight grid (0.01).
    [Fact]
    public async Task ConflictResolution_ServerWeightLine_UsesDtoUnitType_KeepsWeightUnitType()
    {
        var weightProductId = Guid.NewGuid(); // absent from the storefront catalog

        // Identity via an ordinary (unit) product; its line is absent from the refreshed
        // server cart, whose only line is the weight product not present locally.
        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));

        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto
                {
                    ProductId = weightProductId,
                    ProductName = "Tomatoes",
                    UnitPrice = 10m,
                    TaxRate = 0.21m,
                    Quantity = 1.5m,
                    UnitType = CartItem.UnitTypeWeight
                }
            ]
        };
        ArrangeConflictServingServerCart(refreshedCart);

        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid())); // conflicts

        var weightLine = _cart.Items.Single(i => i.ProductId == weightProductId);
        Assert.Equal(CartItem.UnitTypeWeight, weightLine.UnitType);
        Assert.Equal(1.5m, weightLine.Quantity);
        Assert.Equal("1.5 kg", Formatting.FormatQuantity(weightLine.Quantity, weightLine.UnitType));
        Assert.Equal(0.01m, CartItem.QuantityGridFor(weightLine.UnitType));
    }

    // Task 3.2, spec: a server line whose DTO carries UnitType "Unit" restores with
    // UnitType Unit and renders as "×N".
    [Fact]
    public async Task ConflictResolution_ServerUnitLine_UsesDtoUnitType_RendersTimesN()
    {
        var unitProductId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));

        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto
                {
                    ProductId = unitProductId,
                    ProductName = "Canned Beans",
                    Quantity = 3,
                    UnitType = CartItem.UnitTypeUnit
                }
            ]
        };
        ArrangeConflictServingServerCart(refreshedCart);

        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid())); // conflicts

        var line = _cart.Items.Single(i => i.ProductId == unitProductId);
        Assert.Equal(CartItem.UnitTypeUnit, line.UnitType);
        Assert.Equal(3, line.Quantity);
        Assert.Equal("3", Formatting.FormatQuantity(line.Quantity, line.UnitType));
    }

    // ── Storage key includes subdomain ─────────────────────────────

    [Fact]
    public async Task StorageKey_IncludesSubdomain()
    {
        await _cart.AddItem(MakeStorefrontProduct());
        await _cart.FlushPendingPersistAsync(); // debounced write lands (design D3)

        _module.Verify(
            m => m.InvokeAsync<IJSVoidResult>(
                "setItem",
                It.Is<object?[]?>(args =>
                    args != null && args.Any(a => a != null && a.ToString() != null && a.ToString()!.Contains("storefront_cart_test-store")))),
            Times.AtLeastOnce);
    }

    // ── Per-line sync error surface (OpenSpec add-storefront-cart-line-remove-and-sync-errors, group 1) ──

    private void EnqueueUpsertFailure(Exception ex) =>
        _upsertOutcomes.Enqueue(Task.FromException<PublicCartDto>(ex));

    private static ApiException StockRejectionError() => new(
        (int)System.Net.HttpStatusCode.BadRequest,
        """{"title":"Bad Request","status":400,"code":"insufficient-stock","availableQuantity":2}""",
        "Bad Request");

    // Task 3.2: the server-reported availableQuantity (structured ProblemDetails
    // extension) wins over the locally captured line.Stock.
    private static ApiException StockRejectionProblemDetailsError(decimal availableQuantity) => new(
        (int)System.Net.HttpStatusCode.BadRequest,
        $$"""{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"One or more validation errors occurred.","status":400,"code":"insufficient-stock","availableQuantity":{{availableQuantity.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}""",
        "Bad Request");

    [Fact]
    public async Task SyncFailure_StructuredInsufficientStockCode_ClassifiesByCodeAndPrefersServerQuantity()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionProblemDetailsError(availableQuantity: 2));

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("insufficient-stock", error.Code);
        Assert.Equal(2, error.ServerQuantity); // server-reported, not local stock (5)
        Assert.Contains("2", error.DisplayMessage);
    }

    // Classification is code-only: a coded rejection without the server quantity
    // extension still classifies as insufficient-stock, but no quantity is
    // inferred locally — ServerQuantity stays null and no adjust action applies.
    [Fact]
    public async Task SyncFailure_StructuredCodeWithoutServerQuantity_ClassifiesWithoutLocalQuantity()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        var ex = new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            """{"title":"One or more validation errors occurred.","status":400,"code":"insufficient-stock"}""",
            "Bad Request");
        EnqueueUpsertFailure(ex);

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("insufficient-stock", error.Code);
        Assert.Null(error.ServerQuantity);
    }

    [Fact]
    public async Task SyncFailure_StructuredCodeWithZeroServerQuantity_DoesNotFallBackToLocalStock()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        var ex = new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            $$"""{"title":"Bad Request","status":400,"code":"insufficient-stock","availableQuantity":0}""",
            "Bad Request");
        EnqueueUpsertFailure(ex);

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("insufficient-stock", error.Code);
        Assert.Null(error.ServerQuantity); // server said 0: no stale local fallback, no adjust action
        Assert.DoesNotContain("5", error.DisplayMessage);
    }

    // task-issue-33: a coded rejection that names its offending line via the productId
    // extension — the shape CartService emits for insufficient-stock (with
    // availableQuantity) and quantity-too-large (with requestedQuantity/maxQuantity).
    private static ApiException CodedRejectionForProduct(
        string code,
        Guid productId,
        decimal? availableQuantity = null,
        decimal? requestedQuantity = null)
    {
        var extensions = new Dictionary<string, object?>
        {
            ["type"] = "https://tools.ietf.org/html/rfc9110#section-15.5.1",
            ["title"] = "One or more validation errors occurred.",
            ["status"] = 400,
            ["code"] = code,
            ["productId"] = productId.ToString()
        };
        if (availableQuantity.HasValue)
            extensions["availableQuantity"] = availableQuantity.Value;
        if (requestedQuantity.HasValue)
            extensions["requestedQuantity"] = requestedQuantity.Value;

        return new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            JsonSerializer.Serialize(extensions),
            "Bad Request");
    }

    // task-issue-33: the upsert carries the WHOLE cart, so the server may reject a line
    // other than the one this mutation touched (e.g. a stale localStorage line whose
    // stock shrank while the buyer edits a different, in-stock product). The rejection's
    // productId extension names the offending line: the banner (and its recovery
    // actions) must attach THERE, not blanket-blame the mutated line.
    [Fact]
    public async Task SyncFailure_RejectionNamesDifferentProduct_AttachesToRejectedLine()
    {
        var staleProductId = Guid.NewGuid();
        var editedProductId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: staleProductId, stock: 1));
        await _cart.AddItem(MakeStorefrontProduct(id: editedProductId, stock: 10));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(CodedRejectionForProduct(
            "insufficient-stock", staleProductId, availableQuantity: 1, requestedQuantity: 40));

        await _cart.UpdateQuantity(editedProductId, 2);

        Assert.Single(_cart.LineErrors, e => e.Key == staleProductId);
        Assert.False(_cart.LineErrors.ContainsKey(editedProductId));
        var error = _cart.LineErrors[staleProductId];
        Assert.Equal("insufficient-stock", error.Code);
        Assert.Equal(1, error.ServerQuantity);
    }

    // Same attribution rule for the other productId emitter: quantity-too-large.
    [Fact]
    public async Task SyncFailure_QuantityTooLargeNamesDifferentProduct_AttachesToRejectedLine()
    {
        var staleProductId = Guid.NewGuid();
        var editedProductId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: staleProductId, stock: 10));
        await _cart.AddItem(MakeStorefrontProduct(id: editedProductId, stock: 10));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(CodedRejectionForProduct(
            "quantity-too-large", staleProductId, requestedQuantity: 99999));

        await _cart.UpdateQuantity(editedProductId, 2);

        Assert.Single(_cart.LineErrors, e => e.Key == staleProductId);
        Assert.False(_cart.LineErrors.ContainsKey(editedProductId));
        var error = _cart.LineErrors[staleProductId];
        Assert.Equal("quantity-too-large", error.Code);
        Assert.Null(error.ServerQuantity); // cap rejections offer no adjust-to-stock action
    }

    // task-issue-33: requestedQuantity upgrades the insufficient-stock copy from a bare
    // remaining count to "you asked for X, only Y remain".
    [Fact]
    public async Task SyncFailure_InsufficientStockMessage_IncludesRequestedQuantity()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(CodedRejectionForProduct(
            "insufficient-stock", productId, availableQuantity: 2, requestedQuantity: 5));

        await _cart.UpdateQuantity(productId, 5);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal(2, error.ServerQuantity);
        Assert.Contains("pediste 5", error.DisplayMessage);
        Assert.Contains("quedan 2", error.DisplayMessage);
    }

    // Without the requestedQuantity extension the copy stays the bare remaining count.
    [Fact]
    public async Task SyncFailure_InsufficientStockWithoutRequestedQuantity_KeepsBareRemainingCopy()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionProblemDetailsError(availableQuantity: 2));

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Contains("solo quedan 2", error.DisplayMessage);
        Assert.DoesNotContain("pediste", error.DisplayMessage);
    }

    // Fallback: a rejection naming a product that is NOT in the local cart (degenerate
    // server/proxy case) attributes to the pending mutation's line, and the metadata
    // handling stays as before the server-named attribution existed.
    [Fact]
    public async Task SyncFailure_RejectionNamesUnknownProduct_FallsBackToPendingLine()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(CodedRejectionForProduct(
            "insufficient-stock", Guid.NewGuid(), availableQuantity: 2, requestedQuantity: 5));

        await _cart.UpdateQuantity(productId, 3);

        Assert.Single(_cart.LineErrors, e => e.Key == productId);
        Assert.Equal("insufficient-stock", _cart.LineErrors[productId].Code);
    }

    // Fallback: a mistyped (non-GUID) productId extension must not throw or misattach —
    // the pending mutation's line takes over, same as a missing extension.
    [Fact]
    public async Task SyncFailure_RejectionWithMalformedProductId_FallsBackToPendingLine()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            """{"title":"Bad Request","status":400,"code":"insufficient-stock","productId":"not-a-guid","availableQuantity":2}""",
            "Bad Request"));

        await _cart.UpdateQuantity(productId, 3);

        Assert.Single(_cart.LineErrors, e => e.Key == productId);
        Assert.Equal("insufficient-stock", _cart.LineErrors[productId].Code);
        Assert.Equal(2, _cart.LineErrors[productId].ServerQuantity);
    }

    // Production shape: the API writes the validation description as a bare-string
    // body, so ApiException.Message collapses to the HTTP reason phrase and only
    // ResponseBody carries "Insufficient stock".
    // Classification relies solely on the structured code: an uncoded error whose
    // message text merely contains "Insufficient stock" must NOT be classified as
    // insufficient-stock — it falls through to the generic sync-failed handling.
    [Fact]
    public async Task SyncFailure_UncodedStockTextInMessage_ClassifiesAsGeneric()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            "Insufficient stock for Test Product.",
            "Insufficient stock for Test Product."));

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("cart-sync-failed", error.Code);
        Assert.Null(error.ServerQuantity);
        Assert.Contains("No se pudo guardar el carrito", error.DisplayMessage);
    }

    // Issue #50: an UNCODED ProblemDetails rejection carries the server's validation
    // explanation in "detail" (e.g. "multiples of 0.5 only"). It must be surfaced
    // verbatim in the per-line error instead of the bare generic banner. Classification
    // stays code-based: the message content never influences the error code.
    [Fact]
    public async Task SyncFailure_UncodedProblemDetailsWithDetail_ShowsServerDetail()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"Bad Request","status":400,"detail":"Invalid quantity for Tomatoes: multiples of 0.5 only."}""",
            "Bad Request"));

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("cart-sync-failed", error.Code);
        Assert.Null(error.ServerQuantity);
        Assert.Contains("multiples of 0.5 only", error.DisplayMessage);
    }

    // Issue #50: an uncoded ProblemDetails rejection with an empty/blank "detail" has
    // nothing useful to surface — the generic message applies unchanged.
    [Fact]
    public async Task SyncFailure_UncodedProblemDetailsWithEmptyDetail_ShowsGenericMessage()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"Bad Request","status":400,"detail":"   "}""",
            "Bad Request"));

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("cart-sync-failed", error.Code);
        Assert.Equal("No se pudo guardar el carrito. Vuelve a intentarlo.", error.DisplayMessage);
    }

    // Issue #50: a CODED rejection keeps its dedicated Spanish message — the server
    // detail must never override the curated, code-based copy (e.g. insufficient-stock).
    [Fact]
    public async Task SyncFailure_CodedError_KeepsDedicatedMessage_IgnoringServerDetail()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"Bad Request","status":400,"code":"insufficient-stock","availableQuantity":2,"detail":"Raw english detail."}""",
            "Bad Request"));

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("insufficient-stock", error.Code);
        Assert.DoesNotContain("Raw english detail", error.DisplayMessage);
        Assert.Contains("suficiente stock", error.DisplayMessage);
    }

    // Spec: "Server sync rejections surface as per-line feedback" — a non-409 rejection
    // of a line mutation populates the error map for the affected line only, while the
    // pre-existing LogWarning observability (cart-persistence-error-observability) stays.
    [Fact]
    public async Task SyncFailure_Non409_PopulatesLineErrorForAffectedLine()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product); // successful sync establishes the cart identity
        Assert.Empty(_cart.LineErrors);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionError());

        await _cart.UpdateQuantity(productId, 3);

        Assert.Single(_cart.LineErrors);
        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("insufficient-stock", error.Code);
        Assert.False(string.IsNullOrWhiteSpace(error.DisplayMessage));

        // The swallowed-failure LogWarning is kept — only UI state was added on top.
        _logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => true),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    // Spec: sync errors clear on a successful sync — updating the quantity again and
    // having the upsert succeed removes the stale error entry.
    [Fact]
    public async Task SyncFailure_SuccessfulSyncAfterwards_ClearsLineError()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionError());
        await _cart.UpdateQuantity(productId, 3);
        Assert.Single(_cart.LineErrors, e => e.Key == productId);

        EnqueueUpsertSuccess(new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.UpdateQuantity(productId, 2);

        Assert.Empty(_cart.LineErrors);
    }

    // Spec: "Adjust to available stock" — the recovery action applies the server-known
    // quantity (reported in the ProblemDetails availableQuantity extension), clears
    // the error, and synchronizes the cart.
    [Fact]
    public async Task ApplyServerQuantity_AppliesKnownQuantityAndClearsError()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionError());
        await _cart.UpdateQuantity(productId, 3);
        Assert.Single(_cart.LineErrors, e => e.Key == productId);

        EnqueueUpsertSuccess(new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.ApplyServerQuantity(productId);

        Assert.Empty(_cart.LineErrors);
        Assert.Equal(2m, _cart.Items.Single(i => i.ProductId == productId).Quantity);

        // The adjusted quantity was sent to the server.
        var retryRequest = _syncRequests[^1];
        Assert.Equal(2m, retryRequest.Items.Single(l => l.ProductId == productId).Quantity);
    }

    // Spec: "Remove affected line" — removing the errored line clears its error entry;
    // the error never outlives the line.
    [Fact]
    public async Task RemoveItem_WithLineError_ClearsErrorEntry()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionError());
        await _cart.UpdateQuantity(productId, 3);
        Assert.Single(_cart.LineErrors, e => e.Key == productId);

        EnqueueUpsertSuccess(new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.RemoveItem(productId);

        Assert.Empty(_cart.LineErrors);
        Assert.DoesNotContain(_cart.Items, i => i.ProductId == productId);
    }

    // Spec: "Generic sync failure" — a non-409 sync failure with no attributable pending
    // line (a bare sync here) surfaces as a cart-level error, not a per-line one.
    [Fact]
    public async Task SyncFailure_WithoutApplicableProduct_SetsCartLevelError()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));
        Assert.Null(_cart.CartError);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionError());

        // Arm the intent-less sync (coalescing): the guest→customer token transition
        // makes the cart unsynced without any pending mutation, like the catalog's
        // post-login resync — so the bare sync below really reaches the server and
        // its failure has no applicable line.
        _cart.SetCustomerToken("customer-token");

        await _cart.SyncCartWithServer();

        Assert.Empty(_cart.LineErrors);
        Assert.NotNull(_cart.CartError);
        Assert.Equal("cart-sync-failed", _cart.CartError!.Code);
        Assert.Equal("No pudimos guardar tu carrito. Inténtalo de nuevo.", _cart.CartError.DisplayMessage);
    }

    // Spec: "Generic sync failure" — a successful retry clears the cart-level error.
    [Fact]
    public async Task SyncFailure_SuccessfulRetry_ClearsCartLevelError()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionError());
        // Arm the intent-less sync (coalescing): the guest→customer token transition
        // (post-login resync sequence) makes the bare sync real.
        _cart.SetCustomerToken("customer-token");
        await _cart.SyncCartWithServer();
        Assert.NotNull(_cart.CartError);

        EnqueueUpsertSuccess(new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.SyncCartWithServer();

        Assert.Null(_cart.CartError);
    }

    // Spec: "Generic sync failure" — an empty-cart delete failure with no line to
    // attribute also surfaces at cart level, and a successful retry clears it.
    [Fact]
    public async Task EmptyCartDeleteFailure_SetsCartLevelError_SuccessfulRetryClears()
    {
        var productId = Guid.NewGuid();
        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("network down"));
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));
        await _cart.RemoveItem(productId); // empty cart; the delete fails with no line to attribute
        Assert.NotNull(_cart.CartError);
        Assert.Equal("cart-sync-failed", _cart.CartError!.Code);

        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        await _cart.SyncCartWithServer();
        Assert.Null(_cart.CartError);
    }

    // ── CartPolicy 429 + Retry-After (issue #45) ──

    private static ApiException RateLimitError(string? retryAfter) => new(
        (int)System.Net.HttpStatusCode.TooManyRequests,
        """{"title":"Too Many Requests","status":429}""",
        "Too Many Requests")
    {
        RetryAfter = retryAfter
    };

    // Spec (issue #45): a 429 carrying Retry-After surfaces a CLEAR paced-retry message
    // at cart level (not the generic sync-failed one), arms the backoff window, and a
    // sync attempt inside the window performs NO server call.
    [Fact]
    public async Task SyncFailure_429WithRetryAfter_ShowsPacedMessageAndSuppressesSyncUntilWindowPasses()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));
        Assert.Null(_cart.CartError);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(RateLimitError("60"));
        await _cart.UpdateQuantity(productId, 3);

        Assert.NotNull(_cart.CartError);
        Assert.Equal("cart-rate-limited", _cart.CartError!.Code);
        Assert.Contains("60", _cart.CartError.DisplayMessage);
        Assert.DoesNotContain("No se pudo guardar el carrito", _cart.CartError.DisplayMessage);
        Assert.Equal(_fakeTime.GetUtcNow() + TimeSpan.FromSeconds(60), _cart.RateLimitedUntil);

        // Inside the window: the mutation stays local and NO server call is made.
        _mockStorefrontService.Invocations.Clear();
        await _cart.UpdateQuantity(productId, 4);
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Equal(4m, _cart.Items.Single(i => i.ProductId == productId).Quantity);
        Assert.NotNull(_cart.CartError); // the rate-limit error survives until a real sync succeeds

        // After the window: the next mutation syncs and success clears the error.
        _fakeTime.Advance(TimeSpan.FromSeconds(60));
        EnqueueUpsertSuccess(new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.UpdateQuantity(productId, 2);
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Null(_cart.CartError);
        Assert.Null(_cart.RateLimitedUntil);
    }

    // Spec (issue #45): a 429 on the empty-cart delete path also honors Retry-After —
    // the retained-identity delete retry is suppressed inside the window and fires after it.
    [Fact]
    public async Task EmptyCartDelete_429WithRetryAfter_SuppressesDeleteRetryUntilWindowPasses()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(RateLimitError("30"));
        await _cart.RemoveItem(productId); // empty cart; the delete hits the 429

        Assert.NotNull(_cart.CartError);
        Assert.Equal("cart-rate-limited", _cart.CartError!.Code);
        Assert.Contains("30", _cart.CartError.DisplayMessage);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId); // retry handle retained

        // Inside the window: the retry is suppressed entirely.
        _mockStorefrontService.Invocations.Clear();
        await _cart.SyncCartWithServer();
        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);

        // After the window: the pending delete retries against the SAME identity.
        _fakeTime.Advance(TimeSpan.FromSeconds(30));
        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        await _cart.SyncCartWithServer();
        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(_serverCart.Id, "test-store", It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Null(_cart.CurrentCartId);
        Assert.Null(_cart.CartError);
    }

    // Spec (task-back-off-client-cart-delete-on-429): the empty-cart delete also honors
    // the HTTP-date form of Retry-After (the limiter may emit either wire form) — the
    // window arms to retryAt - now, the paced message surfaces, the retained-identity
    // retry is suppressed inside the window and fires against the SAME cart after it.
    [Fact]
    public async Task EmptyCartDelete_429WithHttpDateRetryAfter_ArmsWindowAndSuppressesDeleteRetryUntilDate()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        // Align to whole seconds: the RFC1123 ("R") wire form has one-second granularity.
        var retryAt = _fakeTime.GetUtcNow().AddSeconds(90);
        retryAt = retryAt.AddTicks(-(retryAt.Ticks % TimeSpan.TicksPerSecond));

        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(RateLimitError(retryAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
        await _cart.RemoveItem(productId); // empty cart; the delete hits the 429 HTTP-date

        Assert.NotNull(_cart.CartError);
        Assert.Equal("cart-rate-limited", _cart.CartError!.Code);
        Assert.Contains("90", _cart.CartError.DisplayMessage);
        Assert.Equal(retryAt, _cart.RateLimitedUntil); // window = retryAt - now
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId); // retry handle retained

        // Inside the window: the retry is suppressed entirely.
        _mockStorefrontService.Invocations.Clear();
        await _cart.SyncCartWithServer();
        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);

        // After the window: the pending delete retries against the SAME identity.
        _fakeTime.Advance(TimeSpan.FromSeconds(90));
        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        await _cart.SyncCartWithServer();
        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(_serverCart.Id, "test-store", It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Null(_cart.CurrentCartId);
        Assert.Null(_cart.CartError);
        Assert.Null(_cart.RateLimitedUntil);
    }

    // Spec (task-back-off-client-cart-delete-on-429): a 429 on the empty-cart delete
    // WITHOUT a usable Retry-After never arms the backoff window — it keeps the generic
    // pending-delete path (cart-level sync-failed error, retained identity), and the very
    // next sync retries the delete ungated.
    [Fact]
    public async Task EmptyCartDelete_429WithoutRetryAfter_KeepsGenericPendingDeletePath()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(RateLimitError(retryAfter: null));
        await _cart.RemoveItem(productId); // empty cart; the delete hits a 429 with no header

        Assert.NotNull(_cart.CartError);
        Assert.Equal("cart-sync-failed", _cart.CartError!.Code); // generic, not the paced one
        Assert.Null(_cart.RateLimitedUntil); // no window armed
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId); // retry handle retained

        // No window armed: the very next sync retries the delete immediately.
        _mockStorefrontService.Invocations.Clear();
        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        await _cart.SyncCartWithServer();
        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(_serverCart.Id, "test-store", It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Null(_cart.CurrentCartId);
        Assert.Null(_cart.CartError);
    }

    // Spec (task-intercept-429-in-cart-conflict-retry-path): a 429 on the CONFLICT-RETRY
    // upsert (conflict → refresh → retry hits the CartPolicy limiter with Retry-After)
    // routes through the same gate as the ordinary upsert path: the backoff window arms,
    // the paced-retry message surfaces, no server call happens inside the window, and the
    // merged conflict payload survives so the next post-window mutation retries it.
    [Fact]
    public async Task ConflictRetry_429WithRetryAfter_ArmsWindowAndRetainsMergedPayload()
    {
        var existingProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(existingProduct); // successful sync establishes the cart identity
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var serverOnlyProduct = Guid.NewGuid();
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = serverOnlyProduct, ProductName = "ServerLine", Quantity = 1 }
            ]
        };

        EnqueueUpsertConflict();
        EnqueueUpsertFailure(RateLimitError("45"));
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        var visitorProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(visitorProduct);

        // The conflict resolved locally (merge applied) but the retry was rate-limited:
        // the merged payload is the visible cart, and the gate is armed with the message.
        Assert.Equal(3, _cart.Items.Count);
        Assert.Single(_cart.Items, i => i.ProductId == serverOnlyProduct);
        Assert.Single(_cart.Items, i => i.ProductId == visitorProduct.Id);
        Assert.NotNull(_cart.CartError);
        Assert.Equal("cart-rate-limited", _cart.CartError!.Code);
        Assert.Contains("45", _cart.CartError.DisplayMessage);
        Assert.Equal(_fakeTime.GetUtcNow() + TimeSpan.FromSeconds(45), _cart.RateLimitedUntil);
        // Identity retained: the retried payload still targets the pre-conflict cart.
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        // Inside the window: a further mutation makes NO server call and keeps the merge.
        _mockStorefrontService.Invocations.Clear();
        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Equal(4, _cart.Items.Count);
        Assert.NotNull(_cart.CartError); // the rate-limit error survives until a real sync succeeds

        // After the window: the next mutation retries the merged payload and succeeds.
        _fakeTime.Advance(TimeSpan.FromSeconds(45));
        EnqueueUpsertSuccess(new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.SyncCartWithServer();
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        var retryRequest = _syncRequests[^1];
        Assert.Equal(4, retryRequest.Items.Count);
        Assert.Single(retryRequest.Items, l => l.ProductId == serverOnlyProduct);
        Assert.Single(retryRequest.Items, l => l.ProductId == visitorProduct.Id);
        Assert.Null(_cart.CartError);
        Assert.Null(_cart.RateLimitedUntil);
    }

    // Spec (issue #45): a 429 WITHOUT Retry-After keeps the existing generic path —
    // per-line generic error for an attributed mutation, no backoff window armed.
    [Fact]
    public async Task SyncFailure_429WithoutRetryAfter_KeepsExistingGenericPath()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(RateLimitError(retryAfter: null));
        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("cart-sync-failed", error.Code);
        Assert.Null(_cart.RateLimitedUntil);
        Assert.Null(_cart.CartError);

        // No window armed: the very next sync goes straight back to the server.
        EnqueueUpsertSuccess(new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.UpdateQuantity(productId, 2);
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
        Assert.Empty(_cart.LineErrors);
    }

    // ── Pending-undo snapshot and restore (OpenSpec add-storefront-cart-line-remove-undo, group 1) ──

    // Task 1.2, spec: "Undo offered after delete-button removal" — removing a line via
    // RemoveItem captures the removed line (product, name, quantity, unit, price/tax)
    // as the pending-undo snapshot and fires the undo lifecycle notification.
    [Fact]
    public async Task RemoveItem_DeleteButtonPath_CapturesUndoSnapshotAndNotifies()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);

        var notifications = 0;
        _cart.OnPendingUndoChanged += () => notifications++;

        await _cart.RemoveItem(productId);

        var snapshot = _cart.PendingUndo;
        Assert.NotNull(snapshot);
        Assert.Equal(productId, snapshot!.ProductId);
        Assert.Equal(product.Name, snapshot.ProductName);
        Assert.Equal(1, snapshot.Quantity);
        Assert.Equal(CartItem.UnitTypeUnit, snapshot.UnitType);
        Assert.Equal(product.Price, snapshot.UnitPrice);
        Assert.Equal(product.TaxRate, snapshot.TaxRate);
        Assert.Equal(1, notifications);
    }

    // Task 1.2, spec: "Undo offered after quantity-to-zero removal" — the quantity→0
    // path delegates to the same removal core, so it produces the identical undo offer.
    [Fact]
    public async Task UpdateQuantity_Zero_CapturesUndoSnapshot()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);
        await _cart.UpdateQuantity(productId, 3);

        await _cart.UpdateQuantity(productId, 0);

        var snapshot = _cart.PendingUndo;
        Assert.NotNull(snapshot);
        Assert.Equal(productId, snapshot!.ProductId);
        Assert.Equal(3, snapshot.Quantity);
    }

    // Design D4: "a newer removal replaces the snapshot" — removing a second line while
    // an offer is pending replaces it (no multi-level stack).
    [Fact]
    public async Task RemoveItem_SecondRemoval_ReplacesSnapshotWithNewestLine()
    {
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: firstId));
        await _cart.AddItem(MakeStorefrontProduct(id: secondId));

        await _cart.RemoveItem(firstId);
        await _cart.RemoveItem(secondId);

        var snapshot = _cart.PendingUndo;
        Assert.NotNull(snapshot);
        Assert.Equal(secondId, snapshot!.ProductId);
    }

    // task-issue-28: the expiry timer's dismissal is a compare-and-clear — dismissing
    // a captured (stale) offer must not discard the newer offer that replaced it,
    // while dismissing the CURRENT offer still clears it. Reference identity, not
    // record value equality: two removals create distinct offer instances.
    [Fact]
    public async Task DismissPendingUndo_GatedOverload_ClearsOnlyTheExpectedOffer()
    {
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: firstId));
        await _cart.AddItem(MakeStorefrontProduct(id: secondId));

        await _cart.RemoveItem(firstId);
        var staleOffer = _cart.PendingUndo;
        await _cart.RemoveItem(secondId);
        var currentOffer = _cart.PendingUndo;

        Assert.NotNull(staleOffer);
        Assert.NotNull(currentOffer);
        Assert.NotSame(staleOffer, currentOffer);

        // The stale timer expiry fires after the replacement: the newer offer survives.
        _cart.DismissPendingUndo(staleOffer);
        Assert.Same(currentOffer, _cart.PendingUndo);

        // Dismissing the offer the caller actually captured clears it.
        _cart.DismissPendingUndo(currentOffer);
        Assert.Null(_cart.PendingUndo);
    }

    // Task 1.3, spec: "Successful restore" — undo re-adds the line with the snapshot's
    // quantity and unit (the catalog lookup fails/off-catalog here, so snapshot values
    // are authoritative), clears the offer, and syncs through the normal pipeline.
    [Fact]
    public async Task UndoRemoveAsync_RestoresPreviousQuantityAndUnit_AndClearsOffer()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, unitType: "Weight");
        await _cart.AddItem(product, 1.5m);
        await _cart.RemoveItem(productId);
        Assert.NotNull(_cart.PendingUndo);

        await _cart.UndoRemoveAsync();

        var line = _cart.Items.Single(i => i.ProductId == productId);
        Assert.Equal(1.5m, line.Quantity);
        Assert.Equal(CartItem.UnitTypeWeight, line.UnitType);
        Assert.Null(_cart.PendingUndo);

        // The restore went through the server-sync pipeline carrying the restored line.
        var lastRequest = _syncRequests[^1];
        Assert.Single(lastRequest.Items);
        Assert.Equal(productId, lastRequest.Items[0].ProductId);
        Assert.Equal(1.5m, lastRequest.Items[0].Quantity);

        // Restore IS acting on the offer: the lifecycle notification fired (cleared).
        // (Covered implicitly by PendingUndo being null after a non-null before.)
    }

    // Design risk mitigation: the snapshot's price may be stale — when the catalog still
    // resolves the product, the restored line re-prices from it while keeping the
    // snapshot's quantity and unit.
    [Fact]
    public async Task UndoRemoveAsync_CatalogResolvesProduct_RestoresWithFreshPriceAndStock()
    {
        var productId = Guid.NewGuid();
        var removed = MakeStorefrontProduct(id: productId, price: 10m, taxRate: 0.21m, stock: 100);
        await _cart.AddItem(removed, 2);
        await _cart.RemoveItem(productId);

        // The product repriced since the removal.
        _mockStorefrontService
            .Setup(s => s.GetStorefrontProductAsync(productId, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StorefrontProductDto>(
                MakeStorefrontProduct(id: productId, price: 12m, taxRate: 0.10m, stock: 50), false, false, null, false));

        await _cart.UndoRemoveAsync();

        var line = _cart.Items.Single(i => i.ProductId == productId);
        Assert.Equal(2, line.Quantity); // snapshot quantity kept
        Assert.Equal(12m, line.UnitPrice); // fresh price
        Assert.Equal(0.10m, line.TaxRate); // fresh tax
        Assert.Equal(50, line.Stock); // fresh stock

        // Issue #27: the re-price lookup must resolve the product in the store context
        // (the storefront subdomain), exactly like every other storefront call — without
        // it the API's unknown-store semantics return 404 and the snapshot wins.
        _mockStorefrontService.Verify(
            s => s.GetStorefrontProductAsync(productId, "test-store", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // Optimistic restore: the line reappears (and the offer is consumed) from the
    // snapshot BEFORE the re-price lookup completes, so the UI renders instantly and
    // only reconciles price/stock when the lookup resolves.
    [Fact]
    public async Task UndoRemoveAsync_RestoresLineImmediately_BeforeRepriceLookupCompletes()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, price: 10m), 2);
        await _cart.RemoveItem(productId);

        var lookupGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _mockStorefrontService
            .Setup(s => s.GetStorefrontProductAsync(productId, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(() => lookupGate.Task.ContinueWith(
                _ => new QueryResult<StorefrontProductDto>(
                    MakeStorefrontProduct(id: productId, price: 14m, stock: 40), false, false, null, false),
                TaskScheduler.Default));

        var undoTask = _cart.UndoRemoveAsync();

        // Snapshot values render before the lookup resolves; offer already consumed.
        var line = _cart.Items.Single(i => i.ProductId == productId);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(10m, line.UnitPrice);
        Assert.Null(_cart.PendingUndo);

        lookupGate.SetResult();
        await undoTask;

        line = _cart.Items.Single(i => i.ProductId == productId);
        Assert.Equal(14m, line.UnitPrice); // reconciled after lookup
        Assert.Equal(40, line.Stock);
    }

    // Optimistic removal: the line disappears (and the undo offer fires) BEFORE the
    // server sync completes, so the delete button feels instant regardless of backend
    // latency or a queued mutation holding the gate.
    [Fact]
    public async Task RemoveItem_RemovesLineImmediately_BeforeServerSyncCompletes()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId), 2);

        ArmSyncGate();
        var notifications = 0;
        Action onCartChange = () => notifications++;
        _cart.OnChange += onCartChange;

        var removeTask = _cart.RemoveItem(productId);

        // Frozen sync: the line is already gone from local state and the undo offer fired.
        await _syncStarted.Task;
        Assert.DoesNotContain(_cart.Items, i => i.ProductId == productId);
        Assert.NotNull(_cart.PendingUndo);
        Assert.True(notifications >= 1);

        _syncGate!.SetResult();
        await removeTask;
        _cart.OnChange -= onCartChange;
    }

    // The post-restore re-price reconciles only real changes: an unchanged product must
    // not trigger a second notification (the spurious "refresh" seen after undo).
    [Fact]
    public async Task UndoRemoveAsync_RepriceUnchanged_DoesNotNotifyAgain()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, price: 10m, stock: 100);
        await _cart.AddItem(product, 2);
        await _cart.RemoveItem(productId);
        ArmSyncGate();

        var lookupGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _mockStorefrontService
            .Setup(s => s.GetStorefrontProductAsync(productId, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(() => lookupGate.Task.ContinueWith(
                _ => new QueryResult<StorefrontProductDto>(
                    MakeStorefrontProduct(id: productId, price: 10m, stock: 100), false, false, null, false),
                TaskScheduler.Default));

        var undoTask = _cart.UndoRemoveAsync();

        // The offer is consumed during the optimistic phase, before the lookup resolves:
        // once PendingUndo is null we are parked inside the re-price await.
        await WaitUntilAsync(() => _cart.PendingUndo is null);

        // Release the lookup (unchanged product) while the upsert stays frozen by the
        // sync gate: the whole reconcile window must produce zero notifications, so no
        // spurious post-undo refresh is observed even though a sync is about to run.
        var notifications = 0;
        Action onCartChange = () => notifications++;
        _cart.OnChange += onCartChange;
        lookupGate.SetResult();
        await _syncStarted.Task;
        _cart.OnChange -= onCartChange;

        Assert.Equal(0, notifications);
        _syncGate!.SetResult();
        await undoTask;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(5);
        Assert.True(condition(), "Condition not met within the wait window.");
    }

    // Task 1.3, spec: "Restore clamped to available stock". The storefront never clamps
    // quantities client-side (see UpdateQuantity comment) — clamping happens through the
    // existing insufficient-stock feedback path: the restore sync is rejected, a per-line
    // error with the server-known available quantity is set, and the line stays at the
    // restored (unclamped) quantity until the customer adjusts.
    [Fact]
    public async Task UndoRemoveAsync_ServerRejectsStock_SurfacesLineErrorWithAvailableQuantity()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product, 4);
        await _cart.RemoveItem(productId);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionProblemDetailsError(availableQuantity: 2));

        await _cart.UndoRemoveAsync();

        // The line was restored, and the existing insufficient-stock feedback path
        // applied unchanged (reusing the Add intent for the conflict handling).
        var line = _cart.Items.Single(i => i.ProductId == productId);
        Assert.Equal(4, line.Quantity);
        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("insufficient-stock", error.Code);
        Assert.Equal(2, error.ServerQuantity);
    }

    // Task 1.3 / design D4: "Any other cart mutation dismisses a pending undo" — adding
    // a product clears the snapshot.
    [Fact]
    public async Task AddItem_AfterRemoval_ClearsPendingUndo()
    {
        var removedId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: removedId));
        await _cart.RemoveItem(removedId);
        Assert.NotNull(_cart.PendingUndo);

        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));

        Assert.Null(_cart.PendingUndo);
    }

    // Task 1.3 / design D4: a quantity change (non-removal) also dismisses the offer.
    [Fact]
    public async Task UpdateQuantity_AfterRemoval_ClearsPendingUndo()
    {
        var removedId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: removedId));
        await _cart.AddItem(MakeStorefrontProduct(id: otherId));
        await _cart.RemoveItem(removedId);
        Assert.NotNull(_cart.PendingUndo);

        await _cart.UpdateQuantity(otherId, 7);

        Assert.Null(_cart.PendingUndo);
    }

    // Task 1.3 / design D4: clearing the cart wholesale dismisses the offer too —
    // a stale single-line undo would restore one line out of many.
    [Fact]
    public async Task ClearCart_ClearsPendingUndo()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId));
        await _cart.RemoveItem(productId);
        Assert.NotNull(_cart.PendingUndo);

        await _cart.ClearCart();

        Assert.Null(_cart.PendingUndo);
    }

    // Design D3/D4: the restore itself consumes the offer — a second undo is a no-op.
    [Fact]
    public async Task UndoRemoveAsync_Twice_SecondCallIsNoOp()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);
        await _cart.RemoveItem(productId);

        await _cart.UndoRemoveAsync();
        await _cart.UndoRemoveAsync();

        // Still exactly one line at the restored quantity — no double restore.
        Assert.Single(_cart.Items);
        Assert.Equal(1, _cart.Items.Single(i => i.ProductId == productId).Quantity);
    }

    // Spec: "Explicit dismissal" — DismissPendingUndo clears the offer without
    // restoring the line.
    [Fact]
    public async Task DismissPendingUndo_ClearsOfferAndKeepsLineRemoved()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);
        await _cart.RemoveItem(productId);
        Assert.NotNull(_cart.PendingUndo);

        _cart.DismissPendingUndo();

        Assert.Null(_cart.PendingUndo);
        Assert.DoesNotContain(_cart.Items, i => i.ProductId == productId);
    }

    // Design risk: "the product found its way back into the cart" — undo merges the
    // removed quantity on top instead of duplicating the line. The line returns without
    // touching the offer only through the 409 conflict resolution (the adopt-server-
    // state branch re-adds the removed line from the server snapshot; ordinary mutations
    // like AddItem would clear the offer by design).
    [Fact]
    public async Task UndoRemoveAsync_ProductAlreadyBackInCart_MergesQuantity()
    {
        var productId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId), 2);
        await _cart.AddItem(MakeStorefrontProduct(id: otherId)); // establishes identity
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        // Remove 409s; the retried (absolute) payload 409s again; the cart adopts the
        // server's fresh state, whose snapshot still holds the "removed" line at 1.
        var adoptedCart = new PublicCartDto
        {
            Id = Guid.NewGuid(),
            Items =
            [
                new EcommerceCartItemDto { ProductId = productId, ProductName = "Back", Quantity = 1 },
                new EcommerceCartItemDto { ProductId = otherId, ProductName = "Other", Quantity = 1 }
            ]
        };
        EnqueueUpsertConflict();
        EnqueueUpsertConflict();
        SetupServerCartReads(new PublicCartDto { Id = _serverCart.Id }, adoptedCart);
        InstallQueuedUpsertHandler();

        await _cart.RemoveItem(productId);
        Assert.Single(_cart.Items, i => i.ProductId == productId); // adopted back at 1
        Assert.NotNull(_cart.PendingUndo); // conflict adoption does not consume the offer

        await _cart.UndoRemoveAsync();

        var line = _cart.Items.Single(i => i.ProductId == productId);
        Assert.Equal(3, line.Quantity); // 1 (adopted) + 2 (snapshot), no duplicate line
        Assert.Null(_cart.PendingUndo);
    }

    // Task 1.3, spec: "Undo during an in-flight sync" — the mutation gate serializes
    // the restore behind the in-flight removal's server sync, exactly like any other
    // mutation. Deterministic via the group-2 sync gate.
    [Fact]
    public async Task UndoRemoveAsync_WhileSyncInFlight_WaitsForMutationGate()
    {
        var productId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId));
        await _cart.AddItem(MakeStorefrontProduct(id: otherId)); // keeps the cart non-empty so the removal syncs via upsert
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        ArmSyncGate();

        // The removal itself parks on its gated server sync (non-empty cart → upsert).
        var removal = _cart.RemoveItem(productId);
        await _syncStarted.Task;
        Assert.False(removal.IsCompleted);

        // The undo arrives while the removal's sync is in flight: without the gate it
        // would complete here and restore a line whose removal had not yet synced.
        var undo = _cart.UndoRemoveAsync();
        Assert.False(undo.IsCompleted);

        _syncGate!.SetResult();
        await Task.WhenAll(removal, undo);

        // The restore ran after the removal completed: line back with its quantity,
        // offer consumed, and both mutations synced in order.
        var line = _cart.Items.Single(i => i.ProductId == productId);
        Assert.Equal(1, line.Quantity);
        Assert.Null(_cart.PendingUndo);
        Assert.Equal(4, _syncRequests.Count); // add, add, remove, restore
    }
}
