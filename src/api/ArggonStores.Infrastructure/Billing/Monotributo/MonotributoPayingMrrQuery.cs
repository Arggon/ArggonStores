using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Billing.Monotributo;

/// <summary>
/// Paying MRR = sum of current plan AmountArs for Active/PastDue/ReadOnly stores (no trials).
/// Soft projection input only — never the compliance metric.
/// </summary>
public sealed class MonotributoPayingMrrQuery : IMonotributoPayingMrrQuery
{
    private static readonly SubscriptionStatus[] PayingStatuses =
    [
        SubscriptionStatus.Active,
        SubscriptionStatus.PastDue,
        SubscriptionStatus.ReadOnly,
    ];

    private readonly PosDbContext _db;

    public MonotributoPayingMrrQuery(PosDbContext db)
    {
        _db = db;
    }

    public async Task<decimal> SumPayingMrrArsAsync(CancellationToken cancellationToken = default)
    {
        var sum = await (
                from sub in _db.StoreSubscriptions.AsNoTracking()
                join plan in _db.SubscriptionPlans.AsNoTracking() on sub.PlanId equals plan.Id
                where PayingStatuses.Contains(sub.Status)
                select (decimal?)plan.AmountArs)
            .SumAsync(cancellationToken)
            .ConfigureAwait(false) ?? 0m;

        return decimal.Round(sum, 2, MidpointRounding.AwayFromZero);
    }
}
