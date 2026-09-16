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
/// </summary>
public class CustomerSessionState : CustomerHttpService, ICustomerSessionState
// This class IS the session itself; it overrides the base token resolvers so the
// shared SendAsync attaches its own AccessToken and antiforgery token.
{
    public CustomerSessionState(
        HttpClient httpClient,
        JsonSerializerOptions jsonOptions,
        ILogger<CustomerSessionState> logger)
        : base(httpClient, jsonOptions, logger)
    {
    }

    protected override string? GetBearerToken() => AccessToken;

    protected override async Task<string?> ResolveCsrfTokenAsync(CancellationToken ct)
        => (await FetchAntiforgeryTokenAsync(IsAuthenticated))?.Token;

    public bool IsAuthenticated { get; private set; }

    public CustomerDto? Customer { get; private set; }

    public string? AccessToken { get; private set; }

    public event Action? OnChange;

    private bool _initialized;

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;

        try
        {
            var csrf = await FetchAntiforgeryTokenAsync(authenticated: false);
            if (csrf?.Token is null)
                return; // Guest: no antiforgery pair, nothing to refresh with.

            var response = await SendAsync(HttpMethod.Post, "api/account/refresh", JsonContent.Create(new object(), options: JsonOptions), csrfToken: csrf.Token);
            if (response.StatusCode != HttpStatusCode.OK)
                return; // 401 or other rejection → guest experience (task 2.1).

            var refresh = await ReadAsync<CustomerRefreshResponse>(response);
            if (refresh?.AccessToken is null or "")
                return;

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
            NotifyStateChanged();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Customer session bootstrap failed; continuing as guest.");
        }
    }

    public async Task<string?> GetAntiforgeryTokenAsync(CancellationToken ct = default)
        => (await FetchAntiforgeryTokenAsync(IsAuthenticated))?.Token;

    public void ApplySignIn(string accessToken, CustomerDto customer)
    {
        AccessToken = accessToken;
        Customer = customer;
        IsAuthenticated = true;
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

            var csrf = await FetchAntiforgeryTokenAsync(authenticated: true);
            if (csrf?.Token is null)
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
        if (!IsAuthenticated && AccessToken is null && Customer is null)
            return; // Already guest — no spurious notifications.

        AccessToken = null;
        Customer = null;
        IsAuthenticated = false;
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

    private async Task<AntiforgeryTokenResponse?> FetchAntiforgeryTokenAsync(bool authenticated)
    {
        // csrfToken: "" tells the shared SendAsync not to resolve a token — this call IS
        // the token fetch (avoids recursion).
        var response = await SendAsync(HttpMethod.Get, "api/account/antiforgery/token", content: null, accessToken: authenticated ? AccessToken : null, csrfToken: "");
        if (!response.IsSuccessStatusCode)
            return null;
        return await ReadAsync<AntiforgeryTokenResponse>(response);
    }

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
