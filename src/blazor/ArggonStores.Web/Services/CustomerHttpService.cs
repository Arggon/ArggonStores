using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.WebAssembly.Http;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Services;













public class CustomerApiException(string message, int? statusCode = null) : Exception(message)
{
    public int? StatusCode { get; } = statusCode;
}









public sealed class CustomerCsrfUnavailableException(string message) : CustomerApiException(message);













public abstract class CustomerHttpService(
    HttpClient httpClient,
    JsonSerializerOptions jsonOptions,
    ILogger logger)
{
    protected HttpClient HttpClient { get; } = httpClient;
    protected JsonSerializerOptions JsonOptions { get; } = jsonOptions;
    protected ILogger Logger { get; } = logger;


    protected virtual string? GetBearerToken() => null;


    protected virtual Task<string?> ResolveCsrfTokenAsync(CancellationToken ct)
        => Task.FromResult<string?>(null);








    protected virtual Task<bool> RefreshOnUnauthorizedAsync(CancellationToken ct)
        => Task.FromResult(false);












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





        if (response.StatusCode == HttpStatusCode.Unauthorized
            && !string.IsNullOrEmpty(token)
            && !IsSessionEndpoint(endpoint))
        {
            if (await RefreshOnUnauthorizedAsync(ct))
            {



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


        request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);

        if (!string.IsNullOrEmpty(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);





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





    private static bool RequiresAntiforgery(HttpMethod method) =>
        method == HttpMethod.Post || method == HttpMethod.Put || method == HttpMethod.Patch || method == HttpMethod.Delete;





    internal const string CsrfUnavailableMessage =
        "No pudimos verificar tu sesión. Volvé a intentarlo en unos segundos.";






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
