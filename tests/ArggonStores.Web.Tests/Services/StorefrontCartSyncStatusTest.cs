using ArggonStores.Shared.Products;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop.Infrastructure;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Services;










public class StorefrontCartSyncStatusTest : IDisposable
{
    private readonly Mock<IJSInProcessRuntime> _jsRuntime;
    private readonly Mock<IJSObjectReference> _module;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<ILogger<StorefrontCartState>> _logger;
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly StorefrontCartState _cart;
    private readonly PublicCartDto _serverCart = new() { Id = Guid.NewGuid() };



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
        _cart = new StorefrontCartState(new LocalStorage(_jsRuntime.Object), _storefrontService.Object, _logger.Object, new TestFeatureFlags(), _fakeTime);
        _cart.SetSubdomain("test-store");
    }

    public void Dispose() => _cart.Dispose();

    private void ArmSyncGate() =>
        _syncGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);


    [Fact]
    public async Task AddItem_WhileUpsertInFlight_IsSyncingTrue_ClearsOnSuccess()
    {
        var observations = new List<bool>();
        _cart.OnChange += () => observations.Add(_cart.IsSyncing);

        ArmSyncGate();

        var add = _cart.AddItem(MakeStorefrontProduct());
        await _syncStarted.Task;


        Assert.True(_cart.IsSyncing);

        _syncGate!.SetResult();
        await add;

        Assert.False(_cart.IsSyncing);


        Assert.Contains(true, observations);
        Assert.False(observations[^1]);
    }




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
