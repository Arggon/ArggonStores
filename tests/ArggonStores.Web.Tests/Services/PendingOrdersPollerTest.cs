using ArggonStores.Shared.Products;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Web.Tests.Services;

public class PendingOrdersPollerTest
{
    private const string PendingPickupEndpoint = "/api/storefront/orders?page=1&pageSize=10&status=PendingPayment&fulfillmentMethod=Pickup";

    private readonly FakeTimeProvider _time = new();
    private readonly Mock<IApiClient> _apiClient = new();
    private readonly Mock<IAuthState> _authState = new();

    private PendingOrdersPoller CreatePoller(bool authenticated = true)
    {
        _authState.SetupGet(a => a.IsAuthenticated).Returns(authenticated);
        return new PendingOrdersPoller(_apiClient.Object, _authState.Object, _time);
    }

    private void SetupSuccess(params EcommerceOrderDto[] items)
    {
        _apiClient
            .Setup(c => c.GetAsync<PaginatedResponse<EcommerceOrderDto>>(It.IsAny<string>()))
            .ReturnsAsync(new PaginatedResponse<EcommerceOrderDto> { Items = items });
    }

    private void SetupFailure()
    {
        _apiClient
            .Setup(c => c.GetAsync<PaginatedResponse<EcommerceOrderDto>>(It.IsAny<string>()))
            .ThrowsAsync(new ApiException(500, "Server error", "boom"));
    }

    private void SetupUnauthorized()
    {
        _apiClient
            .Setup(c => c.GetAsync<PaginatedResponse<EcommerceOrderDto>>(It.IsAny<string>()))
            .ThrowsAsync(new ApiException(
                401,
                "Unauthorized",
                "GET /api/storefront/orders failed"));
    }

    private void VerifyRequestCount(int expected)
    {
        _apiClient.Verify(
            c => c.GetAsync<PaginatedResponse<EcommerceOrderDto>>(It.IsAny<string>()),
            Times.Exactly(expected));
    }

    private static async Task AdvanceAsync(FakeTimeProvider time, TimeSpan span)
    {
        time.Advance(span);
        await Task.Yield();
        await Task.Delay(25);
        await Task.Yield();
    }

    [Fact]
    public async Task Unauthenticated_IssuesNoRequests_AndRefreshIsSkipped()
    {
        await using var poller = CreatePoller(authenticated: false);
        SetupSuccess();

        var ok = await poller.RefreshAsync();
        Assert.False(ok);

        poller.Start();
        await AdvanceAsync(_time, TimeSpan.FromMinutes(5));

        VerifyRequestCount(0);
    }

    [Fact]
    public async Task Logout_StopsPolling_Login_Resumes()
    {
        await using var poller = CreatePoller();
        SetupSuccess();
        poller.Start();

        await AdvanceAsync(_time, TimeSpan.FromSeconds(30));
        VerifyRequestCount(1);

        _authState.SetupGet(a => a.IsAuthenticated).Returns(false);
        _authState.Raise(a => a.OnChange += null);

        await AdvanceAsync(_time, TimeSpan.FromMinutes(5));
        VerifyRequestCount(1);

        _authState.SetupGet(a => a.IsAuthenticated).Returns(true);
        _authState.Raise(a => a.OnChange += null);
        await Task.Delay(50);

        await AdvanceAsync(_time, TimeSpan.FromSeconds(30));

        // 1 (initial cycle) + 1 (refresh on login) + 1 (resumed loop cycle)
        VerifyRequestCount(3);
    }

    [Fact]
    public async Task Failures_BackOff_UpToCap_Success_Resets()
    {
        await using var poller = CreatePoller();
        SetupFailure();
        poller.Start();

        // cycle 1: base 30s -> fail -> interval 60s
        await AdvanceAsync(_time, TimeSpan.FromSeconds(30));
        VerifyRequestCount(1);

        // cycle 2 needs 60s: 30s is not enough
        await AdvanceAsync(_time, TimeSpan.FromSeconds(30));
        VerifyRequestCount(1);
        await AdvanceAsync(_time, TimeSpan.FromSeconds(30));
        VerifyRequestCount(2);

        // cycle 3 needs 120s: 60s is not enough
        await AdvanceAsync(_time, TimeSpan.FromSeconds(60));
        VerifyRequestCount(2);
        await AdvanceAsync(_time, TimeSpan.FromSeconds(60));
        VerifyRequestCount(3);

        // cycle 4 stays capped at 120s
        await AdvanceAsync(_time, TimeSpan.FromSeconds(120));
        VerifyRequestCount(4);

        // success resets to 30s
        SetupSuccess();
        await AdvanceAsync(_time, TimeSpan.FromSeconds(120));
        VerifyRequestCount(5);
        await AdvanceAsync(_time, TimeSpan.FromSeconds(30));
        VerifyRequestCount(6);
    }

    [Fact]
    public async Task Stop_TerminatesLoop_NoFurtherRequests()
    {
        await using var poller = CreatePoller();
        SetupSuccess();
        poller.Start();

        await AdvanceAsync(_time, TimeSpan.FromSeconds(30));
        VerifyRequestCount(1);

        poller.Stop();

        await AdvanceAsync(_time, TimeSpan.FromMinutes(5));
        VerifyRequestCount(1);

        await poller.DisposeAsync();
        await AdvanceAsync(_time, TimeSpan.FromMinutes(1));
        VerifyRequestCount(1);
    }

    [Fact]
    public async Task SlowPoll_NoOverlap_NextCycleDelayed()
    {
        var tcs = new TaskCompletionSource<PaginatedResponse<EcommerceOrderDto>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _apiClient
            .Setup(c => c.GetAsync<PaginatedResponse<EcommerceOrderDto>>(It.IsAny<string>()))
            .Returns(tcs.Task);

        await using var poller = CreatePoller();
        poller.Start();

        await AdvanceAsync(_time, TimeSpan.FromSeconds(30));
        VerifyRequestCount(1);

        // in-flight poll: advancing time must not start a concurrent cycle
        await AdvanceAsync(_time, TimeSpan.FromMinutes(5));
        VerifyRequestCount(1);

        tcs.SetResult(new PaginatedResponse<EcommerceOrderDto>());
        await Task.Delay(50);

        await AdvanceAsync(_time, TimeSpan.FromSeconds(30));
        VerifyRequestCount(2);
    }

    [Fact]
    public async Task Logout_DuringInFlightPoll_LoopStops_NoFurtherRequests()
    {
        var tcs = new TaskCompletionSource<PaginatedResponse<EcommerceOrderDto>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _apiClient
            .Setup(c => c.GetAsync<PaginatedResponse<EcommerceOrderDto>>(It.IsAny<string>()))
            .Returns(tcs.Task);

        await using var poller = CreatePoller();
        poller.Start();

        await AdvanceAsync(_time, TimeSpan.FromSeconds(30));
        VerifyRequestCount(1);

        _authState.SetupGet(a => a.IsAuthenticated).Returns(false);
        _authState.Raise(a => a.OnChange += null);

        tcs.SetResult(new PaginatedResponse<EcommerceOrderDto>());
        await Task.Delay(50);

        await AdvanceAsync(_time, TimeSpan.FromMinutes(5));
        VerifyRequestCount(1);
    }

    [Fact]
    public async Task RefreshAsync_BypassesInterval_RaisesOrdersChanged_WithFreshSnapshot()
    {
        var order = new EcommerceOrderDto { Id = Guid.NewGuid(), CustomerName = "Test", Total = 10m };
        _apiClient
            .Setup(c => c.GetAsync<PaginatedResponse<EcommerceOrderDto>>(PendingPickupEndpoint))
            .ReturnsAsync(new PaginatedResponse<EcommerceOrderDto> { Items = new[] { order } });

        await using var poller = CreatePoller();
        var changed = 0;
        poller.OrdersChanged += () => changed++;

        var ok = await poller.RefreshAsync();

        Assert.True(ok);
        Assert.Equal(1, changed);
        var snapshot = poller.GetPending();
        var item = Assert.Single(snapshot);
        Assert.Equal(order.Id, item.Id);

        // loop never started: advancing time produces no further requests
        await AdvanceAsync(_time, TimeSpan.FromMinutes(5));
        VerifyRequestCount(1);
    }

    [Fact]
    public async Task Unauthorized_StopsTheLoopEntirely()
    {
        await using var poller = CreatePoller();
        SetupUnauthorized();
        poller.Start();

        await AdvanceAsync(_time, TimeSpan.FromSeconds(30));
        VerifyRequestCount(1);

        await AdvanceAsync(_time, TimeSpan.FromMinutes(5));
        VerifyRequestCount(1);
    }
}
