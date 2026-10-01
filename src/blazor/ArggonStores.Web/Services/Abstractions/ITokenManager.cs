using ArggonStores.Shared.Auth;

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

    /// <summary>
    /// The boot restore's renewal entry: the exact single-flight sequence as
    /// <see cref="RefreshAsync"/> (persisted head re-read before and after the
    /// lock, rotation adopted instead of replayed, logout generation discarded),
    /// returning the deserialized refresh payload so the boot path can hydrate
    /// its user. Null means no renewable state: nothing persisted, the POST was
    /// rejected, or a logout raced the refresh — the boot caller then clears the
    /// persisted head, exactly as it does today on a failed restore.
    /// </summary>
    Task<RefreshResponse?> RefreshForRestoreAsync(CancellationToken ct = default);

    /// <summary>Atomically updates the stored access and refresh token pair.</summary>
    void UpdateTokens(string? accessToken, string? refreshToken);

    /// <summary>
    /// Revokes the CURRENT persisted refresh head server-side and invalidates the
    /// session generation, inside one critical section of the refresh single-flight
    /// lock. Reads the persisted head (<c>pos_refresh_token</c>) while holding the
    /// same lock that serializes renewals, so an in-flight refresh can never make
    /// the revoke stale: either the rotation completes first (the revoke then
    /// presents the rotated head — the only head the row-scoped
    /// <c>/api/auth/logout</c> contract will actually kill) or the logout completes
    /// first (a later refresh re-reads the cleared store and never POSTs).
    /// Best-effort: storage/HTTP failures are logged, never thrown, so the caller's
    /// local logout always completes. Called on local logout and on remote-tab logout.
    /// </summary>
    Task RevokeCurrentHeadAsync();

    /// <summary>
    /// Invalidates the current session generation so any in-flight refresh
    /// result is discarded. Acquires the refresh lock, guaranteeing the
    /// invalidation cannot interleave with an in-flight refresh. Called on
    /// logout (local and remote).
    /// </summary>
    Task InvalidateSessionAsync();
}
