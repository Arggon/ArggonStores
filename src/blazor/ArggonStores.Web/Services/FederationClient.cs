using ArggonStores.Shared.Federation;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public sealed class FederationClient : IFederationClient
{
    private readonly IApiClient _apiClient;

    public FederationClient(IApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public async Task<FederationStatusDto?> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        return await _apiClient.GetAsync<FederationStatusDto>("api/federation/status", cancellationToken);
    }

    public async Task<FederationStatusDto?> TriggerSyncAsync(string? publicStorefrontUrl = null, CancellationToken cancellationToken = default)
    {
        return await _apiClient.PostAsync<FederationStatusDto>(
            "api/federation/sync",
            new TriggerFederationSyncRequest { PublicStorefrontUrl = publicStorefrontUrl },
            cancellationToken);
    }
}
