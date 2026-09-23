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
    /// (<see cref="RestoreStatus"/> is <see cref="CustomerSessionRestoreStatus.Failed"/>).
    /// No-op for a guest or an established session.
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
    /// callers share one refresh; returns true when a fresh token is available.
    /// </summary>
    Task<bool> TrySilentRefreshAsync(CancellationToken ct = default);

    /// <summary>
    /// Clears the in-memory session and returns to the guest state (raised through
    /// <see cref="OnChange"/>). Called when a mid-session refresh fails — the shopper
    /// continues with the normal unauthenticated UX instead of a stuck session.
    /// </summary>
    void SignOut();
}
