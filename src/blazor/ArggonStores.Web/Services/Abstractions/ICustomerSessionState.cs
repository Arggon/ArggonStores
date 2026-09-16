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
    /// Bootstraps the session once per app lifetime: fetches an antiforgery token
    /// (credentials included so the antiforgery cookie flows), then exchanges the
    /// refresh cookie for an access token. A 401/failure leaves the guest state.
    /// </summary>
    Task InitializeAsync();

    /// <summary>
    /// Fetches a fresh antiforgery token pair for /api/account mutations. Sent with the
    /// Authorization header when authenticated (the server binds tokens to the user) and
    /// with browser credentials included so the antiforgery cookie round-trips.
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
