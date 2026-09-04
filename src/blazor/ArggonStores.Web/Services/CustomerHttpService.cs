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
public class CustomerApiException(string message) : Exception(message);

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

    protected async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string endpoint,
        HttpContent? content,
        CancellationToken ct = default,
        string? csrfToken = null,
        string? accessToken = null)
    {
        var request = new HttpRequestMessage(method, endpoint) { Content = content };
        // The session and antiforgery cookies are HttpOnly parent-domain cookies: without
        // Include they never reach the API from a storefront subdomain (design D3/D4).
        request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);

        var token = accessToken ?? GetBearerToken();
        if (!string.IsNullOrEmpty(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var csrf = csrfToken ?? await ResolveCsrfTokenAsync(ct);
        if (!string.IsNullOrEmpty(csrf))
            request.Headers.Add(AccountHeaderNames.Antiforgery, csrf);

        return await HttpClient.SendAsync(request, ct);
    }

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
            throw new CustomerApiException(await ReadServerErrorMessageAsync(response, ct) ?? fallbackError);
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
