using ArggonStores.Shared.Auth;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Customer (shopper) session state for the storefront (openspec
/// add-customer-checkout-profile, tasks 2.1/2.2). Distinct from <see cref="IAuthState"/>
/// (staff/POS tokens): the customer session bootstraps from the HttpOnly parent-domain
/// refresh cookie via <c>POST /api/account/refresh</c> and holds the short-lived access
/// JWT in memory only. Shared by the storefront header and checkout so both render from
/// the same state.
/// </summary>
public interface ICustomerSessionState
{
    /// <summary>Whether a customer session was established (refresh cookie was valid).</summary>
    bool IsAuthenticated { get; }

    /// <summary>Authenticated customer profile, or null for guests.</summary>
    CustomerDto? Customer { get; }

    /// <summary>
    /// In-memory customer access token (never persisted). Consumed by the cart sync so the
    /// API stamps the server cart with the customer id (design D3).
    /// </summary>
    string? AccessToken { get; }

    /// <summary>Raised when the session state changes (authenticated ⇄ guest).</summary>
    event Action? OnChange;

    /// <summary>
    /// Outcome of the last bootstrap attempt. <see cref="CustomerSessionRestoreStatus.Failed"/>
    /// means the session may still be alive but the exchange could not run (e.g. the
    /// antiforgery/refresh budget was exhausted): the UI SHALL offer a retry instead of
    /// silently presenting the guest experience.
    /// </summary>
    CustomerSessionRestoreStatus RestoreStatus { get; }

    /// <summary>
    /// Human-readable reason when <see cref="RestoreStatus"/> is
    /// <see cref="CustomerSessionRestoreStatus.Failed"/> (the server's message when it
    /// provided one); null otherwise.
    /// </summary>
    string? RestoreError { get; }

    /// <summary>
    /// Bootstraps the session once per app lifetime: when the non-secret session hint
    /// cookie is absent the visitor is a guest and NO request is issued (no rate-limit
    /// permits spent, no 401 noise); otherwise it fetches an antiforgery token
    /// (credentials included so the antiforgery cookie flows) and exchanges the refresh
    /// cookie for an access token. A 401 leaves the guest state; a transient failure
    /// (rate limit, server/network error) leaves <see cref="RestoreStatus"/> as
    /// <see cref="CustomerSessionRestoreStatus.Failed"/> with
    /// <see cref="RestoreError"/> set.
    /// </summary>
    Task InitializeAsync();

    /// <summary>
    /// Re-runs the bootstrap after a transient failure
    /// (<see cref="CustomerSessionRestoreStatus.Failed"/>). No-op for a guest; a
    /// session already established through a successful exchange is not re-bootstrapped
    /// (the single Failed-while-authenticated combination — a recoverable mid-session
    /// refresh failure, task-mid-session-refresh-csrf-signout — is exactly the state
    /// this retry recovers).
    /// </summary>
    Task RetryRestoreAsync();

    /// <summary>
    /// Fetches a fresh antiforgery token pair for /api/account mutations. Sent with the
    /// Authorization header when authenticated (the server binds tokens to the user) and
    /// with browser credentials included so the antiforgery cookie round-trips. Throws
    /// <see cref="CustomerCsrfUnavailableException"/> when the pair cannot be obtained —
    /// a mutation must never be sent without it (the API would reject it as a CSRF
    /// failure, which used to surface as "invalid credentials").
    /// </summary>
    Task<string?> GetAntiforgeryTokenAsync(CancellationToken ct = default);

    /// <summary>
    /// Adopts a session established through POST /api/account/login (the accounts-host
    /// sign-in panel, task 3.4): stores the access token in memory and the profile.
    /// The refresh cookie itself is set by the API response.
    /// </summary>
    void ApplySignIn(string accessToken, CustomerDto customer);

    /// <summary>Replaces the cached profile after a successful profile update (task 3.1).</summary>
    void UpdateCustomer(CustomerDto customer);

    /// <summary>
    /// Single-flight mid-session renewal (mirrors the staff silent-refresh contract of
    /// spec-session-persistence-100): exchanges the HttpOnly refresh cookie at
    /// <c>POST /api/account/refresh</c> and adopts the new access token. Concurrent
    /// callers share one refresh; returns true when a fresh token is available. Renewals
    /// are additionally serialized browser-wide behind the platform cross-tab mutex when
    /// it is available (task-spec130-crosstab-scenario): the HttpOnly cookie is the only
    /// cross-tab observable, and presenting the cookie another tab just rotated is the
    /// replay that trips reuse detection and revokes the whole customer family. When the
    /// platform mutex is unavailable the renewal degrades to the pre-mutex behavior — it
    /// never fails or deadlocks because of the lock. A
    /// CSRF-shaped failure (stale/unavailable antiforgery pair) is retried once with a
    /// fresh token; only a genuine rejection of the refresh token (401) ends the
    /// session — every other failure leaves the session in place with
    /// <see cref="IsRefreshFailureRecoverable"/> set and the recoverable notice in
    /// <see cref="RestoreStatus"/>/<see cref="RestoreError"/>
    /// (task-mid-session-refresh-csrf-signout).
    /// </summary>
    Task<bool> TrySilentRefreshAsync(CancellationToken ct = default);

    /// <summary>
    /// Whether the most recent mid-session silent-refresh attempt failed for a
    /// recoverable reason (stale or unavailable antiforgery pair, rate limit, server or
    /// network error) while the refresh cookie is still valid. The shared pipeline's
    /// session-expired hook SHALL NOT sign the session out for such a failure
    /// (task-mid-session-refresh-csrf-signout): the shopper keeps the session and the
    /// next refresh attempt — or an explicit restore retry — recovers it. Only a
    /// genuine rejection of the refresh token (401) ends the session.
    /// </summary>
    bool IsRefreshFailureRecoverable { get; }

    /// <summary>
    /// User-facing sign-out shared by every customer entry point (header and mobile
    /// drawer). POSTs <c>/api/account/logout</c> so the API revokes the refresh family
    /// and deletes the HttpOnly session cookie together with the session hint, then
    /// clears the in-memory session. Best-effort: a transport or CSRF failure is logged
    /// and the local session is still cleared. A reload after this call must stay
    /// signed out — <see cref="SignOut"/> alone leaves the cookies, and the next hard
    /// load exchanges them back into a session.
    /// </summary>
    Task LogoutAsync(CancellationToken ct = default);

    /// <summary>
    /// Clears the in-memory session and returns to the guest state (raised through
    /// <see cref="OnChange"/>). Called when a mid-session refresh is genuinely rejected
    /// (401: expired, revoked or reused refresh family — the API clears the session
    /// cookies too) — the shopper continues with the normal unauthenticated UX.
    /// Does not call the server: the cookies are already gone on that path. A click
    /// on "Cerrar sesión" must use <see cref="LogoutAsync"/> instead.
    /// </summary>
    void SignOut();
}
