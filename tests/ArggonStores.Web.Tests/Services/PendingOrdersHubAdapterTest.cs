using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
namespace ArggonStores.Web.Tests.Services;

public class PendingOrdersHubAdapterTest
{
    private const string HubUrl = "http://localhost/hubs/orders";

    private readonly Mock<IOrdersHubClient> _hub = new();
    private readonly Mock<IApiClient> _api = new();
    private readonly Mock<IAuthState> _auth = new();

    private PendingOrdersHubAdapter CreateAdapter()
    {
        _hub.Setup(h => h.StartAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _hub.Setup(h => h.StopAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        return new PendingOrdersHubAdapter(_hub.Object, _api.Object, _auth.Object, HubUrl, NullLogger<PendingOrdersHubAdapter>.Instance);
    }

    private void SetupSuccess(params EcommerceOrderDto[] items)
    {
        _api
            .Setup(c => c.GetAsync<PaginatedResponse<EcommerceOrderDto>>(It.IsAny<string>()))
            .ReturnsAsync(new PaginatedResponse<EcommerceOrderDto> { Items = items });
    }

    private void VerifyRequestCount(int expected)
    {
        _api.Verify(
            c => c.GetAsync<PaginatedResponse<EcommerceOrderDto>>(It.IsAny<string>()),
            Times.Exactly(expected));
    }

    private int HubInvocationCount(string methodName) =>
        _hub.Invocations.Count(i => i.Method.Name == methodName);

    private int ApiGetCount() => _api.Invocations.Count;

    private Task WaitUntilHubAsync(string methodName, int count, string description) =>
        WaitUntil.WaitUntilAsync(
            () => HubInvocationCount(methodName) == count,
            description: description);

    [Fact]
    public async Task Start_Authenticated_ConnectsHubAndRefetches()
    {
        _auth.SetupGet(a => a.IsAuthenticated).Returns(true);
        SetupSuccess();
        await using var adapter = CreateAdapter();

        adapter.Start();

        await WaitUntil.WaitUntilAsync(() => HubInvocationCount("StartAsync") == 1 && ApiGetCount() == 1,
            description: "StartAsync == 1 and GET == 1");
        _hub.Verify(h => h.StartAsync(HubUrl, It.IsAny<CancellationToken>()), Times.Once);
        VerifyRequestCount(1);
    }

    [Fact]
    public async Task OrderChanged_TriggersRefresh_AndRaisesOrdersChanged_WithFreshSnapshot()
    {
        _auth.SetupGet(a => a.IsAuthenticated).Returns(true);
        var order = new EcommerceOrderDto { Id = Guid.NewGuid(), CustomerName = "A", Total = 5m };
        SetupSuccess(order);
        await using var adapter = CreateAdapter();
        var changed = 0;
        adapter.OrdersChanged += () => changed++;

        _hub.Raise(h => h.OrderChanged += null, order.Id, "PendingPayment");

        await WaitUntil.WaitUntilAsync(() => changed == 1 && ApiGetCount() == 1,
            description: "changed == 1 and GET == 1");
        Assert.Equal(1, changed);
        VerifyRequestCount(1);
        var item = Assert.Single(adapter.GetPending());
        Assert.Equal(order.Id, item.Id);
    }

    [Fact]
    public async Task Reconnected_TriggersRefresh_ToRecoverMissedEvents()
    {
        _auth.SetupGet(a => a.IsAuthenticated).Returns(true);
        SetupSuccess();
        await using var adapter = CreateAdapter();

        _hub.Raise(h => h.Reconnected += null);

        await WaitUntil.WaitUntilAsync(() => ApiGetCount() == 1,
            description: "GET == 1 after Reconnected");
        VerifyRequestCount(1);
    }

    [Fact]
    public async Task Unauthenticated_StartDoesNotConnect_AndRefreshSkips()
    {
        _auth.SetupGet(a => a.IsAuthenticated).Returns(false);
        SetupSuccess();
        await using var adapter = CreateAdapter();

        adapter.Start();
        _hub.Verify(h => h.StartAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        var ok = await adapter.RefreshAsync();

        Assert.False(ok);
        VerifyRequestCount(0);
    }

    [Fact]
    public async Task Logout_StopsConnection_AndIgnoresFurtherEvents()
    {
        _auth.SetupGet(a => a.IsAuthenticated).Returns(true);
        SetupSuccess();
        await using var adapter = CreateAdapter();
        adapter.Start();
        await WaitUntil.WaitUntilAsync(() => HubInvocationCount("StartAsync") == 1 && ApiGetCount() == 1,
            description: "StartAsync == 1 and GET == 1 after Start");

        _auth.SetupGet(a => a.IsAuthenticated).Returns(false);
        _auth.Raise(a => a.OnChange += null);
        await WaitUntilHubAsync("StopAsync", 1, "StopAsync == 1 after logout");

        _hub.Verify(h => h.StopAsync(It.IsAny<CancellationToken>()), Times.Once);

        _hub.Raise(h => h.OrderChanged += null, Guid.NewGuid(), "PendingPayment");
        await WaitUntil.WaitUntilAsync(() => ApiGetCount() == 1,
            description: "GET remains == 1 after post-logout event (refresh skipped)");

        // Only the initial connect refresh; the post-logout event must not trigger a GET.
        VerifyRequestCount(1);
    }

    [Fact]
    public async Task Login_ConnectsAndRefreshes()
    {
        _auth.SetupGet(a => a.IsAuthenticated).Returns(false);
        SetupSuccess();
        await using var adapter = CreateAdapter();
        adapter.Start();
        _hub.Verify(h => h.StartAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        _auth.SetupGet(a => a.IsAuthenticated).Returns(true);
        _auth.Raise(a => a.OnChange += null);
        // OnAuthChanged may refresh twice (EnsureConnectedAsync + its own refresh),
        // so settle on >= 1 and keep Times.AtLeastOnce.
        await WaitUntil.WaitUntilAsync(() => HubInvocationCount("StartAsync") == 1 && ApiGetCount() >= 1,
            description: "StartAsync == 1 and GET >= 1 after login");

        _hub.Verify(h => h.StartAsync(HubUrl, It.IsAny<CancellationToken>()), Times.Once);
        _api.Verify(
            c => c.GetAsync<PaginatedResponse<EcommerceOrderDto>>(It.IsAny<string>()),
            Times.AtLeastOnce);
    }

    [Fact]
    public async Task RefreshAsync_Manual_FetchesAndRaisesOrdersChanged()
    {
        _auth.SetupGet(a => a.IsAuthenticated).Returns(true);
        var order = new EcommerceOrderDto { Id = Guid.NewGuid(), CustomerName = "B", Total = 12m };
        SetupSuccess(order);
        await using var adapter = CreateAdapter();
        var changed = 0;
        adapter.OrdersChanged += () => changed++;

        var ok = await adapter.RefreshAsync();

        Assert.True(ok);
        Assert.Equal(1, changed);
        var item = Assert.Single(adapter.GetPending());
        Assert.Equal(order.Id, item.Id);
        VerifyRequestCount(1);
    }

    [Fact]
    public async Task Stop_RefCount_DisconnectsOnlyWhenLastSubscriberLeaves()
    {
        _auth.SetupGet(a => a.IsAuthenticated).Returns(true);
        SetupSuccess();
        await using var adapter = CreateAdapter();

        adapter.Start();
        adapter.Start();
        await WaitUntilHubAsync("StartAsync", 1, "StartAsync == 1 after two Start calls");
        _hub.Verify(h => h.StartAsync(HubUrl, It.IsAny<CancellationToken>()), Times.Once);

        adapter.Stop();
        _hub.Verify(h => h.StopAsync(It.IsAny<CancellationToken>()), Times.Never);

        adapter.Stop();
        await WaitUntilHubAsync("StopAsync", 1, "StopAsync == 1 after last Stop");
        _hub.Verify(h => h.StopAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RefreshAsync_Unauthorized_DisconnectsHub()
    {
        _auth.SetupGet(a => a.IsAuthenticated).Returns(true);
        _api
            .Setup(c => c.GetAsync<PaginatedResponse<EcommerceOrderDto>>(It.IsAny<string>()))
            .ThrowsAsync(new ApiException(401, "Unauthorized", "GET /api/storefront/orders failed"));
        await using var adapter = CreateAdapter();

        var ok = await adapter.RefreshAsync();

        Assert.False(ok);
        _hub.Verify(h => h.StopAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
