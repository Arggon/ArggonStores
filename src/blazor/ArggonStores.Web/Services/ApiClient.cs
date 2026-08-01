using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class ApiClient(HttpClient http, JsonSerializerOptions jsonOptions, IAuthState authState) : IApiClient
{
    public async Task<T> GetAsync<T>(string endpoint)
    {
        try
        {
            var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            AttachToken(request);
            var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<T>(jsonOptions);
            return result!;
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"GET {endpoint} failed", ex);
        }
    }

    public async Task<T> PostAsync<T>(string endpoint, object body)
    {
        try
        {
            var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(body, body?.GetType() ?? typeof(object), options: jsonOptions)
            };
            AttachToken(request);
            var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<T>(jsonOptions);
            return result!;
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"POST {endpoint} failed", ex);
        }
    }

    public async Task<T> PutAsync<T>(string endpoint, object body)
    {
        try
        {
            var request = new HttpRequestMessage(HttpMethod.Put, endpoint)
            {
                Content = JsonContent.Create(body, body?.GetType() ?? typeof(object), options: jsonOptions)
            };
            AttachToken(request);
            var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<T>(jsonOptions);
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
            var request = new HttpRequestMessage(HttpMethod.Delete, endpoint);
            AttachToken(request);
            var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"DELETE {endpoint} failed", ex);
        }
    }

    private void AttachToken(HttpRequestMessage request)
    {
        if (!string.IsNullOrEmpty(authState.AccessToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authState.AccessToken);
        }
    }

    public async Task<T> PublicGetAsync<T>(string endpoint)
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

    public async Task<T> PublicPostAsync<T>(string endpoint, object body)
    {
        try
        {
            var response = await http.PostAsJsonAsync(endpoint, body, jsonOptions);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<T>(jsonOptions);
            return result!;
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"POST {endpoint} failed", ex);
        }
    }

    public async Task PublicDeleteAsync(string endpoint)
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

    public async Task<byte[]> GetRawAsync(string endpoint)
    {
        try
        {
            var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            AttachToken(request);
            var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsByteArrayAsync();
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"GET {endpoint} failed", ex);
        }
    }

    public async Task<byte[]> PostRawAsync(string endpoint, object body)
    {
        try
        {
            var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(body, body?.GetType() ?? typeof(object), options: jsonOptions)
            };
            AttachToken(request);
            var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsByteArrayAsync();
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"POST {endpoint} failed", ex);
        }
    }

    public async Task<T> PublicGetWithHeadersAsync<T>(string endpoint, Dictionary<string, string> headers)
    {
        try
        {
            var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            foreach (var header in headers)
            {
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
            var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<T>(jsonOptions);
            return result!;
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"GET {endpoint} failed", ex);
        }
    }

    public async Task<T> PublicPostWithHeadersAsync<T>(string endpoint, object body, Dictionary<string, string> headers)
    {
        try
        {
            var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(body, body?.GetType() ?? typeof(object), options: jsonOptions)
            };
            foreach (var header in headers)
            {
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
            var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<T>(jsonOptions);
            return result!;
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"POST {endpoint} failed", ex);
        }
    }

    public HttpClient HttpClient => http;

    public void Dispose()
    {
    }
}
