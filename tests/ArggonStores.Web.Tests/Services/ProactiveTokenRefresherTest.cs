using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Moq;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// bug-proactive-session-renewal-dead-code: <see cref="IAuthState.OnRefreshNeeded"/>
/// used to have zero subscribers, so the 75%-lifetime refresh timer and the cross-tab
/// <c>logged-in</c> relay never renewed anything. These tests pin the bridge's half of
/// the contract: a signal triggers a token-manager refresh, disposal detaches it, and a
/// failing refresh is isolated (logged) instead of escaping as an unobserved task
/// exception.
/// </summary>
public class ProactiveTokenRefresherTest
{
    private readonly Mock<IAuthState> _authState = new();
    private readonly Mock<ITokenManager> _tokenManager = new();
    private readonly Mock<ILogger<ProactiveTokenRefresher>> _logger = new();

    private ProactiveTokenRefresher CreateRefresher()
    {
        _tokenManager.Setup(m => m.RefreshAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
        return new ProactiveTokenRefresher(_authState.Object, _tokenManager.Object, _logger.Object);
    }

    [Fact]
    public void OnRefreshNeeded_TriggersRefreshThroughTokenManager()
    {
        using var refresher = CreateRefresher();
        var refreshCalls = 0;
        _tokenManager
            .Setup(m => m.RefreshAsync(It.IsAny<CancellationToken>()))
            .Callback(() => refreshCalls++)
            .ReturnsAsync(true);

        _authState.Raise(a => a.OnRefreshNeeded += null);

        // The event dispatch is synchronous and RefreshAsync is invoked before the
        // handler's first await, so the call is observable without a wait.
        Assert.Equal(1, refreshCalls);
        _tokenManager.Verify(m => m.RefreshAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void OnRefreshNeeded_EachSignalIsForwarded()
    {
        using var refresher = CreateRefresher();
        var refreshCalls = 0;
        _tokenManager
            .Setup(m => m.RefreshAsync(It.IsAny<CancellationToken>()))
            .Callback(() => refreshCalls++)
            .ReturnsAsync(true);

        _authState.Raise(a => a.OnRefreshNeeded += null);
        _authState.Raise(a => a.OnRefreshNeeded += null);

        // Coalescing is TokenManager's single-flight job, not the bridge's: every
        // signal is forwarded and the manager decides whether a POST is needed.
        Assert.Equal(2, refreshCalls);
    }

    [Fact]
    public void Dispose_DetachesFromTheRenewalSignal()
    {
        var refresher = CreateRefresher();
        refresher.Dispose();

        _authState.Raise(a => a.OnRefreshNeeded += null);

        _tokenManager.Verify(m => m.RefreshAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RefreshSessionAsync_FailedRefresh_IsIsolatedAndLoggedAsWarning()
    {
        _tokenManager
            .Setup(m => m.RefreshAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));
        using var refresher = new ProactiveTokenRefresher(_authState.Object, _tokenManager.Object, _logger.Object);

        // Must not throw: the reactive 401 path repairs the session.
        await refresher.RefreshSessionAsync();

        _logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) => state.ToString()!.Contains("Proactive refresh failed")),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task RefreshSessionAsync_NoRenewableSession_DoesNotThrow()
    {
        _tokenManager
            .Setup(m => m.RefreshAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        using var refresher = new ProactiveTokenRefresher(_authState.Object, _tokenManager.Object, _logger.Object);

        // false is the normal outcome when another tab logged out (persisted head
        // cleared) or the head was rejected; the bridge must stay silent and alive.
        await refresher.RefreshSessionAsync();
    }
}
