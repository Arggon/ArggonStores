using ArggonStores.Shared.Billing;

namespace ArggonStores.Web.Services.Abstractions;


public interface ISubscriptionBillingClient
{
    Task<PublicBillingCatalogDto> GetPublishedCatalogAsync(CancellationToken ct = default);
    Task<StoreSubscriptionDto?> GetStoreSubscriptionAsync(CancellationToken ct = default);
    Task<SubscriptionActionResultDto> RequestBajaAsync(SubscriptionCancelRequest request, CancellationToken ct = default);
    Task<SubscriptionActionResultDto> RequestArrepentimientoAsync(SubscriptionCancelRequest request, CancellationToken ct = default);


    Task<IReadOnlyList<SubscriptionConstanciaSummaryDto>> ListConstanciasAsync(CancellationToken ct = default);

    Task<SubscriptionConstanciaDetailDto?> GetConstanciaAsync(Guid id, CancellationToken ct = default);

    Task<(byte[] Bytes, string FileName, string ContentType)?> DownloadConstanciaAsync(Guid id, CancellationToken ct = default);
}
