using System.Net.Http.Json;
using Microsoft.AspNetCore.Components;
using ArggonStores.Web.Models;

namespace ArggonStores.Web.Services;

public class ApiClient : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly AuthState _authState;
    private readonly NavigationManager _navigation;
    private Task<bool>? _pendingRefresh;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    public ApiClient(HttpClient httpClient, AuthState authState, NavigationManager navigation)
    {
        _httpClient = httpClient;
        _authState = authState;
        _navigation = navigation;
        _authState.OnRefreshNeeded += OnProactiveRefreshNeeded;
    }

    public void Dispose()
    {
        _authState.OnRefreshNeeded -= OnProactiveRefreshNeeded;
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string url, object? body = null, bool includeAuth = true)
    {
        var request = new HttpRequestMessage(method, url);

        if (includeAuth && !string.IsNullOrEmpty(_authState.AccessToken))
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _authState.AccessToken);
        }

        if (body != null)
        {
            request.Content = JsonContent.Create(body);
        }

        return request;
    }

    private async Task<T> SendAsync<T>(HttpRequestMessage request, bool redirectOnUnauthorized = true)
    {
        var response = await _httpClient.SendAsync(request);

        if (redirectOnUnauthorized && response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await TryRefreshTokenAsync();
            if (refreshed)
            {
                _authState.ScheduleRefresh(_authState.GetRefreshDelay());
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _authState.AccessToken);
                response = await _httpClient.SendAsync(request);

                if (response.IsSuccessStatusCode)
                {
                    return await response.Content.ReadFromJsonAsync<T>() ?? throw new ApiError(500, "Failed to parse response");
                }

                if (response.StatusCode != System.Net.HttpStatusCode.Unauthorized)
                {
                    var errorText = await response.Content.ReadAsStringAsync();
                    throw new ApiError((int)response.StatusCode, errorText);
                }
            }

            _authState.Logout();
            _navigation.NavigateTo("/login");
            throw new ApiError(401, "Unauthorized");
        }

        if (!response.IsSuccessStatusCode)
        {
            var errorText = await response.Content.ReadAsStringAsync();
            throw new ApiError((int)response.StatusCode, errorText);
        }

        return await response.Content.ReadFromJsonAsync<T>() ?? throw new ApiError(500, "Failed to parse response");
    }

    private async Task SendAsync(HttpRequestMessage request, bool redirectOnUnauthorized = true)
    {
        var response = await _httpClient.SendAsync(request);

        if (redirectOnUnauthorized && response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await TryRefreshTokenAsync();
            if (refreshed)
            {
                _authState.ScheduleRefresh(_authState.GetRefreshDelay());
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _authState.AccessToken);
                response = await _httpClient.SendAsync(request);

                if (response.IsSuccessStatusCode)
                {
                    return;
                }

                if (response.StatusCode != System.Net.HttpStatusCode.Unauthorized)
                {
                    var errorText = await response.Content.ReadAsStringAsync();
                    throw new ApiError((int)response.StatusCode, errorText);
                }
            }

            _authState.Logout();
            _navigation.NavigateTo("/login");
            throw new ApiError(401, "Unauthorized");
        }

        if (!response.IsSuccessStatusCode)
        {
            var errorText = await response.Content.ReadAsStringAsync();
            throw new ApiError((int)response.StatusCode, errorText);
        }
    }

    private async Task<bool> TryRefreshTokenAsync()
    {
        Task<bool>? snapshot;
        await _refreshLock.WaitAsync();
        try
        {
            if (_pendingRefresh is not null)
            {
                snapshot = _pendingRefresh;
            }
            else
            {
                _pendingRefresh = PerformRefreshAsync();
                snapshot = _pendingRefresh;
            }
        }
        finally
        {
            _refreshLock.Release();
        }

        return await snapshot;

        async Task<bool> PerformRefreshAsync()
        {
            try
            {
                if (string.IsNullOrEmpty(_authState.RefreshToken))
                    return false;

                var refreshRequest = new { refreshToken = _authState.RefreshToken };
                var response = await _httpClient.PostAsJsonAsync("/api/auth/refresh", refreshRequest);

                if (response.IsSuccessStatusCode)
                {
                    var result = await response.Content.ReadFromJsonAsync<RefreshResponse>();
                    if (result != null)
                    {
                        _authState.AccessToken = result.AccessToken;
                        _authState.RefreshToken = result.RefreshToken;
                        await _authState.PersistRefreshTokenAsync(result.RefreshToken);
                        return true;
                    }
                }

                return false;
            }
            finally
            {
                await _refreshLock.WaitAsync();
                try
                {
                    _pendingRefresh = null;
                }
                finally
                {
                    _refreshLock.Release();
                }
            }
        }
    }

    private async void OnProactiveRefreshNeeded()
    {
        try
        {
            var refreshed = await TryRefreshTokenAsync();
            if (refreshed)
            {
                _authState.ScheduleRefresh(_authState.GetRefreshDelay());
            }
            else
            {
                _authState.Logout();
                _navigation.NavigateTo("/login");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"AUTH: proactive refresh failed: {ex.Message}");
            _authState.Logout();
            _navigation.NavigateTo("/login");
        }
    }

    public async Task<T> GetAsync<T>(string url)
    {
        var request = CreateRequest(HttpMethod.Get, url);
        return await SendAsync<T>(request);
    }

    public async Task<T> PostAsync<T>(string url, object body)
    {
        var request = CreateRequest(HttpMethod.Post, url, body);
        return await SendAsync<T>(request);
    }

    public async Task<T> PutAsync<T>(string url, object body)
    {
        var request = CreateRequest(HttpMethod.Put, url, body);
        return await SendAsync<T>(request);
    }

    public async Task DeleteAsync(string url)
    {
        var request = CreateRequest(HttpMethod.Delete, url);
        await SendAsync(request);
    }

    public async Task<T> PublicGetAsync<T>(string url)
    {
        var request = CreateRequest(HttpMethod.Get, url, includeAuth: false);
        return await SendAsync<T>(request, redirectOnUnauthorized: false);
    }

    public async Task<T> PublicPostAsync<T>(string url, object body)
    {
        var request = CreateRequest(HttpMethod.Post, url, body, includeAuth: false);
        return await SendAsync<T>(request, redirectOnUnauthorized: false);
    }

    public async Task PublicDeleteAsync(string url)
    {
        var request = CreateRequest(HttpMethod.Delete, url, includeAuth: false);
        await SendAsync(request, redirectOnUnauthorized: false);
    }

    public async Task<T> PublicGetWithHeadersAsync<T>(string url, Dictionary<string, string> headers)
    {
        var request = CreateRequest(HttpMethod.Get, url, includeAuth: false);
        foreach (var header in headers)
        {
            request.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
        return await SendAsync<T>(request, redirectOnUnauthorized: false);
    }

    public async Task<T> PublicPostWithHeadersAsync<T>(string url, object body, Dictionary<string, string> headers)
    {
        var request = CreateRequest(HttpMethod.Post, url, body, includeAuth: false);
        foreach (var header in headers)
        {
            request.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
        return await SendAsync<T>(request, redirectOnUnauthorized: false);
    }
}