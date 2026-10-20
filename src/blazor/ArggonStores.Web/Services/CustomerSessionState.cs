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
///
/// Mid-session refresh contract (task-mid-session-refresh-csrf-signout): a CSRF-shaped
/// failure (stale/unavailable antiforgery pair) is retried once with a fresh token; any
/// other non-401 failure (rate limit, server or network error) is reported as a
/// recoverable notice — the session and its still-valid refresh cookie are kept. Only a
/// genuine rejection of the refresh token (401) ends the session.
///
/// Cross-tab renewal contract (task-spec130-crosstab-scenario): the session cookie is the
/// only cross-tab observable (it is HttpOnly, so unlike the staff
/// <c>pos_refresh_token</c> a tab cannot even detect that a sibling tab rotated it), and
/// a replayed cookie is the one input that trips the server's reuse detection and
/// revokes the whole customer family — the shopper is signed out of every tab at once.
/// Every renewal exchange therefore runs inside the cross-tab Web Locks mutex
/// (<see cref="ICrossTabLockService"/>), so a queued tab always presents the cookie the
/// previous tab rotated to. When the platform mutex is unavailable the renewal degrades
/// to the pre-mutex behavior (see <see cref="ICrossTabLockService"/>): it never fails or
/// deadlocks because of the lock.
/// </summary>
public class CustomerSessionState : CustomerHttpService, ICustomerSessionState
// This class IS the session itself; it overrides the base token resolvers so the
// shared SendAsync attaches its own AccessToken and antiforgery token.
{
    /// <summary>
    /// Name of the cross-tab renewal mutex. Web Locks are scoped per origin and browser
    /// profile — exactly the scope that shares the HttpOnly session cookie — so one name
    /// is enough. Distinct from the staff <see cref="TokenManager"/> lock: the two token
    /// families are independent and must not serialize against each other.
    /// </summary>
    private const string CrossTabRefreshLockName = "arggonstores:auth:customer-refresh";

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
        ISessionHint sessionHint,
        ICrossTabLockService crossTabLock)
        : base(httpClient, jsonOptions, logger)
    {
        _sessionHint = sessionHint;
        _crossTabLock = crossTabLock;
    }

    private readonly ISessionHint _sessionHint;
    private readonly ICrossTabLockService _crossTabLock;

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
        // Only a transient failure is retryable: a guest has nothing to restore. An
        // established session normally never reaches the Failed status — the one
        // exception is a recoverable mid-session refresh failure
        // (task-mid-session-refresh-csrf-signout), which this retry recovers.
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
            // Captured from inside the mutex callback: when the pair could not be
            // fetched the response is null and this carries the server's reason.
            AntiforgeryFetch csrf = default;
            // The exchange is the cross-tab race point: two tabs hard-loading in the
            // same instant would otherwise both present the same cookie value, and the
            // second presentation is a replay of the token the first one rotated —
            // reuse detection revokes the whole customer family. Inside the mutex the
            // queued tab's POST reads the rotated cookie (the browser applies the first
            // response's Set-Cookie before the mutex releases), so every presentation is
            // of the current head. The antiforgery pair fetch rides inside the same
            // critical section: the pair is browser-wide (cookie + request token), so a
            // sibling tab fetching its own pair between this tab's fetch and POST would
            // clobber the pair and 400 the exchange.
            var response = await _crossTabLock.ExecuteWithLockAsync(
                CrossTabRefreshLockName,
                async () =>
                {
                    csrf = await FetchAntiforgeryTokenAsync(authenticated: false);
                    if (csrf.Token is null)
                        return null;

                    return await SendAsync(
                        HttpMethod.Post,
                        "api/account/refresh",
                        JsonContent.Create(new object(), options: JsonOptions),
                        csrfToken: csrf.Token);
                });

            if (response is null)
            {
                // Transient: the antiforgery budget is exhausted, the API is
                // unreachable, or the token response was unusable. Keep the hint and
                // report a retryable failure instead of silently becoming a guest.
                Logger.LogWarning("Customer session restore paused: {Reason}", csrf.FailureMessage ?? "no antiforgery token");
                SetRestoreOutcome(CustomerSessionRestoreStatus.Failed, csrf.FailureMessage ?? DefaultRestoreErrorMessage);
                return;
            }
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

            // A successful exchange (bootstrap or retry) leaves the session healthy:
            // any earlier recoverable classification is obsolete.
            _refreshFailureRecoverable = false;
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
        // A fresh session starts clean: a recoverable classification from a previous
        // session episode must never suppress a later sign-out.
        _refreshFailureRecoverable = false;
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

    // Classification of the most recent refresh attempt (one attempt per flag
    // lifetime: reset at the start of every locked attempt). True means the failure
    // was a recoverable environment condition (CSRF pair stale/unavailable, rate
    // limit, server or network error) while the refresh cookie is still valid: the
    // pipeline's session-expired hooks must keep the session instead of tearing it
    // down (task-mid-session-refresh-csrf-signout). Only a genuine 401 rejection
    // ends the session.
    private volatile bool _refreshFailureRecoverable;

    /// <inheritdoc />
    public bool IsRefreshFailureRecoverable => _refreshFailureRecoverable;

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

        // Cross-tab mutex first, then the in-tab single-flight lock — the same order as
        // the staff TokenManager renewal funnel (cross-tab → in-tab, never reversed), so
        // the lock ordering never inverts with any path that takes only the in-tab lock.
        // Inside the mutex, a renewal in another tab has fully landed before this one
        // runs: its Set-Cookie is applied browser-wide, so this tab's exchange presents
        // the rotated cookie instead of replaying the one it observed at entry.
        return await _crossTabLock.ExecuteWithLockAsync(
            CrossTabRefreshLockName,
            () => TrySilentRefreshUnderMutexAsync(observedToken, ct));
    }

    /// <summary>
    /// The renewal attempt proper: in-tab single-flight, then the post-lock
    /// re-validation and the exchange. Runs inside the cross-tab mutex.
    /// </summary>
    private async Task<bool> TrySilentRefreshUnderMutexAsync(string observedToken, CancellationToken ct)
    {
        await _refreshLock.WaitAsync(ct);
        try
        {
            // Post-lock re-validation: another caller refreshed while this one waited.
            if (!string.Equals(AccessToken, observedToken, StringComparison.Ordinal))
                return true;

            // The flag classifies exactly one attempt: every attempt starts clean, so
            // a stale recoverable classification can never suppress a later sign-out.
            _refreshFailureRecoverable = false;

            var response = await ExchangeRefreshAsync(ct);

            // A CSRF-shaped failure (no antiforgery token, or the endpoint's 400 — the
            // antiforgery filter is the only 400 producer on refresh) is an environment
            // condition, not an auth rejection: fetch a FRESH token and retry the
            // exchange exactly once. Never a loop (task-mid-session-refresh-csrf-signout).
            if (IsCsrfShapedFailure(response))
                response = await ExchangeRefreshAsync(ct);

            if (response is null || !response.IsSuccessStatusCode)
            {
                if (response?.StatusCode == HttpStatusCode.Unauthorized)
                {
                    // 401 (reuse detection / expired family) → genuine auth rejection:
                    // the API already cleared the session and hint cookies, so the
                    // session ends (behavior unchanged).
                    SignOut();
                    return false;
                }

                // Everything else (429, 5xx, or no token twice) is a retryable
                // environment condition: report the recoverable notice and KEEP the
                // session — the refresh cookie may still be perfectly valid, so a
                // silent sign-out would punish the shopper for an infrastructure hiccup.
                await ReportRecoverableRefreshFailureAsync(response, ct);
                return false;
            }

            var refresh = await ReadAsync<CustomerRefreshResponse>(response);
            if (refresh?.AccessToken is null or "")
            {
                // A 200 without a usable token is a server glitch, not an auth
                // rejection — recoverable, not a session kill.
                await ReportRecoverableRefreshFailureAsync(response, ct);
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
            // The API was unreachable mid-exchange: the refresh cookie is untouched,
            // so this is recoverable too — never a silent sign-out while the session
            // cookie is valid (task-mid-session-refresh-csrf-signout).
            _refreshFailureRecoverable = true;
            Logger.LogWarning(ex, "Mid-session customer refresh could not reach the API; keeping the session with a recoverable notice.");
            RestoreStatus = CustomerSessionRestoreStatus.Failed;
            RestoreError = DefaultRestoreErrorMessage;
            NotifyStateChanged();
            return false;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    /// <summary>
    /// One refresh attempt: fetch the antiforgery pair, then POST the exchange with it.
    /// Returns null when the pair could not be obtained (the POST must never be sent
    /// without it — the API would reject it as a CSRF failure).
    /// </summary>
    private async Task<HttpResponseMessage?> ExchangeRefreshAsync(CancellationToken ct)
    {
        var csrf = await FetchAntiforgeryTokenAsync(authenticated: true, ct);
        if (csrf.Token is null)
            return null;

        return await SendAsync(
            HttpMethod.Post,
            "api/account/refresh",
            JsonContent.Create(new object(), options: JsonOptions),
            csrfToken: csrf.Token);
    }

    /// <summary>
    /// The refresh endpoint's CSRF-shaped failures: no antiforgery token could be
    /// fetched (null response), or the exchange answered 400 —
    /// <c>ValidateCustomerAntiforgery</c> ("Missing or invalid antiforgery token.") is
    /// the endpoint's only 400 producer, so 400 means the pair had gone stale.
    /// </summary>
    private static bool IsCsrfShapedFailure(HttpResponseMessage? response) =>
        response is null || response.StatusCode == HttpStatusCode.BadRequest;

    /// <summary>
    /// Classifies a refresh failure as recoverable: the session (and its still-valid
    /// refresh cookie) is retained, the recoverable notice is surfaced through
    /// <see cref="RestoreStatus"/>/<see cref="RestoreError"/>, and the shared
    /// pipeline's session-expired hooks (which consult
    /// <see cref="IsRefreshFailureRecoverable"/>) keep the session instead of
    /// degrading it to guest.
    /// </summary>
    private async Task ReportRecoverableRefreshFailureAsync(HttpResponseMessage? response, CancellationToken ct)
    {
        _refreshFailureRecoverable = true;
        var message = response is null ? null : await ReadServerErrorMessageAsync(response, ct);
        Logger.LogWarning("Mid-session customer refresh deferred (recoverable): {Reason}", message ?? "transient failure");
        RestoreStatus = CustomerSessionRestoreStatus.Failed;
        RestoreError = message ?? DefaultRestoreErrorMessage;
        NotifyStateChanged();
    }

    public async Task LogoutAsync(CancellationToken ct = default)
    {
        try
        {
            // The access token has to still be on the request: /api/account/logout is
            // authorized, and it is the only call that can delete the HttpOnly refresh
            // cookie and the session hint. Clearing memory first would leave both, and
            // the next hard load would exchange them back into a session.
            if (IsAuthenticated && !string.IsNullOrEmpty(AccessToken))
                await RevokeServerSessionAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Same best-effort contract as the staff revoke: the click still lands
            // on the guest header even when the API cannot be reached.
            Logger.LogWarning(ex, "Customer logout could not reach the API; continuing local sign-out");
        }
        finally
        {
            SignOut();
        }
    }

    /// <summary>
    /// POST /api/account/logout with the current bearer and a fresh antiforgery token.
    /// Browser credentials are included by <see cref="CustomerHttpService.SendAsync"/>,
    /// so the response's Set-Cookie deletes are applied. A non-success status is logged
    /// and does not throw — <see cref="LogoutAsync"/> still clears the local session.
    /// </summary>
    private async Task RevokeServerSessionAsync(CancellationToken ct)
    {
        var response = await SendAsync(HttpMethod.Post, "api/account/logout", content: null, ct);
        if (!response.IsSuccessStatusCode)
        {
            Logger.LogWarning(
                "Customer logout answered {StatusCode}; the local session is still cleared",
                (int)response.StatusCode);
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
    // single-flight refresh. A refresh failure classified recoverable keeps the
    // session (the hook runs right after that attempt returned false); only a
    // terminal failure — which already signed out inside TrySilentRefreshAsync, and
    // the retried-request-401-again case — degrades to guest.
    protected override Task HandleSessionExpiredAsync(CancellationToken ct)
    {
        if (!_refreshFailureRecoverable)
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
