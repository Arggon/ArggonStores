using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;

namespace ArggonStores.Web.Services;

public class ApiClient(
    HttpClient http,
    JsonSerializerOptions jsonOptions,
    IAuthState authState,
    NavigationManager navigation
) : IApiClient
{
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private string? _lastRefreshToken;

    public async Task<T> GetAsync<T>(string endpoint, CancellationToken ct = default)
    {
        var response = await SendAuthenticatedAsync(HttpMethod.Get, endpoint, null, ct);
        return await HandleResponseAsync<T>(response);
    }

    public async Task<T> PostAsync<T>(string endpoint, object body, CancellationToken ct = default)
    {
        var content = JsonContent.Create(body, body?.GetType() ?? typeof(object), options: jsonOptions);
        var response = await SendAuthenticatedAsync(HttpMethod.Post, endpoint, content, ct);
        return await HandleResponseAsync<T>(response);
    }

    public async Task<T> PutAsync<T>(string endpoint, object body, CancellationToken ct = default)
    {
        var content = JsonContent.Create(body, body?.GetType() ?? typeof(object), options: jsonOptions);
        var response = await SendAuthenticatedAsync(HttpMethod.Put, endpoint, content, ct);
        return await HandleResponseAsync<T>(response);
    }

    public async Task DeleteAsync(string endpoint, CancellationToken ct = default)
    {
        var response = await SendAuthenticatedAsync(HttpMethod.Delete, endpoint, null, ct);
        await HandleResponseAsync<object>(response);
    }

    public async Task<T> PublicGetAsync<T>(string endpoint, CancellationToken ct = default)
    {
        var response = await http.GetAsync(endpoint, ct);
        return await HandleResponseAsync<T>(response);
    }

    public async Task<T> PublicPostAsync<T>(string endpoint, object body, CancellationToken ct = default)
    {
        var response = await http.PostAsJsonAsync(endpoint, body, jsonOptions, ct);
        return await HandleResponseAsync<T>(response);
    }

    public async Task PublicDeleteAsync(string endpoint, CancellationToken ct = default)
    {
        var response = await http.DeleteAsync(endpoint, ct);
        await HandleResponseAsync<object>(response);
    }

    public async Task<T> PublicGetWithHeadersAsync<T>(string endpoint, Dictionary<string, string> headers, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        foreach (var header in headers)
        {
            request.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
        var response = await http.SendAsync(request, ct);
        return await HandleResponseAsync<T>(response);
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
        return await HandleResponseAsync<T>(response);
    }

    private async Task<HttpResponseMessage> SendAuthenticatedAsync(HttpMethod method, string endpoint, HttpContent? content, CancellationToken ct)
    {
        var request = CreateRequest(method, endpoint, content);
        AttachToken(request);
        var response = await http.SendAsync(request, ct);

        if (response.StatusCode == HttpStatusCode.Unauthorized && !string.IsNullOrEmpty(authState.AccessToken))
        {
            var refreshed = await TryRefreshAsync();
            if (refreshed)
            {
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
        await _refreshLock.WaitAsync();
        try
        {
            if (_lastRefreshToken == authState.RefreshToken)
                return true;

            var refreshToken = authState.RefreshToken;
            if (string.IsNullOrEmpty(refreshToken))
                return false;

            var refreshRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh")
            {
                Content = JsonContent.Create(new { refreshToken })
            };
            var refreshResponse = await http.SendAsync(refreshRequest);

            if (refreshResponse.IsSuccessStatusCode)
            {
                var result = await refreshResponse.Content.ReadFromJsonAsync<RefreshResponse>(jsonOptions);
                if (result != null)
                {
                    authState.AccessToken = result.AccessToken;
                    authState.RefreshToken = result.RefreshToken;
                    await authState.PersistRefreshTokenAsync(result.RefreshToken);
                    _lastRefreshToken = result.RefreshToken;
                    authState.ScheduleRefresh(authState.GetRefreshDelay());
                    return true;
                }
            }

            return false;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string endpoint, HttpContent? content)
    {
        return new HttpRequestMessage(method, endpoint)
        {
            Content = content
        };
    }

    private void AttachToken(HttpRequestMessage request)
    {
        if (!string.IsNullOrEmpty(authState.AccessToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authState.AccessToken);
        }
    }

    private async Task<T> HandleResponseAsync<T>(HttpResponseMessage response)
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

        throw CreateApiException(statusCode, body, response);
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

    public async Task<byte[]> GetRawAsync(string endpoint, CancellationToken ct = default)
    {
        var response = await SendAuthenticatedAsync(HttpMethod.Get, endpoint, null, ct);
        return await HandleRawResponseAsync(response);
    }

    public async Task<byte[]> PostRawAsync(string endpoint, object body, CancellationToken ct = default)
    {
        var content = JsonContent.Create(body, body?.GetType() ?? typeof(object), options: jsonOptions);
        var response = await SendAuthenticatedAsync(HttpMethod.Post, endpoint, content, ct);
        return await HandleRawResponseAsync(response);
    }

    public HttpClient HttpClient => http;

    public void Dispose()
    {
        _refreshLock.Dispose();
    }
}
