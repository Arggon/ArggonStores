using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;
























public sealed class ProactiveTokenRefresher : IDisposable
{
    private readonly IAuthState _authState;
    private readonly ITokenManager _tokenManager;
    private readonly ILogger<ProactiveTokenRefresher> _logger;
    private bool _disposed;

    public ProactiveTokenRefresher(IAuthState authState, ITokenManager tokenManager, ILogger<ProactiveTokenRefresher> logger)
    {
        _authState = authState;
        _tokenManager = tokenManager;
        _logger = logger;
        _authState.OnRefreshNeeded += OnRefreshNeeded;
    }






    private void OnRefreshNeeded()
    {
        if (_disposed) return;
        _ = RefreshSessionAsync();
    }


    internal async Task RefreshSessionAsync()
    {
        try
        {
            if (!await _tokenManager.RefreshAsync())
            {



                _logger.LogDebug("Proactive refresh skipped: no renewable session");
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Proactive refresh failed; the reactive 401 path will repair the session");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _authState.OnRefreshNeeded -= OnRefreshNeeded;
    }
}
