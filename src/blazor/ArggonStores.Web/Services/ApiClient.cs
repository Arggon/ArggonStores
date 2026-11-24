using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Web.Services;

public class ApiClient(
    HttpClient http,
    JsonSerializerOptions jsonOptions,
    IAuthState authState,
    NavigationManager navigation,
    ITokenManager tokenManager,
    IServiceProvider? services = null
) : IApiClient
{
    private int _accessDeniedRefreshDepth;
    private static readonly JsonWebTokenHandler JwtHandler = new();

    public async Task<T> GetAsync<T>(string endpoint, CancellationToken ct = default)
    {
        var response = await SendAuthenticatedAsync(HttpMethod.Get, endpoint, null, ct);
        return await HandleResponseAsync<T>(response, endpoint);
    }

    public string ResolveApiUrl(string path) =>
        http.BaseAddress is { } baseAddress ? new Uri(baseAddress, path).ToString() : path;

    public async Task<T> PostAsync<T>(string endpoint, object body, CancellationToken ct = default)
    {
        var content = JsonContent.Create(body, body?.GetType() ?? typeof(object), options: jsonOptions);
        var response = await SendAuthenticatedAsync(HttpMethod.Post, endpoint, content, ct);
        return await HandleResponseAsync<T>(response, endpoint);
    }

    public async Task<T> PutAsync<T>(string endpoint, object body, CancellationToken ct = default)
    {
        var content = JsonContent.Create(body, body?.GetType() ?? typeof(object), options: jsonOptions);
        var response = await SendAuthenticatedAsync(HttpMethod.Put, endpoint, content, ct);
        return await HandleResponseAsync<T>(response, endpoint);
    }

    public async Task DeleteAsync(string endpoint, CancellationToken ct = default)
    {
        var response = await SendAuthenticatedAsync(HttpMethod.Delete, endpoint, null, ct);
        await HandleResponseAsync<object>(response, endpoint);
    }

    public async Task<T> PublicGetAsync<T>(string endpoint, CancellationToken ct = default)
    {
        var response = await http.GetAsync(endpoint, ct);
        return await HandleResponseAsync<T>(response, endpoint);
    }

    public async Task<T> PublicPostAsync<T>(string endpoint, object body, CancellationToken ct = default)
    {
        var response = await http.PostAsJsonAsync(endpoint, body, jsonOptions, ct);
        return await HandleResponseAsync<T>(response, endpoint);
    }

    public async Task PublicDeleteAsync(string endpoint, CancellationToken ct = default)
    {
        var response = await http.DeleteAsync(endpoint, ct);
        await HandleResponseAsync<object>(response, endpoint);
    }

    public async Task<T> PublicGetWithHeadersAsync<T>(string endpoint, Dictionary<string, string> headers, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        foreach (var header in headers)
        {
            request.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
        var response = await http.SendAsync(request, ct);
        return await HandleResponseAsync<T>(response, endpoint);
    }

    public async Task<T> PublicPostWithHeadersAsync<T>(string endpoint, object body, Dictionary<string, string> headers, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(body, body?.GetType() ?? typeof(object), options: jsonOptions)
        };
        foreach (var header in headers)
        {
            request.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
        var response = await http.SendAsync(request, ct);
        return await HandleResponseAsync<T>(response, endpoint);
    }

    private async Task<HttpResponseMessage> SendAuthenticatedAsync(HttpMethod method, string endpoint, HttpContent? content, CancellationToken ct)
    {
        var tokenStore = ReadTokenStore(authState.AccessToken);
        var request = CreateRequest(method, endpoint, content);
        AttachToken(request);
        var response = await http.SendAsync(request, ct);

        if (response.StatusCode == HttpStatusCode.Unauthorized && !string.IsNullOrEmpty(authState.AccessToken))
        {
            var refreshed = await TryRefreshAsync();
            if (refreshed)
            {
                if (!string.Equals(tokenStore, ReadTokenStore(authState.AccessToken), StringComparison.Ordinal))
                {
                    await HandleSessionExpiredAsync();
                }

                request = CreateRequest(method, endpoint, content);
                AttachToken(request);
                response = await http.SendAsync(request, ct);

                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    await HandleSessionExpiredAsync();
                }
            }
            else
            {
                await HandleSessionExpiredAsync();
            }
        }

        return response;
    }

    private async Task HandleSessionExpiredAsync()
    {
        await authState.Logout();
        navigation.NavigateTo(AppRoutes.Login);
        throw new OperationCanceledException("Session expired. Redirecting to login.");
    }

    private async Task<bool> TryRefreshAsync()
    {
        return await tokenManager.RefreshAsync();
    }

    private static string? ReadTokenStore(string? accessToken)
    {
        if (string.IsNullOrEmpty(accessToken))
            return null;

        try
        {
            return JwtHandler.ReadJsonWebToken(accessToken)
                .TryGetPayloadValue<string>("StoreId", out var storeId)
                ? storeId
                : null;
        }
        catch (SecurityTokenMalformedException)
        {
            return null;
        }
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string endpoint, HttpContent? content) =>
        new(method, endpoint)
        {
            Content = content
        };

    private void AttachToken(HttpRequestMessage request)
    {
        if (!string.IsNullOrEmpty(authState.AccessToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authState.AccessToken);
        }
    }

    private async Task<T> HandleResponseAsync<T>(HttpResponseMessage response, string endpoint)
    {
        var statusCode = (int)response.StatusCode;
        var body = await response.Content.ReadAsStringAsync();

        if (response.IsSuccessStatusCode)
        {
            if (typeof(T) == typeof(object))
                return default!;

            if (string.IsNullOrEmpty(body))
                return default!;

            return JsonSerializer.Deserialize<T>(body, jsonOptions)!;
        }

        var ex = CreateApiException(statusCode, body, response);
        await TryRefreshAccessCapsAfterDeniedAsync(ex, endpoint);
        throw ex;
    }

    private static async Task<byte[]> HandleRawResponseAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
            return await response.Content.ReadAsByteArrayAsync();

        var body = await response.Content.ReadAsStringAsync();
        throw CreateApiException((int)response.StatusCode, body, response);
    }

    private static ApiException CreateApiException(int statusCode, string body, HttpResponseMessage response)
    {
        var retryAfter = response.Headers.TryGetValues("Retry-After", out var values)
            ? values.FirstOrDefault()
            : null;

        return new ApiException(statusCode, body, response.ReasonPhrase)
        {
            RetryAfter = retryAfter
        };
    }

    private async Task TryRefreshAccessCapsAfterDeniedAsync(ApiException ex, string endpoint)
    {
        if (services is null || _accessDeniedRefreshDepth > 0)
            return;

        if (!IsStoreAccessDenied(ex))
            return;

        if (IsBillingAccessEndpoint(endpoint))
            return;

        var access = services.GetService<IStoreAccessState>();
        if (access is null)
            return;

        _accessDeniedRefreshDepth++;
        try
        {
            await access.RefreshAfterAccessDeniedAsync();
        }
        catch
        {
        }
        finally
        {
            _accessDeniedRefreshDepth--;
        }
    }

    internal static bool IsStoreAccessDenied(ApiException ex)
    {
        if (ex.StatusCode != (int)HttpStatusCode.Forbidden)
            return false;

        if (!ex.TryGetProblemDetails(out var problem) || problem is null)
            return false;

        if (string.Equals(problem.Title, "store_access_denied", StringComparison.Ordinal))
            return true;

        if (problem.Extensions is { } extensions
            && extensions.TryGetValue("code", out var code)
            && code.ValueKind == JsonValueKind.String
            && string.Equals(code.GetString(), "store_access_denied", StringComparison.Ordinal))
        {
            return true;
        }

        return false;
    }

    private static bool IsBillingAccessEndpoint(string endpoint)
    {
        if (string.IsNullOrEmpty(endpoint))
            return false;

        var path = endpoint.Split('?', 2)[0];
        return path.Contains("/api/billing/access", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<byte[]> GetRawAsync(string endpoint, CancellationToken ct = default)
    {
        var response = await SendAuthenticatedAsync(HttpMethod.Get, endpoint, null, ct);
        try
        {
            return await HandleRawResponseAsync(response);
        }
        catch (ApiException ex)
        {
            await TryRefreshAccessCapsAfterDeniedAsync(ex, endpoint);
            throw;
        }
    }

    public async Task<byte[]> PostRawAsync(string endpoint, object body, CancellationToken ct = default)
    {
        var content = JsonContent.Create(body, body?.GetType() ?? typeof(object), options: jsonOptions);
        var response = await SendAuthenticatedAsync(HttpMethod.Post, endpoint, content, ct);
        try
        {
            return await HandleRawResponseAsync(response);
        }
        catch (ApiException ex)
        {
            await TryRefreshAccessCapsAfterDeniedAsync(ex, endpoint);
            throw;
        }
    }

    public HttpClient HttpClient => http;

    public void Dispose()
    {
    }
}
