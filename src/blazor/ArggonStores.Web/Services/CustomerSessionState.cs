using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared.Auth;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Services;

/// <summary>
/// Customer (shopper) session container (openspec add-customer-checkout-profile,
/// tasks 2.1/2.2). The refresh token lives in an HttpOnly parent-domain cookie, so every
/// request here must include browser credentials (design D4) — the plain
/// <see cref="HttpClient"/> default of same-origin would silently drop the session and
/// antiforgery cookies on cross-subdomain storefronts. The access token is held in
/// memory only; a page reload simply re-runs the refresh exchange.
///
/// Bootstrap contract (bug-storefront-session-budgets-lockout): the exchange is skipped
/// entirely when the non-secret session hint cookie is absent (a guest), and a bootstrap
/// that could not complete for a transient reason (antiforgery/refresh budget exhausted,
/// API unreachable) is reported through <see cref="RestoreStatus"/> so the UI can show an
/// explicit retry path instead of silently rendering the guest gate.
/// </summary>
public class CustomerSessionState : CustomerHttpService, ICustomerSessionState
// This class IS the session itself; it overrides the base token resolvers so the
// shared SendAsync attaches its own AccessToken and antiforgery token.
{
    /// <summary>
    /// Message shown when the bootstrap could not complete and a retry may succeed
    /// (no server-provided reason was available).
    /// </summary>
    public const string DefaultRestoreErrorMessage =
        "No pudimos restaurar tu sesión. Revisa tu conexión e inténtalo de nuevo.";

    public CustomerSessionState(
        HttpClient httpClient,
        JsonSerializerOptions jsonOptions,
        ILogger<CustomerSessionState> logger,
        ISessionHint sessionHint)
        : base(httpClient, jsonOptions, logger)
    {
        _sessionHint = sessionHint;
    }

    private readonly ISessionHint _sessionHint;

    protected override string? GetBearerToken() => AccessToken;

    protected override async Task<string?> ResolveCsrfTokenAsync(CancellationToken ct)
        => await ResolveRequiredCsrfTokenAsync(IsAuthenticated, ct);

    public bool IsAuthenticated { get; private set; }

    public CustomerDto? Customer { get; private set; }

    public string? AccessToken { get; private set; }

    public CustomerSessionRestoreStatus RestoreStatus { get; private set; } = CustomerSessionRestoreStatus.NotAttempted;

    public string? RestoreError { get; private set; }

    public event Action? OnChange;

    private bool _initialized;

    // Serializes retries of a failed bootstrap; the initial bootstrap is guarded by
    // _initialized instead.
    private readonly SemaphoreSlim _restoreLock = new(1, 1);

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;

        await RestoreSessionAsync();
    }

    public async Task RetryRestoreAsync()
    {
        // Only a transient failure is retryable: a guest has nothing to restore and an
        // authenticated session is already live.
        if (RestoreStatus != CustomerSessionRestoreStatus.Failed)
            return;

        await _restoreLock.WaitAsync();
        try
        {
            // Re-check under the lock: a concurrent retry may have completed.
            if (RestoreStatus != CustomerSessionRestoreStatus.Failed)
                return;

            await RestoreSessionAsync();
        }
        finally
        {
            _restoreLock.Release();
        }
    }

    /// <summary>
    /// Runs the bootstrap exchange once. Sets <see cref="RestoreStatus"/> to
    /// <see cref="CustomerSessionRestoreStatus.Authenticated"/>, <c>Guest</c> (no hint,
    /// or the refresh was rejected) or <c>Failed</c> (transient: rate limit, server or
    /// network failure — a retry may succeed).
    /// </summary>
    private async Task RestoreSessionAsync()
    {
        // Guest fast path: the refresh cookie is HttpOnly, so the API writes a
        // non-secret hint cookie next to it. Without the hint there is no session to
        // restore, and the exchange is skipped — no rate-limit permits spent on a
        // guaranteed 401, no console noise (bug-storefront-session-budgets-lockout).
        if (!await _sessionHint.HasSessionHintAsync())
        {
            SetRestoreOutcome(CustomerSessionRestoreStatus.Guest, error: null);
            return;
        }

        try
        {
            var csrf = await FetchAntiforgeryTokenAsync(authenticated: false);
            if (csrf.Token is null)
            {
                // Transient: the antiforgery budget is exhausted, the API is
                // unreachable, or the token response was unusable. Keep the hint and
                // report a retryable failure instead of silently becoming a guest.
                Logger.LogWarning("Customer session restore paused: {Reason}", csrf.FailureMessage ?? "no antiforgery token");
                SetRestoreOutcome(CustomerSessionRestoreStatus.Failed, csrf.FailureMessage ?? DefaultRestoreErrorMessage);
                return;
            }

            var response = await SendAsync(HttpMethod.Post, "api/account/refresh", JsonContent.Create(new object(), options: JsonOptions), csrfToken: csrf.Token);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                // Expired/revoked/reused cookie: the API already cleared the session and
                // hint cookies, so this is a genuine guest, not a transient failure.
                SetRestoreOutcome(CustomerSessionRestoreStatus.Guest, error: null);
                return;
            }

            if (!response.IsSuccessStatusCode)
            {
                Logger.LogWarning("Customer session refresh answered {StatusCode}", response.StatusCode);
                SetRestoreOutcome(
                    CustomerSessionRestoreStatus.Failed,
                    await ReadServerErrorMessageAsync(response, ct: default) ?? DefaultRestoreErrorMessage);
                return;
            }

            var refresh = await ReadAsync<CustomerRefreshResponse>(response);
            if (refresh?.AccessToken is null or "")
            {
                SetRestoreOutcome(CustomerSessionRestoreStatus.Failed, DefaultRestoreErrorMessage);
                return;
            }

            AccessToken = refresh.AccessToken;
            Customer = refresh.Customer;

            try
            {
                // The profile is the pre-fill source of truth (task 2.2); the refresh
                // payload is the fallback if /me fails transiently.
                var me = await GetMeAsync();
                Customer = me ?? Customer;
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "GET /api/account/me failed after customer refresh; using the refresh payload profile.");
            }

            IsAuthenticated = true;
            SetRestoreOutcome(CustomerSessionRestoreStatus.Authenticated, error: null);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Customer session bootstrap failed; offering a retry instead of the guest gate.");
            SetRestoreOutcome(CustomerSessionRestoreStatus.Failed, DefaultRestoreErrorMessage);
        }
    }

    private void SetRestoreOutcome(CustomerSessionRestoreStatus status, string? error)
    {
        RestoreStatus = status;
        RestoreError = error;
        NotifyStateChanged();
    }

    /// <summary>
    /// Resolves the antiforgery token for a mutation; throws
    /// <see cref="CustomerCsrfUnavailableException"/> with the most specific available
    /// reason when it cannot be obtained, so callers never send a mutation that the API
    /// will reject as CSRF-less (which used to surface as "invalid credentials").
    /// </summary>
    private async Task<string> ResolveRequiredCsrfTokenAsync(bool authenticated, CancellationToken ct)
    {
        var csrf = await FetchAntiforgeryTokenAsync(authenticated, ct);
        if (csrf.Token is null)
            throw new CustomerCsrfUnavailableException(csrf.FailureMessage ?? CustomerHttpService.CsrfUnavailableMessage);
        return csrf.Token;
    }

    public async Task<string?> GetAntiforgeryTokenAsync(CancellationToken ct = default)
        => await ResolveRequiredCsrfTokenAsync(IsAuthenticated, ct);

    public void ApplySignIn(string accessToken, CustomerDto customer)
    {
        AccessToken = accessToken;
        Customer = customer;
        IsAuthenticated = true;
        RestoreStatus = CustomerSessionRestoreStatus.Authenticated;
        RestoreError = null;
        NotifyStateChanged();
    }

    public void UpdateCustomer(CustomerDto customer)
    {
        Customer = customer;
        NotifyStateChanged();
    }

    // Single-flight silent refresh (mirrors the staff TokenManager contract from
    // spec-session-persistence-100, adapted to the cookie transport): concurrent 401s
    // share one POST /api/account/refresh; late callers re-validate against the
    // observed token after the lock instead of issuing another refresh.
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    // Single entry point for both the interface (called by the derived clients) and
    // the base pipeline hook (this class's own authenticated calls).
    Task<bool> ICustomerSessionState.TrySilentRefreshAsync(CancellationToken ct)
        => TrySilentRefreshAsync(ct);

    protected override Task<bool> RefreshOnUnauthorizedAsync(CancellationToken ct)
        => TrySilentRefreshAsync(ct);

    public async Task<bool> TrySilentRefreshAsync(CancellationToken ct)
    {
        var observedToken = AccessToken;
        if (string.IsNullOrEmpty(observedToken))
            return false; // No held access token → guest 401s surface normally.

        await _refreshLock.WaitAsync(ct);
        try
        {
            // Post-lock re-validation: another caller refreshed while this one waited.
            if (!string.Equals(AccessToken, observedToken, StringComparison.Ordinal))
                return true;

            var csrf = await FetchAntiforgeryTokenAsync(authenticated: true, ct);
            if (csrf.Token is null)
            {
                SignOut();
                return false;
            }

            var response = await SendAsync(
                HttpMethod.Post,
                "api/account/refresh",
                JsonContent.Create(new object(), options: JsonOptions),
                csrfToken: csrf.Token);

            if (response.StatusCode != HttpStatusCode.OK)
            {
                // 401 (reuse detection / expired family) or rejection → guest state.
                SignOut();
                return false;
            }

            var refresh = await ReadAsync<CustomerRefreshResponse>(response);
            if (refresh?.AccessToken is null or "")
            {
                SignOut();
                return false;
            }

            AccessToken = refresh.AccessToken;
            Customer = refresh.Customer;
            RestoreStatus = CustomerSessionRestoreStatus.Authenticated;
            RestoreError = null;
            NotifyStateChanged();
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Mid-session customer refresh failed; signing out to the guest experience.");
            SignOut();
            return false;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public void SignOut()
    {
        var alreadyGuest = !IsAuthenticated && AccessToken is null && Customer is null;
        // A failed bootstrap leaves the container in limbo (no token held, no session):
        // signing out must still land in the guest state and clear the retry notice.
        if (alreadyGuest && RestoreStatus != CustomerSessionRestoreStatus.Failed)
            return; // Already guest — no spurious notifications.

        AccessToken = null;
        Customer = null;
        IsAuthenticated = false;
        RestoreStatus = CustomerSessionRestoreStatus.Guest;
        RestoreError = null;
        NotifyStateChanged();
    }

    // Session-expired hooks for the shared pipeline: this class derives from the base
    // too, so its own authenticated calls (/me, bootstrap) repair through the same
    // single-flight refresh and degrade to guest when it fails.
    protected override Task HandleSessionExpiredAsync(CancellationToken ct)
    {
        SignOut();
        return Task.CompletedTask;
    }

    // Error isolation (spec state-container-error-isolation-105): a throwing
    // subscriber must not break co-subscribers or propagate to the mutator.
    private void NotifyStateChanged() => GuardedOnChange.Invoke(OnChange, Logger, nameof(CustomerSessionState));

    /// <summary>
    /// Fetches the cookie+request antiforgery pair. Returns the failure reason instead
    /// of throwing so the bootstrap can classify it as a retryable pause; callers apply
    /// their own default message when the server provided none.
    /// </summary>
    private async Task<AntiforgeryFetch> FetchAntiforgeryTokenAsync(bool authenticated, CancellationToken ct = default)
    {
        // csrfToken: "" tells the shared SendAsync not to resolve a token — this call IS
        // the token fetch (avoids recursion).
        var response = await SendAsync(HttpMethod.Get, "api/account/antiforgery/token", content: null, ct: ct, accessToken: authenticated ? AccessToken : null, csrfToken: "");
        if (!response.IsSuccessStatusCode)
        {
            Logger.LogWarning("Antiforgery bootstrap answered {StatusCode}", response.StatusCode);
            return new AntiforgeryFetch(
                Token: null,
                FailureMessage: await ReadServerErrorMessageAsync(response, ct));
        }

        var token = (await ReadAsync<AntiforgeryTokenResponse>(response, ct))?.Token;
        return string.IsNullOrEmpty(token)
            ? new AntiforgeryFetch(null, FailureMessage: null)
            : new AntiforgeryFetch(token, FailureMessage: null);
    }

    /// <summary>Antiforgery token plus the reason when it could not be obtained.</summary>
    private readonly record struct AntiforgeryFetch(string? Token, string? FailureMessage);

    private async Task<CustomerDto?> GetMeAsync()
    {
        var response = await SendAsync(HttpMethod.Get, "api/account/me", content: null);
        if (!response.IsSuccessStatusCode)
            return null;
        return await ReadAsync<CustomerDto>(response);
    }
}

/// <summary>
/// Header names shared between the customer session and address services — keeps the
/// API controller's constant and the client literals from drifting apart.
/// </summary>
public static class AccountHeaderNames
{
    public const string Antiforgery = "X-CSRF-TOKEN";
}
