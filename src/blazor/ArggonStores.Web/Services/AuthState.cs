using Microsoft.AspNetCore.Components;
using ArggonStores.Shared.Auth;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class AuthState : IAuthState, IAuthStateTokenMutator
{
    /// <summary>
    /// localStorage key of the persisted refresh token — the cross-tab single source
    /// of truth for renewal (the access token stays memory-only).
    /// </summary>
    internal const string RefreshTokenStorageKey = "pos_refresh_token";

    private readonly LocalStorage _storage;
    private readonly ITokenManager _tokenManager;
    private readonly IBroadcastChannelService _broadcastChannel;
    private readonly IQueryCacheService _queryCache;
    private readonly ILogger<AuthState> _logger;
    private Timer? _refreshTimer;
    private Action<string>? _onBroadcastMessage;
    private static readonly JsonWebTokenHandler _jwtHandler = new();

    public UserDto? User { get; private set; }
    public string? AccessToken { get; private set; }
    public string? RefreshToken { get; private set; }
    public string? StoreId { get; private set; }

    public event Action? OnChange;
    public event Action? OnRefreshNeeded;

    // AuthState makes no HTTP calls of its own: renewal and the logout revoke of the
    // current refresh head both run through the token manager's raw (unauthenticated)
    // HttpClient inside its single-flight lock.
    public AuthState(LocalStorage storage, ITokenManager tokenManager, IBroadcastChannelService broadcastChannel, IQueryCacheService queryCache, ILogger<AuthState> logger)
    {
        _storage = storage;
        _tokenManager = tokenManager;
        _broadcastChannel = broadcastChannel;
        _queryCache = queryCache;
        _logger = logger;
    }

    /// <inheritdoc cref="IAuthStateTokenMutator" />
    void IAuthStateTokenMutator.SetTokens(string? accessToken, string? refreshToken)
    {
        AccessToken = accessToken;
        RefreshToken = refreshToken;
    }

    private bool _initialized;

    // One-shot latch (task-remote-logout-stale-shell): set synchronously at the
    // entry of HandleRemoteLogoutAsync — before its first await — and consumed by
    // the boot-restore continuation below. The broadcast subscription is live
    // before the restore await, so a "logged-out" broadcast can land while the
    // boot restore is still in flight; without the latch, the restore's own
    // result (User/StoreId) would resurrect the session right after the remote
    // logout cleared it. Consumed exactly once, so a later re-initialization
    // (e.g. after a failed first boot) starts clean.
    private int _remoteLogoutHandled;

    public async Task InitializeAsync()
    {
        if (_initialized) return;

        try
        {
            await MigrateFromOldFormatAsync();
            _initialized = true;

            await _broadcastChannel.InitializeAsync();
            _onBroadcastMessage = (type) =>
            {
                if (type == "logged-out")
                {
                    _ = HandleRemoteLogoutAsync();
                }
                else if (type == "logged-in")
                {
                    _ = HandleRemoteLoginAsync();
                }
            };
            _broadcastChannel.OnMessage += _onBroadcastMessage;

            var refreshToken = await GetPersistedRefreshTokenAsync();
            if (!string.IsNullOrEmpty(refreshToken))
            {
                try
                {
                    // The boot restore is a proactive renewal like any other: it goes
                    // through the token manager's single-flight lock, so a cross-tab
                    // relay firing during boot adopts the rotation instead of
                    // replaying the same persisted head (a concurrent replay of the
                    // unrotated head trips server-side reuse detection and revokes
                    // the whole token family).
                    var refreshResponse = await _tokenManager.RefreshForRestoreAsync();
                    if (Interlocked.Exchange(ref _remoteLogoutHandled, 0) != 0)
                    {
                        // A "logged-out" broadcast raced the boot restore: the
                        // remote-logout path already revoked the head and cleared
                        // the session — the restore result must not resurrect it.
                        return;
                    }
                    if (refreshResponse is not null)
                    {
                        User = refreshResponse.User;
                        StoreId = User?.StoreId?.ToString();
                        NotifyStateChanged();
                    }
                    else
                    {
                        // task-unified-login-and-marketplace-header: state containers must not
                        // navigate. A stale token is cleared and the state notified; the POS
                        // layouts' own !IsAuthenticated guards route the user to /login, and
                        // public pages (PublicLayout bootstraps this container too) must stay
                        // where they are instead of being yanked to /login.
                        await ClearRefreshTokenAsync();
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _initialized = false;
                    _logger.LogWarning(ex, "Token refresh failed during initialization");
                    await ClearRefreshTokenAsync();
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            _initialized = false;
            _logger.LogWarning(ex, "Auth initialization failed");
        }
    }

    public async Task LoginWithResponseAsync(LoginResponse response)
    {
        _queryCache.ClearAll();

        // Persist the head before exposing it in memory (see InitializeAsync):
        // storage must never lag the in-memory copy.
        await PersistRefreshTokenAsync(response.RefreshToken);
        _tokenManager.UpdateTokens(response.AccessToken, response.RefreshToken);
        User = response.User;
        StoreId = response.User.StoreId?.ToString();

        ScheduleRefresh(GetRefreshDelay());

        NotifyStateChanged();

        await _broadcastChannel.PostMessageAsync("logged-in");
    }

    public async Task Logout()
    {
        // Revoke the CURRENT persisted head through the token manager's refresh
        // lock (bug-logout-revokes-a-stale-persisted-refresh-head): /api/auth/logout
        // is row-scoped, so a head read outside the lock can be stale the moment it
        // is sent — an in-flight rotation would turn the revoke into a server-side
        // no-op and the live head would survive logout. The lock-held revoke re-reads
        // storage after any in-flight rotation has applied and also invalidates the
        // session generation in the same critical section.
        await _tokenManager.RevokeCurrentHeadAsync();

        _queryCache.ClearAll();

        _tokenManager.UpdateTokens(null, null);
        User = null;
        StoreId = null;

        CancelRefresh();

        await ClearRefreshTokenAsync();
        await _storage.RemoveItemAsync("pos_token");
        await _storage.RemoveItemAsync("pos_user");

        NotifyStateChanged();

        await _broadcastChannel.PostMessageAsync("logged-out");
    }

    public bool IsAuthenticated => !string.IsNullOrEmpty(AccessToken);

    public bool IsManager => User?.Role == "Manager";

    public void ScheduleRefresh(TimeSpan delay)
    {
        _refreshTimer?.Dispose();
        _refreshTimer = new Timer(async _ =>
        {
            NotifyRefreshNeeded();
        }, null, delay, Timeout.InfiniteTimeSpan);
    }

    public void CancelRefresh()
    {
        _refreshTimer?.Dispose();
        _refreshTimer = null;
    }

    public async Task PersistRefreshTokenAsync(string refreshToken)
    {
        await _storage.SetItemAsync(RefreshTokenStorageKey, refreshToken);
    }

    /// <inheritdoc cref="IAuthState.GetPersistedRefreshTokenAsync" />
    public async Task<string?> GetPersistedRefreshTokenAsync()
    {
        try
        {
            var stored = await _storage.GetItemAsStringAsync(RefreshTokenStorageKey);
            // An existing-but-empty store is authoritative: another tab's logout
            // cleared it, so the in-memory copy must not resurrect the session.
            return string.IsNullOrEmpty(stored) ? null : stored;
        }
        catch (Exception ex)
        {
            // Storage unavailable (JS interop failure): fall back to the in-memory
            // copy so a transient storage error cannot strand a valid session.
            _logger.LogWarning(ex, "Could not read the persisted refresh token; using the in-memory value");
            return RefreshToken;
        }
    }

    private async Task ClearRefreshTokenAsync()
    {
        await _storage.RemoveItemAsync(RefreshTokenStorageKey);
    }

    private async Task MigrateFromOldFormatAsync()
    {
        var oldToken = await _storage.GetItemAsStringAsync("pos_token");
        if (!string.IsNullOrEmpty(oldToken))
        {
            await _storage.RemoveItemAsync("pos_token");
            await _storage.RemoveItemAsync("pos_user");
        }
    }

    /// <summary>
    /// Another tab signed in and persisted its refresh head: a tab that holds no
    /// access token renews its own session from that persisted head (the cross-tab
    /// single source of truth — access tokens are per-tab and are never broadcast).
    /// An already-authenticated tab keeps its own access token and does nothing.
    /// The persisted read falls back to the in-memory copy only when storage is
    /// unavailable, and an emptied store stays authoritative.
    /// </summary>
    private async Task HandleRemoteLoginAsync()
    {
        if (IsAuthenticated) return;

        var persistedRefreshToken = await GetPersistedRefreshTokenAsync();
        if (!string.IsNullOrEmpty(persistedRefreshToken))
        {
            NotifyRefreshNeeded();
        }
    }

    // task-remote-logout-stale-shell: this container stays navigation-free (see
    // InitializeAsync) — clearing the session and firing OnChange is the whole
    // contract. The POS/manager layouts' OnChange handlers turn the cleared state
    // into the same login redirect a local logout performs.
    private async Task HandleRemoteLogoutAsync()
    {
        // Flag before the first await (see the _remoteLogoutHandled latch): the
        // boot-restore continuation still waiting on RefreshForRestoreAsync must
        // observe the remote logout no matter how the two interleave.
        Volatile.Write(ref _remoteLogoutHandled, 1);

        _queryCache.ClearAll();

        // The originating tab revoked its snapshot of the head, but this tab may
        // hold a newer one (its own refresh raced the origin's revoke) — re-resolving
        // the current head under the refresh lock here closes that window. When the
        // head is already revoked or the store cleared, the revoke is a cheap no-op.
        await _tokenManager.RevokeCurrentHeadAsync();

        _tokenManager.UpdateTokens(null, null);
        User = null;
        StoreId = null;

        CancelRefresh();

        await ClearRefreshTokenAsync();
        await _storage.RemoveItemAsync("pos_token");
        await _storage.RemoveItemAsync("pos_user");

        NotifyStateChanged();
    }

    public TimeSpan GetRefreshDelay()
    {
        if (string.IsNullOrEmpty(AccessToken))
            return TimeSpan.FromHours(6);

        try
        {
            var token = _jwtHandler.ReadJsonWebToken(AccessToken);
            var expDate = token.ValidTo;
            if (expDate != DateTime.MinValue)
            {
                var remaining = expDate - DateTime.UtcNow;
                if (remaining > TimeSpan.Zero)
                {
                    var delay = remaining * 0.75;
                    if (delay > TimeSpan.Zero)
                        return delay;
                }
            }
        }
        catch (Exception ex)
        {
            // Deliberate swallow: token parse failures fall back to the default 6-hour
            // refresh delay — the token may simply be unreadable/expired locally.
            _logger.LogWarning(ex, "Could not compute refresh delay from access token; using default delay");
        }

        return TimeSpan.FromHours(6);
    }

    public void Dispose()
    {
        _refreshTimer?.Dispose();
        if (_onBroadcastMessage != null)
        {
            _broadcastChannel.OnMessage -= _onBroadcastMessage;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Dispose();
        await _broadcastChannel.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    // Error isolation (spec state-container-error-isolation-105): a throwing
    // subscriber must not break co-subscribers or propagate to the mutator.
    private void NotifyStateChanged() => GuardedOnChange.Invoke(OnChange, _logger, nameof(AuthState));

    // Same isolation for the silent-refresh hooks (broadcast "logged-in" relay and the
    // refresh timer): a throwing OnRefreshNeeded handler must not break co-subscribers
    // or crash the timer/broadcast callback.
    private void NotifyRefreshNeeded() => GuardedOnChange.Invoke(OnRefreshNeeded, _logger, nameof(AuthState));
}
