
namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for authentication state management with localStorage persistence
/// and reactive notifications via <see cref="OnChange"/>.
/// </summary>
public interface IAuthState : IDisposable, IAsyncDisposable
{
    /// <summary>Gets the currently authenticated user, or <c>null</c> if not authenticated.</summary>
    UserDto? User { get; }
    /// <summary>Gets the current JWT access token.</summary>
    string? AccessToken { get; }
    /// <summary>Gets the current refresh token.</summary>
    string? RefreshToken { get; }
    /// <summary>Gets the store ID associated with the current user.</summary>
    string? StoreId { get; }
    /// <summary>Gets whether the user is currently authenticated.</summary>
    bool IsAuthenticated { get; }
    /// <summary>Gets whether the current user has the Manager role.</summary>
    bool IsManager { get; }

    /// <summary>Fires when the auth state changes (login/logout/token refresh).</summary>
    event Action? OnChange;
    /// <summary>
    /// Fires when the session needs proactive renewal: the 75%-lifetime refresh
    /// timer, or a cross-tab <c>logged-in</c> signal received while no access
    /// token is held. The application's renewal bridge subscribes and performs
    /// the refresh through the token manager.
    /// </summary>
    event Action? OnRefreshNeeded;

    /// <summary>Loads persisted auth state from localStorage on app startup.</summary>
    Task InitializeAsync();
    /// <summary>Sets the authenticated session from a login response and persists tokens.</summary>
    Task LoginWithResponseAsync(LoginResponse response);
    /// <summary>
    /// Revokes the current persisted refresh head server-side through the token
    /// manager (lock-held, see <see cref="ITokenManager.RevokeCurrentHeadAsync"/>),
    /// then clears the auth state, removes tokens from localStorage, and fires
    /// <see cref="OnChange"/>.
    /// </summary>
    Task Logout();
    /// <summary>Schedules a token refresh after the specified delay.</summary>
    void ScheduleRefresh(TimeSpan delay);
    /// <summary>Cancels any pending token refresh.</summary>
    void CancelRefresh();
    /// <summary>Persists the refresh token to localStorage.</summary>
    Task PersistRefreshTokenAsync(string refreshToken);
    /// <summary>
    /// Reads the persisted refresh token (key <c>pos_refresh_token</c>) — the cross-tab
    /// single source of truth for renewal. Another tab may have rotated it since this
    /// tab last touched its in-memory copy, so renewal paths must read this value
    /// instead of the possibly stale <see cref="RefreshToken"/> property.
    /// </summary>
    /// <returns>
    /// The persisted token, or <c>null</c> when none is stored (e.g. a logout in
    /// another tab cleared it — an emptied store is authoritative and must not be
    /// overridden by the in-memory copy). Falls back to the in-memory value only when
    /// storage itself is unavailable (JS interop failure).
    /// </returns>
    Task<string?> GetPersistedRefreshTokenAsync();
    /// <summary>Returns the calculated delay before the access token expires.</summary>
    TimeSpan GetRefreshDelay();
}
