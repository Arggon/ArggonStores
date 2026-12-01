using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Application.Federation;
using ArggonStores.Shared.Federation;

namespace ArggonStores.Infrastructure.Federation;

public sealed class HttpCloudFederationClient : ICloudFederationClient
{
    public const string FederationKeyHeader = "X-Federation-Key";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _httpClient;

    public HttpCloudFederationClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<RegisterFederatedStoreResponse> RegisterStoreAsync(
        string cloudEndpoint,
        RegisterFederatedStoreRequest request,
        CancellationToken cancellationToken = default)
    {
        var url = $"{cloudEndpoint.TrimEnd('/')}/api/federation/register";
        using var response = await _httpClient.PostAsJsonAsync(url, request, JsonOptions, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"Cloud federation register failed with {(int)response.StatusCode}: {body}");
        }

        return await response.Content.ReadFromJsonAsync<RegisterFederatedStoreResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("Empty response from cloud federation register endpoint.");
    }

    public async Task<SyncFederatedCatalogResponse> SyncCatalogAsync(
        string cloudEndpoint,
        Guid instanceId,
        string apiKey,
        SyncFederatedCatalogRequest request,
        CancellationToken cancellationToken = default)
    {
        var url = $"{cloudEndpoint.TrimEnd('/')}/api/federation/stores/{instanceId}/catalog";
        using var httpRequest = new HttpRequestMessage(HttpMethod.Put, url)
        {
            Content = JsonContent.Create(request, options: JsonOptions)
        };
        httpRequest.Headers.Add(FederationKeyHeader, apiKey);

        using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"Cloud federation sync failed with {(int)response.StatusCode}: {body}");
        }

        return await response.Content.ReadFromJsonAsync<SyncFederatedCatalogResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("Empty response from cloud federation sync endpoint.");
    }
}
