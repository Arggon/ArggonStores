using ArggonStores.Shared.Federation;

namespace ArggonStores.Web.Services.Abstractions;

public interface IFederationClient
{
    Task<FederationStatusDto?> GetStatusAsync(CancellationToken cancellationToken = default);

    Task<FederationStatusDto?> TriggerSyncAsync(string? publicStorefrontUrl = null, CancellationToken cancellationToken = default);
}
