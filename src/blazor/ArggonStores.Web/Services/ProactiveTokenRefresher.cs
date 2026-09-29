using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// Subscriber that turns <see cref="IAuthState.OnRefreshNeeded"/> signals into an
/// actual renewal through the single-flight <see cref="ITokenManager"/> (which
/// POSTs <c>/api/auth/refresh</c> with the persisted refresh head). Both proactive
/// triggers raise that event: the 75%-lifetime refresh timer and the cross-tab
/// <c>logged-in</c> relay of a tab that holds no access token yet.
/// </summary>
/// <remarks>
/// Registered as a singleton and resolved once at startup (before
/// <see cref="IAuthState.InitializeAsync"/> schedules the boot restore's first
/// timer): it subscribes in the constructor and stays subscribed for the app
/// lifetime.
/// <para>
/// Failure policy: a proactive refresh that fails is deliberately isolated and
/// logged, never propagated — the signal is a fire-and-forget <see cref="Action"/>.
/// Local state is not cleared here either: the reactive 401 path
/// (<see cref="ApiClient"/>) owns logout + redirect, so the user is bounced exactly
/// once, on the next authenticated request, instead of from a background timer.
/// A <c>false</c> result is also the normal outcome when there is nothing to renew
/// (another tab logged out and cleared the persisted head), which must not
/// resurrect the session.
/// </para>
/// </remarks>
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

    /// <summary>
    /// Fire-and-forget entry point: the refresh runs on the async continuation so a
    /// slow or failing call can never block the timer/broadcast callback that raised
    /// the signal; <see cref="RefreshSessionAsync"/> owns the error handling.
    /// </summary>
    private void OnRefreshNeeded()
    {
        if (_disposed) return;
        _ = RefreshSessionAsync();
    }

    /// <summary>Renews the session through the token manager; never throws.</summary>
    internal async Task RefreshSessionAsync()
    {
        try
        {
            if (!await _tokenManager.RefreshAsync())
            {
                // No persisted head (e.g. a logout in another tab) or a rejected
                // head: leave state clearing to the reactive 401 path. Nothing is
                // resurrected from a stale in-memory token.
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
