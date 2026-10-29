using ArggonStores.Shared.Billing;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>UI client for #975 subscription surfaces. Cancel/withdraw depend on #973.</summary>
public interface ISubscriptionBillingClient
{
    Task<IReadOnlyList<SubscriptionPlanDto>> GetPublishedPlansAsync(CancellationToken ct = default);
    Task<StoreSubscriptionDto?> GetStoreSubscriptionAsync(CancellationToken ct = default);
    Task<SubscriptionActionResultDto> RequestBajaAsync(SubscriptionCancelRequest request, CancellationToken ct = default);
    Task<SubscriptionActionResultDto> RequestArrepentimientoAsync(SubscriptionCancelRequest request, CancellationToken ct = default);
}
