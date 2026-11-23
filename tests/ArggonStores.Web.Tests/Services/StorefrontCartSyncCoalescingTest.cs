using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop.Infrastructure;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Services;













public class StorefrontCartSyncCoalescingTest : IDisposable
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



    private readonly List<CreateOrUpdateCartRequest> _syncRequests = new();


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













    [Fact]
    public async Task BareSync_WaitsForInFlightMutationSync_ThenSkips()
    {
        ArmSyncGate();
        var add = _cart.AddItem(MakeStorefrontProduct());
        await _syncStarted.Task;
        Assert.True(_cart.IsSyncing);



        var submit = _cart.SyncCartWithServer();

        _syncGate!.SetResult();
        await add;
        await submit;



        Assert.Equal(1, UpsertCount);
        Assert.False(_cart.SyncPendingForTests);
        Assert.False(_cart.IsSyncing);
    }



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
        Assert.Equal(0, UpsertCount);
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

        Assert.Equal(1, UpsertCount);
        Assert.False(_cart.SyncPendingForTests);
        Assert.Empty(_cart.LineErrors);
    }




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





    [Fact]
    public async Task TokenTransitions_LoginArmsOneSync_RenewalArmsNone_LogoutArmsAgain()
    {

        await _cart.AddItem(MakeStorefrontProduct());
        Assert.Equal(1, UpsertCount);


        _cart.SetCustomerToken("customer-token");
        Assert.True(_cart.SyncPendingForTests);
        await _cart.SyncCartWithServer();
        Assert.Equal(2, UpsertCount);
        Assert.False(_cart.SyncPendingForTests);


        _cart.SetCustomerToken("renewed-token");
        Assert.False(_cart.SyncPendingForTests);
        await _cart.SyncCartWithServer();
        Assert.Equal(2, UpsertCount);


        _cart.SetCustomerToken(null);
        Assert.True(_cart.SyncPendingForTests);
        await _cart.SyncCartWithServer();
        Assert.Equal(3, UpsertCount);
        Assert.False(_cart.SyncPendingForTests);
    }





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



    [Fact]
    public async Task SecondConflictAdoption_DisarmsTheSync()
    {
        var localProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(localProduct);
        Assert.Equal(1, UpsertCount);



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


        var adoptedLine = _cart.Items.Single();
        Assert.Equal("ServerLine", adoptedLine.ProductName);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);
        Assert.False(_cart.SyncPendingForTests);

        await _cart.SyncCartWithServer();
        Assert.False(_cart.SyncPendingForTests);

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
