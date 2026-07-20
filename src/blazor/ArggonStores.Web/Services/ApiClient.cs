namespace ArggonStores.Web.Services;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;

public class ApiClient(HttpClient http, AuthenticationStateProvider authStateProvider, JsonSerializerOptions jsonOptions) : IApiClient
{
    public async Task<T> GetAsync<T>(string endpoint)
    {
        try
        {
            var response = await http.GetAsync(endpoint);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<T>(jsonOptions);
            return result!;
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"GET {endpoint} failed", ex);
        }
    }
    public async Task<TResponse> PostAsync<TRequest, TResponse>(string endpoint, TRequest request)
    {
        try
        {
            var response = await http.PostAsJsonAsync(endpoint, request, jsonOptions);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<TResponse>(jsonOptions);
            return result!;
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"POST {endpoint} failed", ex);
        }
    }
    public async Task<TResponse> PutAsync<TRequest, TResponse>(string endpoint, TRequest request)
    {
        try
        {
            var response = await http.PutAsJsonAsync(endpoint, request, jsonOptions);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<TResponse>(jsonOptions);
            return result!;
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"PUT {endpoint} failed", ex);
        }
    }
    public async Task DeleteAsync(string endpoint)
    {
        try
        {
            var response = await http.DeleteAsync(endpoint);
            response.EnsureSuccessStatusCode();
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"DELETE {endpoint} failed", ex);
        }
    }
    public async Task<T> SendWithRetryOnUnauthorizedAsync<T>(Func<Task<T>> sendRequest)
    {
        var result = await sendRequest();
        return result;
    }

    public async Task<T> PostWithRefreshAsync<T>(string endpoint, object request)
    {
        var response = await http.PostAsJsonAsync(endpoint, request, jsonOptions);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            await RefreshTokenAsync();

            response = await http.PostAsJsonAsync(endpoint, request, jsonOptions);
        }

        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<T>(jsonOptions);
        return result!;
    }

    public async Task PostWithRefreshAsync(string endpoint, object request)
    {
        var response = await http.PostAsJsonAsync(endpoint, request, jsonOptions);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            await RefreshTokenAsync();

            response = await http.PostAsJsonAsync(endpoint, request, jsonOptions);
        }

        response.EnsureSuccessStatusCode();
    }

    public async Task<T> GetWithRefreshAsync<T>(string endpoint)
    {
        var response = await http.GetAsync(endpoint);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            await RefreshTokenAsync();

            response = await http.GetAsync(endpoint);
        }

        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<T>(jsonOptions);
        return result!;
    }

    private async Task RefreshTokenAsync()
    {
        if (authStateProvider is IAuthState authState)
        {
            await authState.RefreshAsync();
        }
    }

    public HttpClient HttpClient => http;
}
