using ArggonStores.Shared.Billing;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>UI client for #975 subscription surfaces. Cancel/withdraw depend on #973.</summary>
public interface ISubscriptionBillingClient
{
    Task<PublicBillingCatalogDto> GetPublishedCatalogAsync(CancellationToken ct = default);
    Task<StoreSubscriptionDto?> GetStoreSubscriptionAsync(CancellationToken ct = default);
    Task<SubscriptionActionResultDto> RequestBajaAsync(SubscriptionCancelRequest request, CancellationToken ct = default);
    Task<SubscriptionActionResultDto> RequestArrepentimientoAsync(SubscriptionCancelRequest request, CancellationToken ct = default);

    /// <summary>#1207 durable constancia list. Empty when flag off or soft-fail.</summary>
    Task<IReadOnlyList<SubscriptionConstanciaSummaryDto>> ListConstanciasAsync(CancellationToken ct = default);

    Task<SubscriptionConstanciaDetailDto?> GetConstanciaAsync(Guid id, CancellationToken ct = default);

    Task<(byte[] Bytes, string FileName, string ContentType)?> DownloadConstanciaAsync(Guid id, CancellationToken ct = default);
}
