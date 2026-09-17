using ArggonStores.Shared.Products;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop.Infrastructure;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Storefront sync-status and failure clears (OpenSpec add-storefront-cart-add-
/// feedback-and-sync-status, tasks 4.4-4.5): <c>IsSyncing</c> is true while a gated
/// upsert is in flight and false again once it completes — success OR failure — and
/// a failed sync still records the line error the banners render (no regression in
/// StorefrontCartSyncErrorTest behavior).
/// </summary>
// Fresh LocalStorage instance per test — instance-scoped JS module cache, no shared
// static state, no collection serialization needed.
public class StorefrontCartSyncStatusTest : IDisposable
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

    public StorefrontCartSyncStatusTest()
    {
        _module = new Mock<IJSObjectReference>();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .ReturnsAsync((string?)null);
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
        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns((CreateOrUpdateCartRequest request, string? subdomain, CancellationToken ct) =>
            {
                _syncStarted.TrySetResult();

                if (_syncGate is { Task.IsCompleted: false } && !_syncGateConsumed)
                {
                    _syncGateConsumed = true;
                    var gate = _syncGate;
                    return gate.Task.ContinueWith(_ => _serverCart, TaskScheduler.Default);
                }

                return Task.FromResult(_serverCart);
            });

        _logger = new Mock<ILogger<StorefrontCartState>>();
        _cart = new StorefrontCartState(new LocalStorage(_jsRuntime.Object), _storefrontService.Object, _logger.Object, _fakeTime);
        _cart.SetSubdomain("test-store");
    }

    public void Dispose() => _cart.Dispose();

    private void ArmSyncGate() =>
        _syncGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    private static StorefrontProductDto MakeStorefrontProduct(Guid? id = null) => new()
    {
        Id = id ?? Guid.NewGuid(),
        Name = "Test Product",
        Barcode = "123456",
        Price = 10m,
        TaxRate = 0.21m,
        UnitType = "Unit",
        AvailableStock = 100m,
        InStock = true
    };

    // Task 4.4: IsSyncing is true only while the upsert cycle runs.
    [Fact]
    public async Task AddItem_WhileUpsertInFlight_IsSyncingTrue_ClearsOnSuccess()
    {
        var observations = new List<bool>();
        _cart.OnChange += () => observations.Add(_cart.IsSyncing);

        ArmSyncGate();

        var add = _cart.AddItem(MakeStorefrontProduct());
        await _syncStarted.Task;

        // In flight: the sync wrapper holds the flag up.
        Assert.True(_cart.IsSyncing);

        _syncGate!.SetResult();
        await add;

        Assert.False(_cart.IsSyncing);

        // The notifications include the true transition before the final false one.
        Assert.Contains(true, observations);
        Assert.False(observations[^1]);
    }

    // Task 4.5: a failed upsert must also clear IsSyncing (try/finally) while the
    // line error the banners render still gets recorded — no regression. The
    // insufficient-stock classification comes only from the ProblemDetails code.
    [Fact]
    public async Task AddItem_UpsertFails_IsSyncingClears_AndLineErrorRecorded()
    {
        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(
                (int)System.Net.HttpStatusCode.BadRequest,
                """{"title":"Bad Request","status":400,"code":"insufficient-stock","availableQuantity":2}""",
                "Bad Request"));

        await _cart.AddItem(MakeStorefrontProduct());

        Assert.False(_cart.IsSyncing);
        var error = Assert.Single(_cart.LineErrors);
        Assert.Equal("insufficient-stock", error.Value.Code);
        Assert.Contains("No hay suficiente stock", error.Value.DisplayMessage);
        _logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => true),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    // Task 4.5 complement: a generic (non-stock) failure records the sync-failed line
    // error, IsSyncing still clears, and no error lingers from a previous success.
    [Fact]
    public async Task AddItem_GenericUpsertFailure_IsSyncingClears_WithSyncFailedError()
    {
        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));

        await _cart.AddItem(MakeStorefrontProduct());

        Assert.False(_cart.IsSyncing);
        var error = Assert.Single(_cart.LineErrors);
        Assert.Equal("cart-sync-failed", error.Value.Code);
    }
}
