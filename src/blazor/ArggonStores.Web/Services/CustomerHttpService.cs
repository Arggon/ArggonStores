using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.WebAssembly.Http;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Services;

/// <summary>
/// Error surfaced from a /api/account call, carrying the server-provided message
/// (e.g. "The current password is incorrect.") for inline display on the account pages.
/// The single exception type used across all customer HTTP clients.
/// </summary>
/// <remarks>
/// Carries the HTTP status when the failure was an HTTP error response
/// (bug-misleading-failure-states): callers must be able to tell a server-side
/// failure (5xx) apart from a credential rejection (401/400) — reporting
/// "invalid credentials" for a 500 is a lie. Null for non-HTTP failures
/// (payload deserialization of a success response).
/// </remarks>
public class CustomerApiException(string message, int? statusCode = null) : Exception(message)
{
    public int? StatusCode { get; } = statusCode;
}

/// <summary>
/// Raised when the antiforgery token required for a customer mutation could not be
/// obtained (the antiforgery budget answered 429, the API is unreachable, or the token
/// response was empty). The mutation never reached the endpoint, so this is NOT an
/// invalid-credentials failure: callers must surface the retry hint instead of
/// "invalid credentials", and must not fall back to another sign-in backend
/// (bug-storefront-session-budgets-lockout).
/// </summary>
public sealed class CustomerCsrfUnavailableException(string message) : CustomerApiException(message);

/// <summary>
/// Shared HTTP plumbing for the customer (shopper) clients — <see cref="CustomerSessionState"/>,
/// <see cref="AddressService"/> and <see cref="CustomerAccountClient"/> (openspec
/// add-customer-checkout-profile, review F4). Every request includes browser credentials
/// (the session and antiforgery cookies are HttpOnly parent-domain cookies that the plain
/// HttpClient same-origin default would silently drop on cross-subdomain storefronts) and
/// carries the customer bearer token plus the antiforgery header. Derived services supply
/// the two tokens through <see cref="GetBearerToken"/> / <see cref="ResolveCsrfTokenAsync"/>;
/// for the clients that hold an <see cref="ICustomerSessionState"/> the token is always
/// obtained through the session state (its <c>GetAntiforgeryTokenAsync</c> is the shared
/// source of the antiforgery token).
/// </summary>
public abstract class CustomerHttpService(
    HttpClient httpClient,
    JsonSerializerOptions jsonOptions,
    ILogger logger)
{
    protected HttpClient HttpClient { get; } = httpClient;
    protected JsonSerializerOptions JsonOptions { get; } = jsonOptions;
    protected ILogger Logger { get; } = logger;

    /// <summary>Bearer access token to attach, or null for anonymous calls.</summary>
    protected virtual string? GetBearerToken() => null;

    /// <summary>Antiforgery token to echo in the X-CSRF-TOKEN header, or null.</summary>
    protected virtual Task<string?> ResolveCsrfTokenAsync(CancellationToken ct)
        => Task.FromResult<string?>(null);

    /// <summary>
    /// Single-flight silent refresh attempted on a 401 for an authenticated call
    /// (mirrors the staff <c>TokenManager</c>/<c>ApiClient</c> contract from
    /// spec-session-persistence-100, adapted to the customer cookie transport).
    /// Returns true when a new access token is available and the original request
    /// should be retried once. The base implementation never refreshes.
    /// </summary>
    protected virtual Task<bool> RefreshOnUnauthorizedAsync(CancellationToken ct)
        => Task.FromResult(false);

    /// <summary>
    /// Invoked when a 401 could not be repaired (refresh failed, or the retried
    /// request was 401 again). Derived sessions transition to the signed-out state;
    /// the 401 response itself is still returned so the caller surfaces its normal
    /// error path (customers fall back to the guest UX — no /login redirect). A derived
    /// session MAY keep the session when the refresh failure was classified recoverable
    /// (a transient environment condition — stale/unavailable CSRF pair, rate limit,
    /// server or network error — with the refresh cookie still valid):
    /// <see cref="ICustomerSessionState.IsRefreshFailureRecoverable"/> carries that
    /// classification (task-mid-session-refresh-csrf-signout).
    /// </summary>
    protected virtual Task HandleSessionExpiredAsync(CancellationToken ct)
        => Task.CompletedTask;

    protected async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string endpoint,
        HttpContent? content,
        CancellationToken ct = default,
        string? csrfToken = null,
        string? accessToken = null)
    {
        var token = accessToken ?? GetBearerToken();
        var response = await SendCoreAsync(method, endpoint, content, token, csrfToken, ct);

        // Silent 401 handling (mirrors spec-session-persistence-100): only intercept
        // when a bearer token was actually held (guest 401s surface normally), and
        // never for the session endpoints themselves — a failed refresh call or an
        // antiforgery bootstrap must not re-enter the refresh path.
        if (response.StatusCode == HttpStatusCode.Unauthorized
            && !string.IsNullOrEmpty(token)
            && !IsSessionEndpoint(endpoint))
        {
            if (await RefreshOnUnauthorizedAsync(ct))
            {
                // Retry once with the renewed token (GetBearerToken() now returns the
                // fresh value); re-resolve the antiforgery token — the old pair may
                // have been rotated with the session.
                response = await SendCoreAsync(method, endpoint, content, accessToken ?? GetBearerToken(), csrfToken, ct);
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                    await HandleSessionExpiredAsync(ct);
            }
            else
            {
                await HandleSessionExpiredAsync(ct);
            }
        }

        return response;
    }

    private async Task<HttpResponseMessage> SendCoreAsync(
        HttpMethod method,
        string endpoint,
        HttpContent? content,
        string? token,
        string? csrfToken,
        CancellationToken ct)
    {
        var request = new HttpRequestMessage(method, endpoint) { Content = content };
        // The session and antiforgery cookies are HttpOnly parent-domain cookies: without
        // Include they never reach the API from a storefront subdomain (design D3/D4).
        request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);

        if (!string.IsNullOrEmpty(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // The API validates antiforgery on mutations only (ValidateCustomerAntiforgery);
        // resolving a token for reads burned the antiforgery budget on every GET
        // (bug-storefront-session-budgets-lockout). An empty csrfToken ("") still means
        // "no header" — the sentinel the antiforgery bootstrap itself passes.
        var csrf = csrfToken;
        if (RequiresAntiforgery(method))
        {
            csrf ??= await ResolveCsrfTokenAsync(ct);
            if (string.IsNullOrEmpty(csrf))
                throw new CustomerCsrfUnavailableException(CsrfUnavailableMessage);
        }

        if (!string.IsNullOrEmpty(csrf))
            request.Headers.Add(AccountHeaderNames.Antiforgery, csrf);

        return await HttpClient.SendAsync(request, ct);
    }

    /// <summary>
    /// Mutating methods carry the antiforgery header; safe methods (GET/HEAD/OPTIONS) are
    /// never validated for it, so they must not spend a token.
    /// </summary>
    private static bool RequiresAntiforgery(HttpMethod method) =>
        method == HttpMethod.Post || method == HttpMethod.Put || method == HttpMethod.Patch || method == HttpMethod.Delete;

    /// <summary>
    /// Fallback when the antiforgery token could not be resolved and the caller has no
    /// more specific reason (e.g. the server's 429 message).
    /// </summary>
    internal const string CsrfUnavailableMessage =
        "No pudimos verificar tu sesión. Vuelve a intentarlo en unos segundos.";

    /// <summary>
    /// The refresh and antiforgery-bootstrap endpoints are excluded from 401
    /// interception: both run inside (or immediately before) the refresh flow itself,
    /// so a 401 there must degrade to guest instead of recursing.
    /// </summary>
    private static bool IsSessionEndpoint(string endpoint) =>
        endpoint.Contains("api/account/refresh", StringComparison.Ordinal)
        || endpoint.Contains("api/account/antiforgery", StringComparison.Ordinal);

    protected async Task<T?> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct = default)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        if (string.IsNullOrEmpty(body))
            return default;
        return JsonSerializer.Deserialize<T>(body, JsonOptions);
    }

    /// <summary>
    /// Reads a success payload or throws <see cref="CustomerApiException"/> carrying the
    /// server-provided error message, falling back to <paramref name="fallbackError"/>.
    /// </summary>
    protected async Task<T> ReadOkAsync<T>(HttpResponseMessage response, string fallbackError, CancellationToken ct, string? endpoint = null)
    {
        if (!response.IsSuccessStatusCode)
        {
            Logger.LogWarning("{Endpoint} returned {StatusCode}", endpoint ?? response.RequestMessage?.RequestUri?.ToString(), response.StatusCode);
            throw new CustomerApiException(
                await ReadServerErrorMessageAsync(response, ct) ?? fallbackError,
                (int)response.StatusCode);
        }

        var body = await ReadAsync<T>(response, ct);
        return body ?? throw new CustomerApiException(fallbackError);
    }

    protected async Task<string?> ReadServerErrorMessageAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<ApiErrorBody>(JsonOptions, ct);
            return string.IsNullOrWhiteSpace(body?.Error) ? null : body.Error;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record ApiErrorBody(string Error);
}
