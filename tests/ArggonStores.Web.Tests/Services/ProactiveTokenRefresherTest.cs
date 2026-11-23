using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Moq;

namespace ArggonStores.Web.Tests.Services;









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



        await refresher.RefreshSessionAsync();
    }
}
