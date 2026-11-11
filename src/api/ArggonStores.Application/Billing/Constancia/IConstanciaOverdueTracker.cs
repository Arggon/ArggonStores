namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Finds constancias past the 72h SLA that are still Pending and raises an overdue alert
/// (subscription audit event + structured warning/metric). No external notification.
/// </summary>
public interface IConstanciaOverdueTracker
{
    /// <summary>One sweep cycle. Returns how many overdue alerts were recorded.</summary>
    Task<int> SweepAsync(CancellationToken cancellationToken = default);
}
