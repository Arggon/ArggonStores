using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Billing;

public sealed class SubscriptionPlanCatalog : ISubscriptionPlanCatalog
{
    private readonly ISubscriptionPlanRepository _plans;

    public SubscriptionPlanCatalog(ISubscriptionPlanRepository plans)
    {
        _plans = plans;
    }

    public Task<SubscriptionPlan?> GetByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        _plans.GetByCodeAsync(code, cancellationToken);

    public Task<IReadOnlyList<SubscriptionPlan>> GetPublishedAsync(CancellationToken cancellationToken = default) =>
        _plans.GetPublishedAsync(cancellationToken);

    public SubscriptionPlan? MatchVolume(IReadOnlyList<SubscriptionPlan> published, decimal volumeArs) =>
        published.FirstOrDefault(p => p.IsPublished && p.MatchesVolume(volumeArs));
}
