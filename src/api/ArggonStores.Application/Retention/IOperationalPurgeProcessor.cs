namespace ArggonStores.Application.Retention;

/// <summary>#1003b: archive-then-purge one store under <c>RunAs(storeId)</c>.</summary>
public interface IOperationalPurgeProcessor
{
    /// <summary>
    /// Idempotent. Re-checks gates every call. Dry-run when options say so.
    /// Real deletes require Enabled + !DryRun + BreakGlassDestructivePurge.
    /// </summary>
    Task ProcessStoreAsync(Guid storeId, DateTime nowUtc, CancellationToken cancellationToken = default);
}
