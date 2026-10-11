using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop.Infrastructure;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Cart-sync coalescing (task-coalesce-storefront-cart-sync-upserts-on-add): a bare
/// <c>SyncCartWithServer</c> of an already-aligned cart is a no-op — no redundant
/// re-upsert of an unchanged payload (the round trips the CI trace observed between
/// the add, the post-login resync and the checkout submit, one of which was still in
/// flight when the order POST left the browser). The unsynced state is armed by real
/// causes only — content mutations, guest↔customer token transitions, hydrated lines —
/// and is NEVER cleared by a failed sync, so a rejection can't be absorbed: the next
/// bare sync (checkout submit, the aside's retry) retries the real request.
/// </summary>
// Fresh LocalStorage instance per test — instance-scoped JS module cache, no shared
// static state, no collection serialization needed.
public class StorefrontCartSyncCoalescingTest : IDisposable
{
    private readonly Mock<IJSInProcessRuntime> _jsRuntime;
    private readonly Mock<IJSObjectReference> _module;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<ILogger<StorefrontCartState>> _logger;
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly StorefrontCartState _cart;
    private readonly PublicCartDto _serverCart = new() { Id = Guid.NewGuid() };

    // Same concurrency seam as StorefrontCartStateTest: the first upsert parks until
    // the test releases the gate; _syncStarted fires as soon as the call is reached.
    private TaskCompletionSource? _syncGate;
    private bool _syncGateConsumed;
    private readonly TaskCompletionSource _syncStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Every upsert request in call order (both the guest and the customer-token method
    // record here, mirroring production where the post-login sync carries the bearer).
    private readonly List<CreateOrUpdateCartRequest> _syncRequests = new();

    // Storage read seam for hydration tests: what getItem serves per key.
    private readonly Dictionary<string, string> _storedPayloads = new();

    public StorefrontCartSyncCoalescingTest()
    {
        _module = new Mock<IJSObjectReference>();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .Returns((string methodName, object?[]? args) =>
            {
                var key = args?.Length > 0 ? args[0] as string : null;
                return new ValueTask<string?>(_storedPayloads.GetValueOrDefault(key ?? string.Empty));
            });
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("setItem", It.IsAny<object?[]?>()))
            .Returns(new ValueTask<IJSVoidResult>());
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("removeItem", It.IsAny<object?[]?>()))
            .Returns(new ValueTask<IJSVoidResult>());

        _jsRuntime = new Mock<IJSInProcessRuntime>();
        _jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(_module.Object);

        _storefrontService = new Mock<IStorefrontService>();
        // Guest and customer-token upserts share one handler: both record the request,
        // both honor the concurrency seam. This IS the coalescing surface under test —
        // the submit-time and post-login syncs must not add calls on either method.
        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns((CreateOrUpdateCartRequest request, string? subdomain, CancellationToken ct) =>
                HandleUpsertAsync(request));
        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsCustomerAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns((CreateOrUpdateCartRequest request, string accessToken, string? subdomain, CancellationToken ct) =>
                HandleUpsertAsync(request));

        _logger = new Mock<ILogger<StorefrontCartState>>();
        _cart = new StorefrontCartState(new LocalStorage(_jsRuntime.Object), _storefrontService.Object, _logger.Object, new TestFeatureFlags(), _fakeTime);
        _cart.SetSubdomain("test-store");
    }

    public void Dispose() => _cart.Dispose();

    private Task<PublicCartDto> HandleUpsertAsync(CreateOrUpdateCartRequest request)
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

    private void ArmSyncGate() =>
        _syncGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    private int UpsertCount => _syncRequests.Count;

    // The common journey: one add, then the checkout submit's bare sync. The add's own
    // sync is the only server call — the bare sync of the just-synced cart skips.
    [Fact]
    public async Task BareSync_AfterSuccessfulAdd_SkipsRedundantUpsert()
    {
        await _cart.AddItem(MakeStorefrontProduct());
        Assert.Equal(1, UpsertCount);

        await _cart.SyncCartWithServer();

        Assert.Equal(1, UpsertCount);
        Assert.False(_cart.SyncPendingForTests);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);
    }

    // The submit barrier: while the add's upsert is still in flight, the bare sync
    // waits behind it on the mutation gate and then needs no second upsert — the
    // order POST leaves with nothing in flight. This is the shape of the observed
    // 4-upserts-per-add race, pinned at the seam.
    //
    // Release discipline (do NOT revert to await-then-release): the bare sync is
    // started but NOT awaited until after _syncGate.SetResult(). The in-flight
    // upsert parks on the test's gate seam, so awaiting the bare sync first is a
    // circular wait — the bare sync queues on the mutation gate, the gate owner
    // waits on the test's release, and the release sits behind the bare-sync
    // await. The solo repro stalled exactly there (4/9 pass, run suspended on the
    // SemaphoreSlim) and stalled full-suite runs at this test.
    [Fact]
    public async Task BareSync_WaitsForInFlightMutationSync_ThenSkips()
    {
        ArmSyncGate();
        var add = _cart.AddItem(MakeStorefrontProduct());
        await _syncStarted.Task;
        Assert.True(_cart.IsSyncing);

        // The "submit": gates behind the in-flight add sync (queued, not awaited —
        // the gate release below must not sit behind this await).
        var submit = _cart.SyncCartWithServer();

        _syncGate!.SetResult();
        await add;
        await submit;

        // The bare sync ran under the gate after the add's upsert fully completed
        // (flag already cleared by the successful upsert) and added nothing.
        Assert.Equal(1, UpsertCount);
        Assert.False(_cart.SyncPendingForTests);
        Assert.False(_cart.IsSyncing);
    }

    // A failed sync never clears the unsynced state: the next bare sync retries the
    // REAL request and a success finally aligns the sides (and clears the error).
    [Fact]
    public async Task FailedSync_KeepsCartUnsynced_BareSyncRetriesRealUpsert()
    {
        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));

        await _cart.AddItem(MakeStorefrontProduct());
        Assert.Equal(0, UpsertCount); // the throw happened before recording
        Assert.True(_cart.SyncPendingForTests);
        Assert.Single(_cart.LineErrors);

        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns((CreateOrUpdateCartRequest request, string? subdomain, CancellationToken ct) =>
                HandleUpsertAsync(request));

        await _cart.SyncCartWithServer();

        Assert.Equal(1, UpsertCount); // the retry really left the client
        Assert.False(_cart.SyncPendingForTests);
        Assert.Empty(_cart.LineErrors);
    }

    // A stock rejection is not absorbable: the failed upsert leaves the cart unsynced,
    // so the submit-time bare sync retries and the server re-rejects — the line error
    // the shopper sees survives every bare sync.
    [Fact]
    public async Task StockRejection_SurvivesBareSyncRetry_RejectedAgain()
    {
        var rejection = new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            """{"title":"Bad Request","status":400,"code":"insufficient-stock","availableQuantity":2}""",
            "Bad Request");
        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(rejection);

        await _cart.AddItem(MakeStorefrontProduct(stock: 5));
        Assert.Single(_cart.LineErrors);

        await _cart.SyncCartWithServer();

        Assert.Single(_cart.LineErrors);
        Assert.Equal("insufficient-stock", _cart.LineErrors.Values.Single().Code);
        Assert.True(_cart.SyncPendingForTests);
    }

    // Login while the cart is synced arms exactly ONE stamping upsert (the guest→
    // customer transition); a token RENEWAL arms nothing — the renewed bearer stamps
    // the same customer id, so re-upserting an unchanged payload would only recreate
    // the submit-time race this item removes.
    [Fact]
    public async Task TokenTransitions_LoginArmsOneSync_RenewalArmsNone_LogoutArmsAgain()
    {
        // Guest add, fully synced.
        await _cart.AddItem(MakeStorefrontProduct());
        Assert.Equal(1, UpsertCount);

        // Mid-session login: the next bare sync owes one real stamping upsert.
        _cart.SetCustomerToken("customer-token");
        Assert.True(_cart.SyncPendingForTests);
        await _cart.SyncCartWithServer();
        Assert.Equal(2, UpsertCount);
        Assert.False(_cart.SyncPendingForTests);

        // Silent refresh mid-submit: a renewed token changes nothing server-visible.
        _cart.SetCustomerToken("renewed-token");
        Assert.False(_cart.SyncPendingForTests);
        await _cart.SyncCartWithServer();
        Assert.Equal(2, UpsertCount);

        // Logout: back to guest context — one real re-upsert is owed again.
        _cart.SetCustomerToken(null);
        Assert.True(_cart.SyncPendingForTests);
        await _cart.SyncCartWithServer();
        Assert.Equal(3, UpsertCount);
        Assert.False(_cart.SyncPendingForTests);
    }

    // Hydration arms the sync: the server cart identity is not persisted, so stored
    // lines were never seen by any server cart this session knows — the first bare
    // sync (post-login or checkout) re-creates the server cart. Empty hydration
    // leaves the sides aligned and skips.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Hydration_ArmsSyncOnlyWhenLinesSurvived(bool withStoredLine)
    {
        if (withStoredLine)
        {
            var stored = System.Text.Json.JsonSerializer.Serialize(new
            {
                Items = new[]
                {
                    new
                    {
                        ProductId = Guid.NewGuid().ToString(),
                        ProductName = "Stored",
                        Barcode = "111",
                        UnitPrice = 10m,
                        TaxRate = 0.21m,
                        UnitType = CartItem.UnitTypeUnit,
                        Quantity = 2m
                    }
                }
            });
            _storedPayloads["storefront_cart_test-store"] = stored;
        }

        await _cart.InitializeAsync();
        await _cart.SyncCartWithServer();

        Assert.Equal(withStoredLine ? 1 : 0, UpsertCount);
        if (withStoredLine)
        {
            Assert.False(_cart.SyncPendingForTests);
            Assert.Equal(_serverCart.Id, _cart.CurrentCartId);
        }
        else
        {
            Assert.False(_cart.SyncPendingForTests);
            Assert.Null(_cart.CurrentCartId);
        }
    }

    // The post-order clear realigns both sides (the server cart was consumed by the
    // order): a later bare sync must not resurrect a delete or an upsert of the
    // consumed cart.
    [Fact]
    public async Task ClearCartAfterOrder_BareSyncMakesNoServerCall()
    {
        await _cart.AddItem(MakeStorefrontProduct());
        Assert.Equal(1, UpsertCount);

        await _cart.ClearCartAfterOrder();
        await _cart.SyncCartWithServer();

        Assert.Equal(1, UpsertCount);
        Assert.Null(_cart.CurrentCartId);
        _storefrontService.Verify(
            s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>()),
            Times.Never);
    }

    // Every content mutation re-arms the sync: after the quantity edit's own upsert
    // the cart is aligned again, and a bare sync adds nothing.
    [Fact]
    public async Task UpdateQuantity_SyncsOnce_ThenBareSyncSkips()
    {
        var product = MakeStorefrontProduct();
        await _cart.AddItem(product);
        Assert.Equal(1, UpsertCount);

        await _cart.UpdateQuantity(product.Id, 3);
        Assert.Equal(2, UpsertCount);

        await _cart.SyncCartWithServer();
        Assert.Equal(2, UpsertCount);
        Assert.Equal(3m, _syncRequests[^1].Items.Single(i => i.ProductId == product.Id).Quantity);
    }

    // A second conflict adopts the server state: adoption IS alignment, so the next
    // bare sync skips instead of re-upserting the adopted payload.
    [Fact]
    public async Task SecondConflictAdoption_DisarmsTheSync()
    {
        var localProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(localProduct); // identity established
        Assert.Equal(1, UpsertCount);

        // From here on: bare syncs go out armed (token transition), and the server
        // conflicts twice — the second round adopts the server cart.
        _cart.SetCustomerToken("customer-token");
        _storefrontService
            .SetupSequence(s => s.CreateOrUpdateCartAsCustomerAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(ConflictError())
            .ThrowsAsync(ConflictError());
        _storefrontService
            .Setup(s => s.GetCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicCartDto>(
                new PublicCartDto
                {
                    Id = _serverCart.Id,
                    Items = [new EcommerceCartItemDto { ProductId = Guid.NewGuid(), ProductName = "ServerLine", Quantity = 4 }]
                },
                false, false, null, false));

        await _cart.SyncCartWithServer();

        // Two conflicts → the server's state was adopted and shown; nothing unsynced.
        var adoptedLine = _cart.Items.Single();
        Assert.Equal("ServerLine", adoptedLine.ProductName);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);
        Assert.False(_cart.SyncPendingForTests);

        await _cart.SyncCartWithServer();
        Assert.False(_cart.SyncPendingForTests);
        // No further upsert attempt after the adoption: 1 add + 2 conflict rounds only.
        _storefrontService.Verify(
            s => s.CreateOrUpdateCartAsCustomerAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    private static ApiException ConflictError() => new(
        (int)System.Net.HttpStatusCode.Conflict,
        "The cart was modified by another operation. Please try again.",
        "POST /api/storefront/carts failed");
}
