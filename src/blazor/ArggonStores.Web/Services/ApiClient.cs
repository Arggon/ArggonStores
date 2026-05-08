using System.Net.Http.Json;
using Microsoft.AspNetCore.Components;
using ArggonStores.Web.Models;

namespace ArggonStores.Web.Services;

public class ApiClient
{
    private readonly HttpClient _httpClient;
    private readonly AuthState _authState;
    private readonly NavigationManager _navigation;

    public ApiClient(HttpClient httpClient, AuthState authState, NavigationManager navigation)
    {
        _httpClient = httpClient;
        _authState = authState;
        _navigation = navigation;
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string url, object? body = null, bool includeAuth = true)
    {
        var request = new HttpRequestMessage(method, url);

        if (includeAuth && !string.IsNullOrEmpty(_authState.Token))
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _authState.Token);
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
