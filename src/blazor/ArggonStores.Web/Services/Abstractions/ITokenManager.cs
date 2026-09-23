namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for client-side token lifecycle management: centralized refresh
/// orchestration (single-flight) and atomic token state mutation.
/// </summary>
public interface ITokenManager
{
    /// <summary>
    /// Refreshes the access token using the persisted refresh token
    /// (<c>pos_refresh_token</c>, the cross-tab single source of truth).
    /// Coordinated application-wide so only one POST to <c>/api/auth/refresh</c>
    /// is in flight at any time; concurrent callers share the in-flight result or
    /// skip the HTTP call when the tokens were already rotated while waiting.
    /// The persisted value is re-read before posting — and again after the lock —
    /// so a rotation performed by another tab is adopted instead of replayed from
    /// a stale in-memory copy (which would trigger server-side reuse detection and
    /// revoke the whole family). A result completing after a logout is discarded.
    /// </summary>
    /// <returns><c>true</c> when the caller holds a valid access token afterwards.</returns>
    Task<bool> RefreshAsync(CancellationToken ct = default);

    /// <summary>Atomically updates the stored access and refresh token pair.</summary>
    void UpdateTokens(string? accessToken, string? refreshToken);

    /// <summary>
    /// Invalidates the current session generation so any in-flight refresh
    /// result is discarded. Acquires the refresh lock, guaranteeing the
    /// invalidation cannot interleave with an in-flight refresh. Called on
    /// logout (local and remote).
    /// </summary>
    Task InvalidateSessionAsync();
}
