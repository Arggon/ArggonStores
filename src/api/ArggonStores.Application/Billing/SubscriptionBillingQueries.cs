using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Billing;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing;

public interface ISubscriptionBillingQueries
{
    Task<PublicBillingCatalogDto> GetPublishedCatalogAsync(CancellationToken cancellationToken = default);
    Task<StoreSubscriptionDto?> GetStoreSubscriptionAsync(Guid storeId, CancellationToken cancellationToken = default);
}

public sealed class SubscriptionBillingQueries : ISubscriptionBillingQueries
{
    private readonly ISubscriptionPlanCatalog _plans;
    private readonly IStoreSubscriptionRepository _subscriptions;
    private readonly ISubscriptionPlanRepository _planRepo;
    private readonly BillingOptions _billing;

    public SubscriptionBillingQueries(
        ISubscriptionPlanCatalog plans,
        IStoreSubscriptionRepository subscriptions,
        ISubscriptionPlanRepository planRepo,
        IOptions<BillingOptions> billing)
    {
        _plans = plans;
        _subscriptions = subscriptions;
        _planRepo = planRepo;
        _billing = billing.Value;
    }

    public async Task<PublicBillingCatalogDto> GetPublishedCatalogAsync(CancellationToken cancellationToken = default)
    {
        var published = await _plans.GetPublishedAsync(cancellationToken);
        return new PublicBillingCatalogDto
        {
            SubscriptionsEnabled = _billing.SubscriptionsEnabled,
            SelfServiceCancelEnabled = _billing.SelfServiceCancelEnabled,
            ConstanciaViewEnabled = _billing.ConstanciaViewEnabled,
            Plans = published.Select(ToPlanDto).ToList(),
        };
    }

    public async Task<StoreSubscriptionDto?> GetStoreSubscriptionAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var sub = await _subscriptions.GetByStoreIdAsync(storeId, cancellationToken);
        if (sub is null) return null;

        var plan = await _planRepo.GetByIdAsync(sub.PlanId, cancellationToken);
        SubscriptionPlan? pending = null;
        SubscriptionPlan? suggested = null;
        if (sub.PendingPlanId is { } pendingId)
            pending = await _planRepo.GetByIdAsync(pendingId, cancellationToken);
        if (sub.SuggestedPlanId is { } suggestedId)
            suggested = await _planRepo.GetByIdAsync(suggestedId, cancellationToken);

        return new StoreSubscriptionDto
        {
            StoreId = sub.StoreId,
            Status = sub.Status.ToString(),
            AccessMode = sub.AccessMode?.ToString(),
            PlanCode = plan?.Code ?? "",
            PlanDisplayName = plan?.DisplayName ?? "",
            PlanAmountArs = plan?.AmountArs ?? 0m,
            TrialStartedAt = sub.TrialStartedAt,
            TrialEndsAt = sub.TrialEndsAt,
            CurrentPeriodEnd = sub.CurrentPeriodEnd,
            GraceStartedAt = sub.GraceStartedAt,
            ReadOnlySince = sub.ReadOnlySince,
            SuspendedSince = sub.SuspendedSince,
            CancelledAt = sub.CancelledAt,
            CancelReason = sub.CancelReason,
            VolumeSnapshotArs = sub.VolumeSnapshotArs,
            SuggestedPlanCode = suggested?.Code,
            PendingPlanCode = pending?.Code,
            PendingPlanAmountArs = pending?.AmountArs,
            BandNoticeSentAt = sub.BandNoticeSentAt,
            BandChangeEffectiveAt = sub.BandChangeEffectiveAt,
            MpCardIdLast4 = sub.MpCardIdLast4,
            HasPaymentMethod = !string.IsNullOrEmpty(sub.MpPreapprovalId),
        };
    }

    private static SubscriptionPlanDto ToPlanDto(SubscriptionPlan p) => new()
    {
        Id = p.Id,
        Code = p.Code,
        DisplayName = p.DisplayName,
        AmountArs = p.AmountArs,
        Currency = p.Currency,
        VolumeMinArs = p.VolumeMinArs,
        VolumeMaxArs = p.VolumeMaxArs,
        IsSelfServe = p.IsSelfServe,
    };
}
