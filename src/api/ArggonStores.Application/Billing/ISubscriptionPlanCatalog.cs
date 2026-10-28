using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Billing;

public interface ISubscriptionPlanCatalog
{
    Task<SubscriptionPlan?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SubscriptionPlan>> GetPublishedAsync(CancellationToken cancellationToken = default);
    SubscriptionPlan? MatchVolume(IReadOnlyList<SubscriptionPlan> published, decimal volumeArs);
}
