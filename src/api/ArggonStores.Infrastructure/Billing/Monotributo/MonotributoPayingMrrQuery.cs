using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Billing.Monotributo;

/// <summary>
/// Projection FYI MRR = sum of current plan AmountArs for Active stores and PastDue stores
/// still inside the 10-day grace (<see cref="BillingOptions.PastDueGraceDays"/>).
/// Excludes Trial, ReadOnly, Suspended, Cancelled, and AwaitingPaymentMethod
/// (Finance repo-doc 2026-11-09). Soft projection only — never the compliance metric.
/// </summary>
public sealed class MonotributoPayingMrrQuery : IMonotributoPayingMrrQuery
{
    private readonly PosDbContext _db;
    private readonly BillingOptions _billing;
    private readonly TimeProvider _time;

    public MonotributoPayingMrrQuery(
        PosDbContext db,
        IOptions<BillingOptions> billing,
        TimeProvider time)
    {
        _db = db;
        _billing = billing.Value;
        _time = time;
    }

    public async Task<decimal> SumPayingMrrArsAsync(CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var graceDays = _billing.PastDueGraceDays;

        var sum = await (
                from sub in _db.StoreSubscriptions.AsNoTracking()
                join plan in _db.SubscriptionPlans.AsNoTracking() on sub.PlanId equals plan.Id
                where sub.Status == SubscriptionStatus.Active
                      || (sub.Status == SubscriptionStatus.PastDue
                          && sub.GraceStartedAt != null
                          && now < sub.GraceStartedAt.Value.AddDays(graceDays))
                select (decimal?)plan.AmountArs)
            .SumAsync(cancellationToken)
            .ConfigureAwait(false) ?? 0m;

        return decimal.Round(sum, 2, MidpointRounding.AwayFromZero);
    }
}
